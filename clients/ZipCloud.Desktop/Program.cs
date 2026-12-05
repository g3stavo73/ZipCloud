using Avalonia;

namespace ZipCloud.Desktop;

internal static class Program
{
    [STAThread]
    public static void Main(string[] args) =>
        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);

    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<ZipCloud.ConsoleApp.App>()
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace();
}
