using System;

namespace HtmlCrawler.Core.Compression
{
    /// <summary>Growable byte array with little-endian writers.</summary>
    public sealed class ByteBuffer
    {
        private byte[] data;
        private int length;

        public ByteBuffer(int capacity = 256)
        {
            data = new byte[capacity < 16 ? 16 : capacity];
        }

        public int Length => length;

        public void Write(byte b)
        {
            if (length == data.Length)
            {
                Grow(length + 1);
            }

            data[length++] = b;
        }

        public void Write(byte[] bytes) => Write(bytes, 0, bytes.Length);

        public void Write(byte[] bytes, int offset, int count)
        {
            if (length + count > data.Length)
            {
                Grow(length + count);
            }

            for (int i = 0; i < count; i++)
            {
                data[length++] = bytes[offset + i];
            }
        }

        public void WriteInt32(int value)
        {
            Write((byte)value);
            Write((byte)(value >> 8));
            Write((byte)(value >> 16));
            Write((byte)(value >> 24));
        }

        public void WriteUInt32(uint value) => WriteInt32((int)value);

        public void WriteString(string s)
        {
            if (s == null)
            {
                WriteInt32(-1);
                return;
            }

            byte[] bytes = System.Text.Encoding.UTF8.GetBytes(s);
            WriteInt32(bytes.Length);
            Write(bytes);
        }

        public byte[] ToArray()
        {
            var result = new byte[length];
            Array.Copy(data, result, length);
            return result;
        }

        private void Grow(int required)
        {
            int size = data.Length * 2;
            if (size < required)
            {
                size = required;
            }

            var bigger = new byte[size];
            Array.Copy(data, bigger, length);
            data = bigger;
        }
    }

    /// <summary>Sequential little-endian reader with bounds checks (corrupt input fails cleanly).</summary>
    public sealed class ByteReader
    {
        private readonly byte[] data;
        private int pos;

        public ByteReader(byte[] data, int offset = 0)
        {
            this.data = data;
            pos = offset;
        }

        public int Position => pos;

        public bool AtEnd => pos >= data.Length;

        public byte ReadByte()
        {
            if (pos >= data.Length)
            {
                throw new CorruptDataException("Unexpected end of data.");
            }

            return data[pos++];
        }

        public int ReadInt32()
        {
            int b0 = ReadByte();
            int b1 = ReadByte();
            int b2 = ReadByte();
            int b3 = ReadByte();
            return b0 | (b1 << 8) | (b2 << 16) | (b3 << 24);
        }

        public uint ReadUInt32() => (uint)ReadInt32();

        public byte[] ReadBytes(int count)
        {
            if (count < 0 || pos + count > data.Length)
            {
                throw new CorruptDataException("Unexpected end of data.");
            }

            var result = new byte[count];
            Array.Copy(data, pos, result, 0, count);
            pos += count;
            return result;
        }

        public string ReadString()
        {
            int length = ReadInt32();
            if (length == -1)
            {
                return null;
            }

            return System.Text.Encoding.UTF8.GetString(ReadBytes(length));
        }
    }

    public sealed class CorruptDataException : Exception
    {
        public CorruptDataException(string message)
            : base(message)
        {
        }
    }
}
