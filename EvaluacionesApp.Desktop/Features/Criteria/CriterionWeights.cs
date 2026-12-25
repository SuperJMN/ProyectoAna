using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using EvaluacionesApp.Desktop.Dynamic;

namespace EvaluacionesApp.Desktop.Features.Criteria;

/// <summary>
/// Reglas de reparto entre criterios hermanos. Los pesos se guardan como fracción (0 a 1) y se editan como porcentaje.
/// </summary>
public static class CriterionWeights
{
    public const decimal Whole = 1m;

    // Cuatro decimales de fracción equivalen a dos decimales de porcentaje.
    private const int Precision = 4;
    private const decimal Step = 0.0001m;

    public static decimal Total(IEnumerable<DynamicCriterion> criteria)
    {
        return criteria.Sum(criterion => Math.Max(criterion.Weight, 0m));
    }

    /// <summary>Peso que queda libre, redondeado hacia abajo para no pasar nunca del 100 %.</summary>
    public static decimal Remaining(IEnumerable<DynamicCriterion> others)
    {
        var free = Math.Max(Whole - Total(others), 0m);
        return Math.Floor(free / Step) * Step;
    }

    public static bool IsWhole(decimal total) => Math.Round(total, Precision) == Whole;

    /// <summary>
    /// Escala los pesos para que sumen exactamente el 100 % conservando sus proporciones.
    /// Si todos son cero, los reparte por igual.
    /// </summary>
    public static void AdjustToWhole(IReadOnlyCollection<DynamicCriterion> criteria) => AdjustTo(Whole, criteria);

    /// <summary>Como <see cref="AdjustToWhole"/>, para que los pesos sumen <paramref name="target"/>.</summary>
    public static void AdjustTo(decimal target, IReadOnlyCollection<DynamicCriterion> criteria)
    {
        if (criteria.Count == 0)
        {
            return;
        }

        var total = Total(criteria);
        var shares = criteria
            .Select(criterion => (
                Criterion: criterion,
                Share: total > 0m
                    ? Math.Round(Math.Max(criterion.Weight, 0m) / total * target, Precision)
                    : Math.Round(target / criteria.Count, Precision)))
            .ToList();

        var largest = shares.MaxBy(entry => entry.Share).Criterion;
        var roundingError = target - shares.Sum(entry => entry.Share);

        foreach (var (criterion, share) in shares)
        {
            criterion.Weight = ReferenceEquals(criterion, largest) ? share + roundingError : share;
        }
    }

    public static bool TryParsePercent(string? text, out decimal weight)
    {
        // La coma y el punto valen siempre como separador decimal; no se admiten separadores de miles.
        var normalized = (text ?? string.Empty).Replace("%", string.Empty).Replace(',', '.');
        if (!decimal.TryParse(normalized, NumberStyles.Number & ~NumberStyles.AllowThousands, CultureInfo.InvariantCulture, out var percent)
            || Math.Abs(percent) > 1_000_000m)
        {
            weight = 0m;
            return false;
        }

        weight = Math.Round(percent / 100m, Precision);
        return true;
    }

    public static string ToPercentText(decimal weight)
    {
        return (weight * 100m).ToString("0.##", CultureInfo.CurrentCulture);
    }
}
