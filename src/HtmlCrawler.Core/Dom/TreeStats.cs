using HtmlCrawler.Core.Collections;

namespace HtmlCrawler.Core.Dom
{
    /// <summary>Memory picture of the tree: how many nodes the document shows vs. how many objects exist.</summary>
    public sealed class TreeStats
    {
        /// <summary>Nodes as seen when reading the document (shared subtrees counted once per reference).</summary>
        public int LogicalNodes { get; private set; }

        /// <summary>Distinct node objects in memory.</summary>
        public int PhysicalNodes { get; private set; }

        /// <summary>Distinct node objects referenced by more than one parent.</summary>
        public int SharedNodes { get; private set; }

        public static TreeStats Compute(HtmlNode root)
        {
            var stats = new TreeStats();
            var seen = new IntSet(1024);
            var stack = new MyStack<HtmlNode>();
            stack.Push(root);
            while (!stack.IsEmpty)
            {
                HtmlNode node = stack.Pop();
                stats.LogicalNodes++;
                if (seen.Add(node.Id))
                {
                    stats.PhysicalNodes++;
                    if (node.RefCount > 1)
                    {
                        stats.SharedNodes++;
                    }
                }

                for (int i = 0; i < node.Children.Count; i++)
                {
                    stack.Push(node.Children[i]);
                }
            }

            return stats;
        }
    }
}
