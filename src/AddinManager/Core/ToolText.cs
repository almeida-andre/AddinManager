using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace Grid.AddinManager.Core
{
    /// <summary>Tooltip text made readable for the Tools tab.</summary>
    public static class ToolText
    {
        /// <summary>pyRevit appends "Bundle Name: X (pushbutton)" and "Author(s): Y" to every tooltip.</summary>
        static readonly Regex PyRevitFooter = new Regex(@"(^|\n)\s*(Bundle Name:|Author\(s\):)", RegexOptions.Compiled);

        static readonly Regex ManyBlankLines = new Regex(@"\n{3,}", RegexOptions.Compiled);

        /// <summary>
        /// The tooltip without pyRevit's footer, separator lines (____) at either end and extra blank lines.
        /// Null when nothing is left.
        /// </summary>
        public static string Clean(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
                return null;
            text = text.Replace("\r\n", "\n").Replace('\r', '\n');
            Match footer = PyRevitFooter.Match(text);
            if (footer.Success)
                text = text.Substring(0, footer.Index);
            List<string> lines = text.Split('\n').Select(l => l.TrimEnd()).ToList();
            while (lines.Count > 0 && IsFiller(lines[0]))
                lines.RemoveAt(0);
            while (lines.Count > 0 && IsFiller(lines[lines.Count - 1]))
                lines.RemoveAt(lines.Count - 1);
            string result = ManyBlankLines.Replace(string.Join("\n", lines), "\n\n").Trim();
            return result.Length == 0 ? null : result;
        }

        /// <summary>
        /// One line for the list: the first line that says something. Headings such as "Descrição:" and separator lines
        /// are skipped.
        /// </summary>
        public static string Summary(string cleaned)
        {
            if (string.IsNullOrEmpty(cleaned))
                return null;
            foreach (string raw in cleaned.Split('\n'))
            {
                string line = raw.Trim();
                if (IsFiller(line))
                    continue;
                if (line.EndsWith(":", StringComparison.Ordinal) && line.Length <= 30)
                    continue;
                return line;
            }
            return null;
        }

        /// <summary>Empty, or only punctuation (a line of underscores, dashes, equals signs...).</summary>
        static bool IsFiller(string line) => line.Trim().All(c => char.IsPunctuation(c) || char.IsSymbol(c) || char.IsWhiteSpace(c));
    }
}
