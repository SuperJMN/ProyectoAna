using System;
using System.Globalization;
using System.Reactive;
using System.Reactive.Disposables;
using System.Reactive.Disposables.Fluent;
using System.Reactive.Linq;
using System.Threading.Tasks;
using EvaluacionesApp.Desktop.Dynamic;
using EvaluacionesApp.Desktop.ViewModels;
using ReactiveUI;
using ReactiveUI.SourceGenerators;
using ReactiveUI.Validation.Extensions;
using ReactiveUI.Validation.Helpers;

namespace EvaluacionesApp.Desktop.Features.Criteria;

/// <summary>
/// Criterio editable en su propia fila. Lo escrito solo llega al criterio si es válido; si no,
/// el criterio conserva el valor que tenía antes de empezar a escribir.
/// </summary>
public sealed partial class CriterionRow : ReactiveValidationObject, ICriteriaRow
{
    private readonly CompositeDisposable anchors = new();
    private readonly CriterionGroup group;
    private readonly CriterionRow? parentRow;
    private string nameBeforeEditing;
    private decimal weightBeforeEditing;
    private bool isApplyingText;

    [Reactive] private string name;
    [Reactive] private string weightText;
    [Reactive(SetModifier = AccessModifier.Private)] private string? nameError;
    [Reactive(SetModifier = AccessModifier.Private)] private string? weightError;
    [Reactive(SetModifier = AccessModifier.Private)] private bool canReduceOthers;
    [Reactive(SetModifier = AccessModifier.Private)] private string finalShareText = string.Empty;
    [Reactive] private bool isExpanded;
    [ObservableAsProperty] private bool isVisible;
    [ObservableAsProperty] private string? message;

    public CriterionRow(
        ScopedCriterionNode node,
        CriterionGroup group,
        CriterionRow? parentRow,
        bool isExpanded,
        bool startsEditing,
        CriteriaRowCommands commands)
    {
        Node = node;
        this.group = group;
        this.parentRow = parentRow;
        this.isExpanded = isExpanded;
        StartsEditing = startsEditing;
        Depth = parentRow == null ? 0 : parentRow.Depth + 1;
        name = nameBeforeEditing = Criterion.Name;
        weightBeforeEditing = Criterion.Weight;
        weightText = CriterionWeights.ToPercentText(Criterion.Weight);
        group.Register(this);

        isVisibleHelper = (parentRow == null
                ? Observable.Return(true)
                : parentRow.WhenAnyValue(x => x.IsVisible, x => x.IsExpanded, (visible, expanded) => visible && expanded))
            .ToProperty(this, x => x.IsVisible)
            .DisposeWith(anchors);
        messageHelper = this.WhenAnyValue(x => x.NameError, x => x.WeightError, (nameProblem, weightProblem) => nameProblem ?? weightProblem)
            .ToProperty(this, x => x.Message)
            .DisposeWith(anchors);

        this.WhenAnyValue(x => x.Name)
            .Skip(1)
            .Subscribe(_ => ApplyName())
            .DisposeWith(anchors);
        this.WhenAnyValue(x => x.WeightText)
            .Skip(1)
            .Where(_ => !isApplyingText)
            .Subscribe(_ => ApplyWeightText())
            .DisposeWith(anchors);
        Criterion.WhenAnyValue(x => x.Weight)
            .Skip(1)
            .Where(_ => !isApplyingText)
            .Subscribe(_ => ShowWeight())
            .DisposeWith(anchors);

        this.ValidationRule(x => x.Name, this.WhenAnyValue(x => x.NameError), error => error == null, error => error ?? string.Empty)
            .DisposeWith(anchors);
        this.ValidationRule(x => x.WeightText, this.WhenAnyValue(x => x.WeightError), error => error == null, error => error ?? string.Empty)
            .DisposeWith(anchors);

        AddChild = commands.Create(() => commands.AddChild(node));
        Delete = commands.Create(() => commands.Delete(node), Observable.Return(!HasChildren));
        ReduceOthers = commands.Create(() => DoReduceOthers(commands.Save), this.WhenAnyValue(x => x.CanReduceOthers));
        ToggleExpanded = ReactiveCommand.Create(() => { IsExpanded = !IsExpanded; });
        Commit = ReactiveCommand.Create(DoCommit);
    }

    public ScopedCriterionNode Node { get; }

    public DynamicCriterion Criterion => Node.Criterion;

    public int Depth { get; }

    public bool HasChildren => Node.Children.Count > 0;

    /// <summary>Verdadero en un criterio recién creado, para empezar escribiendo su nombre.</summary>
    public bool StartsEditing { get; }

    public decimal FinalShare => (parentRow?.FinalShare ?? 1m) * group.ShareOf(Criterion);

    public ReactiveCommand<Unit, Unit> AddChild { get; }
    public ReactiveCommand<Unit, Unit> Delete { get; }
    public ReactiveCommand<Unit, Unit> ReduceOthers { get; }
    public ReactiveCommand<Unit, Unit> ToggleExpanded { get; }

    /// <summary>Da por terminada la edición al salir de una casilla.</summary>
    public ReactiveCommand<Unit, Unit> Commit { get; }

    public void Refresh()
    {
        FinalShareText = $"{(FinalShare * 100m).ToString("0.#", CultureInfo.CurrentCulture)} %";
    }

    public void RetryWeight()
    {
        ApplyWeightText();
        if (WeightError == null)
        {
            ShowWeight();
        }
    }

    public new void Dispose()
    {
        anchors.Dispose();
        base.Dispose();
    }

    void ApplyName()
    {
        var isValid = !string.IsNullOrWhiteSpace(Name);
        Criterion.Name = isValid ? Name : nameBeforeEditing;
        NameError = isValid ? null : "Escribe un nombre.";
    }

    void ApplyWeightText()
    {
        var error = ValidateWeightText(out var weight);
        SetWeight(error == null ? weight : weightBeforeEditing);
        WeightError = error;
    }

    string? ValidateWeightText(out decimal weight)
    {
        CanReduceOthers = false;
        if (!CriterionWeights.TryParsePercent(WeightText, out weight) || weight < 0m || weight > CriterionWeights.Whole)
        {
            return "Escribe un porcentaje entre 0 y 100.";
        }

        // Si los datos guardados ya superan el 100 %, se permite bajar el peso poco a poco, pero nunca subirlo.
        var remaining = CriterionWeights.Remaining(group.OthersThan(Criterion));
        var maximum = Math.Max(remaining, Math.Min(weightBeforeEditing, CriterionWeights.Whole));
        if (weight <= maximum)
        {
            return null;
        }

        CanReduceOthers = true;
        return $"El total superaría el 100 %. El máximo para este criterio es {CriterionWeights.ToPercentText(maximum)} %.";
    }

    void SetWeight(decimal weight)
    {
        isApplyingText = true;
        try
        {
            Criterion.Weight = weight;
        }
        finally
        {
            isApplyingText = false;
        }
    }

    void ShowWeight()
    {
        weightBeforeEditing = Criterion.Weight;
        isApplyingText = true;
        try
        {
            WeightText = CriterionWeights.ToPercentText(Criterion.Weight);
        }
        finally
        {
            isApplyingText = false;
        }

        WeightError = null;
        CanReduceOthers = false;
    }

    void DoCommit()
    {
        if (NameError != null)
        {
            Name = nameBeforeEditing;
        }

        nameBeforeEditing = Criterion.Name;

        if (WeightError == null)
        {
            ShowWeight();
        }

        group.RetryRejectedWeights(this);
    }

    async Task DoReduceOthers(Func<Task> save)
    {
        if (!CriterionWeights.TryParsePercent(WeightText, out var weight))
        {
            return;
        }

        CriterionWeights.AdjustTo(CriterionWeights.Whole - weight, group.OthersThan(Criterion));
        SetWeight(weight);
        ShowWeight();
        await save();
    }
}
