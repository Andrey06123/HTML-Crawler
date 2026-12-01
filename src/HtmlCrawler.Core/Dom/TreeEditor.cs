using System;
using HtmlCrawler.Core.Collections;
using HtmlCrawler.Core.Parsing;
using HtmlCrawler.Core.Query;
using HtmlCrawler.Core.Text;

namespace HtmlCrawler.Core.Dom
{
    /// <summary>
    /// Modifies the document tree in place. Only the targeted nodes change; the tree is never rebuilt.
    /// <para>
    /// Sharing and copy-on-write: COPY does not duplicate nodes, the target simply references the
    /// source's children (shallow copy, <see cref="HtmlNode.RefCount"/> is incremented). Every modification
    /// obtains its node through <see cref="GetWritable"/>, which walks from the root to the location and
    /// replaces each shared node on the way (RefCount &gt; 1) by a private copy that still references the
    /// same children. So only the path to the change is duplicated ("deep copy of the part that differs");
    /// all untouched subtrees stay shared.
    /// </para>
    /// </summary>
    public static class TreeEditor
    {
        /// <summary>
        /// SET: replaces the content of every node matched by <paramref name="path"/> with
        /// <paramref name="content"/> (plain text or an HTML fragment).
        /// <list type="bullet">
        /// <item>element / document - its children are replaced;</item>
        /// <item>text node (…/text()) - the text node itself is replaced;</item>
        /// <item>attribute (…/@name) - the attribute value is replaced (content is taken literally).</item>
        /// </list>
        /// The parsed fragment is shared by all targets (it is copied only if later modified).
        /// Returns the number of modified locations.
        /// </summary>
        public static int Set(HtmlDocument document, string path, string content, SearchOptions options = null)
        {
            MyList<XPathMatch> matches = XPathEngine.Select(document.Root, path, options);
            if (matches.Count == 0)
            {
                return 0;
            }

            // Validate and parse up-front so a failure leaves the document untouched.
            bool needsNodes = false;
            for (int i = 0; i < matches.Count; i++)
            {
                needsNodes |= !matches[i].IsAttribute;
                if (!matches[i].IsAttribute && matches[i].Node.IsVoid)
                {
                    throw VoidElement(matches[i].Node);
                }
            }

            MyList<HtmlNode> fragment = needsNodes ? HtmlParser.ParseFragment(content) : null;

            // Reverse document order: replacing a text node by several nodes cannot shift
            // the indexes of locations that are still to be processed.
            MyList<XPathMatch> targets = WithoutNested(matches);
            for (int i = targets.Count - 1; i >= 0; i--)
            {
                XPathMatch match = targets[i];
                int[] location = match.Path.Indices();
                if (match.IsAttribute)
                {
                    SetAttribute(document, location, match.AttributeName, content);
                }
                else if (match.Node.Type == HtmlNodeType.Element || match.Node.Type == HtmlNodeType.Document)
                {
                    ReplaceChildren(GetWritable(document, location), fragment);
                }
                else
                {
                    ReplaceChildAt(document, location, fragment);
                }
            }

            return targets.Count;
        }

        /// <summary>
        /// COPY: the content (children) of the nodes matched by <paramref name="sourcePath"/> becomes the
        /// content of every node matched by <paramref name="targetPath"/>. No HTML is parsed and no node is
        /// duplicated - the targets reference the existing subtrees (shallow copy).
        /// Returns the number of target nodes.
        /// </summary>
        public static int Copy(HtmlDocument document, string sourcePath, string targetPath, SearchOptions options = null)
        {
            MyList<XPathMatch> sources = XPathEngine.Select(document.Root, sourcePath, options);
            if (sources.Count == 0)
            {
                throw new InvalidOperationException(Txt.Concat("The source path matches nothing: ", sourcePath));
            }

            MyList<XPathMatch> targets = XPathEngine.Select(document.Root, targetPath, options);
            if (targets.Count == 0)
            {
                return 0;
            }

            // Content to share: children of source elements, or the source text nodes themselves.
            var content = new MyList<HtmlNode>();
            for (int i = 0; i < sources.Count; i++)
            {
                XPathMatch source = sources[i];
                if (source.IsAttribute)
                {
                    throw new InvalidOperationException("COPY cannot use an attribute as source; use SET for attributes.");
                }

                if (source.Node.Type == HtmlNodeType.Element || source.Node.Type == HtmlNodeType.Document)
                {
                    content.AddRange(source.Node.Children);
                }
                else
                {
                    content.Add(source.Node);
                }
            }

            for (int t = 0; t < targets.Count; t++)
            {
                XPathMatch target = targets[t];
                if (target.IsAttribute || (target.Node.Type != HtmlNodeType.Element && target.Node.Type != HtmlNodeType.Document))
                {
                    throw new InvalidOperationException("The COPY target must be an element.");
                }

                if (target.Node.IsVoid)
                {
                    throw VoidElement(target.Node);
                }

                for (int s = 0; s < sources.Count; s++)
                {
                    // Copying a node into its own subtree would create a cycle.
                    if (target.Path.Depth > sources[s].Path.Depth && NodePath.IsAncestorOrSelf(sources[s].Path, target.Path))
                    {
                        throw new InvalidOperationException("Cannot copy a node into its own subtree.");
                    }
                }
            }

            MyList<XPathMatch> unique = WithoutNested(targets);
            for (int t = unique.Count - 1; t >= 0; t--)
            {
                ReplaceChildren(GetWritable(document, unique[t].Path.Indices()), content);
            }

            return unique.Count;
        }

        /// <summary>
        /// Returns the node at <paramref name="location"/> (child indexes from the root), ready to be
        /// modified without affecting any other location: shared nodes on the way are copied (copy-on-write).
        /// </summary>
        internal static HtmlNode GetWritable(HtmlDocument document, int[] location)
        {
            HtmlNode node = document.Root; // the root is never shared
            for (int depth = 0; depth < location.Length; depth++)
            {
                int index = location[depth];
                HtmlNode child = node.Children[index];
                if (child.RefCount > 1)
                {
                    child = Unshare(node, index);
                }

                node = child;
            }

            return node;
        }

        /// <summary>
        /// Replaces the shared child at <paramref name="index"/> of the (already private) <paramref name="parent"/>
        /// by a private copy of it. The copy references the same children, so only one node is duplicated.
        /// </summary>
        private static HtmlNode Unshare(HtmlNode parent, int index)
        {
            HtmlNode shared = parent.Children[index];
            HtmlNode copy = shared.CloneShallowFields();
            for (int i = 0; i < shared.Children.Count; i++)
            {
                copy.AppendChild(shared.Children[i]);
            }

            parent.Children[index] = copy;
            copy.RefCount = 1;
            shared.RefCount--;
            return copy;
        }

        /// <summary>Replaces all children of a private node. New children are retained before old ones are released.</summary>
        internal static void ReplaceChildren(HtmlNode parent, MyList<HtmlNode> newChildren)
        {
            var list = new MyList<HtmlNode>(newChildren.Count);
            for (int i = 0; i < newChildren.Count; i++)
            {
                newChildren[i].RefCount++;
                list.Add(newChildren[i]);
            }

            MyList<HtmlNode> old = parent.Children;
            parent.Children = list;
            for (int i = 0; i < old.Count; i++)
            {
                Release(old[i]);
            }
        }

        private static void ReplaceChildAt(HtmlDocument document, int[] location, MyList<HtmlNode> replacement)
        {
            int[] parentLocation = new int[location.Length - 1];
            for (int i = 0; i < parentLocation.Length; i++)
            {
                parentLocation[i] = location[i];
            }

            HtmlNode parent = GetWritable(document, parentLocation);
            int index = location[location.Length - 1];
            HtmlNode old = parent.Children[index];
            parent.Children.RemoveAt(index);
            for (int i = 0; i < replacement.Count; i++)
            {
                parent.Children.Insert(index + i, replacement[i]);
                replacement[i].RefCount++;
            }

            Release(old);
        }

        private static void SetAttribute(HtmlDocument document, int[] location, string name, string value)
        {
            HtmlNode owner = GetWritable(document, location);
            for (int i = 0; i < owner.Attributes.Count; i++)
            {
                if (Txt.AreEqual(owner.Attributes[i].Name, name))
                {
                    owner.Attributes[i] = new HtmlAttribute(name, value, owner.Attributes[i].Quote);
                    return;
                }
            }
        }

        /// <summary>A parent stops referencing <paramref name="node"/>; an unreferenced subtree releases its children too.</summary>
        internal static void Release(HtmlNode node)
        {
            node.RefCount--;
            if (node.RefCount > 0)
            {
                return;
            }

            for (int i = 0; i < node.Children.Count; i++)
            {
                Release(node.Children[i]);
            }
        }

        /// <summary>
        /// Drops matches that lie inside another (earlier) match: their content is replaced anyway,
        /// and their location would no longer exist.
        /// </summary>
        private static MyList<XPathMatch> WithoutNested(MyList<XPathMatch> matches)
        {
            var result = new MyList<XPathMatch>(matches.Count);
            NodePath lastContent = null;
            for (int i = 0; i < matches.Count; i++)
            {
                XPathMatch m = matches[i];
                if (lastContent != null && m.Path.Depth > lastContent.Depth && NodePath.IsAncestorOrSelf(lastContent, m.Path))
                {
                    continue;
                }

                result.Add(m);
                if (!m.IsAttribute)
                {
                    lastContent = m.Path;
                }
            }

            return result;
        }

        private static InvalidOperationException VoidElement(HtmlNode node) =>
            new InvalidOperationException(Txt.Concat(Txt.Concat("<", node.Name), "> is a void element and cannot have content."));
    }
}
