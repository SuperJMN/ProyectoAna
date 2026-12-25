using System.Linq;
using System.Reactive.Linq;
using System.Threading.Tasks;
using EvaluacionesApp.Desktop.Features.Classes;
using EvaluacionesApp.Desktop.Features.Courses;
using EvaluacionesApp.Desktop.Features.Students;
using EvaluacionesApp.Desktop.Persistence;
using EvaluacionesApp.Tests.Support;
using Xunit;

namespace EvaluacionesApp.Tests;

public class UniqueIdentifierTests
{
    [Fact]
    public async Task Adding_a_student_after_deleting_another_keeps_everyone_and_their_scores()
    {
        using var store = RecordingSchoolStore.FromDomain(CreateRoot());
        using var viewModel = new StudentsViewModel(store, new ConfirmingDialog(), new NullNotificationService());
        var cls = viewModel.SelectedClass!;
        viewModel.SelectedStudent = cls.Students.Single(s => s.FirstName == "Ana");

        await viewModel.DeleteStudent.Execute();
        await viewModel.AddStudent.Execute();

        Assert.Equal(3, cls.Students.Count);
        var marta = cls.Students.Single(s => s.FirstName == "Marta");
        Assert.Equal("student-3", marta.Id);
        Assert.Equal(9m, cls.GetOrCreateAssessment(marta.Id, "crit-1").Score);
        Assert.DoesNotContain(cls.Assessments, a => a.StudentId == viewModel.SelectedStudent!.Id);
    }

    [Fact]
    public async Task Adding_a_class_after_deleting_another_keeps_the_existing_ones()
    {
        using var store = RecordingSchoolStore.FromDomain(CreateRoot());
        using var viewModel = new ClassesViewModel(store, new ConfirmingDialog(), new NullNotificationService());
        var course = viewModel.SelectedCourse!;
        course.RemoveClass(course.Classes.Single(c => c.Name == "A"));

        await viewModel.AddClass.Execute();

        Assert.Equal(2, course.Classes.Count);
        Assert.Equal("Bruno", course.Classes.Single(c => c.Name == "B").Students.Single().FirstName);
    }

    [Fact]
    public async Task Adding_a_course_after_deleting_another_keeps_the_existing_ones()
    {
        using var store = RecordingSchoolStore.FromDomain(CreateRoot());
        using var viewModel = new CoursesViewModel(store, new ConfirmingDialog(), new NullNotificationService());
        store.Root.RemoveCourse(store.Root.Courses.Single(c => c.Name == "Primero"));

        await viewModel.AddCourse.Execute();

        Assert.Equal(2, store.Root.Courses.Count);
        Assert.Single(store.Root.Courses.Single(c => c.Name == "Segundo").Classes);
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
                        Id = "course-1-class-1",
                        Name = "A",
                        Students =
                        [
                            new Student { Id = "student-1", FirstName = "Ana" },
                            new Student { Id = "student-2", FirstName = "Luis" },
                            new Student { Id = "student-3", FirstName = "Marta" }
                        ],
                        Assessments = [new Assessment { StudentId = "student-3", CriterionId = "crit-1", Score = 9m }]
                    },
                    new Class
                    {
                        Id = "course-1-class-2",
                        Name = "B",
                        Students = [new Student { Id = "student-1", FirstName = "Bruno" }]
                    }
                ]
            },
            new Course
            {
                Id = "course-2",
                Name = "Segundo",
                Terms = [1],
                Classes = [new Class { Id = "course-2-class-1", Name = "A" }]
            }
        ]
    };
}
