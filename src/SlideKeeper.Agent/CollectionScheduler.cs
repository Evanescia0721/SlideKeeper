using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Threading;

namespace SlideKeeper.Agent
{
    [Flags]
    internal enum ScanScope
    {
        None = 0, Desktop = 1, Chat = 2, Documents = 4, Drop = 8, Drives = 16,
        User = Desktop | Chat | Documents | Drop
    }

    // 单线程执行所有递归巡检。文件事件和新下载任务不经过此调度器。
    internal sealed class CollectionScheduler : IDisposable
    {
        private readonly object _sync = new object();
        private readonly Func<bool> _paused;
        private readonly Func<bool> _driveEnabled;
        private readonly Func<ScanScope, Func<bool>, bool> _scan;
        private readonly string _stamp;
        private readonly Thread _worker;
        private ScanScope _requested;
        private volatile bool _stopping;
        private DateTime _desktop, _chat, _documents, _driveDay;

        internal CollectionScheduler(string configDir, Func<bool> paused, Func<bool> driveEnabled,
            Func<ScanScope, Func<bool>, bool> scan)
        {
            _stamp = Path.Combine(configDir, "last-drive-scan.txt");
            _paused = paused;
            _driveEnabled = driveEnabled;
            _scan = scan;
            _worker = new Thread(Run) { IsBackground = true, Priority = ThreadPriority.Lowest, Name = "SlideKeeper.Collection" };
        }

        internal void Start() { _worker.Start(); }

        internal bool Request(ScanScope scope)
        {
            lock (_sync)
            {
                if (_stopping) return false;
                _requested |= scope;
                Monitor.Pulse(_sync);
                return true;
            }
        }

        internal ScanScope Due(DateTime now)
        {
            ScanScope result = ScanScope.None;
            if (now >= _desktop) result |= ScanScope.Desktop;
            if (now >= _chat) result |= ScanScope.Chat | ScanScope.Drop;
            if (now >= _documents) result |= ScanScope.Documents;
            if (_driveEnabled() && now.Date > _driveDay) result |= ScanScope.Drives;
            return result;
        }

        internal void Completed(ScanScope scope, DateTime now)
        {
            if ((scope & ScanScope.Desktop) != 0) _desktop = now.AddMinutes(10);
            if ((scope & ScanScope.Chat) != 0) _chat = now.AddMinutes(15);
            if ((scope & ScanScope.Documents) != 0) _documents = now.AddMinutes(30);
            if ((scope & ScanScope.Drives) != 0)
            {
                _driveDay = now.Date;
                try { File.WriteAllText(_stamp, now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)); }
                catch (Exception ex) { AgentLog.Warn("记录巡检日期失败: " + ex.Message); }
            }
        }

        internal void LoadStamp()
        {
            try
            {
                if (File.Exists(_stamp))
                    DateTime.TryParseExact(File.ReadAllText(_stamp), "yyyy-MM-dd", CultureInfo.InvariantCulture,
                        DateTimeStyles.None, out _driveDay);
            }
            catch (Exception ex) { AgentLog.Warn("读取巡检日期失败: " + ex.Message); }
        }

        private void Run()
        {
            using (var load = new ClassroomLoad())
            {
                LoadStamp();
                load.ShouldDefer(false);
                int waitMs = 3000;
                while (!_stopping)
                {
                    lock (_sync)
                    {
                        if (!_stopping && _requested == ScanScope.None) Monitor.Wait(_sync, waitMs);
                    }
                    if (_stopping) break;
                    waitMs = 30000;
                    try
                    {
                        if (_paused() || load.ShouldDefer(false))
                        {
                            WaitForRecovery();
                            continue;
                        }
                        ScanScope work;
                        lock (_sync)
                        {
                            work = _requested | Due(DateTime.Now);
                            _requested = ScanScope.None;
                        }
                        ScanScope folders = work & ScanScope.User;
                        if (folders != ScanScope.None && !Execute(folders, load))
                        {
                            Request(folders);
                            WaitForRecovery();
                            continue;
                        }
                        if ((work & ScanScope.Drives) != 0 && _driveEnabled() && !load.ShouldDefer(true))
                            Execute(ScanScope.Drives, load);
                    }
                    catch (Exception ex) { AgentLog.Error("后台巡检失败，稍后重试", ex); }
                }
            }
        }

        private void WaitForRecovery()
        {
            lock (_sync)
                if (!_stopping) Monitor.Wait(_sync, 15000);
        }

        private bool Execute(ScanScope scope, ClassroomLoad load)
        {
            int visits = 0;
            bool interrupted = false;
            Stopwatch elapsed = Stopwatch.StartNew();
            Func<bool> stop = () =>
            {
                if (interrupted || _stopping || _paused()) return interrupted = true;
                if (++visits % 64 == 0) Thread.Sleep(20);
                if (elapsed.ElapsedMilliseconds >= 500)
                {
                    elapsed.Restart();
                    interrupted = load.ShouldDefer(scope == ScanScope.Drives);
                }
                return interrupted;
            };
            if (stop() || !_scan(scope, stop) || interrupted || _stopping) return false;
            Completed(scope, DateTime.Now);
            return true;
        }

        public void Dispose()
        {
            lock (_sync)
            {
                _stopping = true;
                Monitor.PulseAll(_sync);
            }
            if (_worker.IsAlive && Thread.CurrentThread != _worker) _worker.Join(1500);
        }
    }
}
