using System;
using System.IO;

namespace PhysioVR.Storage
{
    /// <summary>Finds the data folder. The installer writes datapath.txt next to the app if the user chose another one.</summary>
    public static class DataRoot
    {
        public static string Resolve(string appDirectory)
        {
            string file = string.IsNullOrEmpty(appDirectory) ? null : Path.Combine(appDirectory, "datapath.txt");
            if (file != null && File.Exists(file))
            {
                foreach (string line in File.ReadAllLines(file))
                {
                    string path = line.Trim();
                    if (path.Length == 0) continue;
                    if (IsAbsolute(path)) return path;
                    break;
                }
            }
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "PhysioVR", "Data");
        }

        // "C:folder" and "\folder" depend on the current drive or folder, so they do not count.
        static bool IsAbsolute(string path) =>
            path.IndexOfAny(Path.GetInvalidPathChars()) < 0 && Path.IsPathFullyQualified(path);
    }
}
