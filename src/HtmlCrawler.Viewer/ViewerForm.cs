using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;
using HtmlCrawler.Core.Archive;
using HtmlCrawler.Core.Collections;
using HtmlCrawler.Core.Compression;
using HtmlCrawler.Core.Dom;
using HtmlCrawler.Core.Parsing;
using HtmlCrawler.Core.Query;
using HtmlCrawler.Core.Text;
using HtmlDocument = HtmlCrawler.Core.Dom.HtmlDocument;

namespace HtmlCrawler.Viewer
{
    /// <summary>
    /// Main window: the rendered page (GDI) on the left, the graphical document tree on the right,
    /// an XPath box on top. Selecting a node in one view highlights it in the other.
    /// </summary>
    internal sealed class ViewerForm : Form
    {
        private readonly PageCanvas page = new PageCanvas();
        private readonly TreeDiagram tree = new TreeDiagram();
        private readonly ToolStripTextBox query = new ToolStripTextBox();
        private readonly ToolStripStatusLabel status = new ToolStripStatusLabel();
        private readonly ToolStripStatusLabel selection = new ToolStripStatusLabel();
        private HtmlDocument document;
        private HtmlLayout layout;
        private string currentPath;

        public ViewerForm(string path)
        {
            Text = "HTML Crawler - Viewer";
            Rectangle area = Screen.PrimaryScreen.WorkingArea;
            Size = new Size(area.Width * 9 / 10, area.Height * 9 / 10);
            StartPosition = FormStartPosition.CenterScreen;
            Font = new Font("Segoe UI", 9f);

            Controls.Add(BuildSplit());
            Controls.Add(BuildToolbar());
            Controls.Add(BuildMenu());
            Controls.Add(BuildStatus());

            page.Resize += (s, e) => Relayout();
            page.NodeClicked += node => tree.SelectNode(node);
            tree.NodeSelected += OnTreeSelection;

            Load += (s, e) =>
            {
                switch (path)
                {
                    case null:
                    case "--example":
                    case "--example=assignment":
                        Show(Examples.Assignment(), "Example: assignment document");
                        RunQuery();
                        break;
                    case "--example=copy":
                        Show(Examples.AssignmentAfterCopy(), "Example: after COPY - dashed cards are shared subtrees");
                        break;
                    case "--example=showcase":
                        Show(Examples.Showcase(), "Example: showcase page");
                        query.Text = "//td[. > 5]";
                        RunQuery();
                        break;
                    default:
                        Open(path);
                        break;
                }
            };
            Shown += (s, e) => tree.FitToView();
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                layout?.Dispose();
            }

            base.Dispose(disposing);
        }

        // ---------------------------------------------------------------- UI construction

        private MenuStrip BuildMenu()
        {
            var menu = new MenuStrip();
            var file = new ToolStripMenuItem("&File");
            file.DropDownItems.Add(new ToolStripMenuItem("&Open...", null, (s, e) => OpenDialog(), Keys.Control | Keys.O));
            file.DropDownItems.Add(new ToolStripMenuItem("&Reload", null, (s, e) => Open(currentPath), Keys.F5));
            file.DropDownItems.Add(new ToolStripSeparator());
            file.DropDownItems.Add("E&xit", null, (s, e) => Close());

            var examples = new ToolStripMenuItem("&Examples");
            examples.DropDownItems.Add("Assignment document", null, (s, e) => Show(Examples.Assignment(), "Example: assignment document"));
            examples.DropDownItems.Add("Assignment document after COPY (shared nodes)", null,
                (s, e) => Show(Examples.AssignmentAfterCopy(), "Example: after COPY - dashed cards are shared subtrees"));
            examples.DropDownItems.Add("Showcase page (headings, list, table, links)", null, (s, e) => Show(Examples.Showcase(), "Example: showcase page"));

            var view = new ToolStripMenuItem("&View");
            view.DropDownItems.Add(new ToolStripMenuItem("&Fit tree to window", null, (s, e) => tree.FitToView(), Keys.Control | Keys.D0));

            menu.Items.Add(file);
            menu.Items.Add(examples);
            menu.Items.Add(view);
            MainMenuStrip = menu;
            return menu;
        }

        private ToolStrip BuildToolbar()
        {
            var bar = new ToolStrip { GripStyle = ToolStripGripStyle.Hidden, Padding = new Padding(6, 2, 6, 2) };
            query.AutoSize = false;
            query.Width = 420;
            query.Font = new Font("Consolas", 10f);
            query.Text = "//html/body/table[@id='table2']/tr[2]/td";
            query.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Enter)
                {
                    e.SuppressKeyPress = true;
                    RunQuery();
                }
            };

            bar.Items.Add(new ToolStripLabel("XPath:"));
            bar.Items.Add(query);
            bar.Items.Add(new ToolStripButton("Find", null, (s, e) => RunQuery()) { DisplayStyle = ToolStripItemDisplayStyle.Text });
            bar.Items.Add(new ToolStripButton("Clear", null, (s, e) => ClearHighlight()) { DisplayStyle = ToolStripItemDisplayStyle.Text });
            bar.Items.Add(new ToolStripSeparator());

            var samples = new ToolStripDropDownButton("Try") { DisplayStyle = ToolStripItemDisplayStyle.Text };
            string[] tries =
            {
                "//html/body/p", "//html/body/p[2]", "//html/body/div/*", "//html/body/p[@id='p3']",
                "//td", "//td[. > 20]", "//a/@href", "//p[contains(., 'Text')]", "//*[@id]",
            };
            for (int i = 0; i < tries.Length; i++)
            {
                string text = tries[i];
                samples.DropDownItems.Add(text, null, (s, e) =>
                {
                    query.Text = text;
                    RunQuery();
                });
            }

            bar.Items.Add(samples);
            bar.Items.Add(new ToolStripSeparator());
            bar.Items.Add(new ToolStripButton("Fit tree", null, (s, e) => tree.FitToView()) { DisplayStyle = ToolStripItemDisplayStyle.Text });
            return bar;
        }

        private SplitContainer BuildSplit()
        {
            var split = new SplitContainer
            {
                Dock = DockStyle.Fill,
                SplitterWidth = 6,
                BackColor = Color.FromArgb(200, 200, 205),
            };

            page.Dock = DockStyle.Fill;
            tree.Dock = DockStyle.Fill;
            split.Panel1.Controls.Add(page);
            split.Panel1.Controls.Add(Header("Rendered page (GDI)", Color.FromArgb(230, 230, 234), Color.FromArgb(60, 60, 70)));
            split.Panel2.Controls.Add(tree);
            split.Panel2.Controls.Add(Header("Document tree  -  wheel: zoom, drag: pan, double-click: fit, click: select", Color.FromArgb(32, 35, 46), Color.FromArgb(190, 196, 220)));
            split.HandleCreated += (s, e) => split.SplitterDistance = 430;
            return split;
        }

        private static Label Header(string text, Color back, Color fore) => new Label
        {
            Text = text,
            Dock = DockStyle.Top,
            Height = 24,
            TextAlign = ContentAlignment.MiddleLeft,
            Padding = new Padding(8, 0, 0, 0),
            BackColor = back,
            ForeColor = fore,
            Font = new Font("Segoe UI Semibold", 9f),
        };

        private StatusStrip BuildStatus()
        {
            var strip = new StatusStrip();
            status.Spring = true;
            status.TextAlign = ContentAlignment.MiddleLeft;
            selection.Font = new Font("Consolas", 9f);
            strip.Items.Add(status);
            strip.Items.Add(selection);
            return strip;
        }

        // ---------------------------------------------------------------- documents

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
                HtmlDocument doc = HtmlArchive.IsArchive(path)
                    ? HtmlArchive.Load(path, out _, Path.Combine(Path.GetTempPath(), "HtmlCrawlerViewer", Path.GetFileNameWithoutExtension(path)))
                    : HtmlDocument.Load(path);
                currentPath = path;
                Show(doc, path);
            }
            catch (Exception e) when (e is HtmlParseException || e is CorruptDataException || e is IOException || e is UnauthorizedAccessException)
            {
                MessageBox.Show(this, e.Message, "Cannot open the document", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void Show(HtmlDocument doc, string description)
        {
            document = doc;
            layout?.Dispose();
            layout = new HtmlLayout(doc);
            Text = "HTML Crawler - Viewer - " + (doc.SourcePath == null ? "document" : Path.GetFileName(doc.SourcePath));

            TreeStats stats = TreeStats.Compute(doc.Root);
            status.Text = new TextBuilder().Append(description).Append("   |   ").Append(stats.LogicalNodes).Append(" nodes, ")
                .Append(stats.PhysicalNodes).Append(" objects in memory, ").Append(stats.SharedNodes).Append(" shared").ToString();
            selection.Text = string.Empty;

            tree.SetDocument(doc.Root);
            page.Highlight(null);
            Relayout();
        }

        private void Relayout()
        {
            if (layout == null)
            {
                return;
            }

            layout.Run(page.ClientSize.Width - SystemInformation.VerticalScrollBarWidth);
            page.Content = layout;
            page.AutoScrollMinSize = new Size((int)layout.ContentWidth, (int)layout.ContentHeight);
            page.Invalidate();
        }

        // ---------------------------------------------------------------- search & selection

        private void RunQuery()
        {
            if (document == null || query.Text.Length == 0)
            {
                return;
            }

            try
            {
                MyList<XPathMatch> matches = XPathEngine.Select(document.Root, query.Text, new SearchOptions());
                var keys = new StringMap<bool>();
                var ids = new IntSet();
                var values = new TextBuilder();
                for (int i = 0; i < matches.Count; i++)
                {
                    keys.Set(matches[i].Path.Key(), true);
                    AddSubtree(matches[i].Node, ids);
                    if (i < 6)
                    {
                        values.Append(i == 0 ? "  ->  " : ", ").Append('"').Append(Shorten(matches[i].Value)).Append('"');
                    }
                }

                tree.Highlight(keys);
                page.Highlight(ids);
                selection.ForeColor = SystemColors.ControlText;
                selection.Text = new TextBuilder().Append(matches.Count).Append(matches.Count == 1 ? " match" : " matches")
                    .Append(values.ToString()).Append(matches.Count > 6 ? ", ..." : "").ToString();
            }
            catch (XPathException e)
            {
                selection.ForeColor = Color.Firebrick;
                selection.Text = e.Message;
            }
        }

        private void ClearHighlight()
        {
            tree.Highlight(null);
            page.Highlight(null);
            selection.Text = string.Empty;
        }

        private void OnTreeSelection(TreeDiagram.Card card)
        {
            var ids = new IntSet();
            AddSubtree(card.Node, ids);
            page.Highlight(ids);
            query.Text = card.XPath;
            selection.ForeColor = SystemColors.ControlText;
            selection.Text = card.Node.RefCount > 1
                ? Txt.Concat(card.XPath, Txt.Concat("   (shared by ", Txt.Concat(Txt.FromInt(card.Node.RefCount), " parents)")))
                : card.XPath;
        }

        private static void AddSubtree(HtmlNode node, IntSet ids)
        {
            var stack = new MyStack<HtmlNode>();
            stack.Push(node);
            while (!stack.IsEmpty)
            {
                HtmlNode n = stack.Pop();
                if (!ids.Add(n.Id))
                {
                    continue;
                }

                for (int i = 0; i < n.Children.Count; i++)
                {
                    stack.Push(n.Children[i]);
                }
            }
        }

        private static string Shorten(string s)
        {
            string flat = Txt.CollapseWhitespace(s ?? string.Empty);
            return flat.Length <= 30 ? flat : Txt.Concat(Txt.Sub(flat, 0, 29), "…");
        }
    }
}
