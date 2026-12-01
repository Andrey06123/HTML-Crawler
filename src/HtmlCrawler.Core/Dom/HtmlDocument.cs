using System.IO;
using HtmlCrawler.Core.Parsing;

namespace HtmlCrawler.Core.Dom
{
    /// <summary>A loaded HTML document: the tree root plus where it came from.</summary>
    public sealed class HtmlDocument
    {
        public HtmlDocument(HtmlNode root, string sourcePath = null)
        {
            Root = root;
            SourcePath = sourcePath;
        }

        public HtmlNode Root { get; internal set; }

        /// <summary>Full path of the file the document was loaded from (null for in-memory documents).</summary>
        public string SourcePath { get; internal set; }

        /// <summary>Directory used to resolve relative resources such as &lt;img src&gt;.</summary>
        public string BaseDirectory => SourcePath == null ? Directory.GetCurrentDirectory() : Path.GetDirectoryName(SourcePath);

        public static HtmlDocument Parse(string html) => new HtmlDocument(HtmlParser.ParseDocument(html));

        public static HtmlDocument Load(string path)
        {
            string fullPath = Path.GetFullPath(path);
            string html = File.ReadAllText(fullPath);
            return new HtmlDocument(HtmlParser.ParseDocument(html), fullPath);
        }

        public void Save(string path) => File.WriteAllText(path, ToHtml());

        public string ToHtml() => HtmlWriter.Pretty(Root);
    }
}
