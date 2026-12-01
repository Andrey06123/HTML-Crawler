using HtmlCrawler.Core.Dom;
using HtmlCrawler.Core.Parsing;

namespace HtmlCrawler.Tests
{
    public class ParserTests
    {
        [Fact]
        public void BuildsTreeOfSampleDocument()
        {
            HtmlNode root = HtmlParser.ParseDocument(Samples.Html);

            HtmlNode html = root.Children[0];
            Assert.Equal("html", html.Name);
            HtmlNode body = html.Children[0];
            Assert.Equal("body", body.Name);
            Assert.Equal(8, body.Children.Count);
            Assert.Equal("Text1", body.Children[0].InnerText());
            Assert.Equal("p3", body.Children[2].GetAttribute("id"));
            Assert.Equal("<div>Text4</div><p>Text5</p>", body.Children[3].InnerHtml());
            Assert.Equal("img", body.Children[7].Name);
            Assert.True(body.Children[7].IsVoid);
        }

        [Fact]
        public void TagNamesAreCaseInsensitive()
        {
            HtmlNode root = HtmlParser.ParseDocument("<HTML><Body><P ID='x'>a</p></BODY></html>");
            HtmlNode p = root.Children[0].Children[0].Children[0];
            Assert.Equal("p", p.Name);
            Assert.Equal("x", p.GetAttribute("id"));
        }

        [Fact]
        public void VoidElementsNeedNoClosingTag()
        {
            HtmlNode root = HtmlParser.ParseDocument("<div><img src=a.bmp><br><input disabled></div>");
            HtmlNode div = root.Children[0];
            Assert.Equal(3, div.Children.Count);
            Assert.Equal("a.bmp", div.Children[0].GetAttribute("src"));
            Assert.Equal(string.Empty, div.Children[2].GetAttribute("disabled"));
        }

        [Fact]
        public void SupportsCommentsDoctypeAndScripts()
        {
            HtmlNode root = HtmlParser.ParseDocument("<!DOCTYPE html><html><!-- c --><script>if (a < b) {}</script></html>");
            Assert.Equal(HtmlNodeType.Doctype, root.Children[0].Type);
            HtmlNode html = root.Children[1];
            Assert.Equal(HtmlNodeType.Comment, html.Children[0].Type);
            Assert.Equal("if (a < b) {}", html.Children[1].InnerText());
        }

        [Theory]
        [InlineData("<html><body><p>x</body></html>", 1, 17)]
        [InlineData("<html>\n<div>x</div>\n", 1, 1)]
        [InlineData("<p>x</p></div>", 1, 9)]
        [InlineData("<p id='x>t</p>", 1, 7)]
        [InlineData("<p a=1 a=2>t</p>", 1, 8)]
        [InlineData("<!-- never closed", 1, 1)]
        [InlineData("<p class='a'\n<b>x</b></p>", 1, 1)]
        public void ReportsErrorsWithPosition(string html, int line, int column)
        {
            var error = Assert.Throws<HtmlParseException>(() => HtmlParser.ParseDocument(html));
            Assert.Equal(line, error.Line);
            Assert.Equal(column, error.Column);
        }

        [Theory]
        [InlineData("<p>Hello <b>world</b> !</p>", "Hello <b>world</b> !")]
        [InlineData("<p>\n   Hello\n   there\n</p>", "Hello there")]
        [InlineData("<p>a < b</p>", "a < b")]
        public void WhitespaceIsNormalized(string html, string inner)
        {
            HtmlNode root = HtmlParser.ParseDocument(html);
            Assert.Equal(inner, root.Children[0].InnerHtml());
        }

        [Fact]
        public void PrettyPrintRoundTrips()
        {
            HtmlNode root = HtmlParser.ParseDocument(Samples.Html);
            string pretty = HtmlWriter.Pretty(root);
            HtmlNode again = HtmlParser.ParseDocument(pretty);
            Assert.Equal(HtmlWriter.OuterHtml(root), HtmlWriter.OuterHtml(again));
        }
    }
}
