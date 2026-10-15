using System;
using System.IO;
using System.Xml.Linq;

namespace ModernSvn.Core
{
    public static class OperationJournal
    {
        public static string DefaultDirectory => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ModernSVN", "Logs");
        public static string Record(string root, string operation, string result, bool success, string directory = null)
        {
            directory = directory ?? DefaultDirectory;
            Directory.CreateDirectory(directory);
            string file = Path.Combine(directory, DateTime.UtcNow.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N") + ".xml");
            new XDocument(new XElement("operation", new XAttribute("utc", DateTime.UtcNow.ToString("O")), new XAttribute("success", success),
                new XElement("root", root), new XElement("name", operation), new XElement("result", result.Length > 65536 ? result.Substring(0, 65536) + "\n[truncated]" : result))).Save(file);
            return file;
        }
    }
}
