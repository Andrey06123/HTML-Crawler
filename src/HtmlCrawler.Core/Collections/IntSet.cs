namespace HtmlCrawler.Core.Collections
{
    /// <summary>Hash set of non-negative integers (open addressing, linear probing).</summary>
    public sealed class IntSet
    {
        private const int Empty = -1;

        private int[] slots;
        private int count;

        public IntSet(int capacity = 16)
        {
            int size = 16;
            while (size < capacity * 2)
            {
                size *= 2;
            }

            slots = NewSlots(size);
        }

        public int Count => count;

        /// <summary>Adds the value; returns false when it was already present.</summary>
        public bool Add(int value)
        {
            if ((count + 1) * 2 > slots.Length)
            {
                Grow();
            }

            return Insert(slots, value);
        }

        public bool Contains(int value)
        {
            int mask = slots.Length - 1;
            for (int i = Mix(value) & mask; slots[i] != Empty; i = (i + 1) & mask)
            {
                if (slots[i] == value)
                {
                    return true;
                }
            }

            return false;
        }

        private bool Insert(int[] table, int value)
        {
            int mask = table.Length - 1;
            int i = Mix(value) & mask;
            while (table[i] != Empty)
            {
                if (table[i] == value)
                {
                    return false;
                }

                i = (i + 1) & mask;
            }

            table[i] = value;
            if (table == slots)
            {
                count++;
            }

            return true;
        }

        private void Grow()
        {
            int[] old = slots;
            slots = NewSlots(old.Length * 2);
            count = 0;
            for (int i = 0; i < old.Length; i++)
            {
                if (old[i] != Empty)
                {
                    Insert(slots, old[i]);
                }
            }
        }

        private static int Mix(int value)
        {
            unchecked
            {
                uint h = (uint)value * 2654435761u;
                return (int)(h >> 1);
            }
        }

        private static int[] NewSlots(int size)
        {
            var table = new int[size];
            for (int i = 0; i < size; i++)
            {
                table[i] = Empty;
            }

            return table;
        }
    }
}
