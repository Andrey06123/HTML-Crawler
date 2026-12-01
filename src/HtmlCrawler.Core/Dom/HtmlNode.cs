using HtmlCrawler.Core.Collections;
using HtmlCrawler.Core.Text;

namespace HtmlCrawler.Core.Dom
{
    public enum HtmlNodeType
    {
        Document,
        Element,
        Text,
        Comment,
        Doctype,
    }

    public sealed class HtmlAttribute
    {
        public HtmlAttribute(string name, string value, char quote = '"')
        {
            Name = name;
            Value = value;
            Quote = quote;
        }

        /// <summary>Lower-case attribute name.</summary>
        public string Name { get; }

        /// <summary>Attribute value; null for boolean attributes like &lt;input disabled&gt;.</summary>
        public string Value { get; }

        /// <summary>Quote character used in the source (' or ").</summary>
        public char Quote { get; }
    }

    /// <summary>
    /// A node of the document tree.
    /// <para>
    /// Nodes do not keep a parent pointer on purpose: after COPY a subtree may be referenced
    /// by several parents at once (shallow copy). <see cref="RefCount"/> holds how many parents
    /// point to the node; it drives copy-on-write when a shared subtree is modified.
    /// </para>
    /// </summary>
    public sealed class HtmlNode
    {
        private static int lastId;

        private HtmlNode(HtmlNodeType type, string name)
        {
            Id = System.Threading.Interlocked.Increment(ref lastId);
            Type = type;
            Name = name;
            Attributes = new MyList<HtmlAttribute>(0);
            Children = new MyList<HtmlNode>(0);
        }

        /// <summary>Unique identity of the node object (used to count physical nodes).</summary>
        public int Id { get; }

        public HtmlNodeType Type { get; }

        /// <summary>Lower-case tag name for elements; "#document", "#text", "#comment", "!doctype" otherwise.</summary>
        public string Name { get; }

        /// <summary>Content of text, comment and doctype nodes.</summary>
        public string Text { get; internal set; }

        public MyList<HtmlAttribute> Attributes { get; internal set; }

        public MyList<HtmlNode> Children { get; internal set; }

        /// <summary>Source position of the node (1-based, 0 when the node was created by a command).</summary>
        public int Line { get; internal set; }

        public int Column { get; internal set; }

        /// <summary>Number of parent nodes that reference this node.</summary>
        public int RefCount { get; internal set; }

        public bool IsElement => Type == HtmlNodeType.Element;

        public bool IsVoid => Type == HtmlNodeType.Element && HtmlSpec.IsVoidElement(Name);

        public static HtmlNode CreateDocument() => new HtmlNode(HtmlNodeType.Document, "#document") { RefCount = 1 };

        public static HtmlNode CreateElement(string name) => new HtmlNode(HtmlNodeType.Element, Txt.ToLower(name));

        public static HtmlNode CreateText(string text) => new HtmlNode(HtmlNodeType.Text, "#text") { Text = text };

        public static HtmlNode CreateComment(string text) => new HtmlNode(HtmlNodeType.Comment, "#comment") { Text = text };

        public static HtmlNode CreateDoctype(string text) => new HtmlNode(HtmlNodeType.Doctype, "!doctype") { Text = text };

        public string GetAttribute(string name)
        {
            for (int i = 0; i < Attributes.Count; i++)
            {
                if (Txt.AreEqual(Attributes[i].Name, name))
                {
                    return Attributes[i].Value ?? string.Empty;
                }
            }

            return null;
        }

        public bool HasAttribute(string name) => GetAttribute(name) != null;

        internal void AddAttribute(HtmlAttribute attribute) => Attributes.Add(attribute);

        /// <summary>New node with the same type, name, text, position and attributes, but no children and RefCount 0.</summary>
        internal HtmlNode CloneShallowFields()
        {
            var clone = new HtmlNode(Type, Name) { Text = Text, Line = Line, Column = Column };
            clone.Attributes = Attributes.ShallowClone(); // HtmlAttribute is immutable, sharing it is safe
            return clone;
        }

        internal void AppendChild(HtmlNode child)
        {
            Children.Add(child);
            child.RefCount++;
        }

        /// <summary>Concatenated text of all descendant text nodes.</summary>
        public string InnerText()
        {
            var sb = new TextBuilder();
            CollectText(this, sb);
            return sb.ToString();
        }

        public string InnerHtml() => HtmlWriter.InnerHtml(this);

        public string OuterHtml() => HtmlWriter.OuterHtml(this);

        public override string ToString() => OuterHtml();

        private static void CollectText(HtmlNode node, TextBuilder sb)
        {
            if (node.Type == HtmlNodeType.Text)
            {
                sb.Append(node.Text);
                return;
            }

            for (int i = 0; i < node.Children.Count; i++)
            {
                CollectText(node.Children[i], sb);
            }
        }
    }
}
