using System;
using System.Collections.Concurrent;
using System.IO;
using System.Linq;
using System.Threading;
using SlideKeeper.Core.Models;

namespace SlideKeeper.Agent.Tests
{
    internal static class DownloadWatcherTests
    {
        public static void RunAll()
        {
            string temp = Path.Combine(Path.GetTempPath(), "SlideKeeperDownloads_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(temp);
            try
            {
                TestGuards(temp);
                TestRealtimeAndPause(temp);
                TestCatchupAndRemount(temp);
            }
            finally
            {
                Directory.Delete(temp, true);
            }
        }

        private static void TestGuards(string temp)
        {
            string downloads = Path.Combine(temp, "GuardDownloads");
            string library = Path.Combine(downloads, "Library");
            Directory.CreateDirectory(library);
            var config = new AppConfig { LibraryRoot = library };

            TestAssert.True(DownloadFolderWatcher.IsSafeDownloadRoot(downloads, config),
                "下载监听允许独立安全目录");
            TestAssert.False(DownloadFolderWatcher.IsSafeDownloadRoot(library, config),
                "下载监听拒绝课件库目录");
            TestAssert.False(DownloadFolderWatcher.IsSafeDownloadRoot(AppDomain.CurrentDomain.BaseDirectory, config),
                "下载监听拒绝程序目录");
            TestAssert.False(DownloadFolderWatcher.IsSafeDownloadRoot(Path.GetPathRoot(temp), config),
                "下载监听拒绝整盘根目录");

            string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            if (!string.IsNullOrWhiteSpace(desktop))
            {
                TestAssert.False(DownloadFolderWatcher.IsSafeDownloadRoot(desktop, config),
                    "下载监听拒绝桌面重定向");
            }

            string file = Path.Combine(downloads, "未分类文件.pdf");
            File.WriteAllText(file, "test");
            TestAssert.False(DownloadFolderWatcher.IsPartialDownload(file, true),
                "下载监听允许完整且未分类命名的白名单文件");
            string[] suffixes = { ".crdownload", ".part", ".download", ".tmp", ".random.part" };
            foreach (string suffix in suffixes)
            {
                string companion = file + suffix;
                File.WriteAllText(companion, "incomplete");
                TestAssert.True(DownloadFolderWatcher.IsPartialDownload(companion),
                    "下载监听识别临时文件后缀 " + suffix);
                TestAssert.True(DownloadFolderWatcher.IsPartialDownload(file, true),
                    "同名临时伴随文件存在时拦截最终名称 " + suffix);
                File.Delete(companion);
            }

            TestAssert.False(DownloadFolderWatcher.IsPartialDownload(file, true),
                "临时伴随文件消失后允许完整文件");

            DateTime now = DateTime.UtcNow;
            DateTime old = now.AddMinutes(-5);
            TestAssert.False(DownloadFolderWatcher.IsRecentDownload(old, old, now),
                "轻量补扫忽略既有旧文件");
            TestAssert.True(DownloadFolderWatcher.IsRecentDownload(old, now, now),
                "轻量补扫认最近更新的文件");
            TestAssert.True(DownloadFolderWatcher.IsRecentDownload(now, old, now),
                "轻量补扫认新文件保留旧修改时间");
        }

        private static void TestRealtimeAndPause(string temp)
        {
            string downloads = Path.Combine(temp, "RealtimeDownloads");
            Directory.CreateDirectory(downloads);
            string library = Path.Combine(downloads, "Library");
            Directory.CreateDirectory(library);
            var config = new AppConfig { LibraryRoot = library };
            string oldFile = Path.Combine(downloads, "old.pdf");
            File.WriteAllText(oldFile, "old");
            File.SetCreationTimeUtc(oldFile, DateTime.UtcNow.AddDays(-2));
            File.SetLastWriteTimeUtc(oldFile, DateTime.UtcNow.AddDays(-2));

            var received = new ConcurrentQueue<string>();
            int paused = 0;
            using (var watcher = new DownloadFolderWatcher(
                config, path => { received.Enqueue(path); return true; },
                () => Volatile.Read(ref paused) != 0, new[] { downloads }))
            {
                watcher.Start();

                string chromePartial = Path.Combine(downloads, "课件.pptx.crdownload");
                string chromeFinal = Path.Combine(downloads, "课件.pptx");
                File.WriteAllText(chromePartial, "unfinished");
                Thread.Sleep(1200);
                TestAssert.False(received.Contains(chromePartial), "Chrome 未下载完成时不入队");

                File.Move(chromePartial, chromeFinal);
                TestAssert.True(WaitFor(() => received.Contains(chromeFinal), 10000),
                    "Chrome 下载重命名完成后实时入队");
                Thread.Sleep(1200);
                TestAssert.Equal(1, received.Count(path => path == chromeFinal),
                    "Created/Renamed/Changed 防抖合并为单次入队");

                string firefoxFinal = Path.Combine(downloads, "普通文件.pdf");
                string firefoxPartial = firefoxFinal + ".token.part";
                File.WriteAllText(firefoxPartial, "remaining");
                File.WriteAllText(firefoxFinal, "placeholder");
                Thread.Sleep(1500);
                TestAssert.False(received.Contains(firefoxFinal),
                    "Firefox 同名伴随文件未完成时不入队");
                File.Delete(firefoxPartial);
                TestAssert.True(WaitFor(() => received.Contains(firefoxFinal), 10000),
                    "Firefox 伴随文件消失后实时入队");

                string libraryFile = Path.Combine(library, "LibraryFile.pdf");
                File.WriteAllText(libraryFile, "already in library");
                string ignored = Path.Combine(downloads, "not-a-slide.exe");
                File.WriteAllText(ignored, "ignored");
                string deepDir = downloads;
                for (int i = 0; i <= UserFolderSweeper.MaxDepth; i++)
                {
                    deepDir = Path.Combine(deepDir, "Level" + i);
                }

                Directory.CreateDirectory(deepDir);
                string deepFile = Path.Combine(deepDir, "DeepFile.pdf");
                File.WriteAllText(deepFile, "deep");

                Interlocked.Exchange(ref paused, 1);
                string pausedFile = Path.Combine(downloads, "paused.pdf");
                File.WriteAllText(pausedFile, "paused");
                Thread.Sleep(1500);
                TestAssert.False(received.Contains(pausedFile), "暂停期间下载文件不入队");
                Interlocked.Exchange(ref paused, 0);
                watcher.RequestCatchup();
                TestAssert.True(WaitFor(() => received.Contains(pausedFile), 10000),
                    "恢复后补处理暂停期间下载");

                TestAssert.False(received.Contains(libraryFile), "下载监听排除库内文件");
                TestAssert.False(received.Contains(ignored), "下载监听排除非白名单扩展名");
                TestAssert.False(received.Contains(deepFile), "下载监听遵守目录深度限制");
                TestAssert.False(received.Contains(oldFile), "下载监听不抢占既有下载文件");
            }

            string afterDispose = Path.Combine(downloads, "disposed.pdf");
            File.WriteAllText(afterDispose, "disposed");
            Thread.Sleep(1200);
            TestAssert.False(received.Contains(afterDispose), "停止下载监听后不再入队");
        }

        private static void TestCatchupAndRemount(string temp)
        {
            string lateDownloads = Path.Combine(temp, "LateDownloads");
            var config = new AppConfig { LibraryRoot = Path.Combine(temp, "OtherLibrary") };
            var urgent = new ConcurrentQueue<string>();
            var catchup = new ConcurrentQueue<string>();

            using (var watcher = new DownloadFolderWatcher(
                config, path => { urgent.Enqueue(path); return true; },
                () => false, new[] { lateDownloads },
                path => { catchup.Enqueue(path); return true; }))
            {
                watcher.Start();
                Thread.Sleep(500);
                Directory.CreateDirectory(lateDownloads);
                string missed = Path.Combine(lateDownloads, "missed.pptx");
                File.WriteAllText(missed, "missed while folder unavailable");
                watcher.RequestCatchup();
                TestAssert.True(WaitFor(() => catchup.Contains(missed), 10000),
                    "下载目录重新可用后轻量补扫发现遗漏文件");

                string direct = Path.Combine(lateDownloads, "new.pptx");
                File.WriteAllText(direct, "real-time after remount");
                TestAssert.True(WaitFor(() => urgent.Contains(direct), 10000),
                    "补扫时重新挂载下载目录监听，新下载走高优先级");
            }
        }

        private static bool WaitFor(Func<bool> predicate, int timeoutMs)
        {
            DateTime until = DateTime.UtcNow.AddMilliseconds(timeoutMs);
            do
            {
                if (predicate())
                {
                    return true;
                }

                Thread.Sleep(50);
            }
            while (DateTime.UtcNow < until);

            return predicate();
        }
    }
}
