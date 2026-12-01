using HtmlCrawler.Core.Collections;
using HtmlCrawler.Core.Text;

namespace HtmlCrawler.Core.Query
{
    /// <summary>
    /// Parses the supported XPath subset:
    /// <code>
    /// path      := "//" | "/" | ("//" | "/")? step (("/" | "//") step)*
    /// step      := (name | "*" | "text()" | "node()" | "." | ".." | "@" (name | "*")) predicate*
    /// predicate := "[" expr "]"
    /// expr      := or-expr with  or, and, = != &lt; &lt;= &gt; &gt;=, + - * div mod, unary -,
    ///              numbers, 'strings', @attr, child-name, ., ( ), and functions
    ///              position() last() text() not() count() contains() starts-with() ends-with()
    ///              string-length() normalize-space() string() number() name() true() false()
    /// </code>
    /// A numeric predicate [n] selects the n-th candidate (1-based), as in XPath.
    /// </summary>
    public sealed class XPathParser
    {
        private readonly string text;
        private int pos;

        private XPathParser(string text)
        {
            this.text = text;
        }

        public static XPathQuery Parse(string path)
        {
            if (path == null || Txt.IsBlank(path))
            {
                throw new XPathException("The path is empty.");
            }

            var parser = new XPathParser(Txt.Trim(path));
            return parser.ParsePath();
        }

        private XPathQuery ParsePath()
        {
            var query = new XPathQuery(text);
            bool descendant = false;
            if (Txt.StartsWith(text, "//"))
            {
                descendant = true;
                pos = 2;
            }
            else if (Txt.StartsWith(text, "/"))
            {
                pos = 1;
            }

            if (pos == text.Length)
            {
                return query; // "//" or "/" = the document
            }

            while (true)
            {
                XPathStep step = ParseStep();
                step.Descendant = descendant;
                query.Steps.Add(step);

                if (pos == text.Length)
                {
                    break;
                }

                if (step.Kind == StepKind.Attribute)
                {
                    throw Error("An attribute step must be the last step of the path");
                }

                if (text[pos] != '/')
                {
                    throw Error("Expected '/'");
                }

                descendant = Txt.MatchAt(text, pos, "//");
                pos += descendant ? 2 : 1;
                if (pos == text.Length)
                {
                    throw Error("The path must not end with '/'");
                }
            }

            return query;
        }

        private XPathStep ParseStep()
        {
            var step = new XPathStep();
            if (Txt.MatchAt(text, pos, ".."))
            {
                step.Kind = StepKind.Parent;
                pos += 2;
            }
            else if (text[pos] == '.')
            {
                step.Kind = StepKind.Self;
                pos++;
            }
            else if (text[pos] == '@')
            {
                pos++;
                step.Kind = StepKind.Attribute;
                step.Name = ReadNameOrStar("attribute name");
            }
            else
            {
                string name = ReadNameOrStar("tag name");
                if (pos < text.Length && text[pos] == '(')
                {
                    if (!Txt.MatchAt(text, pos, "()"))
                    {
                        throw Error("Expected '()'");
                    }

                    pos += 2;
                    if (Txt.AreEqual(name, "text"))
                    {
                        step.Kind = StepKind.Text;
                    }
                    else if (Txt.AreEqual(name, "node"))
                    {
                        step.Kind = StepKind.AnyNode;
                    }
                    else
                    {
                        throw Error(Txt.Concat("Unsupported node test ", name));
                    }
                }
                else
                {
                    step.Kind = StepKind.Element;
                    step.Name = name;
                }
            }

            while (pos < text.Length && text[pos] == '[')
            {
                if (step.Kind == StepKind.Attribute)
                {
                    throw Error("Predicates on attributes are not supported");
                }

                int close = FindClosingBracket(pos);
                string body = Txt.Sub(text, pos + 1, close - pos - 1);
                if (Txt.IsBlank(body))
                {
                    throw Error("Empty predicate []");
                }

                step.Predicates.Add(ExprParser.Parse(body));
                pos = close + 1;
            }

            return step;
        }

        private string ReadNameOrStar(string what)
        {
            if (pos < text.Length && text[pos] == '*')
            {
                pos++;
                return "*";
            }

            int start = pos;
            while (pos < text.Length && IsNameChar(text[pos], pos == start))
            {
                pos++;
            }

            if (pos == start)
            {
                throw Error(Txt.Concat("Expected ", what));
            }

            return Txt.ToLower(Txt.Sub(text, start, pos - start));
        }

        private int FindClosingBracket(int open)
        {
            int depth = 0;
            char quote = '\0';
            for (int i = open; i < text.Length; i++)
            {
                char c = text[i];
                if (quote != '\0')
                {
                    if (c == quote)
                    {
                        quote = '\0';
                    }
                }
                else if (c == '\'' || c == '"')
                {
                    quote = c;
                }
                else if (c == '[')
                {
                    depth++;
                }
                else if (c == ']' && --depth == 0)
                {
                    return i;
                }
            }

            pos = open;
            throw Error("Missing ']'");
        }

        internal static bool IsNameChar(char c, bool first) =>
            Txt.IsLetter(c) || c == '_' || (!first && (Txt.IsDigit(c) || c == '-' || c == '.' || c == ':'));

        private XPathException Error(string message) =>
            new XPathException(new TextBuilder().Append(message).Append(" at position ").Append(pos + 1)
                .Append(" in \"").Append(text).Append("\".").ToString());
    }

    /// <summary>Recursive-descent parser for predicate expressions.</summary>
    internal sealed class ExprParser
    {
        private enum Tok
        {
            End,
            Number,
            String,
            Name,
            At,
            Dot,
            LParen,
            RParen,
            Comma,
            Op,
        }

        private readonly string text;
        private int pos;
        private Tok tok;
        private string tokText;

        private ExprParser(string text)
        {
            this.text = text;
        }

        public static Expr Parse(string text)
        {
            var parser = new ExprParser(text);
            parser.Next();
            Expr expr = parser.ParseOr();
            if (parser.tok != Tok.End)
            {
                throw parser.Error("Unexpected '" + parser.tokText + "'");
            }

            return expr;
        }

        private Expr ParseOr()
        {
            Expr left = ParseAnd();
            while (IsKeyword("or"))
            {
                Next();
                left = new BinaryExpr("or", left, ParseAnd());
            }

            return left;
        }

        private Expr ParseAnd()
        {
            Expr left = ParseComparison();
            while (IsKeyword("and"))
            {
                Next();
                left = new BinaryExpr("and", left, ParseComparison());
            }

            return left;
        }

        private Expr ParseComparison()
        {
            Expr left = ParseAdditive();
            while (tok == Tok.Op && IsComparison(tokText))
            {
                string op = tokText;
                Next();
                left = new BinaryExpr(op, left, ParseAdditive());
            }

            return left;
        }

        private Expr ParseAdditive()
        {
            Expr left = ParseMultiplicative();
            while (tok == Tok.Op && (Txt.AreEqual(tokText, "+") || Txt.AreEqual(tokText, "-")))
            {
                string op = tokText;
                Next();
                left = new BinaryExpr(op, left, ParseMultiplicative());
            }

            return left;
        }

        private Expr ParseMultiplicative()
        {
            Expr left = ParseUnary();
            while ((tok == Tok.Op && Txt.AreEqual(tokText, "*")) || IsKeyword("div") || IsKeyword("mod"))
            {
                string op = tokText;
                Next();
                left = new BinaryExpr(op, left, ParseUnary());
            }

            return left;
        }

        private Expr ParseUnary()
        {
            if (tok == Tok.Op && Txt.AreEqual(tokText, "-"))
            {
                Next();
                return new NegateExpr(ParseUnary());
            }

            return ParsePrimary();
        }

        private Expr ParsePrimary()
        {
            switch (tok)
            {
                case Tok.Number:
                {
                    double value = Numbers.Parse(tokText);
                    Next();
                    return new NumberExpr(value);
                }

                case Tok.String:
                {
                    string value = tokText;
                    Next();
                    return new StringExpr(value);
                }

                case Tok.At:
                {
                    Next();
                    if (tok == Tok.Name || (tok == Tok.Op && Txt.AreEqual(tokText, "*")))
                    {
                        string name = Txt.ToLower(tokText);
                        Next();
                        return new AttributeExpr(name);
                    }

                    throw Error("Expected attribute name after '@'");
                }

                case Tok.Dot:
                    Next();
                    return new SelfExpr();

                case Tok.LParen:
                {
                    Next();
                    Expr inner = ParseOr();
                    Expect(Tok.RParen, ")");
                    return inner;
                }

                case Tok.Op when Txt.AreEqual(tokText, "*"):
                    Next();
                    return new ChildExpr("*");

                case Tok.Name:
                {
                    string name = Txt.ToLower(tokText);
                    Next();
                    if (tok != Tok.LParen)
                    {
                        return new ChildExpr(name);
                    }

                    Next();
                    var args = new MyList<Expr>();
                    if (tok != Tok.RParen)
                    {
                        args.Add(ParseOr());
                        while (tok == Tok.Comma)
                        {
                            Next();
                            args.Add(ParseOr());
                        }
                    }

                    Expect(Tok.RParen, ")");
                    string problem = FunctionExpr.Validate(name, args.Count);
                    if (problem != null)
                    {
                        throw Error(new TextBuilder().Append(name).Append("() ").Append(problem).ToString());
                    }

                    return new FunctionExpr(name, args);
                }

                default:
                    throw Error(tok == Tok.End ? "Unexpected end of predicate" : "Unexpected '" + tokText + "'");
            }
        }

        private void Expect(Tok expected, string what)
        {
            if (tok != expected)
            {
                throw Error(Txt.Concat("Expected ", what));
            }

            Next();
        }

        private bool IsKeyword(string word) => tok == Tok.Name && Txt.AreEqual(tokText, word);

        private static bool IsComparison(string op) =>
            Txt.AreEqual(op, "=") || Txt.AreEqual(op, "!=") || Txt.AreEqual(op, "<") ||
            Txt.AreEqual(op, "<=") || Txt.AreEqual(op, ">") || Txt.AreEqual(op, ">=");

        private void Next()
        {
            while (pos < text.Length && Txt.IsWhitespace(text[pos]))
            {
                pos++;
            }

            if (pos >= text.Length)
            {
                tok = Tok.End;
                tokText = string.Empty;
                return;
            }

            char c = text[pos];
            int start = pos;
            if (Txt.IsDigit(c) || (c == '.' && pos + 1 < text.Length && Txt.IsDigit(text[pos + 1])))
            {
                while (pos < text.Length && (Txt.IsDigit(text[pos]) || text[pos] == '.'))
                {
                    pos++;
                }

                Set(Tok.Number, start);
                return;
            }

            if (c == '\'' || c == '"')
            {
                int close = Txt.Find(text, c, pos + 1);
                if (close < 0)
                {
                    throw Error("Unterminated string literal");
                }

                tok = Tok.String;
                tokText = Txt.Sub(text, pos + 1, close - pos - 1);
                pos = close + 1;
                return;
            }

            if (XPathParser.IsNameChar(c, true))
            {
                while (pos < text.Length && XPathParser.IsNameChar(text[pos], false))
                {
                    pos++;
                }

                Set(Tok.Name, start);
                return;
            }

            pos++;
            switch (c)
            {
                case '@':
                    Set(Tok.At, start);
                    return;
                case '.':
                    Set(Tok.Dot, start);
                    return;
                case '(':
                    Set(Tok.LParen, start);
                    return;
                case ')':
                    Set(Tok.RParen, start);
                    return;
                case ',':
                    Set(Tok.Comma, start);
                    return;
                case '=':
                case '+':
                case '-':
                case '*':
                    Set(Tok.Op, start);
                    return;
                case '!':
                case '<':
                case '>':
                    if (pos < text.Length && text[pos] == '=')
                    {
                        pos++;
                    }
                    else if (c == '!')
                    {
                        throw Error("Expected '!='");
                    }

                    Set(Tok.Op, start);
                    return;
                default:
                    pos = start;
                    throw Error("Unexpected character '" + c + "'");
            }
        }

        private void Set(Tok kind, int start)
        {
            tok = kind;
            tokText = Txt.Sub(text, start, pos - start);
        }

        private XPathException Error(string message) =>
            new XPathException(new TextBuilder().Append(message).Append(" in predicate [").Append(text).Append("].").ToString());
    }
}
