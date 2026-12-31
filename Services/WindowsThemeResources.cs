using System.Diagnostics;
using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;

namespace MacDesk.Services
{
    internal static class WindowsThemeResources
    {
        internal static void Apply()
        {
            var isLightTheme = true;
            using (var personalize = Registry.CurrentUser.OpenSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
                false))
            {
                var setting = personalize == null ? null : personalize.GetValue("AppsUseLightTheme");
                if (setting is int)
                {
                    isLightTheme = (int)setting != 0;
                }
                else
                {
                    Trace.TraceWarning("MacDesk could not read the Windows app theme; using the light appearance.");
                }
            }

            var resources = Application.Current.Resources;
            resources["BarBackgroundBrush"] = new SolidColorBrush(
                isLightTheme
                    ? Color.FromArgb(230, 246, 247, 249)
                    : Color.FromArgb(230, 24, 26, 30));
            resources["BarForegroundBrush"] = new SolidColorBrush(
                isLightTheme
                    ? Color.FromRgb(20, 23, 26)
                    : Color.FromRgb(243, 245, 248));
            resources["BarBorderBrush"] = new SolidColorBrush(
                isLightTheme
                    ? Color.FromArgb(23, 15, 23, 42)
                    : Color.FromArgb(28, 255, 255, 255));
            resources["ButtonHoverBrush"] = new SolidColorBrush(
                isLightTheme
                    ? Color.FromArgb(20, 15, 23, 42)
                    : Color.FromArgb(28, 255, 255, 255));
            resources["ButtonActiveBrush"] = new SolidColorBrush(
                isLightTheme
                    ? Color.FromArgb(26, 15, 23, 42)
                    : Color.FromArgb(36, 255, 255, 255));
            resources["DockBorderBrush"] = new SolidColorBrush(
                isLightTheme
                    ? Color.FromArgb(140, 255, 255, 255)
                    : Color.FromArgb(31, 255, 255, 255));
            resources["DockIconTileBrush"] = new SolidColorBrush(
                isLightTheme
                    ? Color.FromArgb(13, 15, 23, 42)
                    : Color.FromArgb(18, 255, 255, 255));
            resources["DockDividerBrush"] = new SolidColorBrush(
                isLightTheme
                    ? Color.FromArgb(41, 15, 23, 42)
                    : Color.FromArgb(46, 255, 255, 255));
            resources["DockDotBrush"] = new SolidColorBrush(
                isLightTheme
                    ? Color.FromArgb(199, 20, 23, 26)
                    : Color.FromArgb(217, 243, 245, 248));
            resources["ControlCenterPanelBrush"] = new SolidColorBrush(
                isLightTheme
                    ? Color.FromArgb(240, 242, 244, 248)
                    : Color.FromArgb(245, 24, 26, 30));
            resources["ControlCenterPanelBorderBrush"] = new SolidColorBrush(
                isLightTheme
                    ? Color.FromArgb(166, 255, 255, 255)
                    : Color.FromArgb(28, 255, 255, 255));
            resources["ControlCenterCardBrush"] = new SolidColorBrush(
                isLightTheme
                    ? Color.FromArgb(230, 255, 255, 255)
                    : Color.FromArgb(235, 42, 44, 49));
            resources["ControlCenterBorderBrush"] = new SolidColorBrush(
                isLightTheme
                    ? Color.FromArgb(18, 15, 23, 42)
                    : Color.FromArgb(24, 255, 255, 255));
            resources["ControlCenterForegroundBrush"] = new SolidColorBrush(
                isLightTheme
                    ? Color.FromRgb(17, 19, 24)
                    : Color.FromRgb(243, 245, 248));
            resources["ControlCenterSecondaryBrush"] = new SolidColorBrush(
                isLightTheme
                    ? Color.FromRgb(100, 107, 120)
                    : Color.FromRgb(160, 165, 176));
            resources["ControlCenterHoverBrush"] = new SolidColorBrush(
                isLightTheme
                    ? Colors.White
                    : Color.FromRgb(55, 58, 64));
            resources["ControlCenterTrackBrush"] = new SolidColorBrush(
                isLightTheme
                    ? Color.FromArgb(23, 15, 23, 42)
                    : Color.FromArgb(32, 255, 255, 255));
            resources["ControlCenterOffPillBrush"] = new SolidColorBrush(
                isLightTheme
                    ? Color.FromArgb(20, 15, 23, 42)
                    : Color.FromArgb(32, 255, 255, 255));
            resources["ControlCenterAccentBrush"] = new SolidColorBrush(
                Color.FromRgb(0, 122, 255));
            resources["ControlCenterShadowColor"] = isLightTheme
                ? Color.FromRgb(15, 23, 42)
                : Colors.Black;
            resources["ControlCenterShadowOpacity"] = isLightTheme ? 0.20 : 0.34;
            resources["BarShadowColor"] = isLightTheme
                ? Color.FromRgb(15, 23, 42)
                : Color.FromRgb(0, 0, 0);
            resources["BarShadowOpacity"] = isLightTheme ? 0.06 : 0.28;
            resources["DockShadowColor"] = isLightTheme
                ? Color.FromRgb(15, 23, 42)
                : Color.FromRgb(0, 0, 0);
            resources["DockShadowOpacity"] = isLightTheme ? 0.18 : 0.34;
        }
    }
}
