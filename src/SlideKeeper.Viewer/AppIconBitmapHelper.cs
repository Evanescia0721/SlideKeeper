// 从内嵌 app.ico 资源中解析最大分辨率档位（如 256x256 PNG）用于顶栏品牌图标清晰渲染
using System;
using System.Drawing;
using System.IO;
using System.Reflection;

namespace SlideKeeper.Viewer
{
    /// <summary>
    /// 提取并加载内嵌 app.ico 的最大分辨率位图。
    /// </summary>
    public static class AppIconBitmapHelper
    {
        public const string ViewerEmbeddedIconResourceName = "SlideKeeper.Viewer.app.ico";
        public const string AppEmbeddedIconResourceName = "SlideKeeper.App.app.ico";

        private static readonly byte[] PngSignature = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };

        public static byte[] ExtractLargestFrameBytes(
            byte[] icoBytes,
            out int width,
            out int height,
            out bool isPng)
        {
            width = 0;
            height = 0;
            isPng = false;

            if (icoBytes == null || icoBytes.Length < 6)
            {
                return null;
            }

            ushort reserved = ReadUInt16LE(icoBytes, 0);
            ushort iconType = ReadUInt16LE(icoBytes, 2);
            ushort count = ReadUInt16LE(icoBytes, 4);
            if (reserved != 0 || iconType != 1 || count == 0)
            {
                return null;
            }

            int directoryEnd = 6 + count * 16;
            if (icoBytes.Length < directoryEnd)
            {
                return null;
            }

            int bestIndex = -1;
            int bestArea = -1;
            int bestBpp = -1;
            int bestWidth = 0;
            int bestHeight = 0;
            int bestSize = 0;
            int bestOffset = 0;

            for (int i = 0; i < count; i++)
            {
                int entryOffset = 6 + i * 16;
                int w = icoBytes[entryOffset] == 0 ? 256 : icoBytes[entryOffset];
                int h = icoBytes[entryOffset + 1] == 0 ? 256 : icoBytes[entryOffset + 1];
                int bpp = ReadUInt16LE(icoBytes, entryOffset + 6);
                uint dataSize = ReadUInt32LE(icoBytes, entryOffset + 8);
                uint dataOffset = ReadUInt32LE(icoBytes, entryOffset + 12);

                if (dataSize == 0 || dataOffset > icoBytes.Length || dataSize > (uint)(icoBytes.Length - dataOffset))
                {
                    continue;
                }

                int area = w * h;
                if (area > bestArea || (area == bestArea && bpp > bestBpp))
                {
                    bestIndex = i;
                    bestArea = area;
                    bestBpp = bpp;
                    bestWidth = w;
                    bestHeight = h;
                    bestSize = (int)dataSize;
                    bestOffset = (int)dataOffset;
                }
            }

            if (bestIndex < 0 || bestSize <= 0)
            {
                return null;
            }

            byte[] frame = new byte[bestSize];
            Buffer.BlockCopy(icoBytes, bestOffset, frame, 0, bestSize);
            width = bestWidth;
            height = bestHeight;
            isPng = HasPngSignature(frame);
            return frame;
        }

        internal static Bitmap LoadLargestAppIconBitmap()
        {
            byte[] icoBytes = ReadEmbeddedIconBytes();
            if (icoBytes != null && icoBytes.Length > 0)
            {
                int width;
                int height;
                bool isPng;
                byte[] largestFrame = ExtractLargestFrameBytes(icoBytes, out width, out height, out isPng);
                if (largestFrame != null && isPng)
                {
                    try
                    {
                        using (var ms = new MemoryStream(largestFrame))
                        using (Image img = Image.FromStream(ms))
                        {
                            return new Bitmap(img);
                        }
                    }
                    catch
                    {
                        // PNG 帧异常时降级到 Icon 解码
                    }
                }

                try
                {
                    using (var ms = new MemoryStream(icoBytes))
                    using (var icon = new Icon(ms, new Size(256, 256)))
                    {
                        return icon.ToBitmap();
                    }
                }
                catch
                {
                    try
                    {
                        using (var ms = new MemoryStream(icoBytes))
                        using (var icon = new Icon(ms))
                        {
                            return icon.ToBitmap();
                        }
                    }
                    catch
                    {
                        // 忽略
                    }
                }
            }

            try
            {
                return SystemIcons.Application.ToBitmap();
            }
            catch
            {
                return null;
            }
        }

        internal static byte[] ReadEmbeddedIconBytes()
        {
            Assembly asm = typeof(AppIconBitmapHelper).Assembly;
            string[] candidates = new[] { ViewerEmbeddedIconResourceName, AppEmbeddedIconResourceName };
            for (int i = 0; i < candidates.Length; i++)
            {
                try
                {
                    using (Stream stream = asm.GetManifestResourceStream(candidates[i]))
                    {
                        if (stream != null && stream.Length > 0)
                        {
                            return ReadAllBytes(stream);
                        }
                    }
                }
                catch
                {
                    // 尝试下一个候选资源名
                }
            }

            return null;
        }

        private static bool HasPngSignature(byte[] data)
        {
            if (data == null || data.Length < PngSignature.Length)
            {
                return false;
            }

            for (int i = 0; i < PngSignature.Length; i++)
            {
                if (data[i] != PngSignature[i])
                {
                    return false;
                }
            }

            return true;
        }

        private static ushort ReadUInt16LE(byte[] data, int offset)
        {
            return (ushort)(data[offset] | (data[offset + 1] << 8));
        }

        private static uint ReadUInt32LE(byte[] data, int offset)
        {
            return (uint)(data[offset]
                | (data[offset + 1] << 8)
                | (data[offset + 2] << 16)
                | (data[offset + 3] << 24));
        }

        private static byte[] ReadAllBytes(Stream stream)
        {
            int length = (int)stream.Length;
            byte[] buffer = new byte[length];
            int offset = 0;
            while (offset < length)
            {
                int read = stream.Read(buffer, offset, length - offset);
                if (read <= 0)
                {
                    break;
                }

                offset += read;
            }

            return offset == length ? buffer : null;
        }
    }
}
