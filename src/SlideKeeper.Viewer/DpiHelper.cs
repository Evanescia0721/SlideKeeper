// 提供 Per-Monitor DPI 缩放比例查询与字体创建兼容转发
using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace SlideKeeper.Viewer
{
    internal static class DpiHelper
    {
        private static volatile bool _getDpiForWindowUnavailable;

        [DllImport("user32.dll")]
        private static extern uint GetDpiForWindow(IntPtr hwnd);

        public static float GetScale(Control control)
        {
            return GetScaleCore(
                control != null && !control.IsDisposed,
                control,
                ResolveCreatedHandle,
                QueryWindowDpiNative,
                QueryControlGraphicsDpi,
                QuerySystemGraphicsDpi);
        }

        internal static float GetScaleCore(
            bool hasTargetControl,
            Control control,
            Func<Control, IntPtr> handleProvider,
            Func<IntPtr, uint> windowDpiProvider,
            Func<Control, float> controlGraphicsDpiProvider,
            Func<float> systemGraphicsDpiProvider)
        {
            try
            {
                if (hasTargetControl)
                {
                    IntPtr hwnd = handleProvider != null ? handleProvider(control) : IntPtr.Zero;
                    if (hwnd != IntPtr.Zero && windowDpiProvider != null)
                    {
                        try
                        {
                            uint windowDpi = windowDpiProvider(hwnd);
                            if (windowDpi > 0)
                            {
                                return Math.Max(1.0f, windowDpi / 96.0f);
                            }
                        }
                        catch (EntryPointNotFoundException)
                        {
                            // Win10 1507/1511 或更早系统无 GetDpiForWindow，走 Graphics 回退
                        }
                        catch (DllNotFoundException)
                        {
                            // 非 Windows 运行环境无 user32.dll，走 Graphics 回退
                        }
                    }

                    if (controlGraphicsDpiProvider != null)
                    {
                        try
                        {
                            float controlDpiX = controlGraphicsDpiProvider(control);
                            if (controlDpiX > 0)
                            {
                                return Math.Max(1.0f, controlDpiX / 96.0f);
                            }
                        }
                        catch
                        {
                            // 控件图形上下文不可用时继续回退系统桌面 DC
                        }
                    }
                }

                if (systemGraphicsDpiProvider != null)
                {
                    float systemDpiX = systemGraphicsDpiProvider();
                    if (systemDpiX > 0)
                    {
                        return Math.Max(1.0f, systemDpiX / 96.0f);
                    }
                }
            }
            catch
            {
                // 回落 100% 缩放
            }

            return 1.0f;
        }

        private static IntPtr ResolveCreatedHandle(Control control)
        {
            Control current = control;
            while (current != null && !current.IsDisposed)
            {
                if (current.IsHandleCreated)
                {
                    return current.Handle;
                }

                current = current.Parent;
            }

            return IntPtr.Zero;
        }

        private static uint QueryWindowDpiNative(IntPtr hwnd)
        {
            if (hwnd == IntPtr.Zero || _getDpiForWindowUnavailable)
            {
                return 0;
            }

            try
            {
                return GetDpiForWindow(hwnd);
            }
            catch (EntryPointNotFoundException)
            {
                _getDpiForWindowUnavailable = true;
                return 0;
            }
            catch (DllNotFoundException)
            {
                _getDpiForWindowUnavailable = true;
                return 0;
            }
        }

        private static float QueryControlGraphicsDpi(Control control)
        {
            using (Graphics g = control.CreateGraphics())
            {
                return g != null ? g.DpiX : 0f;
            }
        }

        private static float QuerySystemGraphicsDpi()
        {
            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero))
            {
                return g != null ? g.DpiX : 0f;
            }
        }

        public static int Scale(Control control, int logicalPx)
        {
            return (int)Math.Round(logicalPx * GetScale(control));
        }

        public static int Scale(float scale, int logicalPx)
        {
            return (int)Math.Round(logicalPx * Math.Max(1.0f, scale));
        }

        public static Font CreateFont(float pointSize, FontStyle style = FontStyle.Regular)
        {
            return FontManager.CreateFont(pointSize, style);
        }
    }
}
