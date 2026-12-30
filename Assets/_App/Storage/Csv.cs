using System.Globalization;

namespace PhysioVR.Storage
{
    /// <summary>One CSV cell, RFC 4180, independent of the PC's language.</summary>
    static class Csv
    {
        /// <summary>
        /// For text only. A leading apostrophe stops a spreadsheet from running text that looks like a formula.
        /// Numbers must not come here: negative ones would turn into text.
        /// </summary>
        public static string Text(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            // Where the PC's list separator is ';', a spreadsheet would split the cell there.
            text = text.Replace(';', ',');
            string start = text.TrimStart();
            if ("\t\r\n".IndexOf(text[0]) >= 0 || (start.Length > 0 && "=+-@".IndexOf(start[0]) >= 0)) text = "'" + text;
            if (text.IndexOfAny(new[] { ',', '"', '\r', '\n' }) < 0) return text;
            return "\"" + text.Replace("\"", "\"\"") + "\"";
        }

        /// <summary>Whole numbers fit as well. No value, NaN and infinity give an empty cell.</summary>
        public static string Number(double? value) =>
            value.HasValue && !double.IsNaN(value.Value) && !double.IsInfinity(value.Value)
                ? value.Value.ToString("G15", CultureInfo.InvariantCulture)
                : "";
    }
}
