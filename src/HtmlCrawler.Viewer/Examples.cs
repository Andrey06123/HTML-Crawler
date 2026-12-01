using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using HtmlCrawler.Core.Dom;
using HtmlDocument = HtmlCrawler.Core.Dom.HtmlDocument;

namespace HtmlCrawler.Viewer
{
    /// <summary>Built-in example documents (written to a temp folder together with a generated BMP).</summary>
    internal static class Examples
    {
        public const string AssignmentHtml = @"<html>
  <body>
    <p>Text1</p>
    <p>Text2</p>
    <p id='p3'>Text3</p>
    <div>
      <div>Text4</div>
      <p>Text5</p>
    </div>
    <table>
      <tr>
        <td>11</td>
      </tr>
      <tr>
        <td>22</td>
      </tr>
    </table>
    <table id='table2'>
      <tr>
        <td>33</td>
      </tr>
      <tr>
        <td>44</td>
      </tr>
    </table>
    <a href=""http://https://www.w3schools.com"">w3schools</a>
    <img src=""img_girl.bmp""/>
  </body>
</html>";

        public const string ShowcaseHtml = @"<!DOCTYPE html>
<html>
  <head>
    <title>HTML Crawler showcase</title>
  </head>
  <body>
    <h1>HTML Crawler</h1>
    <p>A <b>tree model</b> of this page is shown on the right. Try the <i>XPath</i> box above, for example
       <b>//td[. > 20]</b> or <b>//a/@href</b>.</p>
    <div id='features'>
      <h2>Features</h2>
      <ul>
        <li>Parsing with error reporting</li>
        <li>Search by path (XPath subset), also in parallel</li>
        <li>SET and COPY with copy-on-write</li>
        <li>Archive with own LZSS + Huffman compression</li>
      </ul>
    </div>
    <table id='scores'>
      <tr><th>Step</th><th>Points</th><th>Status</th></tr>
      <tr><td>Tree model</td><td>10</td><td>done</td></tr>
      <tr><td>Search</td><td>10</td><td>done</td></tr>
      <tr><td>Parallel search</td><td>5</td><td>done</td></tr>
      <tr><td>Modify</td><td>5</td><td>done</td></tr>
      <tr><td>Copy</td><td>15</td><td>done</td></tr>
      <tr><td>Archive</td><td>15</td><td>done</td></tr>
    </table>
    <p>Links: <a href='https://www.w3schools.com/html/'>HTML tutorial</a> and
       <a href='http://xpather.com'>XPath tester</a></p>
    <img src='img_girl.bmp'/>
  </body>
</html>";

        /// <summary>The assignment's document.</summary>
        public static HtmlDocument Assignment() => HtmlDocument.Load(Write("assignment.html", AssignmentHtml));

        /// <summary>The assignment's document after two COPY commands - shows shared subtrees.</summary>
        public static HtmlDocument AssignmentAfterCopy()
        {
            HtmlDocument doc = HtmlDocument.Load(Write("assignment-copy.html", AssignmentHtml));
            TreeEditor.Copy(doc, "//html/body/div/div", "//html/body/table[@id='table2']/tr[2]/td");
            TreeEditor.Copy(doc, "//html/body/table[@id='table2']", "//html/body/table[1]");
            return doc;
        }

        public static HtmlDocument Showcase() => HtmlDocument.Load(Write("showcase.html", ShowcaseHtml));

        private static string Write(string name, string html)
        {
            string dir = Path.Combine(Path.GetTempPath(), "HtmlCrawlerViewer", "examples");
            Directory.CreateDirectory(dir);
            string image = Path.Combine(dir, "img_girl.bmp");
            if (!File.Exists(image))
            {
                DrawSampleImage(image);
            }

            string path = Path.Combine(dir, name);
            File.WriteAllText(path, html);
            return path;
        }

        /// <summary>Draws a small illustration (person in a beanie and a jacket) and saves it as a 24-bit BMP.</summary>
        private static void DrawSampleImage(string path)
        {
            using (var bmp = new Bitmap(130, 160, PixelFormat.Format24bppRgb))
            using (Graphics g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (var sky = new LinearGradientBrush(new Point(0, 0), new Point(0, 160), Color.FromArgb(214, 222, 230), Color.FromArgb(240, 242, 245)))
                {
                    g.FillRectangle(sky, 0, 0, 130, 160);
                }

                using (var jacket = new LinearGradientBrush(new Point(0, 95), new Point(0, 160), Color.FromArgb(196, 128, 52), Color.FromArgb(140, 84, 30)))
                {
                    g.FillEllipse(jacket, 18, 92, 94, 110);
                }

                using (var scarf = new SolidBrush(Color.FromArgb(70, 60, 56)))
                {
                    g.FillEllipse(scarf, 42, 86, 46, 22);
                }

                using (var skin = new SolidBrush(Color.FromArgb(226, 190, 160)))
                {
                    g.FillEllipse(skin, 44, 44, 42, 50);
                }

                using (var hat = new LinearGradientBrush(new Point(0, 22), new Point(0, 64), Color.FromArgb(150, 150, 156), Color.FromArgb(96, 96, 104)))
                {
                    g.FillPie(hat, 38, 22, 54, 60, 180, 180);
                }

                using (var rib = new Pen(Color.FromArgb(80, 80, 88), 2))
                {
                    for (int x = 44; x < 90; x += 6)
                    {
                        g.DrawLine(rib, x, 46, x + 2, 52);
                    }
                }

                bmp.Save(path, ImageFormat.Bmp);
            }
        }
    }
}
