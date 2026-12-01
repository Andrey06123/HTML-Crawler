using System;
using System.Windows.Forms;

namespace HtmlCrawler.Viewer
{
    /// <summary>
    /// GDI visualization of a document:
    /// HtmlCrawler.Viewer.exe [file.html | file.hca | --example=assignment|copy|showcase]
    /// Without arguments the assignment's example document is shown.
    /// </summary>
    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            Application.SetHighDpiMode(HighDpiMode.SystemAware);
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new ViewerForm(args.Length > 0 ? args[0] : null));
        }
    }
}
