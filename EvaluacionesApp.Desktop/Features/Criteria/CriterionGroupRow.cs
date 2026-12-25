using System;
using System.Reactive;
using System.Reactive.Disposables;
using System.Reactive.Disposables.Fluent;
using System.Reactive.Linq;
using System.Threading.Tasks;
using ReactiveUI;
using ReactiveUI.SourceGenerators;

namespace EvaluacionesApp.Desktop.Features.Criteria;

/// <summary>Cierre de un grupo: lo que suman sus criterios y la forma de añadir otro.</summary>
public sealed partial class CriterionGroupRow : ReactiveObject, ICriteriaRow
{
    private readonly CompositeDisposable anchors = new();
    private readonly CriterionGroup group;

    [Reactive(SetModifier = AccessModifier.Private)] private string sumText = string.Empty;
    [Reactive(SetModifier = AccessModifier.Private)] private bool isWhole;
    [Reactive(SetModifier = AccessModifier.Private)] private bool canAdjust;
    [ObservableAsProperty] private bool isVisible;

    public CriterionGroupRow(CriterionGroup group, CriterionRow? parentRow, CriteriaRowCommands commands)
    {
        this.group = group;
        Depth = parentRow == null ? 0 : parentRow.Depth + 1;
        AddText = parentRow == null ? "Añadir criterio" : "Añadir subcriterio";

        isVisibleHelper = (parentRow == null
                ? Observable.Return(true)
                : parentRow.WhenAnyValue(x => x.IsVisible, x => x.IsExpanded, (visible, expanded) => visible && expanded))
            .ToProperty(this, x => x.IsVisible)
            .DisposeWith(anchors);

        Add = commands.Create(() => commands.AddChild(parentRow?.Node));
        Adjust = commands.Create(() => DoAdjust(commands.Save), this.WhenAnyValue(x => x.CanAdjust));
        Refresh();
    }

    public int Depth { get; }

    public string AddText { get; }

    public ReactiveCommand<Unit, Unit> Add { get; }

    public ReactiveCommand<Unit, Unit> Adjust { get; }

    public void Refresh()
    {
        var total = group.Total;
        var sum = $"Suma {CriterionWeights.ToPercentText(total)} %";
        var difference = CriterionWeights.ToPercentText(Math.Abs(CriterionWeights.Whole - total));
        IsWhole = CriterionWeights.IsWhole(total);
        CanAdjust = !IsWhole;
        SumText = IsWhole
            ? $"{sum} ✓"
            : total > CriterionWeights.Whole
                ? $"{sum}: sobra un {difference} %"
                : $"{sum}: falta un {difference} %";
    }

    public void Dispose() => anchors.Dispose();

    async Task DoAdjust(Func<Task> save)
    {
        CriterionWeights.AdjustToWhole(group.Criteria);
        await save();
    }
}
