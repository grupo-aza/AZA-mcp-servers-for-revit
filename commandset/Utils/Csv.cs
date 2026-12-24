using System.Text;

namespace RevitMCPCommandSet.Utils
{
    /// <summary>Writes tables that Excel in Portuguese opens in columns with a double click.</summary>
    /// <remarks>Has no Revit dependencies so it can be tested outside Revit.</remarks>
    public static class Csv
    {
        /// <summary>The mark at the start tells Excel the file is UTF-8.</summary>
        public static readonly Encoding Encoding = new UTF8Encoding(true);

        public static string Write(IEnumerable<IEnumerable<string>> rows)
        {
            var text = new StringBuilder();
            foreach (IEnumerable<string> row in rows)
            {
                text.Append(string.Join(";", row.Select(Cell))).Append("\r\n");
            }

            return text.ToString();
        }

        private static string Cell(string value)
        {
            value = value ?? "";
            return value.IndexOfAny(new[] { ';', '"', '\r', '\n' }) >= 0 ? $"\"{value.Replace("\"", "\"\"")}\"" : value;
        }
    }
}
