using System.Collections;

namespace AccessibleTrader.Sdk.Models
{
    /// <summary>
    /// A high-performance, pseudo-immutable buffer for time series data.
    /// Provides O(1) indexed access and minimizes allocations during appends/replaces.
    /// Thread-safe for multiple readers since length (Count) is fixed per instance.
    /// </summary>
    public class TimeSeriesBuffer<T> : IReadOnlyList<T>
    {
        private readonly T[] _data;
        public int Count { get; }

        /// <summary>
        /// How many slots of <see cref="_data"/> have been written, shared by every buffer over
        /// the same array. <see cref="Append"/> writes in place only when it can claim the next
        /// slot here, which is what makes two appends to the SAME older buffer safe: the first
        /// claims slot <c>Count</c>, the second finds it taken and copies.
        /// </summary>
        private sealed class Written { public int Length; public Written(int length) => Length = length; }
        private readonly Written _written;

        private TimeSeriesBuffer(T[] data, int count) : this(data, count, new Written(count)) { }

        private TimeSeriesBuffer(T[] data, int count, Written written)
        {
            _data = data;
            Count = count;
            _written = written;
        }

        public TimeSeriesBuffer()
        {
            _data = new T[1024];
            Count = 0;
            _written = new Written(0);
        }

        public TimeSeriesBuffer(params T[] items) : this((IEnumerable<T>)items)
        {
        }

        public TimeSeriesBuffer(IEnumerable<T> items)
        {
            if (items is IReadOnlyList<T> list)
            {
                Count = list.Count;
                _data = new T[Math.Max(1024, Count * 2)];
                for (int i = 0; i < Count; i++) _data[i] = list[i];
            }
            else
            {
                var l = new List<T>(items);
                Count = l.Count;
                _data = new T[Math.Max(1024, Count * 2)];
                l.CopyTo(_data);
            }
            _written = new Written(Count);
        }

        public T this[int index]
        {
            get
            {
                if ((uint)index >= (uint)Count) throw new ArgumentOutOfRangeException(nameof(index));
                return _data[index];
            }
        }

        public ReadOnlySpan<T> AsSpan() => new ReadOnlySpan<T>(_data, 0, Count);
        public ReadOnlyMemory<T> AsMemory() => new ReadOnlyMemory<T>(_data, 0, Count);

        public IEnumerator<T> GetEnumerator()
        {
            for (int i = 0; i < Count; i++) yield return _data[i];
        }

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

        public static TimeSeriesBuffer<T> Empty { get; } = new TimeSeriesBuffer<T>(Array.Empty<T>(), 0);

        /// <summary>
        /// A buffer one element longer, leaving this one untouched.
        ///
        /// <para>The common case writes in place, into slot <c>Count</c> of the shared array, and
        /// returns a new wrapper; nothing is copied. That is safe only while slot <c>Count</c> is
        /// unused, so the slot is CLAIMED first. Appending twice to the same older buffer used to
        /// write both items into the same slot, and the second changed the first result under
        /// whoever held it (<c>older.Append(3)</c> then <c>older.Append(4)</c> left the first
        /// answer reading 1, 2, 4). Now the second append finds the slot taken and copies.</para>
        /// </summary>
        public TimeSeriesBuffer<T> Append(T item)
        {
            if (Count < _data.Length
                && Interlocked.CompareExchange(ref _written.Length, Count + 1, Count) == Count)
            {
                _data[Count] = item;
                return new TimeSeriesBuffer<T>(_data, Count + 1, _written);
            }

            // Full, or the next slot already belongs to another buffer. Math.Max guards the
            // Empty singleton: its backing array is zero-length, and 0 * 2 == 0 made the first
            // Append overflow.
            var newArray = new T[Count < _data.Length ? _data.Length : Math.Max(1024, _data.Length * 2)];
            Array.Copy(_data, newArray, Count);
            newArray[Count] = item;
            return new TimeSeriesBuffer<T>(newArray, Count + 1);
        }

        /// <summary>
        /// A buffer whose last element is <paramref name="item"/>, leaving this one untouched.
        ///
        /// <para><b>This COPIES, and it has to.</b> It used to do
        /// <c>_data[Count - 1] = item;</c> — writing into the SHARED backing array and
        /// returning a new wrapper over it. Every reader holding any previously returned
        /// buffer saw that write, and <c>Ohlcv</c> is a 48-byte <c>readonly record struct</c>,
        /// so the write is not atomic: a reader on the render, sonification or paper-fill
        /// thread doing <c>state.Data[^1]</c> during a live <c>ReplaceLast</c> could read a bar
        /// with the NEW close and the OLD high.</para>
        ///
        /// <para>That mattered because <c>ChartFeed</c>'s locking scheme rests on a comment
        /// asserting this type is immutable, and readers deliberately do not take
        /// <c>_cacheLock</c> on the strength of it. The assertion is true now.</para>
        ///
        /// <para><c>Append</c> still writes in place on the common path: its write targets index
        /// <c>Count</c>, one past the end of this buffer, and it claims that slot first so a
        /// second append to the same buffer copies instead of overwriting the first.</para>
        ///
        /// <para>The cost here is one array copy per intra-bar tick. At the 5000-bar cache
        /// ceiling that is ~240 KB; a torn OHLC bar reaching the fill engine is worse.</para>
        /// </summary>
        public TimeSeriesBuffer<T> ReplaceLast(T item)
        {
            if (Count == 0) return Append(item);

            var copy = new T[_data.Length];
            Array.Copy(_data, copy, Count);
            copy[Count - 1] = item;
            return new TimeSeriesBuffer<T>(copy, Count);
        }

        public TimeSeriesBuffer<T> PrependRange(IReadOnlyList<T> items)
        {
            int extra = items.Count;
            if (extra == 0) return this;
            
            var newArray = new T[Math.Max(_data.Length, (Count + extra) * 2)];
            for (int i = 0; i < extra; i++) newArray[i] = items[i];
            if (Count > 0) Array.Copy(_data, 0, newArray, extra, Count);
            
            return new TimeSeriesBuffer<T>(newArray, Count + extra);
        }

        public TimeSeriesBuffer<T> RemoveFirst()
        {
            if (Count == 0) return this;
            var newArray = new T[_data.Length];
            Array.Copy(_data, 1, newArray, 0, Count - 1);
            return new TimeSeriesBuffer<T>(newArray, Count - 1);
        }

        public TimeSeriesBuffer<T> RemoveLast()
        {
            if (Count == 0) return this;
            var newArray = new T[_data.Length];
            Array.Copy(_data, 0, newArray, 0, Count - 1);
            return new TimeSeriesBuffer<T>(newArray, Count - 1);
        }
    }
}