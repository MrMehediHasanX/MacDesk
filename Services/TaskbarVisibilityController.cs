using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using MacDesk.Interop;

namespace MacDesk.Services
{
    internal sealed class TaskbarVisibilityController : IDisposable
    {
        private const string MutexName = @"Local\MacDesk.TaskbarVisibility";
        private const int StateSignature = 0x4D44534B;
        private const int StateVersion = 1;
        private const int MaximumStateFileSize = 4096;

        private readonly object _sync = new object();
        private readonly string _statePath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "MacDesk",
            "taskbar-state.bin");
        private readonly NativeMethods.WinEventDelegate _taskbarEventCallback;
        private Mutex _instanceMutex;
        private IntPtr _taskbarEventsHook;
        private TaskbarSnapshot _originalState;
        private bool _ownsMutex;
        private bool _restored;

        internal TaskbarVisibilityController()
        {
            _taskbarEventCallback = OnTaskbarWindowEvent;
        }

        internal bool Start()
        {
            bool createdNew;
            _instanceMutex = new Mutex(true, MutexName, out createdNew);
            if (!createdNew)
            {
                _instanceMutex.Dispose();
                _instanceMutex = null;
                return false;
            }

            _ownsMutex = true;
            RecoverPreviousRun();
            _originalState = CaptureState();
            SaveState(_originalState);

            try
            {
                RegisterTaskbarEvents();
                SetTaskbarVisibility(false);
                return true;
            }
            catch (InvalidOperationException)
            {
                Restore();
                throw;
            }
        }

        internal void Restore()
        {
            lock (_sync)
            {
                if (_originalState == null || _restored)
                {
                    return;
                }

                UnregisterTaskbarEvents();
                ApplyState(_originalState);
                File.Delete(_statePath);
                _restored = true;
            }
        }

        public void Dispose()
        {
            if (_instanceMutex == null)
            {
                return;
            }

            if (_ownsMutex)
            {
                _instanceMutex.ReleaseMutex();
                _ownsMutex = false;
            }

            _instanceMutex.Dispose();
            _instanceMutex = null;
        }

        private void RecoverPreviousRun()
        {
            if (!File.Exists(_statePath))
            {
                return;
            }

            var savedState = ReadState();
            ApplyState(savedState);
            File.Delete(_statePath);
        }

        private TaskbarSnapshot CaptureState()
        {
            var windows = GetTaskbarWindows();
            if (windows.Count == 0)
            {
                throw new InvalidOperationException("MacDesk could not find the Windows taskbar.");
            }

            var appBarData = new NativeMethods.AppBarData
            {
                Size = (uint)System.Runtime.InteropServices.Marshal.SizeOf(
                    typeof(NativeMethods.AppBarData))
            };
            var appBarState = NativeMethods.SHAppBarMessage(
                NativeMethods.AbmGetState,
                ref appBarData).ToInt32();

            var snapshot = new TaskbarSnapshot { AppBarState = appBarState };
            foreach (var window in windows)
            {
                snapshot.Windows.Add(new TaskbarWindowState(
                    window.ClassName,
                    NativeMethods.IsWindowVisible(window.Handle)));
            }

            return snapshot;
        }

        private void SaveState(TaskbarSnapshot state)
        {
            var directory = Path.GetDirectoryName(_statePath);
            Directory.CreateDirectory(directory);
            var temporaryPath = _statePath + ".tmp";

            using (var stream = new FileStream(
                temporaryPath,
                FileMode.Create,
                FileAccess.Write,
                FileShare.None))
            {
                using (var writer = new BinaryWriter(stream, Encoding.UTF8, true))
                {
                    writer.Write(StateSignature);
                    writer.Write(StateVersion);
                    writer.Write(state.AppBarState);
                    writer.Write(state.Windows.Count);
                    foreach (var window in state.Windows)
                    {
                        writer.Write(window.ClassName);
                        writer.Write(window.IsVisible);
                    }
                }

                stream.Flush(true);
            }

            File.Move(temporaryPath, _statePath);
        }

        private TaskbarSnapshot ReadState()
        {
            var fileInfo = new FileInfo(_statePath);
            if (fileInfo.Length <= 0 || fileInfo.Length > MaximumStateFileSize)
            {
                throw new InvalidDataException("The saved MacDesk taskbar recovery state is invalid.");
            }

            using (var stream = new FileStream(_statePath, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (var reader = new BinaryReader(stream, Encoding.UTF8))
            {
                if (reader.ReadInt32() != StateSignature ||
                    reader.ReadInt32() != StateVersion)
                {
                    throw new InvalidDataException("The saved MacDesk taskbar recovery state is invalid.");
                }

                var appBarState = reader.ReadInt32();
                if ((appBarState & ~(NativeMethods.AbsAutoHide | NativeMethods.AbsAlwaysOnTop)) != 0)
                {
                    throw new InvalidDataException("The saved Windows taskbar state contains invalid flags.");
                }

                var count = reader.ReadInt32();
                if (count < 1 || count > 32)
                {
                    throw new InvalidDataException("The saved Windows taskbar list is invalid.");
                }

                var snapshot = new TaskbarSnapshot { AppBarState = appBarState };
                for (var i = 0; i < count; i++)
                {
                    var className = reader.ReadString();
                    if (!string.Equals(className, "Shell_TrayWnd", StringComparison.Ordinal) &&
                        !string.Equals(className, "Shell_SecondaryTrayWnd", StringComparison.Ordinal))
                    {
                        throw new InvalidDataException("The saved Windows taskbar list is invalid.");
                    }

                    snapshot.Windows.Add(new TaskbarWindowState(className, reader.ReadBoolean()));
                }

                if (stream.Position != stream.Length ||
                    !snapshot.Windows.Exists(delegate(TaskbarWindowState window)
                    {
                        return window.ClassName == "Shell_TrayWnd";
                    }))
                {
                    throw new InvalidDataException("The saved Windows taskbar recovery state is incomplete.");
                }

                return snapshot;
            }
        }

        private void SetTaskbarVisibility(bool visible)
        {
            var windows = GetTaskbarWindows();
            if (windows.Count == 0)
            {
                throw new InvalidOperationException("MacDesk could not find the Windows taskbar.");
            }

            foreach (var window in windows)
            {
                if (!NativeMethods.IsWindow(window.Handle))
                {
                    throw new InvalidOperationException("The Windows taskbar changed while MacDesk was starting.");
                }

                NativeMethods.ShowWindow(
                    window.Handle,
                    visible ? NativeMethods.SwShow : NativeMethods.SwHide);
            }
        }

        private void RegisterTaskbarEvents()
        {
            _taskbarEventsHook = NativeMethods.SetWinEventHook(
                NativeMethods.EventObjectCreate,
                NativeMethods.EventObjectShow,
                IntPtr.Zero,
                _taskbarEventCallback,
                0,
                0,
                NativeMethods.WineventOutOfContext | NativeMethods.WineventSkipOwnProcess);
            if (_taskbarEventsHook == IntPtr.Zero)
            {
                throw new System.ComponentModel.Win32Exception(
                    System.Runtime.InteropServices.Marshal.GetLastWin32Error(),
                    "MacDesk could not monitor Windows taskbar restarts.");
            }
        }

        private void UnregisterTaskbarEvents()
        {
            if (_taskbarEventsHook != IntPtr.Zero)
            {
                NativeMethods.UnhookWinEvent(_taskbarEventsHook);
                _taskbarEventsHook = IntPtr.Zero;
            }
        }

        private void OnTaskbarWindowEvent(
            IntPtr hook,
            uint eventType,
            IntPtr window,
            int objectId,
            int childId,
            uint eventThread,
            uint eventTime)
        {
            if ((eventType != NativeMethods.EventObjectCreate &&
                eventType != NativeMethods.EventObjectShow) ||
                window == IntPtr.Zero ||
                objectId != NativeMethods.ObjIdWindow ||
                childId != NativeMethods.ChildIdSelf)
            {
                return;
            }

            var className = new StringBuilder(64);
            NativeMethods.GetClassName(window, className, className.Capacity);
            var name = className.ToString();
            if (name == "Shell_TrayWnd" || name == "Shell_SecondaryTrayWnd")
            {
                NativeMethods.ShowWindow(window, NativeMethods.SwHide);
            }
        }

        private static void ApplyState(TaskbarSnapshot snapshot)
        {
            var appBarData = new NativeMethods.AppBarData
            {
                Size = (uint)System.Runtime.InteropServices.Marshal.SizeOf(
                    typeof(NativeMethods.AppBarData)),
                Parameter = new IntPtr(snapshot.AppBarState)
            };
            NativeMethods.SHAppBarMessage(NativeMethods.AbmSetState, ref appBarData);

            var currentWindows = GetTaskbarWindows();
            if (currentWindows.Count == 0)
            {
                throw new InvalidOperationException("MacDesk could not restore the Windows taskbar because it is unavailable.");
            }

            var savedVisibility = new Dictionary<string, Queue<bool>>(StringComparer.Ordinal);
            var primaryVisible = true;
            foreach (var savedWindow in snapshot.Windows)
            {
                Queue<bool> visibilityQueue;
                if (!savedVisibility.TryGetValue(savedWindow.ClassName, out visibilityQueue))
                {
                    visibilityQueue = new Queue<bool>();
                    savedVisibility.Add(savedWindow.ClassName, visibilityQueue);
                }

                visibilityQueue.Enqueue(savedWindow.IsVisible);
                if (savedWindow.ClassName == "Shell_TrayWnd")
                {
                    primaryVisible = savedWindow.IsVisible;
                }
            }

            foreach (var currentWindow in currentWindows)
            {
                Queue<bool> visibilityQueue;
                var shouldBeVisible = primaryVisible;
                if (savedVisibility.TryGetValue(currentWindow.ClassName, out visibilityQueue) &&
                    visibilityQueue.Count > 0)
                {
                    shouldBeVisible = visibilityQueue.Dequeue();
                }

                NativeMethods.ShowWindow(
                    currentWindow.Handle,
                    shouldBeVisible ? NativeMethods.SwShow : NativeMethods.SwHide);
            }
        }

        private static List<TaskbarWindow> GetTaskbarWindows()
        {
            var windows = new List<TaskbarWindow>();
            var primary = NativeMethods.FindWindow("Shell_TrayWnd", null);
            if (primary != IntPtr.Zero)
            {
                windows.Add(new TaskbarWindow(primary, "Shell_TrayWnd"));
            }

            var previous = IntPtr.Zero;
            IntPtr secondary;
            while ((secondary = NativeMethods.FindWindowEx(
                IntPtr.Zero,
                previous,
                "Shell_SecondaryTrayWnd",
                null)) != IntPtr.Zero)
            {
                windows.Add(new TaskbarWindow(secondary, "Shell_SecondaryTrayWnd"));
                previous = secondary;
            }

            return windows;
        }

        private sealed class TaskbarSnapshot
        {
            internal int AppBarState;
            internal readonly List<TaskbarWindowState> Windows = new List<TaskbarWindowState>();
        }

        private sealed class TaskbarWindowState
        {
            internal TaskbarWindowState(string className, bool isVisible)
            {
                ClassName = className;
                IsVisible = isVisible;
            }

            internal string ClassName;
            internal bool IsVisible;
        }

        private sealed class TaskbarWindow
        {
            internal TaskbarWindow(IntPtr handle, string className)
            {
                Handle = handle;
                ClassName = className;
            }

            internal IntPtr Handle;
            internal string ClassName;
        }
    }
}
