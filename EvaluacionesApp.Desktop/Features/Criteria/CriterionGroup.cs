using System.Collections.Generic;
using System.Linq;
using EvaluacionesApp.Desktop.Dynamic;

namespace EvaluacionesApp.Desktop.Features.Criteria;

/// <summary>Criterios hermanos de un mismo trimestre, que se reparten el 100 %.</summary>
public sealed class CriterionGroup(IReadOnlyList<DynamicCriterion> criteria)
{
    private readonly List<CriterionRow> rows = [];

    public IReadOnlyList<DynamicCriterion> Criteria { get; } = criteria;

    public decimal Total => CriterionWeights.Total(Criteria);

    public void Register(CriterionRow row) => rows.Add(row);

    public IReadOnlyList<DynamicCriterion> OthersThan(DynamicCriterion criterion)
    {
        return Criteria.Where(other => !ReferenceEquals(other, criterion)).ToList();
    }

    /// <summary>Parte del grupo que corresponde a un criterio, normalizada igual que al calcular la nota.</summary>
    public decimal ShareOf(DynamicCriterion criterion)
    {
        var total = Total;
        return total > 0m ? decimal.Max(criterion.Weight, 0m) / total : 1m / Criteria.Count;
    }

    /// <summary>Aplica los pesos que se rechazaron por falta de sitio, si el cambio en un hermano se lo ha dejado.</summary>
    public void RetryRejectedWeights(CriterionRow changed)
    {
        foreach (var row in rows.Where(row => !ReferenceEquals(row, changed) && row.WeightError != null))
        {
            row.RetryWeight();
        }
    }
}
