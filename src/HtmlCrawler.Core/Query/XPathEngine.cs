using HtmlCrawler.Core.Collections;
using HtmlCrawler.Core.Dom;
using HtmlCrawler.Core.Text;

namespace HtmlCrawler.Core.Query
{
    /// <summary>
    /// Evaluates compiled paths against a document tree.
    /// Invariant: the output of every step is in document order and has no duplicates.
    /// </summary>
    public static class XPathEngine
    {
        public static MyList<XPathMatch> Select(HtmlNode root, string path, SearchOptions options = null) =>
            Select(root, XPathParser.Parse(path), options);

        /// <summary>
        /// Evaluates the query. With <see cref="SearchOptions.Parallel"/> every step is evaluated by
        /// <see cref="ParallelStepEvaluator"/> (subtrees searched on several threads).
        /// </summary>
        public static MyList<XPathMatch> Select(HtmlNode root, XPathQuery query, SearchOptions options = null)
        {
            options = options ?? SearchOptions.Sequential;
            var current = new MyList<NodePath>(1);
            current.Add(NodePath.ForRoot(root));

            for (int s = 0; s < query.Steps.Count; s++)
            {
                XPathStep step = query.Steps[s];
                if (step.Kind == StepKind.Attribute)
                {
                    return SelectAttributes(step, current, options);
                }

                current = EvaluateStep(step, current, options);
                if (current.Count == 0)
                {
                    break;
                }
            }

            var matches = new MyList<XPathMatch>(current.Count);
            for (int i = 0; i < current.Count; i++)
            {
                matches.Add(new XPathMatch(current[i]));
            }

            return matches;
        }

        /// <summary>Applies one step to every context node.</summary>
        internal static MyList<NodePath> EvaluateStep(XPathStep step, MyList<NodePath> contexts, SearchOptions options)
        {
            if (options.Parallel && options.MaxThreads > 1)
            {
                return ParallelStepEvaluator.Evaluate(step, contexts, options);
            }

            var result = new MyList<NodePath>();
            if (step.Descendant)
            {
                contexts = RemoveNested(contexts);
            }

            for (int i = 0; i < contexts.Count; i++)
            {
                if (step.Descendant)
                {
                    WalkInDocumentOrder(step, contexts[i], result);
                }
                else
                {
                    ApplyStep(step, contexts[i], result);
                }
            }

            return EnsureDocumentOrder(result);
        }

        /// <summary>
        /// The "//" axis: the step applied to the node and every node below it. Each node's matching
        /// children are interleaved with the walk of their subtrees, which yields document order directly.
        /// </summary>
        internal static void WalkInDocumentOrder(XPathStep step, NodePath context, MyList<NodePath> result)
        {
            if (step.Kind == StepKind.Self || step.Kind == StepKind.Parent)
            {
                // Self: pre-order. Parent: produces duplicates, EnsureDocumentOrder removes them.
                ApplyStep(step, context, result);
                for (int i = 0; i < context.Node.Children.Count; i++)
                {
                    WalkInDocumentOrder(step, context.Child(i), result);
                }

                return;
            }

            // Matching children (sorted by child index) interleaved with the walk of every child.
            int childCount = context.Node.Children.Count;
            if (childCount == 0)
            {
                return;
            }

            int before = result.Count;
            ApplyStep(step, context, result);
            int found = result.Count - before;
            if (found == 0)
            {
                for (int i = 0; i < childCount; i++)
                {
                    WalkInDocumentOrder(step, context.Child(i), result);
                }

                return;
            }

            // Move the candidates out of the result list, then emit them interleaved.
            var candidates = new MyList<NodePath>(found);
            for (int i = before; i < result.Count; i++)
            {
                candidates.Add(result[i]);
            }

            result.Truncate(before);
            int next = 0;
            for (int i = 0; i < childCount; i++)
            {
                if (next < candidates.Count && candidates[next].Index == i)
                {
                    result.Add(candidates[next]);
                    next++;
                }

                WalkInDocumentOrder(step, context.Child(i), result);
            }
        }

        /// <summary>Applies the axis + node test, then filters the candidates with every predicate.</summary>
        internal static void ApplyStep(XPathStep step, NodePath context, MyList<NodePath> result)
        {
            HtmlNode node = context.Node;
            if (step.Predicates.Count == 0 && step.Kind != StepKind.Self && step.Kind != StepKind.Parent)
            {
                // Fast path without a temporary list (the common case while walking "//").
                for (int i = 0; i < node.Children.Count; i++)
                {
                    if (Matches(step, node.Children[i]))
                    {
                        result.Add(context.Child(i));
                    }
                }

                return;
            }

            MyList<NodePath> candidates = null;
            switch (step.Kind)
            {
                case StepKind.Self:
                    candidates = new MyList<NodePath>(1);
                    candidates.Add(context);
                    break;
                case StepKind.Parent:
                    if (context.Parent != null)
                    {
                        candidates = new MyList<NodePath>(1);
                        candidates.Add(context.Parent);
                    }

                    break;
                default:
                    for (int i = 0; i < node.Children.Count; i++)
                    {
                        if (Matches(step, node.Children[i]))
                        {
                            candidates = candidates ?? new MyList<NodePath>();
                            candidates.Add(context.Child(i));
                        }
                    }

                    break;
            }

            if (candidates == null)
            {
                return;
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

        private static MyList<XPathMatch> SelectAttributes(XPathStep step, MyList<NodePath> contexts, SearchOptions options)
        {
            MyList<NodePath> owners = contexts;
            if (step.Descendant)
            {
                // "//@x" = attributes of every node in descendant-or-self.
                owners = EvaluateStep(new XPathStep { Kind = StepKind.Self, Descendant = true }, contexts, options);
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

        /// <summary>
        /// Drops contexts that lie inside an earlier context: for "//" their subtree is already covered.
        /// Contexts are in document order, so descendants of a kept context directly follow it.
        /// </summary>
        internal static MyList<NodePath> RemoveNested(MyList<NodePath> contexts)
        {
            if (contexts.Count < 2)
            {
                return contexts;
            }

            var kept = new MyList<NodePath>(contexts.Count);
            NodePath last = null;
            for (int i = 0; i < contexts.Count; i++)
            {
                if (last != null && NodePath.IsAncestorOrSelf(last, contexts[i]))
                {
                    continue;
                }

                kept.Add(contexts[i]);
                last = contexts[i];
            }

            return kept;
        }

        /// <summary>Sorts into document order and removes duplicates, unless the list already is ordered.</summary>
        internal static MyList<NodePath> EnsureDocumentOrder(MyList<NodePath> paths)
        {
            bool ordered = true;
            for (int i = 1; i < paths.Count && ordered; i++)
            {
                ordered = NodePath.CompareDocumentOrder(paths[i - 1], paths[i]) < 0;
            }

            if (ordered)
            {
                return paths;
            }

            Sorter.Sort(paths, NodePath.CompareDocumentOrder);
            var unique = new MyList<NodePath>(paths.Count);
            for (int i = 0; i < paths.Count; i++)
            {
                if (i == 0 || NodePath.CompareDocumentOrder(paths[i - 1], paths[i]) != 0)
                {
                    unique.Add(paths[i]);
                }
            }

            return unique;
        }
    }
}
