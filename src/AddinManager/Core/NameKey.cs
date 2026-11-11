using System.Text;
using System.Text.RegularExpressions;

namespace Grid.AddinManager.Core
{
    /// <summary>
    /// Groups the same add-in across Revit versions: "ContentCatalog.Revit2024" and "ContentCatalog.Revit2025"
    /// give the same key. Year numbers (19xx, 20xx) and every non-letter, non-digit character are dropped.
    /// </summary>
    public static class NameKey
    {
        static readonly Regex YearNumber = new Regex(@"(?<!\d)(?:19|20)\d{2}(?!\d)", RegexOptions.Compiled);

        public static string For(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
                return "";
            string withoutYears = YearNumber.Replace(name, "");
            var sb = new StringBuilder(withoutYears.Length);
            foreach (char c in withoutYears)
                if (char.IsLetterOrDigit(c))
                    sb.Append(char.ToLowerInvariant(c));
            return sb.ToString();
        }
    }
}
