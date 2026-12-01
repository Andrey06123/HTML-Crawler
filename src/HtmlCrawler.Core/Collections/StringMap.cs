using HtmlCrawler.Core.Text;

namespace HtmlCrawler.Core.Collections
{
    /// <summary>
    /// Hash table with string keys (separate chaining, FNV-1a hash).
    /// </summary>
    public sealed class StringMap<TValue>
    {
        private sealed class Entry
        {
            public string Key;
            public TValue Value;
            public Entry Next;
        }

        private Entry[] buckets;
        private int count;

        public StringMap(int capacity = 16)
        {
            buckets = new Entry[capacity < 4 ? 4 : capacity];
        }

        public int Count => count;

        public void Set(string key, TValue value)
        {
            int index = BucketOf(key, buckets.Length);
            for (Entry e = buckets[index]; e != null; e = e.Next)
            {
                if (Txt.AreEqual(e.Key, key))
                {
                    e.Value = value;
                    return;
                }
            }

            buckets[index] = new Entry { Key = key, Value = value, Next = buckets[index] };
            count++;
            if (count > buckets.Length * 3 / 4)
            {
                Grow();
            }
        }

        public bool TryGet(string key, out TValue value)
        {
            for (Entry e = buckets[BucketOf(key, buckets.Length)]; e != null; e = e.Next)
            {
                if (Txt.AreEqual(e.Key, key))
                {
                    value = e.Value;
                    return true;
                }
            }

            value = default;
            return false;
        }

        public bool ContainsKey(string key) => TryGet(key, out _);

        public MyList<string> Keys()
        {
            var keys = new MyList<string>(count);
            for (int i = 0; i < buckets.Length; i++)
            {
                for (Entry e = buckets[i]; e != null; e = e.Next)
                {
                    keys.Add(e.Key);
                }
            }

            return keys;
        }

        public static int Hash(string key)
        {
            unchecked
            {
                uint hash = 2166136261;
                for (int i = 0; i < key.Length; i++)
                {
                    hash ^= key[i];
                    hash *= 16777619;
                }

                return (int)(hash & 0x7FFFFFFF);
            }
        }

        private static int BucketOf(string key, int size) => Hash(key) % size;

        private void Grow()
        {
            var old = buckets;
            buckets = new Entry[old.Length * 2];
            for (int i = 0; i < old.Length; i++)
            {
                Entry e = old[i];
                while (e != null)
                {
                    Entry next = e.Next;
                    int index = BucketOf(e.Key, buckets.Length);
                    e.Next = buckets[index];
                    buckets[index] = e;
                    e = next;
                }
            }
        }
    }
}
