// 提供桌面与开机自启快捷方式(.lnk)路径拼装、手写 COM IShellLinkW/IPersistFile 创建及首次运行自动化逻辑
using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
using SlideKeeper.Core.Models;

namespace SlideKeeper.Core
{
    public enum ShortcutKind
    {
        Desktop = 0,
        AutoStart = 1
    }

    public sealed class ShortcutSpec
    {
        public string ShortcutFileName { get; set; }
        public string TargetPath { get; set; }
        public string WorkingDirectory { get; set; }
        public string Arguments { get; set; }
        public string IconPath { get; set; }
        public int IconIndex { get; set; }
        public string Description { get; set; }

        public ShortcutSpec()
        {
            ShortcutFileName = ShortcutHelper.ShortcutFileName;
            TargetPath = string.Empty;
            WorkingDirectory = string.Empty;
            Arguments = string.Empty;
            IconPath = string.Empty;
            Description = string.Empty;
        }
    }

    public static class ShortcutHelper
    {
        public const string ShortcutFileName = "课件管家.lnk";
        public const string LegacyShortcutFileName = "SlideKeeper.lnk";
        public const string AutoStartArgument = "--autostart";

        private const string ClsidShellLink = "00021401-0000-0000-C000-000000000046";
        private const string IidShellLinkW = "000214F9-0000-0000-C000-000000000046";

        [ComImport]
        [Guid(ClsidShellLink)]
        private class CShellLink
        {
        }

        [ComImport]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        [Guid(IidShellLinkW)]
        private interface IShellLinkW
        {
            void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszFile, int cchMaxPath, IntPtr pfd, uint fFlags);
            void GetIDList(out IntPtr ppidl);
            void SetIDList(IntPtr pidl);
            void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszName, int cchMaxName);
            void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string pszName);
            void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszDir, int cchMaxPath);
            void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string pszDir);
            void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszArgs, int cchMaxPath);
            void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string pszArgs);
            void GetHotkey(out short pwHotkey);
            void SetHotkey(short wHotkey);
            void GetShowCmd(out int piShowCmd);
            void SetShowCmd(int iShowCmd);
            void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszIconPath, int cchIconPath, out int piIcon);
            void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string pszIconPath, int iIcon);
            void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string pszPathRel, uint dwReserved);
            void Resolve(IntPtr hwnd, uint fFlags);
            void SetPath([MarshalAs(UnmanagedType.LPWStr)] string pszFile);
        }

        public static string BuildDesktopShortcutPath(string desktopDir)
        {
            return CombineDirectoryAndFile(desktopDir, ShortcutFileName);
        }

        public static string BuildStartupShortcutPath(string startupDir)
        {
            return CombineDirectoryAndFile(startupDir, ShortcutFileName);
        }

        public static string BuildLegacyDesktopShortcutPath(string desktopDir)
        {
            return CombineDirectoryAndFile(desktopDir, LegacyShortcutFileName);
        }

        public static string BuildLegacyStartupShortcutPath(string startupDir)
        {
            return CombineDirectoryAndFile(startupDir, LegacyShortcutFileName);
        }

        public static ShortcutSpec BuildShortcutSpec(ShortcutKind kind, string exeFullPath)
        {
            string normalizedTarget = NormalizeTargetExecutablePath(exeFullPath);
            string workingDir = ExtractParentDirectory(normalizedTarget);
            bool isAutoStart = kind == ShortcutKind.AutoStart;

            return new ShortcutSpec
            {
                ShortcutFileName = ShortcutFileName,
                TargetPath = normalizedTarget,
                WorkingDirectory = workingDir,
                Arguments = isAutoStart ? AutoStartArgument : string.Empty,
                IconPath = normalizedTarget,
                IconIndex = 0,
                Description = isAutoStart
                    ? "SlideKeeper 后台静默收集与课件管理"
                    : "SlideKeeper 课件助手"
            };
        }

        public static bool IsAutoStartShortcutPresent(string startupDir)
        {
            string lnkPath = BuildStartupShortcutPath(startupDir);
            if (string.IsNullOrEmpty(lnkPath))
            {
                return false;
            }

            try
            {
                return File.Exists(lnkPath);
            }
            catch
            {
                return false;
            }
        }

        public static bool IsCurrentAutoStartShortcutPresent()
        {
            return IsAutoStartShortcutPresent(SafeGetSpecialFolder(Environment.SpecialFolder.Startup));
        }

        public static string GetCurrentExecutablePath()
        {
            try
            {
                Assembly entry = Assembly.GetEntryAssembly();
                if (entry != null && !string.IsNullOrWhiteSpace(entry.Location))
                {
                    return entry.Location;
                }
            }
            catch
            {
                // 忽略入口程序集路径读取异常
            }

            try
            {
                using (Process current = Process.GetCurrentProcess())
                {
                    if (current != null && current.MainModule != null && !string.IsNullOrWhiteSpace(current.MainModule.FileName))
                    {
                        return current.MainModule.FileName;
                    }
                }
            }
            catch
            {
                // 忽略主模块路径读取异常
            }

            try
            {
                string baseDir = AppDomain.CurrentDomain.BaseDirectory;
                if (!string.IsNullOrWhiteSpace(baseDir))
                {
                    return Path.Combine(baseDir, "SlideKeeper.exe");
                }
            }
            catch
            {
                // 忽略基础目录异常
            }

            return string.Empty;
        }

        public static bool TrySetAutoStart(bool enabled, string exeFullPath, out string errorMessage)
        {
            string startupDir = SafeGetSpecialFolder(Environment.SpecialFolder.Startup);
            return TrySetAutoStart(startupDir, enabled, exeFullPath, null, out errorMessage);
        }

        internal static bool TrySetAutoStart(
            string startupDir,
            bool enabled,
            string exeFullPath,
            Action<string, ShortcutSpec> writerOverride,
            out string errorMessage)
        {
            errorMessage = string.Empty;
            string lnkPath = BuildStartupShortcutPath(startupDir);
            if (string.IsNullOrEmpty(lnkPath))
            {
                errorMessage = "无法定位系统启动文件夹";
                return false;
            }

            if (enabled)
            {
                ShortcutSpec spec = BuildShortcutSpec(ShortcutKind.AutoStart, exeFullPath);
                if (!TryCreateShortcut(lnkPath, spec, writerOverride, out errorMessage))
                {
                    return false;
                }

                // 尽量清理同目录下遗留的旧版英文快捷方式，避免开机重复拉起
                TryDeleteLegacyShortcutQuietly(BuildLegacyStartupShortcutPath(startupDir));
                return true;
            }

            try
            {
                string[] candidatePaths = new[]
                {
                    lnkPath,
                    BuildLegacyStartupShortcutPath(startupDir)
                };
                for (int i = 0; i < candidatePaths.Length; i++)
                {
                    string candidate = candidatePaths[i];
                    if (!string.IsNullOrEmpty(candidate) && File.Exists(candidate))
                    {
                        File.Delete(candidate);
                    }
                }

                return true;
            }
            catch (Exception ex)
            {
                errorMessage = ex.Message;
                return false;
            }
        }

        public static bool TryCreateShortcut(string shortcutPath, ShortcutSpec spec, out string errorMessage)
        {
            return TryCreateShortcut(shortcutPath, spec, null, out errorMessage);
        }

        internal static bool TryCreateShortcut(
            string shortcutPath,
            ShortcutSpec spec,
            Action<string, ShortcutSpec> writerOverride,
            out string errorMessage)
        {
            errorMessage = string.Empty;
            if (string.IsNullOrWhiteSpace(shortcutPath))
            {
                errorMessage = "快捷方式保存路径为空";
                return false;
            }

            if (spec == null || string.IsNullOrWhiteSpace(spec.TargetPath))
            {
                errorMessage = "快捷方式目标程序路径为空";
                return false;
            }

            try
            {
                string trimmedPath = shortcutPath.Trim();
                string parentDir = Path.GetDirectoryName(trimmedPath);
                if (!string.IsNullOrEmpty(parentDir) && !Directory.Exists(parentDir))
                {
                    Directory.CreateDirectory(parentDir);
                }

                if (writerOverride != null)
                {
                    writerOverride(trimmedPath, spec);
                    return true;
                }

                WriteWindowsShortcutCom(trimmedPath, spec);
                return true;
            }
            catch (Exception ex)
            {
                errorMessage = ex.Message;
                return false;
            }
        }

        public static void RunFirstRunAutomationIfNeeded(
            AppConfig config,
            string configDir,
            string exeFullPath,
            Action<string> logInfo,
            Action<string> logWarn)
        {
            string desktopDir = ResolveDesktopDirectory();
            string startupDir = SafeGetSpecialFolder(Environment.SpecialFolder.Startup);
            RunFirstRunAutomationIfNeeded(
                config,
                configDir,
                desktopDir,
                startupDir,
                exeFullPath,
                null,
                logInfo,
                logWarn);
        }

        public static void HealShortcutsOnStartup(
            AppConfig config,
            string exeFullPath,
            Action<string> logInfo,
            Action<string> logWarn)
        {
            string desktopDir = ResolveDesktopDirectory();
            string startupDir = SafeGetSpecialFolder(Environment.SpecialFolder.Startup);
            HealShortcutsOnStartup(
                config,
                desktopDir,
                startupDir,
                exeFullPath,
                null,
                logInfo,
                logWarn);
        }

        internal static void HealShortcutsOnStartup(
            AppConfig config,
            string desktopDir,
            string startupDir,
            string exeFullPath,
            Action<string, ShortcutSpec> writerOverride,
            Action<string> logInfo,
            Action<string> logWarn)
        {
            if (config == null)
            {
                return;
            }

            string effectiveExe = ResolveEffectiveExecutablePath(exeFullPath);

            // 1. 自启动：清理旧版英文 .lnk；开启时无条件用当前 exe 路径重写新名 .lnk；关闭时确保启动文件夹 .lnk 不存在
            try
            {
                CleanupLegacyShortcutIfPresent(startupDir, "开机自启", logInfo, logWarn);
                string startupLnkPath = BuildStartupShortcutPath(startupDir);
                bool startupWasPresent = SafeFileExists(startupLnkPath);
                string autoErr;
                if (TrySetAutoStart(startupDir, config.AutoStartEnabled, effectiveExe, writerOverride, out autoErr))
                {
                    if (config.AutoStartEnabled)
                    {
                        InvokeLog(logInfo, "启动自愈已更新开机自启快捷方式: " + startupLnkPath);
                    }
                    else if (startupWasPresent)
                    {
                        InvokeLog(logInfo, "启动自愈已清理开机自启快捷方式: " + startupLnkPath);
                    }
                }
                else
                {
                    InvokeLog(logWarn, "启动自愈处理开机自启快捷方式失败 (" + startupLnkPath + "): " + autoErr);
                }
            }
            catch (Exception ex)
            {
                InvokeLog(logWarn, "启动自愈处理开机自启快捷方式异常: " + ex.Message);
            }

            // 2. 桌面快捷方式：若存在旧名或新名 .lnk 则清除旧名并用当前 exe 路径创建/重写新名；两者均不存在时不主动重建
            try
            {
                string desktopLnkPath = BuildDesktopShortcutPath(desktopDir);
                if (string.IsNullOrEmpty(desktopLnkPath))
                {
                    InvokeLog(logWarn, "启动自愈校验桌面快捷方式跳过：未获取到桌面目录");
                }
                else
                {
                    bool legacyDesktopWasPresent = CleanupLegacyShortcutIfPresent(desktopDir, "桌面", logInfo, logWarn);
                    if (SafeFileExists(desktopLnkPath) || legacyDesktopWasPresent)
                    {
                        WriteDesktopShortcutWithLog(
                            desktopLnkPath,
                            effectiveExe,
                            "启动自愈已更新桌面快捷方式: ",
                            "启动自愈更新桌面快捷方式失败",
                            writerOverride,
                            logInfo,
                            logWarn);
                    }
                }
            }
            catch (Exception ex)
            {
                InvokeLog(logWarn, "启动自愈处理桌面快捷方式异常: " + ex.Message);
            }
        }

        internal static void RunFirstRunAutomationIfNeeded(
            AppConfig config,
            string configDir,
            string desktopDir,
            string startupDir,
            string exeFullPath,
            Action<string, ShortcutSpec> writerOverride,
            Action<string> logInfo,
            Action<string> logWarn)
        {
            if (config == null || config.FirstRunCompleted)
            {
                return;
            }

            string effectiveExe = ResolveEffectiveExecutablePath(exeFullPath);

            // 1. 清理旧名并生成桌面快捷方式（无参数）
            string desktopLnkPath = BuildDesktopShortcutPath(desktopDir);
            if (string.IsNullOrEmpty(desktopLnkPath))
            {
                InvokeLog(logWarn, "首次运行生成桌面快捷方式跳过：未获取到桌面目录");
            }
            else
            {
                CleanupLegacyShortcutIfPresent(desktopDir, "桌面", logInfo, logWarn);
                WriteDesktopShortcutWithLog(
                    desktopLnkPath,
                    effectiveExe,
                    "首次运行已生成桌面快捷方式: ",
                    "首次运行生成桌面快捷方式失败",
                    writerOverride,
                    logInfo,
                    logWarn);
            }

            // 2. 清理启动文件夹旧名，开机自启默认开启时生成新名快捷方式（带 --autostart）
            CleanupLegacyShortcutIfPresent(startupDir, "开机自启", logInfo, logWarn);
            if (config.AutoStartEnabled)
            {
                string startupLnkPath = BuildStartupShortcutPath(startupDir);
                string autoErr;
                if (TrySetAutoStart(startupDir, true, effectiveExe, writerOverride, out autoErr))
                {
                    InvokeLog(logInfo, "首次运行已开启开机自启动: " + startupLnkPath);
                }
                else
                {
                    InvokeLog(logWarn, "首次运行创建开机自启快捷方式失败 (" + startupLnkPath + "): " + autoErr);
                }
            }

            // 3. 无论快捷方式是否成功，均将首次运行标记落盘，确保仅静默尝试一次
            config.FirstRunCompleted = true;
            if (!ConfigManager.SaveAppConfig(configDir, config))
            {
                InvokeLog(logWarn, "首次运行标记保存 config.json 失败: " + configDir);
            }
        }

        private static void WriteWindowsShortcutCom(string shortcutPath, ShortcutSpec spec)
        {
            if (Environment.OSVersion.Platform != PlatformID.Win32NT)
            {
                throw new PlatformNotSupportedException("仅 Windows 平台支持创建 .lnk 快捷方式");
            }

            IShellLinkW shellLink = null;
            try
            {
                shellLink = (IShellLinkW)new CShellLink();
                shellLink.SetPath(spec.TargetPath);

                if (!string.IsNullOrEmpty(spec.Arguments))
                {
                    shellLink.SetArguments(spec.Arguments);
                }

                if (!string.IsNullOrEmpty(spec.WorkingDirectory))
                {
                    shellLink.SetWorkingDirectory(spec.WorkingDirectory);
                }

                if (!string.IsNullOrEmpty(spec.Description))
                {
                    shellLink.SetDescription(spec.Description);
                }

                string iconPath = !string.IsNullOrEmpty(spec.IconPath) ? spec.IconPath : spec.TargetPath;
                if (!string.IsNullOrEmpty(iconPath))
                {
                    shellLink.SetIconLocation(iconPath, spec.IconIndex);
                }

                var persistFile = (IPersistFile)shellLink;
                persistFile.Save(shortcutPath, true);
            }
            finally
            {
                if (shellLink != null && Marshal.IsComObject(shellLink))
                {
                    try
                    {
                        Marshal.FinalReleaseComObject(shellLink);
                    }
                    catch
                    {
                        // COM 释放异常静默忽略
                    }
                }
            }
        }

        private static bool CleanupLegacyShortcutIfPresent(
            string directoryPath,
            string scopeLabel,
            Action<string> logInfo,
            Action<string> logWarn)
        {
            string legacyPath = CombineDirectoryAndFile(directoryPath, LegacyShortcutFileName);
            if (!SafeFileExists(legacyPath))
            {
                return false;
            }

            try
            {
                File.Delete(legacyPath);
                InvokeLog(logInfo, "已清除旧版" + scopeLabel + "快捷方式: " + legacyPath);
            }
            catch (Exception ex)
            {
                InvokeLog(logWarn, "清除旧版" + scopeLabel + "快捷方式失败 (" + legacyPath + "): " + ex.Message);
            }

            return true;
        }

        private static void TryDeleteLegacyShortcutQuietly(string legacyPath)
        {
            if (string.IsNullOrEmpty(legacyPath))
            {
                return;
            }

            try
            {
                if (File.Exists(legacyPath))
                {
                    File.Delete(legacyPath);
                }
            }
            catch
            {
                // 旧名清理失败不阻断新快捷方式启用
            }
        }

        private static string ResolveEffectiveExecutablePath(string exeFullPath)
        {
            return string.IsNullOrWhiteSpace(exeFullPath)
                ? GetCurrentExecutablePath()
                : exeFullPath;
        }

        private static void WriteDesktopShortcutWithLog(
            string desktopLnkPath,
            string effectiveExe,
            string successPrefix,
            string failurePrefix,
            Action<string, ShortcutSpec> writerOverride,
            Action<string> logInfo,
            Action<string> logWarn)
        {
            ShortcutSpec desktopSpec = BuildShortcutSpec(ShortcutKind.Desktop, effectiveExe);
            string desktopErr;
            if (TryCreateShortcut(desktopLnkPath, desktopSpec, writerOverride, out desktopErr))
            {
                InvokeLog(logInfo, successPrefix + desktopLnkPath);
            }
            else
            {
                InvokeLog(logWarn, failurePrefix + " (" + desktopLnkPath + "): " + desktopErr);
            }
        }

        private static string ResolveDesktopDirectory()
        {
            string desktopDir = SafeGetSpecialFolder(Environment.SpecialFolder.DesktopDirectory);
            if (string.IsNullOrWhiteSpace(desktopDir))
            {
                desktopDir = SafeGetSpecialFolder(Environment.SpecialFolder.Desktop);
            }

            return desktopDir;
        }

        private static bool SafeFileExists(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return false;
            }

            try
            {
                return File.Exists(path);
            }
            catch
            {
                return false;
            }
        }

        private static string SafeGetSpecialFolder(Environment.SpecialFolder folder)
        {
            try
            {
                return Environment.GetFolderPath(folder) ?? string.Empty;
            }
            catch
            {
                return string.Empty;
            }
        }

        private static string CombineDirectoryAndFile(string directoryPath, string fileName)
        {
            if (string.IsNullOrWhiteSpace(directoryPath) || string.IsNullOrWhiteSpace(fileName))
            {
                return string.Empty;
            }

            string trimmedDir = directoryPath.Trim();
            if (trimmedDir.Length > 3 || (trimmedDir.Length > 1 && !IsWindowsDriveRootOnly(trimmedDir)))
            {
                trimmedDir = trimmedDir.TrimEnd('\\', '/');
            }

            if (string.IsNullOrEmpty(trimmedDir))
            {
                return string.Empty;
            }

            char sep = DetectDirectorySeparator(trimmedDir);
            if (trimmedDir[trimmedDir.Length - 1] == '\\' || trimmedDir[trimmedDir.Length - 1] == '/')
            {
                return trimmedDir + fileName;
            }

            return trimmedDir + sep + fileName;
        }

        private static string NormalizeTargetExecutablePath(string rawPath)
        {
            if (string.IsNullOrWhiteSpace(rawPath))
            {
                return string.Empty;
            }

            string trimmed = rawPath.Trim();
            if (trimmed.Length >= 2 && trimmed[0] == '"' && trimmed[trimmed.Length - 1] == '"')
            {
                trimmed = trimmed.Substring(1, trimmed.Length - 2).Trim();
            }

            if (string.IsNullOrEmpty(trimmed))
            {
                return string.Empty;
            }

            if (IsWindowsAbsolutePath(trimmed))
            {
                return trimmed.Replace('/', '\\');
            }

            try
            {
                return Path.GetFullPath(trimmed);
            }
            catch
            {
                return trimmed;
            }
        }

        private static string ExtractParentDirectory(string filePath)
        {
            if (string.IsNullOrWhiteSpace(filePath))
            {
                return string.Empty;
            }

            int lastSep = filePath.LastIndexOfAny(new[] { '\\', '/' });
            if (lastSep < 0)
            {
                return string.Empty;
            }

            if (lastSep == 0)
            {
                return filePath.Substring(0, 1);
            }

            // 处理盘符根目录形如 D:\SlideKeeper.exe -> D:\
            if (lastSep == 2 && IsAsciiLetter(filePath[0]) && filePath[1] == ':')
            {
                return filePath.Substring(0, 3);
            }

            return filePath.Substring(0, lastSep);
        }

        private static char DetectDirectorySeparator(string path)
        {
            if (IsWindowsAbsolutePath(path) || path.IndexOf('\\') >= 0)
            {
                return '\\';
            }

            if (path.IndexOf('/') >= 0)
            {
                return '/';
            }

            return Path.DirectorySeparatorChar;
        }

        private static bool IsWindowsAbsolutePath(string path)
        {
            if (string.IsNullOrEmpty(path))
            {
                return false;
            }

            if (path.Length >= 3 && IsAsciiLetter(path[0]) && path[1] == ':' && (path[2] == '\\' || path[2] == '/'))
            {
                return true;
            }

            return path.Length >= 2 && path[0] == '\\' && path[1] == '\\';
        }

        private static bool IsWindowsDriveRootOnly(string path)
        {
            return path.Length == 3
                && IsAsciiLetter(path[0])
                && path[1] == ':'
                && (path[2] == '\\' || path[2] == '/');
        }

        private static bool IsAsciiLetter(char ch)
        {
            return (ch >= 'A' && ch <= 'Z') || (ch >= 'a' && ch <= 'z');
        }

        private static void InvokeLog(Action<string> logger, string message)
        {
            if (logger == null || string.IsNullOrEmpty(message))
            {
                return;
            }

            try
            {
                logger(message);
            }
            catch
            {
                // 日志回调异常忽略
            }
        }
    }
}
