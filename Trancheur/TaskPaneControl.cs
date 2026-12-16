// Trancheur - complément SolidWorks
// Interface de l'onglet du Task Pane (WinForms, construite par code : pas de fichier Designer).
// Phoebus du F.L.A.L.

using System;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;

namespace Trancheur
{
    // Contrôle affiché dans l'onglet du Manager Pane. Il n'est plus enregistré en COM (ComVisible false) :
    // l'ancien CLSID {238DFB40-7369-4934-8AC6-8B30DFF729CD} est supprimé par install.bat / desinstall.bat.
    [ComVisible(false)]
    public class TaskPaneControl : UserControl
    {
        public const string ControlProgId = "Trancheur.TaskPaneControl";
        private const string SettingsKey = @"Software\Trancheur";

        private ISldWorks _app;
        private SldWorks _appEvents;
        private PartDoc _hookedPart;
        private ModelDoc2 _boundDoc;   // non null : panneau attaché à une pièce (Manager Pane)

        /// <summary>Document sur lequel travaille ce panneau.</summary>
        private ModelDoc2 CurrentDoc => _boundDoc ?? (_app?.ActiveDoc as ModelDoc2);

        // État de la sélection
        private string _planeName;
        private bool _reverse;
        private bool _busy;   // pendant le tranchage, on ignore les changements de document

        // Contrôles
        private Label _lblPart, _lblPlane, _lblDirection, _lblPreview, _lblStatus;
        private Button _btnPickPlane, _btnReverse, _btnPreview, _btnBrowse, _btnRun;
        private RadioButton _rbThickness, _rbCount;
        private NumericUpDown _numThickness, _numCount, _numSpacing;
        private TextBox _txtFolder;
        private CheckBox _chkSaveParts, _chkStl, _chkPanel;
        private ProgressBar _progress;

        public TaskPaneControl()
        {
            BuildUi();
            LoadSettings();
        }

        // ==================================================================
        //  Initialisation / fermeture
        // ==================================================================

        /// <summary>
        /// Initialise le panneau.
        /// boundDoc = null : panneau global (volet des tâches) qui suit le document actif.
        /// boundDoc = pièce : panneau propre à cette pièce (onglet du Manager Pane, à gauche).
        /// </summary>
        public void Initialize(ISldWorks app, ModelDoc2 boundDoc = null)
        {
            _app = app;
            _boundDoc = boundDoc;
            if (boundDoc != null)
            {
                _lblPart.Text = "Pièce : " + boundDoc.GetTitle();
                HookPart(boundDoc);
                PickPlaneFromSelection(false);
                return;
            }
            try
            {
                _appEvents = (SldWorks)app;
                _appEvents.ActiveDocChangeNotify += OnActiveDocChange;
                _appEvents.ActiveModelDocChangeNotify += OnActiveDocChange;
            }
            catch (Exception) { _appEvents = null; }
            OnActiveDocChange();
        }

        public void Shutdown()
        {
            SaveSettings();
            UnhookPart();
            if (_appEvents != null)
            {
                try
                {
                    _appEvents.ActiveDocChangeNotify -= OnActiveDocChange;
                    _appEvents.ActiveModelDocChangeNotify -= OnActiveDocChange;
                }
                catch (Exception) { }
                _appEvents = null;
            }
            _boundDoc = null;
            _app = null;
        }

        // ==================================================================
        //  Construction de l'interface
        // ==================================================================

        private void BuildUi()
        {
            SuspendLayout();
            AutoScroll = true;
            BackColor = SystemColors.Window;
            Font = new Font("Segoe UI", 9f);

            var root = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                ColumnCount = 1,
                Padding = new Padding(6)
            };
            root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

            var title = new Label
            {
                Text = "Trancheur",
                Font = new Font("Segoe UI", 13f, FontStyle.Bold),
                ForeColor = Color.FromArgb(20, 60, 140),
                AutoSize = true,
                Margin = new Padding(3, 3, 3, 6)
            };
            root.Controls.Add(title);

            // ---- 1. Pièce et plan ------------------------------------------
            var g1 = NewGroup("1. Pièce et plan de référence", out var p1);
            _lblPart = NewInfoLabel("Pièce : (aucune)");
            _lblPlane = NewInfoLabel("Plan : (aucun) - sélectionnez un plan dans l'arbre ou la zone graphique");
            _btnPickPlane = NewButton("Utiliser le plan sélectionné", (s, e) => PickPlaneFromSelection(true));
            _btnReverse = NewButton("Inverser le sens", (s, e) => { _reverse = !_reverse; UpdateDirectionLabel(); ClearPreview(); });
            _lblDirection = NewInfoLabel("");
            p1.Controls.AddRange(new Control[] { _lblPart, _lblPlane, _btnPickPlane, _btnReverse, _lblDirection });
            root.Controls.Add(g1);

            // ---- 2. Tranches ------------------------------------------------
            var g2 = NewGroup("2. Tranches", out var p2);
            _rbThickness = new RadioButton { Text = "Hauteur de tranche (mm)", AutoSize = true, Checked = true };
            _numThickness = new NumericUpDown { DecimalPlaces = 2, Minimum = 0.01m, Maximum = 100000m, Value = 5m, Increment = 0.5m, Width = 110 };
            _rbCount = new RadioButton { Text = "Nombre de tranches", AutoSize = true };
            _numCount = new NumericUpDown { DecimalPlaces = 0, Minimum = 2, Maximum = SliceEngine.MaxSlices, Value = 10, Width = 110 };
            _rbThickness.CheckedChanged += (s, e) => { UpdateModeState(); ClearPreview(); };
            _numThickness.ValueChanged += (s, e) => ClearPreview();
            _numCount.ValueChanged += (s, e) => ClearPreview();
            _btnPreview = NewButton("Calculer l'aperçu", (s, e) => RunPreview());
            _lblPreview = NewInfoLabel("");
            p2.Controls.AddRange(new Control[] { _rbThickness, _numThickness, _rbCount, _numCount, _btnPreview, _lblPreview });
            root.Controls.Add(g2);

            // ---- 3. Sortie --------------------------------------------------
            var g3 = NewGroup("3. Sauvegarde", out var p3);
            p3.Controls.Add(new Label { Text = "Dossier de sortie :", AutoSize = true });
            _txtFolder = new TextBox { Width = 220, Anchor = AnchorStyles.Left | AnchorStyles.Right };
            _btnBrowse = NewButton("Parcourir…", (s, e) => BrowseFolder());
            _chkSaveParts = new CheckBox { Text = "Enregistrer chaque tranche (.sldprt)", AutoSize = true, Checked = true };
            _chkStl = new CheckBox { Text = "Exporter chaque tranche en STL", AutoSize = true, Checked = true };
            _chkPanel = new CheckBox { Text = "Pannelisation (tranches à plat en grille)", AutoSize = true, Checked = true };
            var spacingRow = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(16, 0, 0, 0) };
            spacingRow.Controls.Add(new Label { Text = "Espacement (mm) :", AutoSize = true, Margin = new Padding(0, 6, 3, 0) });
            _numSpacing = new NumericUpDown { DecimalPlaces = 1, Minimum = 0, Maximum = 10000, Value = 10, Width = 80 };
            spacingRow.Controls.Add(_numSpacing);
            _chkPanel.CheckedChanged += (s, e) => _numSpacing.Enabled = _chkPanel.Checked;
            p3.Controls.AddRange(new Control[] { _txtFolder, _btnBrowse, _chkSaveParts, _chkStl, _chkPanel, spacingRow });
            root.Controls.Add(g3);

            // ---- 4. Lancement -----------------------------------------------
            _btnRun = new Button
            {
                Text = "TRANCHER",
                Font = new Font("Segoe UI", 11f, FontStyle.Bold),
                Height = 40,
                Dock = DockStyle.Fill,
                BackColor = Color.FromArgb(20, 60, 140),
                ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat,
                Margin = new Padding(3, 8, 3, 3)
            };
            _btnRun.Click += (s, e) => RunSlicing();
            root.Controls.Add(_btnRun);

            _progress = new ProgressBar { Dock = DockStyle.Fill, Height = 18, Minimum = 0, Maximum = 100 };
            root.Controls.Add(_progress);
            _lblStatus = NewInfoLabel("Prêt.");
            root.Controls.Add(_lblStatus);

            root.Controls.Add(new Label
            {
                Text = "Phoebus du F.L.A.L.",
                AutoSize = true,
                ForeColor = Color.Gray,
                Font = new Font("Segoe UI", 8f, FontStyle.Italic),
                Margin = new Padding(3, 10, 3, 3)
            });

            Controls.Add(root);
            UpdateModeState();
            UpdateDirectionLabel();
            ResumeLayout(true);
        }

        private static GroupBox NewGroup(string text, out FlowLayoutPanel inner)
        {
            var g = new GroupBox
            {
                Text = text,
                Dock = DockStyle.Fill,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink,
                Padding = new Padding(6),
                Margin = new Padding(3, 3, 3, 6)
            };
            inner = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                FlowDirection = FlowDirection.TopDown,
                WrapContents = false,
                AutoSize = true,
                AutoSizeMode = AutoSizeMode.GrowAndShrink
            };
            g.Controls.Add(inner);
            return g;
        }

        private static Label NewInfoLabel(string text) =>
            new Label { Text = text, AutoSize = true, MaximumSize = new Size(260, 0), Margin = new Padding(3, 3, 3, 3) };

        private static Button NewButton(string text, EventHandler click)
        {
            var b = new Button { Text = text, AutoSize = true, MinimumSize = new Size(180, 26) };
            b.Click += click;
            return b;
        }

        private void UpdateModeState()
        {
            _numThickness.Enabled = _rbThickness.Checked;
            _numCount.Enabled = !_rbThickness.Checked;
        }

        private void UpdateDirectionLabel()
        {
            _lblDirection.Text = _reverse
                ? "Sens : opposé à la normale du plan (inversé)"
                : "Sens : normale du plan";
        }

        private void ClearPreview() { _lblPreview.Text = ""; }

        // ==================================================================
        //  Événements SolidWorks : document actif et sélection
        // ==================================================================

        private int OnActiveDocChange()
        {
            if (_busy || _boundDoc != null) return 0;
            try
            {
                UnhookPart();
                var doc = CurrentDoc;
                if (doc != null && doc.GetType() == (int)swDocumentTypes_e.swDocPART)
                {
                    _lblPart.Text = "Pièce : " + doc.GetTitle();
                    HookPart(doc);
                }
                else
                {
                    _lblPart.Text = doc == null ? "Pièce : (aucune)" : "Pièce : le document actif n'est pas une pièce";
                }
                // Le plan mémorisé n'est plus valable si on change de document.
                _planeName = null;
                _lblPlane.Text = "Plan : (aucun) - sélectionnez un plan dans l'arbre ou la zone graphique";
                ClearPreview();
            }
            catch (Exception) { }
            return 0;
        }

        private int OnUserSelection()
        {
            if (_busy) return 0;
            try { PickPlaneFromSelection(false); } catch (Exception) { }
            return 0;
        }

        private void HookPart(ModelDoc2 doc)
        {
            UnhookPart();
            var part = doc as PartDoc;
            if (part == null) return;
            try
            {
                part.UserSelectionPostNotify += OnUserSelection;
                _hookedPart = part;
            }
            catch (Exception ex) { Log.Write("HookPart : " + ex.Message); }
        }

        private void UnhookPart()
        {
            if (_hookedPart == null) return;
            try { _hookedPart.UserSelectionPostNotify -= OnUserSelection; } catch (Exception) { }
            _hookedPart = null;
        }

        /// <summary>Lit la sélection courante : si c'est un plan de référence, il devient le plan de tranchage.</summary>
        private void PickPlaneFromSelection(bool showErrors)
        {
            var doc = CurrentDoc;
            if (doc == null || doc.GetType() != (int)swDocumentTypes_e.swDocPART)
            {
                if (showErrors) Warn("Ouvrez une pièce (.sldprt) puis sélectionnez un plan.");
                return;
            }
            var sm = (SelectionMgr)doc.SelectionManager;
            int n = sm.GetSelectedObjectCount2(-1);
            for (int i = 1; i <= n; i++)
            {
                if (sm.GetSelectedObjectType3(i, -1) != (int)swSelectType_e.swSelDATUMPLANES) continue;
                var feat = sm.GetSelectedObject6(i, -1) as Feature;
                if (feat == null) continue;
                _planeName = feat.Name;
                _lblPart.Text = "Pièce : " + doc.GetTitle();
                _lblPlane.Text = "Plan : " + _planeName;
                ClearPreview();
                return;
            }
            if (showErrors) Warn("Sélectionnez un plan de référence (arbre de création ou zone graphique).");
        }

        // ==================================================================
        //  Actions
        // ==================================================================

        private SliceOptions ReadOptions()
        {
            return new SliceOptions
            {
                PlaneName = _planeName,
                Reverse = _reverse,
                UseThickness = _rbThickness.Checked,
                ThicknessMm = (double)_numThickness.Value,
                Count = (int)_numCount.Value,
                OutputFolder = _txtFolder.Text.Trim(),
                SaveParts = _chkSaveParts.Checked,
                ExportStl = _chkStl.Checked,
                Panelize = _chkPanel.Checked,
                SpacingMm = (double)_numSpacing.Value
            };
        }

        private void RunPreview()
        {
            try
            {
                var doc = CurrentDoc;
                SlicePlan plan = SliceEngine.ComputePlan(doc, ReadOptions());
                var sb = new StringBuilder();
                sb.AppendLine("Étendue du modèle : " + Mm(plan.DMin) + " à " + Mm(plan.DMax) + " mm du plan");
                sb.AppendLine("Nombre de tranches : " + plan.SliceCount);
                sb.AppendLine("Épaisseur : " + Mm(plan.Thickness) + " mm");
                double last = plan.Cuts.Count > 0 ? plan.DMax - plan.Cuts[plan.Cuts.Count - 1] : plan.DMax - plan.DMin;
                if (_rbThickness.Checked && Math.Abs(last - plan.Thickness) > 1e-6)
                    sb.AppendLine("Dernière tranche : " + Mm(last) + " mm");
                if (plan.MaterialBehind)
                    sb.AppendLine("⚠ De la matière se trouve derrière le plan : elle est aussi tranchée.");
                _lblPreview.Text = sb.ToString().TrimEnd();
            }
            catch (Exception ex)
            {
                _lblPreview.Text = "";
                Warn(ex.Message);
            }
        }

        private void BrowseFolder()
        {
            using (var dlg = new FolderBrowserDialog())
            {
                dlg.Description = "Dossier où enregistrer les tranches";
                dlg.ShowNewFolderButton = true;
                if (Directory.Exists(_txtFolder.Text)) dlg.SelectedPath = _txtFolder.Text;
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    _txtFolder.Text = dlg.SelectedPath;
                    SaveSettings();
                }
            }
        }

        private void RunSlicing()
        {
            var doc = CurrentDoc;
            SliceOptions o = ReadOptions();

            if (string.IsNullOrEmpty(o.OutputFolder)) { BrowseFolder(); o.OutputFolder = _txtFolder.Text.Trim(); }
            if (string.IsNullOrEmpty(o.OutputFolder)) return;

            SlicePlan plan;
            try { plan = SliceEngine.ComputePlan(doc, o); }
            catch (Exception ex) { Warn(ex.Message); return; }

            if (plan.SliceCount > 100 &&
                MessageBox.Show(this, plan.SliceCount + " tranches vont être créées. Cela peut être long. Continuer ?",
                    "Trancheur", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                return;

            SaveSettings();
            SetBusy(true);
            bool oldCmd = _app.CommandInProgress;
            try
            {
                _app.CommandInProgress = true;  // accélère les appels API successifs
                SliceEngine.Running = true;
                var engine = new SliceEngine(_app);
                SliceResult r = engine.Run(doc, o, (pct, msg) =>
                {
                    _progress.Value = Math.Max(0, Math.Min(100, pct));
                    _lblStatus.Text = msg;
                    _progress.Refresh();
                    _lblStatus.Refresh();
                });

                var sb = new StringBuilder();
                sb.AppendLine(r.SliceCount + " tranches créées.");
                sb.AppendLine("Dossier : " + r.RunFolder);
                sb.AppendLine(r.Files.Count + " fichier(s) enregistré(s).");
                if (r.Warnings.Count > 0)
                {
                    sb.AppendLine();
                    sb.AppendLine("Avertissements :");
                    foreach (string w in r.Warnings) sb.AppendLine(" - " + w);
                }
                _lblStatus.Text = "Terminé : " + r.SliceCount + " tranches.";
                MessageBox.Show(this, sb.ToString(), "Trancheur", MessageBoxButtons.OK,
                    r.Warnings.Count > 0 ? MessageBoxIcon.Warning : MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                Log.Write("Tranchage : " + ex);
                _lblStatus.Text = "Erreur.";
                Warn("Le tranchage a échoué :\n" + ex.Message);
            }
            finally
            {
                SliceEngine.Running = false;
                _app.CommandInProgress = oldCmd;
                SetBusy(false);
                SwAddin.Instance?.EnsureTabs();   // onglet pour la copie et la pièce pannelisée
                if (_boundDoc == null) OnActiveDocChange();   // le document actif a changé (pièce pannelisée ou copie)
            }
        }

        private void SetBusy(bool busy)
        {
            _busy = busy;
            _btnRun.Enabled = !busy;
            _btnPreview.Enabled = !busy;
            _btnPickPlane.Enabled = !busy;
            _btnReverse.Enabled = !busy;
            Cursor = busy ? Cursors.WaitCursor : Cursors.Default;
            if (!busy) _progress.Value = 0;
        }

        private void Warn(string msg) =>
            MessageBox.Show(this, msg, "Trancheur", MessageBoxButtons.OK, MessageBoxIcon.Warning);

        private static string Mm(double meters) => (meters * 1000.0).ToString("0.###");

        // ==================================================================
        //  Réglages mémorisés (HKCU\Software\Trancheur)
        // ==================================================================

        private void LoadSettings()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(SettingsKey))
                {
                    if (k == null) return;
                    _txtFolder.Text = k.GetValue("Folder", "") as string ?? "";
                    _chkSaveParts.Checked = (k.GetValue("SaveParts", "1") as string) == "1";
                    _chkStl.Checked = (k.GetValue("Stl", "1") as string) == "1";
                    _chkPanel.Checked = (k.GetValue("Panel", "1") as string) == "1";
                    decimal v;
                    if (decimal.TryParse(k.GetValue("Spacing", "10") as string, System.Globalization.NumberStyles.Any,
                            System.Globalization.CultureInfo.InvariantCulture, out v))
                        _numSpacing.Value = Math.Max(_numSpacing.Minimum, Math.Min(_numSpacing.Maximum, v));
                }
            }
            catch (Exception) { }
        }

        private void SaveSettings()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey(SettingsKey))
                {
                    k.SetValue("Folder", _txtFolder.Text.Trim());
                    k.SetValue("SaveParts", _chkSaveParts.Checked ? "1" : "0");
                    k.SetValue("Stl", _chkStl.Checked ? "1" : "0");
                    k.SetValue("Panel", _chkPanel.Checked ? "1" : "0");
                    k.SetValue("Spacing", _numSpacing.Value.ToString(System.Globalization.CultureInfo.InvariantCulture));
                }
            }
            catch (Exception) { }
        }
    }
}
