using System.Windows;

namespace DesktopTodoWidget;

/// <summary>
/// Interaction logic for App.xaml
/// </summary>
public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        AppDomain.CurrentDomain.UnhandledException += (s, ev) => LogAndShow(ev.ExceptionObject as Exception);
        this.DispatcherUnhandledException += (s, ev) => { LogAndShow(ev.Exception); ev.Handled = true; };
        
        base.OnStartup(e);
    }

    private void LogAndShow(Exception? ex)
    {
        if (ex == null) return;
        string message = $"FATAL ERROR:\n{ex.Message}\n\n{ex.StackTrace}";
        
        // Try to log to temp
        try
        {
            string logPath = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "DesktopTodoWidget_CRASH.log");
            System.IO.File.AppendAllText(logPath, $"{DateTime.Now}: {message}\n\n");
        }
        catch { }

        MessageBox.Show(message, "DesktopTodoWidget Error", MessageBoxButton.OK, MessageBoxImage.Error);
    }
}


