// Trancheur - complément SolidWorks
// Journal de diagnostic : %TEMP%\Trancheur_log.txt
// Phoebus du F.L.A.L.

using System;
using System.IO;

namespace Trancheur
{
    internal static class Log
    {
        public static readonly string FilePath = Path.Combine(Path.GetTempPath(), "Trancheur_log.txt");

        public static void Write(string message)
        {
            try
            {
                // On repart d'un fichier neuf s'il dépasse 1 Mo.
                var fi = new FileInfo(FilePath);
                if (fi.Exists && fi.Length > 1024 * 1024) fi.Delete();
                File.AppendAllText(FilePath, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + message + Environment.NewLine);
            }
            catch (Exception) { }
        }
    }
}
