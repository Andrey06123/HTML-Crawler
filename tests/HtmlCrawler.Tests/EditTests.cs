using HtmlCrawler.Core.Collections;
using HtmlCrawler.Core.Dom;
using HtmlCrawler.Core.Parsing;
using HtmlCrawler.Core.Query;

namespace HtmlCrawler.Tests
{
    public class EditTests
    {
        internal static string[] Values(HtmlDocument doc, string path)
        {
            MyList<XPathMatch> matches = XPathEngine.Select(doc.Root, path);
            var values = new string[matches.Count];
            for (int i = 0; i < matches.Count; i++)
            {
                values[i] = matches[i].Value;
            }

            return values;
        }

        [Fact]
        public void SetTextOnSeveralNodes()
        {
            HtmlDocument doc = HtmlDocument.Parse(Samples.Html);
            Assert.Equal(3, TreeEditor.Set(doc, "//html/body/p", "AAA"));
            Assert.Equal(new[] { "AAA", "AAA", "AAA" }, Values(doc, "//html/body/p"));
            Assert.Equal(new[] { "Text5" }, Values(doc, "//html/body/div/p"));
        }

        [Fact]
        public void SetHtmlFragment()
        {
            HtmlDocument doc = HtmlDocument.Parse(Samples.Html);
            Assert.Equal(1, TreeEditor.Set(doc, "//html/body/div/div", "<b>Text4</b>"));
            Assert.Equal(new[] { "<b>Text4</b>" }, Values(doc, "//html/body/div/div"));
            Assert.Equal(new[] { "Text4" }, Values(doc, "//html/body/div/div/b"));
        }

        [Fact]
        public void OnlyTheTargetNodeIsReplaced()
        {
            HtmlDocument doc = HtmlDocument.Parse(Samples.Html);
            HtmlNode body = doc.Root.Children[0].Children[0];
            HtmlNode table = body.Children[4];
            HtmlNode secondP = body.Children[1];

            TreeEditor.Set(doc, "//html/body/p[1]", "changed");

            // The rest of the tree keeps the very same node objects (no rebuild).
            Assert.Same(body, doc.Root.Children[0].Children[0]);
            Assert.Same(table, body.Children[4]);
            Assert.Same(secondP, body.Children[1]);
            Assert.Equal("Text2", secondP.InnerText());
        }

        [Fact]
        public void SetAttributeAndTextNode()
        {
            HtmlDocument doc = HtmlDocument.Parse(Samples.Html);
            TreeEditor.Set(doc, "//a/@href", "https://example.com");
            TreeEditor.Set(doc, "//p[@id='p3']/text()", "New <i>text</i>");
            Assert.Equal(new[] { "https://example.com" }, Values(doc, "//a/@href"));
            Assert.Equal(new[] { "New <i>text</i>" }, Values(doc, "//p[@id='p3']"));
        }

        [Fact]
        public void NestedMatchesAreHandled()
        {
            HtmlDocument doc = HtmlDocument.Parse(Samples.Html);
            Assert.Equal(1, TreeEditor.Set(doc, "//div", "X"));
            Assert.Equal(new[] { "X" }, Values(doc, "//html/body/div"));
        }

        [Fact]
        public void InvalidFragmentLeavesDocumentUntouched()
        {
            HtmlDocument doc = HtmlDocument.Parse(Samples.Html);
            string before = doc.ToHtml();
            Assert.Throws<HtmlParseException>(() => TreeEditor.Set(doc, "//p", "<b>unclosed"));
            Assert.Equal(before, doc.ToHtml());
        }
    }
}
