using System;
using System.Threading;
using HtmlCrawler.Core.Collections;

namespace HtmlCrawler.Core.Query
{
    /// <summary>
    /// Evaluates one path step on several threads.
    /// <para>
    /// "//" steps: the subtrees below the context nodes are split top-down into a plan tree until
    /// there are enough independent subtrees (leaves) to keep every thread busy. The leaves are walked
    /// in parallel - worker threads take leaves from a shared counter (Interlocked) and each leaf writes
    /// into its own result slot, so no locks are needed. The results are then merged by walking the
    /// plan tree, which restores document order in O(n) without sorting.
    /// </para>
    /// <para>
    /// Other steps: the context nodes are cut into contiguous chunks processed in parallel.
    /// </para>
    /// The tree is only read during a search, so sharing it between threads is safe.
    /// </summary>
    internal static class ParallelStepEvaluator
    {
        private sealed class PlanNode
        {
            public NodePath Path;
            public MyList<PlanNode> Children; // null for a leaf
            public int Leaf;
        }

        public static MyList<NodePath> Evaluate(XPathStep step, MyList<NodePath> contexts, SearchOptions options)
        {
            int target = options.MaxThreads * options.WorkItemsPerThread;
            return step.Descendant
                ? EvaluateDescendant(step, contexts, options.MaxThreads, target)
                : EvaluateChunks(step, contexts, options.MaxThreads, target);
        }

        /// <summary>Runs <paramref name="work"/>(0 .. count-1) on up to <paramref name="maxThreads"/> threads.</summary>
        public static void RunOnThreads(int count, int maxThreads, Action<int> work)
        {
            int threadCount = maxThreads < count ? maxThreads : count;
            if (threadCount <= 1)
            {
                for (int i = 0; i < count; i++)
                {
                    work(i);
                }

                return;
            }

            int next = -1;
            Exception failure = null;
            var threads = new Thread[threadCount];
            for (int t = 0; t < threadCount; t++)
            {
                threads[t] = new Thread(() =>
                {
                    try
                    {
                        int i;
                        while ((i = Interlocked.Increment(ref next)) < count && Volatile.Read(ref failure) == null)
                        {
                            work(i);
                        }
                    }
                    catch (Exception e)
                    {
                        Interlocked.CompareExchange(ref failure, e, null);
                    }
                })
                {
                    IsBackground = true,
                    Name = "xpath-worker-" + t,
                };
                threads[t].Start();
            }

            for (int t = 0; t < threadCount; t++)
            {
                threads[t].Join();
            }

            if (failure != null)
            {
                throw new InvalidOperationException("Parallel search failed: " + failure.Message, failure);
            }
        }

        private static MyList<NodePath> EvaluateChunks(XPathStep step, MyList<NodePath> contexts, int threads, int target)
        {
            int chunks = contexts.Count < target ? contexts.Count : target;
            var results = new MyList<NodePath>[chunks];
            RunOnThreads(chunks, threads, c =>
            {
                int from = (int)((long)contexts.Count * c / chunks);
                int to = (int)((long)contexts.Count * (c + 1) / chunks);
                var local = new MyList<NodePath>();
                for (int i = from; i < to; i++)
                {
                    XPathEngine.ApplyStep(step, contexts[i], local);
                }

                results[c] = local;
            });

            var merged = new MyList<NodePath>();
            for (int i = 0; i < chunks; i++)
            {
                merged.AddRange(results[i]);
            }

            return XPathEngine.EnsureDocumentOrder(merged);
        }

        private static MyList<NodePath> EvaluateDescendant(XPathStep step, MyList<NodePath> contexts, int threads, int target)
        {
            contexts = XPathEngine.RemoveNested(contexts);

            // 1. Plan: split subtrees breadth-first until there are enough leaves.
            var roots = new MyList<PlanNode>(contexts.Count);
            var leaves = new MyList<PlanNode>(contexts.Count);
            for (int i = 0; i < contexts.Count; i++)
            {
                var plan = new PlanNode { Path = contexts[i] };
                roots.Add(plan);
                leaves.Add(plan);
            }

            bool changed = true;
            while (leaves.Count < target && changed)
            {
                changed = false;
                var refined = new MyList<PlanNode>(leaves.Count * 2);
                for (int i = 0; i < leaves.Count; i++)
                {
                    PlanNode leaf = leaves[i];
                    int childCount = leaf.Path.Node.Children.Count;
                    if (childCount == 0)
                    {
                        refined.Add(leaf);
                        continue;
                    }

                    leaf.Children = new MyList<PlanNode>(childCount);
                    for (int c = 0; c < childCount; c++)
                    {
                        var child = new PlanNode { Path = leaf.Path.Child(c) };
                        leaf.Children.Add(child);
                        refined.Add(child);
                    }

                    changed = true;
                }

                leaves = refined;
            }

            // 2. Walk the leaf subtrees in parallel.
            for (int i = 0; i < leaves.Count; i++)
            {
                leaves[i].Leaf = i;
            }

            var results = new MyList<NodePath>[leaves.Count];
            MyList<PlanNode> work = leaves;
            RunOnThreads(work.Count, threads, i =>
            {
                var local = new MyList<NodePath>();
                XPathEngine.WalkInDocumentOrder(step, work[i].Path, local);
                results[i] = local;
            });

            // 3. Merge along the plan tree (document order).
            var merged = new MyList<NodePath>();
            for (int i = 0; i < roots.Count; i++)
            {
                Merge(step, roots[i], results, merged);
            }

            return step.Kind == StepKind.Parent ? XPathEngine.EnsureDocumentOrder(merged) : merged;
        }

        private static void Merge(XPathStep step, PlanNode plan, MyList<NodePath>[] results, MyList<NodePath> output)
        {
            if (plan.Children == null)
            {
                output.AddRange(results[plan.Leaf]);
                return;
            }

            if (step.Kind == StepKind.Self || step.Kind == StepKind.Parent)
            {
                XPathEngine.ApplyStep(step, plan.Path, output);
                for (int i = 0; i < plan.Children.Count; i++)
                {
                    Merge(step, plan.Children[i], results, output);
                }

                return;
            }

            // Matching children of the split node, interleaved with the results of their subtrees.
            var candidates = new MyList<NodePath>();
            XPathEngine.ApplyStep(step, plan.Path, candidates);
            int next = 0;
            for (int i = 0; i < plan.Children.Count; i++)
            {
                if (next < candidates.Count && candidates[next].Index == i)
                {
                    output.Add(candidates[next]);
                    next++;
                }

                Merge(step, plan.Children[i], results, output);
            }
        }
    }
}
