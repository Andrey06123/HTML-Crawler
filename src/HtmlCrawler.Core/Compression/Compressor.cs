namespace HtmlCrawler.Core.Compression
{
    /// <summary>
    /// Two-stage compression: LZSS removes repeated sequences, then canonical Huffman coding
    /// shortens the frequent bytes of the LZSS output.
    /// <para>Format: method byte, original length, CRC-32 of the original data, compressed payload.</para>
    /// Method 0 = stored (used when compression would not help), 1 = LZSS + Huffman.
    /// </summary>
    public static class Compressor
    {
        private const byte Stored = 0;
        private const byte LzssHuffman = 1;

        public static byte[] Compress(byte[] data)
        {
            byte[] packed = Huffman.Encode(Lzss.Compress(data));
            bool useStored = packed.Length >= data.Length;

            var output = new ByteBuffer((useStored ? data.Length : packed.Length) + 16);
            output.Write(useStored ? Stored : LzssHuffman);
            output.WriteInt32(data.Length);
            output.WriteUInt32(Crc32.Compute(data));
            output.Write(useStored ? data : packed);
            return output.ToArray();
        }

        public static byte[] Decompress(byte[] compressed)
        {
            var reader = new ByteReader(compressed);
            byte method = reader.ReadByte();
            int length = reader.ReadInt32();
            uint crc = reader.ReadUInt32();
            byte[] payload = reader.ReadBytes(compressed.Length - reader.Position);
            if (length < 0)
            {
                throw new CorruptDataException("Invalid compressed header.");
            }

            byte[] data;
            switch (method)
            {
                case Stored:
                    data = payload;
                    break;
                case LzssHuffman:
                    data = Lzss.Decompress(Huffman.Decode(payload), length);
                    break;
                default:
                    throw new CorruptDataException("Unknown compression method.");
            }

            if (data.Length != length || Crc32.Compute(data) != crc)
            {
                throw new CorruptDataException("Checksum mismatch - the archive is corrupt.");
            }

            return data;
        }
    }
}
