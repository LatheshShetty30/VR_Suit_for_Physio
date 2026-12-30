using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;

namespace PhysioVR.Storage
{
    public static class Backup
    {
        static readonly string[] Folders = { "identity", "sessions", "settings" };

        /// <summary>Copies the data into a new zip file and returns its path. The patient file stays encrypted inside it.</summary>
        public static string Zip(string dataRoot, string destinationFolder)
        {
            string root = Path.GetFullPath(dataRoot).TrimEnd('\\', '/') + Path.DirectorySeparatorChar;
            string destination = Path.GetFullPath(destinationFolder).TrimEnd('\\', '/') + Path.DirectorySeparatorChar;
            var files = new List<string>();
            foreach (string name in Folders)
            {
                string folder = root + name;
                if (destination.StartsWith(folder + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                    throw new ArgumentException("Choose a folder outside " + name + ".");
                if (Directory.Exists(folder)) files.AddRange(Directory.GetFiles(folder, "*", SearchOption.AllDirectories));
            }

            Directory.CreateDirectory(destination);
            string stem = destination + "PhysioVR-backup-" + DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
            string path = stem + ".zip";
            for (int i = 2; File.Exists(path); i++) path = stem + "-" + i + ".zip";

            string temporary = path + ".tmp"; // an unfinished backup must not look like a good one
            try
            {
                using (var stream = new FileStream(temporary, FileMode.Create, FileAccess.ReadWrite, FileShare.None))
                {
                    using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, true))
                    {
                        foreach (string file in files)
                        {
                            if (file.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase)) continue;
                            // ReadWrite sharing, so that a running session's open files can be copied too.
                            using (var source = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                            using (Stream entry = zip.CreateEntry(file.Substring(root.Length).Replace('\\', '/')).Open())
                                source.CopyTo(entry);
                        }
                    }
                    stream.Flush(true);
                }
                File.Move(temporary, path);
                return path;
            }
            catch
            {
                File.Delete(temporary);
                throw;
            }
        }
    }
}
