using System.IO;
using HtmlCrawler.Core.Collections;
using HtmlCrawler.Core.Compression;
using HtmlCrawler.Core.Dom;
using HtmlCrawler.Core.Query;
using HtmlCrawler.Core.Text;

namespace HtmlCrawler.Core.Archive
{
    /// <summary>
    /// Single-file archive with the document and its resources (images...).
    /// <code>
    /// file    := "HCAR" version(1 byte) Compressor.Compress(payload)
    /// payload := entryCount { kind(1 byte) name(string) length(int32) bytes }
    /// kind    := 1 tree (TreeSerializer) | 2 resource file (name = the src value)
    /// </code>
    /// </summary>
    public static class HtmlArchive
    {
        public const string Extension = ".hca";

        private const byte Version = 1;
        private const byte TreeEntry = 1;
        private const byte ResourceEntry = 2;
        private static readonly byte[] Magic = { (byte)'H', (byte)'C', (byte)'A', (byte)'R' };

        public sealed class Report
        {
            public int OriginalBytes { get; internal set; }

            public int ArchiveBytes { get; internal set; }

            public MyList<string> Resources { get; } = new MyList<string>();

            /// <summary>Referenced files that could not be found (not archived).</summary>
            public MyList<string> Missing { get; } = new MyList<string>();

            /// <summary>Where resources were extracted when loading.</summary>
            public string ExtractedTo { get; internal set; }
        }

        public static bool IsArchive(string path)
        {
            using (FileStream stream = File.OpenRead(path))
            {
                for (int i = 0; i < Magic.Length; i++)
                {
                    if (stream.ReadByte() != Magic[i])
                    {
                        return false;
                    }
                }
            }

            return true;
        }

        public static Report Save(HtmlDocument document, string archivePath)
        {
            var report = new Report();
            var payload = new ByteBuffer();
            MyList<string> sources = CollectLocalResources(document);

            var entries = new MyList<byte[]>();
            var names = new MyList<string>();
            var kinds = new MyList<byte>();

            entries.Add(TreeSerializer.Serialize(document.Root));
            names.Add(DocumentName(document));
            kinds.Add(TreeEntry);

            for (int i = 0; i < sources.Count; i++)
            {
                string file = Path.Combine(document.BaseDirectory, sources[i]);
                if (!File.Exists(file))
                {
                    report.Missing.Add(sources[i]);
                    continue;
                }

                entries.Add(File.ReadAllBytes(file));
                names.Add(sources[i]);
                kinds.Add(ResourceEntry);
                report.Resources.Add(sources[i]);
            }

            payload.WriteInt32(entries.Count);
            for (int i = 0; i < entries.Count; i++)
            {
                payload.Write(kinds[i]);
                payload.WriteString(names[i]);
                payload.WriteInt32(entries[i].Length);
                payload.Write(entries[i]);
            }

            byte[] raw = payload.ToArray();
            var file2 = new ByteBuffer();
            file2.Write(Magic);
            file2.Write(Version);
            file2.Write(Compressor.Compress(raw));
            byte[] archive = file2.ToArray();
            File.WriteAllBytes(archivePath, archive);

            report.OriginalBytes = raw.Length;
            report.ArchiveBytes = archive.Length;
            return report;
        }

        /// <summary>
        /// Loads the document and extracts its resources to <paramref name="extractDirectory"/>
        /// (default: "&lt;archive name&gt;_files" next to the archive), so relative paths keep working.
        /// </summary>
        public static HtmlDocument Load(string archivePath, out Report report, string extractDirectory = null)
        {
            report = new Report();
            byte[] archive = File.ReadAllBytes(archivePath);
            if (archive.Length < Magic.Length + 1)
            {
                throw new CorruptDataException("Not an HTML Crawler archive.");
            }

            for (int i = 0; i < Magic.Length; i++)
            {
                if (archive[i] != Magic[i])
                {
                    throw new CorruptDataException("Not an HTML Crawler archive.");
                }
            }

            if (archive[Magic.Length] != Version)
            {
                throw new CorruptDataException("Unsupported archive version.");
            }

            var body = new byte[archive.Length - Magic.Length - 1];
            System.Array.Copy(archive, Magic.Length + 1, body, 0, body.Length);
            byte[] raw = Compressor.Decompress(body);
            report.OriginalBytes = raw.Length;
            report.ArchiveBytes = archive.Length;

            string fullArchivePath = Path.GetFullPath(archivePath);
            string directory = extractDirectory ?? Path.Combine(
                Path.GetDirectoryName(fullArchivePath),
                Txt.Concat(Path.GetFileNameWithoutExtension(fullArchivePath), "_files"));
            directory = Path.GetFullPath(directory);

            var reader = new ByteReader(raw);
            int count = reader.ReadInt32();
            HtmlNode root = null;
            string documentName = "document.html";
            for (int i = 0; i < count; i++)
            {
                byte kind = reader.ReadByte();
                string name = reader.ReadString();
                byte[] data = reader.ReadBytes(reader.ReadInt32());
                if (kind == TreeEntry)
                {
                    root = TreeSerializer.Deserialize(data);
                    documentName = SafeFileName(name);
                }
                else if (kind == ResourceEntry)
                {
                    string target = SafeTarget(directory, name);
                    Directory.CreateDirectory(Path.GetDirectoryName(target));
                    File.WriteAllBytes(target, data);
                    report.Resources.Add(name);
                }
                else
                {
                    throw new CorruptDataException("Unknown archive entry.");
                }
            }

            if (root == null)
            {
                throw new CorruptDataException("The archive contains no document.");
            }

            Directory.CreateDirectory(directory);
            var document = new HtmlDocument(root, Path.Combine(directory, documentName));
            document.Save(document.SourcePath);
            report.ExtractedTo = directory;
            return document;
        }

        /// <summary>Distinct relative file references from src attributes (&lt;img src&gt;, &lt;script src&gt;...).</summary>
        public static MyList<string> CollectLocalResources(HtmlDocument document)
        {
            var result = new MyList<string>();
            var seen = new StringMap<bool>();
            MyList<XPathMatch> sources = XPathEngine.Select(document.Root, "//@src");
            for (int i = 0; i < sources.Count; i++)
            {
                string value = Txt.Trim(sources[i].Node.GetAttribute("src"));
                if (value.Length == 0 || seen.ContainsKey(value) || !IsLocalRelative(value))
                {
                    continue;
                }

                seen.Set(value, true);
                result.Add(value);
            }

            return result;
        }

        private static bool IsLocalRelative(string value)
        {
            if (Txt.Find(value, "://") >= 0 || Txt.StartsWith(value, "data:", true) || Txt.StartsWith(value, "//") ||
                Txt.StartsWith(value, "/") || Txt.StartsWith(value, "\\") || Txt.Find(value, ':') >= 0)
            {
                return false;
            }

            MyList<string> parts = Txt.SplitOn(Normalize(value), '/');
            for (int i = 0; i < parts.Count; i++)
            {
                if (Txt.AreEqual(parts[i], ".."))
                {
                    return false; // only files inside the document folder are archived
                }
            }

            return true;
        }

        /// <summary>Resolves an entry name inside the extraction directory, rejecting path traversal.</summary>
        private static string SafeTarget(string directory, string name)
        {
            if (!IsLocalRelative(name))
            {
                throw new CorruptDataException(Txt.Concat("Unsafe resource name in archive: ", name));
            }

            string target = Path.GetFullPath(Path.Combine(directory, Normalize(name)));
            string root = Txt.EndsWith(directory, Path.DirectorySeparatorChar.ToString()) ? directory : Txt.Concat(directory, Path.DirectorySeparatorChar.ToString());
            if (!Txt.StartsWith(target, root, true))
            {
                throw new CorruptDataException(Txt.Concat("Unsafe resource name in archive: ", name));
            }

            return target;
        }

        private static string SafeFileName(string name)
        {
            string file = Path.GetFileName(name ?? string.Empty);
            return file.Length == 0 ? "document.html" : file;
        }

        private static string DocumentName(HtmlDocument document) =>
            document.SourcePath == null ? "document.html" : Path.GetFileName(document.SourcePath);

        private static string Normalize(string path)
        {
            var sb = new TextBuilder(path.Length);
            for (int i = 0; i < path.Length; i++)
            {
                sb.Append(path[i] == '\\' ? '/' : path[i]);
            }

            return sb.ToString();
        }
    }
}
