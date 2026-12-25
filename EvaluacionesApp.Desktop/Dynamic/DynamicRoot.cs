using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Reactive.Disposables;
using System.Reactive.Disposables.Fluent;
using DynamicData;
using EvaluacionesApp.Desktop.Persistence;
using ReactiveUI;
using ReactiveUI.SourceGenerators;

namespace EvaluacionesApp.Desktop.Dynamic;

public partial class DynamicRoot : ReactiveObject, IDisposable
{
    private readonly SourceCache<DynamicCourse, string> coursesCache = new(course => course.Id);
    private readonly CompositeDisposable anchors = new();

    [Reactive]
    private string version;

    public DynamicRoot(Root root)
    {
        version = root.Version;

        coursesCache.Connect()
            .Bind(out ReadOnlyObservableCollection<DynamicCourse> courses)
            .Subscribe()
            .DisposeWith(anchors);
        Courses = courses;

        foreach (var course in root.Courses)
        {
            var dynamicCourse = new DynamicCourse(course, this);
            coursesCache.AddOrUpdate(dynamicCourse);
        }
    }

    public ReadOnlyObservableCollection<DynamicCourse> Courses { get; }

    public IObservable<IChangeSet<DynamicCourse, string>> CoursesChanges => coursesCache.Connect();

    public DynamicCourse AddCourse(Course model)
    {
        var course = new DynamicCourse(model, this);
        coursesCache.AddOrUpdate(course);
        return course;
    }

    public void RemoveCourse(DynamicCourse course)
    {
        coursesCache.RemoveKey(course.Id);
        course.Dispose();
    }

    /// <summary>Sustituye todo el contenido, manteniendo esta instancia para las vistas que la observan.</summary>
    public void ReplaceWith(Root model)
    {
        foreach (var course in Courses.ToList())
        {
            RemoveCourse(course);
        }

        Version = model.Version;
        foreach (var course in model.Courses)
        {
            AddCourse(course);
        }
    }

    public Root ToDomain()
    {
        return new Root
        {
            Version = Version,
            Courses = Courses.Select(c => c.ToDomain()).ToList()
        };
    }

    public void Dispose()
    {
        foreach (var course in Courses.ToList())
        {
            course.Dispose();
        }

        anchors.Dispose();
    }
}
