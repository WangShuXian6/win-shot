using Microsoft.UI.Xaml;
using Microsoft.UI.Dispatching;
using WinUIShot.Services;

namespace WinUIShot;

public partial class App : Application
{
    private static readonly string StartupLogPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "WinUIShot",
        "startup.log");

    public static MainWindow MainWindowInstance { get; private set; } = null!;
    public static FloatingToolWindow FloatingWindowInstance { get; private set; } = null!;
    public static SettingsService SettingsService { get; private set; } = null!;
    public static TrayIconService TrayIconService { get; private set; } = null!;

    public App()
    {
        UnhandledException += App_UnhandledException;
        InitializeComponent();
    }

    protected override void OnLaunched(Microsoft.UI.Xaml.LaunchActivatedEventArgs args)
    {
        WriteStartupLog("Launch started.", reset: true);

        SettingsService = new SettingsService();
        WriteStartupLog("Settings loaded.");

        MainWindowInstance = new MainWindow();
        WriteStartupLog("Main window constructed.");
        MainWindowInstance.Activate();
        WriteStartupLog("Main window activated.");
        MainWindowInstance.InitializeAfterActivation();
        WriteStartupLog("Main window initialized.");

        FloatingWindowInstance = new FloatingToolWindow();
        WriteStartupLog("Floating window constructed.");
        FloatingWindowInstance.Activate();
        WriteStartupLog("Floating window activated.");
        FloatingWindowInstance.InitializeAfterActivation();
        WriteStartupLog("Floating window initialized.");

        MainWindowInstance.AttachFloatingWindow(FloatingWindowInstance);
        WriteStartupLog("Floating window attached.");

        TrayIconService = new TrayIconService(
            DispatcherQueue.GetForCurrentThread(),
            () => MainWindowInstance.TriggerCaptureAsync(null),
            MainWindowInstance.ShowFromTray,
            MainWindowInstance.SafeShutdown);
        WriteStartupLog("Tray icon initialized.");
    }

    private static void App_UnhandledException(object sender, Microsoft.UI.Xaml.UnhandledExceptionEventArgs e)
    {
        WriteStartupLog("Unhandled exception: " + e.Exception);
    }

    private static void WriteStartupLog(string message, bool reset = false)
    {
        try
        {
            string? directory = Path.GetDirectoryName(StartupLogPath);
            if (!string.IsNullOrWhiteSpace(directory))
                Directory.CreateDirectory(directory);

            string line = $"{DateTimeOffset.Now:O} {message}{Environment.NewLine}";
            if (reset)
                File.WriteAllText(StartupLogPath, line);
            else
                File.AppendAllText(StartupLogPath, line);
        }
        catch
        {
            // Startup diagnostics must never prevent the app from opening.
        }
    }
}
