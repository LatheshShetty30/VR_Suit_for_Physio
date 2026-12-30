using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;

namespace PhysioVR.Storage
{
    /// <summary>Named sets of numbers, one JSON file each: settings/name.json.</summary>
    public static class Settings
    {
        public static Dictionary<string, double> Load(string dataRoot, string name)
        {
            string path = PathOf(dataRoot, name);
            try
            {
                if (File.Exists(path))
                    return Files.FromJson<Dictionary<string, double>>(File.ReadAllText(path)) ?? new Dictionary<string, double>();
            }
            catch (Exception e) when (e is JsonException || e is IOException || e is UnauthorizedAccessException)
            {
                // Unreadable settings mean defaults, not a failed start.
            }
            return new Dictionary<string, double>();
        }

        public static void Save(string dataRoot, string name, IDictionary<string, double> values) =>
            Files.WriteAtomic(PathOf(dataRoot, name), Files.Utf8.GetBytes(Files.ToJson(values)));

        static string PathOf(string dataRoot, string name) =>
            Path.Combine(dataRoot, "settings", Files.SettingsName(name) + ".json");
    }
}
