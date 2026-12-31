using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;
using MacDesk.Interop;

namespace MacDesk.Services
{
    internal sealed class DockEntry : INotifyPropertyChanged
    {
        private bool _isRunning;
        private bool _isLastItem;
        private bool _isActive;

        internal DockEntry(
            string name,
            BitmapSource icon,
            bool isPinned,
            string shortcutPath,
            string executablePath,
            string arguments,
            string appUserModelId,
            string argumentAppId,
            string identity)
        {
            Name = name;
            Icon = icon;
            IsPinned = isPinned;
            ShortcutPath = shortcutPath ?? string.Empty;
            ExecutablePath = executablePath ?? string.Empty;
            Arguments = arguments ?? string.Empty;
            AppUserModelId = appUserModelId ?? string.Empty;
            ArgumentAppId = argumentAppId ?? string.Empty;
            Identity = identity ?? string.Empty;
            Windows = new List<WindowSnapshot>();
        }

        public event PropertyChangedEventHandler PropertyChanged;

        public string Name { get; private set; }

        public BitmapSource Icon { get; private set; }

        public bool IsRunning
        {
            get { return _isRunning; }
            internal set
            {
                if (_isRunning == value)
                {
                    return;
                }

                _isRunning = value;
                OnPropertyChanged("IsRunning");
            }
        }

        public bool IsLastItem
        {
            get { return _isLastItem; }
            internal set
            {
                if (_isLastItem == value)
                {
                    return;
                }

                _isLastItem = value;
                OnPropertyChanged("IsLastItem");
            }
        }

        public bool IsActive
        {
            get { return _isActive; }
            internal set
            {
                if (_isActive == value)
                {
                    return;
                }

                _isActive = value;
                OnPropertyChanged("IsActive");
            }
        }

        internal bool IsPinned { get; private set; }

        internal string ShortcutPath { get; private set; }

        internal string ExecutablePath { get; private set; }

        internal string Arguments { get; private set; }

        internal string AppUserModelId { get; private set; }

        internal string ArgumentAppId { get; private set; }

        internal string Identity { get; private set; }

        internal List<WindowSnapshot> Windows { get; set; }

        internal void UpdateFrom(DockEntry source)
        {
            if (Name != source.Name)
            {
                Name = source.Name;
                OnPropertyChanged("Name");
            }

            if (!ReferenceEquals(Icon, source.Icon))
            {
                if (source.Icon != null)
                {
                    Icon = source.Icon;
                    OnPropertyChanged("Icon");
                }
            }

            IsPinned = source.IsPinned;
            ShortcutPath = source.ShortcutPath;
            ExecutablePath = source.ExecutablePath;
            Arguments = source.Arguments;
            AppUserModelId = source.AppUserModelId;
            ArgumentAppId = source.ArgumentAppId;
            Identity = source.Identity;
        }

        private void OnPropertyChanged(string propertyName)
        {
            var handler = PropertyChanged;
            if (handler != null)
            {
                handler(this, new PropertyChangedEventArgs(propertyName));
            }
        }
    }

    internal sealed class WindowSnapshot
    {
        internal IntPtr Handle;
        internal uint ProcessId;
        internal string Title;
        internal string ExecutablePath;
        internal string ProcessName;
        internal string AppUserModelId;
        internal long ProcessStartTime;
        internal long EventOrder;
        internal int EnumerationOrder;
        internal string Identity;
    }

    internal sealed class DockService : INotifyPropertyChanged, IDisposable
    {
        private const string TaskbarPinsRelativePath =
            @"Microsoft\Internet Explorer\Quick Launch\User Pinned\TaskBar";
        private const string TaskbandRegistryPath =
            @"Software\Microsoft\Windows\CurrentVersion\Explorer\Taskband";
        private const string TaskbarOrderFileName = "order.txt";
        private const int RefreshDelayMilliseconds = 150;
        private static readonly HashSet<string> ExcludedWindowClasses =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "Progman",
                "WorkerW",
                "Shell_TrayWnd",
                "Shell_SecondaryTrayWnd",
                "NotifyIconOverflowWindow"
            };
        private static readonly HashSet<string> ExplorerWindowClasses =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "CabinetWClass",
                "ExploreWClass"
            };

        private readonly Dispatcher _dispatcher;
        private readonly uint _ownProcessId;
        private readonly DispatcherTimer _refreshTimer;
        private readonly NativeMethods.WinEventDelegate _windowEventCallback;
        private readonly NativeMethods.EnumWindowsDelegate _enumWindowsCallback;
        private readonly ManualResetEvent _registryWatcherStop = new ManualResetEvent(false);
        private readonly object _eventOrderLock = new object();
        private readonly Dictionary<IntPtr, long> _windowEventOrders =
            new Dictionary<IntPtr, long>();
        private readonly Dictionary<string, DockEntry> _runningEntries =
            new Dictionary<string, DockEntry>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, long> _openOrder =
            new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, BitmapSource> _iconCache =
            new Dictionary<string, BitmapSource>(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<IntPtr, string> _windowAppIds =
            new Dictionary<IntPtr, string>();
        private static BitmapSource _fallbackApplicationIcon;

        private FileSystemWatcher _pinWatcher;
        private Thread _registryWatcherThread;
        private IntPtr _windowEventsHook;
        private IntPtr _stateChangesHook;
        private IntPtr _foregroundEventsHook;
        private List<DockEntry> _pinCatalog = new List<DockEntry>();
        private List<WindowSnapshot> _windowSnapshot = new List<WindowSnapshot>();
        private bool _hasDivider;
        private bool _initialRefresh = true;
        private volatile bool _disposed;
        private bool _cloakQueryFailureLogged;
        private int _pinsDirty = 1;
        private int _orderDirty = 1;
        private int _refreshQueued;
        private long _windowEventSequence;
        private long _nextOpenOrder;

        internal DockService(Dispatcher dispatcher)
        {
            _dispatcher = dispatcher;
            PinnedItems = new ObservableCollection<DockEntry>();
            RunningItems = new ObservableCollection<DockEntry>();
            using (var process = Process.GetCurrentProcess())
            {
                _ownProcessId = (uint)process.Id;
            }
            _windowEventCallback = OnWindowEvent;
            _enumWindowsCallback = EnumerateWindow;
            _refreshTimer = new DispatcherTimer(DispatcherPriority.Background)
            {
                Interval = TimeSpan.FromMilliseconds(RefreshDelayMilliseconds)
            };
            _refreshTimer.Tick += RefreshTimer_Tick;
        }

        public event PropertyChangedEventHandler PropertyChanged;

        public ObservableCollection<DockEntry> PinnedItems { get; private set; }

        public ObservableCollection<DockEntry> RunningItems { get; private set; }

        public bool HasDivider
        {
            get { return _hasDivider; }
            private set
            {
                if (_hasDivider == value)
                {
                    return;
                }

                _hasDivider = value;
                OnPropertyChanged("HasDivider");
            }
        }

        internal void Start()
        {
            RegisterWindowEvents();
            StartPinnedShortcutWatcher();
            Refresh();
            StartTaskbandRegistryWatcher();
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _refreshTimer.Stop();

            if (_pinWatcher != null)
            {
                _pinWatcher.EnableRaisingEvents = false;
                _pinWatcher.Dispose();
            }

            if (_windowEventsHook != IntPtr.Zero)
            {
                NativeMethods.UnhookWinEvent(_windowEventsHook);
                _windowEventsHook = IntPtr.Zero;
            }

            if (_stateChangesHook != IntPtr.Zero)
            {
                NativeMethods.UnhookWinEvent(_stateChangesHook);
                _stateChangesHook = IntPtr.Zero;
            }

            if (_foregroundEventsHook != IntPtr.Zero)
            {
                NativeMethods.UnhookWinEvent(_foregroundEventsHook);
                _foregroundEventsHook = IntPtr.Zero;
            }

            if (_foregroundEventsHook != IntPtr.Zero)
            {
                NativeMethods.UnhookWinEvent(_foregroundEventsHook);
                _foregroundEventsHook = IntPtr.Zero;
            }

            _registryWatcherStop.Set();
            if (_registryWatcherThread != null && _registryWatcherThread.IsAlive)
            {
                _registryWatcherThread.Join(500);
            }

            _registryWatcherStop.Dispose();
        }

        internal void ActivateOrLaunch(DockEntry entry)
        {
            var foreground = NativeMethods.GetForegroundWindow();
            var target = FindTargetWindow(entry, foreground);
            if (target != null)
            {
                if (IsForegroundWindow(target.Handle, foreground))
                {
                    NativeMethods.ShowWindowAsync(target.Handle, NativeMethods.SwMinimize);
                    return;
                }

                if (NativeMethods.IsIconic(target.Handle))
                {
                    NativeMethods.ShowWindowAsync(target.Handle, NativeMethods.SwRestore);
                }

                NativeMethods.BringWindowToTop(target.Handle);
                if (!NativeMethods.SetForegroundWindow(target.Handle))
                {
                    Trace.TraceWarning("Windows did not allow MacDesk to activate " + entry.Name + ".");
                    if (entry.IsPinned)
                    {
                        LaunchPinnedEntry(entry);
                    }
                    else
                    {
                        MessageBox.Show(
                            "Windows did not allow MacDesk to activate " + entry.Name + ".",
                            "MacDesk",
                            MessageBoxButton.OK,
                            MessageBoxImage.Warning);
                    }
                }

                return;
            }

            if (!entry.IsPinned)
            {
                return;
            }

            LaunchPinnedEntry(entry);
        }

        private static string ReadWindowTitle(IntPtr window)
        {
            var length = NativeMethods.GetWindowTextLength(window);
            if (length <= 0)
            {
                return string.Empty;
            }

            var title = new StringBuilder(length + 1);
            var charactersRead = NativeMethods.GetWindowText(window, title, title.Capacity);
            return charactersRead > 0 ? title.ToString() : string.Empty;
        }

        internal void LaunchNewInstance(DockEntry entry)
        {
            if (entry == null)
            {
                return;
            }

            if (entry.IsPinned)
            {
                LaunchPinnedEntry(entry);
                return;
            }

            ProcessStartInfo startInfo;
            if (!string.IsNullOrWhiteSpace(entry.AppUserModelId))
            {
                startInfo = new ProcessStartInfo(
                    "explorer.exe",
                    @"shell:AppsFolder\" + entry.AppUserModelId)
                {
                    UseShellExecute = true
                };
            }
            else if (!string.IsNullOrWhiteSpace(entry.ExecutablePath) &&
                File.Exists(entry.ExecutablePath))
            {
                startInfo = new ProcessStartInfo(entry.ExecutablePath)
                {
                    UseShellExecute = true
                };
            }
            else
            {
                ReportLaunchFailure(entry.Name, "MacDesk could not find a launch target for this app.");
                return;
            }

            StartApplication(entry.Name, startInfo);
        }

        internal void ActivateWindow(WindowSnapshot window)
        {
            if (window == null || !NativeMethods.IsWindow(window.Handle))
            {
                return;
            }

            if (NativeMethods.IsIconic(window.Handle))
            {
                NativeMethods.ShowWindowAsync(window.Handle, NativeMethods.SwRestore);
            }

            NativeMethods.BringWindowToTop(window.Handle);
            if (!NativeMethods.SetForegroundWindow(window.Handle))
            {
                Trace.TraceWarning("Windows did not allow MacDesk to activate window " + window.Title + ".");
            }
        }

        internal void MinimizeWindow(WindowSnapshot window)
        {
            if (window != null && NativeMethods.IsWindow(window.Handle))
            {
                NativeMethods.ShowWindowAsync(window.Handle, NativeMethods.SwMinimize);
            }
        }

        internal void CloseWindow(WindowSnapshot window)
        {
            if (window != null && NativeMethods.IsWindow(window.Handle) &&
                !NativeMethods.PostMessage(window.Handle, NativeMethods.WmClose, IntPtr.Zero, IntPtr.Zero))
            {
                Trace.TraceWarning("MacDesk could not close window " + window.Title + ": " +
                    new Win32Exception(Marshal.GetLastWin32Error()).Message);
            }
        }

        private static void LaunchPinnedEntry(DockEntry entry)
        {
            StartApplication(
                entry.Name,
                new ProcessStartInfo(entry.ShortcutPath)
                {
                    UseShellExecute = true
                });
        }

        private static void StartApplication(string name, ProcessStartInfo startInfo)
        {
            try
            {
                Process.Start(startInfo);
            }
            catch (Win32Exception exception)
            {
                ReportLaunchFailure(name, exception.Message);
            }
            catch (InvalidOperationException exception)
            {
                ReportLaunchFailure(name, exception.Message);
            }
            catch (FileNotFoundException exception)
            {
                ReportLaunchFailure(name, exception.Message);
            }
        }

        private static void ReportLaunchFailure(string name, string details)
        {
            Trace.TraceError("MacDesk could not start " + name + ": " + details);
            MessageBox.Show(
                "MacDesk could not open " + name + ".\n\n" + details,
                "MacDesk",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }

        private void RegisterWindowEvents()
        {
            var flags = NativeMethods.WineventOutOfContext | NativeMethods.WineventSkipOwnProcess;
            _windowEventsHook = NativeMethods.SetWinEventHook(
                NativeMethods.EventObjectCreate,
                NativeMethods.EventObjectHide,
                IntPtr.Zero,
                _windowEventCallback,
                0,
                0,
                flags);
            if (_windowEventsHook == IntPtr.Zero)
            {
                throw new Win32Exception(
                    Marshal.GetLastWin32Error(),
                    "MacDesk could not monitor application windows for the dock.");
            }

            _stateChangesHook = NativeMethods.SetWinEventHook(
                NativeMethods.EventObjectStateChange,
                NativeMethods.EventObjectStateChange,
                IntPtr.Zero,
                _windowEventCallback,
                0,
                0,
                flags);
            if (_stateChangesHook == IntPtr.Zero)
            {
                NativeMethods.UnhookWinEvent(_windowEventsHook);
                _windowEventsHook = IntPtr.Zero;
                throw new Win32Exception(
                    Marshal.GetLastWin32Error(),
                    "MacDesk could not monitor application window state changes for the dock.");
            }

            _foregroundEventsHook = NativeMethods.SetWinEventHook(
                NativeMethods.EventSystemForeground,
                NativeMethods.EventSystemForeground,
                IntPtr.Zero,
                _windowEventCallback,
                0,
                0,
                flags);
            if (_foregroundEventsHook == IntPtr.Zero)
            {
                Trace.TraceWarning(
                    "MacDesk could not monitor the active application window: " +
                    new Win32Exception(Marshal.GetLastWin32Error()).Message);
            }
        }

        private void StartPinnedShortcutWatcher()
        {
            var folder = GetPinnedShortcutFolder();
            if (!Directory.Exists(folder))
            {
                Trace.TraceWarning("MacDesk could not find the Windows taskbar pinned-shortcut folder: " + folder);
                return;
            }

            _pinWatcher = new FileSystemWatcher(folder, "*.lnk")
            {
                IncludeSubdirectories = false,
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.CreationTime
            };
            _pinWatcher.Created += PinFolderChanged;
            _pinWatcher.Deleted += PinFolderChanged;
            _pinWatcher.Changed += PinFolderChanged;
            _pinWatcher.Renamed += PinShortcutRenamed;
            _pinWatcher.Error += PinWatcherError;
            _pinWatcher.EnableRaisingEvents = true;
        }

        private void StartTaskbandRegistryWatcher()
        {
            _registryWatcherThread = new Thread(WatchTaskbandOrder)
            {
                IsBackground = true,
                Name = "MacDesk taskbar order listener"
            };
            _registryWatcherThread.Start();
        }

        private void WatchTaskbandOrder()
        {
            using (var taskband = Registry.CurrentUser.OpenSubKey(TaskbandRegistryPath, false))
            using (var changed = new AutoResetEvent(false))
            {
                if (taskband == null)
                {
                    Trace.TraceWarning("MacDesk could not monitor Windows taskbar pin order changes.");
                    return;
                }

                var waitHandles = new WaitHandle[] { changed, _registryWatcherStop };
                while (!_registryWatcherStop.WaitOne(0))
                {
                    var result = NativeMethods.RegNotifyChangeKeyValue(
                        taskband.Handle.DangerousGetHandle(),
                        false,
                        NativeMethods.RegNotifyChangeLastSet,
                        changed.SafeWaitHandle.DangerousGetHandle(),
                        true);
                    if (result != 0)
                    {
                        Trace.TraceWarning("MacDesk could not monitor Windows taskbar pin order changes: " + result);
                        return;
                    }

                    if (WaitHandle.WaitAny(waitHandles) == 1)
                    {
                        return;
                    }

                    QueueRefresh(false, true);
                }
            }
        }

        private void PinFolderChanged(object sender, FileSystemEventArgs e)
        {
            QueueRefresh(true, true);
        }

        private void PinShortcutRenamed(object sender, RenamedEventArgs e)
        {
            QueueRefresh(true, true);
        }

        private void PinWatcherError(object sender, ErrorEventArgs e)
        {
            Trace.TraceWarning("MacDesk's taskbar shortcut watcher reported an error: " + e.GetException().Message);
            QueueRefresh(true, true);
        }

        private void OnWindowEvent(
            IntPtr hook,
            uint eventType,
            IntPtr window,
            int objectId,
            int childId,
            uint eventThread,
            uint eventTime)
        {
            if (_disposed)
            {
                return;
            }

            if (eventType == NativeMethods.EventSystemForeground)
            {
                _dispatcher.BeginInvoke(
                    DispatcherPriority.DataBind,
                    new Action(() =>
                    {
                        if (!_disposed)
                        {
                            UpdateActiveState();
                        }
                    }));
                return;
            }

            if (window == IntPtr.Zero ||
                objectId != NativeMethods.ObjIdWindow ||
                childId != NativeMethods.ChildIdSelf)
            {
                return;
            }

            lock (_eventOrderLock)
            {
                if (eventType == NativeMethods.EventObjectCreate ||
                    eventType == NativeMethods.EventObjectShow)
                {
                    if (!_windowEventOrders.ContainsKey(window))
                    {
                        _windowEventOrders.Add(window, Interlocked.Increment(ref _windowEventSequence));
                    }
                }
                else if (eventType == NativeMethods.EventObjectDestroy)
                {
                    _windowEventOrders.Remove(window);
                    _windowAppIds.Remove(window);
                }
            }

            QueueRefresh(false, false);
        }

        private void QueueRefresh(bool pinsChanged, bool orderChanged)
        {
            if (_disposed)
            {
                return;
            }

            if (pinsChanged)
            {
                Interlocked.Exchange(ref _pinsDirty, 1);
            }

            if (orderChanged)
            {
                Interlocked.Exchange(ref _orderDirty, 1);
            }

            if (Interlocked.Exchange(ref _refreshQueued, 1) != 0)
            {
                return;
            }

            _dispatcher.BeginInvoke(
                DispatcherPriority.Background,
                new Action(() =>
                {
                    Interlocked.Exchange(ref _refreshQueued, 0);
                    if (_disposed)
                    {
                        return;
                    }

                    _refreshTimer.Stop();
                    _refreshTimer.Start();
                }));
        }

        private void RefreshTimer_Tick(object sender, EventArgs e)
        {
            _refreshTimer.Stop();
            if (!_disposed)
            {
                Refresh();
            }
        }

        private void Refresh()
        {
            if (Interlocked.Exchange(ref _pinsDirty, 0) != 0)
            {
                ReloadPinnedShortcuts();
                Interlocked.Exchange(ref _orderDirty, 1);
            }

            if (Interlocked.Exchange(ref _orderDirty, 0) != 0)
            {
                ApplyPinnedOrder();
            }

            _windowSnapshot = CaptureWindows();
            UpdatePinnedRunningState();
            UpdateUnpinnedRunningItems();
            UpdateActiveState();
            HasDivider = PinnedItems.Count > 0 && RunningItems.Count > 0;
        }

        private void ReloadPinnedShortcuts()
        {
            var folder = GetPinnedShortcutFolder();
            var entries = new List<DockEntry>();
            if (Directory.Exists(folder))
            {
                foreach (var shortcutPath in Directory.GetFiles(folder, "*.lnk", SearchOption.TopDirectoryOnly))
                {
                    var entry = ReadPinnedShortcut(shortcutPath);
                    if (entry != null)
                    {
                        entries.Add(entry);
                    }
                }
            }

            _pinCatalog = entries;
        }

        private DockEntry ReadPinnedShortcut(string shortcutPath)
        {
            var name = Path.GetFileNameWithoutExtension(shortcutPath);
            var targetPath = string.Empty;
            var arguments = string.Empty;
            var iconLocation = string.Empty;
            ReadShortcutProperties(
                shortcutPath,
                out targetPath,
                out arguments,
                out iconLocation);

            if (string.IsNullOrWhiteSpace(targetPath) &&
                string.Equals(name, "File Explorer", StringComparison.OrdinalIgnoreCase))
            {
                targetPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
            }

            targetPath = NormalizePath(targetPath);
            string appUserModelId = null;
            try
            {
                appUserModelId = ShellPropertyStore.GetAppUserModelIdForFile(shortcutPath);
            }
            catch (COMException exception)
            {
                Trace.TraceWarning("MacDesk could not read the application identity for " + name + ": " + exception.Message);
            }

            var argumentAppId = ReadArgumentAppId(arguments);
            if (string.IsNullOrWhiteSpace(appUserModelId))
            {
                appUserModelId = argumentAppId;
            }

            var icon = LoadPinnedIcon(iconLocation, appUserModelId, targetPath);
            if (icon == null)
            {
                Trace.TraceWarning("MacDesk could not read an icon for the pinned taskbar item: " + name);
                icon = CreateFallbackApplicationIcon();
            }

            return new DockEntry(
                name,
                icon,
                true,
                shortcutPath,
                targetPath,
                arguments,
                appUserModelId,
                argumentAppId,
                string.Empty);
        }

        private static void ReadShortcutProperties(
            string shortcutPath,
            out string targetPath,
            out string arguments,
            out string iconLocation)
        {
            targetPath = string.Empty;
            arguments = string.Empty;
            iconLocation = string.Empty;
            object shell = null;
            object shortcut = null;

            try
            {
                var shellType = Type.GetTypeFromProgID("WScript.Shell");
                if (shellType == null)
                {
                    Trace.TraceWarning("MacDesk could not access Windows Script Host to read a pinned shortcut.");
                    return;
                }

                shell = Activator.CreateInstance(shellType);
                shortcut = shellType.InvokeMember(
                    "CreateShortcut",
                    BindingFlags.InvokeMethod,
                    null,
                    shell,
                    new object[] { shortcutPath });
                targetPath = ReadShortcutString(shortcut, "TargetPath");
                arguments = ReadShortcutString(shortcut, "Arguments");
                iconLocation = ReadShortcutString(shortcut, "IconLocation");
            }
            catch (COMException exception)
            {
                Trace.TraceWarning("MacDesk could not read pinned shortcut details: " + exception.Message);
            }
            catch (TargetInvocationException exception)
            {
                Trace.TraceWarning("MacDesk could not read pinned shortcut details: " + exception.Message);
            }
            finally
            {
                if (shortcut != null && Marshal.IsComObject(shortcut))
                {
                    Marshal.ReleaseComObject(shortcut);
                }

                if (shell != null && Marshal.IsComObject(shell))
                {
                    Marshal.ReleaseComObject(shell);
                }
            }
        }

        private static string ReadShortcutString(object shortcut, string propertyName)
        {
            if (shortcut == null)
            {
                return string.Empty;
            }

            var value = shortcut.GetType().InvokeMember(
                propertyName,
                BindingFlags.GetProperty,
                null,
                shortcut,
                null);
            return value as string ?? string.Empty;
        }

        private void ApplyPinnedOrder()
        {
            var names = new List<string>();
            foreach (var entry in _pinCatalog)
            {
                names.Add(Path.GetFileName(entry.ShortcutPath));
            }

            List<string> orderedNames;
            if (!TaskbarPinOrder.TryRead(names, out orderedNames))
            {
                orderedNames = ReadOrderFile(names);
            }

            var byName = new Dictionary<string, DockEntry>(StringComparer.OrdinalIgnoreCase);
            foreach (var entry in _pinCatalog)
            {
                byName[Path.GetFileName(entry.ShortcutPath)] = entry;
            }

            var orderedEntries = new List<DockEntry>();
            var included = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var name in orderedNames)
            {
                DockEntry entry;
                if (byName.TryGetValue(name, out entry) && included.Add(name))
                {
                    orderedEntries.Add(entry);
                }
            }

            if (orderedEntries.Count != _pinCatalog.Count)
            {
                var missing = new List<DockEntry>();
                foreach (var entry in _pinCatalog)
                {
                    var fileName = Path.GetFileName(entry.ShortcutPath);
                    if (included.Add(fileName))
                    {
                        missing.Add(entry);
                    }
                }

                missing.Sort(delegate(DockEntry left, DockEntry right)
                {
                    return StringComparer.OrdinalIgnoreCase.Compare(
                        Path.GetFileName(left.ShortcutPath),
                        Path.GetFileName(right.ShortcutPath));
                });
                orderedEntries.AddRange(missing);
                Trace.TraceWarning("MacDesk could not determine the order of every taskbar pin; edit order.txt to specify any missing items.");
            }

            UpdateCollection(PinnedItems, orderedEntries, true);
        }

        private static List<string> ReadOrderFile(List<string> pinnedNames)
        {
            var orderPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, TaskbarOrderFileName);
            if (!File.Exists(orderPath))
            {
                Trace.TraceWarning("MacDesk could not read taskbar order from Windows; the order.txt fallback is missing.");
                return new List<string>();
            }

            var lines = File.ReadAllLines(orderPath);
            var configured = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var available = new HashSet<string>(pinnedNames, StringComparer.OrdinalIgnoreCase);
            var result = new List<string>();
            foreach (var line in lines)
            {
                var value = line.Trim();
                if (value.Length == 0)
                {
                    continue;
                }

                if (!value.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))
                {
                    value += ".lnk";
                }

                if (available.Contains(value) && configured.Add(value))
                {
                    result.Add(value);
                }
            }

            return result;
        }

        private void UpdatePinnedRunningState()
        {
            foreach (var pinnedEntry in PinnedItems)
            {
                var windows = new List<WindowSnapshot>();
                foreach (var window in _windowSnapshot)
                {
                    if (MatchesPinnedEntry(pinnedEntry, window))
                    {
                        windows.Add(window);
                    }
                }

                pinnedEntry.Windows = windows;
                pinnedEntry.IsRunning = windows.Count > 0;
            }
        }

        private void UpdateUnpinnedRunningItems()
        {
            var groups = new Dictionary<string, List<WindowSnapshot>>(StringComparer.OrdinalIgnoreCase);
            foreach (var window in _windowSnapshot)
            {
                if (IsPinnedWindow(window))
                {
                    continue;
                }

                List<WindowSnapshot> group;
                if (!groups.TryGetValue(window.Identity, out group))
                {
                    group = new List<WindowSnapshot>();
                    groups.Add(window.Identity, group);
                }

                group.Add(window);
            }

            foreach (var previousKey in new List<string>(_runningEntries.Keys))
            {
                if (!groups.ContainsKey(previousKey))
                {
                    _runningEntries.Remove(previousKey);
                    _openOrder.Remove(previousKey);
                }
            }

            var newKeys = new List<string>();
            foreach (var key in groups.Keys)
            {
                if (!_runningEntries.ContainsKey(key))
                {
                    newKeys.Add(key);
                }
            }

            if (_initialRefresh)
            {
                newKeys.Sort(delegate(string left, string right)
                {
                    return CompareWindowGroups(groups[left], groups[right]);
                });
                _initialRefresh = false;
            }
            else
            {
                newKeys.Sort(delegate(string left, string right)
                {
                    return CompareWindowEventOrder(groups[left], groups[right]);
                });
            }

            foreach (var key in newKeys)
            {
                _openOrder[key] = ++_nextOpenOrder;
            }

            var entries = new List<DockEntry>();
            foreach (var pair in groups)
            {
                DockEntry entry;
                if (!_runningEntries.TryGetValue(pair.Key, out entry))
                {
                    entry = CreateRunningEntry(pair.Key, pair.Value[0]);
                    if (entry == null)
                    {
                        continue;
                    }

                    _runningEntries.Add(pair.Key, entry);
                }

                entry.Windows = pair.Value;
                entry.IsRunning = true;
                entries.Add(entry);
            }

            entries.Sort(delegate(DockEntry left, DockEntry right)
            {
                return _openOrder[GetIdentityKey(left)].CompareTo(_openOrder[GetIdentityKey(right)]);
            });

            UpdateCollection(RunningItems, entries, false);
        }

        private void UpdateActiveState()
        {
            var foreground = NativeMethods.GetForegroundWindow();
            foreach (var entry in PinnedItems)
            {
                entry.IsActive = HasForegroundWindow(entry, foreground);
            }

            foreach (var entry in RunningItems)
            {
                entry.IsActive = HasForegroundWindow(entry, foreground);
            }
        }

        private static bool HasForegroundWindow(DockEntry entry, IntPtr foreground)
        {
            foreach (var window in entry.Windows)
            {
                if (IsForegroundWindow(window.Handle, foreground))
                {
                    return true;
                }
            }

            return false;
        }

        private static string GetIdentityKey(DockEntry entry)
        {
            return entry.Identity;
        }

        private static int CompareWindowGroups(List<WindowSnapshot> left, List<WindowSnapshot> right)
        {
            var leftStart = GetGroupStartTime(left);
            var rightStart = GetGroupStartTime(right);
            var compare = leftStart.CompareTo(rightStart);
            return compare != 0
                ? compare
                : GetGroupEnumerationOrder(left).CompareTo(GetGroupEnumerationOrder(right));
        }

        private static int CompareWindowEventOrder(List<WindowSnapshot> left, List<WindowSnapshot> right)
        {
            var leftEvent = GetGroupEventOrder(left);
            var rightEvent = GetGroupEventOrder(right);
            var compare = leftEvent.CompareTo(rightEvent);
            return compare != 0
                ? compare
                : CompareWindowGroups(left, right);
        }

        private static long GetGroupStartTime(List<WindowSnapshot> group)
        {
            var result = long.MaxValue;
            foreach (var window in group)
            {
                if (window.ProcessStartTime > 0 && window.ProcessStartTime < result)
                {
                    result = window.ProcessStartTime;
                }
            }

            return result;
        }

        private static long GetGroupEventOrder(List<WindowSnapshot> group)
        {
            var result = long.MaxValue;
            foreach (var window in group)
            {
                if (window.EventOrder > 0 && window.EventOrder < result)
                {
                    result = window.EventOrder;
                }
            }

            return result;
        }

        private static int GetGroupEnumerationOrder(List<WindowSnapshot> group)
        {
            var result = int.MaxValue;
            foreach (var window in group)
            {
                if (window.EnumerationOrder < result)
                {
                    result = window.EnumerationOrder;
                }
            }

            return result;
        }

        private DockEntry CreateRunningEntry(string identity, WindowSnapshot window)
        {
            BitmapSource icon;
            if (!_iconCache.TryGetValue(identity, out icon))
            {
                icon = LoadWindowIcon(window);
                if (icon == null)
                {
                    Trace.TraceWarning("MacDesk could not read an icon for the running application: " + window.ProcessName);
                    icon = CreateFallbackApplicationIcon();
                }

                _iconCache[identity] = icon;
            }

            var name = string.IsNullOrWhiteSpace(window.ProcessName)
                ? Path.GetFileNameWithoutExtension(window.ExecutablePath)
                : window.ProcessName;
            return new DockEntry(
                name,
                icon,
                false,
                string.Empty,
                window.ExecutablePath,
                string.Empty,
                window.AppUserModelId,
                string.Empty,
                identity);
        }

        private static BitmapSource CreateFallbackApplicationIcon()
        {
            if (_fallbackApplicationIcon != null)
            {
                return _fallbackApplicationIcon;
            }

            var drawing = new DrawingVisual();
            using (var context = drawing.RenderOpen())
            {
                var frame = new Rect(5, 7, 38, 34);
                var frameBrush = new SolidColorBrush(Color.FromRgb(232, 237, 244));
                var borderPen = new Pen(new SolidColorBrush(Color.FromRgb(102, 116, 137)), 2);
                var titleBrush = new SolidColorBrush(Color.FromRgb(0, 122, 255));
                frameBrush.Freeze();
                borderPen.Brush.Freeze();
                titleBrush.Freeze();
                context.DrawRoundedRectangle(frameBrush, borderPen, frame, 5, 5);
                context.DrawRoundedRectangle(titleBrush, null, new Rect(7, 9, 34, 7), 3, 3);
                context.DrawRectangle(
                    new SolidColorBrush(Color.FromRgb(190, 199, 212)),
                    null,
                    new Rect(11, 23, 13, 2));
                context.DrawRectangle(
                    new SolidColorBrush(Color.FromRgb(190, 199, 212)),
                    null,
                    new Rect(11, 29, 25, 2));
            }

            var bitmap = new RenderTargetBitmap(48, 48, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(drawing);
            bitmap.Freeze();
            _fallbackApplicationIcon = bitmap;
            return bitmap;
        }

        private bool IsPinnedWindow(WindowSnapshot window)
        {
            foreach (var entry in PinnedItems)
            {
                if (MatchesPinnedEntry(entry, window))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool MatchesPinnedEntry(DockEntry entry, WindowSnapshot window)
        {
            if (!string.IsNullOrWhiteSpace(entry.AppUserModelId) &&
                !string.IsNullOrWhiteSpace(window.AppUserModelId))
            {
                if (string.Equals(
                    entry.AppUserModelId,
                    window.AppUserModelId,
                    StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }

                if (!string.IsNullOrWhiteSpace(entry.ArgumentAppId) &&
                    window.AppUserModelId.IndexOf(entry.ArgumentAppId, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    return true;
                }

                if (!string.IsNullOrWhiteSpace(entry.ArgumentAppId))
                {
                    return false;
                }
            }

            if (!string.IsNullOrWhiteSpace(entry.ArgumentAppId))
            {
                return false;
            }

            return !string.IsNullOrWhiteSpace(entry.ExecutablePath) &&
                !string.IsNullOrWhiteSpace(window.ExecutablePath) &&
                string.Equals(
                    entry.ExecutablePath,
                    window.ExecutablePath,
                    StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsForegroundWindow(IntPtr window, IntPtr foreground)
        {
            return window == foreground ||
                (foreground != IntPtr.Zero && NativeMethods.GetAncestor(foreground, NativeMethods.GaRoot) == window);
        }

        private static WindowSnapshot FindTargetWindow(DockEntry entry, IntPtr foreground)
        {
            WindowSnapshot firstAvailable = null;
            WindowSnapshot firstVisible = null;
            foreach (var window in entry.Windows)
            {
                if (!NativeMethods.IsWindow(window.Handle))
                {
                    continue;
                }

                if (!NativeMethods.IsWindowVisible(window.Handle) &&
                    !NativeMethods.IsIconic(window.Handle))
                {
                    continue;
                }

                if (IsForegroundWindow(window.Handle, foreground))
                {
                    return window;
                }

                if (firstAvailable == null)
                {
                    firstAvailable = window;
                }

                if (!NativeMethods.IsIconic(window.Handle) && firstVisible == null)
                {
                    firstVisible = window;
                }
            }

            return firstVisible ?? firstAvailable;
        }

        private static void UpdateCollection(
            ObservableCollection<DockEntry> collection,
            List<DockEntry> entries,
            bool pinned)
        {
            for (var i = 0; i < entries.Count; i++)
            {
                var desired = entries[i];
                var desiredKey = pinned ? desired.ShortcutPath : desired.Identity;
                var existingIndex = -1;
                for (var candidateIndex = i; candidateIndex < collection.Count; candidateIndex++)
                {
                    var candidate = collection[candidateIndex];
                    var candidateKey = pinned ? candidate.ShortcutPath : candidate.Identity;
                    if (string.Equals(candidateKey, desiredKey, StringComparison.OrdinalIgnoreCase))
                    {
                        existingIndex = candidateIndex;
                        break;
                    }
                }

                if (existingIndex < 0)
                {
                    collection.Insert(i, desired);
                }
                else
                {
                    if (existingIndex != i)
                    {
                        collection.Move(existingIndex, i);
                    }

                    collection[i].UpdateFrom(desired);
                }
            }

            while (collection.Count > entries.Count)
            {
                collection.RemoveAt(collection.Count - 1);
            }

            for (var i = 0; i < collection.Count; i++)
            {
                collection[i].IsLastItem = i == collection.Count - 1;
            }
        }

        private List<WindowSnapshot> CaptureWindows()
        {
            var result = new List<WindowSnapshot>();
            var processCache = new Dictionary<uint, ProcessInformation>();
            _enumerationResult = result;
            _enumerationProcessCache = processCache;
            _enumerationIndex = 0;
            if (!NativeMethods.EnumWindows(_enumWindowsCallback, IntPtr.Zero))
            {
                Trace.TraceWarning("MacDesk could not enumerate open application windows: " +
                    new Win32Exception(Marshal.GetLastWin32Error()).Message);
            }

            _enumerationResult = null;
            _enumerationProcessCache = null;
            return result;
        }

        private List<WindowSnapshot> _enumerationResult;
        private Dictionary<uint, ProcessInformation> _enumerationProcessCache;
        private int _enumerationIndex;

        private bool EnumerateWindow(IntPtr window, IntPtr parameter)
        {
            if (!NativeMethods.IsWindowVisible(window) ||
                NativeMethods.GetAncestor(window, NativeMethods.GaRoot) != window)
            {
                return true;
            }

            uint processId;
            NativeMethods.GetWindowThreadProcessId(window, out processId);
            if (processId == 0 || processId == _ownProcessId)
            {
                return true;
            }

            int cloaked;
            var cloakResult = NativeMethods.DwmGetWindowAttribute(
                window,
                NativeMethods.DwmaCloaked,
                out cloaked,
                Marshal.SizeOf(typeof(int)));
            if (cloakResult >= 0)
            {
                if (cloaked != 0)
                {
                    return true;
                }
            }
            else if (!_cloakQueryFailureLogged)
            {
                _cloakQueryFailureLogged = true;
                Trace.TraceWarning("MacDesk could not determine whether an application window is cloaked: " +
                    cloakResult);
            }

            var extendedStyle = NativeMethods.GetWindowLongPtr(window, NativeMethods.GwlExStyle).ToInt64();
            if ((extendedStyle & NativeMethods.WsExToolWindow) != 0)
            {
                return true;
            }

            if (NativeMethods.GetWindow(window, NativeMethods.GwOwner) != IntPtr.Zero &&
                (extendedStyle & NativeMethods.WsExAppWindow) == 0)
            {
                return true;
            }

            var className = new StringBuilder(128);
            NativeMethods.GetClassName(window, className, className.Capacity);
            var windowClass = className.ToString();
            if (ExcludedWindowClasses.Contains(windowClass))
            {
                return true;
            }

            ProcessInformation process;
            if (!_enumerationProcessCache.TryGetValue(processId, out process))
            {
                process = ReadProcessInformation(processId);
                if (process == null)
                {
                    return true;
                }

                _enumerationProcessCache.Add(processId, process);
            }

            if (string.Equals(process.Name, "explorer", StringComparison.OrdinalIgnoreCase) &&
                !ExplorerWindowClasses.Contains(windowClass))
            {
                return true;
            }

            var title = ReadWindowTitle(window);
            if (string.Equals(process.Name, "explorer", StringComparison.OrdinalIgnoreCase) &&
                string.IsNullOrWhiteSpace(title))
            {
                return true;
            }

            var appUserModelId = GetWindowAppUserModelId(window);
            var identity = !string.IsNullOrWhiteSpace(appUserModelId)
                ? "app:" + appUserModelId
                : !string.IsNullOrWhiteSpace(process.Path)
                    ? "path:" + process.Path
                    : "process:" + processId.ToString(CultureInfo.InvariantCulture);

            long eventOrder;
            lock (_eventOrderLock)
            {
                _windowEventOrders.TryGetValue(window, out eventOrder);
            }

            _enumerationResult.Add(new WindowSnapshot
            {
                Handle = window,
                ProcessId = processId,
                Title = title,
                ExecutablePath = process.Path,
                ProcessName = process.Name,
                AppUserModelId = appUserModelId,
                ProcessStartTime = process.StartTime,
                EventOrder = eventOrder,
                EnumerationOrder = _enumerationIndex++,
                Identity = identity
            });
            return true;
        }

        private string GetWindowAppUserModelId(IntPtr window)
        {
            string value;
            lock (_eventOrderLock)
            {
                if (_windowAppIds.TryGetValue(window, out value))
                {
                    return value;
                }
            }

            try
            {
                value = ShellPropertyStore.GetAppUserModelIdForWindow(window);
            }
            catch (COMException exception)
            {
                Trace.TraceWarning("MacDesk could not read a window's application identity: " + exception.Message);
                value = null;
            }

            lock (_eventOrderLock)
            {
                string existingValue;
                if (_windowAppIds.TryGetValue(window, out existingValue))
                {
                    return existingValue;
                }

                _windowAppIds[window] = value ?? string.Empty;
                return _windowAppIds[window];
            }
        }

        private static ProcessInformation ReadProcessInformation(uint processId)
        {
            try
            {
                using (var process = Process.GetProcessById((int)processId))
                {
                    var result = new ProcessInformation
                    {
                        Name = process.ProcessName,
                        StartTime = long.MaxValue
                    };

                    try
                    {
                        var mainModule = process.MainModule;
                        if (mainModule != null)
                        {
                            result.Path = NormalizePath(mainModule.FileName);
                            var description = FileVersionInfo.GetVersionInfo(mainModule.FileName).FileDescription;
                            if (!string.IsNullOrWhiteSpace(description))
                            {
                                result.Name = description;
                            }
                        }

                        result.StartTime = process.StartTime.ToUniversalTime().Ticks;
                    }
                    catch (Win32Exception exception)
                    {
                        Trace.TraceWarning("MacDesk could not inspect a running process: " + exception.Message);
                    }
                    catch (InvalidOperationException)
                    {
                        result.StartTime = long.MaxValue;
                    }
                    catch (NotSupportedException)
                    {
                        result.StartTime = long.MaxValue;
                    }
                    catch (IOException exception)
                    {
                        Trace.TraceWarning("MacDesk could not read application details: " + exception.Message);
                    }

                    return result;
                }
            }
            catch (ArgumentException)
            {
                return null;
            }
            catch (InvalidOperationException)
            {
                return null;
            }
            catch (Win32Exception exception)
            {
                Trace.TraceWarning("MacDesk could not inspect a running process: " + exception.Message);
                return null;
            }
        }

        private static string NormalizePath(string path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return string.Empty;
            }

            var expanded = Environment.ExpandEnvironmentVariables(path.Trim().Trim('"'));
            try
            {
                return Path.GetFullPath(expanded);
            }
            catch (ArgumentException)
            {
                return expanded;
            }
            catch (PathTooLongException)
            {
                return expanded;
            }
        }

        private static string ReadArgumentAppId(string arguments)
        {
            if (string.IsNullOrWhiteSpace(arguments))
            {
                return string.Empty;
            }

            const string marker = "--app-id=";
            var start = arguments.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
            if (start < 0)
            {
                return string.Empty;
            }

            start += marker.Length;
            var end = arguments.IndexOfAny(new[] { ' ', '\t', '"' }, start);
            if (end < 0)
            {
                end = arguments.Length;
            }

            return arguments.Substring(start, end - start).Trim();
        }

        private static BitmapSource LoadPinnedIcon(
            string iconLocation,
            string appUserModelId,
            string targetPath)
        {
            var icon = LoadIconLocation(iconLocation);
            if (icon != null)
            {
                return icon;
            }

            icon = ShellIconExtractor.LoadApplicationIcon(appUserModelId);
            return icon ?? LoadFileIcon(targetPath, 0);
        }

        private static BitmapSource LoadWindowIcon(WindowSnapshot window)
        {
            if (!string.IsNullOrWhiteSpace(window.AppUserModelId))
            {
                var applicationIcon = ShellIconExtractor.LoadApplicationIcon(window.AppUserModelId);
                if (applicationIcon != null)
                {
                    return applicationIcon;
                }
            }

            var executableIcon = LoadFileIcon(window.ExecutablePath, 0);
            if (executableIcon != null)
            {
                return executableIcon;
            }

            var iconHandle = GetWindowIcon(window.Handle);
            if (iconHandle != IntPtr.Zero)
            {
                return CopyIcon(iconHandle, false);
            }

            return null;
        }

        private static IntPtr GetWindowIcon(IntPtr window)
        {
            IntPtr result;
            NativeMethods.SendMessageTimeout(
                window,
                NativeMethods.WmGetIcon,
                new IntPtr(NativeMethods.IconBig),
                IntPtr.Zero,
                NativeMethods.SmtoAbortIfHung | NativeMethods.SmtoBlock,
                150,
                out result);
            if (result != IntPtr.Zero)
            {
                return result;
            }

            NativeMethods.SendMessageTimeout(
                window,
                NativeMethods.WmGetIcon,
                new IntPtr(NativeMethods.IconSmall2),
                IntPtr.Zero,
                NativeMethods.SmtoAbortIfHung | NativeMethods.SmtoBlock,
                150,
                out result);
            if (result != IntPtr.Zero)
            {
                return result;
            }

            result = NativeMethods.GetClassLongPtr(window, NativeMethods.GclpHIcon);
            return result != IntPtr.Zero
                ? result
                : NativeMethods.GetClassLongPtr(window, NativeMethods.GclpHIconSmall);
        }

        private static BitmapSource LoadIconLocation(string iconLocation)
        {
            if (string.IsNullOrWhiteSpace(iconLocation))
            {
                return null;
            }

            var location = Environment.ExpandEnvironmentVariables(iconLocation.Trim().Trim('"'));
            var iconIndex = 0;
            var comma = location.LastIndexOf(',');
            int parsedIndex;
            if (comma > 0 && int.TryParse(
                location.Substring(comma + 1).Trim(),
                NumberStyles.Integer,
                CultureInfo.InvariantCulture,
                out parsedIndex))
            {
                location = location.Substring(0, comma).Trim().Trim('"');
                iconIndex = parsedIndex;
            }

            return LoadFileIcon(location, iconIndex);
        }

        private static BitmapSource LoadFileIcon(string path, int iconIndex)
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            {
                return null;
            }

            if (string.Equals(Path.GetExtension(path), ".ico", StringComparison.OrdinalIgnoreCase))
            {
                var iconFile = LoadIconFile(path);
                if (iconFile != null)
                {
                    return iconFile;
                }
            }

            if (iconIndex == 0)
            {
                var highResolutionIcon = ShellIconExtractor.Load(path);
                if (highResolutionIcon != null)
                {
                    return highResolutionIcon;
                }
            }
            else
            {
                IntPtr indexedIcon;
                uint resourceId;
                NativeMethods.PrivateExtractIcons(
                    path,
                    iconIndex,
                    256,
                    256,
                    out indexedIcon,
                    out resourceId,
                    1,
                    0);
                if (indexedIcon != IntPtr.Zero)
                {
                    var highResolutionIcon = CopyIcon(indexedIcon, true);
                    if (highResolutionIcon != null)
                    {
                        return highResolutionIcon;
                    }
                }
            }

            var large = new IntPtr[1];
            var small = new IntPtr[1];
            try
            {
                NativeMethods.ExtractIconEx(path, iconIndex, large, small, 1);
                var icon = large[0] != IntPtr.Zero ? large[0] : small[0];
                if (icon != IntPtr.Zero)
                {
                    var bitmap = CopyIcon(icon, false);
                    if (bitmap != null)
                    {
                        return bitmap;
                    }
                }
            }
            finally
            {
                if (large[0] != IntPtr.Zero)
                {
                    NativeMethods.DestroyIcon(large[0]);
                }

                if (small[0] != IntPtr.Zero && small[0] != large[0])
                {
                    NativeMethods.DestroyIcon(small[0]);
                }
            }

            var fileInfo = new NativeMethods.ShellFileInfo();
            var result = NativeMethods.SHGetFileInfo(
                path,
                0,
                out fileInfo,
                (uint)Marshal.SizeOf(typeof(NativeMethods.ShellFileInfo)),
                NativeMethods.ShgfiIcon | NativeMethods.ShgfiLargeIcon);
            if (result == IntPtr.Zero || fileInfo.Icon == IntPtr.Zero)
            {
                return null;
            }

            return CopyIcon(fileInfo.Icon, true);
        }

        private static BitmapSource LoadIconFile(string path)
        {
            try
            {
                var decoder = new IconBitmapDecoder(
                    new Uri(Path.GetFullPath(path)),
                    BitmapCreateOptions.None,
                    BitmapCacheOption.OnLoad);
                BitmapSource bestFit = null;
                long bestFitArea = -1;
                BitmapSource smallestOversized = null;
                long smallestOversizedArea = long.MaxValue;

                foreach (var frame in decoder.Frames)
                {
                    var area = (long)frame.PixelWidth * frame.PixelHeight;
                    if (frame.PixelWidth <= 256 && frame.PixelHeight <= 256)
                    {
                        if (area > bestFitArea)
                        {
                            bestFit = frame;
                            bestFitArea = area;
                        }
                    }
                    else if (area < smallestOversizedArea)
                    {
                        smallestOversized = frame;
                        smallestOversizedArea = area;
                    }
                }

                var selected = bestFit ?? smallestOversized;
                if (selected == null)
                {
                    return null;
                }

                if (bestFit == null)
                {
                    var scale = 256.0 / Math.Max(selected.PixelWidth, selected.PixelHeight);
                    var scaled = new TransformedBitmap(selected, new ScaleTransform(scale, scale));
                    RenderOptions.SetBitmapScalingMode(scaled, BitmapScalingMode.HighQuality);
                    scaled.Freeze();
                    return scaled;
                }

                selected.Freeze();
                return selected;
            }
            catch (FileFormatException exception)
            {
                Trace.TraceWarning("MacDesk could not decode a pinned icon file: " + exception.Message);
                return null;
            }
            catch (IOException exception)
            {
                Trace.TraceWarning("MacDesk could not read a pinned icon file: " + exception.Message);
                return null;
            }
            catch (NotSupportedException exception)
            {
                Trace.TraceWarning("MacDesk does not support this pinned icon file: " + exception.Message);
                return null;
            }
        }

        private static BitmapSource CopyIcon(IntPtr icon, bool destroy)
        {
            try
            {
                var bitmap = Imaging.CreateBitmapSourceFromHIcon(
                    icon,
                    Int32Rect.Empty,
                    BitmapSizeOptions.FromEmptyOptions());
                bitmap.Freeze();
                return bitmap;
            }
            catch (ArgumentException exception)
            {
                Trace.TraceWarning("MacDesk could not convert an application icon: " + exception.Message);
                return null;
            }
            finally
            {
                if (destroy)
                {
                    NativeMethods.DestroyIcon(icon);
                }
            }
        }

        private static string GetPinnedShortcutFolder()
        {
            return Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                TaskbarPinsRelativePath);
        }

        private void OnPropertyChanged(string propertyName)
        {
            var handler = PropertyChanged;
            if (handler != null)
            {
                handler(this, new PropertyChangedEventArgs(propertyName));
            }
        }

        private sealed class ProcessInformation
        {
            internal string Name;
            internal string Path;
            internal long StartTime;
        }

    }

    internal static class TaskbarPinOrder
    {
        private const string RegistryPath =
            @"Software\Microsoft\Windows\CurrentVersion\Explorer\Taskband";

        internal static bool TryRead(IList<string> shortcutNames, out List<string> orderedNames)
        {
            orderedNames = new List<string>();
            if (shortcutNames.Count == 0)
            {
                return true;
            }

            using (var taskband = Registry.CurrentUser.OpenSubKey(RegistryPath, false))
            {
                if (taskband == null)
                {
                    return false;
                }

                var favorites = taskband.GetValue("Favorites") as byte[];
                var resolved = taskband.GetValue("FavoritesResolve") as byte[];
                if (favorites == null || resolved == null)
                {
                    return false;
                }

                List<string> favoriteOrder;
                List<string> resolvedOrder;
                if (!TryOrderFromValue(favorites, shortcutNames, out favoriteOrder) ||
                    !TryOrderFromValue(resolved, shortcutNames, out resolvedOrder) ||
                    !HaveSameEntries(favoriteOrder, shortcutNames) ||
                    !HaveSameEntries(resolvedOrder, shortcutNames) ||
                    !HaveSameOrder(favoriteOrder, resolvedOrder))
                {
                    return false;
                }

                orderedNames = favoriteOrder;
                return true;
            }
        }

        private static bool TryOrderFromValue(
            byte[] data,
            IList<string> names,
            out List<string> orderedNames)
        {
            orderedNames = new List<string>();
            var positions = new List<KeyValuePair<int, string>>();
            foreach (var name in names)
            {
                var position = FindPosition(data, name);
                if (position < 0)
                {
                    return false;
                }

                positions.Add(new KeyValuePair<int, string>(position, name));
            }

            positions.Sort(delegate(KeyValuePair<int, string> left, KeyValuePair<int, string> right)
            {
                return left.Key.CompareTo(right.Key);
            });

            for (var i = 1; i < positions.Count; i++)
            {
                if (positions[i - 1].Key == positions[i].Key)
                {
                    return false;
                }
            }

            foreach (var pair in positions)
            {
                orderedNames.Add(pair.Value);
            }

            return true;
        }

        private static int FindPosition(byte[] data, string name)
        {
            var position = FindBytes(data, Encoding.Unicode.GetBytes(name));
            return position >= 0 ? position : FindBytes(data, Encoding.ASCII.GetBytes(name));
        }

        private static int FindBytes(byte[] data, byte[] value)
        {
            for (var start = 0; start <= data.Length - value.Length; start++)
            {
                var match = true;
                for (var index = 0; index < value.Length; index++)
                {
                    if (data[start + index] != value[index])
                    {
                        match = false;
                        break;
                    }
                }

                if (match)
                {
                    return start;
                }
            }

            return -1;
        }

        private static bool HaveSameEntries(IList<string> ordered, IList<string> names)
        {
            if (ordered.Count != names.Count)
            {
                return false;
            }

            var entries = new HashSet<string>(ordered, StringComparer.OrdinalIgnoreCase);
            if (entries.Count != names.Count)
            {
                return false;
            }

            foreach (var name in names)
            {
                if (!entries.Contains(name))
                {
                    return false;
                }
            }

            return true;
        }

        private static bool HaveSameOrder(IList<string> first, IList<string> second)
        {
            if (first.Count != second.Count)
            {
                return false;
            }

            for (var i = 0; i < first.Count; i++)
            {
                if (!string.Equals(first[i], second[i], StringComparison.OrdinalIgnoreCase))
                {
                    return false;
                }
            }

            return true;
        }
    }
}
