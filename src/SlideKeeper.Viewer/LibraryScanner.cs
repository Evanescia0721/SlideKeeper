// 只读扫描课件库中 学科\yyyy-MM 两层目录的白名单文件并按修改时间倒序排列
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using SlideKeeper.Core;
using SlideKeeper.Core.Models;

namespace SlideKeeper.Viewer
{
    /// <summary>
    /// 只读扫描课件库目录树（学科\{yyyy-MM}\文件），构建供展示和筛选的课件列表。
    /// </summary>
    public static class LibraryScanner
    {
        private const string ConfigFolderName = "_Config";

        public static List<SlideItem> LoadFromIndexOrScan(
            string libraryRoot,
            AppConfig appConfig,
            RulesConfig rulesConfig,
            out bool usedIndexCache)
        {
            List<SlideItem> cached = LibraryIndexManager.TryLoadSlideItems(libraryRoot, appConfig);
            if (cached != null)
            {
                usedIndexCache = true;
                return cached;
            }

            usedIndexCache = false;
            List<SlideItem> diskItems = Scan(libraryRoot, appConfig, rulesConfig);
            bool unused;
            return LibraryIndexManager.ReconcileAndSave(libraryRoot, diskItems, out unused);
        }

        public static List<SlideItem> ReconcileIndex(
            string libraryRoot,
            AppConfig appConfig,
            RulesConfig rulesConfig,
            out bool indexUpdated)
        {
            List<SlideItem> diskItems = Scan(libraryRoot, appConfig, rulesConfig);
            return LibraryIndexManager.ReconcileAndSave(libraryRoot, diskItems, out indexUpdated);
        }

        public static List<SlideItem> Scan(string libraryRoot, AppConfig appConfig, RulesConfig rulesConfig)
        {
            var items = new List<SlideItem>();
            if (string.IsNullOrWhiteSpace(libraryRoot))
            {
                return items;
            }

            try
            {
                if (!Directory.Exists(libraryRoot))
                {
                    return items;
                }
            }
            catch
            {
                return items;
            }

            AppConfig effectiveConfig = appConfig ?? new AppConfig();
            RulesConfig effectiveRules = rulesConfig ?? new RulesConfig();
            var classifier = new ClassifierEngine(effectiveRules, null);

            IEnumerable<string> subjectDirs;
            try
            {
                subjectDirs = Directory.EnumerateDirectories(libraryRoot, "*", SearchOption.TopDirectoryOnly);
            }
            catch
            {
                return items;
            }

            foreach (string subjectDir in subjectDirs)
            {
                string subjectName = Path.GetFileName(subjectDir);
                if (ShouldSkipSubjectDirectory(subjectName))
                {
                    continue;
                }

                ScanSubjectDirectory(subjectDir, subjectName, effectiveConfig, classifier, items);
            }

            items.Sort(LibraryIndexManager.CompareSlideItemsDesc);
            return items;
        }

        internal static bool IsValidMonthDirectoryName(string folderName)
        {
            if (string.IsNullOrEmpty(folderName) || folderName.Length != 7 || folderName[4] != '-')
            {
                return false;
            }

            DateTime parsed;
            return DateTime.TryParseExact(
                folderName,
                "yyyy-MM",
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out parsed);
        }

        internal static bool IsWhitelistedSlideFile(string fileName, AppConfig config)
        {
            return LibraryIndexManager.IsWhitelistedSlideFile(fileName, config);
        }

        private static bool ShouldSkipSubjectDirectory(string dirName)
        {
            if (string.IsNullOrWhiteSpace(dirName))
            {
                return true;
            }

            if (string.Equals(dirName, ConfigFolderName, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            if (dirName.StartsWith(".", StringComparison.Ordinal)
                || dirName.StartsWith("$", StringComparison.Ordinal)
                || string.Equals(dirName, "System Volume Information", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            return false;
        }

        private static void ScanSubjectDirectory(
            string subjectDir,
            string subjectName,
            AppConfig config,
            ClassifierEngine classifier,
            List<SlideItem> results)
        {
            IEnumerable<string> monthDirs;
            try
            {
                monthDirs = Directory.EnumerateDirectories(subjectDir, "*", SearchOption.TopDirectoryOnly);
            }
            catch
            {
                return;
            }

            foreach (string monthDir in monthDirs)
            {
                string monthName = Path.GetFileName(monthDir);
                if (!IsValidMonthDirectoryName(monthName))
                {
                    continue;
                }

                ScanMonthDirectory(monthDir, subjectName, config, classifier, results);
            }
        }

        private static void ScanMonthDirectory(
            string monthDir,
            string subjectName,
            AppConfig config,
            ClassifierEngine classifier,
            List<SlideItem> results)
        {
            IEnumerable<string> files;
            try
            {
                files = Directory.EnumerateFiles(monthDir, "*", SearchOption.TopDirectoryOnly);
            }
            catch
            {
                return;
            }

            foreach (string filePath in files)
            {
                try
                {
                    string fileName = Path.GetFileName(filePath);
                    if (!IsWhitelistedSlideFile(fileName, config))
                    {
                        continue;
                    }

                    var info = new FileInfo(filePath);
                    if (!info.Exists)
                    {
                        continue;
                    }

                    results.Add(new SlideItem
                    {
                        FullPath = info.FullName,
                        FileName = info.Name,
                        Subject = subjectName,
                        SizeBytes = info.Length,
                        FileTime = info.LastWriteTime,
                        IsAnswer = classifier.IsAnswerFile(info.Name)
                    });
                }
                catch
                {
                    // 单个文件异常静默跳过
                }
            }
        }
    }
}
