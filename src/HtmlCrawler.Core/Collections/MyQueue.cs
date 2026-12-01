using System;

namespace HtmlCrawler.Core.Collections
{
    /// <summary>
    /// FIFO queue based on a singly linked list with head and tail pointers.
    /// </summary>
    public sealed class MyQueue<T>
    {
        private sealed class Node
        {
            public T Value;
            public Node Next;
        }

        private Node head;
        private Node tail;
        private int count;

        public int Count => count;

        public bool IsEmpty => count == 0;

        public void Enqueue(T value)
        {
            var node = new Node { Value = value };
            if (tail == null)
            {
                head = tail = node;
            }
            else
            {
                tail.Next = node;
                tail = node;
            }

            count++;
        }

        public T Dequeue()
        {
            if (head == null)
            {
                throw new InvalidOperationException("The queue is empty.");
            }

            T value = head.Value;
            head = head.Next;
            if (head == null)
            {
                tail = null;
            }

            count--;
            return value;
        }
    }
}
