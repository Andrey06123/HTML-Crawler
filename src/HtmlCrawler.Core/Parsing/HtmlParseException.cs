using System;
using HtmlCrawler.Core.Text;

namespace HtmlCrawler.Core.Parsing
{
    /// <summary>Error in the HTML document, with the position where it was detected.</summary>
    public sealed class HtmlParseException : Exception
    {
        public HtmlParseException(string message, int line, int column)
            : base(Format(message, line, column))
        {
            Reason = message;
            Line = line;
            Column = column;
        }

        public string Reason { get; }

        public int Line { get; }

        public int Column { get; }

        private static string Format(string message, int line, int column) =>
            new TextBuilder().Append("Line ").Append(line).Append(", column ").Append(column).Append(": ").Append(message).ToString();
    }
}
