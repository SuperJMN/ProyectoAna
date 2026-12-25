using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Reactive;
using System.Reactive.Concurrency;
using System.Reactive.Disposables;
using System.Reactive.Disposables.Fluent;
using System.Reactive.Linq;
using System.Reactive.Subjects;
using System.Threading.Tasks;
using CSharpFunctionalExtensions;
using DynamicData;
using DynamicData.Binding;
using EvaluacionesApp.Desktop.Dynamic;
using EvaluacionesApp.Desktop.ViewModels;
using ReactiveUI;
using ReactiveUI.SourceGenerators;
using Zafiro.UI.Shell;
using Zafiro.UI.Shell.Utils;

namespace EvaluacionesApp.Desktop.Features.Grades;

[Section(name: "Grades", icon: "school:graded-exam", sortIndex: 6, FriendlyName = "Notas")]
public partial class GradesViewModel : ReactiveObject, IDisposable
{
    private readonly IDynamicSchoolStore store;
    private readonly SchoolSelectionState selection;
    private readonly IScheduler scheduler;
    private readonly IShell? shell;
    private readonly CompositeDisposable anchors = new();
    private readonly SourceCache<ScoreRow, string> scoreRowsCache = new(row => row.Student.Id);
    private readonly ObservableCollection<DynamicCriterion> leafCriteriaInternal = new();
    [Reactive(SetModifier = AccessModifier.Private)]
    private ReadOnlyObservableCollection<DynamicCourse> courses = new(new ObservableCollection<DynamicCourse>());

    [Reactive(SetModifier = AccessModifier.Private)]
    private ReadOnlyObservableCollection<ScoreRow> scoreRows = new(new ObservableCollection<ScoreRow>());
    private DynamicRoot? root;
    private bool syncingSchoolSelection;

    [Reactive]
    private IEnumerable<ScopedCriterionNode> criteriaTree = Enumerable.Empty<ScopedCriterionNode>();

    [Reactive(SetModifier = AccessModifier.Private)]
    private bool hasStudentsForSelectedClass;

    [Reactive(SetModifier = AccessModifier.Private)]
    private bool hasCriteriaForSelectedTerm;

    [Reactive(SetModifier = AccessModifier.Private)]
    private bool hasGradeBookContent;

    [Reactive(SetModifier = AccessModifier.Private)]
    private bool hasGradesEmptyState;

    [Reactive(SetModifier = AccessModifier.Private)]
    private string gradesEmptyStateTitle = string.Empty;

    [Reactive(SetModifier = AccessModifier.Private)]
    private string gradesEmptyStateMessage = string.Empty;

    [Reactive(SetModifier = AccessModifier.Private)]
    private bool showOpenCoursesAction;

    [Reactive(SetModifier = AccessModifier.Private)]
    private bool showOpenClassesAction;

    [Reactive(SetModifier = AccessModifier.Private)]
    private bool showOpenStudentsAction;

    [Reactive(SetModifier = AccessModifier.Private)]
    private bool showOpenCriteriaAction;

    private readonly Zafiro.UI.INotificationService? notifications;

    public GradesViewModel(IDynamicSchoolStore store, Zafiro.UI.INotificationService notifications, IScheduler? scheduler = null, TimeSpan? autoSaveInterval = null, SchoolSelectionState? selection = null, IShell? shell = null)
        : this(store, scheduler, autoSaveInterval, selection, shell)
    {
        this.notifications = notifications;
        Save.ThrownExceptions
            .Subscribe(ex => _ = notifications.Show("No se pudieron guardar las notas", ex.Message))
            .DisposeWith(anchors);
    }

    public GradesViewModel(IDynamicSchoolStore store, IScheduler? scheduler = null, TimeSpan? autoSaveInterval = null, SchoolSelectionState? selection = null, IShell? shell = null)
    {
        this.store = store;
        this.selection = selection ?? new SchoolSelectionState();
        this.scheduler = scheduler ?? RxSchedulers.MainThreadScheduler;
        this.shell = shell;
        var interval = autoSaveInterval ?? TimeSpan.FromMilliseconds(400);

        LeafCriteria = new ReadOnlyObservableCollection<DynamicCriterion>(leafCriteriaInternal);

        Save = ReactiveCommand.CreateFromTask(ExecuteSave);
        Reload = ReactiveCommand.CreateFromTask(DoReload);
        SelectNextStudent = ReactiveCommand.Create(
            () => { SelectedScoreRow = NextScoreRow(); },
            this.WhenAnyValue(x => x.SelectedScoreRow).Select(_ => NextScoreRow() != null));
        OpenCourses = CreateNavigationCommand("Courses");
        OpenClasses = CreateNavigationCommand("Classes");
        OpenStudents = CreateNavigationCommand("Students");
        OpenCriteria = CreateNavigationCommand("Criteria");

        scoreRowsCache
            .Connect()
            .ObserveOn(this.scheduler)
            .SortAndBind(out scoreRows, SortExpressionComparer<ScoreRow>.Ascending(row => row.Position))
            .DisposeMany()
            .Subscribe()
            .DisposeWith(anchors);

        ScoreRows = scoreRows;

        Initialization = Load();

        var selectedCourseChanges = this.WhenAnyValue(x => x.SelectedCourse)
            .Replay(1)
            .RefCount();

        selectedCourseChanges
            .Select(ResolveClass)
            .ObserveOn(this.scheduler)
            .BindTo(this, x => x.SelectedClass)
            .DisposeWith(anchors);

        selectedCourseChanges
            .Select(course => course != null
                ? course.ClassesChanges.Select(_ => Unit.Default).StartWith(Unit.Default)
                : Observable.Return(Unit.Default))
            .Switch()
            .ObserveOn(this.scheduler)
            .Subscribe(_ => EnsureSelectedClass())
            .DisposeWith(anchors);

        BindSchoolSelection();

        var weightChanges = selectedCourseChanges
            .Select(course => course != null
                ? course.AllCriteria()
                    .AutoRefresh(c => c.Weight)
                    .Where(changes => changes.Any(change => change.Reason == ChangeReason.Refresh))
                    .Throttle(TimeSpan.FromMilliseconds(400), this.scheduler)
                    .Select(_ => Unit.Default)
                : Observable.Empty<Unit>())
            .Switch()
            .Publish()
            .RefCount();

        // Sin pasar por un comando: InvokeCommand descartaría la señal si el anterior aún no consta como terminado.
        weightChanges
            .Subscribe(_ => RebuildScoreRows())
            .DisposeWith(anchors);

        var leafCriteriaChanges = selectedCourseChanges
            .Select(course => course != null
                ? course.LeafCriteria().Select(_ => Unit.Default).StartWith(Unit.Default)
                : Observable.Return(Unit.Default))
            .Switch();

        leafCriteriaChanges
            .Merge(this.WhenAnyValue(x => x.SelectedClass).Select(_ => Unit.Default))
            .Merge(this.WhenAnyValue(x => x.SelectedTerm).Select(_ => Unit.Default))
            .Subscribe(_ => RebuildScoreRows())
            .DisposeWith(anchors);

        this.WhenAnyValue(x => x.SelectedClass, x => x.SelectedTerm)
            .Subscribe(_ => this.RaisePropertyChanged(nameof(ScoreDetailsScopeKey)))
            .DisposeWith(anchors);

        selectedCourseChanges
            .Select(course => course != null
                ? course.TermsChanges
                    .Select(_ => Unit.Default)
                    .StartWith(Unit.Default)
                : Observable.Return(Unit.Default))
            .Switch()
            .ObserveOn(this.scheduler)
            .Subscribe(_ => UpdateTerms(SelectedCourse))
            .DisposeWith(anchors);

        var studentChanges = this.WhenAnyValue(x => x.SelectedClass)
            .Select(cls => cls != null
                ? cls.StudentsChanges.Throttle(TimeSpan.FromMilliseconds(200), this.scheduler).Select(_ => Unit.Default)
                : Observable.Return(Unit.Default))
            .Switch()
            .Publish()
            .RefCount();

        studentChanges
            .Subscribe(_ => RebuildScoreRows())
            .DisposeWith(anchors);

        var assessmentChanges = this.WhenAnyValue(x => x.SelectedClass)
            .Select(cls => cls != null
                ? cls.AssessmentsChanges
                    .AutoRefresh(a => a.Score)
                    .Where(changes => changes.Any(change => change.Reason == ChangeReason.Refresh))
                    .Select(_ => Unit.Default)
                : Observable.Empty<Unit>())
            .Switch()
            .Publish()
            .RefCount();

        var saveSignals = Observable.Merge(weightChanges, assessmentChanges);

        var savePipeline = interval > TimeSpan.Zero
            ? saveSignals.Throttle(interval, this.scheduler)
            : saveSignals;

        // InvokeCommand descartaría la señal si hay otro guardado en curso, y la última nota se quedaría sin guardar.
        savePipeline
            .Select(_ => Observable.Defer(() => Save.Execute()).Catch(Observable.Empty<Unit>()))
            .Concat()
            .Subscribe()
            .DisposeWith(anchors);
    }

    public Task Initialization { get; }

    [Reactive] private DynamicCourse? selectedCourse;
    [Reactive] private DynamicClass? selectedClass;
    public ReadOnlyObservableCollection<DynamicCriterion> LeafCriteria { get; }

    [Reactive] private ScoreRow? selectedScoreRow;

    public ObservableCollection<int> Terms { get; } = new();
    [Reactive] private int selectedTerm = 1;

    public string ScoreDetailsScopeKey => $"{SelectedClass?.Id}:{SelectedTerm}";

    public ReactiveCommand<Unit, Unit> Reload { get; }
    public ReactiveCommand<Unit, Unit> Save { get; }
    public ReactiveCommand<Unit, Unit> SelectNextStudent { get; }
    public ReactiveCommand<Unit, Unit> OpenCourses { get; }
    public ReactiveCommand<Unit, Unit> OpenClasses { get; }
    public ReactiveCommand<Unit, Unit> OpenStudents { get; }
    public ReactiveCommand<Unit, Unit> OpenCriteria { get; }

    async Task Load()
    {
        root = store.Root;
        Courses = root.Courses;
        SelectedCourse = ResolveCourse(selection.SelectedCourse);
        UpdateTerms(SelectedCourse);

        root.CoursesChanges
            .ObserveOn(scheduler)
            .Subscribe(_ => EnsureSelectedCourse())
            .DisposeWith(anchors);

        await Task.CompletedTask;
    }

    void RebuildScoreRows()
    {
        var previousSelection = Maybe<ScoreRow>.From(SelectedScoreRow).Map(row => row.Student.Id);

        scoreRowsCache.Edit(cache => cache.Clear());
        leafCriteriaInternal.Clear();

        var courseOption = Maybe<DynamicCourse>.From(SelectedCourse);
        var classOption = Maybe<DynamicClass>.From(SelectedClass);

        if (courseOption.HasNoValue || classOption.HasNoValue)
        {
            SelectedScoreRow = null;
            CriteriaTree = Enumerable.Empty<ScopedCriterionNode>();
            UpdateEmptyState(SelectedCourse, SelectedClass, []);
            return;
        }

        var course = courseOption.Value;
        var cls = classOption.Value;
        var tree = course.FilterCriteriaTree(SelectedTerm)
            .Select(root => ScopedCriterionNode.Build(root, SelectedTerm))
            .Where(node => node != null)
            .Select(node => node!)
            .ToList();
        CriteriaTree = tree;
        var leaves = course.EnumerateLeafCriteria(SelectedTerm).ToList();
        UpdateEmptyState(course, cls, leaves);

        foreach (var leaf in leaves)
        {
            leafCriteriaInternal.Add(leaf);
        }

        scoreRowsCache.Edit(cache =>
        {
            // La caché no conserva el orden de inserción al vaciarla y llenarla de nuevo.
            var position = 0;
            foreach (var student in cls.Students)
            {
                var row = new ScoreRow(cls, student, leaves, SelectedTerm, scheduler) { Position = position++ };
                row.SetCriteria(tree);
                cache.AddOrUpdate(row);
            }
        });

        SelectedScoreRow = previousSelection
            .Bind(id => Maybe<ScoreRow>.From(ScoreRows.FirstOrDefault(r => r.Student.Id == id)))
            .Match(value => value, () => ScoreRows.FirstOrDefault());
    }

    void UpdateEmptyState(DynamicCourse? course, DynamicClass? cls, IReadOnlyCollection<DynamicCriterion> leaves)
    {
        var hasStudents = cls?.Students.Count > 0;
        var hasCriteria = leaves.Count > 0;

        HasStudentsForSelectedClass = hasStudents;
        HasCriteriaForSelectedTerm = hasCriteria;
        HasGradeBookContent = course != null && cls != null && hasStudents && hasCriteria;
        HasGradesEmptyState = !HasGradeBookContent;
        ShowOpenCoursesAction = course == null;
        ShowOpenClassesAction = course != null && cls == null;
        ShowOpenStudentsAction = course != null && cls != null && !hasStudents;
        ShowOpenCriteriaAction = course != null && cls != null && !hasCriteria;

        (GradesEmptyStateTitle, GradesEmptyStateMessage) = (course, cls, hasStudents, hasCriteria) switch
        {
            (null, _, _, _) => (
                "Sin cursos disponibles",
                "Crea un curso y una clase antes de introducir notas."),
            (_, null, _, _) => (
                "Sin clases en este curso",
                "Crea una clase o elige otro curso para continuar."),
            (_, _, false, false) => (
                "Faltan alumnos y criterios",
                "Añade alumnos a esta clase y crea criterios para el trimestre antes de poner notas."),
            (_, _, false, true) => (
                "La clase no tiene alumnos",
                "Añade alumnos en la sección Alumnos o elige otra clase para introducir notas."),
            (_, _, true, false) => (
                "Sin criterios para este trimestre",
                "Crea criterios para este trimestre antes de introducir notas."),
            _ => (string.Empty, string.Empty)
        };
    }

    ScoreRow? NextScoreRow()
    {
        return SelectedScoreRow == null
            ? null
            : ScoreRows.SkipWhile(row => !ReferenceEquals(row, SelectedScoreRow)).Skip(1).FirstOrDefault();
    }

    ReactiveCommand<Unit, Unit> CreateNavigationCommand(string sectionId)
    {
        return ReactiveCommand.Create(() => shell?.GoToSection(sectionId));
    }

    void EnsureSelectedCourse()
    {
        var resolved = ResolveCourse(SelectedCourse ?? selection.SelectedCourse);
        if (!ReferenceEquals(SelectedCourse, resolved))
        {
            SelectedCourse = resolved;
        }
    }

    void EnsureSelectedClass()
    {
        var resolved = ResolveClass(SelectedCourse);
        if (!ReferenceEquals(SelectedClass, resolved))
        {
            SelectedClass = resolved;
        }
    }

    void BindSchoolSelection()
    {
        this.WhenAnyValue(x => x.SelectedCourse)
            .Skip(1)
            .Subscribe(PublishSelectedCourse)
            .DisposeWith(anchors);

        this.WhenAnyValue(x => x.SelectedClass)
            .Skip(1)
            .Subscribe(PublishSelectedClass)
            .DisposeWith(anchors);

        selection.WhenAnyValue(x => x.SelectedCourse)
            .Skip(1)
            .ObserveOn(scheduler)
            .Subscribe(ApplySelectedCourse)
            .DisposeWith(anchors);

        selection.WhenAnyValue(x => x.SelectedClass)
            .Skip(1)
            .ObserveOn(scheduler)
            .Subscribe(ApplySelectedClass)
            .DisposeWith(anchors);
    }

    void PublishSelectedCourse(DynamicCourse? course)
    {
        if (syncingSchoolSelection)
        {
            return;
        }

        syncingSchoolSelection = true;
        try
        {
            selection.SelectedCourse = course;
        }
        finally
        {
            syncingSchoolSelection = false;
        }
    }

    void PublishSelectedClass(DynamicClass? cls)
    {
        if (syncingSchoolSelection)
        {
            return;
        }

        syncingSchoolSelection = true;
        try
        {
            selection.SelectedClass = cls;

            var owner = cls == null ? null : FindCourse(cls);
            if (owner != null)
            {
                selection.SelectedCourse = owner;
            }
        }
        finally
        {
            syncingSchoolSelection = false;
        }
    }

    void ApplySelectedCourse(DynamicCourse? course)
    {
        var resolved = ResolveCourse(course);
        if (ReferenceEquals(SelectedCourse, resolved))
        {
            return;
        }

        syncingSchoolSelection = true;
        try
        {
            SelectedCourse = resolved;
        }
        finally
        {
            syncingSchoolSelection = false;
        }
    }

    void ApplySelectedClass(DynamicClass? cls)
    {
        if (cls == null)
        {
            return;
        }

        var owner = FindCourse(cls);
        if (owner == null)
        {
            return;
        }

        syncingSchoolSelection = true;
        try
        {
            if (!ReferenceEquals(SelectedCourse, owner))
            {
                SelectedCourse = owner;
            }

            if (!ReferenceEquals(SelectedClass, cls))
            {
                SelectedClass = cls;
            }
        }
        finally
        {
            syncingSchoolSelection = false;
        }
    }

    DynamicCourse? ResolveCourse(DynamicCourse? candidate)
    {
        return candidate != null && Courses.Contains(candidate)
            ? candidate
            : Courses.FirstOrDefault();
    }

    DynamicClass? ResolveClass(DynamicCourse? course)
    {
        if (course == null)
        {
            return null;
        }

        return selection.SelectedClass != null && course.Classes.Contains(selection.SelectedClass)
            ? selection.SelectedClass
            : course.Classes.FirstOrDefault();
    }

    DynamicCourse? FindCourse(DynamicClass cls)
    {
        return Courses.FirstOrDefault(course => course.Classes.Contains(cls));
    }

    async Task ExecuteSave()
    {
        await store.SaveAsync();
    }

    async Task DoReload()
    {
        // Note: Reload functionality would need to be implemented at application level
        // For now, just rebuild the current state
        RebuildScoreRows();
        await Task.CompletedTask;
    }

    void UpdateTerms(DynamicCourse? course)
    {
        Terms.Clear();

        IEnumerable<int> source = course != null && course.Terms.Count > 0
            ? course.Terms
            : new[] { 1, 2, 3 };

        foreach (var term in source.Distinct().OrderBy(x => x))
        {
            Terms.Add(term);
        }

        if (Terms.Count == 0)
        {
            Terms.Add(1);
            Terms.Add(2);
            Terms.Add(3);
        }

        if (!Terms.Contains(SelectedTerm))
        {
            SelectedTerm = Terms.First();
        }
    }

    public void Dispose()
    {
        anchors.Dispose();
        scoreRowsCache.Dispose();
        foreach (var row in ScoreRows)
        {
            row.Dispose();
        }
    }
}

public partial class ScoreRow : ReactiveObject, IDisposable
{
    private readonly SourceCache<DynamicAssessment, string> assessments = new(assessment => assessment.CriterionId);
    private readonly Dictionary<string, ScoreBinding> bindingCache = new();
    private readonly CompositeDisposable anchors = new();
    private readonly Subject<Unit> criteriaChanges = new();
    private readonly IScheduler scheduler;
    private readonly DynamicClass @class;
    private IReadOnlyList<ScopedCriterionNode> criteriaTree = [];

    public ScoreRow(DynamicClass cls, DynamicStudent student, IEnumerable<DynamicCriterion> criteria, int term, IScheduler scheduler)
    {
        Student = student;
        Term = term;
        this.scheduler = scheduler;
        @class = cls;

        foreach (var criterion in criteria)
        {
            var assessment = cls.GetOrCreateAssessment(student.Id, criterion.Id);
            assessments.AddOrUpdate(assessment);
        }

        InitializeOAPH();
    }

    /// <summary>Lugar del alumno en la clase.</summary>
    public int Position { get; init; }

    public DynamicStudent Student { get; }

    public int Term { get; }

    public ScoreBinding this[string criterionId]
    {
        get
        {
            if (bindingCache.TryGetValue(criterionId, out var binding))
            {
                return binding;
            }

            var assessment = EnsureAssessment(criterionId);
            var created = new ScoreBinding(assessment, scheduler);
            bindingCache[criterionId] = created;
            return created;
        }
    }

    internal decimal? GetScore(string criterionId)
    {
        var optional = assessments.Lookup(criterionId);
        if (optional.HasValue)
        {
            return optional.Value.Score;
        }

        var existing = @class.Assessments.FirstOrDefault(assessment =>
            string.Equals(assessment.StudentId, Student.Id, StringComparison.Ordinal) &&
            string.Equals(assessment.CriterionId, criterionId, StringComparison.Ordinal));

        if (existing != null)
        {
            assessments.AddOrUpdate(existing);
            return existing.Score;
        }

        return null;
    }

    internal void SetScore(string criterionId, decimal? value)
    {
        var assessment = EnsureAssessment(criterionId);
        assessment.Score = value;
    }

    /// <summary>Nota ponderada de lo ya evaluado, o <c>null</c> si el alumno no tiene ninguna nota.</summary>
    [ObservableAsProperty(PropertyName = nameof(Total))]
    private IObservable<decimal?> TotalObservable()
    {
        return ScoreChanges()
            .Select(_ => CriterionScoreAggregator.Compute(criteriaTree, this))
            .ObserveOn(scheduler);
    }

    /// <summary>Aviso de cuántas notas faltan por poner, o <c>null</c> si están todas.</summary>
    [ObservableAsProperty(PropertyName = nameof(PendingText))]
    private IObservable<string?> PendingTextObservable()
    {
        return ScoreChanges()
            .Select(_ => DescribePending())
            .ObserveOn(scheduler);
    }

    IObservable<Unit> ScoreChanges()
    {
        return Observable.Merge(
                assessments.Connect()
                    .AutoRefresh(a => a.Score)
                    .Select(_ => Unit.Default),
                criteriaChanges)
            .StartWith(Unit.Default);
    }

    string? DescribePending()
    {
        var pending = criteriaTree
            .SelectMany(node => node.SelfAndDescendants())
            .Count(node => node.IsLeaf && !GetScore(node.Id).HasValue);

        return pending switch
        {
            0 => null,
            1 => "Falta 1 nota por poner",
            _ => $"Faltan {pending} notas por poner"
        };
    }

    public void SetCriteria(IReadOnlyList<ScopedCriterionNode> tree)
    {
        criteriaTree = tree;
        criteriaChanges.OnNext(Unit.Default);
    }

    DynamicAssessment EnsureAssessment(string criterionId)
    {
        var optional = assessments.Lookup(criterionId);
        if (optional.HasValue)
        {
            return optional.Value;
        }

        var assessment = @class.GetOrCreateAssessment(Student.Id, criterionId);
        assessments.AddOrUpdate(assessment);
        return assessment;
    }

    public void Dispose()
    {
        anchors.Dispose();
        assessments.Dispose();
        criteriaChanges.Dispose();
    }
}

public class ScoreBinding : ReactiveObject
{
    public const decimal MinScore = 0m;
    public const decimal MaxScore = 10m;

    private readonly DynamicAssessment assessment;
    private readonly ObservableAsPropertyHelper<decimal?> value;
    private string text;
    private string? error;
    private bool isApplyingText;

    public ScoreBinding(DynamicAssessment assessment, IScheduler scheduler)
    {
        this.assessment = assessment;
        text = ToText(assessment.Score);

        var scores = assessment
            .WhenAnyValue(a => a.Score)
            .StartWith(assessment.Score)
            .ObserveOn(scheduler);

        value = scores.ToProperty(this, binding => binding.Value);

        assessment
            .WhenAnyValue(a => a.Score)
            .Where(_ => !isApplyingText)
            .Subscribe(ShowScore);
    }

    public decimal? Value
    {
        get => value.Value;
        set => assessment.Score = value;
    }

    /// <summary>
    /// Nota tal como se escribe. Solo llega al alumno si es válida; si no, conserva la última nota
    /// válida y <see cref="Error"/> explica el motivo.
    /// </summary>
    public string Text
    {
        get => text;
        set
        {
            var newText = value ?? string.Empty;
            if (newText == text)
            {
                return;
            }

            this.RaiseAndSetIfChanged(ref text, newText);
            ApplyText();
        }
    }

    public string? Error
    {
        get => error;
        private set
        {
            this.RaiseAndSetIfChanged(ref error, value);
            this.RaisePropertyChanged(nameof(HasError));
        }
    }

    public bool HasError => Error != null;

    void ApplyText()
    {
        if (!TryParse(Text, out var score))
        {
            var kept = assessment.Score.HasValue ? $" Se mantiene un {ToText(assessment.Score)}." : string.Empty;
            Error = $"Escribe una nota entre {MinScore} y {MaxScore}.{kept}";
            return;
        }

        isApplyingText = true;
        try
        {
            assessment.Score = score;
        }
        finally
        {
            isApplyingText = false;
        }

        Error = null;
    }

    void ShowScore(decimal? score)
    {
        this.RaiseAndSetIfChanged(ref text, ToText(score), nameof(Text));
        Error = null;
    }

    static bool TryParse(string text, out decimal? score)
    {
        score = null;
        if (string.IsNullOrWhiteSpace(text))
        {
            return true;
        }

        // La coma y el punto valen siempre como separador decimal; no se admiten separadores de miles.
        var normalized = text.Replace(',', '.');
        if (!decimal.TryParse(normalized, NumberStyles.Number & ~NumberStyles.AllowThousands, CultureInfo.InvariantCulture, out var parsed)
            || parsed is < MinScore or > MaxScore)
        {
            return false;
        }

        score = parsed;
        return true;
    }

    static string ToText(decimal? score) => score?.ToString(CultureInfo.CurrentCulture) ?? string.Empty;
}
