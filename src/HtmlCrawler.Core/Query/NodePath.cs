using HtmlCrawler.Core.Dom;
using HtmlCrawler.Core.Text;

namespace HtmlCrawler.Core.Query
{
    /// <summary>
    /// Location of a node: the node plus the chain of ancestors it was reached through.
    /// Because subtrees can be shared (after COPY), a node alone does not identify a place in
    /// the document; the path does. It is an immutable linked list, so extending it is O(1).
    /// </summary>
    public sealed class NodePath
    {
        private NodePath(HtmlNode node, NodePath parent, int index)
        {
            Node = node;
            Parent = parent;
            Index = index;
            Depth = parent == null ? 0 : parent.Depth + 1;
        }

        public HtmlNode Node { get; }

        /// <summary>Path of the parent node; null for the document root.</summary>
        public NodePath Parent { get; }

        /// <summary>Index of <see cref="Node"/> inside the parent's children; -1 for the root.</summary>
        public int Index { get; }

        public int Depth { get; }

        public static NodePath ForRoot(HtmlNode root) => new NodePath(root, null, -1);

        public NodePath Child(int index) => new NodePath(Node.Children[index], this, index);

        /// <summary>Child indexes from the root down to this node.</summary>
        public int[] Indices()
        {
            var result = new int[Depth];
            NodePath p = this;
            for (int i = Depth - 1; i >= 0; i--)
            {
                result[i] = p.Index;
                p = p.Parent;
            }

            return result;
        }

        /// <summary>Stable textual key of the location, e.g. "0/1/3".</summary>
        public string Key()
        {
            int[] indices = Indices();
            var sb = new TextBuilder(indices.Length * 3);
            for (int i = 0; i < indices.Length; i++)
            {
                if (i > 0)
                {
                    sb.Append('/');
                }

                sb.Append(indices[i]);
            }

            return sb.ToString();
        }

        /// <summary>Compares two locations in document order (an ancestor precedes its descendants). Allocation-free.</summary>
        public static int CompareDocumentOrder(NodePath a, NodePath b)
        {
            NodePath x = a;
            NodePath y = b;
            while (x.Depth > y.Depth)
            {
                x = x.Parent;
            }

            while (y.Depth > x.Depth)
            {
                y = y.Parent;
            }

            // Walk up together; the top-most differing index decides.
            int decision = 0;
            while (x != null)
            {
                if (x.Index != y.Index)
                {
                    decision = x.Index < y.Index ? -1 : 1;
                }

                x = x.Parent;
                y = y.Parent;
            }

            if (decision != 0)
            {
                return decision;
            }

            return a.Depth == b.Depth ? 0 : (a.Depth < b.Depth ? -1 : 1);
        }

        /// <summary>True when <paramref name="ancestor"/> is the same location as <paramref name="path"/> or above it.</summary>
        public static bool IsAncestorOrSelf(NodePath ancestor, NodePath path)
        {
            if (path.Depth < ancestor.Depth)
            {
                return false;
            }

            NodePath p = path;
            while (p.Depth > ancestor.Depth)
            {
                p = p.Parent;
            }

            return CompareDocumentOrder(ancestor, p) == 0;
        }
    }
}
