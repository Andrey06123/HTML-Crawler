using HtmlCrawler.Core.Text;

namespace HtmlCrawler.Cli
{
    /// <summary>Builds large HTML documents for benchmarking the parallel search.</summary>
    public static class DocumentGenerator
    {
        public static string Generate(int sections)
        {
            var sb = new TextBuilder(sections * 400);
            sb.AppendLine("<html>").AppendLine("  <body>");
            for (int s = 1; s <= sections; s++)
            {
                sb.Append("    <div id='s").Append(s).AppendLine("'>");
                sb.Append("      <p>Paragraph ").Append(s).AppendLine("</p>");
                sb.Append("      <p class='note'>Note ").Append(s).AppendLine("</p>");
                sb.AppendLine("      <table>");
                for (int r = 1; r <= 3; r++)
                {
                    sb.Append("        <tr><td>").Append(s * 10 + r).Append("</td><td><a href='page").Append(s).Append('_').Append(r)
                        .AppendLine(".html'>link</a></td></tr>");
                }

                sb.AppendLine("      </table>");
                sb.AppendLine("      <div><div><p>Nested</p></div></div>");
                sb.AppendLine("    </div>");
            }

            sb.AppendLine("  </body>").AppendLine("</html>");
            return sb.ToString();
        }
    }
}
