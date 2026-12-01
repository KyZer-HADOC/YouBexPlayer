using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;

namespace YouBexPlayer;

public partial class App : Application
{
    public static string LogFilePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "YouBexPlayer",
        "startup.log");

    public static void WriteLog(string message)
    {
        try
        {
            string? directory = Path.GetDirectoryName(LogFilePath);
            if (!string.IsNullOrWhiteSpace(directory))
                Directory.CreateDirectory(directory);

            File.AppendAllText(
                LogFilePath,
                $"[{DateTimeOffset.Now:O}] {message}{Environment.NewLine}");
        }
        catch
        {
            // Logging must never stop the application.
        }
    }

    public static void WriteLog(string message, Exception exception)
    {
        WriteLog($"{message}{Environment.NewLine}{exception}");
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
        {
            if (args.ExceptionObject is Exception exception)
                WriteLog("UNHANDLED APPDOMAIN EXCEPTION", exception);
            else
                WriteLog("UNHANDLED APPDOMAIN EXCEPTION: " + args.ExceptionObject);
        };

        DispatcherUnhandledException += (_, args) =>
        {
            WriteLog("UNHANDLED WPF DISPATCHER EXCEPTION", args.Exception);
            MessageBox.Show(
                "YouBex Player encountered an unexpected error.\n\n" +
                args.Exception.Message + "\n\nDiagnostic log:\n" + LogFilePath,
                "YouBex Player",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            args.Handled = true;
        };

        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            WriteLog("UNOBSERVED TASK EXCEPTION", args.Exception);
            args.SetObserved();
        };

        base.OnStartup(e);

        try
        {
            WriteLog("PROCESS STARTING. Base directory: " + AppContext.BaseDirectory);

            var window = new MainWindow();
            MainWindow = window;
            window.Show();

            WriteLog("MAIN WINDOW SHOWN.");

            if (e.Args.Length > 0)
                window.OpenFilesFromShell(e.Args);
        }
        catch (Exception exception)
        {
            WriteLog("FATAL STARTUP EXCEPTION", exception);
            MessageBox.Show(
                "YouBex Player could not open.\n\n" +
                exception.Message + "\n\nDiagnostic log:\n" + LogFilePath,
                "YouBex Player",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            Shutdown(1);
        }
    }
}
