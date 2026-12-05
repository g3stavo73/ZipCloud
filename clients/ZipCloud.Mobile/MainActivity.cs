using Android.App;
using Android.Content.PM;
using Avalonia;
using Avalonia.Android;

namespace ZipCloud.Mobile;

[Activity(
    Label = "ZipCloud",
    Theme = "@style/MyTheme.NoActionBar",
    Icon = "@drawable/Icon",
    MainLauncher = true,
    ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.UiMode)]
public sealed class MainActivity : AvaloniaMainActivity<ZipCloud.ConsoleApp.App>
{
    protected override AppBuilder CustomizeAppBuilder(AppBuilder builder) =>
        base.CustomizeAppBuilder(builder).WithInterFont();
}
