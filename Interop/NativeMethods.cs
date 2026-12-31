using System;
using System.Runtime.InteropServices;
using System.Text;

namespace MacDesk.Interop
{
    internal static class NativeMethods
    {
        internal const int GwlExStyle = -20;
        internal const int WsExNoActivate = 0x08000000;
        internal const int WsExToolWindow = 0x00000080;
        internal const int SmCxScreen = 0;
        internal const int SmCyScreen = 1;
        internal const int SwpNoActivate = 0x0010;
        internal const int SwpNoOwnerZOrder = 0x0200;
        internal const int GwlStyle = -16;
        internal const int GclpHIcon = -14;
        internal const int GclpHIconSmall = -34;
        internal const int WsExAppWindow = 0x00040000;
        internal const uint GwOwner = 4;
        internal const uint GaRoot = 2;
        internal const int SwMinimize = 6;
        internal const int SwRestore = 9;
        internal const int SwHide = 0;
        internal const int SwShow = 5;
        internal const uint InputKeyboard = 1;
        internal const uint KeyEventKeyUp = 0x0002;
        internal const ushort VirtualKeyLeftWindows = 0x5B;
        internal const int WmClose = 0x0010;
        internal const uint DwmThumbnailRectDestination = 0x00000001;
        internal const uint DwmThumbnailOpacity = 0x00000004;
        internal const uint DwmThumbnailVisible = 0x00000008;
        internal const int DwmaCloaked = 14;
        internal const uint SmtoBlock = 0x0001;
        internal const uint SmtoAbortIfHung = 0x0002;
        internal const uint ShgfiIcon = 0x000000100;
        internal const uint ShgfiLargeIcon = 0x000000000;
        internal const int WmGetIcon = 0x007F;
        internal const int IconBig = 1;
        internal const int IconSmall2 = 2;
        internal const int EventObjectCreate = 0x8000;
        internal const int EventObjectDestroy = 0x8001;
        internal const int EventObjectShow = 0x8002;
        internal const int EventObjectHide = 0x8003;
        internal const int EventObjectStateChange = 0x800A;
        internal const int ObjIdWindow = 0;
        internal const int ChildIdSelf = 0;
        internal const uint WineventSkipOwnProcess = 0x0002;
        internal const uint RegNotifyChangeLastSet = 0x00000004;
        internal const int AbmNew = 0;
        internal const int AbmRemove = 1;
        internal const int AbmQueryPos = 2;
        internal const int AbmSetPos = 3;
        internal const int AbmGetState = 4;
        internal const int AbmSetState = 10;
        internal const int AbsAutoHide = 1;
        internal const int AbsAlwaysOnTop = 2;
        internal const uint AbeTop = 1;
        internal const uint AbeBottom = 3;
        internal const uint AbnPosChanged = 1;
        internal const int WmDisplayChange = 0x007E;
        internal const int WmSettingChange = 0x001A;
        internal const int WmTimeChange = 0x001E;
        internal const int WmThemeChanged = 0x031A;
        internal const int WmDpiChanged = 0x02E0;
        internal const int WmPowerBroadcast = 0x0218;
        internal const int PbtApmPowerStatusChange = 0x000A;
        internal const uint EventSystemForeground = 0x0003;
        internal const uint WineventOutOfContext = 0x0000;

        [StructLayout(LayoutKind.Sequential)]
        internal struct Rect
        {
            internal int Left;
            internal int Top;
            internal int Right;
            internal int Bottom;
        }

        [StructLayout(LayoutKind.Sequential)]
        internal struct NativeSize
        {
            internal int Width;
            internal int Height;
        }

        [StructLayout(LayoutKind.Sequential)]
        internal struct DwmThumbnailProperties
        {
            internal uint Flags;
            internal Rect Destination;
            internal Rect Source;
            internal byte Opacity;
            [MarshalAs(UnmanagedType.Bool)]
            internal bool Visible;
            [MarshalAs(UnmanagedType.Bool)]
            internal bool SourceClientAreaOnly;
        }

        [StructLayout(LayoutKind.Sequential)]
        internal struct AppBarData
        {
            internal uint Size;
            internal IntPtr Window;
            internal uint CallbackMessage;
            internal uint Edge;
            internal Rect Bounds;
            internal IntPtr Parameter;
        }

        [StructLayout(LayoutKind.Sequential)]
        internal struct SystemPowerStatus
        {
            internal byte AcLineStatus;
            internal byte BatteryFlag;
            internal byte BatteryLifePercent;
            internal byte SystemStatusFlag;
            internal uint BatteryLifeTime;
            internal uint BatteryFullLifeTime;
        }

        [StructLayout(LayoutKind.Sequential)]
        internal struct Input
        {
            internal uint Type;
            internal InputUnion Data;
        }

        [StructLayout(LayoutKind.Explicit, Size = 32)]
        internal struct InputUnion
        {
            [FieldOffset(0)]
            internal KeyboardInput Keyboard;
        }

        [StructLayout(LayoutKind.Sequential)]
        internal struct KeyboardInput
        {
            internal ushort VirtualKey;
            internal ushort ScanCode;
            internal uint Flags;
            internal uint Time;
            internal UIntPtr ExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        internal struct ShellFileInfo
        {
            internal IntPtr Icon;
            internal int IconIndex;
            internal uint Attributes;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
            internal string DisplayName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)]
            internal string TypeName;
        }

        internal delegate void WinEventDelegate(
            IntPtr hook,
            uint eventType,
            IntPtr window,
            int objectId,
            int childId,
            uint eventThread,
            uint eventTime);

        internal delegate bool EnumWindowsDelegate(IntPtr window, IntPtr parameter);

        [DllImport("shell32.dll", SetLastError = true)]
        internal static extern IntPtr SHAppBarMessage(uint message, ref AppBarData data);

        [DllImport("dwmapi.dll", PreserveSig = true)]
        internal static extern int DwmRegisterThumbnail(
            IntPtr destinationWindow,
            IntPtr sourceWindow,
            out IntPtr thumbnail);

        [DllImport("dwmapi.dll", PreserveSig = true)]
        internal static extern int DwmUnregisterThumbnail(IntPtr thumbnail);

        [DllImport("dwmapi.dll", PreserveSig = true)]
        internal static extern int DwmQueryThumbnailSourceSize(
            IntPtr thumbnail,
            out NativeSize sourceSize);

        [DllImport("dwmapi.dll", PreserveSig = true)]
        internal static extern int DwmUpdateThumbnailProperties(
            IntPtr thumbnail,
            ref DwmThumbnailProperties properties);

        [DllImport("dwmapi.dll", PreserveSig = true)]
        internal static extern int DwmGetWindowAttribute(
            IntPtr window,
            int attribute,
            out int value,
            int valueSize);

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        internal static extern IntPtr SHGetFileInfo(
            string path,
            uint fileAttributes,
            out ShellFileInfo fileInfo,
            uint fileInfoSize,
            uint flags);

        [DllImport("shell32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        internal static extern uint ExtractIconEx(
            string file,
            int iconIndex,
            IntPtr[] largeIcons,
            IntPtr[] smallIcons,
            uint iconCount);

        [DllImport("user32.dll", EntryPoint = "PrivateExtractIconsW", CharSet = CharSet.Unicode, SetLastError = true)]
        internal static extern uint PrivateExtractIcons(
            string file,
            int iconIndex,
            int iconWidth,
            int iconHeight,
            out IntPtr icon,
            out uint resourceId,
            uint iconCount,
            uint flags);

        [DllImport("user32.dll", SetLastError = true)]
        internal static extern bool DestroyIcon(IntPtr icon);

        [DllImport("user32.dll", SetLastError = true)]
        internal static extern bool SetWindowPos(
            IntPtr window,
            IntPtr insertAfter,
            int x,
            int y,
            int width,
            int height,
            uint flags);

        [DllImport("user32.dll", SetLastError = true)]
        internal static extern int SetWindowRgn(IntPtr window, IntPtr region, bool redraw);

        [DllImport("gdi32.dll", SetLastError = true)]
        internal static extern IntPtr CreateRoundRectRgn(
            int left,
            int top,
            int right,
            int bottom,
            int width,
            int height);

        [DllImport("gdi32.dll", SetLastError = true)]
        internal static extern bool DeleteObject(IntPtr objectHandle);

        [DllImport("user32.dll", EntryPoint = "GetWindowLong", SetLastError = true)]
        private static extern int GetWindowLong32(IntPtr window, int index);

        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtr", SetLastError = true)]
        private static extern IntPtr GetWindowLongPtr64(IntPtr window, int index);

        [DllImport("user32.dll", EntryPoint = "SetWindowLong", SetLastError = true)]
        private static extern int SetWindowLong32(IntPtr window, int index, int value);

        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtr", SetLastError = true)]
        private static extern IntPtr SetWindowLongPtr64(IntPtr window, int index, IntPtr value);

        [DllImport("user32.dll")]
        internal static extern int GetSystemMetrics(int index);

        [DllImport("user32.dll")]
        internal static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll", SetLastError = true)]
        internal static extern bool EnumWindows(EnumWindowsDelegate callback, IntPtr parameter);

        [DllImport("user32.dll")]
        internal static extern bool IsWindow(IntPtr window);

        [DllImport("user32.dll")]
        internal static extern bool IsWindowVisible(IntPtr window);

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        internal static extern IntPtr FindWindow(string className, string windowName);

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        internal static extern IntPtr FindWindowEx(
            IntPtr parentWindow,
            IntPtr childAfter,
            string className,
            string windowName);

        [DllImport("user32.dll")]
        internal static extern bool IsIconic(IntPtr window);

        [DllImport("user32.dll")]
        internal static extern IntPtr GetWindow(IntPtr window, uint command);

        [DllImport("user32.dll")]
        internal static extern IntPtr GetAncestor(IntPtr window, uint flags);

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        internal static extern int GetWindowText(IntPtr window, StringBuilder text, int maximumCount);

        [DllImport("user32.dll", SetLastError = true)]
        internal static extern int GetWindowTextLength(IntPtr window);

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        internal static extern int GetClassName(IntPtr window, StringBuilder className, int maximumCount);

        [DllImport("user32.dll", SetLastError = true)]
        internal static extern bool ShowWindowAsync(IntPtr window, int command);

        [DllImport("user32.dll", SetLastError = true)]
        internal static extern bool ShowWindow(IntPtr window, int command);

        [DllImport("user32.dll", SetLastError = true)]
        internal static extern bool SetForegroundWindow(IntPtr window);

        [DllImport("user32.dll", SetLastError = true)]
        internal static extern bool BringWindowToTop(IntPtr window);

        [DllImport("user32.dll", SetLastError = true)]
        internal static extern bool PostMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll", SetLastError = true)]
        internal static extern uint SendInput(uint inputCount, Input[] inputs, int inputSize);

        [DllImport("user32.dll", EntryPoint = "GetClassLong", SetLastError = true)]
        private static extern uint GetClassLong32(IntPtr window, int index);

        [DllImport("user32.dll", EntryPoint = "GetClassLongPtr", SetLastError = true)]
        private static extern IntPtr GetClassLongPtr64(IntPtr window, int index);

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        internal static extern IntPtr SendMessageTimeout(
            IntPtr window,
            int message,
            IntPtr wParam,
            IntPtr lParam,
            uint flags,
            uint timeout,
            out IntPtr result);

        [DllImport("user32.dll", SetLastError = true)]
        internal static extern uint GetWindowThreadProcessId(IntPtr window, out uint processId);

        [DllImport("user32.dll", SetLastError = true)]
        internal static extern IntPtr SetWinEventHook(
            uint eventMin,
            uint eventMax,
            IntPtr eventHookModule,
            WinEventDelegate callback,
            uint processId,
            uint threadId,
            uint flags);

        [DllImport("user32.dll", SetLastError = true)]
        internal static extern bool UnhookWinEvent(IntPtr hook);

        [DllImport("advapi32.dll", SetLastError = false)]
        internal static extern int RegNotifyChangeKeyValue(
            IntPtr key,
            [MarshalAs(UnmanagedType.Bool)] bool watchSubtree,
            uint notifyFilter,
            IntPtr eventHandle,
            [MarshalAs(UnmanagedType.Bool)] bool asynchronous);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool GetSystemPowerStatus(out SystemPowerStatus status);

        internal static IntPtr GetWindowLongPtr(IntPtr window, int index)
        {
            return IntPtr.Size == 8
                ? GetWindowLongPtr64(window, index)
                : new IntPtr(GetWindowLong32(window, index));
        }

        internal static IntPtr SetWindowLongPtr(IntPtr window, int index, IntPtr value)
        {
            return IntPtr.Size == 8
                ? SetWindowLongPtr64(window, index, value)
                : new IntPtr(SetWindowLong32(window, index, value.ToInt32()));
        }

        internal static IntPtr GetClassLongPtr(IntPtr window, int index)
        {
            return IntPtr.Size == 8
                ? GetClassLongPtr64(window, index)
                : new IntPtr(unchecked((int)GetClassLong32(window, index)));
        }
    }
}
