using HtmlCrawler.Core.Collections;
using HtmlCrawler.Core.Dom;
using HtmlCrawler.Core.Text;

namespace HtmlCrawler.Core.Parsing
{
    /// <summary>
    /// Single-pass HTML parser. Builds the tree with a stack of open elements.
    /// <list type="bullet">
    /// <item>Tag and attribute names are case-insensitive (stored in lower case).</item>
    /// <item>Void elements (img, br, hr, input, meta, ...) need no closing tag; "/&gt;" is accepted on any tag.</item>
    /// <item>Comments, &lt;!DOCTYPE&gt;, script/style raw text are supported.</item>
    /// <item>Unclosed tags, unexpected or mismatched closing tags, unterminated tags/attributes/comments
    /// and duplicate attributes are reported as <see cref="HtmlParseException"/>.</item>
    /// </list>
    /// </summary>
    public sealed class HtmlParser
    {
        private readonly string src;
        private int pos;

        private readonly MyStack<HtmlNode> open = new MyStack<HtmlNode>();

        private HtmlParser(string source)
        {
            src = source ?? string.Empty;
        }

        /// <summary>Parses a full document; the returned node is of type <see cref="HtmlNodeType.Document"/>.</summary>
        public static HtmlNode ParseDocument(string html)
        {
            var parser = new HtmlParser(html);
            HtmlNode document = HtmlNode.CreateDocument();
            parser.Run(document);
            return document;
        }

        /// <summary>
        /// Parses an HTML fragment (used by SET). Returns the list of top-level nodes.
        /// </summary>
        public static MyList<HtmlNode> ParseFragment(string html)
        {
            HtmlNode holder = ParseDocument(html);
            var result = new MyList<HtmlNode>(holder.Children.Count);
            for (int i = 0; i < holder.Children.Count; i++)
            {
                HtmlNode child = holder.Children[i];
                child.RefCount = 0;
                result.Add(child);
            }

            return result;
        }

        private void Run(HtmlNode document)
        {
            open.Push(document);
            while (pos < src.Length)
            {
                if (src[pos] == '<')
                {
                    ParseMarkup();
                }
                else
                {
                    ParseText();
                }
            }

            if (open.Count > 1)
            {
                HtmlNode unclosed = open.Peek();
                throw new HtmlParseException(
                    new TextBuilder().Append("Tag <").Append(unclosed.Name).Append("> is never closed.").ToString(),
                    unclosed.Line,
                    unclosed.Column);
            }
        }

        private void ParseMarkup()
        {
            if (Txt.MatchAt(src, pos, "<!--"))
            {
                ParseComment();
            }
            else if (Txt.MatchAt(src, pos, "<!") || Txt.MatchAt(src, pos, "<?"))
            {
                ParseDeclaration();
            }
            else if (Txt.MatchAt(src, pos, "</"))
            {
                ParseClosingTag();
            }
            else if (pos + 1 < src.Length && Txt.IsLetter(src[pos + 1]))
            {
                ParseOpeningTag();
            }
            else
            {
                // A lone '<' (e.g. "a < b") is plain text.
                AddText(pos, pos + 1);
                pos++;
            }
        }

        private void ParseComment()
        {
            int start = pos;
            int end = Txt.Find(src, "-->", pos + 4);
            if (end < 0)
            {
                throw Error("Comment is not terminated with '-->'.", start);
            }

            HtmlNode comment = HtmlNode.CreateComment(Txt.Sub(src, pos + 4, end - pos - 4));
            Place(comment, start);
            open.Peek().AppendChild(comment);
            pos = end + 3;
        }

        private void ParseDeclaration()
        {
            int start = pos;
            int end = Txt.Find(src, '>', pos);
            if (end < 0)
            {
                throw Error("Declaration is not terminated with '>'.", start);
            }

            string body = Txt.Sub(src, pos + 2, end - pos - 2);
            if (src[pos + 1] == '!' && Txt.StartsWith(body, "doctype", true))
            {
                HtmlNode doctype = HtmlNode.CreateDoctype(body);
                Place(doctype, start);
                open.Peek().AppendChild(doctype);
            }

            // <?xml ...?> and other declarations are ignored.
            pos = end + 1;
        }

        private void ParseOpeningTag()
        {
            int start = pos;
            pos++; // '<'
            string name = Txt.ToLower(ReadName());
            HtmlNode element = HtmlNode.CreateElement(name);
            Place(element, start);

            bool selfClosing = false;
            while (true)
            {
                SkipWhitespace();
                if (pos >= src.Length)
                {
                    throw Error(new TextBuilder().Append("Tag <").Append(name).Append(" is not terminated with '>'.").ToString(), start);
                }

                char c = src[pos];
                if (c == '>')
                {
                    pos++;
                    break;
                }

                if (c == '/' && pos + 1 < src.Length && src[pos + 1] == '>')
                {
                    selfClosing = true;
                    pos += 2;
                    break;
                }

                if (c == '<')
                {
                    throw Error(new TextBuilder().Append("Tag <").Append(name).Append(" is not terminated with '>'.").ToString(), start);
                }

                ParseAttribute(element);
            }

            open.Peek().AppendChild(element);
            if (selfClosing || element.IsVoid)
            {
                return;
            }

            if (HtmlSpec.IsRawTextElement(name))
            {
                ParseRawText(element);
                return;
            }

            open.Push(element);
        }

        private void ParseAttribute(HtmlNode element)
        {
            int start = pos;
            while (pos < src.Length)
            {
                char c = src[pos];
                if (Txt.IsWhitespace(c) || c == '=' || c == '>' || c == '/' || c == '<' || c == '"' || c == '\'')
                {
                    break;
                }

                pos++;
            }

            if (pos == start)
            {
                throw Error(new TextBuilder().Append("Unexpected character '").Append(src[pos]).Append("' in tag <").Append(element.Name).Append(">.").ToString(), pos);
            }

            string name = Txt.ToLower(Txt.Sub(src, start, pos - start));
            if (element.HasAttribute(name))
            {
                throw Error(new TextBuilder().Append("Duplicate attribute '").Append(name).Append("' in tag <").Append(element.Name).Append(">.").ToString(), start);
            }

            SkipWhitespace();
            if (pos >= src.Length || src[pos] != '=')
            {
                element.AddAttribute(new HtmlAttribute(name, null));
                return;
            }

            pos++; // '='
            SkipWhitespace();
            if (pos >= src.Length)
            {
                throw Error("Missing attribute value.", start);
            }

            char quote = src[pos];
            if (quote == '"' || quote == '\'')
            {
                int close = Txt.Find(src, quote, pos + 1);
                if (close < 0)
                {
                    throw Error(new TextBuilder().Append("Value of attribute '").Append(name).Append("' is not terminated.").ToString(), pos);
                }

                element.AddAttribute(new HtmlAttribute(name, Txt.Sub(src, pos + 1, close - pos - 1), quote));
                pos = close + 1;
                return;
            }

            int valueStart = pos;
            while (pos < src.Length && !Txt.IsWhitespace(src[pos]) && src[pos] != '>')
            {
                if (src[pos] == '/' && pos + 1 < src.Length && src[pos + 1] == '>')
                {
                    break;
                }

                pos++;
            }

            if (pos == valueStart)
            {
                throw Error(new TextBuilder().Append("Missing value of attribute '").Append(name).Append("'.").ToString(), pos);
            }

            element.AddAttribute(new HtmlAttribute(name, Txt.Sub(src, valueStart, pos - valueStart)));
        }

        private void ParseRawText(HtmlNode element)
        {
            string closing = Txt.Concat("</", element.Name);
            int end = Txt.Find(src, closing, pos, true);
            if (end < 0)
            {
                throw Error(new TextBuilder().Append("Tag <").Append(element.Name).Append("> is never closed.").ToString(), element.Line, element.Column);
            }

            if (end > pos)
            {
                HtmlNode text = HtmlNode.CreateText(Txt.Sub(src, pos, end - pos));
                Place(text, pos);
                element.AppendChild(text);
            }

            int close = Txt.Find(src, '>', end);
            if (close < 0)
            {
                throw Error("Closing tag is not terminated with '>'.", end);
            }

            pos = close + 1;
        }

        private void ParseClosingTag()
        {
            int start = pos;
            pos += 2; // "</"
            string name = Txt.ToLower(ReadName());
            if (name.Length == 0)
            {
                throw Error("Closing tag without a name.", start);
            }

            SkipWhitespace();
            if (pos >= src.Length || src[pos] != '>')
            {
                throw Error(new TextBuilder().Append("Closing tag </").Append(name).Append(" is not terminated with '>'.").ToString(), start);
            }

            pos++;

            if (HtmlSpec.IsVoidElement(name))
            {
                // </img>, </br> ... carry no information, void elements are already closed.
                return;
            }

            HtmlNode top = open.Peek();
            if (top.Type == HtmlNodeType.Element && Txt.AreEqual(top.Name, name))
            {
                open.Pop();
                return;
            }

            if (top.Type == HtmlNodeType.Element)
            {
                throw Error(
                    new TextBuilder().Append("Expected </").Append(top.Name).Append("> (opened at line ").Append(top.Line)
                        .Append(", column ").Append(top.Column).Append(") but found </").Append(name).Append(">.").ToString(),
                    start);
            }

            throw Error(new TextBuilder().Append("Closing tag </").Append(name).Append("> has no matching opening tag.").ToString(), start);
        }

        private void ParseText()
        {
            int start = pos;
            while (pos < src.Length && src[pos] != '<')
            {
                pos++;
            }

            AddText(start, pos);
        }

        private void AddText(int start, int end)
        {
            HtmlNode parent = open.Peek();
            string raw = Txt.Sub(src, start, end - start);
            bool preformatted = parent.Type == HtmlNodeType.Element && HtmlSpec.IsPreformatted(parent.Name);
            string text = preformatted ? raw : Txt.CollapseWhitespace(raw);
            if (text.Length == 0)
            {
                return;
            }

            if (!preformatted)
            {
                // Keep one separating space next to sibling elements ("Hello <b>world</b>"),
                // but not at the start of an element or before its closing tag.
                bool spaceBefore = Txt.IsWhitespace(raw[0]) && parent.Children.Count > 0;
                bool spaceAfter = Txt.IsWhitespace(raw[raw.Length - 1]) && end < src.Length && !Txt.MatchAt(src, end, "</");
                if (spaceBefore || spaceAfter)
                {
                    text = new TextBuilder().Append(spaceBefore ? " " : string.Empty).Append(text)
                        .Append(spaceAfter ? " " : string.Empty).ToString();
                }
            }

            // Merge with a previous text sibling (happens with a lone '<').
            int last = parent.Children.Count - 1;
            if (last >= 0 && parent.Children[last].Type == HtmlNodeType.Text)
            {
                HtmlNode previous = parent.Children[last];
                bool alreadySpaced = text[0] == ' ' || (previous.Text.Length > 0 && previous.Text[previous.Text.Length - 1] == ' ');
                string joiner = !preformatted && !alreadySpaced && Txt.IsWhitespace(raw[0]) ? " " : string.Empty;
                previous.Text = new TextBuilder().Append(previous.Text).Append(joiner).Append(text).ToString();
                return;
            }

            HtmlNode node = HtmlNode.CreateText(text);
            Place(node, start);
            parent.AppendChild(node);
        }

        private string ReadName()
        {
            int start = pos;
            while (pos < src.Length)
            {
                char c = src[pos];
                if (Txt.IsLetter(c) || Txt.IsDigit(c) || c == '-' || c == '_' || c == ':' || c == '.')
                {
                    pos++;
                }
                else
                {
                    break;
                }
            }

            return Txt.Sub(src, start, pos - start);
        }

        private void SkipWhitespace()
        {
            while (pos < src.Length && Txt.IsWhitespace(src[pos]))
            {
                pos++;
            }
        }

        private void Place(HtmlNode node, int index)
        {
            Locate(index, out int line, out int column);
            node.Line = line;
            node.Column = column;
        }

        private HtmlParseException Error(string message, int index)
        {
            Locate(index, out int line, out int column);
            return new HtmlParseException(message, line, column);
        }

        private static HtmlParseException Error(string message, int line, int column) => new HtmlParseException(message, line, column);

        private int lastLocateIndex;
        private int lastLine = 1;
        private int lastColumn = 1;

        /// <summary>Converts a character index to line/column. Incremental, because indexes grow monotonically.</summary>
        private void Locate(int index, out int line, out int column)
        {
            if (index < lastLocateIndex)
            {
                lastLocateIndex = 0;
                lastLine = 1;
                lastColumn = 1;
            }

            for (int i = lastLocateIndex; i < index && i < src.Length; i++)
            {
                if (src[i] == '\n')
                {
                    lastLine++;
                    lastColumn = 1;
                }
                else
                {
                    lastColumn++;
                }
            }

            lastLocateIndex = index;
            line = lastLine;
            column = lastColumn;
        }
    }
}
