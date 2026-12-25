using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Reactive;
using System.Reactive.Concurrency;
using System.Reactive.Disposables;
using System.Reactive.Disposables.Fluent;
using System.Reactive.Linq;
using System.Threading.Tasks;
using DynamicData;
using DynamicData.Binding;
using EvaluacionesApp.Desktop.Dynamic;
using EvaluacionesApp.Desktop.Features.Criteria.Operations;
using EvaluacionesApp.Desktop.Persistence;
using EvaluacionesApp.Desktop.ViewModels;
using ReactiveUI;
using ReactiveUI.SourceGenerators;
using Zafiro.Avalonia.Dialogs;
using Zafiro.UI;
using Zafiro.UI.Shell.Utils;

namespace EvaluacionesApp.Desktop.Features.Criteria;

[Section(name: "Criteria", icon: "mdi-file-tree-outline", sortIndex: 5, FriendlyName = "Criterios")]
public partial class CriteriaViewModel : ReactiveObject, IDisposable
{
    private readonly CompositeDisposable anchors = new();
    private readonly IDialog dialogService;
    private readonly IDynamicSchoolStore store;
    private readonly INotificationService notifications;
    private readonly CriteriaCopyFeatureViewModel copyFeature;
    private readonly DynamicRoot root;
    private readonly IScheduler scheduler;
    private readonly HashSet<string> collapsedCriterionIds = [];
    private readonly SerialDisposable rowsLifetime = new();
    private string? criterionIdToEditAfterRebuild;

    [Reactive] private DynamicCourse? selectedCourse;
    [Reactive] private int selectedTerm = 1;

    public CriteriaViewModel(
        IDynamicSchoolStore store,
        IDialog dialogService,
        INotificationService notifications,
        IScheduler? scheduler = null,
        TimeSpan? criteriaRefreshInterval = null,
        TimeSpan? autoSaveInterval = null)
    {
        this.store = store;
        this.dialogService = dialogService;
        this.notifications = notifications;
        this.scheduler = scheduler ?? RxSchedulers.MainThreadScheduler;
        var refreshInterval = criteriaRefreshInterval ?? TimeSpan.FromMilliseconds(100);
        var saveInterval = autoSaveInterval ?? TimeSpan.FromMilliseconds(400);
        root = store.Root;

        // Reactive setup for courses
        root.Courses.ToObservableChangeSet()
            .Bind(out var courses)
            .Subscribe()
            .DisposeWith(anchors);
        Courses = courses;

        // Register/unregister courses for copy feature
        root.CoursesChanges
            .Subscribe(changes =>
            {
                foreach (var change in changes)
                {
                    if (change.Reason == ChangeReason.Add)
                        copyFeature?.RegisterCourse(change.Current);
                    else if (change.Reason == ChangeReason.Remove)
                        copyFeature?.UnregisterCourse(change.Current);
                }
            })
            .DisposeWith(anchors);

        // Reactive pipeline for criteria - rebuild when course, term, or criteria change
        var criteriaCollection = new ObservableCollection<ScopedCriterionNode>();
        Criteria = new ReadOnlyObservableCollection<ScopedCriterionNode>(criteriaCollection);

        var rowsCollection = new ObservableCollection<ICriteriaRow>();
        Rows = new ReadOnlyObservableCollection<ICriteriaRow>(rowsCollection);
        rowsLifetime.DisposeWith(anchors);

        void RebuildCriteria(DynamicCourse? course, int term)
        {
            criteriaCollection.Clear();
            if (course != null)
            {
                var nodes = course.FilterCriteriaTree(term)
                    .Select(root => ScopedCriterionNode.Build(root, term))
                    .OfType<ScopedCriterionNode>();
                foreach (var node in nodes)
                    criteriaCollection.Add(node);
            }

            RebuildRows(rowsCollection);
            RaiseCriteriaActionStateChanged();
        }

        // Rebuild when course or term changes
        this.WhenAnyValue(x => x.SelectedCourse, x => x.SelectedTerm)
            .ObserveOn(this.scheduler)
            .Subscribe(t => RebuildCriteria(t.Item1, t.Item2))
            .DisposeWith(anchors);

        // Also rebuild when criteria in the selected course change
        this.WhenAnyValue(x => x.SelectedCourse)
            .Select(course => course?.CriteriaChanges
                .MergeManyChangeSets(c => c.SelfAndDescendants())
                .Throttle(refreshInterval, this.scheduler)
                .Select(_ => Unit.Default) ?? Observable.Empty<Unit>())
            .Switch()
            .ObserveOn(this.scheduler)
            .Subscribe(_ => RebuildCriteria(SelectedCourse, SelectedTerm))
            .DisposeWith(anchors);

        // Auto-save when criteria in selected course change
        this.WhenAnyValue(x => x.SelectedCourse)
            .Select(course => course?.CriteriaChanges
                .MergeManyChangeSets(c => c.SelfAndDescendants())
                .AutoRefresh(c => c.Name)
                .AutoRefresh(c => c.Weight)
                .AutoRefresh(c => c.Term)
                .Where(changes => changes.Any(change => change.Reason == ChangeReason.Refresh))
                .Throttle(saveInterval, this.scheduler)
                .Select(_ => Unit.Default) ?? Observable.Empty<Unit>())
            .Switch()
            .InvokeCommand(ReactiveCommand.CreateFromTask(ExecuteSave))
            .DisposeWith(anchors);

        // Reactive pipeline for terms - just bind directly to course terms
        var termsCollection = new ObservableCollection<int>();
        Terms = new ReadOnlyObservableCollection<int>(termsCollection);

        this.WhenAnyValue(x => x.SelectedCourse)
            .ObserveOn(this.scheduler)
            .Subscribe(course =>
            {
                var terms = (course?.Terms ?? (IEnumerable<int>)new[] { 1, 2, 3 }).OrderBy(x => x);
                termsCollection.Clear();
                foreach (var term in terms)
                    termsCollection.Add(term);

                // Ensure selected term exists
                if (!termsCollection.Contains(SelectedTerm))
                    SelectedTerm = termsCollection.FirstOrDefault();
            })
            .DisposeWith(anchors);

        var hasCourse = this.WhenAnyValue(x => x.SelectedCourse).Select(c => c != null);
        AddRootCriterion = ReactiveCommand.CreateFromTask(DoAddRootCriterion, hasCourse);
        Save = ReactiveCommand.CreateFromTask(ExecuteSave);
        Save.ThrownExceptions
            .Subscribe(ex => _ = this.notifications.Show("No se pudieron guardar los criterios", ex.Message))
            .DisposeWith(anchors);

        var criteriaObservable = this.WhenAnyValue(x => x.Criteria)
            .Select(c => (IReadOnlyList<ScopedCriterionNode>)c);
        var selectedCourseObservable = this.WhenAnyValue(x => x.SelectedCourse);
        var selectedTermObservable = this.WhenAnyValue(x => x.SelectedTerm);

        copyFeature = new CriteriaCopyFeatureViewModel(store, criteriaObservable, selectedCourseObservable, selectedTermObservable);
        copyFeature.DisposeWith(anchors);
        copyFeature.WhenAnyValue(x => x.HasCopyCriteriaTargets)
            .Subscribe(_ =>
            {
                this.RaisePropertyChanged(nameof(HasCopyCriteriaTargets));
                RaiseCriteriaActionStateChanged();
            })
            .DisposeWith(anchors);

        // Register existing courses
        foreach (var course in root.Courses)
            copyFeature.RegisterCourse(course);

        // Set initial selection, and choose another course if the selected one is deleted
        SelectedCourse = Courses.FirstOrDefault();
        root.CoursesChanges
            .ObserveOn(this.scheduler)
            .Where(_ => SelectedCourse == null || !Courses.Contains(SelectedCourse))
            .Subscribe(_ => SelectedCourse = Courses.FirstOrDefault())
            .DisposeWith(anchors);
    }

    public ReadOnlyObservableCollection<ScopedCriterionNode> Criteria { get; }

    /// <summary>Criterios del trimestre en el orden en que se muestran, con el cierre de cada grupo.</summary>
    public ReadOnlyObservableCollection<ICriteriaRow> Rows { get; }

    public ReadOnlyObservableCollection<DynamicCourse> Courses { get; }

    public ReadOnlyObservableCollection<int> Terms { get; }

    public CriteriaCopyFeatureViewModel CopyFeature => copyFeature;

    public bool HasNoCriteriaForSelectedTerm => SelectedCourse != null && Criteria.Count == 0;

    public bool ShowAddRootCriterionAction => SelectedCourse != null;

    public bool HasCopyCriteriaTargets => copyFeature.HasCopyCriteriaTargets;

    public bool ShowCopyCriteriaAction => SelectedCourse != null && !HasNoCriteriaForSelectedTerm && HasCopyCriteriaTargets;

    public ReactiveCommand<Unit, Unit> AddRootCriterion { get; }
    public ReactiveCommand<Unit, Unit> Save { get; }

    public void Dispose()
    {
        anchors.Dispose();
    }

    private async Task DoAddRootCriterion()
    {
        if (SelectedCourse == null) return;

        var idx = SelectedCourse.Criteria.Count + 1;
        var model = new Criterion
        {
            Id = Guid.NewGuid().ToString(),
            Name = $"Criterio {idx}",
            Weight = CriterionWeights.Remaining(SelectedCourse.FilterCriteriaTree(SelectedTerm)),
            ClassId = string.Empty,
            Term = SelectedTerm
        };
        criterionIdToEditAfterRebuild = model.Id;
        SelectedCourse.AddCriterion(model);
        await ExecuteSave();
    }

    private async Task DoAddChildCriterion(ScopedCriterionNode node)
    {
        if (SelectedCourse == null) return;

        var parent = node.Criterion;
        if (node.Children.Count == 0)
        {
            var assessments = FindCriterionAssessments(SelectedCourse, parent);
            var scoredCount = assessments.Count(assessment => assessment.Score.HasValue);
            if (scoredCount > 0)
            {
                var confirmation = await dialogService.ShowConfirmation(
                    "Convertir en criterio calculado",
                    $"Este criterio tiene {scoredCount} valoración(es) directa(s). Al añadir subcriterios, esas valoraciones se eliminarán porque el criterio pasará a calcularse desde sus descendientes. ¿Deseas continuar?",
                    "Sí, añadir",
                    "Cancelar");

                if (!confirmation.HasValue || !confirmation.Value) return;
            }

            RemoveCriterionAssessments(SelectedCourse, parent);
        }

        var idx = parent.Children.Count + 1;
        var model = new Criterion
        {
            Id = Guid.NewGuid().ToString(),
            Name = $"Subcriterio {idx}",
            Weight = CriterionWeights.Remaining(parent.FilterChildren(SelectedTerm)),
            ClassId = string.IsNullOrWhiteSpace(parent.ClassId) ? string.Empty : parent.ClassId,
            Term = parent.Term ?? SelectedTerm
        };
        criterionIdToEditAfterRebuild = model.Id;
        collapsedCriterionIds.Remove(parent.Id);
        parent.AddChild(model);
        await ExecuteSave();
    }

    static List<DynamicAssessment> FindCriterionAssessments(DynamicCourse course, DynamicCriterion criterion)
    {
        return course.Classes
            .SelectMany(cls => cls.Assessments)
            .Where(assessment => assessment.CriterionId == criterion.Id)
            .ToList();
    }

    static void RemoveCriterionAssessments(DynamicCourse course, DynamicCriterion criterion)
    {
        foreach (var cls in course.Classes)
        {
            var toRemove = cls.Assessments
                .Where(assessment => assessment.CriterionId == criterion.Id)
                .ToList();

            foreach (var assessment in toRemove)
            {
                cls.RemoveAssessment(assessment);
            }
        }
    }

    private async Task DoDeleteCriterion(ScopedCriterionNode node)
    {
        var criterion = node.Criterion;
        if (SelectedCourse == null || criterion.Children.Count > 0) return;

        // Check if there are assessments (scores) referencing this criterion
        var assessmentsWithScores = SelectedCourse.Classes
            .SelectMany(c => c.Assessments)
            .Where(a => a.CriterionId == criterion.Id && a.Score.HasValue)
            .ToList();

        if (assessmentsWithScores.Any())
        {
            var count = assessmentsWithScores.Count;
            var confirmation = await dialogService.ShowConfirmation(
                "Confirmar borrado",
                $"Este criterio tiene {count} valoración(es) asociada(s). ¿Deseas borrar el criterio y todas sus valoraciones?",
                "Sí, borrar",
                "Cancelar");

            if (!confirmation.HasValue || !confirmation.Value) return;

            // Remove all assessments for this criterion from all classes
            foreach (var cls in SelectedCourse.Classes)
            {
                var toRemove = cls.Assessments
                    .Where(a => a.CriterionId == criterion.Id)
                    .ToList();

                foreach (var assessment in toRemove)
                    cls.RemoveAssessment(assessment);
            }
        }

        var parent = criterion.Parent;
        if (parent != null)
            parent.RemoveChild(criterion);
        else
            SelectedCourse.RemoveCriterion(criterion);

        await ExecuteSave();
    }

    private Task ExecuteSave() => store.SaveAsync();

    void RebuildRows(ObservableCollection<ICriteriaRow> rows)
    {
        var lifetime = new CompositeDisposable();
        var commands = new CriteriaRowCommands(
            node => node == null ? DoAddRootCriterion() : DoAddChildCriterion(node),
            DoDeleteCriterion,
            ExecuteSave,
            ex => _ = notifications.Show("No se pudieron guardar los criterios", ex.Message));

        rowsLifetime.Disposable = lifetime;
        rows.Clear();
        if (Criteria.Count > 0)
        {
            AddRows(rows, Criteria, null, commands, lifetime);
        }

        criterionIdToEditAfterRebuild = null;

        // El peso de un criterio cambia la suma de su grupo y lo que valen los criterios que contiene.
        rows.OfType<CriterionRow>()
            .Select(row => row.Criterion.WhenAnyValue(x => x.Weight))
            .Merge()
            .Subscribe(_ =>
            {
                foreach (var row in rows)
                {
                    row.Refresh();
                }
            })
            .DisposeWith(lifetime);
    }

    void AddRows(
        ObservableCollection<ICriteriaRow> rows,
        IReadOnlyList<ScopedCriterionNode> nodes,
        CriterionRow? parentRow,
        CriteriaRowCommands commands,
        CompositeDisposable lifetime)
    {
        var group = new CriterionGroup(nodes.Select(node => node.Criterion).ToList());
        foreach (var node in nodes)
        {
            var id = node.Criterion.Id;
            var row = new CriterionRow(
                node,
                group,
                parentRow,
                !collapsedCriterionIds.Contains(id),
                id == criterionIdToEditAfterRebuild,
                commands).DisposeWith(lifetime);
            row.WhenAnyValue(x => x.IsExpanded)
                .Subscribe(expanded => _ = expanded ? collapsedCriterionIds.Remove(id) : collapsedCriterionIds.Add(id))
                .DisposeWith(lifetime);
            rows.Add(row);

            if (node.Children.Count > 0)
            {
                AddRows(rows, node.Children, row, commands, lifetime);
            }
        }

        rows.Add(new CriterionGroupRow(group, parentRow, commands).DisposeWith(lifetime));
    }

    void RaiseCriteriaActionStateChanged()
    {
        this.RaisePropertyChanged(nameof(HasNoCriteriaForSelectedTerm));
        this.RaisePropertyChanged(nameof(ShowAddRootCriterionAction));
        this.RaisePropertyChanged(nameof(HasCopyCriteriaTargets));
        this.RaisePropertyChanged(nameof(ShowCopyCriteriaAction));
    }
}
