using System;
using System.IO;
using System.Linq;
using System.Reactive.Concurrency;
using System.Reactive.Linq;
using System.Threading.Tasks;
using EvaluacionesApp.Desktop.Features.Classes;
using EvaluacionesApp.Desktop.Features.Courses;
using EvaluacionesApp.Desktop.Features.Criteria;
using EvaluacionesApp.Desktop.Features.Grades;
using EvaluacionesApp.Desktop.Features.Students;
using EvaluacionesApp.Desktop.Persistence;
using EvaluacionesApp.Desktop.Services;
using EvaluacionesApp.Desktop.ViewModels;
using EvaluacionesApp.Tests.Support;
using Xunit;

namespace EvaluacionesApp.Tests;

public class DeletionTests
{
    [Fact]
    public async Task Deleting_a_course_moves_every_section_to_an_existing_one()
    {
        using var store = RecordingSchoolStore.FromDomain(CreateRoot());
        var dialog = new ConfirmingDialog();
        var selection = new SchoolSelectionState();
        var notifications = new NullNotificationService();
        using var courses = new CoursesViewModel(store, dialog, notifications);
        using var classes = new ClassesViewModel(store, dialog, notifications);
        using var students = new StudentsViewModel(store, dialog, notifications, selection);
        using var criteria = new CriteriaViewModel(store, dialog, notifications, ImmediateScheduler.Instance, TimeSpan.Zero, TimeSpan.Zero);
        using var grades = new GradesViewModel(store, ImmediateScheduler.Instance, TimeSpan.Zero, selection);
        courses.SelectedCourse = store.Root.Courses[0];

        await courses.DeleteCourse.Execute();

        var remaining = Assert.Single(store.Root.Courses);
        Assert.Equal("Segundo", remaining.Name);
        Assert.Equal(1, dialog.ShowCount);
        // El guardado automático de Alumnos (300 ms) puede sumar otro si la máquina va lenta.
        Assert.True(store.SaveCount >= 1);
        Assert.Same(remaining, courses.SelectedCourse);
        Assert.Same(remaining, classes.SelectedCourse);
        Assert.Same(remaining, students.SelectedCourse);
        Assert.Same(remaining.Classes[0], students.SelectedClass);
        Assert.Same(remaining, criteria.SelectedCourse);
        Assert.Same(remaining, grades.SelectedCourse);
        Assert.Same(remaining.Classes[0], grades.SelectedClass);
    }

    [Fact]
    public async Task Deleting_a_class_moves_every_section_to_an_existing_one()
    {
        using var store = RecordingSchoolStore.FromDomain(CreateRoot());
        var dialog = new ConfirmingDialog();
        var selection = new SchoolSelectionState();
        var notifications = new NullNotificationService();
        using var classes = new ClassesViewModel(store, dialog, notifications);
        using var students = new StudentsViewModel(store, dialog, notifications, selection);
        using var grades = new GradesViewModel(store, ImmediateScheduler.Instance, TimeSpan.Zero, selection);

        await classes.DeleteClass.Execute();

        var remaining = Assert.Single(store.Root.Courses[0].Classes);
        Assert.Equal("B", remaining.Name);
        Assert.Same(remaining, classes.SelectedClass);
        Assert.Same(remaining, students.SelectedClass);
        Assert.Same(remaining, grades.SelectedClass);
    }

    [Fact]
    public async Task Cancelling_keeps_courses_and_classes()
    {
        using var store = RecordingSchoolStore.FromDomain(CreateRoot());
        var dialog = new ConfirmingDialog(false);
        using var courses = new CoursesViewModel(store, dialog, new NullNotificationService());
        using var classes = new ClassesViewModel(store, dialog, new NullNotificationService());

        await courses.DeleteCourse.Execute();
        await classes.DeleteClass.Execute();

        Assert.Equal(2, dialog.ShowCount);
        Assert.Equal(0, store.SaveCount);
        Assert.Equal(2, store.Root.Courses.Count);
        Assert.Equal(2, store.Root.Courses[0].Classes.Count);
    }

    [Fact]
    public void Messages_describe_what_is_lost()
    {
        using var store = RecordingSchoolStore.FromDomain(CreateRoot());

        Assert.Equal(
            "Se eliminará el curso «Primero», con 2 clases, 1 alumno, 1 criterio de evaluación y 1 nota. Esta acción no se puede deshacer.",
            DeletionMessages.ForCourse(store.Root.Courses[0]));
        Assert.Equal(
            "Se eliminará la clase «B». Esta acción no se puede deshacer.",
            DeletionMessages.ForClass(store.Root.Courses[0].Classes[1]));
    }

    [Fact]
    public async Task A_course_without_classes_keeps_its_criteria_after_reloading()
    {
        var path = Path.Combine(Path.GetTempPath(), $"evaluaciones-tests-{Guid.NewGuid():N}.json");
        try
        {
            var root = CreateRoot();
            root.Courses[0].Classes.Clear();
            await new PersistenceService(path).Save(root);

            var course = (await new PersistenceService(path).Load()).Courses[0];

            Assert.Empty(course.Classes);
            Assert.Equal("Examen", Assert.Single(course.Criteria).Name);
        }
        finally
        {
            File.Delete(path);
        }
    }

    static Root CreateRoot() => new()
    {
        Courses =
        [
            new Course
            {
                Id = "course-1",
                Name = "Primero",
                Terms = [1],
                Criteria = [new Criterion { Id = "crit-1", Name = "Examen", Weight = 1, Term = 1 }],
                Classes =
                [
                    new Class
                    {
                        Id = "a",
                        Name = "A",
                        Students = [new Student { Id = "student-1", FirstName = "Ana" }],
                        Assessments = [new Assessment { StudentId = "student-1", CriterionId = "crit-1", Score = 9m }]
                    },
                    new Class { Id = "b", Name = "B" }
                ]
            },
            new Course
            {
                Id = "course-2",
                Name = "Segundo",
                Terms = [1],
                Classes = [new Class { Id = "c", Name = "C" }]
            }
        ]
    };
}
