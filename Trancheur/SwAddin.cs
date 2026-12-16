// Trancheur - complément SolidWorks 2021 à 2025
// Point d'entrée du complément : connexion à SolidWorks, création des onglets
// (un onglet dans le Manager Pane, à gauche, pour chaque pièce)
// et enregistrement COM / registre.
// Phoebus du F.L.A.L.

using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;
using SolidWorks.Interop.swpublished;

namespace Trancheur
{
    [ComVisible(true)]
    [Guid(SwAddin.AddinGuid)]
    [ProgId("Trancheur.SwAddin")]
    public class SwAddin : ISwAddin
    {
        public const string AddinGuid = "7A3C6B1B-EEBF-486C-AFAD-BC857627E5CA";
        private const string Title = "Trancheur";
        private const string Description = "Découpe une pièce en tranches (Scinder), sauvegarde et pannelisation - Phoebus du F.L.A.L.";

        /// <summary>Instance active (l'interface l'utilise pour rafraîchir les onglets après un tranchage).</summary>
        internal static SwAddin Instance;

        private ISldWorks _app;
        private SldWorks _appEvents;
        private string _icon;

        /// <summary>Un onglet du Manager Pane par pièce ouverte.</summary>
        private class DocTab
        {
            public ModelDoc2 Doc;
            public PartDoc Part;
            public FeatMgrView View;
            public TaskPaneControl Control;
            public DPartDocEvents_DestroyNotify2EventHandler OnDestroy;
        }
        private readonly List<DocTab> _tabs = new List<DocTab>();

        // ------------------------------------------------------------------
        //  ISwAddin
        // ------------------------------------------------------------------

        public bool ConnectToSW(object ThisSW, int Cookie)
        {
            Log.Write("=== ConnectToSW (version " + typeof(SwAddin).Assembly.GetName().Version + ")");
            try
            {
                _app = (ISldWorks)ThisSW;
                Instance = this;
                Log.Write("SolidWorks " + _app.RevisionNumber());
                _icon = IconFactory.EnsureTaskPaneIcon();
                Log.Write("Icône : " + _icon);
            }
            catch (Exception ex)
            {
                Fail("initialisation", ex);
                return false;
            }

            // 1. Onglet dans le Manager Pane (à gauche, à côté de l'arbre de création) pour chaque pièce.
            try
            {
                _appEvents = (SldWorks)_app;
                _appEvents.ActiveModelDocChangeNotify += OnDocEvent;
                _appEvents.FileNewNotify2 += OnFileNew;
                _appEvents.DocumentLoadNotify2 += OnDocLoad;
                EnsureTabs();
                Log.Write("Événements Manager Pane branchés.");
            }
            catch (Exception ex)
            {
                Fail("onglet du Manager Pane", ex);
            }

            return true;
        }

        public bool DisconnectFromSW()
        {
            Log.Write("DisconnectFromSW");
            try
            {
                if (_appEvents != null)
                {
                    _appEvents.ActiveModelDocChangeNotify -= OnDocEvent;
                    _appEvents.FileNewNotify2 -= OnFileNew;
                    _appEvents.DocumentLoadNotify2 -= OnDocLoad;
                }
            }
            catch (Exception) { }
            _appEvents = null;

            foreach (DocTab t in _tabs.ToArray()) RemoveTab(t);

            Instance = null;
            _app = null;

            GC.Collect();
            GC.WaitForPendingFinalizers();
            return true;
        }

        private static void Fail(string step, Exception ex)
        {
            Log.Write("ERREUR (" + step + ") : " + ex);
            MessageBox.Show("Trancheur : erreur pendant « " + step + " ».\n\n" + ex.Message +
                            "\n\nDétails dans : " + Log.FilePath,
                "Trancheur", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }

        // ------------------------------------------------------------------
        //  Onglets du Manager Pane (un par pièce)
        // ------------------------------------------------------------------

        private int OnDocEvent() { EnsureTabs(); return 0; }
        private int OnFileNew(object newDoc, int docType, string templateName) { EnsureTabs(); return 0; }
        private int OnDocLoad(string docTitle, string docPath) { EnsureTabs(); return 0; }

        /// <summary>Ajoute l'onglet Trancheur à chaque pièce visible qui n'en a pas encore.</summary>
        internal void EnsureTabs()
        {
            if (_app == null || SliceEngine.Running) return;
            try
            {
                var doc = _app.GetFirstDocument() as ModelDoc2;
                while (doc != null)
                {
                    if (doc.GetType() == (int)swDocumentTypes_e.swDocPART && doc.Visible && FindTab(doc) == null)
                        AddTab(doc);
                    doc = doc.GetNext() as ModelDoc2;
                }
            }
            catch (Exception ex)
            {
                Log.Write("EnsureTabs : " + ex);
            }
        }

        private DocTab FindTab(ModelDoc2 doc)
        {
            foreach (DocTab t in _tabs)
                if (ReferenceEquals(t.Doc, doc)) return t;
            return null;
        }

        private void AddTab(ModelDoc2 doc)
        {
            var tab = new DocTab { Doc = doc, Part = (PartDoc)doc };
            tab.Control = new TaskPaneControl();
            tab.Control.CreateControl();

            ModelViewManager mvm = doc.ModelViewManager;
            tab.View = mvm.CreateFeatureMgrWindowFromHandlex64(_icon, tab.Control.Handle.ToInt64(),
                "Trancheur", (int)swFeatMgrPane_e.swFeatMgrPaneBottom) as FeatMgrView;
            if (tab.View == null)
            {
                Log.Write("CreateFeatureMgrWindowFromHandlex64 a renvoyé null pour " + doc.GetTitle());
                tab.Control.Dispose();
                return;
            }

            tab.Control.Initialize(_app, doc);
            tab.OnDestroy = destroyType => { RemoveTab(tab); return 0; };
            tab.Part.DestroyNotify2 += tab.OnDestroy;
            _tabs.Add(tab);
            Log.Write("Onglet Manager Pane ajouté : " + doc.GetTitle());
        }

        private void RemoveTab(DocTab tab)
        {
            try { if (tab.OnDestroy != null) tab.Part.DestroyNotify2 -= tab.OnDestroy; } catch (Exception) { }
            try { tab.Control?.Shutdown(); } catch (Exception) { }
            try { tab.View?.DeleteView(); } catch (Exception) { }
            _tabs.Remove(tab);
        }

        // ------------------------------------------------------------------
        //  Enregistrement (appelé par regasm /codebase)
        // ------------------------------------------------------------------

        [ComRegisterFunction]
        public static void RegisterFunction(Type t)
        {
            if (t != typeof(SwAddin)) return;
            string guid = "{" + AddinGuid + "}";
            try
            {
                using (RegistryKey k = Registry.LocalMachine.CreateSubKey(@"SOFTWARE\SolidWorks\Addins\" + guid))
                {
                    k.SetValue(null, 1, RegistryValueKind.DWord);   // 1 = actif dans la liste des compléments
                    k.SetValue("Description", Description);
                    k.SetValue("Title", Title);
                }
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey(@"Software\SolidWorks\AddInsStartup\" + guid))
                {
                    k.SetValue(null, 1, RegistryValueKind.DWord);   // 1 = chargé au démarrage
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine("Trancheur : erreur d'enregistrement (lancez en administrateur) : " + ex.Message);
                throw;
            }
        }

        [ComUnregisterFunction]
        public static void UnregisterFunction(Type t)
        {
            if (t != typeof(SwAddin)) return;
            string guid = "{" + AddinGuid + "}";
            try
            {
                Registry.LocalMachine.DeleteSubKeyTree(@"SOFTWARE\SolidWorks\Addins\" + guid, false);
                Registry.CurrentUser.DeleteSubKeyTree(@"Software\SolidWorks\AddInsStartup\" + guid, false);
            }
            catch (Exception ex)
            {
                Console.WriteLine("Trancheur : erreur de désenregistrement : " + ex.Message);
            }
        }
    }
}
