using System;
using System.Collections.Generic;
using System.Linq;
using EvaluacionesApp.Desktop.ViewModels;

namespace EvaluacionesApp.Desktop.Features.Grades;

public static class CriterionScoreAggregator
{
    public static decimal? Compute(ScopedCriterionNode node, ScoreRow row)
    {
        ArgumentNullException.ThrowIfNull(node);
        ArgumentNullException.ThrowIfNull(row);

        return node.Children.Count == 0
            ? row.GetScore(node.Criterion.Id)
            : Compute(node.Children, row);
    }

    /// <summary>Media ponderada de los criterios con nota; los que no la tienen no cuentan.</summary>
    public static decimal? Compute(IReadOnlyCollection<ScopedCriterionNode> siblings, ScoreRow row)
    {
        ArgumentNullException.ThrowIfNull(siblings);
        ArgumentNullException.ThrowIfNull(row);

        var contributions = new List<(decimal Value, decimal Weight)>();

        foreach (var child in siblings)
        {
            var childScore = Compute(child, row);
            if (!childScore.HasValue)
            {
                continue;
            }

            var weight = Math.Max(child.Criterion.Weight, 0m);
            contributions.Add((childScore.Value, weight));
        }

        if (contributions.Count == 0)
        {
            return null;
        }

        var weightSum = contributions.Sum(entry => entry.Weight);
        if (weightSum <= 0m)
        {
            return contributions.Average(entry => entry.Value);
        }

        var total = contributions.Sum(entry => entry.Value * (entry.Weight / weightSum));
        return total;
    }
}
