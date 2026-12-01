using System;

namespace HtmlCrawler.Core.Collections
{
    /// <summary>
    /// LIFO stack based on a singly linked list.
    /// </summary>
    public sealed class MyStack<T>
    {
        private sealed class Node
        {
            public T Value;
            public Node Next;
        }

        private Node top;
        private int count;

        public int Count => count;

        public bool IsEmpty => count == 0;

        public void Push(T value)
        {
            top = new Node { Value = value, Next = top };
            count++;
        }

        public T Pop()
        {
            if (top == null)
            {
                throw new InvalidOperationException("The stack is empty.");
            }

            T value = top.Value;
            top = top.Next;
            count--;
            return value;
        }

        public T Peek()
        {
            if (top == null)
            {
                throw new InvalidOperationException("The stack is empty.");
            }

            return top.Value;
        }
    }
}
