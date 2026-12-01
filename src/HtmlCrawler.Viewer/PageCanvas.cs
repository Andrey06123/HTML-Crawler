using System;
using System.Drawing;
using System.Windows.Forms;
using HtmlCrawler.Core.Collections;
using HtmlCrawler.Core.Dom;

namespace HtmlCrawler.Viewer
{
    /// <summary>Double-buffered scrollable surface that replays the layout's draw commands and highlights nodes.</summary>
    internal sealed class PageCanvas : Panel
    {
        private IntSet highlighted = new IntSet();

        public PageCanvas()
        {
            DoubleBuffered = true;
            AutoScroll = true;
            ResizeRedraw = true;
            BackColor = Color.FromArgb(240, 240, 240);
        }

        /// <summary>Raised with the HTML node under the mouse when the page is clicked.</summary>
        public event Action<HtmlNode> NodeClicked;

        [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
        public HtmlLayout Content { get; set; }

        /// <summary>Highlights everything drawn for the given node ids.</summary>
        public void Highlight(IntSet nodeIds)
        {
            highlighted = nodeIds ?? new IntSet();
            Invalidate();
        }

        protected override void OnScroll(ScrollEventArgs se)
        {
            base.OnScroll(se);
            Invalidate();
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            Invalidate();
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (Content == null)
            {
                return;
            }

            float x = e.X - AutoScrollPosition.X;
            float y = e.Y - AutoScrollPosition.Y;
            for (int i = Content.Commands.Count - 1; i >= 0; i--)
            {
                DrawCommand c = Content.Commands[i];
                if (c.Source != null && x >= c.X && x <= c.X + c.Width && y >= c.Y && y <= c.Y + c.Height)
                {
                    NodeClicked?.Invoke(c.Source);
                    return;
                }
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (Content == null)
            {
                return;
            }

            e.Graphics.TranslateTransform(AutoScrollPosition.X, AutoScrollPosition.Y);
            using (var fill = new SolidBrush(Color.FromArgb(80, 255, 200, 40)))
            using (var outline = new Pen(Color.FromArgb(230, 200, 140, 0), 1f))
            {
                for (int i = 0; i < Content.Commands.Count; i++)
                {
                    DrawCommand c = Content.Commands[i];
                    if (c.Source != null && highlighted.Contains(c.Source.Id))
                    {
                        e.Graphics.FillRectangle(fill, c.X - 2, c.Y - 1, c.Width + 4, c.Height + 2);
                        e.Graphics.DrawRectangle(outline, c.X - 2, c.Y - 1, c.Width + 4, c.Height + 2);
                    }
                }
            }

            for (int i = 0; i < Content.Commands.Count; i++)
            {
                HtmlLayout.Draw(e.Graphics, Content.Commands[i]);
            }
        }
    }
}
