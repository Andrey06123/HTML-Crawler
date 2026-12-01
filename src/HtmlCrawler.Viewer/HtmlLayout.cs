using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using HtmlCrawler.Core.Collections;
using HtmlCrawler.Core.Dom;
using HtmlDocument = HtmlCrawler.Core.Dom.HtmlDocument;
using HtmlCrawler.Core.Text;

namespace HtmlCrawler.Viewer
{
    internal enum DrawKind
    {
        Text,
        Image,
        Border,
    }

    /// <summary>One positioned drawing operation produced by the layout.</summary>
    internal sealed class DrawCommand
    {
        public DrawKind Kind;
        public float X;
        public float Y;
        public float Width;
        public float Height;
        public string Text;
        public Font Font;
        public Color Color;
        public Image Image;

        /// <summary>The HTML node this drawing comes from (used to link the page with the tree view).</summary>
        public HtmlNode Source;

        public DrawCommand Offset(float dx, float dy)
        {
            var copy = (DrawCommand)MemberwiseClone();
            copy.X += dx;
            copy.Y += dy;
            return copy;
        }
    }

    /// <summary>Inline text style.</summary>
    internal sealed class TextStyle
    {
        public bool Bold;
        public bool Italic;
        public bool Underline;
        public float Size = 12f;
        public Color Color = Color.Black;

        public TextStyle With(Action<TextStyle> change)
        {
            var copy = (TextStyle)MemberwiseClone();
            change(copy);
            return copy;
        }
    }

    /// <summary>
    /// Very small HTML layout engine: block flow (p, div, headings, lists), inline text with word wrapping,
    /// links (blue, underlined), &lt;img&gt; for BMP files and tables with 1px cell borders.
    /// Text is measured and drawn with GDI (TextRenderer).
    /// </summary>
    internal sealed class HtmlLayout
    {
        private const TextFormatFlags Flags = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;
        private const float CellPadding = 3f;
        private const float CellSpacing = 2f;

        private readonly HtmlDocument document;
        private readonly StringMap<Font> fonts = new StringMap<Font>();
        private readonly StringMap<Image> images = new StringMap<Image>();

        public HtmlLayout(HtmlDocument document)
        {
            this.document = document;
        }

        public MyList<DrawCommand> Commands { get; private set; } = new MyList<DrawCommand>();

        public float ContentWidth { get; private set; }

        public float ContentHeight { get; private set; }

        public void Run(float width)
        {
            var flow = new Flow(this, 8, 8, width < 100 ? 100 : width - 16, new MyList<DrawCommand>());
            flow.Children(document.Root, new TextStyle());
            flow.EndLine();
            Commands = flow.Output;
            ContentWidth = flow.MaxRight + 8;
            ContentHeight = flow.Y + 8;
        }

        public void Dispose()
        {
            MyList<string> keys = fonts.Keys();
            for (int i = 0; i < keys.Count; i++)
            {
                fonts.TryGet(keys[i], out Font font);
                font.Dispose();
            }

            keys = images.Keys();
            for (int i = 0; i < keys.Count; i++)
            {
                images.TryGet(keys[i], out Image image);
                image?.Dispose();
            }
        }

        internal Font FontFor(TextStyle style)
        {
            FontStyle fs = FontStyle.Regular;
            if (style.Bold)
            {
                fs |= FontStyle.Bold;
            }

            if (style.Italic)
            {
                fs |= FontStyle.Italic;
            }

            if (style.Underline)
            {
                fs |= FontStyle.Underline;
            }

            string key = new TextBuilder().Append((int)fs).Append('/').Append((int)(style.Size * 10)).ToString();
            if (!fonts.TryGet(key, out Font font))
            {
                font = new Font("Times New Roman", style.Size, fs);
                fonts.Set(key, font);
            }

            return font;
        }

        internal static SizeF Measure(string text, Font font)
        {
            Size size = TextRenderer.MeasureText(text, font, new Size(int.MaxValue, int.MaxValue), Flags);
            return new SizeF(size.Width, size.Height);
        }

        /// <summary>Loads a BMP referenced by src (relative to the document); null for other formats/missing files.</summary>
        internal Image LoadImage(string src)
        {
            if (src == null || !Txt.EndsWith(Txt.Trim(src), ".bmp", true))
            {
                return null;
            }

            if (images.TryGet(src, out Image cached))
            {
                return cached;
            }

            Image image = null;
            try
            {
                string path = Path.Combine(document.BaseDirectory, Txt.Trim(src));
                if (File.Exists(path))
                {
                    using (var original = new Bitmap(path))
                    {
                        image = new Bitmap(original); // copy so the file is not kept locked
                    }
                }
            }
            catch (ArgumentException)
            {
                image = null; // not a valid bitmap
            }

            images.Set(src, image);
            return image;
        }

        internal static void Draw(Graphics g, DrawCommand c)
        {
            switch (c.Kind)
            {
                case DrawKind.Text:
                    TextRenderer.DrawText(g, c.Text, c.Font, new Point((int)c.X, (int)c.Y), c.Color, Flags);
                    break;
                case DrawKind.Image:
                    g.DrawImage(c.Image, c.X, c.Y, c.Width, c.Height);
                    break;
                default:
                    using (var pen = new Pen(c.Color, 1f))
                    {
                        g.DrawRectangle(pen, (int)c.X, (int)c.Y, (int)c.Width, (int)c.Height);
                    }

                    break;
            }
        }

        /// <summary>
        /// A block formatting context: lays out lines inside [X, X + Width] starting at Y.
        /// Inline items are collected per line and placed bottom-aligned when the line ends.
        /// </summary>
        private sealed class Flow
        {
            private readonly HtmlLayout owner;
            private readonly MyList<DrawCommand> line = new MyList<DrawCommand>();
            private float x;
            private float width;
            private float cursor;
            private bool pendingSpace;
            private HtmlNode currentSource;
            private float lastBottomMargin;

            public Flow(HtmlLayout owner, float x, float y, float width, MyList<DrawCommand> output)
            {
                this.owner = owner;
                this.x = x;
                this.width = width;
                Y = y;
                Output = output;
                MaxRight = x;
            }

            public float Y { get; private set; }

            public float MaxRight { get; private set; }

            public MyList<DrawCommand> Output { get; }

            public void Children(HtmlNode node, TextStyle style)
            {
                for (int i = 0; i < node.Children.Count; i++)
                {
                    Node(node.Children[i], style);
                }
            }

            public void EndLine()
            {
                if (line.Count == 0)
                {
                    return;
                }

                float height = 0;
                for (int i = 0; i < line.Count; i++)
                {
                    if (line[i].Height > height)
                    {
                        height = line[i].Height;
                    }
                }

                for (int i = 0; i < line.Count; i++)
                {
                    DrawCommand c = line[i];
                    c.Y = Y + height - c.Height;
                    Output.Add(c);
                }

                line.Clear();
                Y += height;
                cursor = 0;
                pendingSpace = false;
                lastBottomMargin = 0;
            }

            private void Node(HtmlNode node, TextStyle style)
            {
                switch (node.Type)
                {
                    case HtmlNodeType.Text:
                        currentSource = node;
                        Text(node.Text, style);
                        return;
                    case HtmlNodeType.Element:
                        Element(node, style);
                        return;
                    default:
                        return; // comments, doctype
                }
            }

            private void Element(HtmlNode node, TextStyle style)
            {
                switch (node.Name)
                {
                    case "head":
                    case "title":
                    case "script":
                    case "style":
                    case "meta":
                    case "link":
                        return;
                    case "br":
                        if (line.Count == 0)
                        {
                            Y += Measure("X", owner.FontFor(style)).Height;
                        }

                        EndLine();
                        return;
                    case "img":
                        Image(node);
                        return;
                    case "a":
                        Children(node, style.With(s =>
                        {
                            s.Color = Color.FromArgb(0, 0, 238);
                            s.Underline = true;
                        }));
                        return;
                    case "b":
                    case "strong":
                        Children(node, style.With(s => s.Bold = true));
                        return;
                    case "i":
                    case "em":
                        Children(node, style.With(s => s.Italic = true));
                        return;
                    case "u":
                        Children(node, style.With(s => s.Underline = true));
                        return;
                    case "table":
                        Table(node, style);
                        return;
                    case "p":
                        Block(node, style, 0.6f * Measure("X", owner.FontFor(style)).Height, 0);
                        return;
                    case "h1":
                    case "h2":
                    case "h3":
                    case "h4":
                    case "h5":
                    case "h6":
                        float size = node.Name[1] == '1' ? 24 : node.Name[1] == '2' ? 18 : node.Name[1] == '3' ? 14 : 12;
                        Block(node, style.With(s =>
                        {
                            s.Bold = true;
                            s.Size = size;
                        }), size * 0.6f, 0);
                        return;
                    case "ul":
                    case "ol":
                        Block(node, style, 6, 28);
                        return;
                    case "li":
                        EndLine();
                        cursor = 0;
                        currentSource = node;
                        AddWord("•", style, false);
                        cursor += 6;
                        Children(node, style);
                        EndLine();
                        return;
                    case "html":
                    case "body":
                    case "div":
                    case "section":
                    case "article":
                    case "header":
                    case "footer":
                    case "nav":
                    case "main":
                    case "form":
                    case "tr":
                    case "td":
                    case "th":
                    case "tbody":
                    case "thead":
                    case "tfoot":
                        Block(node, style, 0, 0);
                        return;
                    default:
                        Children(node, style); // span, font, label, ...: inline
                        return;
                }
            }

            private void Block(HtmlNode node, TextStyle style, float margin, float indent)
            {
                EndLine();
                if (margin > lastBottomMargin)
                {
                    Y += margin - lastBottomMargin; // collapse adjacent vertical margins
                }

                x += indent;
                width -= indent;
                Children(node, style);
                EndLine();
                x -= indent;
                width += indent;
                Y += margin;
                lastBottomMargin = margin;
            }

            private void Text(string text, TextStyle style)
            {
                Font font = owner.FontFor(style);
                MyList<string> words = Txt.SplitOn(Txt.CollapseWhitespace(text), ' ');
                bool leadingSpace = text.Length > 0 && Txt.IsWhitespace(text[0]);
                bool trailingSpace = text.Length > 0 && Txt.IsWhitespace(text[text.Length - 1]);
                for (int i = 0; i < words.Count; i++)
                {
                    if (words[i].Length == 0)
                    {
                        continue;
                    }

                    AddWord(words[i], style, i > 0 || leadingSpace || pendingSpace, font);
                }

                pendingSpace = trailingSpace;
            }

            private void AddWord(string word, TextStyle style, bool spaceBefore, Font font = null)
            {
                font = font ?? owner.FontFor(style);
                SizeF size = Measure(word, font);
                float space = spaceBefore && cursor > 0 ? Measure(" ", font).Width + 1 : 0;
                if (cursor > 0 && cursor + space + size.Width > width)
                {
                    EndLine();
                    space = 0;
                }

                Place(new DrawCommand
                {
                    Kind = DrawKind.Text,
                    Text = word,
                    Font = font,
                    Color = style.Color,
                    Width = size.Width,
                    Height = size.Height,
                }, space);
                pendingSpace = false;
            }

            private void Image(HtmlNode node)
            {
                currentSource = node;
                Image image = owner.LoadImage(node.GetAttribute("src"));
                float w = image?.Width ?? 24;
                float h = image?.Height ?? 24;
                if (Txt.TryParseInt(node.GetAttribute("width") ?? string.Empty, out int aw) && aw > 0)
                {
                    w = aw;
                }

                if (Txt.TryParseInt(node.GetAttribute("height") ?? string.Empty, out int ah) && ah > 0)
                {
                    h = ah;
                }

                float space = pendingSpace && cursor > 0 ? 4 : 0;
                if (cursor > 0 && cursor + space + w > width)
                {
                    EndLine();
                    space = 0;
                }

                Place(new DrawCommand
                {
                    Kind = image == null ? DrawKind.Border : DrawKind.Image, // missing/non-BMP: empty frame
                    Image = image,
                    Color = Color.Silver,
                    Width = w,
                    Height = h,
                }, space);
                pendingSpace = false;
            }

            private void Place(DrawCommand command, float space)
            {
                command.Source = command.Source ?? currentSource;
                command.X = x + cursor + space;
                cursor += space + command.Width;
                line.Add(command);
                if (command.X + command.Width > MaxRight)
                {
                    MaxRight = command.X + command.Width;
                }
            }

            private void Table(HtmlNode table, TextStyle style)
            {
                EndLine();
                MyList<HtmlNode> rows = new MyList<HtmlNode>();
                CollectRows(table, rows);
                if (rows.Count == 0)
                {
                    return;
                }

                // Column widths = widest natural content in the column.
                var widths = new MyList<float>();
                for (int r = 0; r < rows.Count; r++)
                {
                    MyList<HtmlNode> cells = Cells(rows[r]);
                    for (int c = 0; c < cells.Count; c++)
                    {
                        var probe = new Flow(owner, 0, 0, 100000, new MyList<DrawCommand>());
                        probe.Children(cells[c], CellStyle(cells[c], style));
                        probe.EndLine();
                        float natural = probe.MaxRight + 2 * CellPadding;
                        while (widths.Count <= c)
                        {
                            widths.Add(2 * CellPadding);
                        }

                        if (natural > widths[c])
                        {
                            widths[c] = natural;
                        }
                    }
                }

                // Shrink proportionally if the table is wider than the available space.
                float total = CellSpacing;
                for (int c = 0; c < widths.Count; c++)
                {
                    total += widths[c] + CellSpacing;
                }

                if (total > width && total > 0)
                {
                    float scale = width / total;
                    for (int c = 0; c < widths.Count; c++)
                    {
                        widths[c] = widths[c] * scale < 20 ? 20 : widths[c] * scale;
                    }
                }

                float top = Y + CellSpacing;
                for (int r = 0; r < rows.Count; r++)
                {
                    MyList<HtmlNode> cells = Cells(rows[r]);
                    float rowHeight = Measure("X", owner.FontFor(style)).Height + 2 * CellPadding;
                    var contents = new MyList<Flow>();
                    float cellX = x + CellSpacing;
                    for (int c = 0; c < cells.Count; c++)
                    {
                        var flow = new Flow(owner, cellX + CellPadding, top + CellPadding, widths[c] - 2 * CellPadding, Output);
                        flow.Children(cells[c], CellStyle(cells[c], style));
                        flow.EndLine();
                        float h = flow.Y - top + CellPadding;
                        if (h > rowHeight)
                        {
                            rowHeight = h;
                        }

                        contents.Add(flow);
                        cellX += widths[c] + CellSpacing;
                    }

                    cellX = x + CellSpacing;
                    for (int c = 0; c < cells.Count; c++)
                    {
                        Output.Add(new DrawCommand
                        {
                            Kind = DrawKind.Border,
                            Source = cells[c],
                            X = cellX,
                            Y = top,
                            Width = widths[c],
                            Height = rowHeight,
                            Color = Color.FromArgb(160, 160, 160),
                        });
                        if (cellX + widths[c] > MaxRight)
                        {
                            MaxRight = cellX + widths[c];
                        }

                        cellX += widths[c] + CellSpacing;
                    }

                    top += rowHeight + CellSpacing;
                }

                Y = top;
                lastBottomMargin = 0;
            }

            private static TextStyle CellStyle(HtmlNode cell, TextStyle style) =>
                Txt.AreEqual(cell.Name, "th") ? style.With(s => s.Bold = true) : style;

            private static void CollectRows(HtmlNode node, MyList<HtmlNode> rows)
            {
                for (int i = 0; i < node.Children.Count; i++)
                {
                    HtmlNode child = node.Children[i];
                    if (!child.IsElement)
                    {
                        continue;
                    }

                    if (Txt.AreEqual(child.Name, "tr"))
                    {
                        rows.Add(child);
                    }
                    else if (Txt.AreEqual(child.Name, "tbody") || Txt.AreEqual(child.Name, "thead") || Txt.AreEqual(child.Name, "tfoot"))
                    {
                        CollectRows(child, rows);
                    }
                }
            }

            private static MyList<HtmlNode> Cells(HtmlNode row)
            {
                var cells = new MyList<HtmlNode>();
                for (int i = 0; i < row.Children.Count; i++)
                {
                    HtmlNode child = row.Children[i];
                    if (child.IsElement && (Txt.AreEqual(child.Name, "td") || Txt.AreEqual(child.Name, "th")))
                    {
                        cells.Add(child);
                    }
                }

                return cells;
            }
        }
    }
}
