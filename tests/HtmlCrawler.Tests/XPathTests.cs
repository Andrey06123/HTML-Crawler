using HtmlCrawler.Core.Collections;
using HtmlCrawler.Core.Dom;
using HtmlCrawler.Core.Parsing;
using HtmlCrawler.Core.Query;

namespace HtmlCrawler.Tests
{
    public class XPathTests
    {
        private static string[] Values(string path, string html = Samples.Html)
        {
            HtmlNode root = HtmlParser.ParseDocument(html);
            MyList<XPathMatch> matches = XPathEngine.Select(root, path);
            var values = new string[matches.Count];
            for (int i = 0; i < matches.Count; i++)
            {
                values[i] = matches[i].Value;
            }

            return values;
        }

        // ---- Examples from the assignment ----
        [Theory]
        [InlineData("//html/body/p", new[] { "Text1", "Text2", "Text3" })]
        [InlineData("//html/body/table/tr/td", new[] { "11", "22", "33", "44" })]
        [InlineData("//html/body/p[2]", new[] { "Text2" })]
        [InlineData("//html/body/div/*", new[] { "Text4", "Text5" })]
        [InlineData("//html/body/div", new[] { "<div>Text4</div><p>Text5</p>" })]
        [InlineData("//html/body/p[@id='p3']", new[] { "Text3" })]
        [InlineData("//html/body/table[@id='table2']/tr[2]/td", new[] { "44" })]
        public void AssignmentExamples(string path, string[] expected)
        {
            Assert.Equal(expected, Values(path));
        }

        [Fact]
        public void RootPrintsWholeDocument()
        {
            string[] values = Values("//");
            Assert.Single(values);
            Assert.StartsWith("<html>", values[0]);
            Assert.Contains("<img src=\"img_girl.bmp\"/>", values[0]);
        }

        // ---- Additional XPath features ----
        [Theory]
        [InlineData("//td", new[] { "11", "22", "33", "44" })]
        [InlineData("//body//p", new[] { "Text1", "Text2", "Text3", "Text5" })]
        [InlineData("//p[last()]", new[] { "Text3", "Text5" })]
        [InlineData("//html/body/p[position() < 3]", new[] { "Text1", "Text2" })]
        [InlineData("//html/body/p[last()-1]", new[] { "Text2" })]
        [InlineData("//a/@href", new[] { "http://https://www.w3schools.com" })]
        [InlineData("//@src", new[] { "img_girl.bmp" })]
        [InlineData("//p[@id]", new[] { "Text3" })]
        [InlineData("//p[not(@id)][2]", new[] { "Text2" })]
        [InlineData("//td[. > 20 and . < 40]", new[] { "22", "33" })]
        [InlineData("//tr[td='33']/td", new[] { "33" })]
        [InlineData("//table[count(tr) = 2][2]/tr[1]/td", new[] { "33" })]
        [InlineData("//p[contains(text(), '2') or starts-with(., 'Text5')]", new[] { "Text2", "Text5" })]
        [InlineData("//table[@id!='table2']/tr/td", new string[0])]
        [InlineData("//td[text()='44']/../../@id", new[] { "table2" })]
        [InlineData("//div/div/text()", new[] { "Text4" })]
        [InlineData("/html/body/*[name()='a']", new[] { "w3schools" })]
        [InlineData("//HTML/BODY/P[@ID='p3']", new[] { "Text3" })]
        [InlineData("//html/body/span", new string[0])]
        [InlineData("//div//text()", new[] { "Text4", "Text5" })]
        [InlineData("//div/..", new[] { "<p>Text1</p><p>Text2</p><p id='p3'>Text3</p><div><div>Text4</div><p>Text5</p></div><table><tr><td>11</td></tr><tr><td>22</td></tr></table><table id='table2'><tr><td>33</td></tr><tr><td>44</td></tr></table><a href=\"http://https://www.w3schools.com\">w3schools</a><img src=\"img_girl.bmp\"/>", "<div>Text4</div><p>Text5</p>" })]
        public void ExtendedXPath(string path, string[] expected)
        {
            Assert.Equal(expected, Values(path));
        }

        [Fact]
        public void DescendantResultsAreInDocumentOrder()
        {
            const string html = "<div><b>1</b><i><b>2</b></i><b>3</b></div>";
            Assert.Equal(new[] { "1", "2", "3" }, Values("//b", html));
            Assert.Equal(new[] { "1", "2", "3" }, Values("//div//b", html));
            Assert.Equal(new[] { "1", "2", "3" }, Values("//*/b", html));
            Assert.Equal(new[] { "1", "3" }, Values("//div/b", html));
        }

        [Theory]
        [InlineData("//html/body/p[2")]
        [InlineData("//html/")]
        [InlineData("//p[@id='x]")]
        [InlineData("//p[foo()]")]
        [InlineData("//a/@href/b")]
        [InlineData("//p[]")]
        public void InvalidPathsAreReported(string path)
        {
            Assert.Throws<XPathException>(() => Values(path));
        }
    }
}
