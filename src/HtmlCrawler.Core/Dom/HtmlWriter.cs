using HtmlCrawler.Core.Text;

namespace HtmlCrawler.Core.Dom
{
    /// <summary>Serializes the tree back to HTML text.</summary>
    public static class HtmlWriter
    {
        /// <summary>Compact HTML of the node itself.</summary>
        public static string OuterHtml(HtmlNode node)
        {
            var sb = new TextBuilder();
            WriteCompact(node, sb);
            return sb.ToString();
        }

        /// <summary>Compact HTML of the node's children.</summary>
        public static string InnerHtml(HtmlNode node)
        {
            var sb = new TextBuilder();
            for (int i = 0; i < node.Children.Count; i++)
            {
                WriteCompact(node.Children[i], sb);
            }

            return sb.ToString();
        }

        /// <summary>Indented HTML; elements that contain only text are kept on a single line.</summary>
        public static string Pretty(HtmlNode node, string indentUnit = "  ")
        {
            var sb = new TextBuilder();
            if (node.Type == HtmlNodeType.Document)
            {
                for (int i = 0; i < node.Children.Count; i++)
                {
                    WritePretty(node.Children[i], sb, 0, indentUnit);
                }
            }
            else
            {
                WritePretty(node, sb, 0, indentUnit);
            }

            return sb.ToString();
        }

        /// <summary>
        /// Shows the tree structure. Nodes referenced by more than one parent (shared after COPY)
        /// are marked with "shared xN".
        /// </summary>
        public static string Structure(HtmlNode node)
        {
            var sb = new TextBuilder();
            WriteStructure(node, sb, string.Empty, true, true);
            return sb.ToString();
        }

        private static void WriteCompact(HtmlNode node, TextBuilder sb)
        {
            switch (node.Type)
            {
                case HtmlNodeType.Text:
                    sb.Append(node.Text);
                    return;
                case HtmlNodeType.Comment:
                    sb.Append("<!--").Append(node.Text).Append("-->");
                    return;
                case HtmlNodeType.Doctype:
                    sb.Append("<!").Append(node.Text).Append('>');
                    return;
                case HtmlNodeType.Document:
                    for (int i = 0; i < node.Children.Count; i++)
                    {
                        WriteCompact(node.Children[i], sb);
                    }

                    return;
            }

            WriteStartTag(node, sb);
            if (node.IsVoid)
            {
                return;
            }

            for (int i = 0; i < node.Children.Count; i++)
            {
                WriteCompact(node.Children[i], sb);
            }

            sb.Append("</").Append(node.Name).Append('>');
        }

        private static void WritePretty(HtmlNode node, TextBuilder sb, int depth, string indentUnit)
        {
            Indent(sb, depth, indentUnit);
            if (node.Type != HtmlNodeType.Element || node.IsVoid || OnlyInline(node))
            {
                WriteCompact(node, sb);
                sb.Append('\n');
                return;
            }

            WriteStartTag(node, sb);
            sb.Append('\n');
            for (int i = 0; i < node.Children.Count; i++)
            {
                WritePretty(node.Children[i], sb, depth + 1, indentUnit);
            }

            Indent(sb, depth, indentUnit);
            sb.Append("</").Append(node.Name).Append(">\n");
        }

        private static bool OnlyInline(HtmlNode node)
        {
            if (HtmlSpec.IsPreformatted(node.Name) || HtmlSpec.IsRawTextElement(node.Name))
            {
                return true;
            }

            for (int i = 0; i < node.Children.Count; i++)
            {
                if (node.Children[i].Type != HtmlNodeType.Text)
                {
                    return false;
                }
            }

            return true;
        }

        private static void WriteStartTag(HtmlNode node, TextBuilder sb)
        {
            sb.Append('<').Append(node.Name);
            for (int i = 0; i < node.Attributes.Count; i++)
            {
                HtmlAttribute a = node.Attributes[i];
                sb.Append(' ').Append(a.Name);
                if (a.Value == null)
                {
                    continue;
                }

                char quote = a.Quote;
                if (Txt.Find(a.Value, quote) >= 0)
                {
                    quote = quote == '"' ? '\'' : '"';
                }

                sb.Append('=').Append(quote).Append(a.Value).Append(quote);
            }

            sb.Append(node.IsVoid ? "/>" : ">");
        }

        private static void WriteStructure(HtmlNode node, TextBuilder sb, string prefix, bool last, bool isRoot)
        {
            if (!isRoot)
            {
                sb.Append(prefix).Append(last ? "`-- " : "|-- ");
            }

            switch (node.Type)
            {
                case HtmlNodeType.Text:
                    sb.Append('"').Append(node.Text).Append('"');
                    break;
                case HtmlNodeType.Comment:
                    sb.Append("<!--").Append(node.Text).Append("-->");
                    break;
                case HtmlNodeType.Doctype:
                    sb.Append("<!").Append(node.Text).Append('>');
                    break;
                case HtmlNodeType.Document:
                    sb.Append("#document");
                    break;
                default:
                    sb.Append('<').Append(node.Name);
                    for (int i = 0; i < node.Attributes.Count; i++)
                    {
                        sb.Append(' ').Append(node.Attributes[i].Name);
                        if (node.Attributes[i].Value != null)
                        {
                            sb.Append("='").Append(node.Attributes[i].Value).Append('\'');
                        }
                    }

                    sb.Append('>');
                    break;
            }

            if (node.RefCount > 1)
            {
                sb.Append("   [shared x").Append(node.RefCount).Append(']');
            }

            sb.Append('\n');
            string childPrefix = isRoot ? string.Empty : Txt.Concat(prefix, last ? "    " : "|   ");
            for (int i = 0; i < node.Children.Count; i++)
            {
                WriteStructure(node.Children[i], sb, childPrefix, i == node.Children.Count - 1, false);
            }
        }

        private static void Indent(TextBuilder sb, int depth, string unit)
        {
            for (int i = 0; i < depth; i++)
            {
                sb.Append(unit);
            }
        }
    }
}
