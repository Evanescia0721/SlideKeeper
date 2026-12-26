// 负责 config.json、rules.json、schedule.csv 的安全读取、原子写入与损坏回落恢复
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Text;
using SlideKeeper.Core.Models;

namespace SlideKeeper.Core
{
    /// <summary>
    /// 封装配置加载结果，包含主配置、规则配置与课表条目列表。
    /// </summary>
    public sealed class ConfigLoadResult
    {
        public AppConfig Config { get; }
        public RulesConfig Rules { get; }
        public List<ScheduleSlot> Schedule { get; }

        public ConfigLoadResult(AppConfig config, RulesConfig rules, List<ScheduleSlot> schedule)
        {
            Config = config;
            Rules = rules;
            Schedule = schedule;
        }
    }

    public static class ConfigManager
    {
        public const string ConfigFileName = "config.json";
        private const string RulesFileName = "rules.json";
        private const string ScheduleFileName = "schedule.csv";
        private static readonly Encoding Utf8NoBom = new UTF8Encoding(false);

        public static ConfigLoadResult LoadOrCreateDefaults(string configDir)
        {
            if (string.IsNullOrWhiteSpace(configDir))
            {
                return new ConfigLoadResult(CreateDefaultAppConfig(), CreateDefaultRulesConfig(), CreateDefaultSchedule());
            }

            try
            {
                if (!Directory.Exists(configDir))
                {
                    Directory.CreateDirectory(configDir);
                }
            }
            catch (Exception ex)
            {
                Trace.TraceWarning("ConfigManager 创建配置目录失败，回落内存默认值: " + ex.Message);
                return new ConfigLoadResult(CreateDefaultAppConfig(), CreateDefaultRulesConfig(), CreateDefaultSchedule());
            }

            string configPath = Path.Combine(configDir, ConfigFileName);
            string rulesPath = Path.Combine(configDir, RulesFileName);
            string schedulePath = Path.Combine(configDir, ScheduleFileName);

            AppConfig appConfig = LoadOrCreateJson(configPath, CreateDefaultAppConfig);
            SynthesizeWatchPathsIfEmpty(appConfig);
            List<string> addedExtensions = MergeMissingAllowedExtensions(appConfig);
            bool addedDriveSweep = MergeMissingDriveSweepDefault(appConfig);
            bool addedViewerFontScale = MergeMissingViewerFontScaleDefault(appConfig);
            bool addedLibraryDateRepairDone = MergeMissingLibraryDateRepairDoneDefault(appConfig);
            bool addedDesktopSweepNotified = MergeMissingDesktopSweepNotifiedDefault(appConfig);
            bool hadLegacyConfirmedDriveSweep = appConfig.DriveSweepConfirmed;
            bool addedDriveSweepConfirmed = MergeMissingDriveSweepConfirmedDefault(appConfig);
            bool addedSkinTheme = MergeMissingSkinThemeDefault(appConfig);
            bool addedAutoArchiveFolders = MergeMissingAutoArchiveFoldersDefault(appConfig);
            if (addedExtensions.Count > 0 || addedDriveSweep || addedViewerFontScale || addedLibraryDateRepairDone || addedDesktopSweepNotified || addedDriveSweepConfirmed || addedSkinTheme || addedAutoArchiveFolders)
            {
                TrySaveJsonAtomic(configPath, appConfig);
                if (addedExtensions.Count > 0)
                {
                    Trace.TraceInformation("ConfigManager 已为旧 config.json 自动补齐默认扩展名: " + string.Join(", ", addedExtensions));
                }

                if (addedDriveSweep)
                {
                    Trace.TraceInformation("ConfigManager 已为旧 config.json 自动补齐默认配置项: EnableDriveSweep=true");
                }

                if (addedViewerFontScale)
                {
                    Trace.TraceInformation("ConfigManager 已为旧 config.json 自动补齐默认配置项: ViewerFontScale=Standard");
                }

                if (addedLibraryDateRepairDone)
                {
                    Trace.TraceInformation("ConfigManager 已为旧 config.json 自动补齐默认配置项: LibraryDateRepairDone=false");
                }

                if (addedDesktopSweepNotified)
                {
                    Trace.TraceInformation("ConfigManager 已为旧 config.json 自动补齐默认配置项: DesktopSweepNotified=false");
                }

                if (addedDriveSweepConfirmed)
                {
                    Trace.TraceInformation(hadLegacyConfirmedDriveSweep
                        ? "ConfigManager 已将旧 config.json 的 DriveSweepConfirmed=true 迁移清零为 false"
                        : "ConfigManager 已为旧 config.json 自动补齐默认配置项: DriveSweepConfirmed=false");
                }

                if (addedSkinTheme)
                {
                    Trace.TraceInformation("ConfigManager 已为旧 config.json 自动补齐默认配置项: SkinTheme=" + AppConfig.DefaultSkinTheme);
                }

                if (addedAutoArchiveFolders)
                {
                    Trace.TraceInformation("ConfigManager 已为旧 config.json 自动补齐默认配置项: AutoArchiveFolders=[]");
                }
            }

            RulesConfig rulesConfig = LoadOrCreateRules(rulesPath);
            List<ScheduleSlot> schedule = LoadOrCreateSchedule(schedulePath);

            return new ConfigLoadResult(appConfig, rulesConfig, schedule);
        }

        public static bool SaveAppConfig(string configDir, AppConfig config)
        {
            if (string.IsNullOrWhiteSpace(configDir) || config == null)
            {
                return false;
            }

            try
            {
                string trimmedDir = configDir.Trim();
                string root = Path.GetPathRoot(trimmedDir);
                if (string.IsNullOrEmpty(root) || !Directory.Exists(root))
                {
                    Trace.TraceWarning("ConfigManager 保存配置跳过，目标盘符不存在: " + trimmedDir);
                    return false;
                }

                if (!Directory.Exists(trimmedDir))
                {
                    Directory.CreateDirectory(trimmedDir);
                }

                string configPath = Path.Combine(trimmedDir, ConfigFileName);
                return TrySaveJsonAtomic(configPath, config);
            }
            catch (Exception ex)
            {
                Trace.TraceWarning("ConfigManager 保存 config.json 失败 (" + configDir + "): " + ex.Message);
                return false;
            }
        }

        private static RulesConfig LoadOrCreateRules(string rulesPath)
        {
            RulesConfig loaded = LoadOrCreateJson(rulesPath, CreateDefaultRulesConfig);
            if (loaded != null && loaded.Version < RulesConfig.LatestVersion)
            {
                if (!TryBackupLegacyRulesFile(rulesPath, loaded.Version))
                {
                    Trace.TraceWarning("ConfigManager 备份旧版 rules.json 失败，已中止升级并保留原规则 (" + rulesPath + ")");
                    return loaded;
                }

                RulesConfig upgraded = CreateDefaultRulesConfig();
                TrySaveJsonAtomic(rulesPath, upgraded);
                return upgraded;
            }

            return loaded;
        }

        private static T LoadOrCreateJson<T>(string filePath, Func<T> createDefault) where T : class
        {
            if (!File.Exists(filePath))
            {
                T created = createDefault();
                TrySaveJsonAtomic(filePath, created);
                return created;
            }

            try
            {
                using (var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    if (fs.Length == 0)
                    {
                        throw new SerializationException("JSON 配置文件为空。");
                    }

                    var serializer = new DataContractJsonSerializer(typeof(T));
                    T loaded = serializer.ReadObject(fs) as T;
                    if (loaded == null)
                    {
                        throw new SerializationException("JSON 反序列化结果为 null。");
                    }

                    return loaded;
                }
            }
            catch (Exception ex)
            {
                Trace.TraceWarning("ConfigManager 解析失败，备份并回落默认配置 (" + filePath + "): " + ex.Message);
                TryBackupBadFile(filePath);
                T fallback = createDefault();
                TrySaveJsonAtomic(filePath, fallback);
                return fallback;
            }
        }

        private static bool TrySaveJsonAtomic<T>(string targetPath, T value)
        {
            return JsonFileHelper.TrySaveJsonAtomic(targetPath, value);
        }

        private static List<ScheduleSlot> LoadOrCreateSchedule(string filePath)
        {
            if (!File.Exists(filePath))
            {
                List<ScheduleSlot> defaults = CreateDefaultSchedule();
                TrySaveScheduleAtomic(filePath, defaults);
                return defaults;
            }

            try
            {
                var slots = new List<ScheduleSlot>();
                using (var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                using (var reader = new StreamReader(fs, Utf8NoBom, true))
                {
                    bool headerHandled = false;
                    string rawLine;
                    while ((rawLine = reader.ReadLine()) != null)
                    {
                        string line = rawLine.Trim();
                        if (line.Length == 0 || line.StartsWith("#", StringComparison.Ordinal))
                        {
                            continue;
                        }

                        if (!headerHandled && IsScheduleHeader(line))
                        {
                            headerHandled = true;
                            continue;
                        }

                        ScheduleSlot slot;
                        if (TryParseScheduleLine(line, out slot))
                        {
                            slots.Add(slot);
                        }
                    }
                }

                return slots;
            }
            catch (Exception ex)
            {
                Trace.TraceWarning("ConfigManager 读取课表失败，备份并回落默认课表 (" + filePath + "): " + ex.Message);
                TryBackupBadFile(filePath);
                List<ScheduleSlot> fallback = CreateDefaultSchedule();
                TrySaveScheduleAtomic(filePath, fallback);
                return fallback;
            }
        }

        private static bool IsScheduleHeader(string line)
        {
            string[] parts = line.Split(',');
            if (parts.Length < 4)
            {
                return false;
            }

            return string.Equals(parts[0].Trim(), "DayOfWeek", StringComparison.OrdinalIgnoreCase)
                && string.Equals(parts[1].Trim(), "StartTime", StringComparison.OrdinalIgnoreCase)
                && string.Equals(parts[2].Trim(), "EndTime", StringComparison.OrdinalIgnoreCase)
                && string.Equals(parts[3].Trim(), "Subject", StringComparison.OrdinalIgnoreCase);
        }

        private static bool TryParseScheduleLine(string line, out ScheduleSlot slot)
        {
            slot = null;
            string[] parts = line.Split(',');
            if (parts.Length != 4)
            {
                return false;
            }

            int day;
            if (!int.TryParse(parts[0].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out day)
                || day < 1 || day > 7)
            {
                return false;
            }

            TimeSpan startTime;
            TimeSpan endTime;
            if (!TryParseTimeHm(parts[1].Trim(), out startTime)
                || !TryParseTimeHm(parts[2].Trim(), out endTime))
            {
                return false;
            }

            if (endTime <= startTime)
            {
                return false;
            }

            string subject = parts[3].Trim();
            if (string.IsNullOrWhiteSpace(subject))
            {
                return false;
            }

            slot = new ScheduleSlot
            {
                DayOfWeek = day,
                StartTime = startTime,
                EndTime = endTime,
                Subject = subject
            };
            return true;
        }

        private static bool TryParseTimeHm(string text, out TimeSpan time)
        {
            string[] formats = new[] { @"hh\:mm", @"h\:mm" };
            if (TimeSpan.TryParseExact(text, formats, CultureInfo.InvariantCulture, out time))
            {
                return time >= TimeSpan.Zero && time < TimeSpan.FromDays(1);
            }

            return false;
        }

        private static void TrySaveScheduleAtomic(string targetPath, List<ScheduleSlot> slots)
        {
            string tmpPath = targetPath + ".tmp";
            try
            {
                using (var fs = new FileStream(tmpPath, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    using (var writer = new StreamWriter(fs, Utf8NoBom, 4096, true))
                    {
                        writer.WriteLine("# SlideKeeper 课表模板 (DayOfWeek: 1=周一..7=周日, 时间格式: HH:mm)");
                        writer.WriteLine("DayOfWeek,StartTime,EndTime,Subject");
                        if (slots != null)
                        {
                            foreach (ScheduleSlot slot in slots)
                            {
                                if (slot == null)
                                {
                                    continue;
                                }

                                writer.WriteLine(string.Format(
                                    CultureInfo.InvariantCulture,
                                    "{0},{1:hh\\:mm},{2:hh\\:mm},{3}",
                                    slot.DayOfWeek,
                                    slot.StartTime,
                                    slot.EndTime,
                                    slot.Subject));
                            }
                        }

                        writer.Flush();
                    }

                    fs.Flush(true);
                }

                ReplaceOrMoveTempFile(tmpPath, targetPath);
            }
            catch (Exception ex)
            {
                Trace.TraceWarning("ConfigManager 原子写入课表失败 (" + targetPath + "): " + ex.Message);
                TryDeleteQuietly(tmpPath);
            }
        }

        private static void ReplaceOrMoveTempFile(string tmpPath, string targetPath)
        {
            if (File.Exists(targetPath))
            {
                File.Replace(tmpPath, targetPath, null);
            }
            else
            {
                File.Move(tmpPath, targetPath);
            }
        }

        private static bool TryBackupLegacyRulesFile(string rulesPath, int legacyVersion)
        {
            try
            {
                if (!File.Exists(rulesPath))
                {
                    return true;
                }

                // 缺失版本号或 v1 统一备份为 .v1.bak；v2 备份为 .v2.bak，兼容历史升级与后续版本演进
                int normalizedVersion = legacyVersion <= 1 ? 1 : legacyVersion;
                string bakPath = rulesPath + ".v" + normalizedVersion.ToString(CultureInfo.InvariantCulture) + ".bak";
                if (Directory.Exists(bakPath))
                {
                    Trace.TraceWarning("ConfigManager 备份旧版 rules.json 失败 (" + rulesPath + "): 备份路径被目录占用 (" + bakPath + ")");
                    return false;
                }

                File.Copy(rulesPath, bakPath, true);
                if (!File.Exists(bakPath))
                {
                    Trace.TraceWarning("ConfigManager 备份旧版 rules.json 失败 (" + rulesPath + "): 备份文件未落盘 (" + bakPath + ")");
                    return false;
                }

                return true;
            }
            catch (Exception ex)
            {
                Trace.TraceWarning("ConfigManager 备份旧版 rules.json 失败 (" + rulesPath + "): " + ex.Message);
                return false;
            }
        }

        private static void TryBackupBadFile(string filePath)
        {
            try
            {
                if (!File.Exists(filePath))
                {
                    return;
                }

                string badPath = filePath + ".bad";
                if (File.Exists(badPath))
                {
                    File.Delete(badPath);
                }

                File.Move(filePath, badPath);
            }
            catch (Exception ex)
            {
                Trace.TraceWarning("ConfigManager 备份损坏配置失败 (" + filePath + "): " + ex.Message);
            }
        }

        private static void TryDeleteQuietly(string path)
        {
            try
            {
                if (File.Exists(path))
                {
                    File.Delete(path);
                }
            }
            catch
            {
                // 临时文件清理失败不向上抛出
            }
        }

        internal static AppConfig CreateDefaultAppConfig()
        {
            var config = new AppConfig();
            SynthesizeWatchPathsIfEmpty(config);
            return config;
        }

        internal static List<string> MergeMissingAllowedExtensions(AppConfig config)
        {
            var added = new List<string>();
            if (config == null)
            {
                return added;
            }

            var normalizedList = new List<string>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            if (config.AllowedExtensions != null)
            {
                for (int i = 0; i < config.AllowedExtensions.Count; i++)
                {
                    string raw = config.AllowedExtensions[i];
                    if (string.IsNullOrWhiteSpace(raw))
                    {
                        continue;
                    }

                    string normalized = raw.Trim().ToLowerInvariant();
                    if (!normalized.StartsWith(".", StringComparison.Ordinal))
                    {
                        normalized = "." + normalized;
                    }

                    if (seen.Add(normalized))
                    {
                        normalizedList.Add(normalized);
                    }
                }
            }

            string[] defaults = AppConfig.DefaultAllowedExtensions;
            for (int i = 0; i < defaults.Length; i++)
            {
                string defExt = defaults[i];
                if (seen.Add(defExt))
                {
                    normalizedList.Add(defExt);
                    added.Add(defExt);
                }
            }

            config.AllowedExtensions = normalizedList;
            return added;
        }

        internal static bool MergeMissingDriveSweepDefault(AppConfig config)
        {
            if (config == null || config.HasEnableDriveSweepField)
            {
                return false;
            }

            config.EnableDriveSweep = true;
            return true;
        }

        internal static bool MergeMissingViewerFontScaleDefault(AppConfig config)
        {
            if (config == null || config.HasViewerFontScaleField)
            {
                return false;
            }

            config.ViewerFontScale = AppConfig.FontScaleStandard;
            return true;
        }

        internal static bool MergeMissingLibraryDateRepairDoneDefault(AppConfig config)
        {
            if (config == null || config.HasLibraryDateRepairDoneField)
            {
                return false;
            }

            config.LibraryDateRepairDone = false;
            return true;
        }

        internal static bool MergeMissingDesktopSweepNotifiedDefault(AppConfig config)
        {
            if (config == null || config.HasDesktopSweepNotifiedField)
            {
                return false;
            }

            config.DesktopSweepNotified = false;
            return true;
        }

        internal static bool MergeMissingDriveSweepConfirmedDefault(AppConfig config)
        {
            if (config == null)
            {
                return false;
            }

            if (config.HasDriveSweepConfirmedField && !config.DriveSweepConfirmed)
            {
                return false;
            }

            config.DriveSweepConfirmed = false;
            return true;
        }

        internal static bool MergeMissingSkinThemeDefault(AppConfig config)
        {
            if (config == null || config.HasSkinThemeField)
            {
                return false;
            }

            config.SkinTheme = AppConfig.DefaultSkinTheme;
            return true;
        }

        internal static bool MergeMissingAutoArchiveFoldersDefault(AppConfig config)
        {
            if (config == null || config.HasAutoArchiveFoldersField)
            {
                return false;
            }

            config.AutoArchiveFolders = new List<string>();
            return true;
        }

        // 若配置未显式指定 WatchPaths，则从旧版 QqWatchPaths 合成（供阶段2 FileSystemWatcher 消费）
        internal static void SynthesizeWatchPathsIfEmpty(AppConfig config)
        {
            if (config == null)
            {
                return;
            }

            if (config.WatchPaths == null)
            {
                config.WatchPaths = new List<WatchPathEntry>();
            }
            else
            {
                config.WatchPaths.RemoveAll(w => w == null || string.IsNullOrWhiteSpace(w.Path));
            }

            if (config.WatchPaths.Count > 0 || config.QqWatchPaths == null)
            {
                return;
            }

            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string rawPath in config.QqWatchPaths)
            {
                if (string.IsNullOrWhiteSpace(rawPath))
                {
                    continue;
                }

                string trimmed = rawPath.Trim();
                if (!seen.Add(trimmed))
                {
                    continue;
                }

                bool isAuto = string.Equals(trimmed, "auto", StringComparison.OrdinalIgnoreCase);
                bool includeSubdirs = isAuto || ShouldIncludeSubdirectoriesForPath(trimmed);

                config.WatchPaths.Add(new WatchPathEntry
                {
                    Path = isAuto ? "auto" : trimmed,
                    IncludeSubdirectories = includeSubdirs
                });
            }
        }

        private static bool ShouldIncludeSubdirectoriesForPath(string path)
        {
            string[] segments = path.Split(new[] { '\\', '/' }, StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < segments.Length; i++)
            {
                if (string.Equals(segments[i], "nt_qq", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(segments[i], "FileRecv", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(segments[i], "Recv", StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }

            return false;
        }

        internal static RulesConfig CreateDefaultRulesConfig()
        {
            return new RulesConfig
            {
                Version = RulesConfig.LatestVersion,
                Subjects = new List<SubjectRule>
                {
                    new SubjectRule
                    {
                        Name = "语文",
                        ColorHex = "#FB8C00",
                        Keywords = new List<string>
                        {
                            "语文", "古诗", "文言文", "古文", "实词", "虚词", "诗词", "诗歌鉴赏", "散文", "小说", "作文", "议论文",
                            "记叙文", "现代文", "名著", "红楼梦", "乡土中国", "论语", "孟子", "庄子", "史记", "离骚", "琵琶行", "蜀道难",
                            "登高", "念奴娇", "声声慢", "师说", "劝学", "赤壁赋", "滕王阁序", "陈情表", "项脊轩志", "兰亭集序", "祝福", "雷雨",
                            "窦娥冤", "字音", "字形", "成语", "病句", "语用", "语言文字运用", "文学常识", "早读", "沁园春", "百合花", "哦香雪",
                            "红烛", "稻菽", "芣苢", "插秧歌", "短歌行", "归园田居", "梦游天姥", "荷塘月色", "故都的秋", "我与地坛", "登泰山记",
                            "词语积累", "家乡文化", "庖丁解牛", "烛之武", "鸿门宴", "哈姆莱特", "青蒿素", "中国建筑的特征", "说木叶", "谏逐客书",
                            "与妻书", "林教头", "装在套子里的人", "促织", "变形记", "谏太宗十思疏", "答司马谏议书", "阿房宫赋", "六国论", "登岳阳楼",
                            "桂枝香", "将进酒", "春江花月夜", "无衣", "论语十二章", "大学之道", "五石之瓠", "兼爱", "大卫科波菲尔", "复活",
                            "老人与海", "百年孤独", "逻辑的力量", "记念刘和珍君", "包身工", "荷花淀", "小二黑结婚", "党费", "屈原列传", "苏武传",
                            "过秦论", "伶官传序", "玩偶之家", "致大海", "锦瑟", "书愤", "氓", "孔雀东南飞", "蜀相", "望海潮", "扬州慢",
                            "阿Q正传", "边城", "大堰河", "再别康桥", "茶馆", "归去来兮辞", "种树郭橐驼传", "石钟山记", "自然选择的证明", "宇宙的边疆",
                            "拿来主义", "反对党八股", "整本书阅读"
                        }
                    },
                    new SubjectRule
                    {
                        Name = "数学",
                        ColorHex = "#E53935",
                        Keywords = new List<string>
                        {
                            "数学", "函数", "导数", "三角函数", "向量", "数列", "不等式", "立体几何", "解析几何", "圆锥曲线", "椭圆", "双曲线",
                            "抛物线", "直线与圆", "概率", "概率统计", "统计案例", "排列组合", "二项式", "复数", "集合", "逻辑用语", "极坐标",
                            "参数方程", "幂函数", "指数函数", "对数函数", "诱导公式", "恒等变换", "正弦定理", "余弦定理", "空间向量", "异面直线",
                            "二面角", "外接球", "分布列", "正态分布", "回归分析", "压轴题", "充分条件", "必要条件", "充要条件", "全称量词",
                            "基本不等式", "单调性", "奇偶性", "函数零点", "平面向量", "解三角形", "虚数", "复平面", "随机抽样", "百分位数",
                            "随机事件", "古典概型", "空间直角坐标系", "直线方程", "圆的方程", "倾斜角", "斜率", "等差数列", "等比数列", "数学归纳法",
                            "计数原理", "超几何分布", "相关系数", "列联表", "独立性检验", "三角恒等变换", "正弦函数"
                        }
                    },
                    new SubjectRule
                    {
                        Name = "英语",
                        ColorHex = "#1E88E5",
                        Keywords = new List<string>
                        {
                            "英语", "English", "语法", "词汇", "单词", "短语", "完形", "七选五", "语法填空", "短文改错", "读后续写",
                            "应用文", "听力", "定语从句", "名词性从句", "状语从句", "非谓语", "虚拟语气", "倒装", "强调句", "时态", "语态",
                            "情态动词", "阅读理解", "派生词", "Unit", "Module", "Reading", "Grammar", "Vocabulary", "Writing",
                            "Listening", "自然灾害", "野生动物", "文化遗产", "肢体语言", "急救", "科幻", "太空探索", "饮食文化", "国家公园",
                            "杂交水稻", "跨文化", "留学", "职业规划", "智能家居", "主题公园", "多元文化", "heritage", "wildlife",
                            "disasters", "first aid", "science fiction", "body language", "festivals",
                            "astronaut", "environmental protection"
                        }
                    },
                    new SubjectRule
                    {
                        Name = "物理",
                        ColorHex = "#8E24AA",
                        Keywords = new List<string>
                        {
                            "物理", "力学", "运动学", "匀变速", "自由落体", "平抛", "圆周运动", "万有引力", "天体", "功和能", "动能定理",
                            "机械能", "动量", "冲量", "碰撞", "弹簧", "板块模型", "传送带", "电场", "电势", "电容", "恒定电流", "欧姆定律",
                            "闭合电路", "磁场", "安培力", "洛伦兹力", "电磁感应", "法拉第", "楞次定律", "交变电流", "变压器", "远距离输电", "热学",
                            "分子动理论", "理想气体", "机械波", "光学", "折射", "干涉", "衍射", "原子物理", "光电效应", "波粒二象性", "核反应",
                            "受力分析", "牛顿", "力学实验", "电学实验", "电阻", "电阻率", "质点", "参考系", "位移", "加速度", "匀变速直线运动",
                            "弹力", "摩擦力", "力的合成", "共点力", "超重失重", "抛体运动", "向心力", "向心加速度", "动能", "重力势能", "库仑定律",
                            "电场强度", "电势差", "电容器", "串联电路", "并联电路", "多用电表", "电动势", "内阻", "磁感线", "磁通量", "动量定理",
                            "动量守恒", "简谐运动", "单摆", "共振", "多普勒效应", "全反射", "双缝干涉", "电磁振荡", "电磁波谱", "传感器", "油膜法",
                            "热力学", "氢原子光谱", "黑体辐射", "原子核", "核裂变", "核聚变", "衰变", "质谱仪", "回旋加速器", "涡流", "自感",
                            "互感"
                        }
                    },
                    new SubjectRule
                    {
                        Name = "化学",
                        ColorHex = "#00897B",
                        Keywords = new List<string>
                        {
                            "化学", "物质的量", "摩尔", "离子反应", "氧化还原", "元素周期表", "元素周期律", "化学键", "反应热", "焓变", "盖斯定律",
                            "反应速率", "化学平衡", "勒夏特列", "电离平衡", "水解平衡", "沉淀溶解", "溶度积", "原电池", "电解池", "电化学",
                            "有机化学", "烷烃", "烯烃", "炔烃", "苯", "醇", "酚", "醛", "羧酸", "酯", "高分子", "同分异构", "官能团",
                            "晶体", "杂化轨道", "工业流程", "化学实验", "滴定", "配平", "方程式", "物质的分类", "物质的量浓度", "配制溶液",
                            "铁及其化合物", "合金", "二氧化硫", "氨气", "硝酸", "硫酸", "无机非金属", "乙烯", "乙醇", "乙酸", "基本营养物质",
                            "绿色化学", "热化学方程式", "平衡移动", "盐类水解", "溶液pH", "金属腐蚀", "电子排布", "电离能", "电负性", "共价键",
                            "分子间作用力", "晶胞", "分子晶体", "离子晶体", "同分异构体", "芳香烃", "卤代烃"
                        }
                    },
                    new SubjectRule
                    {
                        Name = "生物",
                        ColorHex = "#43A047",
                        Keywords = new List<string>
                        {
                            "生物", "细胞", "核酸", "细胞器", "细胞膜", "细胞核", "跨膜运输", "酶", "ATP", "细胞呼吸", "光合作用",
                            "细胞增殖", "有丝分裂", "减数分裂", "遗传", "孟德尔", "伴性遗传", "DNA", "RNA", "基因", "中心法则", "基因突变",
                            "基因重组", "染色体", "育种", "生物进化", "内环境", "稳态", "神经调节", "反射弧", "突触", "体液调节", "激素",
                            "免疫调节", "植物激素", "生长素", "种群", "群落", "生态系统", "能量流动", "物质循环", "发酵", "基因工程", "细胞工程",
                            "胚胎工程", "生物实验", "细胞学说", "被动运输", "主动运输", "胞吞", "胞吐", "活化能", "细胞分化", "细胞衰老",
                            "分离定律", "自由组合定律", "受精作用", "遗传物质", "转录", "翻译", "表观遗传", "染色体变异", "人类遗传病", "自然选择",
                            "协同进化", "生物多样性", "血糖调节", "内分泌", "体液免疫", "细胞免疫", "过敏", "种群密度", "标记重捕法", "种间关系",
                            "生态位", "信息传递", "生态足迹", "生态工程", "传统发酵", "微生物培养", "果酒", "果醋", "腐乳", "植物组织培养",
                            "动物细胞培养", "单克隆抗体", "限制酶", "基因表达载体", "PCR", "蛋白质工程", "转基因", "蛋白质", "糖类"
                        }
                    },
                    new SubjectRule
                    {
                        Name = "历史",
                        ColorHex = "#6D4C41",
                        Keywords = new List<string>
                        {
                            "历史", "史纲", "中外历史纲要", "朝代", "夏商周", "分封制", "宗法制", "秦汉", "郡县制", "隋唐", "科举制",
                            "三省六部", "宋元", "明清", "内阁", "军机处", "鸦片战争", "太平天国", "洋务运动", "甲午", "戊戌变法", "辛亥革命",
                            "新文化运动", "五四运动", "抗日战争", "解放战争", "改革开放", "古希腊", "古罗马", "文艺复兴", "宗教改革", "启蒙运动",
                            "新航路", "工业革命", "资本主义", "社会主义", "苏联", "一战", "二战", "冷战", "多极化", "全球化", "史料",
                            "中华文明起源", "早期国家", "春秋战国", "秦统一", "汉武帝", "三国", "两晋", "南北朝", "民族交融", "隋唐盛世",
                            "五代十国", "康乾", "义和团", "孙中山", "北洋军阀", "井冈山", "长征", "九一八", "七七事变", "全面抗战", "三大改造",
                            "大跃进", "罗马帝国", "中世纪", "阿拉伯", "玛雅", "印加", "哥伦布", "殖民扩张", "法国大革命", "蒸汽机", "世界殖民体系",
                            "拉美独立", "凡尔赛", "十月革命", "甘地", "雅尔塔", "东欧", "万隆会议", "不结盟", "美苏争霸", "经济全球化", "中央集权",
                            "察举", "九品中正", "文官制度", "唐律", "朝贡", "威斯特伐利亚", "布雷顿森林", "金本位", "赋税", "两税法", "一条鞭法",
                            "摊丁入亩", "户籍制度", "工厂制度", "丝绸之路", "黑奴贸易", "文化传承"
                        }
                    },
                    new SubjectRule
                    {
                        Name = "地理",
                        ColorHex = "#00ACC1",
                        Keywords = new List<string>
                        {
                            "地理", "经纬网", "等高线", "地球运动", "自转", "公转", "昼夜长短", "太阳高度", "热力环流", "三圈环流", "气压带",
                            "风带", "季风", "锋面", "气旋", "反气旋", "气候", "水循环", "洋流", "厄尔尼诺", "拉尼娜", "地质作用", "板块构造",
                            "六大板块", "地貌", "喀斯特", "丹霞", "雅丹", "植被", "土壤", "人口", "城镇化", "城市化", "农业区位", "工业区位",
                            "区域发展", "生态环境", "资源枯竭", "产业转移", "流域", "大气受热", "大气运动", "海水性质", "海水运动", "河流地貌",
                            "风沙地貌", "气象灾害", "地质灾害", "防灾减灾", "人口分布", "人口迁移", "人口容量", "城乡景观", "服务业区位",
                            "交通运输布局", "人地协调", "可持续发展", "自转公转", "正午太阳高度", "内外力作用", "构造地貌", "天气系统", "陆地水体",
                            "海气相互作用", "自然环境整体性", "地域差异性", "地域分异", "生态脆弱区", "资源枯竭型城市", "城市辐射功能", "流域协调发展",
                            "资源跨区域调配", "能源安全", "粮食安全", "海洋空间资源", "环境安全", "生态文明"
                        }
                    },
                    new SubjectRule
                    {
                        Name = "政治",
                        ColorHex = "#D81B60",
                        Keywords = new List<string>
                        {
                            "政治", "思想政治", "哲学", "马克思主义", "唯物论", "辩证法", "认识论", "唯物史观", "价值观", "传统文化", "民族精神",
                            "市场经济", "宏观调控", "分配制度", "财政", "税收", "生产力", "生产关系", "党的领导", "人民当家作主", "依法治国",
                            "人大", "政协", "宪法", "国际社会", "联合国", "人类命运共同体", "逻辑与思维", "法律与生活", "民事权利", "合同", "侵权",
                            "婚姻家庭", "科学社会主义", "空想社会主义", "新民主主义革命", "社会主义改造", "邓小平理论", "中国梦", "伟大复兴",
                            "生产资料所有制", "公有制", "非公有制", "两个毫不动摇", "基本经济制度", "社会主义市场经济体制", "资源配置", "新发展理念",
                            "高质量发展", "现代化经济体系", "新发展格局", "个人收入分配", "按劳分配", "社会保障", "共同富裕", "党的先进性", "以人民为中心",
                            "党的全面领导", "全面从严治党", "人民民主专政", "国体", "政体", "人民代表大会制度", "根本政治制度", "基本政治制度", "多党合作",
                            "政治协商", "基层群众自治", "法治国家", "法治政府", "法治社会", "科学立法", "严格执法", "公正司法", "全民守法",
                            "哲学基本问题", "世界观", "方法论", "唯物主义", "唯心主义", "实事求是", "唯物辩证法", "联系观", "发展观", "矛盾",
                            "对立统一", "实践", "真理", "历史唯物主义", "社会存在", "社会意识", "人民群众", "价值判断", "价值选择", "人生价值",
                            "中华优秀传统文化", "创造性转化", "文化多样性", "文化自信", "文化强国", "社会主义核心价值观", "国家结构形式", "单一制",
                            "联邦制", "世界多极化", "国际关系", "国家利益", "和平与发展", "时代主题", "独立自主", "跨国公司", "对外开放", "国际组织",
                            "欧盟", "亚太经合组织", "金砖国家", "上海合作组织", "亚投行", "民法", "人身权利", "财产权", "物权", "知识产权",
                            "违约责任", "侵权责任", "相邻关系", "继承", "法定继承", "遗嘱", "劳动合同", "劳动权益", "公平竞争", "诚信经营",
                            "依法纳税", "不正当竞争", "调解", "仲裁", "三大诉讼", "诉讼", "证据", "同一律", "矛盾律", "排中律", "概念", "判断",
                            "演绎推理", "三段论", "归纳推理", "类比推理", "质量互变", "量变质变", "辩证否定", "创新思维", "联想思维", "发散思维",
                            "聚合思维", "逆向思维", "超前思维"
                        }
                    },
                    new SubjectRule
                    {
                        Name = "班级与综合",
                        ColorHex = "#607D8B",
                        Keywords = new List<string>
                        {
                            "理综", "文综", "理科综合", "文科综合", "班会", "座位表", "值日表", "成绩", "家长会", "通知", "运动会", "黑板报",
                            "安全教育"
                        }
                    }
                },
                AnswerKeywords = new List<string>
                {
                    "答案", "参考答案", "标准答案", "解析", "详解", "评分标准", "试题分析", "answer"
                }
            };
        }

        internal static List<ScheduleSlot> CreateDefaultSchedule()
        {
            var slots = new List<ScheduleSlot>();
            string[][] weekdaySubjects = new[]
            {
                new[] { "语文", "数学", "英语", "物理", "化学", "生物" },
                new[] { "数学", "英语", "语文", "历史", "地理", "物理" },
                new[] { "英语", "语文", "数学", "化学", "政治", "生物" },
                new[] { "物理", "数学", "语文", "英语", "地理", "历史" },
                new[] { "数学", "语文", "英语", "政治", "物理", "化学" }
            };

            TimeSpan[] starts = new[]
            {
                new TimeSpan(8, 0, 0),
                new TimeSpan(8, 55, 0),
                new TimeSpan(10, 0, 0),
                new TimeSpan(10, 55, 0),
                new TimeSpan(14, 0, 0),
                new TimeSpan(14, 55, 0)
            };

            TimeSpan[] ends = new[]
            {
                new TimeSpan(8, 45, 0),
                new TimeSpan(9, 40, 0),
                new TimeSpan(10, 45, 0),
                new TimeSpan(11, 40, 0),
                new TimeSpan(14, 45, 0),
                new TimeSpan(15, 40, 0)
            };

            for (int day = 1; day <= 5; day++)
            {
                string[] subjects = weekdaySubjects[day - 1];
                for (int i = 0; i < starts.Length; i++)
                {
                    slots.Add(new ScheduleSlot
                    {
                        DayOfWeek = day,
                        StartTime = starts[i],
                        EndTime = ends[i],
                        Subject = subjects[i]
                    });
                }
            }

            return slots;
        }
    }
}
