using System;

namespace HtmlCrawler.Core.Collections
{
    /// <summary>Stable merge sort for <see cref="MyList{T}"/>.</summary>
    public static class Sorter
    {
        public static void Sort<T>(MyList<T> list, Comparison<T> compare)
        {
            if (list.Count < 2)
            {
                return;
            }

            T[] items = list.ToArray();
            T[] buffer = new T[items.Length];
            MergeSort(items, buffer, 0, items.Length, compare);
            for (int i = 0; i < items.Length; i++)
            {
                list[i] = items[i];
            }
        }

        private static void MergeSort<T>(T[] items, T[] buffer, int from, int to, Comparison<T> compare)
        {
            if (to - from < 2)
            {
                return;
            }

            int mid = (from + to) / 2;
            MergeSort(items, buffer, from, mid, compare);
            MergeSort(items, buffer, mid, to, compare);

            int i = from;
            int j = mid;
            int k = from;
            while (i < mid && j < to)
            {
                buffer[k++] = compare(items[j], items[i]) < 0 ? items[j++] : items[i++];
            }

            while (i < mid)
            {
                buffer[k++] = items[i++];
            }

            while (j < to)
            {
                buffer[k++] = items[j++];
            }

            for (k = from; k < to; k++)
            {
                items[k] = buffer[k];
            }
        }
    }
}
