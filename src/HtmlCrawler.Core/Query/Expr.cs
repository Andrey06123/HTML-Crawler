using HtmlCrawler.Core.Collections;
using HtmlCrawler.Core.Dom;
using HtmlCrawler.Core.Text;

namespace HtmlCrawler.Core.Query
{
    /// <summary>Context in which a predicate is evaluated.</summary>
    public struct EvalContext
    {
        public EvalContext(HtmlNode node, int position, int size)
        {
            Node = node;
            Position = position;
            Size = size;
        }

        public HtmlNode Node { get; }

        /// <summary>1-based position of the node among the candidates of the step.</summary>
        public int Position { get; }

        public int Size { get; }
    }

    /// <summary>Node of a predicate expression tree.</summary>
    public abstract class Expr
    {
        public abstract XValue Eval(EvalContext ctx);
    }

    internal sealed class NumberExpr : Expr
    {
        private readonly double value;

        public NumberExpr(double value)
        {
            this.value = value;
        }

        public override XValue Eval(EvalContext ctx) => XValue.FromNumber(value);
    }

    internal sealed class StringExpr : Expr
    {
        private readonly string value;

        public StringExpr(string value)
        {
            this.value = value;
        }

        public override XValue Eval(EvalContext ctx) => XValue.FromString(value);
    }

    /// <summary>@name or @* : values of the context node's attributes.</summary>
    internal sealed class AttributeExpr : Expr
    {
        private readonly string name;

        public AttributeExpr(string name)
        {
            this.name = name;
        }

        public override XValue Eval(EvalContext ctx)
        {
            var set = new MyList<string>();
            MyList<HtmlAttribute> attributes = ctx.Node.Attributes;
            for (int i = 0; i < attributes.Count; i++)
            {
                if (Txt.AreEqual(name, "*") || Txt.AreEqual(attributes[i].Name, name))
                {
                    set.Add(attributes[i].Value ?? string.Empty);
                }
            }

            return XValue.FromSet(set);
        }
    }

    /// <summary>name or * : text of the context node's child elements with that name.</summary>
    internal sealed class ChildExpr : Expr
    {
        private readonly string name;

        public ChildExpr(string name)
        {
            this.name = name;
        }

        public override XValue Eval(EvalContext ctx)
        {
            var set = new MyList<string>();
            MyList<HtmlNode> children = ctx.Node.Children;
            for (int i = 0; i < children.Count; i++)
            {
                HtmlNode child = children[i];
                if (child.IsElement && (Txt.AreEqual(name, "*") || Txt.AreEqual(child.Name, name)))
                {
                    set.Add(child.InnerText());
                }
            }

            return XValue.FromSet(set);
        }
    }

    /// <summary>. : the context node itself.</summary>
    internal sealed class SelfExpr : Expr
    {
        public override XValue Eval(EvalContext ctx)
        {
            var set = new MyList<string>(1);
            set.Add(ctx.Node.InnerText());
            return XValue.FromSet(set);
        }
    }

    internal sealed class NegateExpr : Expr
    {
        private readonly Expr operand;

        public NegateExpr(Expr operand)
        {
            this.operand = operand;
        }

        public override XValue Eval(EvalContext ctx) => XValue.FromNumber(-operand.Eval(ctx).ToNumber());
    }

    internal sealed class BinaryExpr : Expr
    {
        private readonly string op;
        private readonly Expr left;
        private readonly Expr right;

        public BinaryExpr(string op, Expr left, Expr right)
        {
            this.op = op;
            this.left = left;
            this.right = right;
        }

        public override XValue Eval(EvalContext ctx)
        {
            switch (op)
            {
                case "or":
                    return XValue.FromBool(left.Eval(ctx).ToBool() || right.Eval(ctx).ToBool());
                case "and":
                    return XValue.FromBool(left.Eval(ctx).ToBool() && right.Eval(ctx).ToBool());
                case "+":
                    return XValue.FromNumber(left.Eval(ctx).ToNumber() + right.Eval(ctx).ToNumber());
                case "-":
                    return XValue.FromNumber(left.Eval(ctx).ToNumber() - right.Eval(ctx).ToNumber());
                case "*":
                    return XValue.FromNumber(left.Eval(ctx).ToNumber() * right.Eval(ctx).ToNumber());
                case "div":
                    return XValue.FromNumber(left.Eval(ctx).ToNumber() / right.Eval(ctx).ToNumber());
                case "mod":
                    return XValue.FromNumber(left.Eval(ctx).ToNumber() % right.Eval(ctx).ToNumber());
                default:
                    return XValue.FromBool(Compare(left.Eval(ctx), right.Eval(ctx)));
            }
        }

        private bool Compare(XValue a, XValue b)
        {
            // Node-set semantics: true when some member satisfies the comparison.
            if (a.Kind == XValueKind.NodeSet && b.Kind != XValueKind.Boolean)
            {
                for (int i = 0; i < a.Set.Count; i++)
                {
                    if (Compare(XValue.FromString(a.Set[i]), b))
                    {
                        return true;
                    }
                }

                return false;
            }

            if (b.Kind == XValueKind.NodeSet && a.Kind != XValueKind.Boolean)
            {
                for (int i = 0; i < b.Set.Count; i++)
                {
                    if (Compare(a, XValue.FromString(b.Set[i])))
                    {
                        return true;
                    }
                }

                return false;
            }

            bool equality = Txt.AreEqual(op, "=") || Txt.AreEqual(op, "!=");
            if (equality)
            {
                bool equal;
                if (a.Kind == XValueKind.Boolean || b.Kind == XValueKind.Boolean)
                {
                    equal = a.ToBool() == b.ToBool();
                }
                else if (a.Kind == XValueKind.Number || b.Kind == XValueKind.Number)
                {
                    equal = a.ToNumber() == b.ToNumber();
                }
                else
                {
                    equal = Txt.AreEqual(a.ToStr(), b.ToStr());
                }

                return Txt.AreEqual(op, "=") ? equal : !equal;
            }

            double x = a.ToNumber();
            double y = b.ToNumber();
            switch (op)
            {
                case "<":
                    return x < y;
                case "<=":
                    return x <= y;
                case ">":
                    return x > y;
                default:
                    return x >= y;
            }
        }
    }

    /// <summary>Built-in XPath functions.</summary>
    internal sealed class FunctionExpr : Expr
    {
        private readonly string name;
        private readonly MyList<Expr> args;

        public FunctionExpr(string name, MyList<Expr> args)
        {
            this.name = name;
            this.args = args;
        }

        /// <summary>Returns null when the function/arity is valid, otherwise an error message.</summary>
        public static string Validate(string name, int argc)
        {
            switch (name)
            {
                case "position":
                case "last":
                case "text":
                case "true":
                case "false":
                    return argc == 0 ? null : "takes no arguments";
                case "not":
                case "count":
                case "number":
                    return argc == 1 ? null : "takes exactly one argument";
                case "contains":
                case "starts-with":
                case "ends-with":
                    return argc == 2 ? null : "takes exactly two arguments";
                case "string-length":
                case "normalize-space":
                case "string":
                case "name":
                    return argc <= 1 ? null : "takes at most one argument";
                default:
                    return "is not a supported function";
            }
        }

        public override XValue Eval(EvalContext ctx)
        {
            switch (name)
            {
                case "position":
                    return XValue.FromNumber(ctx.Position);
                case "last":
                    return XValue.FromNumber(ctx.Size);
                case "true":
                    return XValue.FromBool(true);
                case "false":
                    return XValue.FromBool(false);
                case "text":
                    return TextNodes(ctx.Node);
                case "not":
                    return XValue.FromBool(!args[0].Eval(ctx).ToBool());
                case "number":
                    return XValue.FromNumber(args[0].Eval(ctx).ToNumber());
                case "count":
                    XValue set = args[0].Eval(ctx);
                    return XValue.FromNumber(set.Kind == XValueKind.NodeSet ? set.Set.Count : 0);
                case "contains":
                    return XValue.FromBool(Txt.Find(Arg(0, ctx), Arg(1, ctx)) >= 0);
                case "starts-with":
                    return XValue.FromBool(Txt.StartsWith(Arg(0, ctx), Arg(1, ctx)));
                case "ends-with":
                    return XValue.FromBool(Txt.EndsWith(Arg(0, ctx), Arg(1, ctx)));
                case "string-length":
                    return XValue.FromNumber(Arg(0, ctx).Length);
                case "normalize-space":
                    return XValue.FromString(Txt.CollapseWhitespace(Arg(0, ctx)));
                case "string":
                    return XValue.FromString(Arg(0, ctx));
                default: // name
                    return XValue.FromString(ctx.Node.Name);
            }
        }

        /// <summary>String value of argument i; the context node's text when the argument is omitted.</summary>
        private string Arg(int i, EvalContext ctx) => i < args.Count ? args[i].Eval(ctx).ToStr() : ctx.Node.InnerText();

        private static XValue TextNodes(HtmlNode node)
        {
            var set = new MyList<string>();
            for (int i = 0; i < node.Children.Count; i++)
            {
                if (node.Children[i].Type == HtmlNodeType.Text)
                {
                    set.Add(node.Children[i].Text);
                }
            }

            return XValue.FromSet(set);
        }
    }
}
