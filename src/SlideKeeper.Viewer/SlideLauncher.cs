// 负责课件按格式路由打开（WPS 演示/PowerPoint/WPS 文字/希沃白板/鸿合白板 -> ShellOpen 兜底）及失败明确提示
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using SlideKeeper.Core;
using SlideKeeper.Core.Models;

namespace SlideKeeper.Viewer
{
    /// <summary>
    /// 课件启动策略枚举。
    /// </summary>
    public enum LaunchMethod
    {
        PowerPointSlideshow = 0,
        WpsSlideshow = 1,
        ShellOpen = 2,
        WpsWriter = 3,
        SeewoEasiNote = 4,
        HiteBoard = 5,
        PowerPointEdit = 6,
        WpsPresentationEdit = 7
    }

    /// <summary>
    /// 启动结果描述。
    /// </summary>
    public sealed class LaunchResult
    {
        public bool Success { get; set; }
        public LaunchMethod MethodUsed { get; set; }
        public string ErrorMessage { get; set; }
        public string MissingSoftwareName { get; set; }

        public LaunchResult()
        {
            ErrorMessage = string.Empty;
            MissingSoftwareName = string.Empty;
        }
    }

    /// <summary>
    /// 批量放映执行汇总结果。
    /// </summary>
    public sealed class BatchLaunchResult
    {
        public int TotalCount { get; set; }
        public int SucceededCount { get; set; }
        public int FailedCount { get; set; }
        public int ShellFallbackCount { get; set; }
        public List<string> FailureMessages { get; set; }
        public string StatusMessage { get; set; }

        public BatchLaunchResult()
        {
            FailureMessages = new List<string>();
            StatusMessage = string.Empty;
        }
    }

    /// <summary>
    /// 课件启动静态类，分离纯路由决策逻辑与实际系统进程拉起。
    /// </summary>
    public static class SlideLauncher
    {
        public const string ManualPdfFileName = "SlideKeeper-使用说明.pdf";
        public const string MissingManualErrorMessage = "使用说明文件不见了，请联系管理员";

        internal delegate bool ShellOpenHandler(string path, out string errorMessage);

        private struct LaunchRouteStep
        {
            public LaunchRouteStep(OfficeSuiteApp app, LaunchMethod method, bool useSlideshowFlag)
            {
                App = app;
                Method = method;
                UseSlideshowFlag = useSlideshowFlag;
            }

            public OfficeSuiteApp App { get; private set; }
            public LaunchMethod Method { get; private set; }
            public bool UseSlideshowFlag { get; private set; }
        }

        public static LaunchMethod DecideLaunch(string path, OfficeSuiteDetectionResult detected)
        {
            OfficeSuiteDetectionResult safe = detected ?? new OfficeSuiteDetectionResult();
            return DecideLaunch(
                path,
                safe.HasWpsPresentation,
                safe.HasPowerPoint,
                safe.HasWpsWriter,
                safe.HasSeewoEasiNote,
                safe.HasHiteBoard);
        }

        public static LaunchMethod DecideLaunch(
            string path,
            bool wpsPresentationExists,
            bool powerPointExists,
            bool wpsWriterExists,
            bool seewoEasiNoteExists,
            bool hiteBoardExists)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return LaunchMethod.ShellOpen;
            }

            string ext = ExtractExtensionLower(path);
            LaunchRouteStep[] steps = ResolveRouteSteps(ext, true);
            for (int i = 0; i < steps.Length; i++)
            {
                if (IsAppAvailable(
                    steps[i].App,
                    wpsPresentationExists,
                    powerPointExists,
                    wpsWriterExists,
                    seewoEasiNoteExists,
                    hiteBoardExists))
                {
                    return steps[i].Method;
                }
            }

            return LaunchMethod.ShellOpen;
        }

        public static LaunchResult OpenSlideshow(string path)
        {
            return ExecuteLaunchCore(
                path,
                true,
                OfficeSuiteDetector.DetectExecutable,
                FileExistsSafe,
                TryStartExecutable,
                TryShellOpen);
        }

        /// <summary>
        /// v2.1.1 修复9：结果虽为成功，但实际走的是系统默认打开（非全屏放映）时返回 true，
        /// 供界面明说回退，避免老师对着白板干等全屏。纯函数，可测。
        /// </summary>
        public static bool ShouldWarnShellFallback(LaunchResult result)
        {
            return result != null
                && result.Success
                && result.MethodUsed == LaunchMethod.ShellOpen;
        }

        public static BatchLaunchResult LaunchSlideshowBatch(IList<SlideItem> items)
        {
            return LaunchSlideshowBatchCore(items, OpenSlideshow);
        }

        internal static BatchLaunchResult LaunchSlideshowBatchCore(
            IList<SlideItem> items,
            Func<string, LaunchResult> singleLauncher)
        {
            var summary = new BatchLaunchResult();
            if (items == null || items.Count == 0)
            {
                summary.StatusMessage = "未选择任何课件";
                return summary;
            }

            Func<string, LaunchResult> effectiveLauncher = singleLauncher ?? OpenSlideshow;
            for (int i = 0; i < items.Count; i++)
            {
                SlideItem item = items[i];
                if (item == null)
                {
                    continue;
                }

                summary.TotalCount++;
                LaunchResult res = effectiveLauncher(item.FullPath);
                if (res != null && res.Success)
                {
                    summary.SucceededCount++;
                    if (ShouldWarnShellFallback(res))
                    {
                        summary.ShellFallbackCount++;
                    }
                }
                else
                {
                    summary.FailedCount++;
                    string msg = res != null && !string.IsNullOrWhiteSpace(res.ErrorMessage)
                        ? res.ErrorMessage
                        : "打不开这个课件，请检查电脑上是否安装了对应的软件";
                    summary.FailureMessages.Add(msg);
                }
            }

            if (summary.FailedCount == 0)
            {
                summary.StatusMessage = summary.ShellFallbackCount > 0
                    ? string.Format(
                        CultureInfo.InvariantCulture,
                        "已打开 {0} 份课件（其中 {1} 份为默认方式打开，非全屏）",
                        summary.SucceededCount,
                        summary.ShellFallbackCount)
                    : string.Format(
                        CultureInfo.InvariantCulture,
                        "已打开放映 {0} 份课件",
                        summary.SucceededCount);
            }
            else
            {
                string firstErr = summary.FailureMessages.Count > 0 ? summary.FailureMessages[0] : "部分课件无法打开";
                summary.StatusMessage = string.Format(
                    CultureInfo.InvariantCulture,
                    "批量放映：成功 {0} 份，失败 {1} 份（{2}）",
                    summary.SucceededCount,
                    summary.FailedCount,
                    firstErr);
                if (summary.ShellFallbackCount > 0)
                {
                    summary.StatusMessage += string.Format(
                        CultureInfo.InvariantCulture,
                        "；成功中有 {0} 份为默认方式打开（非全屏）",
                        summary.ShellFallbackCount);
                }
            }

            return summary;
        }

        public static LaunchResult OpenEdit(string path)
        {
            return ExecuteLaunchCore(
                path,
                false,
                OfficeSuiteDetector.DetectExecutable,
                FileExistsSafe,
                TryStartExecutable,
                TryShellOpen);
        }

        public static string ResolveManualPdfPath(string baseDirectory)
        {
            if (string.IsNullOrWhiteSpace(baseDirectory))
            {
                return string.Empty;
            }

            return FontFamilyResolver.CombinePathPreservingSeparator(baseDirectory, ManualPdfFileName);
        }

        public static LaunchResult OpenManualPdf()
        {
            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            if (string.IsNullOrWhiteSpace(baseDir))
            {
                baseDir = ExtractParentDirectory(ShortcutHelper.GetCurrentExecutablePath());
            }

            return OpenManualPdf(baseDir);
        }

        public static LaunchResult OpenManualPdf(string baseDirectory)
        {
            return OpenManualPdfCore(baseDirectory, FileExistsSafe, TryShellOpen);
        }

        internal static LaunchResult OpenManualPdfCore(
            string baseDirectory,
            Func<string, bool> fileExists,
            ShellOpenHandler shellOpen)
        {
            string manualPath = ResolveManualPdfPath(baseDirectory);
            Func<string, bool> existsFn = fileExists ?? FileExistsSafe;

            if (string.IsNullOrWhiteSpace(manualPath) || !existsFn(manualPath))
            {
                return Failure(MissingManualErrorMessage, LaunchMethod.ShellOpen, string.Empty);
            }

            string shellError = string.Empty;
            if (shellOpen != null && SafeCallShellOpen(shellOpen, manualPath, out shellError))
            {
                return Success(LaunchMethod.ShellOpen);
            }

            return Failure(FormatManualOpenFailedMessage(shellError), LaunchMethod.ShellOpen, "PDF 阅读器");
        }

        internal static string FormatManualOpenFailedMessage(string detailError)
        {
            const string baseMsg = "无法打开使用说明，请检查电脑上是否安装了 PDF 阅读器";
            if (string.IsNullOrWhiteSpace(detailError))
            {
                return baseMsg;
            }

            return baseMsg + "：" + detailError.Trim();
        }

        internal static LaunchResult OpenSlideshowCore(
            string path,
            OfficeSuiteDetectionResult detected,
            Func<string, bool> fileExists,
            Func<string, string, bool> startExecutable,
            ShellOpenHandler shellOpen)
        {
            OfficeSuiteDetectionResult safeDetected = detected ?? new OfficeSuiteDetectionResult();
            return ExecuteLaunchCore(
                path,
                true,
                app => safeDetected.GetPath(app),
                fileExists,
                startExecutable,
                shellOpen);
        }

        internal static LaunchResult OpenEditCore(
            string path,
            OfficeSuiteDetectionResult detected,
            Func<string, bool> fileExists,
            Func<string, string, bool> startExecutable,
            ShellOpenHandler shellOpen)
        {
            OfficeSuiteDetectionResult safeDetected = detected ?? new OfficeSuiteDetectionResult();
            return ExecuteLaunchCore(
                path,
                false,
                app => safeDetected.GetPath(app),
                fileExists,
                startExecutable,
                shellOpen);
        }

        internal static LaunchResult ExecuteLaunchCore(
            string path,
            bool slideshowMode,
            Func<OfficeSuiteApp, string> detectExecutable,
            Func<string, bool> fileExists,
            Func<string, string, bool> startExecutable,
            ShellOpenHandler shellOpen)
        {
            Func<string, bool> existsFn = fileExists ?? FileExistsSafe;
            if (string.IsNullOrWhiteSpace(path) || !existsFn(path))
            {
                return Failure("打开失败：课件文件不存在", LaunchMethod.ShellOpen, string.Empty);
            }

            string cleanPath = path.Trim();
            string ext = ExtractExtensionLower(cleanPath);
            LaunchRouteStep[] steps = ResolveRouteSteps(ext, slideshowMode);
            bool anyExecutableDetected = false;

            try
            {
                for (int i = 0; i < steps.Length; i++)
                {
                    LaunchRouteStep step = steps[i];
                    string exePath = detectExecutable != null ? detectExecutable(step.App) : null;
                    if (string.IsNullOrWhiteSpace(exePath))
                    {
                        continue;
                    }

                    anyExecutableDetected = true;
                    string arguments = BuildLaunchArguments(cleanPath, step.UseSlideshowFlag);
                    if (startExecutable != null && startExecutable(exePath, arguments))
                    {
                        return Success(step.Method);
                    }
                }

                string shellError = string.Empty;
                if (shellOpen != null && SafeCallShellOpen(shellOpen, cleanPath, out shellError))
                {
                    // v2.1.1 修复9 诊断留痕：回退默认打开时记录扩展名与各宿主检出路径，
                    // 便于真机排查「装了 WPS/PowerPoint 却没全屏」到底漏检在哪条路径。
                    Trace.TraceWarning(
                        "SlideLauncher 回退系统默认打开：ext=" + ext
                        + "，宿主检出：" + DescribeDetectedHosts(detectExecutable)
                        + "，路线内曾检出宿主=" + (anyExecutableDetected ? "是（启动失败）" : "否"));
                    return Success(LaunchMethod.ShellOpen);
                }

                string softwareName = ResolveRequiredSoftwareDisplayName(ext);
                string message = anyExecutableDetected
                    ? FormatLaunchFailedMessage(softwareName, shellError)
                    : FormatMissingSoftwareMessage(softwareName);

                return Failure(message, LaunchMethod.ShellOpen, softwareName);
            }
            catch (Exception ex)
            {
                string softwareName = ResolveRequiredSoftwareDisplayName(ext);
                string message = anyExecutableDetected
                    ? FormatLaunchFailedMessage(softwareName, ex.Message)
                    : FormatMissingSoftwareMessage(softwareName);
                return Failure(message, LaunchMethod.ShellOpen, softwareName);
            }
        }

        private static string DescribeDetectedHosts(Func<OfficeSuiteApp, string> detectExecutable)
        {
            if (detectExecutable == null)
            {
                return "无检测函数";
            }

            var apps = new[]
            {
                OfficeSuiteApp.WpsPresentation,
                OfficeSuiteApp.PowerPoint,
                OfficeSuiteApp.WpsWriter,
                OfficeSuiteApp.SeewoEasiNote,
                OfficeSuiteApp.HiteBoard
            };

            var sb = new System.Text.StringBuilder();
            for (int i = 0; i < apps.Length; i++)
            {
                string found;
                try
                {
                    found = detectExecutable(apps[i]);
                }
                catch
                {
                    found = null;
                }

                if (sb.Length > 0)
                {
                    sb.Append("；");
                }

                sb.Append(apps[i].ToString());
                sb.Append("=");
                sb.Append(string.IsNullOrWhiteSpace(found) ? "未检出" : found);
            }

            return sb.ToString();
        }

        public static string FindPowerPointPath()
        {
            return OfficeSuiteDetector.DetectPowerPoint();
        }

        public static string FindWpsPath()
        {
            return OfficeSuiteDetector.DetectWpsPresentation();
        }

        public static string FindWpsWriterPath()
        {
            return OfficeSuiteDetector.DetectWpsWriter();
        }

        public static string FindSeewoEasiNotePath()
        {
            return OfficeSuiteDetector.DetectSeewoEasiNote();
        }

        public static string FindHiteBoardPath()
        {
            return OfficeSuiteDetector.DetectHiteBoard();
        }

        internal static string ResolveRequiredSoftwareDisplayName(string extensionLower)
        {
            switch (extensionLower)
            {
                case ".enb":
                case ".enbx":
                    return "希沃白板";
                case ".hht":
                case ".hhtx":
                    return "鸿合白板";
                case ".dps":
                    return "WPS 演示";
                case ".ppt":
                case ".pptx":
                case ".pps":
                case ".ppsx":
                    return "WPS 演示或 PowerPoint";
                case ".wps":
                    return "WPS 文字";
                case ".doc":
                case ".docx":
                    return "WPS 文字或 Word";
                case ".pdf":
                    return "PDF 阅读器";
                case ".notebook":
                    return "SMART Notebook 白板";
                case ".flipchart":
                case ".flp":
                    return "ActivInspire 白板";
                case ".iwb":
                    return "交互式白板";
                default:
                    return "打开该课件所需的";
            }
        }

        internal static string FormatMissingSoftwareMessage(string softwareName)
        {
            if (string.IsNullOrWhiteSpace(softwareName))
            {
                return "打不开这个课件，这台电脑上没找到对应的软件";
            }

            return "打不开这个课件，这台电脑上没找到" + softwareName + "软件";
        }

        internal static string FormatLaunchFailedMessage(string softwareName, string detailError)
        {
            string baseMsg = string.IsNullOrWhiteSpace(softwareName)
                ? "打不开这个课件"
                : "打不开这个课件，启动" + softwareName + "失败";

            if (string.IsNullOrWhiteSpace(detailError))
            {
                return baseMsg;
            }

            return baseMsg + "：" + detailError.Trim();
        }

        private static LaunchRouteStep[] ResolveRouteSteps(string ext, bool slideshowMode)
        {
            switch (ext)
            {
                case ".ppt":
                case ".pptx":
                case ".pps":
                case ".ppsx":
                    // 教室以 WPS 演示为主，无 WPS 时再走 PowerPoint 放映
                    return slideshowMode
                        ? new[]
                        {
                            new LaunchRouteStep(OfficeSuiteApp.WpsPresentation, LaunchMethod.WpsSlideshow, true),
                            new LaunchRouteStep(OfficeSuiteApp.PowerPoint, LaunchMethod.PowerPointSlideshow, true)
                        }
                        : new[]
                        {
                            new LaunchRouteStep(OfficeSuiteApp.WpsPresentation, LaunchMethod.WpsPresentationEdit, false),
                            new LaunchRouteStep(OfficeSuiteApp.PowerPoint, LaunchMethod.PowerPointEdit, false)
                        };

                case ".dps":
                    return slideshowMode
                        ? new[] { new LaunchRouteStep(OfficeSuiteApp.WpsPresentation, LaunchMethod.WpsSlideshow, true) }
                        : new[] { new LaunchRouteStep(OfficeSuiteApp.WpsPresentation, LaunchMethod.WpsPresentationEdit, false) };

                case ".doc":
                case ".docx":
                case ".wps":
                    return new[] { new LaunchRouteStep(OfficeSuiteApp.WpsWriter, LaunchMethod.WpsWriter, false) };

                case ".enb":
                case ".enbx":
                    return new[] { new LaunchRouteStep(OfficeSuiteApp.SeewoEasiNote, LaunchMethod.SeewoEasiNote, false) };

                case ".hht":
                case ".hhtx":
                    return new[] { new LaunchRouteStep(OfficeSuiteApp.HiteBoard, LaunchMethod.HiteBoard, false) };

                default:
                    // .pdf / .iwb / .notebook / .flipchart / .flp 等直接走 ShellOpen
                    return new LaunchRouteStep[0];
            }
        }

        private static bool IsAppAvailable(
            OfficeSuiteApp app,
            bool wpsPresentationExists,
            bool powerPointExists,
            bool wpsWriterExists,
            bool seewoEasiNoteExists,
            bool hiteBoardExists)
        {
            switch (app)
            {
                case OfficeSuiteApp.WpsPresentation:
                    return wpsPresentationExists;
                case OfficeSuiteApp.PowerPoint:
                    return powerPointExists;
                case OfficeSuiteApp.WpsWriter:
                    return wpsWriterExists;
                case OfficeSuiteApp.SeewoEasiNote:
                    return seewoEasiNoteExists;
                case OfficeSuiteApp.HiteBoard:
                    return hiteBoardExists;
                default:
                    return false;
            }
        }

        private static string BuildLaunchArguments(string filePath, bool useSlideshowFlag)
        {
            string quoted = "\"" + filePath + "\"";
            return useSlideshowFlag ? "/s " + quoted : quoted;
        }

        private static string ExtractExtensionLower(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return string.Empty;
            }

            string trimmed = path.Trim();
            int lastSlash = trimmed.LastIndexOfAny(new[] { '\\', '/' });
            string fileName = lastSlash >= 0 ? trimmed.Substring(lastSlash + 1) : trimmed;
            int dotIndex = fileName.LastIndexOf('.');
            if (dotIndex < 0)
            {
                return string.Empty;
            }

            return fileName.Substring(dotIndex).ToLowerInvariant();
        }

        private static bool SafeCallShellOpen(ShellOpenHandler shellOpen, string path, out string errorMessage)
        {
            errorMessage = string.Empty;
            try
            {
                return shellOpen(path, out errorMessage);
            }
            catch (Exception ex)
            {
                errorMessage = ex.Message;
                return false;
            }
        }

        private static bool TryStartExecutable(string exePath, string arguments)
        {
            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = exePath,
                    Arguments = arguments,
                    UseShellExecute = false
                };

                string workDir = ExtractParentDirectory(exePath);
                if (!string.IsNullOrEmpty(workDir) && Directory.Exists(workDir))
                {
                    psi.WorkingDirectory = workDir;
                }

                using (Process proc = Process.Start(psi))
                {
                    return true;
                }
            }
            catch
            {
                return false;
            }
        }

        private static bool TryShellOpen(string path, out string errorMessage)
        {
            errorMessage = string.Empty;
            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = path,
                    UseShellExecute = true
                };

                using (Process proc = Process.Start(psi))
                {
                    return true;
                }
            }
            catch (Exception ex)
            {
                errorMessage = ex.Message;
                return false;
            }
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

        private static LaunchResult Success(LaunchMethod method)
        {
            return new LaunchResult
            {
                Success = true,
                MethodUsed = method,
                ErrorMessage = string.Empty,
                MissingSoftwareName = string.Empty
            };
        }

        private static LaunchResult Failure(string error, LaunchMethod method, string missingSoftwareName)
        {
            return new LaunchResult
            {
                Success = false,
                MethodUsed = method,
                ErrorMessage = error ?? string.Empty,
                MissingSoftwareName = missingSoftwareName ?? string.Empty
            };
        }
    }
}
