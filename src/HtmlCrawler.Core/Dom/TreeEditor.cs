using System;
using HtmlCrawler.Core.Collections;
using HtmlCrawler.Core.Parsing;
using HtmlCrawler.Core.Query;
using HtmlCrawler.Core.Text;

namespace HtmlCrawler.Core.Dom
{
    /// <summary>
    /// Modifies the document tree in place. Only the targeted nodes change; the rest of the tree
    /// is never rebuilt.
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
        /// Returns the number of modified locations.
        /// </summary>
        public static int Set(HtmlDocument document, string path, string content, SearchOptions options = null)
        {
            MyList<XPathMatch> matches = XPathEngine.Select(document.Root, path, options);
            if (matches.Count == 0)
            {
                return 0;
            }

            // Parse once up-front so an invalid fragment leaves the document untouched.
            bool needsNodes = false;
            for (int i = 0; i < matches.Count; i++)
            {
                needsNodes |= !matches[i].IsAttribute;
            }

            MyList<HtmlNode> fragment = needsNodes ? HtmlParser.ParseFragment(content) : null;

            int modified = 0;
            MyList<XPathMatch> targets = WithoutNested(matches);
            for (int i = 0; i < targets.Count; i++)
            {
                XPathMatch match = targets[i];
                int[] location = match.Path.Indices();
                if (match.IsAttribute)
                {
                    SetAttribute(document, location, match.AttributeName, content);
                }
                else if (match.Node.Type == HtmlNodeType.Element || match.Node.Type == HtmlNodeType.Document)
                {
                    if (match.Node.IsVoid)
                    {
                        throw new InvalidOperationException(Txt.Concat(Txt.Concat("<", match.Node.Name), "> is a void element and cannot have content."));
                    }

                    ReplaceChildren(GetWritable(document, location), CopyOf(fragment));
                }
                else
                {
                    ReplaceChildAt(document, location, CopyOf(fragment));
                }

                modified++;
            }

            return modified;
        }

        /// <summary>
        /// Returns the node at <paramref name="location"/> (child indexes from the root) so that it can be
        /// modified without affecting any other location of the document.
        /// </summary>
        internal static HtmlNode GetWritable(HtmlDocument document, int[] location)
        {
            HtmlNode node = document.Root;
            for (int depth = 0; depth < location.Length; depth++)
            {
                node = node.Children[location[depth]];
            }

            return node;
        }

        internal static void ReplaceChildren(HtmlNode parent, MyList<HtmlNode> newChildren)
        {
            for (int i = 0; i < parent.Children.Count; i++)
            {
                Release(parent.Children[i]);
            }

            parent.Children = new MyList<HtmlNode>(newChildren.Count);
            for (int i = 0; i < newChildren.Count; i++)
            {
                parent.AppendChild(newChildren[i]);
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
            Release(parent.Children[index]);
            parent.Children.RemoveAt(index);
            for (int i = 0; i < replacement.Count; i++)
            {
                parent.Children.Insert(index + i, replacement[i]);
                replacement[i].RefCount++;
            }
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

        /// <summary>A parent stops referencing <paramref name="node"/>; unreferenced subtrees release their children too.</summary>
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

        /// <summary>Independent copy of the parsed fragment for one target.</summary>
        private static MyList<HtmlNode> CopyOf(MyList<HtmlNode> fragment)
        {
            var copy = new MyList<HtmlNode>(fragment.Count);
            for (int i = 0; i < fragment.Count; i++)
            {
                copy.Add(DeepClone(fragment[i]));
            }

            return copy;
        }

        internal static HtmlNode DeepClone(HtmlNode node)
        {
            HtmlNode clone = node.CloneShallowFields();
            for (int i = 0; i < node.Children.Count; i++)
            {
                clone.AppendChild(DeepClone(node.Children[i]));
            }

            return clone;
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
                if (lastContent != null && IsStrictlyInside(lastContent, m.Path))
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

        private static bool IsStrictlyInside(NodePath ancestor, NodePath path) =>
            path.Depth > ancestor.Depth && NodePath.IsAncestorOrSelf(ancestor, path);
    }
}
