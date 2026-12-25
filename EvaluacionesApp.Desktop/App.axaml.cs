using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using System;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Markup.Xaml;
using EvaluacionesApp.Desktop.Dynamic;
using EvaluacionesApp.Desktop.Icons;
using EvaluacionesApp.Desktop.Shell;
using EvaluacionesApp.Desktop.Views;
using Microsoft.Extensions.DependencyInjection;
using Zafiro.Avalonia.Icons;
using Zafiro.Avalonia.Misc;
using Zafiro.Avalonia.Controls.Shell;

namespace EvaluacionesApp.Desktop;

public partial class App : Application
{
    private ServiceProvider? services;

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        IconControlProviderRegistry.Register(new OptrisIconControlProvider(), asDefault: true);
        IconControlProviderRegistry.Register(new SchoolIconControlProvider());

        this.Connect(
            () => new ShellView(),
            _ =>
            {
                var result = Task.Run(CompositionRoot.CreateAsync).GetAwaiter().GetResult();
                services = result.Services;
                return result.Shell;
            },
            () => new MainWindow());

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.ShutdownRequested += OnShutdownRequested;
            desktop.Exit += OnExit;
        }

        base.OnFrameworkInitializationCompleted();
    }

    private void OnShutdownRequested(object? sender, ShutdownRequestedEventArgs e) => SaveNow();

    /// <summary>
    /// Guarda y espera a que termine. Se usa cuando el sistema puede cerrar la aplicación sin más aviso.
    /// </summary>
    public void SaveNow()
    {
        var store = services?.GetService<IDynamicSchoolStore>();
        if (store == null) return;
        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            Task.Run(() => store.SaveAsync(cts.Token), cts.Token).Wait(TimeSpan.FromSeconds(5));
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[App] Save before closing failed: {ex}");
        }
    }

    private void OnExit(object? sender, ControlledApplicationLifetimeExitEventArgs e)
    {
        services?.Dispose();
        services = null;
    }
}
