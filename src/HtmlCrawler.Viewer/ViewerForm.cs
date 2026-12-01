using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using HtmlCrawler.Core.Archive;
using HtmlCrawler.Core.Compression;
using HtmlCrawler.Core.Dom;
using HtmlDocument = HtmlCrawler.Core.Dom.HtmlDocument;
using HtmlCrawler.Core.Parsing;

namespace HtmlCrawler.Viewer
{
    /// <summary>Window that renders an HTML document (or .hca archive) with GDI.</summary>
    internal sealed class ViewerForm : Form
    {
        private readonly Canvas canvas = new Canvas();
        private readonly ToolStripStatusLabel status = new ToolStripStatusLabel();
        private string currentPath;
        private HtmlLayout layout;

        public ViewerForm(string path)
        {
            Text = "HTML Crawler - Viewer";
            ClientSize = new Size(640, 720);
            StartPosition = FormStartPosition.CenterScreen;

            var menu = new MenuStrip();
            var file = new ToolStripMenuItem("&File");
            file.DropDownItems.Add(new ToolStripMenuItem("&Open...", null, (s, e) => OpenDialog(), Keys.Control | Keys.O));
            file.DropDownItems.Add(new ToolStripMenuItem("&Reload", null, (s, e) => Open(currentPath), Keys.F5));
            file.DropDownItems.Add(new ToolStripSeparator());
            file.DropDownItems.Add("E&xit", null, (s, e) => Close());
            menu.Items.Add(file);

            var statusStrip = new StatusStrip();
            statusStrip.Items.Add(status);

            canvas.Dock = DockStyle.Fill;
            canvas.BackColor = Color.FromArgb(240, 240, 240);
            canvas.Resize += (s, e) => Relayout();

            Controls.Add(canvas);
            Controls.Add(statusStrip);
            Controls.Add(menu);
            MainMenuStrip = menu;

            if (path != null)
            {
                Load += (s, e) => Open(path);
            }
            else
            {
                status.Text = "File > Open to choose an .html or .hca file.";
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                layout?.Dispose();
            }

            base.Dispose(disposing);
        }

        private void OpenDialog()
        {
            using (var dialog = new OpenFileDialog { Filter = "HTML or archive|*.html;*.htm;*.hca|All files|*.*" })
            {
                if (dialog.ShowDialog(this) == DialogResult.OK)
                {
                    Open(dialog.FileName);
                }
            }
        }

        private void Open(string path)
        {
            if (path == null)
            {
                return;
            }

            try
            {
                HtmlDocument document = HtmlArchive.IsArchive(path)
                    ? HtmlArchive.Load(path, out _, Path.Combine(Path.GetTempPath(), "HtmlCrawlerViewer", Path.GetFileNameWithoutExtension(path)))
                    : HtmlDocument.Load(path);
                layout?.Dispose();
                layout = new HtmlLayout(document);
                currentPath = path;
                Text = "HTML Crawler - Viewer - " + Path.GetFileName(path);
                status.Text = path;
                Relayout();
            }
            catch (Exception e) when (e is HtmlParseException || e is CorruptDataException || e is IOException || e is UnauthorizedAccessException)
            {
                MessageBox.Show(this, e.Message, "Cannot open the document", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void Relayout()
        {
            if (layout == null)
            {
                return;
            }

            layout.Run(canvas.ClientSize.Width - SystemInformation.VerticalScrollBarWidth);
            canvas.Content = layout;
            canvas.AutoScrollMinSize = new Size((int)layout.ContentWidth, (int)layout.ContentHeight);
            canvas.Invalidate();
        }

        /// <summary>Double-buffered scrollable surface that replays the layout's draw commands.</summary>
        private sealed class Canvas : Panel
        {
            public Canvas()
            {
                DoubleBuffered = true;
                AutoScroll = true;
                ResizeRedraw = true;
            }

            [System.ComponentModel.DesignerSerializationVisibility(System.ComponentModel.DesignerSerializationVisibility.Hidden)]
            public HtmlLayout Content { get; set; }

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

            protected override void OnPaint(PaintEventArgs e)
            {
                base.OnPaint(e);
                if (Content == null)
                {
                    return;
                }

                e.Graphics.TranslateTransform(AutoScrollPosition.X, AutoScrollPosition.Y);
                for (int i = 0; i < Content.Commands.Count; i++)
                {
                    HtmlLayout.Draw(e.Graphics, Content.Commands[i]);
                }
            }
        }
    }
}
