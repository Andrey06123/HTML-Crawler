using System;

namespace HtmlCrawler.Core.Collections
{
    /// <summary>Binary min-heap (priority queue) over an array.</summary>
    public sealed class MinHeap<T>
    {
        private readonly Comparison<T> compare;
        private T[] items = new T[16];
        private int count;

        public MinHeap(Comparison<T> compare)
        {
            this.compare = compare;
        }

        public int Count => count;

        public void Push(T item)
        {
            if (count == items.Length)
            {
                var bigger = new T[items.Length * 2];
                for (int i = 0; i < count; i++)
                {
                    bigger[i] = items[i];
                }

                items = bigger;
            }

            int pos = count++;
            items[pos] = item;
            while (pos > 0)
            {
                int parent = (pos - 1) / 2;
                if (compare(items[pos], items[parent]) >= 0)
                {
                    break;
                }

                Swap(pos, parent);
                pos = parent;
            }
        }

        public T Pop()
        {
            if (count == 0)
            {
                throw new InvalidOperationException("The heap is empty.");
            }

            T top = items[0];
            items[0] = items[--count];
            items[count] = default;
            int pos = 0;
            while (true)
            {
                int left = pos * 2 + 1;
                int right = left + 1;
                int smallest = pos;
                if (left < count && compare(items[left], items[smallest]) < 0)
                {
                    smallest = left;
                }

                if (right < count && compare(items[right], items[smallest]) < 0)
                {
                    smallest = right;
                }

                if (smallest == pos)
                {
                    break;
                }

                Swap(pos, smallest);
                pos = smallest;
            }

            return top;
        }

        private void Swap(int a, int b)
        {
            T tmp = items[a];
            items[a] = items[b];
            items[b] = tmp;
        }
    }
}
