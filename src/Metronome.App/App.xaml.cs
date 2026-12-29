using System;
using System.Windows;
using System.Windows.Threading;

namespace Metronome.App;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        // No unhandled exception may ever crash the app silently: show a message and keep state.
        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += OnDomainUnhandledException;
        base.OnStartup(e);
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        MessageBox.Show(
            $"Errore imprevisto gestito: {e.Exception.Message}",
            "Metronome",
            MessageBoxButton.OK,
            MessageBoxImage.Warning);
        e.Handled = true;
    }

    private void OnDomainUnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        if (e.ExceptionObject is Exception ex)
        {
            MessageBox.Show(
                $"Errore grave: {ex.Message}",
                "Metronome",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }
}
