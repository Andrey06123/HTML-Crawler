using HtmlCrawler.Core.Dom;

namespace HtmlCrawler.Core.Query
{
    /// <summary>One result of a path query: an element/text node, or an attribute of an element.</summary>
    public sealed class XPathMatch
    {
        public XPathMatch(NodePath path, string attributeName = null)
        {
            Path = path;
            AttributeName = attributeName;
        }

        public NodePath Path { get; }

        public HtmlNode Node => Path.Node;

        /// <summary>Set when the match is an attribute (path ends with @name).</summary>
        public string AttributeName { get; }

        public bool IsAttribute => AttributeName != null;

        /// <summary>
        /// What PRINT shows: the inner HTML of an element (as in the assignment examples),
        /// the text of a text node, the value of an attribute, the whole document for the root.
        /// </summary>
        public string Value
        {
            get
            {
                if (IsAttribute)
                {
                    return Node.GetAttribute(AttributeName);
                }

                switch (Node.Type)
                {
                    case HtmlNodeType.Document:
                        return HtmlWriter.Pretty(Node);
                    case HtmlNodeType.Element:
                        return Node.InnerHtml();
                    default:
                        return Node.OuterHtml();
                }
            }
        }
    }
}
