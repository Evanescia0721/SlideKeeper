// 提供缩略图单页导出抽象 IAiThumbnailExporter、零 PIA COM 晚绑定实现 ComAiThumbnailExporter 与 STA 防忙弹窗消息筛选器 OleComMessageFilter
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using SlideKeeper.Core;

namespace SlideKeeper.Viewer
{
    /// <summary>
    /// 单页缩略图导出失败原因分类。
    /// </summary>
    public enum AiThumbnailExportFailureReason
    {
        None = 0,
        InvalidInput = 1,
        ComUnavailable = 2,
        OpenFailed = 3,
        PageOutOfRange = 4,
        ExportFailed = 5,
        Timeout = 6,
        Cancelled = 7,
        ImageNormalizeFailed = 8
    }

    /// <summary>
    /// 单页缩略图导出或演示文稿打开结果。
    /// </summary>
    public sealed class AiThumbnailPageExportResult
    {
        public bool Success { get; set; }

        public AiThumbnailExportFailureReason FailureReason { get; set; }

        public string ErrorMessage { get; set; }

        public int ExportedWidth { get; set; }

        public int ExportedHeight { get; set; }

        public bool IsComUnavailable
        {
            get { return FailureReason == AiThumbnailExportFailureReason.ComUnavailable; }
        }

        public AiThumbnailPageExportResult()
        {
            ErrorMessage = string.Empty;
        }

        public static AiThumbnailPageExportResult Ok(int width = 0, int height = 0)
        {
            return new AiThumbnailPageExportResult
            {
                Success = true,
                FailureReason = AiThumbnailExportFailureReason.None,
                ErrorMessage = string.Empty,
                ExportedWidth = width,
                ExportedHeight = height
            };
        }

        public static AiThumbnailPageExportResult Fail(AiThumbnailExportFailureReason reason, string errorMessage = null)
        {
            return new AiThumbnailPageExportResult
            {
                Success = false,
                FailureReason = reason,
                ErrorMessage = errorMessage ?? string.Empty
            };
        }
    }

    /// <summary>
    /// 供导出协调器调用的单页缩略图导出抽象（便于单测注入假实现）。
    /// </summary>
    public interface IAiThumbnailExporter
    {
        AiThumbnailPageExportResult ExportPage(string filePath, int pageNumber, string targetJpgPath);
    }

    /// <summary>
    /// 支持会话生命周期管理的缩略图导出器抽象。
    /// </summary>
    public interface IAiThumbnailSessionExporter : IAiThumbnailExporter, IDisposable
    {
        AiThumbnailPageExportResult OpenPresentation(string filePath);

        void CloseSession();

        int? OwnedProcessId { get; }
    }

    [ComImport]
    [Guid("00000016-0000-0000-C000-000000000046")]
    [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IOleMessageFilter
    {
        [PreserveSig]
        int HandleInComingCall(
            int dwCallType,
            IntPtr hTaskCaller,
            int dwTickCount,
            IntPtr lpInterfaceInfo);

        [PreserveSig]
        int RetryRejectedCall(
            IntPtr hTaskCallee,
            int dwTickCount,
            int dwRejectType);

        [PreserveSig]
        int MessagePending(
            IntPtr hTaskCallee,
            int dwTickCount,
            int dwPendingType);
    }

    /// <summary>
    /// STA 线程 COM 消息筛选器：在 SERVERCALL_RETRYLATER 时短睡重试，抑制「服务器正忙」系统弹窗。
    /// </summary>
    [ComVisible(true)]
    public sealed class OleComMessageFilter : IOleMessageFilter, IDisposable
    {
        private const int ServerCallIsHandled = 0;
        private const int ServerCallRetryLater = 2;
        private const int PendingMsgWaitDefProcess = 2;
        private const int RetrySleepMs = 50;
        private const int RetryReturnDelayMs = 99;
        private const int MaxRetryElapsedMs = 14000;

        private readonly int _registeredThreadId;
        private IOleMessageFilter _oldFilter;
        private bool _registered;
        private bool _disposed;

        private OleComMessageFilter(int registeredThreadId)
        {
            _registeredThreadId = registeredThreadId;
        }

        [DllImport("ole32.dll")]
        private static extern int CoRegisterMessageFilter(
            IOleMessageFilter newFilter,
            out IOleMessageFilter oldFilter);

        /// <summary>
        /// 在当前 STA 线程注册 COM 消息筛选器；非 Windows 或非 STA 线程安全返回空操作句柄。
        /// </summary>
        public static IDisposable RegisterOnCurrentStaThread()
        {
            var filter = new OleComMessageFilter(Thread.CurrentThread.ManagedThreadId);
            if (!IsWindowsPlatform() || Thread.CurrentThread.GetApartmentState() != ApartmentState.STA)
            {
                return filter;
            }

            try
            {
                IOleMessageFilter previous;
                int hr = CoRegisterMessageFilter(filter, out previous);
                if (hr == 0)
                {
                    filter._oldFilter = previous;
                    filter._registered = true;
                }
            }
            catch (Exception ex)
            {
                Trace.TraceWarning("OleComMessageFilter 注册失败: " + ex.Message);
            }

            return filter;
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            if (!_registered || Thread.CurrentThread.ManagedThreadId != _registeredThreadId)
            {
                return;
            }

            try
            {
                IOleMessageFilter unused;
                CoRegisterMessageFilter(_oldFilter, out unused);
            }
            catch (Exception ex)
            {
                Trace.TraceWarning("OleComMessageFilter 注销失败: " + ex.Message);
            }
            finally
            {
                _oldFilter = null;
                _registered = false;
            }
        }

        int IOleMessageFilter.HandleInComingCall(
            int dwCallType,
            IntPtr hTaskCaller,
            int dwTickCount,
            IntPtr lpInterfaceInfo)
        {
            return ServerCallIsHandled;
        }

        int IOleMessageFilter.RetryRejectedCall(
            IntPtr hTaskCallee,
            int dwTickCount,
            int dwRejectType)
        {
            return EvaluateRetryRejectedCall(dwTickCount, dwRejectType, Thread.Sleep);
        }

        int IOleMessageFilter.MessagePending(
            IntPtr hTaskCallee,
            int dwTickCount,
            int dwPendingType)
        {
            return PendingMsgWaitDefProcess;
        }

        internal static int EvaluateRetryRejectedCall(int dwTickCount, int dwRejectType, Action<int> sleepAction)
        {
            if (dwRejectType != ServerCallRetryLater)
            {
                return -1;
            }

            if (dwTickCount > MaxRetryElapsedMs)
            {
                return -1;
            }

            if (sleepAction != null)
            {
                sleepAction(RetrySleepMs);
            }

            return RetryReturnDelayMs;
        }

        private static bool IsWindowsPlatform()
        {
            return Environment.OSVersion.Platform == PlatformID.Win32NT;
        }
    }

    internal struct OfficeSuiteProbeFlags
    {
        public OfficeSuiteProbeFlags(bool hasWpsPresentation, bool hasPowerPoint)
        {
            HasWpsPresentation = hasWpsPresentation;
            HasPowerPoint = hasPowerPoint;
        }

        public bool HasWpsPresentation { get; private set; }
        public bool HasPowerPoint { get; private set; }
    }

    internal interface IComAutomationBridge
    {
        Type GetTypeFromProgId(string progId);
        object CreateInstance(Type progType);
        object GetProperty(object target, string propertyName);
        void SetProperty(object target, string propertyName, object value);
        object InvokeMethod(object target, string methodName, params object[] args);
        object GetIndexedItem(object collection, int oneBasedIndex);
        void ReleaseComObject(object comObject);
        IList<int> SnapshotProcessIds(string processName);
    }

    /// <summary>
    /// 零 PIA 依赖的 WPS / PowerPoint COM 晚绑定缩略图导出器。
    /// 严格保护既有教师打开的 wpp/POWERPNT 进程，支持 ProgID 穿透、会话负缓存、隐藏打开与 320px JPEG 规整。
    /// </summary>
    public sealed class ComAiThumbnailExporter : IAiThumbnailSessionExporter
    {
        public const int DefaultTargetWidth = 320;
        public const int DefaultMaxAcceptableWidth = 360;
        public const long DefaultJpegQuality = 80L;

        public const string ProgIdKwpp = "KWPP.Application";
        public const string ProgIdWpp = "WPP.Application";
        public const string ProgIdPowerPoint = "PowerPoint.Application";

        public static readonly string[] DefaultProgIdOrder = new[]
        {
            ProgIdKwpp,
            ProgIdWpp,
            ProgIdPowerPoint
        };

        private const int PpAlertsNone = 1;
        private const int MsoAutomationSecurityForceDisable = 3;
        private const int PpWindowMinimized = 2;
        private const int MsoTrue = -1;
        private const int MsoFalse = 0;

        private static readonly object SharedNegCacheLock = new object();
        private static readonly HashSet<string> SharedNegativeCachedProgIds =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        private readonly IComAutomationBridge _bridge;
        private readonly Func<OfficeSuiteProbeFlags> _suiteProbe;
        private readonly HashSet<string> _negativeCache;
        private readonly object _negativeCacheLock;
        private readonly object _pidLock = new object();
        private readonly int _targetWidth;
        private readonly int _maxAcceptableWidth;
        private readonly long _jpegQuality;

        private object _app;
        private object _presentations;
        private object _presentation;
        private object _slides;
        private object _pageSetup;
        private string _activeProgId;
        private string _activeFilePath;
        private int _slideCount;
        private int _exportTargetWidth;
        private int _exportTargetHeight;
        private int? _ownedPid;
        private bool _disposed;

        public ComAiThumbnailExporter()
            : this(null, null, null, DefaultTargetWidth, DefaultMaxAcceptableWidth, DefaultJpegQuality)
        {
        }

        internal ComAiThumbnailExporter(
            IComAutomationBridge bridge,
            Func<OfficeSuiteProbeFlags> suiteProbe,
            HashSet<string> customNegativeCache = null,
            int targetWidth = DefaultTargetWidth,
            int maxAcceptableWidth = DefaultMaxAcceptableWidth,
            long jpegQuality = DefaultJpegQuality)
        {
            _bridge = bridge ?? RealComAutomationBridge.Instance;
            _suiteProbe = suiteProbe ?? DetectInstalledSuitesFromCore;
            _negativeCache = customNegativeCache ?? SharedNegativeCachedProgIds;
            _negativeCacheLock = customNegativeCache != null ? new object() : SharedNegCacheLock;
            _targetWidth = targetWidth > 0 ? targetWidth : DefaultTargetWidth;
            _maxAcceptableWidth = maxAcceptableWidth >= _targetWidth ? maxAcceptableWidth : DefaultMaxAcceptableWidth;
            _jpegQuality = jpegQuality >= 1 && jpegQuality <= 100 ? jpegQuality : DefaultJpegQuality;
        }

        public int? OwnedProcessId
        {
            get
            {
                lock (_pidLock)
                {
                    return _ownedPid;
                }
            }
        }

        public AiThumbnailPageExportResult OpenPresentation(string filePath)
        {
            if (_disposed)
            {
                return AiThumbnailPageExportResult.Fail(AiThumbnailExportFailureReason.Cancelled, "导出器已释放");
            }

            if (string.IsNullOrWhiteSpace(filePath))
            {
                return AiThumbnailPageExportResult.Fail(AiThumbnailExportFailureReason.InvalidInput, "文件路径为空");
            }

            string fullPath;
            try
            {
                fullPath = Path.GetFullPath(filePath.Trim());
            }
            catch (Exception ex)
            {
                return AiThumbnailPageExportResult.Fail(AiThumbnailExportFailureReason.InvalidInput, ex.Message);
            }

            if (!File.Exists(fullPath))
            {
                return AiThumbnailPageExportResult.Fail(AiThumbnailExportFailureReason.OpenFailed, "课件文件不存在");
            }

            if (IsSessionOpenFor(fullPath))
            {
                return AiThumbnailPageExportResult.Ok();
            }

            CloseSession();

            OfficeSuiteProbeFlags flags = ProbeSuitesSafe();
            List<string> candidates = BuildCandidateProgIdsWithNegativeCache(flags);
            if (candidates.Count == 0)
            {
                return AiThumbnailPageExportResult.Fail(
                    AiThumbnailExportFailureReason.ComUnavailable,
                    "未检测到可用的 WPS 演示或 PowerPoint COM 组件");
            }

            bool anyComActivated = false;
            string lastError = string.Empty;

            for (int i = 0; i < candidates.Count; i++)
            {
                string progId = candidates[i];
                bool permanentlyBroken;
                string attemptError;
                if (TryOpenSingleProgId(progId, fullPath, out permanentlyBroken, out attemptError))
                {
                    return AiThumbnailPageExportResult.Ok();
                }

                if (permanentlyBroken)
                {
                    MarkProgIdUnavailable(progId);
                }
                else
                {
                    anyComActivated = true;
                }

                if (!string.IsNullOrEmpty(attemptError))
                {
                    lastError = attemptError;
                }
            }

            return anyComActivated
                ? AiThumbnailPageExportResult.Fail(
                    AiThumbnailExportFailureReason.OpenFailed,
                    string.IsNullOrEmpty(lastError) ? "无法打开课件文件" : lastError)
                : AiThumbnailPageExportResult.Fail(
                    AiThumbnailExportFailureReason.ComUnavailable,
                    string.IsNullOrEmpty(lastError) ? "无法创建 WPS 或 PowerPoint COM 实例" : lastError);
        }

        public AiThumbnailPageExportResult ExportPage(string filePath, int pageNumber, string targetJpgPath)
        {
            if (_disposed)
            {
                return AiThumbnailPageExportResult.Fail(AiThumbnailExportFailureReason.Cancelled, "导出器已释放");
            }

            if (string.IsNullOrWhiteSpace(filePath) || string.IsNullOrWhiteSpace(targetJpgPath) || pageNumber < 1)
            {
                return AiThumbnailPageExportResult.Fail(AiThumbnailExportFailureReason.InvalidInput, "导出参数无效");
            }

            string fullSourcePath;
            string fullTargetPath;
            try
            {
                fullSourcePath = Path.GetFullPath(filePath.Trim());
                fullTargetPath = Path.GetFullPath(targetJpgPath.Trim());
            }
            catch (Exception ex)
            {
                return AiThumbnailPageExportResult.Fail(AiThumbnailExportFailureReason.InvalidInput, ex.Message);
            }

            if (!IsSessionOpenFor(fullSourcePath))
            {
                AiThumbnailPageExportResult openResult = OpenPresentation(fullSourcePath);
                if (!openResult.Success)
                {
                    return openResult;
                }
            }

            if (pageNumber < 1 || pageNumber > _slideCount)
            {
                return AiThumbnailPageExportResult.Fail(
                    AiThumbnailExportFailureReason.PageOutOfRange,
                    "页码超出演示文稿总页数范围");
            }

            string comTempJpg = BuildComExportTempJpgPath(pageNumber);
            string commitTmpPath = fullTargetPath + ".exp.tmp";
            object slide = null;

            try
            {
                EnsureParentDirectoryExists(comTempJpg);
                EnsureParentDirectoryExists(fullTargetPath);

                slide = _bridge.GetIndexedItem(_slides, pageNumber);
                if (slide == null)
                {
                    return AiThumbnailPageExportResult.Fail(AiThumbnailExportFailureReason.ExportFailed, "未获取到幻灯片对象");
                }

                bool exported = TryInvokeSlideExport(slide, comTempJpg, _exportTargetWidth, _exportTargetHeight);
                if (!exported)
                {
                    return AiThumbnailPageExportResult.Fail(AiThumbnailExportFailureReason.ExportFailed, "Slide.Export 失败");
                }

                byte[] rawBytes = ReadAllBytesSafe(comTempJpg);
                if (rawBytes == null || rawBytes.Length == 0)
                {
                    return AiThumbnailPageExportResult.Fail(AiThumbnailExportFailureReason.ExportFailed, "导出结果文件为空");
                }

                int outWidth;
                int outHeight;
                byte[] normalizedBytes = NormalizeExportedJpegBytes(
                    rawBytes,
                    _maxAcceptableWidth,
                    _targetWidth,
                    _jpegQuality,
                    out outWidth,
                    out outHeight);
                if (normalizedBytes == null || normalizedBytes.Length == 0)
                {
                    return AiThumbnailPageExportResult.Fail(AiThumbnailExportFailureReason.ImageNormalizeFailed, "缩略图图像校验或重采样失败");
                }

                WriteFileAtomic(commitTmpPath, fullTargetPath, normalizedBytes);
                return AiThumbnailPageExportResult.Ok(outWidth, outHeight);
            }
            catch (Exception ex)
            {
                Trace.TraceWarning("ComAiThumbnailExporter 导出第 " + pageNumber + " 页失败: " + ex.Message);
                JsonFileHelper.TryDeleteQuietly(commitTmpPath);
                return AiThumbnailPageExportResult.Fail(AiThumbnailExportFailureReason.ExportFailed, ex.Message);
            }
            finally
            {
                _bridge.ReleaseComObject(slide);
                JsonFileHelper.TryDeleteQuietly(comTempJpg);
                JsonFileHelper.TryDeleteQuietly(commitTmpPath);
            }
        }

        public void CloseSession()
        {
            object pageSetup = _pageSetup;
            object slides = _slides;
            object presentation = _presentation;
            object presentations = _presentations;
            object app = _app;
            int? ownedPid;
            lock (_pidLock)
            {
                ownedPid = _ownedPid;
                _ownedPid = null;
            }

            _pageSetup = null;
            _slides = null;
            _presentation = null;
            _presentations = null;
            _app = null;
            _activeProgId = null;
            _activeFilePath = null;
            _slideCount = 0;
            _exportTargetWidth = 0;
            _exportTargetHeight = 0;

            // 逆序释放 RCW：PageSetup -> Slides -> Presentation -> Presentations -> Application
            _bridge.ReleaseComObject(pageSetup);
            _bridge.ReleaseComObject(slides);

            if (presentation != null)
            {
                try
                {
                    _bridge.SetProperty(presentation, "Saved", MsoTrue);
                }
                catch
                {
                }

                try
                {
                    _bridge.InvokeMethod(presentation, "Close");
                }
                catch
                {
                }

                _bridge.ReleaseComObject(presentation);
            }

            int remainingCount = -1;
            if (presentations != null)
            {
                remainingCount = TryReadCountSafe(presentations);
                _bridge.ReleaseComObject(presentations);
            }

            if (app != null)
            {
                if (ShouldQuitComApplication(ownedPid, remainingCount))
                {
                    try
                    {
                        _bridge.InvokeMethod(app, "Quit");
                    }
                    catch
                    {
                    }
                }

                _bridge.ReleaseComObject(app);
            }
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            CloseSession();
        }

        internal static List<string> BuildCandidateProgIds(
            bool hasWpsPresentation,
            bool hasPowerPoint,
            ICollection<string> negativeCachedProgIds = null)
        {
            var result = new List<string>(DefaultProgIdOrder.Length);
            for (int i = 0; i < DefaultProgIdOrder.Length; i++)
            {
                string progId = DefaultProgIdOrder[i];
                if (IsPowerPointProgId(progId))
                {
                    if (!hasPowerPoint)
                    {
                        continue;
                    }
                }
                else if (!hasWpsPresentation)
                {
                    continue;
                }

                if (negativeCachedProgIds != null && ContainsIgnoreCase(negativeCachedProgIds, progId))
                {
                    continue;
                }

                result.Add(progId);
            }

            return result;
        }

        internal static string GetProcessNameForProgId(string progId)
        {
            return IsPowerPointProgId(progId) ? "POWERPNT" : "wpp";
        }

        internal static bool IsPowerPointProgId(string progId)
        {
            return string.Equals(progId, ProgIdPowerPoint, StringComparison.OrdinalIgnoreCase);
        }

        internal static int? SelectNewlySpawnedPid(ICollection<int> beforePids, ICollection<int> afterPids)
        {
            if (afterPids == null || afterPids.Count == 0)
            {
                return null;
            }

            HashSet<int> beforeSet = beforePids != null
                ? new HashSet<int>(beforePids)
                : new HashSet<int>();

            int? selected = null;
            foreach (int pid in afterPids)
            {
                if (pid <= 0 || beforeSet.Contains(pid))
                {
                    continue;
                }

                if (!selected.HasValue)
                {
                    selected = pid;
                }
                else if (selected.Value != pid)
                {
                    // 出现 >=2 个新增 PID 时归属不明，按共享实例对待
                    return null;
                }
            }

            return selected;
        }

        internal static bool ShouldQuitComApplication(int? ownedPid, int remainingPresentationsCount)
        {
            return ownedPid.HasValue && ownedPid.Value > 0 && remainingPresentationsCount == 0;
        }

        public static Size ComputeTargetSizeForWidth(double sourceWidth, double sourceHeight, int targetWidth = DefaultTargetWidth)
        {
            int safeTargetWidth = targetWidth > 0 ? targetWidth : DefaultTargetWidth;
            if (sourceWidth <= 0 || sourceHeight <= 0 || double.IsNaN(sourceWidth) || double.IsNaN(sourceHeight))
            {
                int fallbackHeight = Math.Max(1, (int)Math.Round(safeTargetWidth * 9.0 / 16.0));
                return new Size(safeTargetWidth, fallbackHeight);
            }

            int computedHeight = (int)Math.Round(sourceHeight * (safeTargetWidth / sourceWidth));
            computedHeight = Math.Max(1, Math.Min(4096, computedHeight));
            return new Size(safeTargetWidth, computedHeight);
        }

        internal static byte[] NormalizeExportedJpegBytes(
            byte[] rawBytes,
            int maxAcceptableWidth = DefaultMaxAcceptableWidth,
            int targetWidth = DefaultTargetWidth,
            long jpegQuality = DefaultJpegQuality)
        {
            int unusedW;
            int unusedH;
            return NormalizeExportedJpegBytes(rawBytes, maxAcceptableWidth, targetWidth, jpegQuality, out unusedW, out unusedH);
        }

        internal static byte[] NormalizeExportedJpegBytes(
            byte[] rawBytes,
            int maxAcceptableWidth,
            int targetWidth,
            long jpegQuality,
            out int finalWidth,
            out int finalHeight)
        {
            finalWidth = 0;
            finalHeight = 0;
            if (rawBytes == null || rawBytes.Length == 0)
            {
                return null;
            }

            int safeTargetWidth = targetWidth > 0 ? targetWidth : DefaultTargetWidth;
            int safeMaxWidth = maxAcceptableWidth >= safeTargetWidth ? maxAcceptableWidth : DefaultMaxAcceptableWidth;
            long safeQuality = jpegQuality >= 1 && jpegQuality <= 100 ? jpegQuality : DefaultJpegQuality;

            try
            {
                using (var ms = new MemoryStream(rawBytes, writable: false))
                using (Image srcImage = Image.FromStream(ms))
                {
                    if (srcImage == null || srcImage.Width <= 0 || srcImage.Height <= 0)
                    {
                        return null;
                    }

                    if (srcImage.Width <= safeMaxWidth)
                    {
                        finalWidth = srcImage.Width;
                        finalHeight = srcImage.Height;
                        return rawBytes;
                    }

                    Size targetSize = ComputeTargetSizeForWidth(srcImage.Width, srcImage.Height, safeTargetWidth);
                    using (var bmp = new Bitmap(targetSize.Width, targetSize.Height, PixelFormat.Format24bppRgb))
                    {
                        using (Graphics g = Graphics.FromImage(bmp))
                        {
                            g.Clear(Color.White);
                            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                            g.SmoothingMode = SmoothingMode.HighQuality;
                            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                            g.CompositingQuality = CompositingQuality.HighQuality;
                            g.DrawImage(
                                srcImage,
                                new Rectangle(0, 0, targetSize.Width, targetSize.Height),
                                0,
                                0,
                                srcImage.Width,
                                srcImage.Height,
                                GraphicsUnit.Pixel);
                        }

                        byte[] encoded = EncodeJpegBytes(bmp, safeQuality);
                        if (encoded != null && encoded.Length > 0)
                        {
                            finalWidth = targetSize.Width;
                            finalHeight = targetSize.Height;
                            return encoded;
                        }

                        return null;
                    }
                }
            }
            catch
            {
                return null;
            }
        }

        private bool TryOpenSingleProgId(
            string progId,
            string fullPath,
            out bool permanentlyBroken,
            out string errorMessage)
        {
            permanentlyBroken = false;
            errorMessage = string.Empty;

            Type progType = null;
            try
            {
                progType = _bridge.GetTypeFromProgId(progId);
            }
            catch (Exception ex)
            {
                permanentlyBroken = true;
                errorMessage = ex.Message;
                return false;
            }

            if (progType == null)
            {
                permanentlyBroken = true;
                errorMessage = "ProgID 未注册: " + progId;
                return false;
            }

            string processName = GetProcessNameForProgId(progId);
            IList<int> beforePids = _bridge.SnapshotProcessIds(processName);

            object app = null;
            object presentations = null;
            object presentation = null;
            object slides = null;
            object pageSetup = null;
            int? ownedPid = null;

            try
            {
                app = _bridge.CreateInstance(progType);
            }
            catch (Exception ex)
            {
                permanentlyBroken = true;
                errorMessage = ex.Message;
                return false;
            }

            if (app == null)
            {
                permanentlyBroken = true;
                errorMessage = "CreateInstance 返回空: " + progId;
                return false;
            }

            try
            {
                IList<int> afterPids = _bridge.SnapshotProcessIds(processName);
                ownedPid = SelectNewlySpawnedPid(beforePids, afterPids);
                lock (_pidLock)
                {
                    _ownedPid = ownedPid;
                }

                ConfigureHiddenApplication(app, progId);

                try
                {
                    presentations = _bridge.GetProperty(app, "Presentations");
                }
                catch (Exception ex)
                {
                    permanentlyBroken = true;
                    errorMessage = ex.Message;
                    CleanupPartialOpen(app, presentations, presentation, slides, pageSetup, ownedPid);
                    return false;
                }

                if (presentations == null)
                {
                    permanentlyBroken = true;
                    errorMessage = "Presentations 集合不可用";
                    CleanupPartialOpen(app, presentations, presentation, slides, pageSetup, ownedPid);
                    return false;
                }

                presentation = _bridge.InvokeMethod(
                    presentations,
                    "Open",
                    fullPath,
                    MsoTrue,   // ReadOnly = -1
                    MsoTrue,   // Untitled = -1
                    MsoFalse); // WithWindow = 0

                if (presentation == null)
                {
                    errorMessage = "Presentations.Open 返回空";
                    CleanupPartialOpen(app, presentations, presentation, slides, pageSetup, ownedPid);
                    return false;
                }

                slides = _bridge.GetProperty(presentation, "Slides");
                int slideCount = slides != null ? TryReadCountSafe(slides) : 0;
                if (slideCount <= 0)
                {
                    errorMessage = "演示文稿不包含可用页面";
                    CleanupPartialOpen(app, presentations, presentation, slides, pageSetup, ownedPid);
                    return false;
                }

                Size targetSize = ComputeTargetSizeFromPresentation(presentation, out pageSetup);

                _app = app;
                _presentations = presentations;
                _presentation = presentation;
                _slides = slides;
                _pageSetup = pageSetup;
                _activeProgId = progId;
                _activeFilePath = fullPath;
                _slideCount = slideCount;
                _exportTargetWidth = targetSize.Width;
                _exportTargetHeight = targetSize.Height;
                return true;
            }
            catch (Exception ex)
            {
                errorMessage = ex.Message;
                CleanupPartialOpen(app, presentations, presentation, slides, pageSetup, ownedPid);
                return false;
            }
        }

        private void CleanupPartialOpen(
            object app,
            object presentations,
            object presentation,
            object slides,
            object pageSetup,
            int? ownedPid)
        {
            lock (_pidLock)
            {
                _ownedPid = null;
            }

            _bridge.ReleaseComObject(pageSetup);
            _bridge.ReleaseComObject(slides);

            if (presentation != null)
            {
                try
                {
                    _bridge.SetProperty(presentation, "Saved", MsoTrue);
                }
                catch
                {
                }

                try
                {
                    _bridge.InvokeMethod(presentation, "Close");
                }
                catch
                {
                }

                _bridge.ReleaseComObject(presentation);
            }

            int remainingCount = -1;
            if (presentations != null)
            {
                remainingCount = TryReadCountSafe(presentations);
                _bridge.ReleaseComObject(presentations);
            }

            if (app != null)
            {
                if (ShouldQuitComApplication(ownedPid, remainingCount))
                {
                    try
                    {
                        _bridge.InvokeMethod(app, "Quit");
                    }
                    catch
                    {
                    }
                }

                _bridge.ReleaseComObject(app);
            }
        }

        private void ConfigureHiddenApplication(object app, string progId)
        {
            try
            {
                _bridge.SetProperty(app, "DisplayAlerts", PpAlertsNone);
            }
            catch
            {
            }

            try
            {
                _bridge.SetProperty(app, "AutomationSecurity", MsoAutomationSecurityForceDisable);
            }
            catch
            {
            }

            // PowerPoint 绝不设 Visible=0；仅 KWPP/WPP 先试 Visible=0，失败再试最小化
            if (!IsPowerPointProgId(progId))
            {
                try
                {
                    _bridge.SetProperty(app, "Visible", MsoFalse);
                }
                catch
                {
                    try
                    {
                        _bridge.SetProperty(app, "WindowState", PpWindowMinimized);
                    }
                    catch
                    {
                    }
                }
            }
        }

        private Size ComputeTargetSizeFromPresentation(object presentation, out object pageSetup)
        {
            pageSetup = null;
            try
            {
                pageSetup = _bridge.GetProperty(presentation, "PageSetup");
                if (pageSetup != null)
                {
                    object rawW = _bridge.GetProperty(pageSetup, "SlideWidth");
                    object rawH = _bridge.GetProperty(pageSetup, "SlideHeight");
                    double width = rawW != null ? Convert.ToDouble(rawW) : 0;
                    double height = rawH != null ? Convert.ToDouble(rawH) : 0;
                    return ComputeTargetSizeForWidth(width, height, _targetWidth);
                }
            }
            catch
            {
                // 读取 PageSetup 异常时回退默认 16:9 尺寸
            }

            return ComputeTargetSizeForWidth(0, 0, _targetWidth);
        }

        private bool TryInvokeSlideExport(object slide, string exportPath, int targetWidth, int targetHeight)
        {
            try
            {
                _bridge.InvokeMethod(slide, "Export", exportPath, "JPG", targetWidth, targetHeight);
                if (HasNonEmptyFile(exportPath))
                {
                    return true;
                }
            }
            catch
            {
                // 4 参 Export 不支持或失败，降级为 2 参 Export
            }

            JsonFileHelper.TryDeleteQuietly(exportPath);

            try
            {
                _bridge.InvokeMethod(slide, "Export", exportPath, "JPG");
                return HasNonEmptyFile(exportPath);
            }
            catch
            {
                return false;
            }
        }

        private bool IsSessionOpenFor(string fullPath)
        {
            return _app != null
                && _presentation != null
                && _slides != null
                && !string.IsNullOrEmpty(_activeFilePath)
                && string.Equals(_activeFilePath, fullPath, StringComparison.OrdinalIgnoreCase);
        }

        private OfficeSuiteProbeFlags ProbeSuitesSafe()
        {
            try
            {
                return _suiteProbe();
            }
            catch
            {
                return new OfficeSuiteProbeFlags(false, false);
            }
        }

        private List<string> BuildCandidateProgIdsWithNegativeCache(OfficeSuiteProbeFlags flags)
        {
            lock (_negativeCacheLock)
            {
                return BuildCandidateProgIds(flags.HasWpsPresentation, flags.HasPowerPoint, _negativeCache);
            }
        }

        private void MarkProgIdUnavailable(string progId)
        {
            if (string.IsNullOrWhiteSpace(progId))
            {
                return;
            }

            lock (_negativeCacheLock)
            {
                _negativeCache.Add(progId.Trim());
            }
        }

        private int TryReadCountSafe(object collection)
        {
            if (collection == null)
            {
                return -1;
            }

            try
            {
                object raw = _bridge.GetProperty(collection, "Count");
                return raw != null ? Convert.ToInt32(raw) : -1;
            }
            catch
            {
                return -1;
            }
        }

        private static OfficeSuiteProbeFlags DetectInstalledSuitesFromCore()
        {
            string wpsPath = OfficeSuiteDetector.DetectWpsPresentation();
            string pptPath = OfficeSuiteDetector.DetectPowerPoint();
            return new OfficeSuiteProbeFlags(
                !string.IsNullOrEmpty(wpsPath),
                !string.IsNullOrEmpty(pptPath));
        }

        private static byte[] EncodeJpegBytes(Bitmap bitmap, long quality)
        {
            using (var outMs = new MemoryStream())
            {
                ImageCodecInfo jpegCodec = FindJpegCodec();
                if (jpegCodec != null)
                {
                    using (var encoderParams = new EncoderParameters(1))
                    using (var qualityParam = new EncoderParameter(Encoder.Quality, quality))
                    {
                        encoderParams.Param[0] = qualityParam;
                        bitmap.Save(outMs, jpegCodec, encoderParams);
                    }
                }
                else
                {
                    bitmap.Save(outMs, ImageFormat.Jpeg);
                }

                return outMs.ToArray();
            }
        }

        private static ImageCodecInfo FindJpegCodec()
        {
            ImageCodecInfo[] codecs = ImageCodecInfo.GetImageEncoders();
            if (codecs == null)
            {
                return null;
            }

            Guid jpegGuid = ImageFormat.Jpeg.Guid;
            for (int i = 0; i < codecs.Length; i++)
            {
                ImageCodecInfo codec = codecs[i];
                if (codec != null
                    && (codec.FormatID == jpegGuid
                        || string.Equals(codec.MimeType, "image/jpeg", StringComparison.OrdinalIgnoreCase)))
                {
                    return codec;
                }
            }

            return null;
        }

        private static bool ContainsIgnoreCase(ICollection<string> items, string target)
        {
            foreach (string item in items)
            {
                if (string.Equals(item, target, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        private static string BuildComExportTempJpgPath(int pageNumber)
        {
            return Path.Combine(
                Path.GetTempPath(),
                string.Format(
                    System.Globalization.CultureInfo.InvariantCulture,
                    "SlideKeeperComExp_p{0:D4}_{1}.jpg",
                    pageNumber,
                    Guid.NewGuid().ToString("N")));
        }

        private static void EnsureParentDirectoryExists(string filePath)
        {
            string dir = Path.GetDirectoryName(filePath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }
        }

        private static bool HasNonEmptyFile(string filePath)
        {
            try
            {
                var info = new FileInfo(filePath);
                return info.Exists && info.Length > 0;
            }
            catch
            {
                return false;
            }
        }

        private static byte[] ReadAllBytesSafe(string filePath)
        {
            try
            {
                if (!File.Exists(filePath))
                {
                    return null;
                }

                using (var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    if (fs.Length <= 0 || fs.Length > 64L * 1024L * 1024L)
                    {
                        return null;
                    }

                    int len = (int)fs.Length;
                    byte[] buffer = new byte[len];
                    int offset = 0;
                    while (offset < len)
                    {
                        int read = fs.Read(buffer, offset, len - offset);
                        if (read <= 0)
                        {
                            break;
                        }

                        offset += read;
                    }

                    return offset == len ? buffer : null;
                }
            }
            catch
            {
                return null;
            }
        }

        private static void WriteFileAtomic(string tmpPath, string targetPath, byte[] bytes)
        {
            using (var fs = new FileStream(tmpPath, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                fs.Write(bytes, 0, bytes.Length);
                fs.Flush(true);
            }

            JsonFileHelper.ReplaceOrMoveTempFile(tmpPath, targetPath);
        }

        private sealed class RealComAutomationBridge : IComAutomationBridge
        {
            public static readonly RealComAutomationBridge Instance = new RealComAutomationBridge();

            public Type GetTypeFromProgId(string progId)
            {
                return Type.GetTypeFromProgID(progId, throwOnError: false);
            }

            public object CreateInstance(Type progType)
            {
                return Activator.CreateInstance(progType);
            }

            public object GetProperty(object target, string propertyName)
            {
                return target.GetType().InvokeMember(
                    propertyName,
                    BindingFlags.GetProperty,
                    null,
                    target,
                    null);
            }

            public void SetProperty(object target, string propertyName, object value)
            {
                target.GetType().InvokeMember(
                    propertyName,
                    BindingFlags.SetProperty,
                    null,
                    target,
                    new[] { value });
            }

            public object InvokeMethod(object target, string methodName, params object[] args)
            {
                return target.GetType().InvokeMember(
                    methodName,
                    BindingFlags.InvokeMethod,
                    null,
                    target,
                    args);
            }

            public object GetIndexedItem(object collection, int oneBasedIndex)
            {
                return collection.GetType().InvokeMember(
                    "Item",
                    BindingFlags.InvokeMethod | BindingFlags.GetProperty,
                    null,
                    collection,
                    new object[] { oneBasedIndex });
            }

            public void ReleaseComObject(object comObject)
            {
                if (comObject == null)
                {
                    return;
                }

                try
                {
                    if (Marshal.IsComObject(comObject))
                    {
                        Marshal.FinalReleaseComObject(comObject);
                    }
                }
                catch
                {
                    // 忽略已断开 RPC 的 RCW 释放异常
                }
            }

            public IList<int> SnapshotProcessIds(string processName)
            {
                var pids = new List<int>();
                if (string.IsNullOrWhiteSpace(processName))
                {
                    return pids;
                }

                try
                {
                    Process[] procs = Process.GetProcessesByName(processName);
                    if (procs == null)
                    {
                        return pids;
                    }

                    for (int i = 0; i < procs.Length; i++)
                    {
                        Process proc = procs[i];
                        if (proc == null)
                        {
                            continue;
                        }

                        try
                        {
                            pids.Add(proc.Id);
                        }
                        catch
                        {
                        }
                        finally
                        {
                            proc.Dispose();
                        }
                    }
                }
                catch
                {
                }

                return pids;
            }
        }
    }
}
