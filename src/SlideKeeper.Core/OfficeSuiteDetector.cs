// 探测教室常见办公与白板软件可执行路径（App Paths -> Uninstall 32/64 -> 常见安装目录），核心判定可注入假路径存在性以解耦测试
using System;
using System.Collections.Generic;
using System.IO;
using Microsoft.Win32;

namespace SlideKeeper.Core
{
    public enum OfficeSuiteApp
    {
        PowerPoint = 0,
        WpsPresentation = 1,
        WpsWriter = 2,
        SeewoEasiNote = 3,
        HiteBoard = 4
    }

    public sealed class OfficeSuiteDetectionResult
    {
        public string PowerPointPath { get; set; }
        public string WpsPresentationPath { get; set; }
        public string WpsWriterPath { get; set; }
        public string SeewoEasiNotePath { get; set; }
        public string HiteBoardPath { get; set; }

        public bool HasPowerPoint
        {
            get { return !string.IsNullOrEmpty(PowerPointPath); }
        }

        public bool HasWpsPresentation
        {
            get { return !string.IsNullOrEmpty(WpsPresentationPath); }
        }

        public bool HasWpsWriter
        {
            get { return !string.IsNullOrEmpty(WpsWriterPath); }
        }

        public bool HasSeewoEasiNote
        {
            get { return !string.IsNullOrEmpty(SeewoEasiNotePath); }
        }

        public bool HasHiteBoard
        {
            get { return !string.IsNullOrEmpty(HiteBoardPath); }
        }

        public string GetPath(OfficeSuiteApp app)
        {
            switch (app)
            {
                case OfficeSuiteApp.PowerPoint:
                    return PowerPointPath;
                case OfficeSuiteApp.WpsPresentation:
                    return WpsPresentationPath;
                case OfficeSuiteApp.WpsWriter:
                    return WpsWriterPath;
                case OfficeSuiteApp.SeewoEasiNote:
                    return SeewoEasiNotePath;
                case OfficeSuiteApp.HiteBoard:
                    return HiteBoardPath;
                default:
                    return null;
            }
        }

        public bool Has(OfficeSuiteApp app)
        {
            return !string.IsNullOrEmpty(GetPath(app));
        }
    }

    public sealed class UninstallAppEntry
    {
        public string SubKeyName { get; set; }
        public string DisplayName { get; set; }
        public string InstallLocation { get; set; }
        public string DisplayIcon { get; set; }
        public string UninstallString { get; set; }
    }

    public sealed class OfficeProbeContext
    {
        public Func<string, IEnumerable<string>> AppPathCandidatesProvider { get; set; }
        public IList<UninstallAppEntry> UninstallEntries { get; set; }
        public IList<string> ProgramFilesRoots { get; set; }
        public IList<string> AppDataRoots { get; set; }
        public Func<string, IEnumerable<string>> TopSubdirEnumerator { get; set; }

        public static OfficeProbeContext CreateEmpty()
        {
            return new OfficeProbeContext
            {
                AppPathCandidatesProvider = null,
                UninstallEntries = new List<UninstallAppEntry>(),
                ProgramFilesRoots = new List<string>(),
                AppDataRoots = new List<string>(),
                TopSubdirEnumerator = null
            };
        }

        public static OfficeProbeContext CreateSystemContext()
        {
            return new OfficeProbeContext
            {
                AppPathCandidatesProvider = OfficeSuiteDetector.ReadSystemAppPathCandidates,
                UninstallEntries = OfficeSuiteDetector.ReadSystemUninstallEntries(),
                ProgramFilesRoots = OfficeSuiteDetector.GetSystemProgramFilesRoots(),
                AppDataRoots = OfficeSuiteDetector.GetSystemAppDataRoots(),
                TopSubdirEnumerator = OfficeSuiteDetector.EnumerateImmediateSubdirectoriesSafe
            };
        }
    }

    public static class OfficeSuiteDetector
    {
        private const string AppPathsKeyPrefix = @"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\";
        private const string UninstallKeyPath = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";

        private static readonly string[] PowerPointExeNames = new[] { "POWERPNT.EXE" };
        private static readonly string[] WpsPresentationExeNames = new[] { "wpp.exe" };
        private static readonly string[] WpsWriterExeNames = new[] { "wps.exe" };
        private static readonly string[] SeewoExeNames = new[]
        {
            "EasiNote.exe",
            "EasiNote5.exe",
            "EasiNote3.exe",
            "SeewoEasiNote.exe",
            "swenlauncher.exe"
        };
        private static readonly string[] HiteBoardExeNames = new[]
        {
            "HiteTouchPro.exe",
            "HiteBoard.exe",
            "HiteTouch.exe",
            "HiteBoardPro.exe"
        };

        private static readonly string[] PowerPointSubdirs = new[]
        {
            "",
            @"root\Office16",
            @"root\Office15",
            "Office16",
            "Office15",
            "Office14",
            "Office12"
        };

        private static readonly string[] SeewoSubdirs = new[]
        {
            "",
            "Main",
            "swenlauncher",
            "bin"
        };

        private static readonly string[] HiteBoardSubdirs = new[]
        {
            "",
            "bin",
            "Main",
            "App"
        };

        public static string DetectPowerPoint()
        {
            return DetectExecutable(OfficeSuiteApp.PowerPoint);
        }

        public static string DetectWpsPresentation()
        {
            return DetectExecutable(OfficeSuiteApp.WpsPresentation);
        }

        public static string DetectWpsWriter()
        {
            return DetectExecutable(OfficeSuiteApp.WpsWriter);
        }

        public static string DetectSeewoEasiNote()
        {
            return DetectExecutable(OfficeSuiteApp.SeewoEasiNote);
        }

        public static string DetectHiteBoard()
        {
            return DetectExecutable(OfficeSuiteApp.HiteBoard);
        }

        public static string DetectExecutable(OfficeSuiteApp app)
        {
            return DetectExecutable(app, OfficeProbeContext.CreateSystemContext(), FileExistsSafe);
        }

        public static string DetectExecutable(
            OfficeSuiteApp app,
            OfficeProbeContext context,
            Func<string, bool> fileExists)
        {
            if (fileExists == null)
            {
                return null;
            }

            List<string> candidates = BuildCandidatePaths(app, context);
            return SelectFirstExistingPath(candidates, fileExists);
        }

        public static OfficeSuiteDetectionResult DetectAll()
        {
            return DetectAll(OfficeProbeContext.CreateSystemContext(), FileExistsSafe);
        }

        public static OfficeSuiteDetectionResult DetectAll(
            OfficeProbeContext context,
            Func<string, bool> fileExists)
        {
            OfficeProbeContext effectiveContext = context ?? OfficeProbeContext.CreateEmpty();
            Func<string, bool> existsFn = fileExists ?? FileExistsSafe;

            return new OfficeSuiteDetectionResult
            {
                PowerPointPath = DetectExecutable(OfficeSuiteApp.PowerPoint, effectiveContext, existsFn),
                WpsPresentationPath = DetectExecutable(OfficeSuiteApp.WpsPresentation, effectiveContext, existsFn),
                WpsWriterPath = DetectExecutable(OfficeSuiteApp.WpsWriter, effectiveContext, existsFn),
                SeewoEasiNotePath = DetectExecutable(OfficeSuiteApp.SeewoEasiNote, effectiveContext, existsFn),
                HiteBoardPath = DetectExecutable(OfficeSuiteApp.HiteBoard, effectiveContext, existsFn)
            };
        }

        public static string SelectFirstExistingPath(IEnumerable<string> candidates, Func<string, bool> fileExists)
        {
            if (candidates == null || fileExists == null)
            {
                return null;
            }

            foreach (string candidate in candidates)
            {
                if (string.IsNullOrWhiteSpace(candidate))
                {
                    continue;
                }

                try
                {
                    if (fileExists(candidate))
                    {
                        return candidate;
                    }
                }
                catch
                {
                    // 单条候选路径探测异常跳过，继续探测下一候选
                }
            }

            return null;
        }

        public static List<string> BuildCandidatePaths(OfficeSuiteApp app, OfficeProbeContext context)
        {
            var candidates = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            OfficeProbeContext effectiveContext = context ?? OfficeProbeContext.CreateEmpty();
            string[] targetExeNames = GetTargetExecutableNames(app);

            // 1. 注册表 App Paths
            AppendAppPathsCandidates(targetExeNames, effectiveContext.AppPathCandidatesProvider, candidates, seen);

            // 2. 注册表 Uninstall（HKLM/HKCU，含 32/64 位视图）
            AppendUninstallCandidates(app, targetExeNames, effectiveContext, candidates, seen);

            // 3. 常见安装目录（Program Files / Program Files (x86) / %APPDATA% / %LOCALAPPDATA%）
            AppendCommonDirectoryCandidates(app, targetExeNames, effectiveContext, candidates, seen);

            return candidates;
        }

        internal static string NormalizeExecutablePath(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw))
            {
                return null;
            }

            string trimmed = raw.Trim();
            if (trimmed.Length >= 2 && trimmed[0] == '"' && trimmed[trimmed.Length - 1] == '"')
            {
                trimmed = trimmed.Substring(1, trimmed.Length - 2).Trim();
            }

            return string.IsNullOrWhiteSpace(trimmed) ? null : trimmed;
        }

        internal static string NormalizeDisplayIconPath(string rawDisplayIcon)
        {
            if (string.IsNullOrWhiteSpace(rawDisplayIcon))
            {
                return null;
            }

            string trimmed = rawDisplayIcon.Trim();
            if (trimmed[0] == '"')
            {
                int closingQuote = trimmed.IndexOf('"', 1);
                if (closingQuote > 1)
                {
                    return NormalizeExecutablePath(trimmed.Substring(1, closingQuote - 1));
                }
            }

            int lastComma = trimmed.LastIndexOf(',');
            if (lastComma > 0)
            {
                string suffix = trimmed.Substring(lastComma + 1).Trim();
                if (IsSignedDigits(suffix))
                {
                    trimmed = trimmed.Substring(0, lastComma).Trim();
                }
            }

            return NormalizeExecutablePath(trimmed);
        }

        internal static string ExtractExecutableFromCommandLine(string commandLine)
        {
            if (string.IsNullOrWhiteSpace(commandLine))
            {
                return null;
            }

            string trimmed = commandLine.Trim();
            if (trimmed[0] == '"')
            {
                int closingQuote = trimmed.IndexOf('"', 1);
                if (closingQuote > 1)
                {
                    return NormalizeExecutablePath(trimmed.Substring(1, closingQuote - 1));
                }
            }

            int exeIndex = trimmed.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
            if (exeIndex >= 0)
            {
                int end = exeIndex + 4;
                if (end == trimmed.Length || char.IsWhiteSpace(trimmed[end]))
                {
                    return NormalizeExecutablePath(trimmed.Substring(0, end));
                }
            }

            return NormalizeExecutablePath(trimmed);
        }

        internal static string[] GetTargetExecutableNames(OfficeSuiteApp app)
        {
            switch (app)
            {
                case OfficeSuiteApp.PowerPoint:
                    return PowerPointExeNames;
                case OfficeSuiteApp.WpsPresentation:
                    return WpsPresentationExeNames;
                case OfficeSuiteApp.WpsWriter:
                    return WpsWriterExeNames;
                case OfficeSuiteApp.SeewoEasiNote:
                    return SeewoExeNames;
                case OfficeSuiteApp.HiteBoard:
                    return HiteBoardExeNames;
                default:
                    return new string[0];
            }
        }

        private static void AppendAppPathsCandidates(
            string[] targetExeNames,
            Func<string, IEnumerable<string>> appPathsProvider,
            List<string> candidates,
            HashSet<string> seen)
        {
            if (appPathsProvider == null)
            {
                return;
            }

            for (int i = 0; i < targetExeNames.Length; i++)
            {
                IEnumerable<string> rawEntries = null;
                try
                {
                    rawEntries = appPathsProvider(targetExeNames[i]);
                }
                catch
                {
                    // 注册表提供器异常静默忽略
                }

                if (rawEntries == null)
                {
                    continue;
                }

                foreach (string raw in rawEntries)
                {
                    string normalized = NormalizeExecutablePath(raw);
                    if (!string.IsNullOrEmpty(normalized) && PathDiscoveryHelper.IsAbsolutePath(normalized))
                    {
                        AddCandidate(normalized, candidates, seen);
                    }
                }
            }
        }

        private static void AppendUninstallCandidates(
            OfficeSuiteApp app,
            string[] targetExeNames,
            OfficeProbeContext context,
            List<string> candidates,
            HashSet<string> seen)
        {
            if (context.UninstallEntries == null || context.UninstallEntries.Count == 0)
            {
                return;
            }

            for (int i = 0; i < context.UninstallEntries.Count; i++)
            {
                UninstallAppEntry entry = context.UninstallEntries[i];
                if (entry == null || !IsMatchingUninstallEntry(app, entry))
                {
                    continue;
                }

                string iconExe = NormalizeDisplayIconPath(entry.DisplayIcon);
                if (!string.IsNullOrEmpty(iconExe) && PathDiscoveryHelper.IsAbsolutePath(iconExe))
                {
                    string iconFileName = ExtractFileName(iconExe);
                    if (MatchesAnyExeName(iconFileName, targetExeNames))
                    {
                        AddCandidate(iconExe, candidates, seen);
                    }

                    string iconDir = ExtractParentDirectory(iconExe);
                    if (!IsGenericWindowsSystemDir(iconDir))
                    {
                        AppendDirectoryProbes(app, iconDir, targetExeNames, context.TopSubdirEnumerator, candidates, seen);
                    }
                }

                string installDir = NormalizeExecutablePath(entry.InstallLocation);
                if (!string.IsNullOrEmpty(installDir) && PathDiscoveryHelper.IsAbsolutePath(installDir))
                {
                    AppendDirectoryProbes(app, installDir, targetExeNames, context.TopSubdirEnumerator, candidates, seen);
                }

                string uninstallExe = ExtractExecutableFromCommandLine(entry.UninstallString);
                if (!string.IsNullOrEmpty(uninstallExe) && PathDiscoveryHelper.IsAbsolutePath(uninstallExe))
                {
                    string uninstallDir = ExtractParentDirectory(uninstallExe);
                    if (!IsGenericWindowsSystemDir(uninstallDir))
                    {
                        AppendDirectoryProbes(app, uninstallDir, targetExeNames, context.TopSubdirEnumerator, candidates, seen);
                    }
                }
            }
        }

        private static void AppendCommonDirectoryCandidates(
            OfficeSuiteApp app,
            string[] targetExeNames,
            OfficeProbeContext context,
            List<string> candidates,
            HashSet<string> seen)
        {
            List<string> programRoots = DeduplicateRoots(context.ProgramFilesRoots);
            List<string> appDataRoots = DeduplicateRoots(context.AppDataRoots);

            switch (app)
            {
                case OfficeSuiteApp.PowerPoint:
                    AppendPowerPointCommonDirs(programRoots, targetExeNames, candidates, seen);
                    break;
                case OfficeSuiteApp.WpsPresentation:
                case OfficeSuiteApp.WpsWriter:
                    // 用户目录（%LOCALAPPDATA%/%APPDATA%）与系统 Program Files 下的 Kingsoft 目录均探测
                    AppendWpsCommonDirs(appDataRoots, targetExeNames, context.TopSubdirEnumerator, candidates, seen);
                    AppendWpsCommonDirs(programRoots, targetExeNames, context.TopSubdirEnumerator, candidates, seen);
                    break;
                case OfficeSuiteApp.SeewoEasiNote:
                    AppendSeewoCommonDirs(programRoots, targetExeNames, context.TopSubdirEnumerator, candidates, seen);
                    AppendSeewoCommonDirs(appDataRoots, targetExeNames, context.TopSubdirEnumerator, candidates, seen);
                    break;
                case OfficeSuiteApp.HiteBoard:
                    AppendHiteBoardCommonDirs(programRoots, targetExeNames, context.TopSubdirEnumerator, candidates, seen);
                    AppendHiteBoardCommonDirs(appDataRoots, targetExeNames, context.TopSubdirEnumerator, candidates, seen);
                    break;
            }
        }

        private static void AppendPowerPointCommonDirs(
            List<string> roots,
            string[] exeNames,
            List<string> candidates,
            HashSet<string> seen)
        {
            string[][] relativeDirs = new[]
            {
                new[] { "Microsoft Office", "root", "Office16" },
                new[] { "Microsoft Office", "root", "Office15" },
                new[] { "Microsoft Office", "Office16" },
                new[] { "Microsoft Office", "Office15" },
                new[] { "Microsoft Office", "Office14" },
                new[] { "Microsoft Office", "Office12" },
                new[] { "Microsoft Office 15", "root", "office15" }
            };

            for (int r = 0; r < roots.Count; r++)
            {
                for (int d = 0; d < relativeDirs.Length; d++)
                {
                    string dir = PathDiscoveryHelper.CombineSegments(roots[r], relativeDirs[d]);
                    AppendExeNamesInDir(dir, exeNames, candidates, seen);
                }
            }
        }

        private static void AppendWpsCommonDirs(
            List<string> roots,
            string[] exeNames,
            Func<string, IEnumerable<string>> topSubdirEnumerator,
            List<string> candidates,
            HashSet<string> seen)
        {
            string[][] productDirs = new[]
            {
                new[] { "Kingsoft", "WPS Office" },
                new[] { "WPS Office" }
            };

            for (int r = 0; r < roots.Count; r++)
            {
                for (int p = 0; p < productDirs.Length; p++)
                {
                    string wpsRoot = PathDiscoveryHelper.CombineSegments(roots[r], productDirs[p]);
                    AppendWpsRootProbes(wpsRoot, exeNames, topSubdirEnumerator, candidates, seen);
                }
            }
        }

        private static void AppendSeewoCommonDirs(
            List<string> roots,
            string[] exeNames,
            Func<string, IEnumerable<string>> topSubdirEnumerator,
            List<string> candidates,
            HashSet<string> seen)
        {
            string[][] knownProductDirs = new[]
            {
                new[] { "Seewo", "EasiNote5" },
                new[] { "Seewo", "EasiNote" },
                new[] { "Seewo", "EasiNote3" },
                new[] { "希沃", "希沃白板 5" },
                new[] { "希沃", "希沃白板" }
            };

            for (int r = 0; r < roots.Count; r++)
            {
                for (int k = 0; k < knownProductDirs.Length; k++)
                {
                    string productDir = PathDiscoveryHelper.CombineSegments(roots[r], knownProductDirs[k]);
                    AppendSubdirCombinations(productDir, SeewoSubdirs, exeNames, candidates, seen);
                }

                string seewoVendorDir = PathDiscoveryHelper.CombineSegments(roots[r], "Seewo");
                List<string> subDirs = SafeEnumerateSubdirsSortedDesc(topSubdirEnumerator, seewoVendorDir);
                for (int s = 0; s < subDirs.Count; s++)
                {
                    AppendSubdirCombinations(subDirs[s], SeewoSubdirs, exeNames, candidates, seen);
                }
            }
        }

        private static void AppendHiteBoardCommonDirs(
            List<string> roots,
            string[] exeNames,
            Func<string, IEnumerable<string>> topSubdirEnumerator,
            List<string> candidates,
            HashSet<string> seen)
        {
            string[][] knownProductDirs = new[]
            {
                new[] { "HiteVision", "HiteTouchPro" },
                new[] { "HiteTouchPro" },
                new[] { "HiteVision", "HiteBoard" },
                new[] { "HiteBoard" },
                new[] { "HiteVision", "鸿合白板" },
                new[] { "鸿合科技", "鸿合白板" }
            };

            for (int r = 0; r < roots.Count; r++)
            {
                for (int k = 0; k < knownProductDirs.Length; k++)
                {
                    string productDir = PathDiscoveryHelper.CombineSegments(roots[r], knownProductDirs[k]);
                    AppendSubdirCombinations(productDir, HiteBoardSubdirs, exeNames, candidates, seen);
                }

                string hiteVendorDir = PathDiscoveryHelper.CombineSegments(roots[r], "HiteVision");
                List<string> subDirs = SafeEnumerateSubdirsSortedDesc(topSubdirEnumerator, hiteVendorDir);
                for (int s = 0; s < subDirs.Count; s++)
                {
                    AppendSubdirCombinations(subDirs[s], HiteBoardSubdirs, exeNames, candidates, seen);
                }
            }
        }

        private static void AppendDirectoryProbes(
            OfficeSuiteApp app,
            string baseDir,
            string[] targetExeNames,
            Func<string, IEnumerable<string>> topSubdirEnumerator,
            List<string> candidates,
            HashSet<string> seen)
        {
            if (string.IsNullOrWhiteSpace(baseDir))
            {
                return;
            }

            switch (app)
            {
                case OfficeSuiteApp.PowerPoint:
                    AppendSubdirCombinations(baseDir, PowerPointSubdirs, targetExeNames, candidates, seen);
                    break;
                case OfficeSuiteApp.WpsPresentation:
                case OfficeSuiteApp.WpsWriter:
                    AppendWpsRootProbes(baseDir, targetExeNames, topSubdirEnumerator, candidates, seen);
                    break;
                case OfficeSuiteApp.SeewoEasiNote:
                    AppendSubdirCombinations(baseDir, SeewoSubdirs, targetExeNames, candidates, seen);
                    List<string> seewoSubs = SafeEnumerateSubdirsSortedDesc(topSubdirEnumerator, baseDir);
                    for (int i = 0; i < seewoSubs.Count; i++)
                    {
                        AppendSubdirCombinations(seewoSubs[i], SeewoSubdirs, targetExeNames, candidates, seen);
                    }
                    break;
                case OfficeSuiteApp.HiteBoard:
                    AppendSubdirCombinations(baseDir, HiteBoardSubdirs, targetExeNames, candidates, seen);
                    List<string> hiteSubs = SafeEnumerateSubdirsSortedDesc(topSubdirEnumerator, baseDir);
                    for (int i = 0; i < hiteSubs.Count; i++)
                    {
                        AppendSubdirCombinations(hiteSubs[i], HiteBoardSubdirs, targetExeNames, candidates, seen);
                    }
                    break;
            }
        }

        private static void AppendWpsRootProbes(
            string baseDir,
            string[] exeNames,
            Func<string, IEnumerable<string>> topSubdirEnumerator,
            List<string> candidates,
            HashSet<string> seen)
        {
            if (string.IsNullOrWhiteSpace(baseDir))
            {
                return;
            }

            AppendExeNamesInDir(baseDir, exeNames, candidates, seen);
            AppendExeNamesInDir(PathDiscoveryHelper.CombineSegments(baseDir, "office6"), exeNames, candidates, seen);

            // 只探一层版本号目录，绝不全盘递归
            List<string> versionDirs = SafeEnumerateSubdirsSortedDesc(topSubdirEnumerator, baseDir);
            for (int i = 0; i < versionDirs.Count; i++)
            {
                string office6Dir = PathDiscoveryHelper.CombineSegments(versionDirs[i], "office6");
                AppendExeNamesInDir(office6Dir, exeNames, candidates, seen);
            }
        }

        private static void AppendSubdirCombinations(
            string baseDir,
            string[] relativeSubdirs,
            string[] exeNames,
            List<string> candidates,
            HashSet<string> seen)
        {
            if (string.IsNullOrWhiteSpace(baseDir))
            {
                return;
            }

            for (int i = 0; i < relativeSubdirs.Length; i++)
            {
                string sub = relativeSubdirs[i];
                string targetDir = string.IsNullOrEmpty(sub)
                    ? baseDir
                    : PathDiscoveryHelper.CombineSegments(baseDir, sub.Split('\\'));
                AppendExeNamesInDir(targetDir, exeNames, candidates, seen);
            }
        }

        private static void AppendExeNamesInDir(
            string dir,
            string[] exeNames,
            List<string> candidates,
            HashSet<string> seen)
        {
            if (string.IsNullOrWhiteSpace(dir))
            {
                return;
            }

            for (int i = 0; i < exeNames.Length; i++)
            {
                string fullPath = PathDiscoveryHelper.CombineSegments(dir, exeNames[i]);
                AddCandidate(fullPath, candidates, seen);
            }
        }

        private static void AddCandidate(string path, List<string> candidates, HashSet<string> seen)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return;
            }

            string clean = path.Trim();
            if (seen.Add(clean))
            {
                candidates.Add(clean);
            }
        }

        private static bool IsMatchingUninstallEntry(OfficeSuiteApp app, UninstallAppEntry entry)
        {
            string subKey = entry.SubKeyName ?? string.Empty;
            string name = entry.DisplayName ?? string.Empty;
            string icon = entry.DisplayIcon ?? string.Empty;
            string install = entry.InstallLocation ?? string.Empty;
            string uninstall = entry.UninstallString ?? string.Empty;

            switch (app)
            {
                case OfficeSuiteApp.PowerPoint:
                    if (ContainsIgnoreCase(name, "WPS")
                        || ContainsIgnoreCase(name, "Kingsoft")
                        || ContainsIgnoreCase(name, "LibreOffice")
                        || ContainsIgnoreCase(name, "OpenOffice"))
                    {
                        return false;
                    }

                    return ContainsIgnoreCase(icon, "POWERPNT.EXE")
                        || ContainsIgnoreCase(name, "PowerPoint")
                        || ContainsIgnoreCase(name, "Microsoft Office")
                        || ContainsIgnoreCase(name, "Microsoft 365")
                        || ContainsIgnoreCase(install, "Microsoft Office");

                case OfficeSuiteApp.WpsPresentation:
                case OfficeSuiteApp.WpsWriter:
                    return ContainsIgnoreCase(subKey, "Kingsoft")
                        || ContainsIgnoreCase(subKey, "WPS")
                        || ContainsIgnoreCase(name, "WPS")
                        || ContainsIgnoreCase(name, "Kingsoft")
                        || ContainsIgnoreCase(name, "金山")
                        || ContainsIgnoreCase(icon, "wpp.exe")
                        || ContainsIgnoreCase(icon, "wps.exe")
                        || ContainsIgnoreCase(icon, "ksolaunch.exe")
                        || ContainsIgnoreCase(install, "Kingsoft")
                        || ContainsIgnoreCase(install, "WPS Office");

                case OfficeSuiteApp.SeewoEasiNote:
                    return ContainsIgnoreCase(subKey, "EasiNote")
                        || ContainsIgnoreCase(name, "希沃白板")
                        || ContainsIgnoreCase(name, "EasiNote")
                        || (ContainsIgnoreCase(name, "Seewo") && ContainsIgnoreCase(name, "白板"))
                        || ContainsIgnoreCase(icon, "EasiNote")
                        || ContainsIgnoreCase(install, "EasiNote")
                        || ContainsIgnoreCase(install, "希沃白板")
                        || ContainsIgnoreCase(uninstall, "EasiNote");

                case OfficeSuiteApp.HiteBoard:
                    return ContainsIgnoreCase(subKey, "HiteTouch")
                        || ContainsIgnoreCase(subKey, "HiteBoard")
                        || ContainsIgnoreCase(name, "鸿合白板")
                        || ContainsIgnoreCase(name, "HiteTouch")
                        || ContainsIgnoreCase(name, "HiteBoard")
                        || (ContainsIgnoreCase(name, "HiteVision")
                            && (ContainsIgnoreCase(name, "白板") || ContainsIgnoreCase(name, "Touch") || ContainsIgnoreCase(name, "Board")))
                        || ContainsIgnoreCase(icon, "HiteTouch")
                        || ContainsIgnoreCase(icon, "HiteBoard")
                        || ContainsIgnoreCase(install, "HiteTouch")
                        || ContainsIgnoreCase(install, "HiteBoard")
                        || ContainsIgnoreCase(install, "鸿合白板")
                        || ContainsIgnoreCase(uninstall, "HiteTouch")
                        || ContainsIgnoreCase(uninstall, "HiteBoard");

                default:
                    return false;
            }
        }

        internal static IEnumerable<string> ReadSystemAppPathCandidates(string exeName)
        {
            var results = new List<string>();
            if (Environment.OSVersion.Platform != PlatformID.Win32NT || string.IsNullOrWhiteSpace(exeName))
            {
                return results;
            }

            string subKeyPath = AppPathsKeyPrefix + exeName.Trim();
            RegistryHive[] hives = new[] { RegistryHive.LocalMachine, RegistryHive.CurrentUser };
            RegistryView[] views = GetRegistryViews();

            for (int h = 0; h < hives.Length; h++)
            {
                for (int v = 0; v < views.Length; v++)
                {
                    try
                    {
                        using (RegistryKey baseKey = RegistryKey.OpenBaseKey(hives[h], views[v]))
                        using (RegistryKey subKey = baseKey.OpenSubKey(subKeyPath, false))
                        {
                            if (subKey == null)
                            {
                                continue;
                            }

                            string defaultVal = subKey.GetValue(null) as string;
                            string normalizedDefault = NormalizeExecutablePath(defaultVal);
                            if (!string.IsNullOrEmpty(normalizedDefault))
                            {
                                results.Add(normalizedDefault);
                            }

                            string pathVal = subKey.GetValue("Path") as string;
                            if (!string.IsNullOrWhiteSpace(pathVal))
                            {
                                string[] dirs = pathVal.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries);
                                for (int d = 0; d < dirs.Length; d++)
                                {
                                    string cleanDir = NormalizeExecutablePath(dirs[d]);
                                    if (!string.IsNullOrEmpty(cleanDir) && PathDiscoveryHelper.IsAbsolutePath(cleanDir))
                                    {
                                        results.Add(PathDiscoveryHelper.CombineSegments(cleanDir, exeName.Trim()));
                                    }
                                }
                            }
                        }
                    }
                    catch
                    {
                        // 单个注册表视图读取失败静默跳过
                    }
                }
            }

            return results;
        }

        internal static List<UninstallAppEntry> ReadSystemUninstallEntries()
        {
            var entries = new List<UninstallAppEntry>();
            if (Environment.OSVersion.Platform != PlatformID.Win32NT)
            {
                return entries;
            }

            RegistryHive[] hives = new[] { RegistryHive.LocalMachine, RegistryHive.CurrentUser };
            RegistryView[] views = GetRegistryViews();

            for (int h = 0; h < hives.Length; h++)
            {
                for (int v = 0; v < views.Length; v++)
                {
                    try
                    {
                        using (RegistryKey baseKey = RegistryKey.OpenBaseKey(hives[h], views[v]))
                        using (RegistryKey uninstallRoot = baseKey.OpenSubKey(UninstallKeyPath, false))
                        {
                            if (uninstallRoot == null)
                            {
                                continue;
                            }

                            string[] subKeyNames = uninstallRoot.GetSubKeyNames();
                            for (int i = 0; i < subKeyNames.Length; i++)
                            {
                                string keyName = subKeyNames[i];
                                try
                                {
                                    using (RegistryKey itemKey = uninstallRoot.OpenSubKey(keyName, false))
                                    {
                                        if (itemKey == null)
                                        {
                                            continue;
                                        }

                                        string displayName = itemKey.GetValue("DisplayName") as string;
                                        string installLocation = itemKey.GetValue("InstallLocation") as string;
                                        string displayIcon = itemKey.GetValue("DisplayIcon") as string;
                                        string uninstallString = itemKey.GetValue("UninstallString") as string;

                                        if (string.IsNullOrWhiteSpace(displayName)
                                            && string.IsNullOrWhiteSpace(installLocation)
                                            && string.IsNullOrWhiteSpace(displayIcon))
                                        {
                                            continue;
                                        }

                                        entries.Add(new UninstallAppEntry
                                        {
                                            SubKeyName = keyName,
                                            DisplayName = displayName ?? string.Empty,
                                            InstallLocation = installLocation ?? string.Empty,
                                            DisplayIcon = displayIcon ?? string.Empty,
                                            UninstallString = uninstallString ?? string.Empty
                                        });
                                    }
                                }
                                catch
                                {
                                    // 单个子键读取无权限时跳过
                                }
                            }
                        }
                    }
                    catch
                    {
                        // Uninstall 根键读取异常静默跳过
                    }
                }
            }

            return entries;
        }

        internal static List<string> GetSystemProgramFilesRoots()
        {
            var raw = new[]
            {
                PathDiscoveryHelper.SafeGetSpecialFolder(Environment.SpecialFolder.ProgramFiles),
                PathDiscoveryHelper.SafeGetEnvironmentVariable("ProgramW6432"),
                PathDiscoveryHelper.SafeGetEnvironmentVariable("ProgramFiles"),
                PathDiscoveryHelper.SafeGetSpecialFolder(Environment.SpecialFolder.ProgramFilesX86),
                PathDiscoveryHelper.SafeGetEnvironmentVariable("ProgramFiles(x86)")
            };
            return DeduplicateRoots(raw);
        }

        internal static List<string> GetSystemAppDataRoots()
        {
            var raw = new[]
            {
                PathDiscoveryHelper.SafeGetSpecialFolder(Environment.SpecialFolder.LocalApplicationData),
                PathDiscoveryHelper.SafeGetEnvironmentVariable("LOCALAPPDATA"),
                PathDiscoveryHelper.SafeGetSpecialFolder(Environment.SpecialFolder.ApplicationData),
                PathDiscoveryHelper.SafeGetEnvironmentVariable("APPDATA")
            };
            return DeduplicateRoots(raw);
        }

        internal static IEnumerable<string> EnumerateImmediateSubdirectoriesSafe(string directory)
        {
            if (string.IsNullOrWhiteSpace(directory))
            {
                return new string[0];
            }

            try
            {
                if (!Directory.Exists(directory))
                {
                    return new string[0];
                }

                return new List<string>(Directory.EnumerateDirectories(directory, "*", SearchOption.TopDirectoryOnly));
            }
            catch
            {
                return new string[0];
            }
        }

        private static RegistryView[] GetRegistryViews()
        {
            return Environment.Is64BitOperatingSystem
                ? new[] { RegistryView.Registry64, RegistryView.Registry32 }
                : new[] { RegistryView.Default };
        }

        private static List<string> SafeEnumerateSubdirsSortedDesc(
            Func<string, IEnumerable<string>> enumerator,
            string directory)
        {
            var list = new List<string>();
            if (enumerator == null || string.IsNullOrWhiteSpace(directory))
            {
                return list;
            }

            try
            {
                IEnumerable<string> subDirs = enumerator(directory);
                if (subDirs == null)
                {
                    return list;
                }

                foreach (string subDir in subDirs)
                {
                    if (!string.IsNullOrWhiteSpace(subDir))
                    {
                        list.Add(PathDiscoveryHelper.TrimTrailingSeparatorsPreservingRoot(subDir));
                    }
                }

                // 降序排列以优先命中较高版本号目录（如 WPS 12.x 优先于 11.x）
                list.Sort((a, b) => string.Compare(b, a, StringComparison.OrdinalIgnoreCase));
            }
            catch
            {
                // 子目录枚举失败静默忽略
            }

            return list;
        }

        private static List<string> DeduplicateRoots(IEnumerable<string> rawRoots)
        {
            var results = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (rawRoots == null)
            {
                return results;
            }

            foreach (string raw in rawRoots)
            {
                if (string.IsNullOrWhiteSpace(raw))
                {
                    continue;
                }

                string normalized = PathDiscoveryHelper.TrimTrailingSeparatorsPreservingRoot(raw);
                if (!string.IsNullOrEmpty(normalized) && seen.Add(normalized))
                {
                    results.Add(normalized);
                }
            }

            return results;
        }

        private static string ExtractFileName(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return string.Empty;
            }

            int idx = path.LastIndexOfAny(new[] { '\\', '/' });
            return idx >= 0 ? path.Substring(idx + 1) : path;
        }

        private static string ExtractParentDirectory(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return string.Empty;
            }

            int idx = path.LastIndexOfAny(new[] { '\\', '/' });
            return idx > 0 ? path.Substring(0, idx) : string.Empty;
        }

        private static bool MatchesAnyExeName(string fileName, string[] targetExeNames)
        {
            if (string.IsNullOrWhiteSpace(fileName) || targetExeNames == null)
            {
                return false;
            }

            for (int i = 0; i < targetExeNames.Length; i++)
            {
                if (string.Equals(fileName, targetExeNames[i], StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool IsGenericWindowsSystemDir(string dir)
        {
            if (string.IsNullOrWhiteSpace(dir))
            {
                return true;
            }

            return ContainsIgnoreCase(dir, @"\Windows\System32")
                || ContainsIgnoreCase(dir, @"\Windows\SysWOW64")
                || ContainsIgnoreCase(dir, @"\Windows\Installer");
        }

        private static bool IsSignedDigits(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return false;
            }

            int start = text[0] == '-' ? 1 : 0;
            if (start >= text.Length)
            {
                return false;
            }

            for (int i = start; i < text.Length; i++)
            {
                if (text[i] < '0' || text[i] > '9')
                {
                    return false;
                }
            }

            return true;
        }

        private static bool ContainsIgnoreCase(string source, string token)
        {
            return !string.IsNullOrEmpty(source)
                && source.IndexOf(token, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static bool FileExistsSafe(string path)
        {
            try
            {
                return !string.IsNullOrWhiteSpace(path) && File.Exists(path);
            }
            catch
            {
                return false;
            }
        }
    }
}
