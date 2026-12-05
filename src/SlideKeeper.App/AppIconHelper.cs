// 从内嵌 app.ico 资源生成托盘与主窗体独立 Icon 实例，避免回退 SystemIcons.Application
using System;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Windows.Forms;

namespace SlideKeeper.App
{
    internal static class AppIconHelper
    {
        internal const string EmbeddedIconResourceName = "SlideKeeper.App.app.ico";

        public static Icon LoadTrayIcon()
        {
            return LoadEmbeddedIcon(SystemInformation.SmallIconSize);
        }

        public static Icon LoadWindowIcon()
        {
            return LoadEmbeddedIcon(null);
        }

        private static Icon LoadEmbeddedIcon(Size? desiredSize)
        {
            try
            {
                Assembly asm = typeof(AppIconHelper).Assembly;
                using (Stream resStream = asm.GetManifestResourceStream(EmbeddedIconResourceName))
                {
                    if (resStream != null && resStream.Length > 0)
                    {
                        byte[] bytes = ReadAllBytes(resStream);
                        using (var ms = new MemoryStream(bytes))
                        {
                            if (desiredSize.HasValue)
                            {
                                try
                                {
                                    return new Icon(ms, desiredSize.Value);
                                }
                                catch
                                {
                                    ms.Position = 0;
                                    return new Icon(ms);
                                }
                            }

                            return new Icon(ms);
                        }
                    }
                }
            }
            catch
            {
                // 内嵌图标读取失败时尝试关联图标兜底
            }

            try
            {
                Icon associated = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
                if (associated != null)
                {
                    return associated;
                }
            }
            catch
            {
                // 忽略
            }

            return (Icon)SystemIcons.Application.Clone();
        }

        private static byte[] ReadAllBytes(Stream stream)
        {
            int len = (int)stream.Length;
            byte[] buffer = new byte[len];
            int offset = 0;
            while (offset < len)
            {
                int read = stream.Read(buffer, offset, len - offset);
                if (read <= 0)
                {
                    break;
                }

                offset += read;
            }

            return buffer;
        }
    }
}
