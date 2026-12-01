namespace HtmlCrawler.Core.Text
{
    /// <summary>
    /// Growable character buffer used instead of System.Text.StringBuilder.
    /// </summary>
    public sealed class TextBuilder
    {
        private char[] buffer;
        private int length;

        public TextBuilder(int capacity = 64)
        {
            buffer = new char[capacity < 4 ? 4 : capacity];
        }

        public int Length => length;

        public char this[int index] => buffer[index];

        public TextBuilder Append(char c)
        {
            Ensure(length + 1);
            buffer[length++] = c;
            return this;
        }

        public TextBuilder Append(string s)
        {
            if (s == null)
            {
                return this;
            }

            Ensure(length + s.Length);
            for (int i = 0; i < s.Length; i++)
            {
                buffer[length++] = s[i];
            }

            return this;
        }

        public TextBuilder Append(int value) => Append(Txt.FromInt(value));

        public TextBuilder AppendRepeated(char c, int times)
        {
            for (int i = 0; i < times; i++)
            {
                Append(c);
            }

            return this;
        }

        public TextBuilder AppendLine(string s = null)
        {
            Append(s);
            return Append('\n');
        }

        public void Clear() => length = 0;

        public override string ToString() => new string(buffer, 0, length);

        private void Ensure(int required)
        {
            if (required <= buffer.Length)
            {
                return;
            }

            int size = buffer.Length * 2;
            if (size < required)
            {
                size = required;
            }

            var bigger = new char[size];
            for (int i = 0; i < length; i++)
            {
                bigger[i] = buffer[i];
            }

            buffer = bigger;
        }
    }
}
