using System;
using System.Collections.Generic;

namespace RCS.Core.PathPlaning
{
    internal sealed class MinPriorityQueue<T>
    {
        private readonly List<(T Item, double Priority)> _heap = new();
        private readonly IEqualityComparer<T> _comparer;

        public MinPriorityQueue(IEqualityComparer<T> comparer)
        {
            _comparer = comparer ?? EqualityComparer<T>.Default;
        }

        public int Count => _heap.Count;

        public void Enqueue(T item, double priority)
        {
            _heap.Add((item, priority));
            SiftUp(_heap.Count - 1);
        }

        public (T Item, double Priority) Dequeue()
        {
            if (_heap.Count == 0)
                throw new InvalidOperationException("Queue is empty.");

            var root = _heap[0];
            var last = _heap[_heap.Count - 1];
            _heap.RemoveAt(_heap.Count - 1);

            if (_heap.Count > 0)
            {
                _heap[0] = last;
                SiftDown(0);
            }

            return root;
        }

        private void SiftUp(int index)
        {
            while (index > 0)
            {
                int parent = (index - 1) / 2;
                if (_heap[parent].Priority <= _heap[index].Priority)
                    break;

                (_heap[parent], _heap[index]) = (_heap[index], _heap[parent]);
                index = parent;
            }
        }

        private void SiftDown(int index)
        {
            while (true)
            {
                int left = index * 2 + 1;
                int right = index * 2 + 2;
                int smallest = index;

                if (left < _heap.Count && _heap[left].Priority < _heap[smallest].Priority)
                    smallest = left;

                if (right < _heap.Count && _heap[right].Priority < _heap[smallest].Priority)
                    smallest = right;

                if (smallest == index)
                    break;

                (_heap[smallest], _heap[index]) = (_heap[index], _heap[smallest]);
                index = smallest;
            }
        }
    }
}