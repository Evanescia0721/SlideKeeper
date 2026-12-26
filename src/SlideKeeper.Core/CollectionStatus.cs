using System;
using System.Collections.Generic;

namespace SlideKeeper.Core
{
    public sealed class CollectionRecord
    {
        public DateTime Time { get; internal set; }
        public string FileName { get; internal set; }
        public string Source { get; internal set; }
        public string Status { get; internal set; }
    }

    public sealed class CollectionSnapshot
    {
        public bool Paused { get; internal set; }
        public int Pending { get; internal set; }
        public int Waiting { get; internal set; }
        public List<CollectionRecord> Records { get; internal set; }
    }

    // Agent 与 Viewer 在合并版中共享同一份只驻留内存的状态。记录只保留文件名。
    public static class CollectionStatus
    {
        private const int Limit = 100;
        private static readonly object Sync = new object();
        private static readonly LinkedList<CollectionRecord> Recent = new LinkedList<CollectionRecord>();
        private static bool _paused;
        private static int _pending;
        private static int _waiting;

        public static void Update(bool paused, int pending, int waiting)
        {
            lock (Sync)
            {
                _paused = paused;
                _pending = pending;
                _waiting = waiting;
            }
        }

        public static void Record(string fileName, string source, string status)
        {
            lock (Sync)
            {
                Recent.AddFirst(new CollectionRecord
                {
                    Time = DateTime.Now,
                    FileName = System.IO.Path.GetFileName(fileName),
                    Source = source,
                    Status = status
                });
                if (Recent.Count > Limit) Recent.RemoveLast();
            }
        }

        public static CollectionSnapshot Snapshot()
        {
            lock (Sync)
            {
                return new CollectionSnapshot
                {
                    Paused = _paused, Pending = _pending, Waiting = _waiting,
                    Records = new List<CollectionRecord>(Recent)
                };
            }
        }
    }
}
