using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using MacDesk.Interop;
using MacDesk.Services;

namespace MacDesk
{
    public partial class DockWindow : Window
    {
        private DockService _dockService;
        private AppBarReservation _dockReservation;
        private HwndSource _windowSource;
        private readonly DispatcherTimer _previewOpenTimer;
        private readonly DispatcherTimer _previewCloseTimer;
        private DockEntry _pendingPreviewEntry;
        private Button _pendingPreviewButton;
        private DockPreviewWindow _previewWindow;

        public DockWindow()
        {
            InitializeComponent();
            _previewOpenTimer = new DispatcherTimer(DispatcherPriority.Input)
            {
                Interval = TimeSpan.FromMilliseconds(350)
            };
            _previewOpenTimer.Tick += PreviewOpenTimer_Tick;
            _previewCloseTimer = new DispatcherTimer(DispatcherPriority.Input)
            {
                Interval = TimeSpan.FromMilliseconds(180)
            };
            _previewCloseTimer.Tick += PreviewCloseTimer_Tick;
            SourceInitialized += DockWindow_SourceInitialized;
            Loaded += DockWindow_Loaded;
            Closed += DockWindow_Closed;
        }

        private void DockWindow_SourceInitialized(object sender, EventArgs e)
        {
            _windowSource = HwndSource.FromHwnd(new WindowInteropHelper(this).Handle);
            try
            {
                _dockReservation = new AppBarReservation(
                    this,
                    _windowSource,
                    NativeMethods.AbeBottom);
            }
            catch (InvalidOperationException exception)
            {
                MessageBox.Show(exception.Message, "MacDesk", MessageBoxButton.OK, MessageBoxImage.Error);
                Close();
            }
            catch (Win32Exception exception)
            {
                MessageBox.Show(exception.Message, "MacDesk", MessageBoxButton.OK, MessageBoxImage.Error);
                Close();
            }
        }

        private void DockWindow_Loaded(object sender, RoutedEventArgs e)
        {
            try
            {
                _dockService = new DockService(Dispatcher);
                DataContext = _dockService;
                _dockService.Start();
            }
            catch (Win32Exception exception)
            {
                MessageBox.Show(exception.Message, "MacDesk", MessageBoxButton.OK, MessageBoxImage.Error);
                Close();
            }
        }

        private void DockWindow_Closed(object sender, EventArgs e)
        {
            _previewOpenTimer.Stop();
            _previewCloseTimer.Stop();
            ClosePreview();

            if (_dockService != null)
            {
                _dockService.Dispose();
            }

            if (_dockReservation != null)
            {
                _dockReservation.Dispose();
            }
        }

        private void DockItem_Click(object sender, RoutedEventArgs e)
        {
            var button = sender as Button;
            var entry = button == null ? null : button.DataContext as DockEntry;
            if (entry != null && _dockService != null)
            {
                ClosePreview();
                _dockService.ActivateOrLaunch(entry);
            }
        }

        private void WindowsStartButton_Click(object sender, RoutedEventArgs e)
        {
            SendWindowsShortcut(NativeMethods.VirtualKeyLeftWindows);
        }

        private void DockButton_PreviewMouseRightButtonUp(object sender, MouseButtonEventArgs e)
        {
            var button = sender as Button;
            if (button == null)
            {
                return;
            }

            e.Handled = true;
            ClosePreview();
            if (button == WindowsStartButton)
            {
                SendWindowsShortcut(NativeMethods.VirtualKeyLeftWindows, (ushort)'X');
                return;
            }

            var entry = button.DataContext as DockEntry;
            if (entry != null)
            {
                ShowDockContextMenu(button, entry);
            }
        }

        private void ShowDockContextMenu(Button button, DockEntry entry)
        {
            var menu = new ContextMenu
            {
                Style = (Style)FindResource("DockContextMenuStyle"),
                ItemContainerStyle = (Style)FindResource("DockContextMenuItemStyle"),
                PlacementTarget = button,
                Placement = PlacementMode.Top,
                VerticalOffset = -8,
                StaysOpen = false
            };
            menu.AddHandler(
                Mouse.PreviewMouseDownOutsideCapturedElementEvent,
                new MouseButtonEventHandler(delegate
                {
                    menu.IsOpen = false;
                }),
                true);

            var openItem = new MenuItem
            {
                Header = entry.Name,
                Icon = new Image
                {
                    Source = entry.Icon,
                    Width = 16,
                    Height = 16,
                    Stretch = Stretch.Uniform
                }
            };
            openItem.Click += delegate { _dockService.LaunchNewInstance(entry); };
            menu.Items.Add(openItem);

            menu.IsOpen = true;
        }

        private static void SendWindowsShortcut(params ushort[] keys)
        {
            var inputs = new NativeMethods.Input[keys.Length * 2];
            for (var i = 0; i < keys.Length; i++)
            {
                inputs[i] = CreateKeyboardInput(keys[i], 0);
                inputs[keys.Length + i] = CreateKeyboardInput(keys[keys.Length - i - 1], NativeMethods.KeyEventKeyUp);
            }

            var inserted = NativeMethods.SendInput(
                (uint)inputs.Length,
                inputs,
                Marshal.SizeOf(typeof(NativeMethods.Input)));
            if (inserted == inputs.Length)
            {
                return;
            }

            var error = Marshal.GetLastWin32Error();
            NativeMethods.SendInput(
                (uint)keys.Length,
                CreateKeyReleaseInputs(keys),
                Marshal.SizeOf(typeof(NativeMethods.Input)));
            var message = error == 0
                ? "Windows did not accept the Start-menu keyboard command."
                : new Win32Exception(error).Message;
            Trace.TraceWarning("MacDesk could not open the Windows Start menu: " + message);
            MessageBox.Show(
                "MacDesk could not open the Windows Start menu.\n\n" + message,
                "MacDesk",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }

        private static NativeMethods.Input[] CreateKeyReleaseInputs(ushort[] keys)
        {
            var inputs = new NativeMethods.Input[keys.Length];
            for (var i = 0; i < keys.Length; i++)
            {
                inputs[i] = CreateKeyboardInput(keys[i], NativeMethods.KeyEventKeyUp);
            }

            return inputs;
        }

        private static NativeMethods.Input CreateKeyboardInput(ushort key, uint flags)
        {
            return new NativeMethods.Input
            {
                Type = NativeMethods.InputKeyboard,
                Data = new NativeMethods.InputUnion
                {
                    Keyboard = new NativeMethods.KeyboardInput
                    {
                        VirtualKey = key,
                        Flags = flags,
                        ExtraInfo = UIntPtr.Zero
                    }
                }
            };
        }

        private void DockItem_Loaded(object sender, RoutedEventArgs e)
        {
            var button = sender as Button;
            if (button == null || string.Equals(button.Tag as string, "Animated", StringComparison.Ordinal))
            {
                return;
            }

            button.Tag = "Animated";
            var translate = new TranslateTransform(0, 0);
            button.RenderTransform = translate;
            button.Opacity = 1;
            var duration = TimeSpan.FromMilliseconds(160);
            button.BeginAnimation(
                UIElement.OpacityProperty,
                new DoubleAnimation(0, 1, duration)
                {
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
                    FillBehavior = FillBehavior.Stop
                });
            translate.BeginAnimation(
                TranslateTransform.YProperty,
                new DoubleAnimation(5, 0, duration)
                {
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
                    FillBehavior = FillBehavior.Stop
                });
        }

        private void DockSurface_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            if (e.PreviousSize.Width <= 0 || e.NewSize.Width <= 0 ||
                Math.Abs(e.PreviousSize.Width - e.NewSize.Width) < 1)
            {
                return;
            }

            var transform = new ScaleTransform(e.PreviousSize.Width / e.NewSize.Width, 1);
            DockSurface.RenderTransform = transform;
            transform.BeginAnimation(
                ScaleTransform.ScaleXProperty,
                new DoubleAnimation(1, TimeSpan.FromMilliseconds(180))
                {
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
                });
        }

        private void DockItem_MouseEnter(object sender, MouseEventArgs e)
        {
            var button = sender as Button;
            var entry = button == null ? null : button.DataContext as DockEntry;
            if (entry == null || !entry.IsRunning || entry.Windows.Count == 0)
            {
                return;
            }

            _previewCloseTimer.Stop();
            if (_previewWindow != null && ReferenceEquals(_previewWindow.Entry, entry))
            {
                return;
            }

            _pendingPreviewButton = button;
            _pendingPreviewEntry = entry;
            _previewOpenTimer.Stop();
            _previewOpenTimer.Start();
        }

        private void DockItem_MouseLeave(object sender, MouseEventArgs e)
        {
            if (sender == _pendingPreviewButton)
            {
                _previewOpenTimer.Stop();
            }

            if (_previewWindow != null)
            {
                _previewCloseTimer.Stop();
                _previewCloseTimer.Start();
            }
        }

        private void PreviewOpenTimer_Tick(object sender, EventArgs e)
        {
            _previewOpenTimer.Stop();
            if (_pendingPreviewButton == null ||
                !_pendingPreviewButton.IsMouseOver ||
                _pendingPreviewEntry == null)
            {
                return;
            }

            var windows = _pendingPreviewEntry.Windows.FindAll(delegate(WindowSnapshot window)
            {
                return NativeMethods.IsWindow(window.Handle);
            });
            if (windows.Count == 0)
            {
                ClosePreview();
                return;
            }

            ClosePreview();
            var preview = new DockPreviewWindow(_pendingPreviewEntry, windows, _dockService);
            var buttonTopLeft = _pendingPreviewButton.PointToScreen(new Point(0, 0));
            var source = PresentationSource.FromVisual(_pendingPreviewButton) as HwndSource;
            if (source != null && source.CompositionTarget != null)
            {
                buttonTopLeft = source.CompositionTarget.TransformFromDevice.Transform(buttonTopLeft);
            }

            var screenLeft = SystemParameters.VirtualScreenLeft;
            var screenTop = SystemParameters.VirtualScreenTop;
            var screenRight = screenLeft + SystemParameters.VirtualScreenWidth;
            var left = buttonTopLeft.X +
                (_pendingPreviewButton.ActualWidth - preview.Width) / 2;
            preview.Left = Math.Max(screenLeft, Math.Min(screenRight - preview.Width, left));
            preview.Top = Math.Max(screenTop, buttonTopLeft.Y - preview.Height - 8);
            preview.MouseEnter += PreviewWindow_MouseEnter;
            preview.MouseLeave += PreviewWindow_MouseLeave;
            preview.Closed += PreviewWindow_Closed;
            _previewWindow = preview;
            preview.Show();
        }

        private void PreviewCloseTimer_Tick(object sender, EventArgs e)
        {
            _previewCloseTimer.Stop();
            if (_previewWindow != null && !_previewWindow.IsMouseOver)
            {
                ClosePreview();
            }
        }

        private void PreviewWindow_MouseEnter(object sender, MouseEventArgs e)
        {
            _previewCloseTimer.Stop();
        }

        private void PreviewWindow_MouseLeave(object sender, MouseEventArgs e)
        {
            _previewCloseTimer.Stop();
            _previewCloseTimer.Start();
        }

        private void PreviewWindow_Closed(object sender, EventArgs e)
        {
            if (ReferenceEquals(sender, _previewWindow))
            {
                _previewWindow = null;
            }
        }

        private void ClosePreview()
        {
            if (_previewWindow == null)
            {
                return;
            }

            var preview = _previewWindow;
            _previewWindow = null;
            preview.Close();
        }

    }
}
