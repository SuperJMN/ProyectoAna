using Android.App;
using Android.Content.PM;
using Avalonia.Android;
using EvaluacionesApp.Desktop;

namespace EvaluacionesApp.Android;

[Activity(
    Label = "Evaluaciones",
    Theme = "@style/MyTheme.Splash",
    Icon = "@mipmap/appicon",
    MainLauncher = true,
    ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.UiMode)]
public class MainActivity : AvaloniaMainActivity
{
    // Android puede cerrar la aplicación en segundo plano sin avisar: este es el último momento seguro para guardar.
    protected override void OnPause()
    {
        (Avalonia.Application.Current as App)?.SaveNow();
        base.OnPause();
    }
}
