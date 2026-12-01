using System;
using System.Collections;
using System.Collections.Generic;

namespace HtmlCrawler.Core.Collections
{
    /// <summary>
    /// Dynamic array (growable list) implemented from scratch.
    /// </summary>
    public sealed class MyList<T> : IEnumerable<T>
    {
        private const int DefaultCapacity = 4;

        private T[] items;
        private int count;

        public MyList()
        {
            items = new T[DefaultCapacity];
        }

        public MyList(int capacity)
        {
            items = new T[capacity < 1 ? 1 : capacity];
        }

        public int Count => count;

        public T this[int index]
        {
            get
            {
                CheckIndex(index);
                return items[index];
            }
            set
            {
                CheckIndex(index);
                items[index] = value;
            }
        }

        public void Add(T item)
        {
            EnsureCapacity(count + 1);
            items[count++] = item;
        }

        public void AddRange(MyList<T> other)
        {
            EnsureCapacity(count + other.count);
            for (int i = 0; i < other.count; i++)
            {
                items[count++] = other.items[i];
            }
        }

        public void Insert(int index, T item)
        {
            if (index < 0 || index > count)
            {
                throw new ArgumentOutOfRangeException(nameof(index));
            }

            EnsureCapacity(count + 1);
            for (int i = count; i > index; i--)
            {
                items[i] = items[i - 1];
            }

            items[index] = item;
            count++;
        }

        public void RemoveAt(int index)
        {
            CheckIndex(index);
            for (int i = index; i < count - 1; i++)
            {
                items[i] = items[i + 1];
            }

            count--;
            items[count] = default;
        }

        public int IndexOfReference(T item)
        {
            for (int i = 0; i < count; i++)
            {
                if (ReferenceEquals(items[i], item))
                {
                    return i;
                }
            }

            return -1;
        }

        /// <summary>Removes every element from <paramref name="newCount"/> to the end.</summary>
        public void Truncate(int newCount)
        {
            for (int i = newCount; i < count; i++)
            {
                items[i] = default;
            }

            if (newCount < count)
            {
                count = newCount;
            }
        }

        public void Clear()
        {
            for (int i = 0; i < count; i++)
            {
                items[i] = default;
            }

            count = 0;
        }

        public T Last()
        {
            if (count == 0)
            {
                throw new InvalidOperationException("The list is empty.");
            }

            return items[count - 1];
        }

        public T[] ToArray()
        {
            var result = new T[count];
            for (int i = 0; i < count; i++)
            {
                result[i] = items[i];
            }

            return result;
        }

        /// <summary>Creates a new list that holds the same element references (shallow).</summary>
        public MyList<T> ShallowClone()
        {
            var clone = new MyList<T>(count);
            for (int i = 0; i < count; i++)
            {
                clone.items[i] = items[i];
            }

            clone.count = count;
            return clone;
        }

        public IEnumerator<T> GetEnumerator()
        {
            for (int i = 0; i < count; i++)
            {
                yield return items[i];
            }
        }

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

        private void EnsureCapacity(int required)
        {
            if (required <= items.Length)
            {
                return;
            }

            int newCapacity = items.Length * 2;
            if (newCapacity < required)
            {
                newCapacity = required;
            }

            var newItems = new T[newCapacity];
            for (int i = 0; i < count; i++)
            {
                newItems[i] = items[i];
            }

            items = newItems;
        }

        private void CheckIndex(int index)
        {
            if (index < 0 || index >= count)
            {
                throw new ArgumentOutOfRangeException(nameof(index));
            }
        }
    }
}
