using System;
using System.Collections.Generic;
using System.IO;
using SlideKeeper.Core;
using SlideKeeper.Core.Models;

namespace SlideKeeper.Agent.Tests
{
    internal static class ChatProtectionTests
    {
        public static void RunAll()
        {
            TestPathProtection();
            TestLegacyPreviewProtection();
            TestWatcherRefreshDiscoversNewAccounts();
        }

        private static void TestPathProtection()
        {
            var config = new AppConfig
            {
                WatchPaths = new List<WatchPathEntry>
                {
                    new WatchPathEntry { Path = @"D:\Custom\ChatInbox\", IncludeSubdirectories = false },
                    new WatchPathEntry { Path = "auto" }
                },
                QqWatchPaths = new List<string> { @"E:\OldChat" }
            };

            string[] protectedPaths =
            {
                @"D:\Tencent Files\123\FileRecv\数学.pptx",
                @"D:/NT_QQ/nt_data/File/Recv/数学.pptx",
                @"D:\custom\123456\FileRecv\数学.pptx",
                @"D:\WECHAT FILES\wx123\FileStorage\File\数学.pptx",
                @"D:\xwechat_files\wx123\msg\file\数学.pptx",
                @"C:\Users\user\AppData\Roaming\Tencent\QQ\数学.pptx",
                @"C:\Users\user\AppData\Roaming\Tencent\WeChat\数学.pptx",
                @"d:/CUSTOM/chatinbox/month/数学.pptx",
                @"e:\oldchat\数学.pptx"
            };
            foreach (string path in protectedPaths)
            {
                TestAssert.True(ChatSourceGuard.IsProtected(path, config), "聊天源文件保护：" + path);
            }

            string[] ordinaryPaths =
            {
                @"D:\Tencent Files Backup\数学.pptx",
                @"D:\WeChat Files Backup\数学.pptx",
                @"D:\Other\Recv\数学.pptx",
                @"D:\nt_qq_history\数学.pptx",
                @"D:\QQ\数学.pptx",
                @"D:\WeChat\数学.pptx",
                @"D:\Custom\ChatInboxBackup\数学.pptx",
                @"E:\OldChat2\数学.pptx",
                @"D:\Other\FileRecv\数学.pptx"
            };
            foreach (string path in ordinaryPaths)
            {
                TestAssert.False(ChatSourceGuard.IsProtected(path, config), "普通文件路径不误伤：" + path);
            }

            TestAssert.True(ChatSourceGuard.IsProtectedDirectory(@"D:\123456\FileRecv", config), "目录保护匹配末尾 FileRecv 段");
            TestAssert.True(ChatSourceGuard.IsProtectedDirectory(@"D:\Custom\ChatInbox", config), "配置路径根目录受到保护");
            TestAssert.False(ChatSourceGuard.IsProtected(null, config), "无效空路径安全返回");
            TestAssert.True(ChatSourceGuard.IsProtected(@"D:\WeChat Files\数学.pptx", null), "配置缺失仍保护标准聊天目录");
        }

        private static void TestLegacyPreviewProtection()
        {
            string root = CreateTempDirectory();
            try
            {
                string library = Path.Combine(root, "Library");
                string markerSource = Path.Combine(root, "WeChat Files", "数学原件.pptx");
                string customRoot = Path.Combine(root, "CustomReceive");
                string duplicateSource = Path.Combine(customRoot, "数学重复.pptx");
                string libraryDuplicate = Path.Combine(library, "数学", "2026-12", "数学重复.pptx");
                string ordinarySource = Path.Combine(root, "Ordinary", "英语课件.pptx");
                WriteFile(markerSource, new byte[] { 1, 2, 3 });
                WriteFile(duplicateSource, new byte[] { 4, 5, 6 });
                WriteFile(libraryDuplicate, new byte[] { 4, 5, 6 });
                WriteFile(ordinarySource, new byte[] { 7, 8, 9, 10 });

                DateTime now = DateTime.Now;
                var config = new AppConfig
                {
                    LibraryRoot = library,
                    QqWatchPaths = new List<string> { customRoot }
                };
                LibraryIndexManager.UpsertFile(library, libraryDuplicate, "数学", 3, now, now, false);

                var items = new List<DriveSweepPreviewEntry>
                {
                    new DriveSweepPreviewEntry { SourcePath = markerSource, Subject = "数学", SizeBytes = 3 },
                    new DriveSweepPreviewEntry { SourcePath = duplicateSource, Subject = "数学", SizeBytes = 3 },
                    new DriveSweepPreviewEntry { SourcePath = ordinarySource, Subject = "英语", SizeBytes = 4 }
                };
                TestAssert.True(DriveSweepPreviewManager.SavePreview(library, items, now), "写入含聊天原件的旧预览");
                DriveSweepConfirmResult result = DriveSweepPreviewManager.ExecuteConfirmedPreview(library, config, null, now);

                TestAssert.True(result.Completed, "旧预览确认完成");
                TestAssert.Equal(2, result.SkippedProtectedCount, "旧预览跳过聊天来源两项");
                TestAssert.Equal(1, result.MovedCount, "普通来源仍正常归档");
                TestAssert.Equal(0, result.DeduplicatedCount, "聊天原件重复也不进入回收区");
                TestAssert.True(File.Exists(markerSource), "标准微信目录原件保留");
                TestAssert.True(File.Exists(duplicateSource), "自定义聊天重复原件保留");
                TestAssert.True(File.Exists(libraryDuplicate), "库内已有文件保留");
                TestAssert.False(File.Exists(ordinarySource), "普通来源完成搬运");
                TestAssert.True(result.SummaryMessage.Contains("聊天原件保护跳过 2"), "确认摘要列出保护跳过数量");
            }
            finally
            {
                Directory.Delete(root, true);
            }
        }

        private static void TestWatcherRefreshDiscoversNewAccounts()
        {
            string root = CreateTempDirectory();
            try
            {
                string docs = Path.Combine(root, "Documents");
                Directory.CreateDirectory(docs);
                var config = new AppConfig
                {
                    LibraryRoot = Path.Combine(root, "Library"),
                    WatchPaths = new List<WatchPathEntry> { new WatchPathEntry { Path = "auto" } }
                };
                DateTime now = DateTime.Now;
                var copied = new List<string>();

                using (var watcher = new QqFolderWatcher(config, path => { copied.Add(path); return true; },
                    docs, () => now, true, Path.Combine(root, "missing_wx.ini"), Path.Combine(root, "missing_qq.ini"),
                    new string[0]))
                {
                    watcher.Start();
                    TestAssert.Equal(0, watcher.ActiveWatcherCount, "首次启动尚无账号目录");

                    string qqFile = Path.Combine(docs, "Tencent Files", "12345", "FileRecv", "数学.pptx");
                    string wxFile = Path.Combine(docs, "xwechat_files", "wx_new", "msg", "file", "英语.pptx");
                    WriteFile(qqFile, new byte[] { 1 });
                    WriteFile(wxFile, new byte[] { 2 });

                    watcher.RefreshTargets();
                    TestAssert.Equal(2, watcher.ActiveWatcherCount, "刷新发现新 QQ 及微信账号的监听目录");
                    TestAssert.Equal(2, copied.Count, "新增监听对最近聊天文件执行轻量补扫");
                    TestAssert.True(copied.Contains(qqFile) && copied.Contains(wxFile), "新增两账号接收的课件均入队");

                    watcher.RefreshTargets();
                    TestAssert.Equal(2, watcher.ActiveWatcherCount, "重复刷新不重复创建监听");
                    TestAssert.Equal(2, copied.Count, "存量监听不重复补扫");
                }
            }
            finally
            {
                Directory.Delete(root, true);
            }
        }

        private static string CreateTempDirectory()
        {
            string root = Path.Combine(Path.GetTempPath(), "slidekeeper_chat_protect_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            return root;
        }

        private static void WriteFile(string path, byte[] contents)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllBytes(path, contents);
        }
    }
}
