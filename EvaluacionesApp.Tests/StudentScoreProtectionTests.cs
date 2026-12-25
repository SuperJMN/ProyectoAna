using System.Linq;
using System.Reactive.Linq;
using System.Threading.Tasks;
using EvaluacionesApp.Desktop.Features.Students;
using EvaluacionesApp.Desktop.Persistence;
using EvaluacionesApp.Tests.Support;
using Xunit;

namespace EvaluacionesApp.Tests;

public class StudentScoreProtectionTests
{
    [Fact]
    public async Task Moving_within_a_course_keeps_scores_without_asking()
    {
        using var store = RecordingSchoolStore.FromDomain(CreateRoot());
        var dialog = new ConfirmingDialog();
        using var viewModel = new StudentsViewModel(store, dialog, new NullNotificationService());

        await Move(viewModel, "course-1", "B");

        var source = store.Root.Courses.Single(c => c.Id == "course-1").Classes.Single(c => c.Name == "A");
        var target = store.Root.Courses.Single(c => c.Id == "course-1").Classes.Single(c => c.Name == "B");
        Assert.Equal(0, dialog.ShowCount);
        Assert.Empty(source.Students);
        Assert.Empty(source.Assessments);

        // Ambas alumnas tenían el identificador student-1.
        Assert.Equal(2, target.Students.Count);
        var ana = target.Students.Single(s => s.FirstName == "Ana");
        var berta = target.Students.Single(s => s.FirstName == "Berta");
        Assert.Equal(9m, target.GetOrCreateAssessment(ana.Id, "crit-1").Score);
        Assert.Equal(4m, target.GetOrCreateAssessment(berta.Id, "crit-1").Score);
    }

    [Theory]
    [InlineData(true, 0)]
    [InlineData(false, 1)]
    public async Task Moving_to_another_course_asks_before_losing_scores(bool confirm, int remaining)
    {
        using var store = RecordingSchoolStore.FromDomain(CreateRoot());
        var dialog = new ConfirmingDialog(confirm);
        using var viewModel = new StudentsViewModel(store, dialog, new NullNotificationService());

        await Move(viewModel, "course-2", "C");

        var source = store.Root.Courses.Single(c => c.Id == "course-1").Classes.Single(c => c.Name == "A");
        var target = store.Root.Courses.Single(c => c.Id == "course-2").Classes.Single();
        Assert.Equal(1, dialog.ShowCount);
        Assert.Equal(remaining, source.Students.Count);
        Assert.Equal(1 - remaining, target.Students.Count);
        Assert.Equal(remaining, source.Assessments.Count(a => a.Score.HasValue));
        Assert.DoesNotContain(target.Assessments, a => a.Score.HasValue);
    }

    [Theory]
    [InlineData(true, 0)]
    [InlineData(false, 1)]
    public async Task Deleting_a_student_asks_first(bool confirm, int remaining)
    {
        using var store = RecordingSchoolStore.FromDomain(CreateRoot());
        var dialog = new ConfirmingDialog(confirm);
        using var viewModel = new StudentsViewModel(store, dialog, new NullNotificationService());

        await viewModel.DeleteStudent.Execute();

        var source = store.Root.Courses.Single(c => c.Id == "course-1").Classes.Single(c => c.Name == "A");
        Assert.Equal(1, dialog.ShowCount);
        Assert.Equal(remaining, source.Students.Count);
        Assert.Equal(remaining, source.Assessments.Count(a => a.Score.HasValue));
    }

    static async Task Move(StudentsViewModel viewModel, string courseId, string className)
    {
        var course = viewModel.Courses.Single(c => c.Id == courseId);
        using var target = new ClassMoveTarget(course, course.Classes.Single(c => c.Name == className));
        await viewModel.MoveStudents.Execute(target);
    }

    static Root CreateRoot() => new()
    {
        Courses =
        [
            new Course
            {
                Id = "course-1",
                Name = "1º ESO",
                Criteria = [new Criterion { Id = "crit-1", Name = "Examen", Weight = 1, Term = 1 }],
                Classes =
                [
                    CreateClass("a", "A", "Ana", 9m),
                    CreateClass("b", "B", "Berta", 4m)
                ]
            },
            new Course
            {
                Id = "course-2",
                Name = "2º ESO",
                Classes = [new Class { Id = "c", Name = "C" }]
            }
        ]
    };

    static Class CreateClass(string id, string name, string student, decimal score) => new()
    {
        Id = id,
        Name = name,
        Students = [new Student { Id = "student-1", FirstName = student }],
        Assessments = [new Assessment { StudentId = "student-1", CriterionId = "crit-1", Score = score }]
    };
}
