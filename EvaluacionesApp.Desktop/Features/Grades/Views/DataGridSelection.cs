using Avalonia;
using Avalonia.Controls;

namespace EvaluacionesApp.Desktop.Features.Grades;

/// <summary>Mantiene a la vista la fila seleccionada de una tabla cuando la selección cambia sin pulsarla.</summary>
public static class DataGridSelection
{
    public static readonly AttachedProperty<bool> KeepVisibleProperty =
        AvaloniaProperty.RegisterAttached<DataGrid, bool>("KeepVisible", typeof(DataGridSelection));

    static DataGridSelection()
    {
        KeepVisibleProperty.Changed.AddClassHandler<DataGrid>((grid, _) =>
        {
            grid.SelectionChanged -= OnSelectionChanged;
            if (GetKeepVisible(grid))
            {
                grid.SelectionChanged += OnSelectionChanged;
            }
        });
    }

    public static bool GetKeepVisible(DataGrid grid) => grid.GetValue(KeepVisibleProperty);

    public static void SetKeepVisible(DataGrid grid, bool value) => grid.SetValue(KeepVisibleProperty, value);

    static void OnSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (sender is DataGrid { SelectedItem: { } item } grid)
        {
            grid.ScrollIntoView(item, null);
        }
    }
}
