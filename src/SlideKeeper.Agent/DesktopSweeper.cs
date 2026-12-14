// 定时巡检用户桌面与公共桌面顶层课件文件，满足延时或每日收口条件时入队移动
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading;
using SlideKeeper.Core.Models;

namespace SlideKeeper.Agent
{
    public sealed class DesktopSweeper : IDisposable
    {
        public const string DesktopSweepBalloonTitle = "SlideKeeper 课件管家";
        public const string DesktopSweepBalloonMessage = "桌面上的课件已自动收进课件库";

        private static readonly TimeSpan InitialDelay = TimeSpan.FromMinutes(2);
        private static readonly TimeSpan SweepInterval = TimeSpan.FromMinutes(30);
        private static readonly TimeSpan DefaultSweepTime = new TimeSpan(17, 30, 0);
        private static readonly TimeSpan DailyIdleGrace = TimeSpan.FromMinutes(30);

        private readonly AppConfig _config;
        private readonly Func<string, bool> _enqueueMoveFunc;
        private readonly Func<DateTime> _nowProvider;
        private readonly IEnumerable<string> _directoriesOverride;
        private readonly Action _onAutoSweptByRule;

        private Timer _timer;
        private int _isSweeping;
        private bool _disposed;

        public DesktopSweeper(AppConfig config, Func<string, bool> enqueueMoveFunc)
            : this(config, enqueueMoveFunc, null, null, null)
        {
        }

        public DesktopSweeper(AppConfig config, Func<string, bool> enqueueMoveFunc, Action onAutoSweptByRule)
            : this(config, enqueueMoveFunc, null, null, onAutoSweptByRule)
        {
        }

        internal DesktopSweeper(
            AppConfig config,
            Func<string, bool> enqueueMoveFunc,
            Func<DateTime> nowProvider,
            IEnumerable<string> directoriesOverride)
            : this(config, enqueueMoveFunc, nowProvider, directoriesOverride, null)
        {
        }

        internal DesktopSweeper(
            AppConfig config,
            Func<string, bool> enqueueMoveFunc,
            Func<DateTime> nowProvider,
            IEnumerable<string> directoriesOverride,
            Action onAutoSweptByRule)
        {
            _config = config ?? new AppConfig();
            _enqueueMoveFunc = enqueueMoveFunc ?? (_ => false);
            _nowProvider = nowProvider ?? (() => DateTime.Now);
            _directoriesOverride = directoriesOverride;
            _onAutoSweptByRule = onAutoSweptByRule;
        }

        public static bool IsOverdueByDelayHours(DateTime lastWrite, DateTime now, int delayHours)
        {
            if (lastWrite > now || delayHours < 0)
            {
                return false;
            }

            return (now - lastWrite) > TimeSpan.FromHours(delayHours);
        }

        public static bool IsDailyCloseoutDue(DateTime lastWrite, DateTime now, TimeSpan sweepTime)
        {
            if (lastWrite > now)
            {
                return false;
            }

            return now.TimeOfDay >= sweepTime && (now - lastWrite) > DailyIdleGrace;
        }

        public static bool ShouldSweep(DateTime lastWrite, DateTime now, int delayHours, TimeSpan sweepTime)
        {
            return IsOverdueByDelayHours(lastWrite, now, delayHours)
                || IsDailyCloseoutDue(lastWrite, now, sweepTime);
        }

        internal static TimeSpan ParseSweepTime(string sweepTimeText)
        {
            if (string.IsNullOrWhiteSpace(sweepTimeText))
            {
                return DefaultSweepTime;
            }

            string trimmed = sweepTimeText.Trim();
            string[] formats = new[] { @"hh\:mm", @"h\:mm" };
            TimeSpan parsed;
            if (TimeSpan.TryParseExact(trimmed, formats, CultureInfo.InvariantCulture, out parsed)
                && parsed >= TimeSpan.Zero
                && parsed < TimeSpan.FromDays(1))
            {
                return parsed;
            }

            return DefaultSweepTime;
        }

        public void Start()
        {
            if (_disposed || _timer != null)
            {
                return;
            }

            _timer = new Timer(OnTimerTick, null, InitialDelay, SweepInterval);
            AgentLog.Info("DesktopSweeper 启动完成，2 分钟后首次巡检，之后每 30 分钟一次");
        }

        public int SweepScheduled()
        {
            return SweepInternal(false);
        }

        public int SweepNow()
        {
            return SweepInternal(true);
        }

        private void OnTimerTick(object state)
        {
            SweepScheduled();
        }

        private int SweepInternal(bool ignoreDelayRules)
        {
            if (_disposed)
            {
                return 0;
            }

            if (Interlocked.CompareExchange(ref _isSweeping, 1, 0) != 0)
            {
                return 0;
            }

            int enqueued = 0;
            try
            {
                List<string> dirs = ResolveTargetDirectories();
                DateTime now = _nowProvider();
                TimeSpan sweepTime = ParseSweepTime(_config.DesktopDailySweepTime);
                int delayHours = _config.DesktopDelayHours;

                for (int i = 0; i < dirs.Count; i++)
                {
                    if (_disposed)
                    {
                        break;
                    }

                    enqueued += SweepDirectoryTopLevel(dirs[i], now, delayHours, sweepTime, ignoreDelayRules);
                }

                if (ignoreDelayRules || enqueued > 0)
                {
                    AgentLog.Info("DesktopSweeper 巡检完成 (手动=" + ignoreDelayRules + "), 新入队文件数: " + enqueued);
                }

                if (!ignoreDelayRules && enqueued > 0 && _onAutoSweptByRule != null)
                {
                    try
                    {
                        _onAutoSweptByRule();
                    }
                    catch (Exception cbEx)
                    {
                        AgentLog.Warn("DesktopSweeper 首次自动收走提示回调异常: " + cbEx.Message);
                    }
                }
            }
            catch (Exception ex)
            {
                AgentLog.Error("DesktopSweeper 巡检异常", ex);
            }
            finally
            {
                Interlocked.Exchange(ref _isSweeping, 0);
            }

            return enqueued;
        }

        private int SweepDirectoryTopLevel(
            string dirPath,
            DateTime now,
            int delayHours,
            TimeSpan sweepTime,
            bool ignoreDelayRules)
        {
            int count = 0;
            try
            {
                if (string.IsNullOrWhiteSpace(dirPath) || !Directory.Exists(dirPath))
                {
                    return 0;
                }

                foreach (string filePath in Directory.EnumerateFiles(dirPath, "*", SearchOption.TopDirectoryOnly))
                {
                    if (_disposed)
                    {
                        break;
                    }

                    if (!FileFilterHelper.IsCandidateFileName(filePath, _config))
                    {
                        continue;
                    }

                    try
                    {
                        var info = new FileInfo(filePath);
                        if (!info.Exists)
                        {
                            continue;
                        }

                        if (!ignoreDelayRules && !ShouldSweep(info.LastWriteTime, now, delayHours, sweepTime))
                        {
                            continue;
                        }

                        if (_enqueueMoveFunc(filePath))
                        {
                            count++;
                        }
                    }
                    catch
                    {
                        // 单文件访问异常跳过，由下轮巡检继续处理
                    }
                }
            }
            catch (Exception ex)
            {
                AgentLog.Warn("DesktopSweeper 扫描桌面目录失败 (" + dirPath + "): " + ex.Message);
            }

            return count;
        }

        private List<string> ResolveTargetDirectories()
        {
            var results = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            if (_directoriesOverride != null)
            {
                foreach (string dir in _directoriesOverride)
                {
                    TryAddDirectory(results, seen, dir);
                }

                return results;
            }

            TryAddDirectory(results, seen, SafeGetSpecialFolder(Environment.SpecialFolder.Desktop));
            TryAddDirectory(results, seen, SafeGetSpecialFolder(Environment.SpecialFolder.CommonDesktopDirectory));
            return results;
        }

        private static string SafeGetSpecialFolder(Environment.SpecialFolder folder)
        {
            try
            {
                return Environment.GetFolderPath(folder);
            }
            catch
            {
                return string.Empty;
            }
        }

        private static void TryAddDirectory(List<string> results, HashSet<string> seen, string rawPath)
        {
            if (string.IsNullOrWhiteSpace(rawPath))
            {
                return;
            }

            try
            {
                string fullPath = Path.GetFullPath(rawPath.Trim()).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                if (!string.IsNullOrWhiteSpace(fullPath) && Directory.Exists(fullPath) && seen.Add(fullPath))
                {
                    results.Add(fullPath);
                }
            }
            catch
            {
                // 无效桌面路径忽略
            }
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            if (_timer != null)
            {
                try
                {
                    _timer.Dispose();
                }
                catch
                {
                    // 忽略释放异常
                }

                _timer = null;
            }
        }
    }
}
