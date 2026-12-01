using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;
using HtmlCrawler.Core.Collections;
using HtmlCrawler.Core.Dom;
using HtmlCrawler.Core.Query;
using HtmlCrawler.Core.Text;

namespace HtmlCrawler.Viewer
{
    /// <summary>
    /// Graphical view of the document tree: colour-coded node cards joined by curved connectors,
    /// laid out left to right (depth = column). Supports zoom (mouse wheel), pan (drag), fit (double-click),
    /// selection (click) and highlighting of XPath matches. Nodes shared after COPY get a "shared xN" badge.
    /// </summary>
    internal sealed class TreeDiagram : Control
    {
        private const int MaxNodes = 4000;
        private const float ColumnGap = 64f;
        private const float RowGap = 10f;

        private static readonly Color Background = Color.FromArgb(24, 26, 34);
        private static readonly Color GridDot = Color.FromArgb(38, 41, 54);
        private static readonly Color Edge = Color.FromArgb(78, 84, 108);
        private static readonly Color EdgeActive = Color.FromArgb(255, 214, 102);
        private static readonly Color MatchGlow = Color.FromArgb(255, 214, 102);
        private static readonly Color SharedColor = Color.FromArgb(255, 170, 60);

        private readonly Font titleFont = new Font("Segoe UI Semibold", 9.5f);
        private readonly Font subtitleFont = new Font("Segoe UI", 8f);
        private readonly Font hudFont = new Font("Segoe UI", 8.5f);

        private readonly MyList<Card> cards = new MyList<Card>();
        private StringMap<bool> matches = new StringMap<bool>();
        private Card root;
        private Card selected;
        private int hiddenNodes;
        private RectangleF bounds;

        private float zoom = 1f;
        private PointF pan = new PointF(20, 20);
        private Point dragStart;
        private PointF panStart;
        private bool dragging;
        private bool moved;

        public TreeDiagram()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            BackColor = Background;
        }

        /// <summary>Raised when the user clicks a node card.</summary>
        public event Action<Card> NodeSelected;

        public Card Selected => selected;

        /// <summary>A node card of the diagram.</summary>
        internal sealed class Card
        {
            public HtmlNode Node;
            public string Key;     // NodePath key, same as XPath results
            public string XPath;   // e.g. /html/body/div/p[2]
            public string Title;
            public string Subtitle;
            public Color Color;
            public RectangleF Box;
            public Card Parent;
            public MyList<Card> Children = new MyList<Card>();
        }

        public void SetDocument(HtmlNode documentRoot)
        {
            cards.Clear();
            matches = new StringMap<bool>();
            selected = null;
            hiddenNodes = 0;
            root = documentRoot == null ? null : Build(documentRoot, NodePath.ForRoot(documentRoot), null, "");
            if (root != null)
            {
                Arrange();
            }

            FitToView();
        }

        /// <summary>Highlights the cards whose NodePath key is in <paramref name="keys"/>.</summary>
        public void Highlight(StringMap<bool> keys)
        {
            matches = keys ?? new StringMap<bool>();
            Invalidate();
        }

        /// <summary>Selects the first card that shows <paramref name="node"/> and scrolls it into view.</summary>
        public void SelectNode(HtmlNode node)
        {
            for (int i = 0; i < cards.Count; i++)
            {
                if (ReferenceEquals(cards[i].Node, node))
                {
                    Select(cards[i], true);
                    return;
                }
            }
        }

        public void FitToView()
        {
            if (root == null || bounds.Width <= 0 || Width < 50 || Height < 50)
            {
                Invalidate();
                return;
            }

            float sx = (Width - 40) / bounds.Width;
            float sy = (Height - 70) / bounds.Height;
            zoom = Clamp(sx < sy ? sx : sy, 0.08f, 1.4f);
            pan = new PointF(
                (Width - bounds.Width * zoom) / 2 - bounds.X * zoom,
                (Height - 30 - bounds.Height * zoom) / 2 - bounds.Y * zoom);
            Invalidate();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                titleFont.Dispose();
                subtitleFont.Dispose();
                hudFont.Dispose();
            }

            base.Dispose(disposing);
        }

        // ---------------------------------------------------------------- model

        private Card Build(HtmlNode node, NodePath path, Card parent, string parentXPath)
        {
            var card = new Card
            {
                Node = node,
                Key = path.Key(),
                Parent = parent,
                XPath = parent == null ? "//" : Txt.Concat(Txt.AreEqual(parentXPath, "//") ? "" : parentXPath, Step(node, path)),
            };
            Describe(card);
            cards.Add(card);

            for (int i = 0; i < node.Children.Count; i++)
            {
                if (cards.Count >= MaxNodes)
                {
                    hiddenNodes += node.Children.Count - i;
                    break;
                }

                card.Children.Add(Build(node.Children[i], path.Child(i), card, card.XPath));
            }

            return card;
        }

        /// <summary>One XPath step that selects exactly this node among its siblings.</summary>
        private static string Step(HtmlNode node, NodePath path)
        {
            HtmlNode parent = path.Parent.Node;
            string name = node.Type == HtmlNodeType.Element ? node.Name : node.Type == HtmlNodeType.Text ? "text()" : "node()";
            int position = 0;
            int same = 0;
            for (int i = 0; i < parent.Children.Count; i++)
            {
                HtmlNode sibling = parent.Children[i];
                bool sameKind = node.Type == HtmlNodeType.Element
                    ? sibling.IsElement && Txt.AreEqual(sibling.Name, node.Name)
                    : node.Type == HtmlNodeType.Text ? sibling.Type == HtmlNodeType.Text : true;
                if (sameKind)
                {
                    same++;
                    if (i == path.Index)
                    {
                        position = same;
                    }
                }
            }

            var sb = new TextBuilder().Append('/').Append(name);
            if (same > 1)
            {
                sb.Append('[').Append(position).Append(']');
            }

            return sb.ToString();
        }

        private static void Describe(Card card)
        {
            HtmlNode node = card.Node;
            switch (node.Type)
            {
                case HtmlNodeType.Document:
                    card.Title = "#document";
                    card.Color = Color.FromArgb(96, 104, 140);
                    return;
                case HtmlNodeType.Text:
                    card.Title = Shorten(Txt.Concat(Txt.Concat("\"", node.Text), "\""), 28);
                    card.Subtitle = "text";
                    card.Color = Color.FromArgb(70, 76, 98);
                    return;
                case HtmlNodeType.Comment:
                    card.Title = "<!-- -->";
                    card.Subtitle = Shorten(node.Text, 24);
                    card.Color = Color.FromArgb(84, 84, 84);
                    return;
                case HtmlNodeType.Doctype:
                    card.Title = "<!DOCTYPE>";
                    card.Color = Color.FromArgb(84, 84, 84);
                    return;
            }

            card.Title = Txt.Concat(Txt.Concat("<", node.Name), ">");
            var attributes = new TextBuilder();
            for (int i = 0; i < node.Attributes.Count; i++)
            {
                if (i > 0)
                {
                    attributes.Append(' ');
                }

                attributes.Append(node.Attributes[i].Name);
                if (node.Attributes[i].Value != null)
                {
                    attributes.Append("='").Append(node.Attributes[i].Value).Append('\'');
                }
            }

            card.Subtitle = attributes.Length == 0 ? null : Shorten(attributes.ToString(), 30);
            card.Color = ColorFor(node.Name);
        }

        private static Color ColorFor(string tag)
        {
            switch (tag)
            {
                case "html":
                case "head":
                case "body":
                case "title":
                    return Color.FromArgb(124, 92, 255);   // document structure
                case "table":
                case "thead":
                case "tbody":
                case "tr":
                case "td":
                case "th":
                    return Color.FromArgb(242, 140, 40);   // tables
                case "a":
                    return Color.FromArgb(236, 72, 130);   // links
                case "img":
                    return Color.FromArgb(34, 180, 110);   // images
                case "p":
                case "span":
                case "b":
                case "strong":
                case "i":
                case "em":
                case "u":
                case "h1":
                case "h2":
                case "h3":
                case "h4":
                case "h5":
                case "h6":
                    return Color.FromArgb(20, 160, 170);   // text content
                default:
                    return Color.FromArgb(52, 120, 230);   // containers (div, ul, li, ...)
            }
        }

        /// <summary>Left-to-right tidy layout: columns by depth, leaves stacked, parents centred on their children.</summary>
        private void Arrange()
        {
            var columnWidth = new MyList<float>();
            using (Graphics g = CreateGraphics())
            {
                for (int i = 0; i < cards.Count; i++)
                {
                    Card c = cards[i];
                    SizeF title = g.MeasureString(c.Title, titleFont);
                    SizeF sub = c.Subtitle == null ? SizeF.Empty : g.MeasureString(c.Subtitle, subtitleFont);
                    float w = (title.Width > sub.Width ? title.Width : sub.Width) + 22;
                    float h = c.Subtitle == null ? 28 : 42;
                    c.Box = new RectangleF(0, 0, w, h);

                    int depth = Depth(c);
                    while (columnWidth.Count <= depth)
                    {
                        columnWidth.Add(0);
                    }

                    if (w > columnWidth[depth])
                    {
                        columnWidth[depth] = w;
                    }
                }
            }

            var columnX = new float[columnWidth.Count];
            float x = 0;
            for (int d = 0; d < columnWidth.Count; d++)
            {
                columnX[d] = x;
                x += columnWidth[d] + ColumnGap;
            }

            float nextY = 0;
            Place(root, 0, columnX, ref nextY);
            bounds = new RectangleF(0, 0, x - ColumnGap, nextY);
        }

        private static void Place(Card card, int depth, float[] columnX, ref float nextY)
        {
            float y;
            if (card.Children.Count == 0)
            {
                y = nextY;
                nextY += card.Box.Height + RowGap;
            }
            else
            {
                for (int i = 0; i < card.Children.Count; i++)
                {
                    Place(card.Children[i], depth + 1, columnX, ref nextY);
                }

                Card first = card.Children[0];
                Card last = card.Children[card.Children.Count - 1];
                float center = (first.Box.Top + last.Box.Bottom) / 2;
                y = center - card.Box.Height / 2;
            }

            card.Box = new RectangleF(columnX[depth], y, card.Box.Width, card.Box.Height);
        }

        private static int Depth(Card c)
        {
            int d = 0;
            for (Card p = c.Parent; p != null; p = p.Parent)
            {
                d++;
            }

            return d;
        }

        // ---------------------------------------------------------------- painting

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Background);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;

            DrawGrid(g);
            if (root == null)
            {
                return;
            }

            GraphicsState state = g.Save();
            g.TranslateTransform(pan.X, pan.Y);
            g.ScaleTransform(zoom, zoom);
            RectangleF visible = new RectangleF(-pan.X / zoom, -pan.Y / zoom, Width / zoom, Height / zoom);

            using (var edgePen = new Pen(Edge, 1.6f))
            using (var activePen = new Pen(EdgeActive, 2.6f))
            {
                for (int i = 0; i < cards.Count; i++)
                {
                    Card c = cards[i];
                    if (c.Parent != null && Overlaps(visible, c.Parent.Box, c.Box))
                    {
                        DrawConnector(g, c.Parent.Box, c.Box, IsOnSelectedBranch(c) ? activePen : edgePen);
                    }
                }
            }

            for (int i = 0; i < cards.Count; i++)
            {
                if (cards[i].Box.IntersectsWith(visible))
                {
                    DrawCard(g, cards[i]);
                }
            }

            g.Restore(state);
            DrawLegend(g);
        }

        private void DrawGrid(Graphics g)
        {
            float step = 24 * zoom;
            if (step < 8)
            {
                return;
            }

            float ox = pan.X % step;
            float oy = pan.Y % step;
            using (var brush = new SolidBrush(GridDot))
            {
                for (float x = ox; x < Width; x += step)
                {
                    for (float y = oy; y < Height; y += step)
                    {
                        g.FillRectangle(brush, x, y, 1.5f, 1.5f);
                    }
                }
            }
        }

        private static void DrawConnector(Graphics g, RectangleF from, RectangleF to, Pen pen)
        {
            var start = new PointF(from.Right, from.Top + from.Height / 2);
            var end = new PointF(to.Left, to.Top + to.Height / 2);
            float mid = (start.X + end.X) / 2;
            g.DrawBezier(pen, start, new PointF(mid, start.Y), new PointF(mid, end.Y), end);
            using (var dot = new SolidBrush(pen.Color))
            {
                g.FillEllipse(dot, end.X - 3, end.Y - 3, 6, 6);
            }
        }

        private void DrawCard(Graphics g, Card c)
        {
            RectangleF box = c.Box;
            bool isMatch = matches.ContainsKey(c.Key);
            bool isSelected = ReferenceEquals(c, selected);
            bool shared = c.Node.RefCount > 1;

            if (isMatch)
            {
                for (int i = 4; i >= 1; i--)
                {
                    using (var glow = new Pen(Color.FromArgb(28 * (5 - i), MatchGlow), i * 3))
                    using (GraphicsPath p = Rounded(Inflate(box, i * 1.5f), 10))
                    {
                        g.DrawPath(glow, p);
                    }
                }
            }

            using (GraphicsPath shadow = Rounded(new RectangleF(box.X + 3, box.Y + 4, box.Width, box.Height), 8))
            using (var shadowBrush = new SolidBrush(Color.FromArgb(90, 0, 0, 0)))
            {
                g.FillPath(shadowBrush, shadow);
            }

            using (GraphicsPath path = Rounded(box, 8))
            {
                Color top = Lighten(c.Color, 0.25f);
                Color bottom = Darken(c.Color, 0.25f);
                using (var fill = new LinearGradientBrush(new PointF(box.X, box.Y - 1), new PointF(box.X, box.Bottom + 1), top, bottom))
                {
                    g.FillPath(fill, path);
                }

                // Accent strip on the left edge.
                using (var accent = new SolidBrush(Lighten(c.Color, 0.5f)))
                {
                    g.SetClip(path);
                    g.FillRectangle(accent, box.X, box.Y, 4, box.Height);
                    g.ResetClip();
                }

                if (shared)
                {
                    using (var pen = new Pen(SharedColor, 2f) { DashStyle = DashStyle.Dash })
                    {
                        g.DrawPath(pen, path);
                    }
                }
                else
                {
                    using (var pen = new Pen(Color.FromArgb(70, 255, 255, 255), 1f))
                    {
                        g.DrawPath(pen, path);
                    }
                }

                if (isSelected)
                {
                    using (var pen = new Pen(Color.White, 2.5f))
                    {
                        g.DrawPath(pen, path);
                    }
                }
            }

            g.DrawString(c.Title, titleFont, Brushes.White, box.X + 10, box.Y + 5);
            if (c.Subtitle != null)
            {
                using (var brush = new SolidBrush(Color.FromArgb(215, 230, 235, 255)))
                {
                    g.DrawString(c.Subtitle, subtitleFont, brush, box.X + 10, box.Y + 23);
                }
            }

            if (shared)
            {
                string badge = Txt.Concat("shared x", Txt.FromInt(c.Node.RefCount));
                SizeF size = g.MeasureString(badge, subtitleFont);
                var pill = new RectangleF(box.Right - size.Width - 4, box.Y - size.Height / 2 - 2, size.Width + 8, size.Height + 2);
                using (GraphicsPath p = Rounded(pill, pill.Height / 2))
                using (var brush = new SolidBrush(SharedColor))
                {
                    g.FillPath(brush, p);
                }

                g.DrawString(badge, subtitleFont, Brushes.Black, pill.X + 4, pill.Y + 1);
            }
        }

        private void DrawLegend(Graphics g)
        {
            string[] names = { "structure", "container", "text content", "table", "link", "image", "text node", "shared (COPY)" };
            Color[] colors =
            {
                ColorFor("html"), ColorFor("div"), ColorFor("p"), ColorFor("td"), ColorFor("a"), ColorFor("img"),
                Color.FromArgb(70, 76, 98), SharedColor,
            };

            float x = 10;
            float y = Height - 26;
            using (var panel = new SolidBrush(Color.FromArgb(200, 16, 18, 24)))
            {
                g.FillRectangle(panel, 0, Height - 34, Width, 34);
            }

            using (var text = new SolidBrush(Color.FromArgb(200, 210, 215, 230)))
            {
                for (int i = 0; i < names.Length; i++)
                {
                    using (var chip = new SolidBrush(colors[i]))
                    using (GraphicsPath p = Rounded(new RectangleF(x, y + 2, 12, 12), 3))
                    {
                        g.FillPath(chip, p);
                    }

                    g.DrawString(names[i], hudFont, text, x + 16, y);
                    x += 22 + g.MeasureString(names[i], hudFont).Width;
                }

                string info = new TextBuilder().Append(cards.Count).Append(" nodes").Append(hiddenNodes > 0 ? Txt.Concat(" (+", Txt.Concat(Txt.FromInt(hiddenNodes), " hidden)")) : "")
                    .Append("   zoom ").Append((int)(zoom * 100 + 0.5f)).Append('%').ToString();
                SizeF size = g.MeasureString(info, hudFont);
                g.DrawString(info, hudFont, text, Width - size.Width - 10, y);
            }
        }

        private bool IsOnSelectedBranch(Card c)
        {
            if (selected == null)
            {
                return false;
            }

            // Edge belongs to the path root -> selected, or to the selected subtree.
            for (Card p = selected; p != null; p = p.Parent)
            {
                if (ReferenceEquals(p, c))
                {
                    return true;
                }
            }

            for (Card p = c.Parent; p != null; p = p.Parent)
            {
                if (ReferenceEquals(p, selected))
                {
                    return true;
                }
            }

            return false;
        }

        // ---------------------------------------------------------------- interaction

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Focus();
            dragging = true;
            moved = false;
            dragStart = e.Location;
            panStart = pan;
            Cursor = Cursors.SizeAll;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (dragging)
            {
                int dx = e.X - dragStart.X;
                int dy = e.Y - dragStart.Y;
                if (dx * dx + dy * dy > 9)
                {
                    moved = true;
                }

                pan = new PointF(panStart.X + dx, panStart.Y + dy);
                Invalidate();
                return;
            }

            Cursor = HitTest(e.Location) != null ? Cursors.Hand : Cursors.Default;
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            bool wasPressed = dragging;
            dragging = false;
            Cursor = Cursors.Default;
            if (wasPressed && !moved && e.Button == MouseButtons.Left)
            {
                Card hit = HitTest(e.Location);
                if (hit != null)
                {
                    Select(hit, false);
                }
            }
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e);
            if (HitTest(e.Location) == null)
            {
                FitToView();
            }
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            float factor = e.Delta > 0 ? 1.15f : 1 / 1.15f;
            float newZoom = Clamp(zoom * factor, 0.05f, 3f);

            // Keep the point under the cursor fixed.
            float wx = (e.X - pan.X) / zoom;
            float wy = (e.Y - pan.Y) / zoom;
            zoom = newZoom;
            pan = new PointF(e.X - wx * zoom, e.Y - wy * zoom);
            Invalidate();
        }

        private void Select(Card card, bool scrollIntoView)
        {
            selected = card;
            if (scrollIntoView)
            {
                float cx = card.Box.X + card.Box.Width / 2;
                float cy = card.Box.Y + card.Box.Height / 2;
                if (zoom < 0.6f)
                {
                    zoom = 0.8f;
                }

                pan = new PointF(Width / 2f - cx * zoom, (Height - 34) / 2f - cy * zoom);
            }

            Invalidate();
            NodeSelected?.Invoke(card);
        }

        private Card HitTest(Point screen)
        {
            float wx = (screen.X - pan.X) / zoom;
            float wy = (screen.Y - pan.Y) / zoom;
            for (int i = cards.Count - 1; i >= 0; i--)
            {
                if (cards[i].Box.Contains(wx, wy))
                {
                    return cards[i];
                }
            }

            return null;
        }

        // ---------------------------------------------------------------- helpers

        private static bool Overlaps(RectangleF visible, RectangleF a, RectangleF b) =>
            RectangleF.Union(a, b).IntersectsWith(visible);

        private static RectangleF Inflate(RectangleF r, float d) => new RectangleF(r.X - d, r.Y - d, r.Width + 2 * d, r.Height + 2 * d);

        private static GraphicsPath Rounded(RectangleF r, float radius)
        {
            float d = radius * 2;
            if (d > r.Height)
            {
                d = r.Height;
            }

            var path = new GraphicsPath();
            path.AddArc(r.X, r.Y, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        private static Color Lighten(Color c, float amount) => Color.FromArgb(
            c.A, (int)(c.R + (255 - c.R) * amount), (int)(c.G + (255 - c.G) * amount), (int)(c.B + (255 - c.B) * amount));

        private static Color Darken(Color c, float amount) => Color.FromArgb(
            c.A, (int)(c.R * (1 - amount)), (int)(c.G * (1 - amount)), (int)(c.B * (1 - amount)));

        private static float Clamp(float v, float min, float max) => v < min ? min : v > max ? max : v;

        private static string Shorten(string s, int max) =>
            s.Length <= max ? s : Txt.Concat(Txt.Sub(s, 0, max - 1), "…");
    }
}
