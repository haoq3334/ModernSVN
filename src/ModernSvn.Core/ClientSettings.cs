using System;
using System.IO;
using System.Xml;
using System.Xml.Linq;

namespace ModernSvn.Core
{
    public sealed class ClientSettings
    {
        public string Executable { get; set; } = Environment.GetEnvironmentVariable("MODERNSVN_SVN_EXE") ?? "svn.exe";
        public string RecoveryDirectory { get; set; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ModernSVN", "Recovery");
        public bool AutoRefresh { get; set; } = true;
        public int RefreshSeconds { get; set; } = 5;
        public static string DefaultFile => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ModernSVN", "settings.xml");
        public static ClientSettings Load(string file = null)
        {
            file = file ?? DefaultFile;
            if (!File.Exists(file)) return new ClientSettings();
            using (var reader = XmlReader.Create(file, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null }))
            {
                var root = XDocument.Load(reader).Root;
                var settings = new ClientSettings { Executable = (string)root.Element("executable"), RecoveryDirectory = (string)root.Element("recovery"),
                    AutoRefresh = (bool?)root.Element("autoRefresh") ?? true, RefreshSeconds = (int?)root.Element("refreshSeconds") ?? 5 };
                settings.Validate(); return settings;
            }
        }
        public void Validate()
        {
            if (string.IsNullOrWhiteSpace(Executable) || Executable.IndexOfAny(new[] { '\r', '\n', '"' }) >= 0) throw new ArgumentException("SVN 可执行文件路径无效。");
            if (Executable != "svn.exe" && (!Path.IsPathRooted(Executable) || !File.Exists(Executable))) throw new ArgumentException("请选择存在的 SVN 可执行文件绝对路径。");
            if (!Path.IsPathRooted(RecoveryDirectory)) throw new ArgumentException("恢复副本目录必须为绝对路径。");
            if (RefreshSeconds < 2 || RefreshSeconds > 300) throw new ArgumentException("刷新间隔为 2～300 秒。");
        }
        public void Save(string file = null)
        {
            Validate(); file = file ?? DefaultFile;
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            new XDocument(new XElement("settings", new XElement("executable", Executable), new XElement("recovery", RecoveryDirectory),
                new XElement("autoRefresh", AutoRefresh), new XElement("refreshSeconds", RefreshSeconds))).Save(file);
        }
    }
}
