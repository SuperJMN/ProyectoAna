using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Reactive.Disposables;
using System.Reactive.Disposables.Fluent;
using DynamicData;
using EvaluacionesApp.Desktop.Persistence;
using ReactiveUI;
using ReactiveUI.SourceGenerators;

namespace EvaluacionesApp.Desktop.Dynamic;

public partial class DynamicClass : ReactiveObject, IDisposable
{
    private readonly SourceCache<DynamicStudent, string> studentsCache = new(student => student.Id);
    private readonly SourceCache<DynamicAssessment, AssessmentKey> assessmentsCache = new(assessment => assessment.Key);
    private readonly CompositeDisposable anchors = new();
    private readonly Dictionary<DynamicAssessment, IDisposable> assessmentSubscriptions = new();

    private readonly string id;

    [Reactive]
    private string name;

    public DynamicClass(Class model, DynamicCourse owner)
    {
        ArgumentNullException.ThrowIfNull(owner);
        id = model.Id;
        name = model.Name;

        studentsCache.Connect()
            .SortAndBind(out ReadOnlyObservableCollection<DynamicStudent> students, Comparer<DynamicStudent>.Create((left, right) =>
            {
                var lastNameComparison = string.Compare(left.LastName, right.LastName, StringComparison.CurrentCultureIgnoreCase);
                if (lastNameComparison != 0)
                {
                    return lastNameComparison;
                }

                return string.Compare(left.FirstName, right.FirstName, StringComparison.CurrentCultureIgnoreCase);
            }))
            .Subscribe()
            .DisposeWith(anchors);
        Students = students;

        assessmentsCache.Connect()
            .Bind(out ReadOnlyObservableCollection<DynamicAssessment> assessments)
            .Subscribe()
            .DisposeWith(anchors);
        Assessments = assessments;

        studentsCache.Connect()
            .Subscribe(_ => this.RaisePropertyChanged(nameof(StudentCount)))
            .DisposeWith(anchors);

        foreach (var s in model.Students)
        {
            var student = new DynamicStudent(s);
            studentsCache.AddOrUpdate(student);
        }

        foreach (var a in model.Assessments)
        {
            var assessment = new DynamicAssessment(a.StudentId ?? string.Empty, a.CriterionId ?? string.Empty, a.Score);
            RegisterAssessment(assessment);
            assessmentsCache.AddOrUpdate(assessment);
        }
    }

    public string Id => id;

    public ReadOnlyObservableCollection<DynamicStudent> Students { get; }

    public ReadOnlyObservableCollection<DynamicAssessment> Assessments { get; }

    public IObservable<IChangeSet<DynamicStudent, string>> StudentsChanges => studentsCache.Connect();

    public IObservable<IChangeSet<DynamicAssessment, AssessmentKey>> AssessmentsChanges => assessmentsCache.Connect();

    public int StudentCount => Students.Count;

    public DynamicStudent AddStudent(Student model)
    {
        var student = new DynamicStudent(model);
        studentsCache.AddOrUpdate(student);
        return student;
    }

    public void AddStudents(IEnumerable<Student> models)
    {
        studentsCache.AddOrUpdate(models.Select(model => new DynamicStudent(model)).ToList());
    }

    public void RemoveStudent(DynamicStudent student)
    {
        studentsCache.RemoveKey(student.Id);
        // Remove assessments referencing this student
        var toRemove = Assessments.Where(a => a.StudentId == student.Id).ToList();
        foreach (var assessment in toRemove)
        {
            RemoveAssessment(assessment);
        }
    }

    /// <summary>
    /// Pasa un alumno a otra clase. Si allí ya hay alguien con su identificador, recibe uno nuevo
    /// para no reemplazar a ese alumno ni mezclar las notas de ambos.
    /// </summary>
    public DynamicStudent MoveStudentTo(DynamicClass target, DynamicStudent student, bool keepScores)
    {
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(student);

        var scores = keepScores
            ? Assessments
                .Where(assessment => assessment.StudentId == student.Id && assessment.Score.HasValue)
                .Select(assessment => (assessment.CriterionId, assessment.Score))
                .ToList()
            : [];

        var model = student.ToDomain();
        if (target.studentsCache.Lookup(model.Id).HasValue)
        {
            model.Id = Guid.NewGuid().ToString();
        }

        RemoveStudent(student);
        var moved = target.AddStudent(model);
        foreach (var (criterionId, score) in scores)
        {
            target.GetOrCreateAssessment(moved.Id, criterionId).Score = score;
        }

        return moved;
    }

    public DynamicAssessment GetOrCreateAssessment(string studentId, string criterionId)
    {
        var key = new AssessmentKey(studentId, criterionId);
        if (assessmentsCache.Lookup(key).HasValue)
        {
            return assessmentsCache.Lookup(key).Value;
        }

        var assessment = new DynamicAssessment(studentId, criterionId, null);
        RegisterAssessment(assessment);
        assessmentsCache.AddOrUpdate(assessment);
        return assessment;
    }

    public void RemoveAssessment(DynamicAssessment assessment)
    {
        if (assessmentSubscriptions.Remove(assessment, out var disposable))
        {
            disposable.Dispose();
        }
        assessmentsCache.RemoveKey(assessment.Key);
    }

    public Class ToDomain()
    {
        return new Class
        {
            Id = Id,
            Name = Name,
            Students = Students.Select(s => s.ToDomain()).ToList(),
            Assessments = Assessments.Select(a => a.ToDomain()).ToList()
        };
    }

    private void RegisterAssessment(DynamicAssessment assessment)
    {
        void Handler(DynamicAssessment sender, AssessmentKey previousKey)
        {
            assessmentsCache.Edit(cache =>
            {
                cache.RemoveKey(previousKey);
                cache.AddOrUpdate(sender);
            });
        }

        assessment.KeyChanged += Handler;
        assessmentSubscriptions[assessment] = Disposable.Create(() => assessment.KeyChanged -= Handler);
    }

    public void Dispose()
    {
        foreach (var subscription in assessmentSubscriptions.Values)
        {
            subscription.Dispose();
        }
        assessmentSubscriptions.Clear();

        anchors.Dispose();
    }
}
