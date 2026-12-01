using HtmlCrawler.Core.Collections;
using HtmlCrawler.Core.Dom;
using HtmlCrawler.Core.Text;

namespace HtmlCrawler.Core.Query
{
    /// <summary>Evaluates compiled paths against a document tree.</summary>
    public static class XPathEngine
    {
        public static MyList<XPathMatch> Select(HtmlNode root, string path) => Select(root, XPathParser.Parse(path));

        public static MyList<XPathMatch> Select(HtmlNode root, XPathQuery query)
        {
            var current = new MyList<NodePath>(1);
            current.Add(NodePath.ForRoot(root));

            var matches = new MyList<XPathMatch>();
            for (int s = 0; s < query.Steps.Count; s++)
            {
                XPathStep step = query.Steps[s];
                if (step.Kind == StepKind.Attribute)
                {
                    return SelectAttributes(step, current);
                }

                current = EvaluateStep(step, current);
                if (current.Count == 0)
                {
                    break;
                }
            }

            for (int i = 0; i < current.Count; i++)
            {
                matches.Add(new XPathMatch(current[i]));
            }

            return matches;
        }

        /// <summary>Applies one step to every context node.</summary>
        internal static MyList<NodePath> EvaluateStep(XPathStep step, MyList<NodePath> contexts)
        {
            var result = new MyList<NodePath>();
            for (int i = 0; i < contexts.Count; i++)
            {
                if (step.Descendant)
                {
                    ApplyToDescendantsOrSelf(step, contexts[i], result);
                }
                else
                {
                    ApplyStep(step, contexts[i], result);
                }
            }

            if (contexts.Count > 1 && (step.Descendant || step.Kind == StepKind.Parent))
            {
                result = DistinctInDocumentOrder(result);
            }

            return result;
        }

        /// <summary>The "//" axis: applies the step to the node and every node below it, in document order.</summary>
        internal static void ApplyToDescendantsOrSelf(XPathStep step, NodePath context, MyList<NodePath> result)
        {
            var stack = new MyStack<NodePath>();
            stack.Push(context);
            while (!stack.IsEmpty)
            {
                NodePath current = stack.Pop();
                ApplyStep(step, current, result);
                MyList<HtmlNode> children = current.Node.Children;
                for (int i = children.Count - 1; i >= 0; i--)
                {
                    if (children[i].Children.Count > 0 || children[i].IsElement)
                    {
                        stack.Push(current.Child(i));
                    }
                }
            }
        }

        /// <summary>Applies the axis + node test, then filters the candidates with every predicate.</summary>
        internal static void ApplyStep(XPathStep step, NodePath context, MyList<NodePath> result)
        {
            var candidates = new MyList<NodePath>();
            HtmlNode node = context.Node;
            switch (step.Kind)
            {
                case StepKind.Self:
                    candidates.Add(context);
                    break;
                case StepKind.Parent:
                    if (context.Parent != null)
                    {
                        candidates.Add(context.Parent);
                    }

                    break;
                default:
                    for (int i = 0; i < node.Children.Count; i++)
                    {
                        if (Matches(step, node.Children[i]))
                        {
                            candidates.Add(context.Child(i));
                        }
                    }

                    break;
            }

            for (int p = 0; p < step.Predicates.Count && candidates.Count > 0; p++)
            {
                Expr predicate = step.Predicates[p];
                var kept = new MyList<NodePath>(candidates.Count);
                int size = candidates.Count;
                for (int i = 0; i < size; i++)
                {
                    XValue value = predicate.Eval(new EvalContext(candidates[i].Node, i + 1, size));
                    bool keep = value.Kind == XValueKind.Number ? value.Number == i + 1 : value.ToBool();
                    if (keep)
                    {
                        kept.Add(candidates[i]);
                    }
                }

                candidates = kept;
            }

            result.AddRange(candidates);
        }

        private static bool Matches(XPathStep step, HtmlNode child)
        {
            switch (step.Kind)
            {
                case StepKind.Text:
                    return child.Type == HtmlNodeType.Text;
                case StepKind.AnyNode:
                    return true;
                default:
                    return child.IsElement && (Txt.AreEqual(step.Name, "*") || Txt.AreEqual(step.Name, child.Name));
            }
        }

        private static MyList<XPathMatch> SelectAttributes(XPathStep step, MyList<NodePath> contexts)
        {
            MyList<NodePath> owners = contexts;
            if (step.Descendant)
            {
                var self = new XPathStep { Kind = StepKind.Self };
                owners = new MyList<NodePath>();
                for (int i = 0; i < contexts.Count; i++)
                {
                    ApplyToDescendantsOrSelf(self, contexts[i], owners);
                }

                if (contexts.Count > 1)
                {
                    owners = DistinctInDocumentOrder(owners);
                }
            }

            var matches = new MyList<XPathMatch>();
            for (int i = 0; i < owners.Count; i++)
            {
                MyList<HtmlAttribute> attributes = owners[i].Node.Attributes;
                for (int a = 0; a < attributes.Count; a++)
                {
                    if (Txt.AreEqual(step.Name, "*") || Txt.AreEqual(step.Name, attributes[a].Name))
                    {
                        matches.Add(new XPathMatch(owners[i], attributes[a].Name));
                    }
                }
            }

            return matches;
        }

        internal static MyList<NodePath> DistinctInDocumentOrder(MyList<NodePath> paths)
        {
            var seen = new StringMap<bool>(paths.Count * 2);
            var unique = new MyList<NodePath>(paths.Count);
            for (int i = 0; i < paths.Count; i++)
            {
                string key = paths[i].Key();
                if (!seen.ContainsKey(key))
                {
                    seen.Set(key, true);
                    unique.Add(paths[i]);
                }
            }

            Sorter.Sort(unique, NodePath.CompareDocumentOrder);
            return unique;
        }
    }
}
