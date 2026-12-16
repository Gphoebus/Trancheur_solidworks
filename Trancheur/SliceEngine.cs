// Trancheur - complément SolidWorks
// Moteur de tranchage : copie de la pièce, plans décalés, fonction Scinder (Split),
// enregistrement des tranches (.sldprt / .stl) et pannelisation.
// Phoebus du F.L.A.L.
//
// Rappel : l'API SolidWorks travaille toujours en MÈTRES.

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;

namespace Trancheur
{
    /// <summary>Résumé renvoyé à l'interface à la fin du tranchage.</summary>
    public class SliceResult
    {
        public string RunFolder;
        public string CopyPath;
        public string PanelPath;
        public int SliceCount;
        public List<string> Files = new List<string>();
        public List<string> Warnings = new List<string>();
    }

    public class SliceEngine
    {
        /// <summary>Tolérance géométrique : 1 µm.</summary>
        public const double Eps = 1e-6;

        /// <summary>Garde-fou : nombre maximal de tranches.</summary>
        public const int MaxSlices = 500;

        private readonly ISldWorks _app;

        /// <summary>Vrai pendant un tranchage : le complément n'ajoute pas d'onglet aux documents temporaires.</summary>
        public static bool Running;

        /// <summary>Calibrage du sens de l'option « Inverser » de InsertRefPlane (voir CreateOffsetPlane).</summary>
        private bool _flipInverted;

        public SliceEngine(ISldWorks app)
        {
            _app = app ?? throw new ArgumentNullException(nameof(app));
        }

        // =====================================================================
        //  1. CALCUL DU PLAN DE DÉCOUPE (lecture seule, sans modifier la pièce)
        // =====================================================================

        /// <summary>
        /// Calcule le repère du plan, l'étendue de la matière le long de la normale
        /// et les positions des coupes. Ne modifie pas le document.
        /// </summary>
        public static SlicePlan ComputePlan(ModelDoc2 doc, SliceOptions o)
        {
            if (doc == null || doc.GetType() != (int)swDocumentTypes_e.swDocPART)
                throw new InvalidOperationException("Le document actif doit être une pièce (.sldprt).");
            if (string.IsNullOrEmpty(o.PlaneName))
                throw new InvalidOperationException("Aucun plan de référence n'est sélectionné.");

            var part = (PartDoc)doc;
            var planeFeat = part.FeatureByName(o.PlaneName) as Feature;
            if (planeFeat == null)
                throw new InvalidOperationException("Plan « " + o.PlaneName + " » introuvable dans la pièce.");

            var plan = new SlicePlan();
            ReadPlaneFrame(planeFeat, out plan.Origin, out plan.U, out plan.V, out plan.N);
            if (o.Reverse)
            {
                // On retourne N et V pour garder un repère direct (U x V = N).
                plan.N = -plan.N;
                plan.V = -plan.V;
            }

            Body2[] bodies = GetSolidBodies(part);
            if (bodies.Length == 0)
                throw new InvalidOperationException("La pièce ne contient aucun corps volumique.");

            double dMin = double.MaxValue, dMax = double.MinValue;
            foreach (Body2 b in bodies)
            {
                double lo, hi;
                BodyRange(b, plan.Origin, plan.N, out lo, out hi);
                dMin = Math.Min(dMin, lo);
                dMax = Math.Max(dMax, hi);
            }
            plan.DMin = dMin;
            plan.DMax = dMax;

            if (dMax - dMin < Eps)
                throw new InvalidOperationException("Le modèle n'a pas d'épaisseur dans la direction du plan.");

            if (o.UseThickness)
            {
                double h = o.ThicknessMm / 1000.0;
                if (h <= Eps) throw new InvalidOperationException("La hauteur de tranche doit être positive.");

                // Les coupes sont « calées » sur le plan choisi : d = k·h (k entier).
                long kStart = (long)Math.Ceiling((dMin + Eps) / h);
                long kEnd = (long)Math.Floor((dMax - Eps) / h);
                if (kEnd - kStart + 2 > MaxSlices)
                    throw new InvalidOperationException(
                        "Trop de tranches (" + (kEnd - kStart + 2) + "). Maximum : " + MaxSlices + ".");
                for (long k = kStart; k <= kEnd; k++)
                {
                    double d = k * h;
                    if (d > dMin + Eps && d < dMax - Eps) plan.Cuts.Add(d);
                }
                plan.Thickness = h;
            }
            else
            {
                int n = o.Count;
                if (n < 2) throw new InvalidOperationException("Le nombre de tranches doit être au moins 2.");
                if (n > MaxSlices) throw new InvalidOperationException("Maximum : " + MaxSlices + " tranches.");
                double h = (dMax - dMin) / n;
                for (int k = 1; k < n; k++) plan.Cuts.Add(dMin + k * h);
                plan.Thickness = h;
            }

            plan.Cuts.Sort();
            return plan;
        }

        // =====================================================================
        //  2. TRANCHAGE COMPLET
        // =====================================================================

        /// <summary>
        /// Lance le tranchage. Le document d'origine n'est jamais modifié :
        /// on travaille sur une copie enregistrée dans le dossier de sortie.
        /// </summary>
        /// <param name="progress">Rappel (pourcentage 0-100, message).</param>
        public SliceResult Run(ModelDoc2 original, SliceOptions o, Action<int, string> progress)
        {
            if (progress == null) progress = (p, m) => { };
            var result = new SliceResult();

            if (original == null || original.GetType() != (int)swDocumentTypes_e.swDocPART)
                throw new InvalidOperationException("Le document actif doit être une pièce (.sldprt).");
            if (string.IsNullOrWhiteSpace(o.OutputFolder) || !Directory.Exists(o.OutputFolder))
                throw new InvalidOperationException("Choisissez un dossier de sortie existant.");

            // Vérification préalable (sur l'original, en lecture seule).
            SlicePlan check = ComputePlan(original, o);
            if (check.Cuts.Count == 0)
                throw new InvalidOperationException("Aucune coupe à réaliser : la hauteur de tranche est plus grande que le modèle.");

            string template = _app.GetUserPreferenceStringValue((int)swUserPreferenceStringValue_e.swDefaultTemplatePart);
            if ((o.SaveParts || o.ExportStl || o.Panelize) && (string.IsNullOrEmpty(template) || !File.Exists(template)))
                throw new InvalidOperationException(
                    "Modèle de pièce par défaut introuvable.\nVérifiez Outils > Options > Emplacements des fichiers > Modèles de documents.");

            // --- Dossier propre à ce tranchage ------------------------------------
            string baseName = GetBaseName(original);
            string runFolder = Path.Combine(o.OutputFolder,
                SafeName(baseName) + "_Tranches_" + DateTime.Now.ToString("yyyyMMdd_HHmmss"));
            Directory.CreateDirectory(runFolder);
            result.RunFolder = runFolder;

            // --- 2.1 Copie de la pièce d'origine ----------------------------------
            progress(2, "Copie de la pièce d'origine…");
            string copyPath = Path.Combine(runFolder, SafeName(baseName) + "_Tranchee.sldprt");
            int err = 0, warn = 0;
            bool ok = original.Extension.SaveAs(copyPath,
                (int)swSaveAsVersion_e.swSaveAsCurrentVersion,
                (int)(swSaveAsOptions_e.swSaveAsOptions_Copy | swSaveAsOptions_e.swSaveAsOptions_Silent),
                null, ref err, ref warn);
            if (!ok || !File.Exists(copyPath))
                throw new InvalidOperationException("Impossible d'enregistrer une copie de la pièce (erreur " + err + ").");
            result.CopyPath = copyPath;
            result.Files.Add(copyPath);

            ModelDoc2 copy = _app.OpenDoc6(copyPath, (int)swDocumentTypes_e.swDocPART,
                (int)swOpenDocOptions_e.swOpenDocOptions_Silent, "", ref err, ref warn);
            if (copy == null)
                throw new InvalidOperationException("Impossible d'ouvrir la copie (erreur " + err + ").");
            _app.ActivateDoc3(copy.GetTitle(), false, (int)swRebuildOnActivation_e.swDontRebuildActiveDoc, ref err);

            var copyPart = (PartDoc)copy;
            SlicePlan plan = ComputePlan(copy, o);
            result.SliceCount = plan.SliceCount;

            FeatureManager fm = copy.FeatureManager;
            bool oldTree = fm.EnableFeatureTree;
            int bodiesBefore = GetSolidBodies(copyPart).Length;
            Log.Write("Plan : O=" + plan.Origin + " N=" + plan.N + " dMin=" + Mm(plan.DMin) + " dMax=" + Mm(plan.DMax) +
                      " mm, " + plan.Cuts.Count + " coupes, épaisseur " + Mm(plan.Thickness) + " mm, corps avant : " + bodiesBefore);

            // --- 2.2 Plans de coupe décalés ---------------------------------------
            var baseFeat = (Feature)copyPart.FeatureByName(o.PlaneName);
            var cutPlanes = new List<Feature>();
            try
            {
                fm.EnableFeatureTree = false;
                for (int i = 0; i < plan.Cuts.Count; i++)
                {
                    progress(5 + 30 * i / Math.Max(1, plan.Cuts.Count),
                        "Création du plan de coupe " + (i + 1) + " / " + plan.Cuts.Count + "…");
                    double d = plan.Cuts[i];
                    if (Math.Abs(d) < Eps)
                        cutPlanes.Add(baseFeat);               // la coupe est sur le plan choisi lui-même
                    else
                        cutPlanes.Add(CreateOffsetPlane(copy, baseFeat, plan, d, i + 1));
                }
            }
            finally
            {
                fm.EnableFeatureTree = oldTree;
            }
            Log.Write(cutPlanes.Count + " plans de coupe prêts.");

            // --- 2.3 Fonction Scinder (Split) native, avec méthode de secours ---------
            progress(38, "Fonction Scinder (" + cutPlanes.Count + " plans)…");
            List<Body2[]> slices = null;
            bool splitOk = SplitWithPlanes(copy, copyPart, cutPlanes, bodiesBefore);
            if (splitOk)
            {
                Feature split = copy.FeatureByPositionReverse(0) as Feature;
                if (split != null)
                {
                    Log.Write("Dernière fonction après Scinder : " + split.Name + " (" + split.GetTypeName2() + ")");
                    try { split.Name = "Trancheur_Scinder"; } catch (COMException) { }
                }
                copy.ForceRebuild3(false);

                // Chaque corps est une tranche, triée du plan de départ vers l'extrémité.
                slices = GetSolidBodies(copyPart)
                    .Select(b => new { Body = b, Center = BodyCenter(b, plan.Origin, plan.N) })
                    .OrderBy(x => x.Center)
                    .Select(x => new[] { x.Body })
                    .ToList();
                Log.Write("Scinder : " + slices.Count + " corps.");
            }
            else
            {
                Log.Write("Scinder a échoué : méthode de secours par intersection booléenne.");
                result.Warnings.Add("La fonction Scinder a échoué : les tranches ont été calculées par intersection booléenne (même résultat géométrique).");
                progress(40, "Méthode de secours : intersection booléenne…");
                slices = SliceByBoolean(copyPart, plan);
                Log.Write("Intersection booléenne : " + slices.Count + " tranches.");
            }

            // On masque les plans de construction dans la copie.
            copy.ClearSelection2(true);
            foreach (Feature f in cutPlanes)
                if (f != baseFeat) f.Select2(true, 0);
            try { copy.BlankRefGeom(); } catch (COMException) { }
            copy.ClearSelection2(true);
            copy.Save3((int)swSaveAsOptions_e.swSaveAsOptions_Silent, ref err, ref warn);

            result.SliceCount = slices.Count;
            if (slices.Count < 2)
                result.Warnings.Add("Une seule tranche a été obtenue.");
            if (slices.Count == 0)
                throw new InvalidOperationException("Aucune tranche n'a pu être calculée. Voir le journal : " + Log.FilePath);

            // Repère « à plat » : le plan choisi devient le plan XY, la normale devient Z.
            var mathUtil = (MathUtility)_app.GetMathUtility();
            MathTransform toFlat = BuildWorldToPlaneTransform(mathUtil, plan);

            var flatGroups = new List<Body2[]>();
            var sizes = new List<double[]>();
            string prefix = SafeName(baseName) + "_Tranche_";
            int digits = Math.Max(2, slices.Count.ToString().Length);

            int oldStlUnits = -1;
            if (o.ExportStl)
            {
                oldStlUnits = _app.GetUserPreferenceIntegerValue((int)swUserPreferenceIntegerValue_e.swExportStlUnits);
                _app.SetUserPreferenceIntegerValue((int)swUserPreferenceIntegerValue_e.swExportStlUnits, (int)swLengthUnit_e.swMM);
            }

            try
            {
                for (int i = 0; i < slices.Count; i++)
                {
                    string num = (i + 1).ToString().PadLeft(digits, '0');
                    progress(50 + 40 * i / slices.Count, "Tranche " + num + " / " + slices.Count + "…");

                    // Copies temporaires posées à plat, coin mini du groupe en (0,0,0).
                    var group = slices[i].Select(b => (Body2)b.Copy()).ToArray();
                    foreach (Body2 b in group) b.ApplyTransform(toFlat);
                    double[] box = UnionBox(group);
                    MathTransform shift = Translation(mathUtil, -box[0], -box[1], -box[2]);
                    foreach (Body2 b in group) b.ApplyTransform(shift);
                    flatGroups.Add(group);
                    sizes.Add(new[] { box[3] - box[0], box[4] - box[1], box[5] - box[2] });
                    Log.Write("Tranche " + num + " : " + group.Length + " corps, " + Mm(box[3] - box[0]) + " x " +
                              Mm(box[4] - box[1]) + " x " + Mm(box[5] - box[2]) + " mm");

                    if (o.SaveParts || o.ExportStl)
                    {
                        string partPath = Path.Combine(runFolder, prefix + num + ".sldprt");
                        string stlPath = Path.Combine(runFolder, prefix + num + ".stl");
                        SaveBodiesAsPart(template, group.Select(b => (Body2)b.Copy()).ToArray(), "Tranche_" + num,
                            o.SaveParts ? partPath : null, o.ExportStl ? stlPath : null, true, result);
                    }
                }

                // --- 2.5 Pannelisation ---------------------------------------------
                if (o.Panelize && flatGroups.Count > 0)
                {
                    progress(92, "Pannelisation…");
                    double gap = Math.Max(0, o.SpacingMm) / 1000.0;
                    double cellW = sizes.Max(s => s[0]) + gap;
                    double cellH = sizes.Max(s => s[1]) + gap;
                    int cols = (int)Math.Ceiling(Math.Sqrt(flatGroups.Count));

                    var placed = new List<Body2>();
                    for (int i = 0; i < flatGroups.Count; i++)
                    {
                        int col = i % cols, row = i / cols;
                        // Grille de gauche à droite puis de haut en bas (Y négatif).
                        MathTransform move = Translation(mathUtil, col * cellW, -row * cellH, 0);
                        foreach (Body2 src in flatGroups[i])
                        {
                            var b = (Body2)src.Copy();
                            b.ApplyTransform(move);
                            placed.Add(b);
                        }
                    }

                    string panelPath = Path.Combine(runFolder, SafeName(baseName) + "_Pannelisation.sldprt");
                    string panelStl = o.ExportStl ? Path.Combine(runFolder, SafeName(baseName) + "_Pannelisation.stl") : null;
                    SaveBodiesAsPart(template, placed.ToArray(), "Tranche_", panelPath, panelStl, false, result);
                    result.PanelPath = panelPath;
                }
            }
            finally
            {
                if (oldStlUnits >= 0)
                    _app.SetUserPreferenceIntegerValue((int)swUserPreferenceIntegerValue_e.swExportStlUnits, oldStlUnits);
            }

            Log.Write("Terminé : " + slices.Count + " tranches, " + result.Files.Count + " fichiers.");
            progress(100, "Terminé : " + slices.Count + " tranches.");
            return result;
        }

        // =====================================================================
        //  OUTILS
        // =====================================================================

        /// <summary>Lit l'origine et les axes d'un plan de référence (repère du plan, normale = Z).</summary>
        public static void ReadPlaneFrame(Feature planeFeat, out Vec3 origin, out Vec3 u, out Vec3 v, out Vec3 n)
        {
            var rp = planeFeat.GetSpecificFeature2() as RefPlane;
            if (rp == null)
                throw new InvalidOperationException("« " + planeFeat.Name + " » n'est pas un plan de référence.");
            var t = rp.Transform;
            var a = (double[])t.ArrayData;
            // ArrayData : [0..8] rotation (lignes = axes X, Y, Z du plan), [9..11] translation, [12] échelle.
            u = new Vec3(a[0], a[1], a[2]).Normalized();
            v = new Vec3(a[3], a[4], a[5]).Normalized();
            n = new Vec3(a[6], a[7], a[8]).Normalized();
            origin = new Vec3(a[9], a[10], a[11]);
        }

        /// <summary>Corps volumiques visibles de la pièce.</summary>
        public static Body2[] GetSolidBodies(PartDoc part)
        {
            var arr = part.GetBodies2((int)swBodyType_e.swSolidBody, true) as object[];
            if (arr == null) return new Body2[0];
            return arr.OfType<Body2>().ToArray();
        }

        /// <summary>Distances signées mini et maxi d'un corps par rapport au plan (O, N).</summary>
        private static void BodyRange(Body2 body, Vec3 o, Vec3 n, out double lo, out double hi)
        {
            double x, y, z;
            body.GetExtremePoint(n.X, n.Y, n.Z, out x, out y, out z);
            hi = n.Dot(new Vec3(x, y, z) - o);
            body.GetExtremePoint(-n.X, -n.Y, -n.Z, out x, out y, out z);
            lo = n.Dot(new Vec3(x, y, z) - o);
        }

        private static double BodyCenter(Body2 body, Vec3 o, Vec3 n)
        {
            double lo, hi;
            BodyRange(body, o, n, out lo, out hi);
            return (lo + hi) / 2.0;
        }

        /// <summary>
        /// Crée un plan décalé de <paramref name="d"/> (signé, le long de plan.N) par rapport au plan de base.
        /// Le sens réel de l'option « Inverser » de SolidWorks dépend du plan : on mesure le résultat
        /// et on corrige une fois pour toutes (_flipInverted) si nécessaire.
        /// </summary>
        private Feature CreateOffsetPlane(ModelDoc2 doc, Feature baseFeat, SlicePlan plan, double d, int index)
        {
            bool flip = (d < 0) ^ _flipInverted;
            Feature f = InsertPlane(doc, baseFeat, Math.Abs(d), flip);
            double actual = MeasureOffset(f, plan);

            if (Math.Abs(actual - d) > 10 * Eps)
            {
                DeleteFeature(doc, f);
                _flipInverted = !_flipInverted;
                f = InsertPlane(doc, baseFeat, Math.Abs(d), !flip);
                actual = MeasureOffset(f, plan);
                if (Math.Abs(actual - d) > 10 * Eps)
                    throw new InvalidOperationException("Impossible de positionner le plan de coupe n°" + index + ".");
            }
            try { f.Name = "Trancheur_Plan_" + index.ToString("000"); } catch (COMException) { }
            Log.Write("Plan " + index + " : décalage voulu " + Mm(d) + " mm, obtenu " + Mm(actual) + " mm (inverser=" + _flipInverted + ")");
            return f;
        }

        private static Feature InsertPlane(ModelDoc2 doc, Feature baseFeat, double dist, bool flip)
        {
            doc.ClearSelection2(true);
            if (!baseFeat.Select2(false, 0))
                throw new InvalidOperationException("Impossible de sélectionner le plan « " + baseFeat.Name + " ».");

            int c = (int)swRefPlaneReferenceConstraints_e.swRefPlaneReferenceConstraint_Distance;
            if (flip) c |= (int)swRefPlaneReferenceConstraints_e.swRefPlaneReferenceConstraint_OptionFlip;

            object rp = doc.FeatureManager.InsertRefPlane(c, dist, 0, 0, 0, 0);
            doc.ClearSelection2(true);
            if (rp == null)
                throw new InvalidOperationException("Échec de la création d'un plan décalé de " + (dist * 1000).ToString("0.###") + " mm.");

            // InsertRefPlane renvoie un RefPlane : la fonction correspondante est la dernière de l'arbre.
            var f = doc.FeatureByPositionReverse(0) as Feature;
            if (f == null || f.GetTypeName2() != "RefPlane")
                throw new InvalidOperationException("Plan décalé créé mais introuvable dans l'arbre.");
            return f;
        }

        private static double MeasureOffset(Feature planeFeat, SlicePlan plan)
        {
            Vec3 o, u, v, n;
            ReadPlaneFrame(planeFeat, out o, out u, out v, out n);
            return plan.N.Dot(o - plan.Origin);
        }

        private static void DeleteFeature(ModelDoc2 doc, Feature f)
        {
            doc.ClearSelection2(true);
            f.Select2(false, 0);
            doc.EditDelete();
            doc.ClearSelection2(true);
        }

        /// <summary>
        /// Fonction Scinder : les plans sont les outils de coupe, tous les corps résultants sont conservés.
        /// Plusieurs variantes de l'API sont essayées (PreSplitBody2/PostSplitBody2 puis PreSplitBody/PostSplitBody).
        /// Le succès est vérifié par le nombre de corps de la pièce, pas seulement par la valeur de retour.
        /// </summary>
        private static bool SplitWithPlanes(ModelDoc2 doc, PartDoc part, List<Feature> planes, int bodiesBefore)
        {
            FeatureManager fm = doc.FeatureManager;
            var sm = (SelectionMgr)doc.SelectionManager;

            Func<bool, object[]> select = useV2 =>
            {
                doc.ClearSelection2(true);
                int okSel = 0;
                foreach (Feature p in planes) if (p.Select2(true, 0)) okSel++;
                Log.Write("Scinder : " + okSel + "/" + planes.Count + " plans sélectionnés (sélection = " +
                          sm.GetSelectedObjectCount2(-1) + ")");
                object res = useV2 ? fm.PreSplitBody2() : fm.PreSplitBody();
                var arr = res as object[];
                Log.Write("Scinder : PreSplitBody" + (useV2 ? "2" : "") + " -> " +
                          (arr == null ? (res == null ? "null" : res.GetType().Name) : arr.Length + " corps"));
                return arr;
            };

            string tmpDir = Path.Combine(Path.GetTempPath(), "Trancheur_split_" + Guid.NewGuid().ToString("N"));
            int featBefore = doc.GetFeatureCount();

            // Les tableaux de corps et d'origines doivent être passés en DispatchWrapper[] (marshaling COM
            // VT_DISPATCH), sinon PostSplitBody renvoie null. Les noms de fichiers vides = corps non enregistrés.
            string[] labels =
            {
                "PostSplitBody2, DispatchWrapper, ConsumeCut=false",
                "PostSplitBody2, DispatchWrapper, ConsumeCut=true",
                "PostSplitBody2, DispatchWrapper, fichiers temporaires",
                "PostSplitBody, DispatchWrapper, ConsumeCut=false",
                "PostSplitBody2, object[], null",
                "PostSplitBody, object[], null"
            };
            for (int attempt = 0; attempt < labels.Length; attempt++)
            {
                try
                {
                    object[] bodies = select(attempt != 3 && attempt != 5);
                    if (bodies == null || bodies.Length < 2) continue;
                    int n = bodies.Length;

                    object bodiesArg, originsArg, pathsArg;
                    if (attempt <= 3)
                    {
                        bodiesArg = bodies.Select(x => new DispatchWrapper(x)).ToArray();
                        originsArg = Enumerable.Range(0, n).Select(x => new DispatchWrapper(null)).ToArray();
                        if (attempt == 2)
                        {
                            Directory.CreateDirectory(tmpDir);
                            pathsArg = Enumerable.Range(0, n).Select(k => Path.Combine(tmpDir, "Corps_" + (k + 1) + ".sldprt")).ToArray();
                        }
                        else
                            pathsArg = Enumerable.Repeat(string.Empty, n).ToArray();
                    }
                    else
                    {
                        bodiesArg = bodies; originsArg = null; pathsArg = null;
                    }
                    bool consume = attempt == 1;
                    bool v2 = attempt != 3 && attempt != 5;

                    object ret = v2
                        ? fm.PostSplitBody2(bodiesArg, consume, originsArg, pathsArg, "")
                        : fm.PostSplitBody(bodiesArg, consume, originsArg, pathsArg);
                    doc.ClearSelection2(true);

                    int after = GetSolidBodies(part).Length;
                    int featAfter = doc.GetFeatureCount();
                    Log.Write("Scinder essai " + (attempt + 1) + " (" + labels[attempt] + ") -> retour " +
                              (ret == null ? "null" : ret.GetType().Name) + ", corps " + bodiesBefore + " -> " + after +
                              ", fonctions " + featBefore + " -> " + featAfter);
                    if (after > bodiesBefore) return true;

                    // Une fonction a été créée sans scinder : on la supprime avant l'essai suivant.
                    if (featAfter > featBefore)
                    {
                        var last = doc.FeatureByPositionReverse(0) as Feature;
                        if (last != null && last.GetTypeName2() != "RefPlane")
                        {
                            Log.Write("Suppression de la fonction inutile " + last.Name + " (" + last.GetTypeName2() + ")");
                            DeleteFeature(doc, last);
                        }
                        featBefore = doc.GetFeatureCount();
                    }
                }
                catch (Exception ex)
                {
                    Log.Write("Scinder essai " + (attempt + 1) + " : exception " + ex.GetType().Name + " : " + ex.Message);
                }
            }
            doc.ClearSelection2(true);
            return false;
        }

        /// <summary>
        /// Méthode de secours : chaque tranche = intersection booléenne (copie temporaire du modèle ∩ pavé).
        /// Les pavés sont orientés dans le repère du plan, entre deux coupes successives.
        /// </summary>
        private List<Body2[]> SliceByBoolean(PartDoc part, SlicePlan plan)
        {
            var modeler = (Modeler)_app.GetModeler();
            Body2[] bodies = GetSolidBodies(part);

            // Étendue de la matière dans le plan (axes U et V).
            double uMin = double.MaxValue, uMax = double.MinValue, vMin = double.MaxValue, vMax = double.MinValue;
            foreach (Body2 b in bodies)
            {
                double lo, hi;
                BodyRange(b, plan.Origin, plan.U, out lo, out hi); uMin = Math.Min(uMin, lo); uMax = Math.Max(uMax, hi);
                BodyRange(b, plan.Origin, plan.V, out lo, out hi); vMin = Math.Min(vMin, lo); vMax = Math.Max(vMax, hi);
            }
            double margin = 0.01 + 0.1 * Math.Max(uMax - uMin, vMax - vMin);
            // Pavé carré : son côté couvre la diagonale, quelle que soit son orientation autour de N.
            double side = Math.Sqrt(Math.Pow(uMax - uMin, 2) + Math.Pow(vMax - vMin, 2)) + 2 * margin;
            double uc = (uMin + uMax) / 2, vc = (vMin + vMax) / 2;

            var bounds = new List<double> { plan.DMin - margin };
            bounds.AddRange(plan.Cuts);
            bounds.Add(plan.DMax + margin);

            var result = new List<Body2[]>();
            for (int i = 0; i + 1 < bounds.Count; i++)
            {
                double a = bounds[i], b = bounds[i + 1];
                // CreateBodyFromBox3 attend le centre de la face de BASE du pavé (et non son centre) :
                // le pavé va de d = a à d = b le long de N.
                Vec3 c = plan.Origin + plan.U * uc + plan.V * vc + plan.N * a;
                double[] dims = { c.X, c.Y, c.Z, plan.N.X, plan.N.Y, plan.N.Z, side, side, b - a };
                Body2 box = modeler.CreateBodyFromBox3(dims);
                if (box == null) { Log.Write("Secours : pavé " + (i + 1) + " non créé."); continue; }

                var pieces = new List<Body2>();
                foreach (Body2 body in bodies)
                {
                    var target = (Body2)body.Copy();
                    var tool = (Body2)box.Copy();
                    int code;
                    var res = target.Operations2((int)swBodyOperationType_e.SWBODYINTERSECT, tool, out code) as object[];
                    if (res != null) pieces.AddRange(res.OfType<Body2>());
                    else if (code != 0) Log.Write("Secours : tranche " + (i + 1) + " code erreur " + code);
                }
                if (pieces.Count > 0) result.Add(pieces.ToArray());
            }
            return result;
        }

        /// <summary>Boîte englobante commune à plusieurs corps [xmin, ymin, zmin, xmax, ymax, zmax].</summary>
        private static double[] UnionBox(IEnumerable<Body2> bodies)
        {
            var r = new[] { double.MaxValue, double.MaxValue, double.MaxValue, double.MinValue, double.MinValue, double.MinValue };
            foreach (Body2 b in bodies)
            {
                var box = (double[])b.GetBodyBox();
                for (int k = 0; k < 3; k++)
                {
                    r[k] = Math.Min(r[k], box[k]);
                    r[k + 3] = Math.Max(r[k + 3], box[k + 3]);
                }
            }
            return r;
        }

        private static string Mm(double meters) => (meters * 1000.0).ToString("0.###");

        /// <summary>Transformation « monde → repère du plan » (le plan devient XY, la normale devient Z).</summary>
        private static MathTransform BuildWorldToPlaneTransform(MathUtility mu, SlicePlan p)
        {
            double[] a =
            {
                p.U.X, p.U.Y, p.U.Z,
                p.V.X, p.V.Y, p.V.Z,
                p.N.X, p.N.Y, p.N.Z,
                p.Origin.X, p.Origin.Y, p.Origin.Z,
                1.0, 0, 0, 0
            };
            var planeToWorld = (MathTransform)mu.CreateTransform(a);
            return (MathTransform)planeToWorld.Inverse();
        }

        private static MathTransform Translation(MathUtility mu, double tx, double ty, double tz)
        {
            double[] a = { 1, 0, 0, 0, 1, 0, 0, 0, 1, tx, ty, tz, 1.0, 0, 0, 0 };
            return (MathTransform)mu.CreateTransform(a);
        }

        /// <summary>
        /// Crée une nouvelle pièce contenant les corps donnés (corps importés, sans lien avec l'original),
        /// l'enregistre en .sldprt et/ou .stl, puis la ferme si demandé.
        /// </summary>
        private void SaveBodiesAsPart(string template, Body2[] bodies, string featPrefix,
                                      string partPath, string stlPath, bool close, SliceResult result)
        {
            var doc = _app.NewDocument(template, 0, 0, 0) as ModelDoc2;
            if (doc == null) throw new InvalidOperationException("Impossible de créer une nouvelle pièce.");
            var part = (PartDoc)doc;

            for (int i = 0; i < bodies.Length; i++)
            {
                var f = part.CreateFeatureFromBody3(bodies[i], false,
                    (int)swCreateFeatureBodyOpts_e.swCreateFeatureBodyCheck) as Feature;
                if (f == null) f = part.CreateFeatureFromBody3(bodies[i], false, 0) as Feature;
                if (f == null) { result.Warnings.Add("Corps non créé dans " + (partPath ?? stlPath)); continue; }
                try
                {
                    f.Name = bodies.Length == 1 ? featPrefix : featPrefix + (i + 1).ToString("00");
                }
                catch (COMException) { }
            }
            doc.ViewZoomtofit2();

            int err = 0, warn = 0;
            if (partPath != null)
            {
                if (doc.Extension.SaveAs(partPath, (int)swSaveAsVersion_e.swSaveAsCurrentVersion,
                        (int)swSaveAsOptions_e.swSaveAsOptions_Silent, null, ref err, ref warn))
                    result.Files.Add(partPath);
                else
                    result.Warnings.Add("Échec d'enregistrement : " + partPath + " (erreur " + err + ")");
            }
            if (stlPath != null)
            {
                // Avec l'option Copy, le document garde son nom .sldprt après l'export STL.
                if (doc.Extension.SaveAs(stlPath, (int)swSaveAsVersion_e.swSaveAsCurrentVersion,
                        (int)(swSaveAsOptions_e.swSaveAsOptions_Silent | swSaveAsOptions_e.swSaveAsOptions_Copy),
                        null, ref err, ref warn))
                    result.Files.Add(stlPath);
                else
                    result.Warnings.Add("Échec de l'export STL : " + stlPath + " (erreur " + err + ")");
            }

            if (close) _app.QuitDoc(doc.GetTitle());
        }

        private static string GetBaseName(ModelDoc2 doc)
        {
            string path = doc.GetPathName();
            if (!string.IsNullOrEmpty(path)) return Path.GetFileNameWithoutExtension(path);
            string title = doc.GetTitle() ?? "Piece";
            return title.EndsWith(".sldprt", StringComparison.OrdinalIgnoreCase)
                ? title.Substring(0, title.Length - 7) : title;
        }

        private static string SafeName(string s)
        {
            foreach (char c in Path.GetInvalidFileNameChars()) s = s.Replace(c, '_');
            return string.IsNullOrWhiteSpace(s) ? "Piece" : s.Trim();
        }
    }
}
