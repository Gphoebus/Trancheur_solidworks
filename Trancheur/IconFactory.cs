// Trancheur - complément SolidWorks
// Génère l'icône de l'onglet (BMP 16x18, 24 bits) au premier lancement :
// pas de fichier image à déployer, la DLL reste autonome.
// Phoebus du F.L.A.L.

using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;

namespace Trancheur
{
    internal static class IconFactory
    {
        public static string EnsureTaskPaneIcon()
        {
            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Trancheur");
            Directory.CreateDirectory(dir);
            string path = Path.Combine(dir, "trancheur_16x18.bmp");
            if (File.Exists(path)) return path;

            using (var bmp = new Bitmap(16, 18, PixelFormat.Format24bppRgb))
            using (var g = Graphics.FromImage(bmp))
            {
                g.Clear(Color.White);
                // Pile de tranches : 5 lamelles décalées, du bleu foncé au bleu clair.
                Color[] colors =
                {
                    Color.FromArgb(20, 60, 140), Color.FromArgb(40, 90, 170), Color.FromArgb(60, 120, 200),
                    Color.FromArgb(90, 150, 220), Color.FromArgb(130, 180, 235)
                };
                for (int i = 0; i < colors.Length; i++)
                {
                    using (var b = new SolidBrush(colors[i]))
                        g.FillRectangle(b, 1 + (i % 2), 2 + i * 3, 13, 2);
                }
                bmp.Save(path, ImageFormat.Bmp);
            }
            return path;
        }
    }
}
