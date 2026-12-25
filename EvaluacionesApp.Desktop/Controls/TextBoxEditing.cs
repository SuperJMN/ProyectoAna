using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;

namespace EvaluacionesApp.Desktop.Controls;

/// <summary>Inicio y final de la edición de una casilla dentro de una lista.</summary>
public static class TextBoxEditing
{
    /// <summary>Comando que se ejecuta al salir de la casilla.</summary>
    public static readonly AttachedProperty<ICommand?> CommitCommandProperty =
        AvaloniaProperty.RegisterAttached<TextBox, ICommand?>("CommitCommand", typeof(TextBoxEditing));

    /// <summary>Lleva el foco a la casilla en cuanto aparece, con el texto seleccionado.</summary>
    public static readonly AttachedProperty<bool> StartsEditingProperty =
        AvaloniaProperty.RegisterAttached<TextBox, bool>("StartsEditing", typeof(TextBoxEditing));

    /// <summary>Selecciona todo el texto al entrar en la casilla, para escribir encima sin borrar antes.</summary>
    public static readonly AttachedProperty<bool> SelectsAllOnFocusProperty =
        AvaloniaProperty.RegisterAttached<TextBox, bool>("SelectsAllOnFocus", typeof(TextBoxEditing));

    static TextBoxEditing()
    {
        SelectsAllOnFocusProperty.Changed.AddClassHandler<TextBox>((box, _) =>
        {
            box.GotFocus -= OnGotFocus;
            if (GetSelectsAllOnFocus(box))
            {
                box.GotFocus += OnGotFocus;
            }
        });
        CommitCommandProperty.Changed.AddClassHandler<TextBox>((box, _) =>
        {
            box.LostFocus -= OnLostFocus;
            box.LostFocus += OnLostFocus;
        });
        StartsEditingProperty.Changed.AddClassHandler<TextBox>((box, _) =>
        {
            if (GetStartsEditing(box))
            {
                Dispatcher.UIThread.Post(() =>
                {
                    box.Focus(NavigationMethod.Tab);
                    box.SelectAll();
                }, DispatcherPriority.Background);
            }
        });
    }

    public static ICommand? GetCommitCommand(TextBox box) => box.GetValue(CommitCommandProperty);

    public static void SetCommitCommand(TextBox box, ICommand? value) => box.SetValue(CommitCommandProperty, value);

    public static bool GetStartsEditing(TextBox box) => box.GetValue(StartsEditingProperty);

    public static void SetStartsEditing(TextBox box, bool value) => box.SetValue(StartsEditingProperty, value);

    public static bool GetSelectsAllOnFocus(TextBox box) => box.GetValue(SelectsAllOnFocusProperty);

    public static void SetSelectsAllOnFocus(TextBox box, bool value) => box.SetValue(SelectsAllOnFocusProperty, value);

    static void OnGotFocus(object? sender, RoutedEventArgs e)
    {
        if (sender is TextBox box)
        {
            // Después de que la pulsación coloque el cursor.
            Dispatcher.UIThread.Post(box.SelectAll, DispatcherPriority.Background);
        }
    }

    static void OnLostFocus(object? sender, RoutedEventArgs e)
    {
        if (sender is TextBox box && GetCommitCommand(box) is { } command && command.CanExecute(null))
        {
            command.Execute(null);
        }
    }
}
