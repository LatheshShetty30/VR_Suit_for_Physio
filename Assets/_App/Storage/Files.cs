using System;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using Newtonsoft.Json;

namespace PhysioVR.Storage
{
    /// <summary>File and JSON helpers shared by the storage classes.</summary>
    static class Files
    {
        public static readonly Encoding Utf8 = new UTF8Encoding(false);

        // A fixed serializer, so global JsonConvert.DefaultSettings cannot change the file format.
        public static string ToJson(object value, string dateFormat = null)
        {
            var settings = new JsonSerializerSettings { Formatting = Formatting.Indented };
            if (dateFormat != null) settings.DateFormatString = dateFormat;
            var text = new StringWriter(System.Globalization.CultureInfo.InvariantCulture);
            JsonSerializer.Create(settings).Serialize(text, value);
            return text.ToString();
        }

        public static T FromJson<T>(string json)
        {
            using (var reader = new JsonTextReader(new StringReader(json)))
                return JsonSerializer.Create(new JsonSerializerSettings()).Deserialize<T>(reader);
        }

        /// <summary>A crash leaves either the old file or the new one, never half of one.</summary>
        public static void WriteAtomic(string path, byte[] bytes, string previousCopy = null)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temporary = path + ".tmp";
            using (var stream = new FileStream(temporary, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                stream.Write(bytes, 0, bytes.Length);
                stream.Flush(true); // on the disk before the swap
            }
            if (File.Exists(path)) File.Replace(temporary, path, previousCopy);
            else File.Move(temporary, path);
        }

        // Everything that becomes part of a path passes one of these three checks first.
        public static string PatientId(string id) => Check(id, "^P-[" + PatientRegistry.IdAlphabet + "]{8}\\z", "patient ID");
        public static string SessionId(string id) => Check(id, "^[0-9]{8}-[0-9]{6}\\z", "session ID");
        public static string SettingsName(string name) => Check(name, "^[A-Za-z0-9][A-Za-z0-9._-]{0,63}\\z", "settings name");

        static string Check(string text, string pattern, string what)
        {
            if (text == null || !Regex.IsMatch(text, pattern, RegexOptions.CultureInvariant))
                throw new ArgumentException("Not a valid " + what + ".");
            return text;
        }
    }
}
