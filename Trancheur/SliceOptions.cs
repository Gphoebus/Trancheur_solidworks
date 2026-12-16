// Trancheur - complément SolidWorks
// Paramètres saisis dans l'onglet et plan de découpe calculé.
// Phoebus du F.L.A.L.

using System.Collections.Generic;

namespace Trancheur
{
    /// <summary>Paramètres choisis par l'utilisateur dans l'onglet Trancheur.</summary>
    public class SliceOptions
    {
        /// <summary>Nom (dans l'arbre de création) du plan de référence choisi.</summary>
        public string PlaneName;

        /// <summary>true = on tranche dans le sens opposé à la normale du plan.</summary>
        public bool Reverse;

        /// <summary>true = mode « hauteur de tranche », false = mode « nombre de tranches ».</summary>
        public bool UseThickness = true;

        /// <summary>Hauteur d'une tranche en millimètres (mode hauteur).</summary>
        public double ThicknessMm = 5.0;

        /// <summary>Nombre de tranches souhaité (mode nombre).</summary>
        public int Count = 10;

        /// <summary>Dossier de sortie choisi par l'utilisateur.</summary>
        public string OutputFolder;

        /// <summary>Enregistrer chaque tranche dans une pièce .sldprt.</summary>
        public bool SaveParts = true;

        /// <summary>Exporter chaque tranche en STL.</summary>
        public bool ExportStl = true;

        /// <summary>Créer une pièce où toutes les tranches sont posées à plat en grille.</summary>
        public bool Panelize = true;

        /// <summary>Espacement entre les tranches dans la pannelisation (mm).</summary>
        public double SpacingMm = 10.0;
    }

    /// <summary>Résultat du calcul préalable : repère du plan, étendue du modèle et positions des coupes.</summary>
    public class SlicePlan
    {
        /// <summary>Origine du plan (m).</summary>
        public Vec3 Origin;
        /// <summary>Axes du repère du plan : U et V dans le plan, N = normale (sens de tranchage).</summary>
        public Vec3 U, V, N;

        /// <summary>Distance signée mini / maxi de la matière par rapport au plan, le long de N (m).</summary>
        public double DMin, DMax;

        /// <summary>Épaisseur théorique d'une tranche (m).</summary>
        public double Thickness;

        /// <summary>Distances signées des plans de coupe, le long de N (m), triées.</summary>
        public List<double> Cuts = new List<double>();

        public int SliceCount => Cuts.Count + 1;

        /// <summary>Vrai si de la matière se trouve « derrière » le plan choisi.</summary>
        public bool MaterialBehind => DMin < -SliceEngine.Eps;
    }
}
