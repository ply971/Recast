using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace RealityForge.Core
{
    public enum LogCategory
    {
        App,
        AR,
        ML,
        World,
        Physics,
        Game,
        UI,
    }

    public enum LogSeverity
    {
        Trace,
        Info,
        Warning,
        Error,
    }

    public readonly struct LogEntry
    {
        public readonly long UtcTicks;
        public readonly LogCategory Category;
        public readonly LogSeverity Severity;
        public readonly string Message;

        public LogEntry(long utcTicks, LogCategory category, LogSeverity severity, string message)
        {
            UtcTicks = utcTicks;
            Category = category;
            Severity = severity;
            Message = message;
        }

        /// <summary>One structured line: ISO time, severity, category, message.</summary>
        public void AppendTo(StringBuilder sb)
        {
            sb.Append(new DateTime(UtcTicks, DateTimeKind.Utc).ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture));
            sb.Append(" [").Append(Severity.ToString().PadRight(7)).Append("] [").Append(Category.ToString().PadRight(7)).Append("] ");
            sb.Append(Message);
            sb.Append('\n');
        }
    }

    /// <summary>
    /// Fixed-size ring buffer of log entries. The oldest entries are overwritten when it is full, so memory
    /// stays bounded however long the session runs. Thread-safe.
    /// </summary>
    public sealed class LogRing
    {
        readonly LogEntry[] _items;
        readonly object _lock = new object();
        int _head;
        int _count;

        public int Capacity => _items.Length;

        public LogRing(int capacity)
        {
            if (capacity < 1) throw new ArgumentOutOfRangeException(nameof(capacity));
            _items = new LogEntry[capacity];
        }

        public int Count
        {
            get
            {
                lock (_lock) return _count;
            }
        }

        /// <summary>Total entries ever added, including overwritten ones.</summary>
        public long TotalAdded { get; private set; }

        public void Add(LogCategory category, LogSeverity severity, string message)
        {
            var entry = new LogEntry(DateTime.UtcNow.Ticks, category, severity, message ?? string.Empty);
            lock (_lock)
            {
                var index = (_head + _count) % _items.Length;
                if (_count == _items.Length)
                {
                    _items[_head] = entry;
                    _head = (_head + 1) % _items.Length;
                }
                else
                {
                    _items[index] = entry;
                    _count++;
                }

                TotalAdded++;
            }
        }

        public void Clear()
        {
            lock (_lock)
            {
                Array.Clear(_items, 0, _items.Length);
                _head = 0;
                _count = 0;
                TotalAdded = 0;
            }
        }

        /// <summary>Copies entries, oldest first, at or above the given severity into the list.</summary>
        public void Snapshot(List<LogEntry> into, LogSeverity minSeverity = LogSeverity.Trace)
        {
            lock (_lock)
            {
                for (var i = 0; i < _count; i++)
                {
                    var e = _items[(_head + i) % _items.Length];
                    if (e.Severity >= minSeverity) into.Add(e);
                }
            }
        }

        public string ToText(LogSeverity minSeverity = LogSeverity.Trace)
        {
            var sb = new StringBuilder(4096);
            lock (_lock)
            {
                for (var i = 0; i < _count; i++)
                {
                    var e = _items[(_head + i) % _items.Length];
                    if (e.Severity >= minSeverity) e.AppendTo(sb);
                }
            }

            return sb.ToString();
        }
    }
}
