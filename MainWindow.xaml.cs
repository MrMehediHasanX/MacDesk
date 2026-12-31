using System;
using System.Diagnostics;
using System.Globalization;
using System.Net.NetworkInformation;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using MacDesk.Interop;
using MacDesk.Services;

namespace MacDesk
{
    public partial class MainWindow : Window
    {
        private readonly DispatcherTimer _clockTimer;
        private AppBarReservation _appBarReservation;
        private ForegroundAppMonitor _foregroundAppMonitor;
        private DockWindow _dockWindow;
        private HwndSource _windowSource;
        private bool _mediaIsPlaying;

        public MainWindow()
        {
            InitializeComponent();
            WindowsThemeResources.Apply();
            ControlCenterPopup.CustomPopupPlacementCallback = PlaceControlCenter;

            _clockTimer = new DispatcherTimer(DispatcherPriority.Background)
            {
                Interval = TimeSpan.FromMinutes(1)
            };
            _clockTimer.Tick += ClockTimer_Tick;

            SourceInitialized += MainWindow_SourceInitialized;
            Loaded += MainWindow_Loaded;
            Closed += MainWindow_Closed;
        }

        private void MainWindow_SourceInitialized(object sender, EventArgs e)
        {
            _windowSource = HwndSource.FromHwnd(new WindowInteropHelper(this).Handle);
            _windowSource.AddHook(WindowMessageHook);

            try
            {
                _appBarReservation = new AppBarReservation(this, _windowSource);
                _foregroundAppMonitor = new ForegroundAppMonitor(_windowSource.Handle);
                _foregroundAppMonitor.ActiveApplicationChanged += ForegroundAppMonitor_ActiveApplicationChanged;
                _foregroundAppMonitor.Start();
            }
            catch (InvalidOperationException exception)
            {
                MessageBox.Show(exception.Message, "MacDesk", MessageBoxButton.OK, MessageBoxImage.Error);
                Close();
            }
            catch (System.ComponentModel.Win32Exception exception)
            {
                MessageBox.Show(exception.Message, "MacDesk", MessageBoxButton.OK, MessageBoxImage.Error);
                Close();
            }
        }

        private void MainWindow_Loaded(object sender, RoutedEventArgs e)
        {
            Application.Current.MainWindow = this;
            _dockWindow = new DockWindow();
            _dockWindow.Show();

            NetworkChange.NetworkAddressChanged += NetworkChange_NetworkAddressChanged;
            NetworkChange.NetworkAvailabilityChanged += NetworkChange_NetworkAvailabilityChanged;
            UpdateWifiStatus();
            UpdateBatteryStatus();
            UpdateClock();
            _clockTimer.Start();
        }

        private void MainWindow_Closed(object sender, EventArgs e)
        {
            if (_dockWindow != null)
            {
                _dockWindow.Close();
            }

            NetworkChange.NetworkAddressChanged -= NetworkChange_NetworkAddressChanged;
            NetworkChange.NetworkAvailabilityChanged -= NetworkChange_NetworkAvailabilityChanged;
            _clockTimer.Stop();

            if (_foregroundAppMonitor != null)
            {
                _foregroundAppMonitor.ActiveApplicationChanged -= ForegroundAppMonitor_ActiveApplicationChanged;
                _foregroundAppMonitor.Dispose();
            }

            if (_appBarReservation != null)
            {
                _appBarReservation.Dispose();
            }
        }

        private void BrandButton_Click(object sender, RoutedEventArgs e)
        {
            BrandButton.ContextMenu.PlacementTarget = BrandButton;
            BrandButton.ContextMenu.Placement = PlacementMode.Bottom;
            BrandButton.ContextMenu.IsOpen = true;
        }

        private void Quit_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }

        private void ClockTimer_Tick(object sender, EventArgs e)
        {
            UpdateClock();
        }

        private void UpdateClock()
        {
            var now = DateTime.Now;
            DateTimeText.Text = now.ToString("ddd MMM d h:mm tt", CultureInfo.InvariantCulture);
            SetClockTimerInterval();
        }

        private void SetClockTimerInterval()
        {
            var now = DateTime.Now;
            var nextMinute = new DateTime(now.Year, now.Month, now.Day, now.Hour, now.Minute, 0).AddMinutes(1);
            _clockTimer.Interval = nextMinute - now;
        }

        private void NetworkChange_NetworkAddressChanged(object sender, EventArgs e)
        {
            Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(UpdateWifiStatus));
        }

        private void NetworkChange_NetworkAvailabilityChanged(object sender, NetworkAvailabilityEventArgs e)
        {
            Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(UpdateWifiStatus));
        }

        private void UpdateWifiStatus()
        {
            try
            {
                var connected = false;
                foreach (var adapter in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (adapter.NetworkInterfaceType == NetworkInterfaceType.Wireless80211 &&
                        adapter.OperationalStatus == OperationalStatus.Up)
                    {
                        connected = true;
                        break;
                    }
                }

                WifiButton.Opacity = connected ? 1.0 : 0.45;
                WifiButton.ToolTip = connected ? "Wi-Fi connected" : "Wi-Fi disconnected";
                WifiStatusText.Text = connected ? "Connected" : "Disconnected";
                WifiStateIcon.Background = connected
                    ? (Brush)FindResource("ControlCenterAccentBrush")
                    : (Brush)FindResource("ControlCenterOffPillBrush");
                SetWifiIconForeground(connected);
            }
            catch (NetworkInformationException exception)
            {
                Trace.TraceWarning("MacDesk could not read Wi-Fi status: " + exception.Message);
                WifiButton.Opacity = 0.45;
                WifiButton.ToolTip = "Wi-Fi status unavailable";
                WifiStatusText.Text = "Unavailable";
                WifiStateIcon.Background = (Brush)FindResource("ControlCenterOffPillBrush");
                SetWifiIconForeground(false);
            }
        }

        private void SetWifiIconForeground(bool connected)
        {
            var path = FindPath(WifiStateIcon);
            var dot = FindEllipse(WifiStateIcon);
            if (path != null)
            {
                if (connected)
                {
                    path.Stroke = Brushes.White;
                }
                else
                {
                    path.SetResourceReference(Shape.StrokeProperty, "ControlCenterForegroundBrush");
                }
            }

            if (dot != null)
            {
                if (connected)
                {
                    dot.Fill = Brushes.White;
                }
                else
                {
                    dot.SetResourceReference(Shape.FillProperty, "ControlCenterForegroundBrush");
                }
            }
        }

        private void ControlCenterButton_Click(object sender, RoutedEventArgs e)
        {
            ControlCenterPopup.IsOpen = !ControlCenterPopup.IsOpen;
            UpdateControlCenterButtonAppearance();
        }

        private void ControlCenterPopup_Closed(object sender, EventArgs e)
        {
            UpdateControlCenterButtonAppearance();
        }

        private void UpdateControlCenterButtonAppearance()
        {
            ControlCenterButton.Background = ControlCenterPopup.IsOpen
                ? (Brush)FindResource("ButtonActiveBrush")
                : Brushes.Transparent;
        }

        private void WifiButton_Click(object sender, RoutedEventArgs e)
        {
            OpenWindowsSettings("ms-settings:network-wifi", "Wi-Fi settings");
        }

        private void WifiControlButton_Click(object sender, RoutedEventArgs e)
        {
            OpenWindowsSettings("ms-settings:network-wifi", "Wi-Fi settings");
        }

        private void OpenWindowsSettings(string uri, string description)
        {
            try
            {
                Process.Start(new ProcessStartInfo(uri) { UseShellExecute = true });
            }
            catch (System.ComponentModel.Win32Exception exception)
            {
                Trace.TraceError("MacDesk could not open " + description + ": " + exception.Message);
                MessageBox.Show(
                    "MacDesk could not open " + description + ".\n\n" + exception.Message,
                    "MacDesk",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
            catch (InvalidOperationException exception)
            {
                Trace.TraceError("MacDesk could not open " + description + ": " + exception.Message);
                MessageBox.Show(
                    "MacDesk could not open " + description + ".\n\n" + exception.Message,
                    "MacDesk",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
        }

        private void DemoToggle_Click(object sender, RoutedEventArgs e)
        {
            var button = sender as Button;
            if (button == null)
            {
                return;
            }

            var isOn = string.Equals(button.Tag as string, "On", StringComparison.Ordinal);
            button.Tag = isOn ? "Off" : "On";
            RefreshDemoToggle(button);
        }

        private void RefreshDemoToggleStates()
        {
            RefreshDemoToggle(BluetoothToggle);
            RefreshDemoToggle(NearbyToggle);
            RefreshDemoToggle(FocusToggle);
            RefreshDemoToggle(NightLightToggle);
            RefreshDemoToggle(ProjectToggle);
            RefreshDemoToggle(BatterySaverToggle);
            RefreshDemoToggle(AccessibilityToggle);
            RefreshDemoToggle(CastToggle);
            UpdateControlCenterButtonAppearance();
        }

        private void RefreshDemoToggle(Button button)
        {
            Border icon;
            TextBlock state;
            GetDemoToggleParts(button.Name, out icon, out state);
            if (icon == null)
            {
                return;
            }

            var enabled = string.Equals(button.Tag as string, "On", StringComparison.Ordinal);
            icon.Background = enabled
                ? GetDemoAccent(button.Name)
                : (Brush)FindResource("ControlCenterOffPillBrush");
            var path = FindPath(icon);
            if (path != null)
            {
                var foreground = enabled
                    ? Brushes.White
                    : (Brush)FindResource("ControlCenterForegroundBrush");
                if (path.Stroke != null)
                {
                    path.Stroke = foreground;
                }

                if (path.Fill != null)
                {
                    if (enabled)
                    {
                        path.Fill = foreground;
                    }
                    else
                    {
                        path.SetResourceReference(Shape.FillProperty, "ControlCenterForegroundBrush");
                    }
                }
            }

            if (state != null)
            {
                state.Text = enabled ? "On" : "Off";
            }
        }

        private void GetDemoToggleParts(string name, out Border icon, out TextBlock state)
        {
            icon = null;
            state = null;
            switch (name)
            {
                case "BluetoothToggle":
                    icon = BluetoothStateIcon;
                    state = BluetoothStateText;
                    break;
                case "NearbyToggle":
                    icon = NearbyStateIcon;
                    state = NearbyStateText;
                    break;
                case "FocusToggle":
                    icon = FocusStateIcon;
                    state = FocusStateText;
                    break;
                case "NightLightToggle":
                    icon = NightLightStateIcon;
                    break;
                case "ProjectToggle":
                    icon = ProjectStateIcon;
                    break;
                case "BatterySaverToggle":
                    icon = BatterySaverStateIcon;
                    break;
                case "AccessibilityToggle":
                    icon = AccessibilityStateIcon;
                    break;
                case "CastToggle":
                    icon = CastStateIcon;
                    break;
            }
        }

        private Brush GetDemoAccent(string name)
        {
            var color = Color.FromRgb(0, 122, 255);
            if (name == "FocusToggle")
            {
                color = Color.FromRgb(94, 92, 230);
            }
            else if (name == "NightLightToggle")
            {
                color = Color.FromRgb(255, 159, 10);
            }
            else if (name == "BatterySaverToggle")
            {
                color = Color.FromRgb(40, 205, 65);
            }

            return new SolidColorBrush(color);
        }

        private static Path FindPath(DependencyObject parent)
        {
            var childCount = VisualTreeHelper.GetChildrenCount(parent);
            for (var i = 0; i < childCount; i++)
            {
                var child = VisualTreeHelper.GetChild(parent, i);
                var path = child as Path;
                if (path != null)
                {
                    return path;
                }

                path = FindPath(child);
                if (path != null)
                {
                    return path;
                }
            }

            return null;
        }

        private static Ellipse FindEllipse(DependencyObject parent)
        {
            var childCount = VisualTreeHelper.GetChildrenCount(parent);
            for (var i = 0; i < childCount; i++)
            {
                var child = VisualTreeHelper.GetChild(parent, i);
                var ellipse = child as Ellipse;
                if (ellipse != null)
                {
                    return ellipse;
                }

                ellipse = FindEllipse(child);
                if (ellipse != null)
                {
                    return ellipse;
                }
            }

            return null;
        }

        private void ControlSlider_Loaded(object sender, RoutedEventArgs e)
        {
            UpdateControlSlider(sender as Slider);
        }

        private void ControlSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            UpdateControlSlider(sender as Slider);
        }

        private void UpdateControlSlider(Slider slider)
        {
            if (slider == null || slider.ActualWidth <= 0)
            {
                return;
            }

            var fillName = slider.Name == "BrightnessSlider" ? "BrightnessFill" : "VolumeFill";
            var fill = FindName(fillName) as Border;
            if (fill != null)
            {
                var fraction = (slider.Value - slider.Minimum) / (slider.Maximum - slider.Minimum);
                fill.Width = slider.ActualWidth * fraction;
            }
        }

        private void MediaPlayButton_Click(object sender, RoutedEventArgs e)
        {
            _mediaIsPlaying = !_mediaIsPlaying;
            MediaPlayGlyph.Data = Geometry.Parse(_mediaIsPlaying
                ? "M4,3 H6.5 V13 H4 Z M9.5,3 H12 V13 H9.5 Z"
                : "M4.5,3.2 L12.5,8 L4.5,12.8 Z");
            MediaPlayButton.ToolTip = _mediaIsPlaying ? "Pause demo" : "Play demo";
        }

        private void MediaNextButton_Click(object sender, RoutedEventArgs e)
        {
            MediaTitleText.Text = string.Equals(MediaTitleText.Text, "Lo-Fi Focus", StringComparison.Ordinal)
                ? "Evening Drive"
                : "Lo-Fi Focus";
        }

        private CustomPopupPlacement[] PlaceControlCenter(Size popupSize, Size targetSize, Point offset)
        {
            var target = ControlCenterButton.TransformToAncestor(this).Transform(new Point(0, 0));
            var x = ActualWidth - 12 - popupSize.Width - target.X;
            return new[]
            {
                new CustomPopupPlacement(new Point(x, targetSize.Height + 13), PopupPrimaryAxis.None)
            };
        }

        private void UpdateBatteryStatus()
        {
            NativeMethods.SystemPowerStatus status;
            if (!NativeMethods.GetSystemPowerStatus(out status))
            {
                var error = new System.ComponentModel.Win32Exception(
                    System.Runtime.InteropServices.Marshal.GetLastWin32Error());
                Trace.TraceWarning("MacDesk could not read battery status: " + error.Message);
                BatteryPercentText.Text = "--%";
                BatteryButton.ToolTip = "Battery status unavailable";
                return;
            }

            if (status.BatteryFlag == 0x80)
            {
                BatteryPercentText.Text = "--%";
                BatteryButton.ToolTip = "No battery detected";
                return;
            }

            var percentIsKnown = status.BatteryLifePercent != 255;
            BatteryPercentText.Text = percentIsKnown
                ? status.BatteryLifePercent.ToString(CultureInfo.InvariantCulture) + "%"
                : "--%";
            var charge = percentIsKnown
                ? status.BatteryLifePercent.ToString(CultureInfo.InvariantCulture) + "%"
                : "Charge level unknown";
            var powerSource = status.AcLineStatus == 1
                ? "Plugged in"
                : status.AcLineStatus == 0 ? "On battery" : "Power source unknown";
            BatteryButton.ToolTip = powerSource + " - " + charge;
        }

        private void UpdateActiveApp(string name)
        {
            if (string.IsNullOrWhiteSpace(name))
            {
                return;
            }

            Dispatcher.BeginInvoke(
                DispatcherPriority.Background,
                new Action(() => ActiveAppText.Text = name));
        }

        private void ForegroundAppMonitor_ActiveApplicationChanged(
            object sender,
            ActiveApplicationChangedEventArgs e)
        {
            UpdateActiveApp(e.Name);
        }

        private IntPtr WindowMessageHook(
            IntPtr hwnd,
            int message,
            IntPtr wParam,
            IntPtr lParam,
            ref bool handled)
        {
            if (message == NativeMethods.WmPowerBroadcast &&
                wParam.ToInt32() == NativeMethods.PbtApmPowerStatusChange)
            {
                UpdateBatteryStatus();
            }
            else if (message == NativeMethods.WmTimeChange || message == NativeMethods.WmSettingChange)
            {
                UpdateClock();
                WindowsThemeResources.Apply();
                UpdateWifiStatus();
                RefreshDemoToggleStates();
            }
            else if (message == NativeMethods.WmThemeChanged)
            {
                WindowsThemeResources.Apply();
                UpdateWifiStatus();
                RefreshDemoToggleStates();
            }

            return IntPtr.Zero;
        }
    }
}
