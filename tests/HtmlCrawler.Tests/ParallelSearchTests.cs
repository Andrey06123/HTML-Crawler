using HtmlCrawler.Core.Collections;
using HtmlCrawler.Core.Dom;
using HtmlCrawler.Core.Parsing;
using HtmlCrawler.Core.Query;
using HtmlCrawler.Core.Text;

namespace HtmlCrawler.Tests
{
    public class ParallelSearchTests
    {
        private static string BigDocument(int sections)
        {
            var sb = new TextBuilder();
            sb.Append("<html><body>");
            for (int i = 1; i <= sections; i++)
            {
                sb.Append("<div id='d").Append(i).Append("'><p>P").Append(i).Append("</p><table><tr><td>")
                    .Append(i).Append("</td></tr></table><div><p class='x'>N").Append(i).Append("</p></div></div>");
            }

            return sb.Append("</body></html>").ToString();
        }

        [Theory]
        [InlineData("//p")]
        [InlineData("//div//p[@class='x']")]
        [InlineData("//td[. > 100 and . < 200]")]
        [InlineData("//html/body/div[position() mod 7 = 0]/p")]
        [InlineData("//div/../div[1]")]
        [InlineData("//@id")]
        [InlineData("//html/body/div[last()]//text()")]
        public void ParallelGivesSameResultsAsSequential(string path)
        {
            HtmlNode root = HtmlParser.ParseDocument(BigDocument(500));
            MyList<XPathMatch> sequential = XPathEngine.Select(root, path, SearchOptions.Sequential);
            MyList<XPathMatch> parallel = XPathEngine.Select(root, path, new SearchOptions { Parallel = true, MaxThreads = 8 });

            Assert.True(sequential.Count > 0);
            Assert.Equal(sequential.Count, parallel.Count);
            for (int i = 0; i < sequential.Count; i++)
            {
                Assert.Equal(sequential[i].Path.Key(), parallel[i].Path.Key());
                Assert.Equal(sequential[i].Value, parallel[i].Value);
            }
        }

        [Fact]
        public void AssignmentExamplesWorkInParallel()
        {
            HtmlNode root = HtmlParser.ParseDocument(Samples.Html);
            var options = new SearchOptions { Parallel = true, MaxThreads = 4 };
            MyList<XPathMatch> td = XPathEngine.Select(root, "//html/body/table/tr/td", options);
            Assert.Equal(4, td.Count);
            Assert.Equal("11", td[0].Value);
            Assert.Equal("44", td[3].Value);
            Assert.Equal("44", XPathEngine.Select(root, "//html/body/table[@id='table2']/tr[2]/td", options)[0].Value);
        }
    }
}
