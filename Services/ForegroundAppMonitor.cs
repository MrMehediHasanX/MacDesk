using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using MacDesk.Interop;

namespace MacDesk.Services
{
    internal sealed class ActiveApplicationChangedEventArgs : EventArgs
    {
        internal ActiveApplicationChangedEventArgs(string name)
        {
            Name = name;
        }

        internal string Name { get; private set; }
    }

    internal sealed class ForegroundAppMonitor : IDisposable
    {
        private readonly IntPtr _ownWindow;
        private readonly uint _ownProcessId;
        private readonly NativeMethods.WinEventDelegate _callback;
        private IntPtr _hook;

        internal ForegroundAppMonitor(IntPtr ownWindow)
        {
            _ownWindow = ownWindow;
            using (var process = Process.GetCurrentProcess())
            {
                _ownProcessId = (uint)process.Id;
            }
            _callback = OnForegroundChanged;
        }

        internal event EventHandler<ActiveApplicationChangedEventArgs> ActiveApplicationChanged;

        internal void Start()
        {
            _hook = NativeMethods.SetWinEventHook(
                NativeMethods.EventSystemForeground,
                NativeMethods.EventSystemForeground,
                IntPtr.Zero,
                _callback,
                0,
                0,
                NativeMethods.WineventOutOfContext);

            if (_hook == IntPtr.Zero)
            {
                throw new Win32Exception(Marshal.GetLastWin32Error(), "Could not monitor foreground application changes.");
            }

            UpdateForegroundApplication();
        }

        public void Dispose()
        {
            if (_hook == IntPtr.Zero)
            {
                return;
            }

            NativeMethods.UnhookWinEvent(_hook);
            _hook = IntPtr.Zero;
        }

        private void OnForegroundChanged(
            IntPtr hook,
            uint eventType,
            IntPtr window,
            int objectId,
            int childId,
            uint eventThread,
            uint eventTime)
        {
            UpdateForegroundApplication();
        }

        private void UpdateForegroundApplication()
        {
            var foregroundWindow = NativeMethods.GetForegroundWindow();
            if (foregroundWindow == IntPtr.Zero || foregroundWindow == _ownWindow)
            {
                return;
            }

            uint processId;
            NativeMethods.GetWindowThreadProcessId(foregroundWindow, out processId);
            if (processId == 0 || processId == _ownProcessId)
            {
                return;
            }

            string name;
            try
            {
                using (var process = Process.GetProcessById((int)processId))
                {
                    name = process.ProcessName;
                    try
                    {
                        var mainModule = process.MainModule;
                        if (mainModule != null)
                        {
                            var description = FileVersionInfo.GetVersionInfo(mainModule.FileName).FileDescription;
                            if (!string.IsNullOrWhiteSpace(description))
                            {
                                name = description;
                            }
                        }
                    }
                    catch (Win32Exception)
                    {
                        Trace.TraceWarning("MacDesk could not read the foreground application's display name.");
                    }
                    catch (InvalidOperationException)
                    {
                        Trace.TraceWarning("The foreground application exited while MacDesk was reading its display name.");
                    }
                    catch (NotSupportedException)
                    {
                        Trace.TraceWarning("MacDesk could not read the foreground application's executable details.");
                    }
                }
            }
            catch (ArgumentException)
            {
                return;
            }
            catch (InvalidOperationException)
            {
                return;
            }
            catch (Win32Exception)
            {
                return;
            }

            var handler = ActiveApplicationChanged;
            if (handler != null)
            {
                handler(this, new ActiveApplicationChangedEventArgs(name));
            }
        }
    }
}
