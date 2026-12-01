using HtmlCrawler.Core.Collections;

namespace HtmlCrawler.Core.Compression
{
    /// <summary>
    /// Canonical Huffman coding of bytes (frequency-based compression).
    /// <para>
    /// Format: original length (int32), 256 code lengths (1 byte each, 0 = symbol unused), bit stream
    /// (most significant bit first). Only code lengths are stored; the decoder rebuilds the same
    /// canonical codes from them.
    /// </para>
    /// </summary>
    public static class Huffman
    {
        private sealed class Node
        {
            public long Weight;
            public int Symbol = -1;
            public int Order; // tie-breaker so the tree is deterministic
            public Node Left;
            public Node Right;
        }

        public static byte[] Encode(byte[] input)
        {
            var output = new ByteBuffer(input.Length / 2 + 300);
            output.WriteInt32(input.Length);

            var frequencies = new long[256];
            for (int i = 0; i < input.Length; i++)
            {
                frequencies[input[i]]++;
            }

            byte[] lengths = CodeLengths(frequencies);
            output.Write(lengths);
            if (input.Length == 0)
            {
                return output.ToArray();
            }

            BuildCanonicalCodes(lengths, out ulong[] codes);
            var bits = new BitWriter(output);
            for (int i = 0; i < input.Length; i++)
            {
                bits.Write(codes[input[i]], lengths[input[i]]);
            }

            bits.Flush();
            return output.ToArray();
        }

        public static byte[] Decode(byte[] data)
        {
            var reader = new ByteReader(data);
            int length = reader.ReadInt32();
            if (length < 0)
            {
                throw new CorruptDataException("Invalid Huffman header.");
            }

            byte[] lengths = reader.ReadBytes(256);
            var output = new byte[length];
            if (length == 0)
            {
                return output;
            }

            // Canonical decoding tables: per code length, the first code and where its symbols start.
            int maxLength = 0;
            var countPerLength = new int[65];
            for (int s = 0; s < 256; s++)
            {
                if (lengths[s] > 64)
                {
                    throw new CorruptDataException("Invalid Huffman code length.");
                }

                countPerLength[lengths[s]]++;
                if (lengths[s] > maxLength)
                {
                    maxLength = lengths[s];
                }
            }

            countPerLength[0] = 0;
            if (maxLength == 0)
            {
                throw new CorruptDataException("Huffman table is empty.");
            }

            int[] sortedSymbols = SymbolsInCanonicalOrder(lengths);
            var firstCode = new ulong[65];
            var firstIndex = new int[65];
            ulong code = 0;
            int index = 0;
            for (int len = 1; len <= maxLength; len++)
            {
                code <<= 1;
                firstCode[len] = code;
                firstIndex[len] = index;
                code += (ulong)countPerLength[len];
                index += countPerLength[len];
            }

            var bits = new BitReader(data, reader.Position);
            for (int i = 0; i < length; i++)
            {
                ulong value = 0;
                int len = 0;
                while (true)
                {
                    value = (value << 1) | (uint)bits.ReadBit();
                    len++;
                    if (len > maxLength)
                    {
                        throw new CorruptDataException("Invalid Huffman code.");
                    }

                    ulong offset = value - firstCode[len];
                    if (value >= firstCode[len] && offset < (ulong)countPerLength[len])
                    {
                        output[i] = (byte)sortedSymbols[firstIndex[len] + (int)offset];
                        break;
                    }
                }
            }

            return output;
        }

        /// <summary>Builds the Huffman tree with a min-heap and returns the depth of each symbol.</summary>
        private static byte[] CodeLengths(long[] frequencies)
        {
            var lengths = new byte[256];
            int order = 0;
            var heap = new MinHeap<Node>((a, b) => a.Weight != b.Weight ? (a.Weight < b.Weight ? -1 : 1) : a.Order - b.Order);
            for (int s = 0; s < 256; s++)
            {
                if (frequencies[s] > 0)
                {
                    heap.Push(new Node { Weight = frequencies[s], Symbol = s, Order = order++ });
                }
            }

            if (heap.Count == 0)
            {
                return lengths;
            }

            if (heap.Count == 1)
            {
                lengths[heap.Pop().Symbol] = 1; // a single symbol still needs one bit
                return lengths;
            }

            while (heap.Count > 1)
            {
                Node a = heap.Pop();
                Node b = heap.Pop();
                heap.Push(new Node { Weight = a.Weight + b.Weight, Left = a, Right = b, Order = order++ });
            }

            var stack = new MyStack<Node>();
            var depths = new MyStack<int>();
            stack.Push(heap.Pop());
            depths.Push(0);
            while (!stack.IsEmpty)
            {
                Node node = stack.Pop();
                int depth = depths.Pop();
                if (node.Symbol >= 0)
                {
                    lengths[node.Symbol] = (byte)depth;
                    continue;
                }

                stack.Push(node.Left);
                depths.Push(depth + 1);
                stack.Push(node.Right);
                depths.Push(depth + 1);
            }

            return lengths;
        }

        private static void BuildCanonicalCodes(byte[] lengths, out ulong[] codes)
        {
            codes = new ulong[256];
            int[] sorted = SymbolsInCanonicalOrder(lengths);
            ulong code = 0;
            int previousLength = 0;
            for (int i = 0; i < sorted.Length; i++)
            {
                int s = sorted[i];
                code <<= lengths[s] - previousLength;
                codes[s] = code;
                code++;
                previousLength = lengths[s];
            }
        }

        /// <summary>Used symbols sorted by (code length, symbol value).</summary>
        private static int[] SymbolsInCanonicalOrder(byte[] lengths)
        {
            var list = new MyList<int>();
            for (int len = 1; len <= 64; len++)
            {
                for (int s = 0; s < 256; s++)
                {
                    if (lengths[s] == len)
                    {
                        list.Add(s);
                    }
                }
            }

            return list.ToArray();
        }

        private sealed class BitWriter
        {
            private readonly ByteBuffer output;
            private int current;
            private int used;

            public BitWriter(ByteBuffer output)
            {
                this.output = output;
            }

            public void Write(ulong code, int length)
            {
                for (int i = length - 1; i >= 0; i--)
                {
                    current = (current << 1) | (int)((code >> i) & 1);
                    if (++used == 8)
                    {
                        output.Write((byte)current);
                        current = 0;
                        used = 0;
                    }
                }
            }

            public void Flush()
            {
                if (used > 0)
                {
                    output.Write((byte)(current << (8 - used)));
                    current = 0;
                    used = 0;
                }
            }
        }

        private sealed class BitReader
        {
            private readonly byte[] data;
            private int pos;
            private int bit = 8;
            private int current;

            public BitReader(byte[] data, int offset)
            {
                this.data = data;
                pos = offset;
            }

            public int ReadBit()
            {
                if (bit == 8)
                {
                    if (pos >= data.Length)
                    {
                        throw new CorruptDataException("Huffman stream is truncated.");
                    }

                    current = data[pos++];
                    bit = 0;
                }

                return (current >> (7 - bit++)) & 1;
            }
        }
    }
}
