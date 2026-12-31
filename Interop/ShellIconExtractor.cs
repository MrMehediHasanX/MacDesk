using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace MacDesk.Interop
{
    internal static class ShellIconExtractor
    {
        private const uint IconOnly = 0x00000004;
        private const int MaximumIconSize = 256;

        private static readonly Guid ImageFactoryInterfaceId =
            new Guid("BCC18B79-BA16-442F-80C4-8A59C30C463B");

        internal static BitmapSource Load(string path)
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            {
                return null;
            }

            return LoadShellItem(path);
        }

        internal static BitmapSource LoadShellItem(string parsingName)
        {
            return LoadShellItem(parsingName, IconOnly);
        }

        internal static BitmapSource LoadApplicationIcon(string appUserModelId)
        {
            if (string.IsNullOrWhiteSpace(appUserModelId))
            {
                return null;
            }

            return LoadShellItem(@"shell:AppsFolder\" + appUserModelId, 0);
        }

        private static BitmapSource LoadShellItem(string parsingName, uint imageFlags)
        {
            if (string.IsNullOrWhiteSpace(parsingName))
            {
                return null;
            }

            IShellItemImageFactory imageFactory = null;
            IntPtr bitmapHandle = IntPtr.Zero;
            try
            {
                var interfaceId = ImageFactoryInterfaceId;
                var result = SHCreateItemFromParsingName(
                    parsingName,
                    IntPtr.Zero,
                    ref interfaceId,
                    out imageFactory);
                if (result < 0 || imageFactory == null)
                {
                    return null;
                }

                var size = new NativeSize
                {
                    Width = MaximumIconSize,
                    Height = MaximumIconSize
                };
                result = imageFactory.GetImage(ref size, imageFlags, out bitmapHandle);
                if (result < 0 || bitmapHandle == IntPtr.Zero)
                {
                    return null;
                }

                NativeBitmap bitmapInfo;
                if (GetObject(bitmapHandle, Marshal.SizeOf(typeof(NativeBitmap)), out bitmapInfo) == 0 ||
                    bitmapInfo.Width <= 0 ||
                    bitmapInfo.Height <= 0)
                {
                    return null;
                }

                var source = Imaging.CreateBitmapSourceFromHBitmap(
                    bitmapHandle,
                    IntPtr.Zero,
                    Int32Rect.Empty,
                    BitmapSizeOptions.FromEmptyOptions());
                source = LimitSize(source, bitmapInfo.Width, bitmapInfo.Height);
                source.Freeze();
                return source;
            }
            catch (ArgumentException exception)
            {
                Trace.TraceWarning("MacDesk could not convert a high-resolution application icon: " + exception.Message);
                return null;
            }
            catch (COMException exception)
            {
                Trace.TraceWarning("MacDesk could not read a high-resolution application icon: " + exception.Message);
                return null;
            }
            finally
            {
                if (bitmapHandle != IntPtr.Zero)
                {
                    DeleteObject(bitmapHandle);
                }

                if (imageFactory != null && Marshal.IsComObject(imageFactory))
                {
                    Marshal.ReleaseComObject(imageFactory);
                }
            }
        }

        private static BitmapSource LimitSize(BitmapSource source, int width, int height)
        {
            var largestDimension = Math.Max(width, height);
            if (largestDimension <= MaximumIconSize)
            {
                return source;
            }

            var scale = (double)MaximumIconSize / largestDimension;
            var scaled = new TransformedBitmap(source, new ScaleTransform(scale, scale));
            scaled.Freeze();
            return scaled;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct NativeSize
        {
            internal int Width;
            internal int Height;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct NativeBitmap
        {
            internal int Type;
            internal int Width;
            internal int Height;
            internal int WidthBytes;
            internal ushort Planes;
            internal ushort BitsPixel;
            internal IntPtr Bits;
        }

        [ComImport]
        [Guid("BCC18B79-BA16-442F-80C4-8A59C30C463B")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IShellItemImageFactory
        {
            [PreserveSig]
            int GetImage(ref NativeSize size, uint flags, out IntPtr bitmap);
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, PreserveSig = true)]
        private static extern int SHCreateItemFromParsingName(
            string path,
            IntPtr bindContext,
            ref Guid interfaceId,
            out IShellItemImageFactory imageFactory);

        [DllImport("gdi32.dll", EntryPoint = "GetObjectW", SetLastError = true)]
        private static extern int GetObject(
            IntPtr handle,
            int size,
            out NativeBitmap bitmap);

        [DllImport("gdi32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool DeleteObject(IntPtr handle);
    }
}
