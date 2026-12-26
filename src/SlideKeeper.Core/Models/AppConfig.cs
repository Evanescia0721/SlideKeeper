// 定义应用程序主配置模型并支持 DataContract JSON 序列化
using System.Collections.Generic;
using System.Runtime.Serialization;

namespace SlideKeeper.Core.Models
{
    [DataContract]
    public class AppConfig
    {
        public const string DefaultLibraryRoot = @"D:\班级课件库";
        public const string FontScaleStandard = "Standard";
        public const string FontScaleLarge = "Large";
        public const string SkinThemeTeal = "Teal";
        public const string SkinThemeWarmPaper = "WarmPaper";
        public const string DefaultSkinTheme = SkinThemeTeal;

        internal static readonly string[] DefaultAllowedExtensions = new[]
        {
            ".ppt",
            ".pptx",
            ".pps",
            ".ppsx",
            ".pdf",
            ".doc",
            ".docx",
            ".hht",
            ".hhtx",
            ".enb",
            ".enbx",
            ".dps",
            ".wps",
            ".iwb",
            ".notebook",
            ".flipchart",
            ".flp"
        };

        private bool _enableDriveSweep;
        private bool _hasEnableDriveSweepField;
        private string _viewerFontScale;
        private bool _hasViewerFontScaleField;
        private bool _libraryDateRepairDone;
        private bool _hasLibraryDateRepairDoneField;
        private bool _desktopSweepNotified;
        private bool _hasDesktopSweepNotifiedField;
        private bool _driveSweepConfirmed;
        private bool _hasDriveSweepConfirmedField;
        private string _skinTheme;
        private bool _hasSkinThemeField;
        private List<string> _autoArchiveFolders;
        private bool _hasAutoArchiveFoldersField;

        [DataMember(Order = 1)]
        public string LibraryRoot { get; set; }

        [DataMember(Order = 2)]
        public List<string> QqWatchPaths { get; set; }

        [DataMember(Order = 3)]
        public int DesktopDelayHours { get; set; }

        [DataMember(Order = 4)]
        public string DesktopDailySweepTime { get; set; }

        [DataMember(Order = 5)]
        public int MaxFileSizeMB { get; set; }

        [DataMember(Order = 6)]
        public int DebounceSeconds { get; set; }

        [DataMember(Order = 7)]
        public List<string> AllowedExtensions { get; set; }

        [DataMember(Order = 8)]
        public List<string> IgnorePrefixes { get; set; }

        // 阶段2消费 WatchPaths 建立 FileSystemWatcher（需同时实现 FileSystemWatcher.Error 断线重连与轻量补扫）
        [DataMember(Order = 9)]
        public List<WatchPathEntry> WatchPaths { get; set; }

        [DataMember(Order = 10)]
        public bool FirstRunCompleted { get; set; }

        [DataMember(Order = 11)]
        public bool AutoStartEnabled { get; set; }

        [DataMember(Order = 12)]
        public bool EnableDriveSweep
        {
            get { return _enableDriveSweep; }
            set
            {
                _enableDriveSweep = value;
                _hasEnableDriveSweepField = true;
            }
        }

        internal bool HasEnableDriveSweepField
        {
            get { return _hasEnableDriveSweepField; }
        }

        [DataMember(Order = 13)]
        public string ViewerFontScale
        {
            get { return _viewerFontScale; }
            set
            {
                _viewerFontScale = NormalizeViewerFontScale(value);
                _hasViewerFontScaleField = !string.IsNullOrWhiteSpace(value);
            }
        }

        internal bool HasViewerFontScaleField
        {
            get { return _hasViewerFontScaleField; }
        }

        [DataMember(Order = 14)]
        public bool LibraryDateRepairDone
        {
            get { return _libraryDateRepairDone; }
            set
            {
                _libraryDateRepairDone = value;
                _hasLibraryDateRepairDoneField = true;
            }
        }

        internal bool HasLibraryDateRepairDoneField
        {
            get { return _hasLibraryDateRepairDoneField; }
        }

        [DataMember(Order = 15)]
        public bool DesktopSweepNotified
        {
            get { return _desktopSweepNotified; }
            set
            {
                _desktopSweepNotified = value;
                _hasDesktopSweepNotifiedField = true;
            }
        }

        internal bool HasDesktopSweepNotifiedField
        {
            get { return _hasDesktopSweepNotifiedField; }
        }

        [DataMember(Order = 16)]
        public bool DriveSweepConfirmed
        {
            get { return _driveSweepConfirmed; }
            set
            {
                _driveSweepConfirmed = value;
                _hasDriveSweepConfirmedField = true;
            }
        }

        internal bool HasDriveSweepConfirmedField
        {
            get { return _hasDriveSweepConfirmedField; }
        }

        [DataMember(Order = 17)]
        public string SkinTheme
        {
            get { return _skinTheme; }
            set
            {
                _skinTheme = NormalizeSkinTheme(value);
                _hasSkinThemeField = !string.IsNullOrWhiteSpace(value);
            }
        }

        internal bool HasSkinThemeField
        {
            get { return _hasSkinThemeField; }
        }

        [DataMember(Order = 18)]
        public List<string> AutoArchiveFolders
        {
            get { return _autoArchiveFolders; }
            set
            {
                _autoArchiveFolders = NormalizeAutoArchiveFolders(value);
                _hasAutoArchiveFoldersField = value != null;
            }
        }

        internal bool HasAutoArchiveFoldersField
        {
            get { return _hasAutoArchiveFoldersField; }
        }

        public static List<string> NormalizeAutoArchiveFolders(IEnumerable<string> folders)
        {
            var result = new List<string>();
            if (folders == null)
            {
                return result;
            }

            var seen = new HashSet<string>(System.StringComparer.OrdinalIgnoreCase);
            foreach (string raw in folders)
            {
                if (string.IsNullOrWhiteSpace(raw))
                {
                    continue;
                }

                string trimmed = raw.Trim();
                if (seen.Add(trimmed))
                {
                    result.Add(trimmed);
                }
            }

            return result;
        }

        public static string NormalizeSkinTheme(string value)
        {
            if (!string.IsNullOrWhiteSpace(value)
                && string.Equals(value.Trim(), SkinThemeWarmPaper, System.StringComparison.OrdinalIgnoreCase))
            {
                return SkinThemeWarmPaper;
            }

            return SkinThemeTeal;
        }

        public static string NormalizeViewerFontScale(string value)
        {
            if (!string.IsNullOrWhiteSpace(value)
                && string.Equals(value.Trim(), FontScaleLarge, System.StringComparison.OrdinalIgnoreCase))
            {
                return FontScaleLarge;
            }

            return FontScaleStandard;
        }

        public static bool IsLargeFontScale(string value)
        {
            return string.Equals(NormalizeViewerFontScale(value), FontScaleLarge, System.StringComparison.Ordinal);
        }

        public AppConfig()
        {
            ApplyDefaults();
            _hasEnableDriveSweepField = true;
            _hasViewerFontScaleField = true;
            _hasLibraryDateRepairDoneField = true;
            _hasDesktopSweepNotifiedField = true;
            _hasDriveSweepConfirmedField = true;
            _hasSkinThemeField = true;
            _hasAutoArchiveFoldersField = true;
        }

        [OnDeserializing]
        private void OnDeserializing(StreamingContext context)
        {
            // DataContract 反序列化不走构造函数，需显式预填默认值
            ApplyDefaults();
        }

        [OnDeserialized]
        private void OnDeserialized(StreamingContext context)
        {
            if (string.IsNullOrWhiteSpace(LibraryRoot))
            {
                LibraryRoot = DefaultLibraryRoot;
            }

            if (string.IsNullOrWhiteSpace(DesktopDailySweepTime))
            {
                DesktopDailySweepTime = "17:30";
            }

            if (QqWatchPaths == null)
            {
                QqWatchPaths = new List<string>();
            }

            if (AllowedExtensions == null)
            {
                AllowedExtensions = new List<string>();
            }

            if (IgnorePrefixes == null)
            {
                IgnorePrefixes = new List<string>();
            }

            if (WatchPaths == null)
            {
                WatchPaths = new List<WatchPathEntry>();
            }
            else
            {
                WatchPaths.RemoveAll(w => w == null || string.IsNullOrWhiteSpace(w.Path));
            }

            _viewerFontScale = NormalizeViewerFontScale(_viewerFontScale);
            _skinTheme = NormalizeSkinTheme(_skinTheme);
            _autoArchiveFolders = NormalizeAutoArchiveFolders(_autoArchiveFolders);
        }

        private void ApplyDefaults()
        {
            LibraryRoot = DefaultLibraryRoot;
            QqWatchPaths = new List<string> { "auto" };
            DesktopDelayHours = 24;
            DesktopDailySweepTime = "17:30";
            MaxFileSizeMB = 200;
            DebounceSeconds = 5;
            AllowedExtensions = new List<string>(DefaultAllowedExtensions);
            IgnorePrefixes = new List<string> { "~$", ".", "~" };
            // 保持为空以便反序列化旧配置时由 ConfigManager 按 QqWatchPaths 合成
            WatchPaths = new List<WatchPathEntry>();
            FirstRunCompleted = false;
            AutoStartEnabled = true;
            _enableDriveSweep = true;
            _hasEnableDriveSweepField = false;
            _viewerFontScale = FontScaleStandard;
            _hasViewerFontScaleField = false;
            _libraryDateRepairDone = false;
            _hasLibraryDateRepairDoneField = false;
            _desktopSweepNotified = false;
            _hasDesktopSweepNotifiedField = false;
            _driveSweepConfirmed = false;
            _hasDriveSweepConfirmedField = false;
            _skinTheme = DefaultSkinTheme;
            _hasSkinThemeField = false;
            _autoArchiveFolders = new List<string>();
            _hasAutoArchiveFoldersField = false;
        }
    }
}
