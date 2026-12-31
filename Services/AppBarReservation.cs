using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using MacDesk.Interop;

namespace MacDesk.Services
{
    internal sealed class AppBarReservation : IDisposable
    {
        private const uint CallbackMessage = 0x8000 + 0x31;

        private readonly Window _window;
        private readonly HwndSource _source;
        private readonly IntPtr _handle;
        private readonly uint _edge;
        private bool _registered;
        private bool _updating;

        internal AppBarReservation(Window window, HwndSource source)
            : this(window, source, NativeMethods.AbeTop)
        {
        }

        internal AppBarReservation(Window window, HwndSource source, uint edge)
        {
            _window = window;
            _source = source;
            _handle = source.Handle;
            _edge = edge;
            _source.AddHook(WindowMessageHook);

            var extendedStyle = NativeMethods.GetWindowLongPtr(_handle, NativeMethods.GwlExStyle).ToInt64();
            var updatedStyle = new IntPtr(extendedStyle | NativeMethods.WsExNoActivate | NativeMethods.WsExToolWindow);
            NativeMethods.SetWindowLongPtr(_handle, NativeMethods.GwlExStyle, updatedStyle);

            var data = CreateData();
            if (NativeMethods.SHAppBarMessage(NativeMethods.AbmNew, ref data) == IntPtr.Zero)
            {
                _source.RemoveHook(WindowMessageHook);
                throw new InvalidOperationException("Windows could not register the MacDesk bar as an appbar.");
            }

            _registered = true;
            try
            {
                SetPosition();
            }
            catch (Win32Exception)
            {
                Dispose();
                throw;
            }
        }

        public void Dispose()
        {
            _source.RemoveHook(WindowMessageHook);
            if (!_registered)
            {
                return;
            }

            var data = CreateData();
            NativeMethods.SHAppBarMessage(NativeMethods.AbmRemove, ref data);
            _registered = false;
        }

        private NativeMethods.AppBarData CreateData()
        {
            return new NativeMethods.AppBarData
            {
                Size = (uint)Marshal.SizeOf(typeof(NativeMethods.AppBarData)),
                Window = _handle,
                CallbackMessage = CallbackMessage,
                Edge = _edge
            };
        }

        private void SetPosition()
        {
            if (!_registered || _updating)
            {
                return;
            }

            _updating = true;
            try
            {
                var data = CreateData();
                var requestedHeight = (int)Math.Ceiling(
                    _window.Height * _source.CompositionTarget.TransformToDevice.M22);
                var screenWidth = NativeMethods.GetSystemMetrics(NativeMethods.SmCxScreen);
                data.Bounds.Left = 0;
                data.Bounds.Right = screenWidth;
                if (_edge == NativeMethods.AbeTop)
                {
                    data.Bounds.Top = 0;
                    data.Bounds.Bottom = requestedHeight;
                }
                else
                {
                    data.Bounds.Bottom = NativeMethods.GetSystemMetrics(NativeMethods.SmCyScreen);
                    data.Bounds.Top = data.Bounds.Bottom - requestedHeight;
                }

                NativeMethods.SHAppBarMessage(NativeMethods.AbmQueryPos, ref data);
                if (_edge == NativeMethods.AbeTop)
                {
                    data.Bounds.Bottom = data.Bounds.Top + requestedHeight;
                }
                else
                {
                    data.Bounds.Left = 0;
                    data.Bounds.Right = screenWidth;
                    data.Bounds.Bottom = NativeMethods.GetSystemMetrics(NativeMethods.SmCyScreen);
                    data.Bounds.Top = data.Bounds.Bottom - requestedHeight;
                }

                var left = data.Bounds.Left;
                var top = data.Bounds.Top;
                var width = data.Bounds.Right - data.Bounds.Left;
                var windowHeight = data.Bounds.Bottom - data.Bounds.Top;
                NativeMethods.SHAppBarMessage(NativeMethods.AbmSetPos, ref data);

                if (!NativeMethods.SetWindowPos(
                    _handle,
                    IntPtr.Zero,
                    left,
                    top,
                    width,
                    windowHeight,
                    NativeMethods.SwpNoActivate | NativeMethods.SwpNoOwnerZOrder))
                {
                    throw new Win32Exception(Marshal.GetLastWin32Error());
                }
            }
            finally
            {
                _updating = false;
            }
        }

        private IntPtr WindowMessageHook(
            IntPtr hwnd,
            int message,
            IntPtr wParam,
            IntPtr lParam,
            ref bool handled)
        {
            if ((uint)message == CallbackMessage && wParam.ToInt32() == NativeMethods.AbnPosChanged)
            {
                SetPosition();
            }
            else if (message == NativeMethods.WmDisplayChange ||
                message == NativeMethods.WmDpiChanged)
            {
                SetPosition();
            }

            return IntPtr.Zero;
        }
    }
}
