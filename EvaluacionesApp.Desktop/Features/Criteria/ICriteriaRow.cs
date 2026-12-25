using System;

namespace EvaluacionesApp.Desktop.Features.Criteria;

/// <summary>Fila de la tabla de criterios: un criterio o el cierre de un grupo.</summary>
public interface ICriteriaRow : IDisposable
{
    int Depth { get; }

    /// <summary>Falso si algún criterio que la contiene está plegado.</summary>
    bool IsVisible { get; }

    /// <summary>Actualiza lo que depende de los pesos de otros criterios.</summary>
    void Refresh();
}
