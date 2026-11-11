using System.IO;
using System.Xml;
using System.Xml.Linq;

namespace Grid.AddinManager.Core
{
    public static class XmlFile
    {
        /// <summary>
        /// Loads honouring the declared encoding. Some vendors save plain UTF-8 or ANSI text with encoding="utf-16" in
        /// the declaration (Bluebeam's manifest, for one); Revit accepts it, so on that error the text is read with
        /// byte-order-mark detection and parsed from a string, where the declaration is ignored.
        /// </summary>
        public static XDocument Load(string path)
        {
            try
            {
                return XDocument.Load(path);
            }
            catch (XmlException)
            {
                return XDocument.Parse(File.ReadAllText(path));
            }
        }
    }
}
