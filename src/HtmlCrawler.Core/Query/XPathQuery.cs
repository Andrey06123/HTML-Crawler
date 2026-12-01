using System;
using HtmlCrawler.Core.Collections;

namespace HtmlCrawler.Core.Query
{
    public enum StepKind
    {
        /// <summary>tag or * : child elements.</summary>
        Element,

        /// <summary>text() : child text nodes.</summary>
        Text,

        /// <summary>node() : any child node.</summary>
        AnyNode,

        /// <summary>@name or @* : attribute(s); only allowed as the last step.</summary>
        Attribute,

        /// <summary>. : the context node.</summary>
        Self,

        /// <summary>.. : the parent node.</summary>
        Parent,
    }

    public sealed class XPathStep
    {
        /// <summary>True when the step was preceded by "//" (descendant-or-self).</summary>
        public bool Descendant { get; internal set; }

        public StepKind Kind { get; internal set; }

        /// <summary>Lower-case name or "*".</summary>
        public string Name { get; internal set; }

        public MyList<Expr> Predicates { get; } = new MyList<Expr>(0);
    }

    /// <summary>Compiled path expression.</summary>
    public sealed class XPathQuery
    {
        public XPathQuery(string source)
        {
            Source = source;
        }

        public string Source { get; }

        /// <summary>The path is just "//" or "/" – selects the document itself.</summary>
        public bool SelectsRoot => Steps.Count == 0;

        public MyList<XPathStep> Steps { get; } = new MyList<XPathStep>();
    }

    public sealed class XPathException : Exception
    {
        public XPathException(string message)
            : base(message)
        {
        }
    }
}
