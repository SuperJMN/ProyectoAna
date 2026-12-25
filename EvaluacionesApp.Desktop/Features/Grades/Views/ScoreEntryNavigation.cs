using System.Collections.Generic;
using System.Linq;
using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace EvaluacionesApp.Desktop.Features.Grades;

/// <summary>
/// Recorre con Intro y el tabulador las casillas visibles de un control. Tras la última ejecuta
/// <see cref="NextCommandProperty"/> y sigue por la primera casilla del elemento siguiente.
/// Con Mayús retrocede.
/// </summary>
public static class ScoreEntryNavigation
{
    public static readonly AttachedProperty<ICommand?> NextCommandProperty =
        AvaloniaProperty.RegisterAttached<Control, ICommand?>("NextCommand", typeof(ScoreEntryNavigation));

    private const string InvalidClass = "invalid";

    static ScoreEntryNavigation()
    {
        NextCommandProperty.Changed.AddClassHandler<Control>((control, _) =>
        {
            // En fase de túnel, para adelantarse al árbol, que usa Intro para plegar los grupos.
            control.RemoveHandler(InputElement.KeyDownEvent, OnKeyDown);
            control.AddHandler(InputElement.KeyDownEvent, OnKeyDown, RoutingStrategies.Tunnel);
        });
    }

    public static ICommand? GetNextCommand(Control control) => control.GetValue(NextCommandProperty);

    public static void SetNextCommand(Control control, ICommand? value) => control.SetValue(NextCommandProperty, value);

    static void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (sender is not Control container
            || e.Key is not (Key.Enter or Key.Tab)
            || e.KeyModifiers is not (KeyModifiers.None or KeyModifiers.Shift)
            || (e.Source as Visual)?.FindAncestorOfType<TextBox>(includeSelf: true) is not { } current)
        {
            return;
        }

        var backwards = e.KeyModifiers == KeyModifiers.Shift;
        var boxes = FindBoxes(container);
        var target = boxes.ElementAtOrDefault(boxes.IndexOf(current) + (backwards ? -1 : 1));

        if (!backwards && current.Classes.Contains(InvalidClass))
        {
            // No se avanza con una nota sin corregir: su aviso dejaría de verse.
            e.Handled = true;
        }
        else if (target != null)
        {
            Focus(target);
            e.Handled = true;
        }
        else if (!backwards && GetNextCommand(container) is { } next && next.CanExecute(null))
        {
            next.Execute(null);
            FocusFirstWhenReady(container);
            e.Handled = true;
        }
        else if (e.Key == Key.Enter)
        {
            e.Handled = true;
        }
    }

    static void FocusFirstWhenReady(Control container)
    {
        // El detalle puede recrearse al cambiar de elemento, así que se busca de nuevo desde un ancestro estable.
        var host = container.FindAncestorOfType<UserControl>();
        Dispatcher.UIThread.Post(() =>
        {
            var scope = container.IsAttachedToVisualTree()
                ? container
                : host?.GetVisualDescendants().OfType<Control>().FirstOrDefault(control => control.IsSet(NextCommandProperty));

            if (scope != null && FindBoxes(scope).FirstOrDefault() is { } first)
            {
                Focus(first);
            }
        }, DispatcherPriority.Background);
    }

    static List<TextBox> FindBoxes(Visual container)
    {
        return container.GetVisualDescendants()
            .OfType<TextBox>()
            .Where(box => box.IsEffectivelyVisible && box.IsEffectivelyEnabled)
            .ToList();
    }

    static void Focus(TextBox box)
    {
        box.Focus(NavigationMethod.Tab);
        box.SelectAll();
        box.BringIntoView();
    }
}
