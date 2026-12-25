using Avalonia;
using Avalonia.Controls;
using Avalonia.Markup.Xaml.Templates;
using Zafiro.Avalonia.Icons;
using Zafiro.UI;

namespace EvaluacionesApp.Desktop.Icons;

/// <summary>
/// Resuelve los iconos "school:nombre" con los dibujos de SchoolIcons.axaml.
/// </summary>
public sealed class SchoolIconControlProvider : IIconControlProvider
{
    public string Prefix => "school";

    public Control? Create(IIcon icon, string valueWithoutPrefix)
    {
        if (Application.Current?.TryGetResource($"SchoolIcon.{valueWithoutPrefix}", null, out var resource) != true
            || resource is not Template template)
        {
            return null;
        }

        var control = template.Build();
        control?.Classes.Add("SchoolIcon");
        return control;
    }
}
