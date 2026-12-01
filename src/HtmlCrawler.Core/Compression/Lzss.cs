namespace HtmlCrawler.Core.Compression
{
    /// <summary>
    /// LZSS dictionary compression (LZ77 family).
    /// <para>
    /// The output is a sequence of groups: one flag byte followed by up to 8 items. Flag bit i = 1 means
    /// item i is a literal byte; 0 means a back-reference of 3 bytes: distance (1..65535, 2 bytes) and
    /// length - 3 (1 byte, so 3..258). Matches are found with hash chains over 3-byte prefixes.
    /// </para>
    /// </summary>
    public static class Lzss
    {
        private const int MinMatch = 3;
        private const int MaxMatch = 258;
        private const int WindowSize = 65535;
        private const int HashBits = 16;
        private const int MaxChain = 96;

        public static byte[] Compress(byte[] input)
        {
            var output = new ByteBuffer(input.Length / 2 + 16);
            int n = input.Length;
            var head = new int[1 << HashBits];
            var prev = new int[n > 0 ? n : 1];
            for (int i = 0; i < head.Length; i++)
            {
                head[i] = -1;
            }

            int flagPos = -1;
            int flagBit = 8;
            var group = new byte[1 + 8 * 3];
            int groupLength = 0;
            byte flags = 0;

            int pos = 0;
            while (pos < n)
            {
                if (flagBit == 8)
                {
                    if (flagPos >= 0)
                    {
                        group[0] = flags;
                        output.Write(group, 0, groupLength);
                    }

                    flagPos = 0;
                    flagBit = 0;
                    flags = 0;
                    groupLength = 1;
                }

                FindLongestMatch(input, pos, head, prev, out int bestLength, out int bestDistance);
                if (bestLength >= MinMatch)
                {
                    group[groupLength++] = (byte)bestDistance;
                    group[groupLength++] = (byte)(bestDistance >> 8);
                    group[groupLength++] = (byte)(bestLength - MinMatch);
                    for (int k = 0; k < bestLength; k++)
                    {
                        Insert(input, pos + k, head, prev);
                    }

                    pos += bestLength;
                }
                else
                {
                    flags |= (byte)(1 << flagBit);
                    group[groupLength++] = input[pos];
                    Insert(input, pos, head, prev);
                    pos++;
                }

                flagBit++;
            }

            if (flagPos >= 0)
            {
                group[0] = flags;
                output.Write(group, 0, groupLength);
            }

            return output.ToArray();
        }

        public static byte[] Decompress(byte[] input, int originalLength)
        {
            var output = new byte[originalLength];
            int outPos = 0;
            int inPos = 0;
            while (outPos < originalLength)
            {
                if (inPos >= input.Length)
                {
                    throw new CorruptDataException("LZSS stream is truncated.");
                }

                byte flags = input[inPos++];
                for (int bit = 0; bit < 8 && outPos < originalLength; bit++)
                {
                    if ((flags & (1 << bit)) != 0)
                    {
                        if (inPos >= input.Length)
                        {
                            throw new CorruptDataException("LZSS stream is truncated.");
                        }

                        output[outPos++] = input[inPos++];
                        continue;
                    }

                    if (inPos + 3 > input.Length)
                    {
                        throw new CorruptDataException("LZSS stream is truncated.");
                    }

                    int distance = input[inPos] | (input[inPos + 1] << 8);
                    int length = input[inPos + 2] + MinMatch;
                    inPos += 3;
                    if (distance == 0 || distance > outPos || outPos + length > originalLength)
                    {
                        throw new CorruptDataException("LZSS stream is corrupt.");
                    }

                    // Byte by byte: overlapping copies (distance < length) repeat a pattern.
                    int from = outPos - distance;
                    for (int k = 0; k < length; k++)
                    {
                        output[outPos++] = output[from + k];
                    }
                }
            }

            return output;
        }

        private static int Hash(byte[] data, int pos) =>
            ((data[pos] << 10) ^ (data[pos + 1] << 5) ^ data[pos + 2]) & ((1 << HashBits) - 1);

        private static void Insert(byte[] data, int pos, int[] head, int[] prev)
        {
            if (pos + MinMatch > data.Length)
            {
                return;
            }

            int h = Hash(data, pos);
            prev[pos] = head[h];
            head[h] = pos;
        }

        private static void FindLongestMatch(byte[] data, int pos, int[] head, int[] prev, out int bestLength, out int bestDistance)
        {
            bestLength = 0;
            bestDistance = 0;
            if (pos + MinMatch > data.Length)
            {
                return;
            }

            int maxLength = data.Length - pos;
            if (maxLength > MaxMatch)
            {
                maxLength = MaxMatch;
            }

            int candidate = head[Hash(data, pos)];
            int chain = 0;
            while (candidate >= 0 && pos - candidate <= WindowSize && chain++ < MaxChain)
            {
                if (data[candidate + bestLength] == data[pos + bestLength])
                {
                    int length = 0;
                    while (length < maxLength && data[candidate + length] == data[pos + length])
                    {
                        length++;
                    }

                    if (length > bestLength)
                    {
                        bestLength = length;
                        bestDistance = pos - candidate;
                        if (length == maxLength)
                        {
                            break;
                        }
                    }
                }

                candidate = prev[candidate];
            }
        }
    }
}
