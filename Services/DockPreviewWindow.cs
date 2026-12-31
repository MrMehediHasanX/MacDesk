using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using MacDesk.Interop;

namespace MacDesk.Services
{
    internal sealed class DockPreviewWindow : Window
    {
        private const double CardGap = 6;
        private const double CardWidth = 206;
        private const double CardHeaderHeight = 30;
        private const double CardHeight = 144;
        private const double ThumbnailHeight = 112;

        private readonly IList<WindowSnapshot> _windows;
        private readonly DockService _dockService;
        private readonly List<IntPtr> _thumbnails = new List<IntPtr>();
        private readonly double _cardWidth;
        private readonly int _columns;

        internal DockPreviewWindow(
            DockEntry entry,
            IList<WindowSnapshot> windows,
            DockService dockService)
        {
            Entry = entry;
            _windows = windows;
            _dockService = dockService;

            var availableWidth = Math.Max(220, SystemParameters.PrimaryScreenWidth - 24);
            _columns = Math.Min(
                windows.Count,
                Math.Max(1, (int)((availableWidth - 14 + CardGap) / (CardWidth + CardGap))));
            _cardWidth = Math.Min(
                CardWidth,
                (availableWidth - 14 - CardGap * (_columns - 1)) / _columns);
            var rows = (windows.Count + _columns - 1) / _columns;

            Width = _columns * _cardWidth + (_columns - 1) * CardGap + 14;
            Height = rows * CardHeight + (rows - 1) * CardGap + 8;
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            ShowActivated = false;
            Topmost = true;
            Background = (Brush)Application.Current.Resources["ControlCenterPanelBrush"];
            Content = CreatePreviewCards(windows);
            SourceInitialized += PreviewWindow_SourceInitialized;
            Loaded += PreviewWindow_Loaded;
            Closed += PreviewWindow_Closed;
        }

        internal DockEntry Entry { get; private set; }

        private UIElement CreatePreviewCards(IList<WindowSnapshot> windows)
        {
            var rows = (windows.Count + _columns - 1) / _columns;
            var cards = new UniformGrid
            {
                Columns = _columns,
                Rows = rows
            };

            foreach (var window in windows)
            {
                var cardContent = new Grid();
                cardContent.RowDefinitions.Add(new RowDefinition { Height = new GridLength(CardHeaderHeight) });
                cardContent.RowDefinitions.Add(new RowDefinition { Height = new GridLength(ThumbnailHeight) });

                var header = new Grid
                {
                    Margin = new Thickness(7, 0, 4, 0)
                };
                header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(22) });
                header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                header.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(24) });
                var icon = new Image
                {
                    Source = Entry.Icon,
                    Width = 16,
                    Height = 16,
                    Stretch = Stretch.Uniform,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(0, 0, 5, 0)
                };
                Grid.SetColumn(icon, 0);
                header.Children.Add(icon);

                var title = new TextBlock
                {
                    Text = string.IsNullOrWhiteSpace(window.Title) ? Entry.Name : window.Title,
                    Foreground = (Brush)Application.Current.Resources["ControlCenterForegroundBrush"],
                    FontSize = 11,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(0, 0, 2, 0)
                };
                Grid.SetColumn(title, 1);
                header.Children.Add(title);

                var closeGlyph = new Path
                {
                    Data = Geometry.Parse("M 4,4 L 10,10 M 10,4 L 4,10"),
                    Stroke = (Brush)Application.Current.Resources["ControlCenterForegroundBrush"],
                    StrokeThickness = 1.4,
                    StrokeStartLineCap = PenLineCap.Round,
                    StrokeEndLineCap = PenLineCap.Round,
                    Width = 14,
                    Height = 14,
                    Stretch = Stretch.None
                };
                var closeButton = new Border
                {
                    Width = 24,
                    Height = 24,
                    CornerRadius = new CornerRadius(4),
                    Background = Brushes.Transparent,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                    Cursor = Cursors.Hand,
                    Visibility = Visibility.Collapsed,
                    Child = closeGlyph
                };
                Grid.SetColumn(closeButton, 2);
                header.Children.Add(closeButton);
                Grid.SetRow(header, 0);
                cardContent.Children.Add(header);

                var thumbnailFrame = new Grid
                {
                    Margin = new Thickness(4)
                };
                thumbnailFrame.Children.Add(new Border
                {
                    Background = Brushes.Black,
                    BorderBrush = (Brush)Application.Current.Resources["ControlCenterBorderBrush"],
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(6)
                });
                thumbnailFrame.Children.Add(new Image
                {
                    Source = Entry.Icon,
                    Width = 48,
                    Height = 48,
                    Stretch = Stretch.Uniform,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center,
                    Opacity = 0.8
                });
                Grid.SetRow(thumbnailFrame, 1);
                cardContent.Children.Add(thumbnailFrame);

                var card = new Grid
                {
                    Width = _cardWidth,
                    Height = CardHeight,
                    Background = Brushes.Transparent,
                    Cursor = Cursors.Hand
                };
                card.Children.Add(new Border
                {
                    Background = (Brush)Application.Current.Resources["ControlCenterPanelBrush"],
                    BorderBrush = (Brush)Application.Current.Resources["ControlCenterPanelBorderBrush"],
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(10),
                    Child = cardContent
                });
                card.MouseEnter += delegate
                {
                    closeButton.Visibility = Visibility.Visible;
                };
                card.MouseLeave += delegate
                {
                    closeButton.Visibility = Visibility.Collapsed;
                };
                closeButton.MouseEnter += delegate
                {
                    closeButton.Background = new SolidColorBrush(Color.FromRgb(232, 17, 35));
                    closeGlyph.Stroke = Brushes.White;
                };
                closeButton.MouseLeave += delegate
                {
                    closeButton.Background = Brushes.Transparent;
                    closeGlyph.Stroke = (Brush)Application.Current.Resources["ControlCenterForegroundBrush"];
                };
                closeButton.MouseLeftButtonUp += delegate(object sender, MouseButtonEventArgs e)
                {
                    e.Handled = true;
                    _dockService.CloseWindow(window);
                    Close();
                };
                card.MouseLeftButtonUp += delegate(object sender, MouseButtonEventArgs e)
                {
                    if (e.Handled)
                    {
                        return;
                    }

                    e.Handled = true;
                    _dockService.ActivateWindow(window);
                    Close();
                };
                card.ToolTip = string.IsNullOrWhiteSpace(window.Title) ? Entry.Name : window.Title;
                cards.Children.Add(card);
            }

            return new Border
            {
                Padding = new Thickness(6, 3, 6, 3),
                Background = (Brush)Application.Current.Resources["ControlCenterPanelBrush"],
                BorderBrush = (Brush)Application.Current.Resources["ControlCenterPanelBorderBrush"],
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(12),
                Child = cards,
                Effect = new DropShadowEffect
                {
                    Color = (Color)Application.Current.Resources["ControlCenterShadowColor"],
                    BlurRadius = 20,
                    ShadowDepth = 5,
                    Direction = 90,
                    Opacity = (double)Application.Current.Resources["ControlCenterShadowOpacity"],
                    RenderingBias = RenderingBias.Performance
                }
            };
        }

        private void PreviewWindow_SourceInitialized(object sender, EventArgs e)
        {
            var handle = new WindowInteropHelper(this).Handle;
            var style = NativeMethods.GetWindowLongPtr(handle, NativeMethods.GwlExStyle).ToInt64();
            NativeMethods.SetWindowLongPtr(
                handle,
                NativeMethods.GwlExStyle,
                new IntPtr(style | NativeMethods.WsExNoActivate | NativeMethods.WsExToolWindow));
        }

        private void PreviewWindow_Loaded(object sender, RoutedEventArgs e)
        {
            var destination = new WindowInteropHelper(this).Handle;
            var source = PresentationSource.FromVisual(this) as HwndSource;
            if (source == null || source.CompositionTarget == null)
            {
                Trace.TraceWarning("MacDesk could not create a native window preview surface.");
                return;
            }

            var transform = source.CompositionTarget.TransformToDevice;
            ApplyRoundedWindowRegion(
                destination,
                (int)Math.Ceiling(ActualWidth * transform.M11) + 1,
                (int)Math.Ceiling(ActualHeight * transform.M22) + 1,
                (int)Math.Round(32 * transform.M11),
                (int)Math.Round(32 * transform.M22));

            for (var i = 0; i < _windows.Count; i++)
            {
                var window = _windows[i];
                if (!NativeMethods.IsWindow(window.Handle))
                {
                    continue;
                }

                IntPtr thumbnail;
                var result = NativeMethods.DwmRegisterThumbnail(destination, window.Handle, out thumbnail);
                if (result < 0)
                {
                    Trace.TraceWarning("MacDesk could not register a window preview: " + result);
                    continue;
                }

                NativeMethods.NativeSize sourceSize;
                result = NativeMethods.DwmQueryThumbnailSourceSize(thumbnail, out sourceSize);
                if (result < 0 || sourceSize.Width <= 0 || sourceSize.Height <= 0)
                {
                    NativeMethods.DwmUnregisterThumbnail(thumbnail);
                    Trace.TraceWarning("MacDesk could not determine a window preview size: " + result);
                    continue;
                }

                var column = i % _columns;
                var row = i / _columns;
                var targetWidth = _cardWidth - 10;
                var targetHeight = ThumbnailHeight - 8;
                var scale = Math.Min(
                    targetWidth / sourceSize.Width,
                    targetHeight / sourceSize.Height);
                var width = sourceSize.Width * scale;
                var height = sourceSize.Height * scale;
                var x = (int)Math.Round((12 + column * (_cardWidth + CardGap) +
                    (targetWidth - width) / 2) * transform.M11);
                var y = (int)Math.Round((39 + row * (CardHeight + CardGap) +
                    (targetHeight - height) / 2) * transform.M22);
                var pixelWidth = (int)Math.Round(width * transform.M11);
                var pixelHeight = (int)Math.Round(height * transform.M22);
                var properties = new NativeMethods.DwmThumbnailProperties
                {
                    Flags = NativeMethods.DwmThumbnailRectDestination |
                        NativeMethods.DwmThumbnailOpacity |
                        NativeMethods.DwmThumbnailVisible,
                    Destination = new NativeMethods.Rect
                    {
                        Left = x,
                        Top = y,
                        Right = x + pixelWidth,
                        Bottom = y + pixelHeight
                    },
                    Opacity = 255,
                    Visible = true,
                    SourceClientAreaOnly = false
                };

                result = NativeMethods.DwmUpdateThumbnailProperties(thumbnail, ref properties);
                if (result < 0)
                {
                    NativeMethods.DwmUnregisterThumbnail(thumbnail);
                    Trace.TraceWarning("MacDesk could not display a window preview: " + result);
                    continue;
                }

                _thumbnails.Add(thumbnail);
            }
        }

        private static void ApplyRoundedWindowRegion(
            IntPtr window,
            int width,
            int height,
            int cornerWidth,
            int cornerHeight)
        {
            var region = NativeMethods.CreateRoundRectRgn(
                0,
                0,
                width,
                height,
                cornerWidth,
                cornerHeight);
            if (region == IntPtr.Zero)
            {
                Trace.TraceWarning(
                    "MacDesk could not create rounded preview corners: " +
                    new Win32Exception(Marshal.GetLastWin32Error()).Message);
                return;
            }

            if (NativeMethods.SetWindowRgn(window, region, true) == 0)
            {
                var error = Marshal.GetLastWin32Error();
                NativeMethods.DeleteObject(region);
                Trace.TraceWarning(
                    "MacDesk could not apply rounded preview corners: " +
                    new Win32Exception(error).Message);
            }
        }

        private void PreviewWindow_Closed(object sender, EventArgs e)
        {
            foreach (var thumbnail in _thumbnails)
            {
                var result = NativeMethods.DwmUnregisterThumbnail(thumbnail);
                if (result < 0)
                {
                    Trace.TraceWarning("MacDesk could not release a window preview: " + result);
                }
            }

            _thumbnails.Clear();
        }
    }
}
