using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;

namespace EvaluacionesApp.Desktop.Controls;

/// <summary>Desplaza la página hasta un control cuando aparece, para que un aviso no quede fuera de la vista.</summary>
public static class AutoScroll
{
    public static readonly AttachedProperty<bool> WhenShownProperty =
        AvaloniaProperty.RegisterAttached<Control, bool>("WhenShown", typeof(AutoScroll));

    static AutoScroll()
    {
        Visual.IsVisibleProperty.Changed.AddClassHandler<Control>((control, _) =>
        {
            if (control.IsVisible && GetWhenShown(control))
            {
                Dispatcher.UIThread.Post(() =>
                {
                    // Sin tamaño todavía no hay hasta dónde desplazarse.
                    control.UpdateLayout();
                    control.BringIntoView();
                }, DispatcherPriority.Background);
            }
        });
    }

    public static bool GetWhenShown(Control control) => control.GetValue(WhenShownProperty);

    public static void SetWhenShown(Control control, bool value) => control.SetValue(WhenShownProperty, value);
}
