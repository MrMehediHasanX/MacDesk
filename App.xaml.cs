using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Security;
using System.Windows;
using System.Windows.Threading;
using MacDesk.Services;

namespace MacDesk
{
    public partial class App : Application
    {
        private TaskbarVisibilityController _taskbarVisibility;

        public App()
        {
            DispatcherUnhandledException += App_DispatcherUnhandledException;
            SessionEnding += App_SessionEnding;
            AppDomain.CurrentDomain.UnhandledException += CurrentDomain_UnhandledException;
            AppDomain.CurrentDomain.ProcessExit += CurrentDomain_ProcessExit;
        }

        protected override void OnStartup(StartupEventArgs e)
        {
            try
            {
                _taskbarVisibility = new TaskbarVisibilityController();
                if (!_taskbarVisibility.Start())
                {
                    _taskbarVisibility.Dispose();
                    _taskbarVisibility = null;
                    Shutdown();
                    return;
                }
            }
            catch (Win32Exception exception)
            {
                StartupFailed(exception);
                return;
            }
            catch (IOException exception)
            {
                StartupFailed(exception);
                return;
            }
            catch (UnauthorizedAccessException exception)
            {
                StartupFailed(exception);
                return;
            }
            catch (InvalidOperationException exception)
            {
                StartupFailed(exception);
                return;
            }
            catch (SecurityException exception)
            {
                StartupFailed(exception);
                return;
            }

            base.OnStartup(e);
        }

        protected override void OnExit(ExitEventArgs e)
        {
            RestoreTaskbar(true);
            if (_taskbarVisibility != null)
            {
                _taskbarVisibility.Dispose();
                _taskbarVisibility = null;
            }

            base.OnExit(e);
        }

        private void StartupFailed(Exception exception)
        {
            RestoreTaskbar(false);
            MessageBox.Show(
                "MacDesk could not safely hide the Windows taskbar.\n\n" + exception.Message,
                "MacDesk",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            Shutdown(-1);
        }

        private void App_DispatcherUnhandledException(
            object sender,
            DispatcherUnhandledExceptionEventArgs e)
        {
            RestoreTaskbar(false);
        }

        private void App_SessionEnding(object sender, SessionEndingCancelEventArgs e)
        {
            RestoreTaskbar(false);
        }

        private void CurrentDomain_UnhandledException(object sender, UnhandledExceptionEventArgs e)
        {
            RestoreTaskbar(false);
        }

        private void CurrentDomain_ProcessExit(object sender, EventArgs e)
        {
            RestoreTaskbar(false);
        }

        private void RestoreTaskbar(bool showError)
        {
            if (_taskbarVisibility == null)
            {
                return;
            }

            try
            {
                _taskbarVisibility.Restore();
            }
            catch (IOException exception)
            {
                ReportRestoreFailure(exception, showError);
            }
            catch (UnauthorizedAccessException exception)
            {
                ReportRestoreFailure(exception, showError);
            }
            catch (Win32Exception exception)
            {
                ReportRestoreFailure(exception, showError);
            }
            catch (InvalidOperationException exception)
            {
                ReportRestoreFailure(exception, showError);
            }
            catch (SecurityException exception)
            {
                ReportRestoreFailure(exception, showError);
            }
        }

        private static void ReportRestoreFailure(Exception exception, bool showError)
        {
            Trace.TraceError("MacDesk could not restore the Windows taskbar: " + exception);
            if (showError)
            {
                MessageBox.Show(
                    "MacDesk could not restore the Windows taskbar. The saved recovery state will be retried the next time MacDesk starts.\n\n" +
                    exception.Message,
                    "MacDesk",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
        }
    }
}
