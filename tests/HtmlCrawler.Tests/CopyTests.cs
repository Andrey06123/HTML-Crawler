using System;
using HtmlCrawler.Core.Collections;
using HtmlCrawler.Core.Dom;
using HtmlCrawler.Core.Query;

namespace HtmlCrawler.Tests
{
    public class CopyTests
    {
        private static string[] Values(HtmlDocument doc, string path) => EditTests.Values(doc, path);

        private static HtmlNode At(HtmlDocument doc, string path) => XPathEngine.Select(doc.Root, path)[0].Node;

        /// <summary>Recomputes reference counts from the structure and compares them with RefCount.</summary>
        private static void AssertRefCountsConsistent(HtmlDocument doc)
        {
            var expected = new System.Collections.Generic.Dictionary<HtmlNode, int>(System.Collections.Generic.ReferenceEqualityComparer.Instance);
            var visited = new System.Collections.Generic.HashSet<HtmlNode>(System.Collections.Generic.ReferenceEqualityComparer.Instance);
            var stack = new System.Collections.Generic.Stack<HtmlNode>();
            stack.Push(doc.Root);
            visited.Add(doc.Root);
            while (stack.Count > 0)
            {
                HtmlNode node = stack.Pop();
                foreach (HtmlNode child in node.Children)
                {
                    expected[child] = expected.TryGetValue(child, out int n) ? n + 1 : 1;
                    if (visited.Add(child))
                    {
                        stack.Push(child);
                    }
                }
            }

            foreach (var pair in expected)
            {
                Assert.Equal(pair.Value, pair.Key.RefCount);
            }
        }

        [Fact]
        public void CopyExampleFromAssignment()
        {
            HtmlDocument doc = HtmlDocument.Parse(Samples.Html);
            Assert.Equal(1, TreeEditor.Copy(doc, "//html/body/div/div", "//html/body/table[@id='table2']/tr[2]/td"));

            Assert.Equal(new[] { "Text4" }, Values(doc, "//html/body/table[@id='table2']/tr[2]/td"));

            // Shallow: the td references the very same text node object.
            HtmlNode text = At(doc, "//html/body/div/div").Children[0];
            Assert.Same(text, At(doc, "//html/body/table[@id='table2']/tr[2]/td").Children[0]);
            Assert.Equal(2, text.RefCount);
            AssertRefCountsConsistent(doc);
        }

        [Fact]
        public void ModifyingOneReferenceDoesNotChangeTheOther()
        {
            HtmlDocument doc = HtmlDocument.Parse(Samples.Html);
            TreeEditor.Copy(doc, "//html/body/div/div", "//html/body/table[@id='table2']/tr[2]/td");

            TreeEditor.Set(doc, "//html/body/div/div", "<b>Changed</b>");
            Assert.Equal(new[] { "<b>Changed</b>" }, Values(doc, "//html/body/div/div"));
            Assert.Equal(new[] { "Text4" }, Values(doc, "//html/body/table[@id='table2']/tr[2]/td"));
            AssertRefCountsConsistent(doc);
        }

        [Fact]
        public void OnlyTheChangedBranchIsDeepCopied()
        {
            HtmlDocument doc = HtmlDocument.Parse(Samples.Html);

            // The whole second table is now shared by the first div.
            TreeEditor.Copy(doc, "//table[@id='table2']", "//html/body/div");
            HtmlNode row1 = At(doc, "//table[@id='table2']/tr[1]");
            HtmlNode row2 = At(doc, "//table[@id='table2']/tr[2]");
            Assert.Same(row1, At(doc, "//html/body/div/tr[1]"));

            // Change a cell through the div only.
            TreeEditor.Set(doc, "//html/body/div/tr[2]/td", "X");

            Assert.Equal(new[] { "33", "X" }, Values(doc, "//html/body/div/tr/td"));
            Assert.Equal(new[] { "33", "44" }, Values(doc, "//table[@id='table2']/tr/td"));

            // Row 1 is untouched and still shared; row 2 was copied only along the changed path.
            Assert.Same(row1, At(doc, "//html/body/div/tr[1]"));
            Assert.Same(row2, At(doc, "//table[@id='table2']/tr[2]"));
            Assert.NotSame(row2, At(doc, "//html/body/div/tr[2]"));
            Assert.Equal(2, row1.RefCount);
            Assert.Equal(1, row2.RefCount);
            AssertRefCountsConsistent(doc);
        }

        [Fact]
        public void SetSharesTheParsedFragment()
        {
            HtmlDocument doc = HtmlDocument.Parse(Samples.Html);
            TreeEditor.Set(doc, "//html/body/p", "AAA");
            HtmlNode shared = At(doc, "//html/body/p[1]").Children[0];
            Assert.Same(shared, At(doc, "//html/body/p[3]").Children[0]);
            Assert.Equal(3, shared.RefCount);

            TreeEditor.Set(doc, "//html/body/p[2]/text()", "B");
            Assert.Equal(new[] { "AAA", "B", "AAA" }, Values(doc, "//html/body/p"));
            Assert.Equal(2, shared.RefCount);
            AssertRefCountsConsistent(doc);
        }

        [Fact]
        public void CopiesOfCopiesAndAttributes()
        {
            HtmlDocument doc = HtmlDocument.Parse(Samples.Html);
            TreeEditor.Set(doc, "//html/body/div", "<a href='x'>link</a><i>t</i>");
            TreeEditor.Copy(doc, "//html/body/div", "//table[1]/tr[1]/td");
            TreeEditor.Copy(doc, "//table[1]/tr[1]/td", "//table[1]/tr[2]/td");
            TreeEditor.Set(doc, "//table[1]/tr[2]/td/a/@href", "changed.html");

            Assert.Equal(new[] { "x", "x", "changed.html", "http://https://www.w3schools.com" }, Values(doc, "//a/@href"));
            Assert.Same(At(doc, "//html/body/div/i"), At(doc, "//table[1]/tr[2]/td/i"));
            TreeStats stats = TreeStats.Compute(doc.Root);
            Assert.True(stats.PhysicalNodes < stats.LogicalNodes);
            AssertRefCountsConsistent(doc);
        }

        [Fact]
        public void CopyIntoOwnSubtreeIsRejected()
        {
            HtmlDocument doc = HtmlDocument.Parse(Samples.Html);
            Assert.Throws<InvalidOperationException>(() => TreeEditor.Copy(doc, "//html/body/div", "//html/body/div/div"));
            Assert.Throws<InvalidOperationException>(() => TreeEditor.Copy(doc, "//p", "//img"));
            Assert.Throws<InvalidOperationException>(() => TreeEditor.Copy(doc, "//span", "//p"));
        }

        [Fact]
        public void CopyNodeOntoItselfKeepsContent()
        {
            HtmlDocument doc = HtmlDocument.Parse(Samples.Html);
            TreeEditor.Copy(doc, "//html/body/div", "//html/body/div");
            Assert.Equal(new[] { "<div>Text4</div><p>Text5</p>" }, Values(doc, "//html/body/div"));
            AssertRefCountsConsistent(doc);
        }
    }
}
