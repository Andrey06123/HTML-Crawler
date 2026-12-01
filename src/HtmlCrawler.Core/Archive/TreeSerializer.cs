using HtmlCrawler.Core.Collections;
using HtmlCrawler.Core.Compression;
using HtmlCrawler.Core.Dom;

namespace HtmlCrawler.Core.Archive
{
    /// <summary>
    /// Binary form of the document tree. Every node object is written once (node table) and children
    /// are stored as indexes into that table, so subtrees shared after COPY stay shared after loading.
    /// </summary>
    public static class TreeSerializer
    {
        private sealed class IdMap
        {
            // Node.Id -> table index, with open addressing on the int ids.
            private int[] keys = Fill(new int[64], -1);
            private int[] values = new int[64];
            private int count;

            public bool TryGet(int key, out int value)
            {
                int mask = keys.Length - 1;
                for (int i = Slot(key, mask); keys[i] != -1; i = (i + 1) & mask)
                {
                    if (keys[i] == key)
                    {
                        value = values[i];
                        return true;
                    }
                }

                value = -1;
                return false;
            }

            public void Set(int key, int value)
            {
                if ((count + 1) * 2 > keys.Length)
                {
                    int[] oldKeys = keys;
                    int[] oldValues = values;
                    keys = Fill(new int[oldKeys.Length * 2], -1);
                    values = new int[oldKeys.Length * 2];
                    count = 0;
                    for (int i = 0; i < oldKeys.Length; i++)
                    {
                        if (oldKeys[i] != -1)
                        {
                            Set(oldKeys[i], oldValues[i]);
                        }
                    }
                }

                int mask = keys.Length - 1;
                int s = Slot(key, mask);
                while (keys[s] != -1 && keys[s] != key)
                {
                    s = (s + 1) & mask;
                }

                if (keys[s] == -1)
                {
                    count++;
                }

                keys[s] = key;
                values[s] = value;
            }

            private static int Slot(int key, int mask) => (int)(((uint)key * 2654435761u) >> 1) & mask;

            private static int[] Fill(int[] array, int value)
            {
                for (int i = 0; i < array.Length; i++)
                {
                    array[i] = value;
                }

                return array;
            }
        }

        public static byte[] Serialize(HtmlNode root)
        {
            // 1. Number every distinct node object in post-order: a node gets its number after all of its
            //    children, so every child index is smaller than its parent's (even for shared nodes).
            var table = new MyList<HtmlNode>();
            var index = new IdMap();
            var stack = new MyStack<HtmlNode>();
            var expanded = new MyStack<bool>();
            stack.Push(root);
            expanded.Push(false);
            while (!stack.IsEmpty)
            {
                HtmlNode node = stack.Pop();
                bool childrenDone = expanded.Pop();
                if (index.TryGet(node.Id, out _))
                {
                    continue;
                }

                if (childrenDone)
                {
                    index.Set(node.Id, table.Count);
                    table.Add(node);
                    continue;
                }

                stack.Push(node);
                expanded.Push(true);
                for (int i = node.Children.Count - 1; i >= 0; i--)
                {
                    if (!index.TryGet(node.Children[i].Id, out _))
                    {
                        stack.Push(node.Children[i]);
                        expanded.Push(false);
                    }
                }
            }

            // 2. Write the table.
            var output = new ByteBuffer(table.Count * 16);
            output.WriteInt32(table.Count);
            for (int n = 0; n < table.Count; n++)
            {
                HtmlNode node = table[n];
                output.Write((byte)node.Type);
                output.WriteString(node.Name);
                output.WriteString(node.Text);
                output.WriteInt32(node.Attributes.Count);
                for (int a = 0; a < node.Attributes.Count; a++)
                {
                    HtmlAttribute attribute = node.Attributes[a];
                    output.WriteString(attribute.Name);
                    output.WriteString(attribute.Value);
                    output.Write((byte)attribute.Quote);
                }

                output.WriteInt32(node.Children.Count);
                for (int c = 0; c < node.Children.Count; c++)
                {
                    index.TryGet(node.Children[c].Id, out int childIndex);
                    output.WriteInt32(childIndex);
                }
            }

            return output.ToArray();
        }

        public static HtmlNode Deserialize(byte[] data)
        {
            var reader = new ByteReader(data);
            int count = reader.ReadInt32();
            if (count < 1 || count > data.Length)
            {
                throw new CorruptDataException("Invalid node table.");
            }

            var nodes = new HtmlNode[count];
            var childIndexes = new int[count][];
            for (int n = 0; n < count; n++)
            {
                var type = (HtmlNodeType)reader.ReadByte();
                string name = reader.ReadString();
                string text = reader.ReadString();
                HtmlNode node;
                switch (type)
                {
                    case HtmlNodeType.Document:
                        node = HtmlNode.CreateDocument();
                        node.RefCount = 0;
                        break;
                    case HtmlNodeType.Element:
                        node = HtmlNode.CreateElement(name);
                        break;
                    case HtmlNodeType.Text:
                        node = HtmlNode.CreateText(text);
                        break;
                    case HtmlNodeType.Comment:
                        node = HtmlNode.CreateComment(text);
                        break;
                    case HtmlNodeType.Doctype:
                        node = HtmlNode.CreateDoctype(text);
                        break;
                    default:
                        throw new CorruptDataException("Unknown node type.");
                }

                int attributes = reader.ReadInt32();
                for (int a = 0; a < attributes; a++)
                {
                    string attributeName = reader.ReadString();
                    string value = reader.ReadString();
                    node.AddAttribute(new HtmlAttribute(attributeName, value, (char)reader.ReadByte()));
                }

                int children = reader.ReadInt32();
                if (children < 0 || children > count)
                {
                    throw new CorruptDataException("Invalid child count.");
                }

                childIndexes[n] = new int[children];
                for (int c = 0; c < children; c++)
                {
                    int child = reader.ReadInt32();
                    if (child < 0 || child >= n)
                    {
                        // Post-order numbering: a child always has a smaller index (also rules out cycles).
                        throw new CorruptDataException("Invalid child reference.");
                    }

                    childIndexes[n][c] = child;
                }

                nodes[n] = node;
            }

            for (int n = 0; n < count; n++)
            {
                for (int c = 0; c < childIndexes[n].Length; c++)
                {
                    nodes[n].AppendChild(nodes[childIndexes[n][c]]);
                }
            }

            HtmlNode root = nodes[count - 1]; // post-order: the root is last
            if (root.Type != HtmlNodeType.Document || root.RefCount != 0)
            {
                throw new CorruptDataException("Invalid document root.");
            }

            root.RefCount = 1;
            return root;
        }
    }
}
