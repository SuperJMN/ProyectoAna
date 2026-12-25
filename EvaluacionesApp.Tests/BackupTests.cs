using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reactive.Linq;
using System.Reactive.Threading.Tasks;
using System.Text;
using System.Threading.Tasks;
using CSharpFunctionalExtensions;
using EvaluacionesApp.Desktop.Dynamic;
using EvaluacionesApp.Desktop.Features.DataBackup;
using EvaluacionesApp.Desktop.Features.Classes;
using EvaluacionesApp.Desktop.Features.Courses;
using EvaluacionesApp.Desktop.Features.Criteria;
using EvaluacionesApp.Desktop.Features.Grades;
using EvaluacionesApp.Desktop.Features.Students;
using EvaluacionesApp.Desktop.Persistence;
using EvaluacionesApp.Desktop.Services;
using EvaluacionesApp.Desktop.ViewModels;
using EvaluacionesApp.Tests.Support;
using Microsoft.Reactive.Testing;
using Zafiro.UI;

namespace EvaluacionesApp.Tests;

public sealed class BackupTests : IDisposable
{
    private readonly string directory = Path.Combine(Path.GetTempPath(), "evaluaciones-tests", Guid.NewGuid().ToString("N"));
    private readonly PersistenceService persistence;
    private readonly FakePicker picker = new();
    private readonly RecordingNotifications notifications = new();

    public BackupTests()
    {
        persistence = new PersistenceService(Path.Combine(directory, "persistencia.json"));
    }

    [Fact]
    public async Task Saved_backup_can_be_loaded_in_an_empty_installation()
    {
        using (var original = CreateStore(School("1 ESO", 7.5m)))
        using (var viewModel = CreateViewModel(original))
        {
            await viewModel.SaveBackup.Execute();
        }

        Assert.EndsWith(".json", picker.SuggestedName);
        picker.ToOpen = picker.Saved;

        using var store = CreateStore(new Root());
        using var restored = CreateViewModel(store);
        await restored.LoadBackup.Execute();

        var course = Assert.Single(store.Root.Courses);
        Assert.Equal("1 ESO", course.Name);
        Assert.Equal("Examen", Assert.Single(course.Criteria).Name);
        var cls = Assert.Single(course.Classes);
        Assert.Equal("Ana", Assert.Single(cls.Students).FirstName);
        Assert.Equal(7.5m, Assert.Single(cls.Assessments).Score);
        Assert.Equal("1 ESO", Assert.Single((await persistence.Load()).Courses).Name);
    }

    [Fact]
    public async Task Loading_a_backup_replaces_the_data_and_keeps_the_previous_ones_aside()
    {
        picker.ToOpen = PersistenceService.CreateBackup(School("De la copia", 9m));
        using var store = CreateStore(School("Actual", 4m));
        using var viewModel = CreateViewModel(store);

        await viewModel.LoadBackup.Execute();

        Assert.Equal("De la copia", Assert.Single(store.Root.Courses).Name);
        var previous = Assert.Single(Directory.GetFiles(directory, "*antes-de-restaurar*"));
        Assert.Equal("Actual", Assert.Single(PersistenceService.ReadBackup(await File.ReadAllBytesAsync(previous)).Courses).Name);
        Assert.Contains(notifications.Messages, message => message.Contains(previous));
    }

    [Fact]
    public async Task Rejecting_the_confirmation_changes_nothing()
    {
        picker.ToOpen = PersistenceService.CreateBackup(School("De la copia", 9m));
        using var store = CreateStore(School("Actual", 4m));
        using var viewModel = CreateViewModel(store, confirm: false);

        await viewModel.LoadBackup.Execute();

        Assert.Equal("Actual", Assert.Single(store.Root.Courses).Name);
    }

    [Theory]
    [InlineData("no es json")]
    [InlineData("{}")]
    [InlineData("[]")]
    [InlineData("{\"otra\":1}")]
    [InlineData("{\"courses\":[null]}")]
    public async Task A_file_that_is_not_a_backup_changes_nothing(string content)
    {
        picker.ToOpen = Encoding.UTF8.GetBytes(content);
        using var store = CreateStore(School("Actual", 4m));
        using var viewModel = CreateViewModel(store);

        await viewModel.LoadBackup.Execute();

        Assert.Equal("Actual", Assert.Single(store.Root.Courses).Name);
        Assert.Single(notifications.Messages);
    }

    [Fact]
    public async Task Failing_to_write_the_backup_is_reported()
    {
        picker.SaveError = new IOException("Disco lleno");
        using var store = CreateStore(School("Actual", 4m));
        using var viewModel = CreateViewModel(store);

        await Assert.ThrowsAsync<IOException>(() => viewModel.SaveBackup.Execute().ToTask());

        Assert.Contains("Disco lleno", notifications.Messages);
    }

    [Fact]
    public async Task Open_sections_follow_the_restored_data()
    {
        using var store = CreateStore(School("Actual", 4m));
        var scheduler = new TestScheduler();
        var selection = new SchoolSelectionState();
        using var courses = new CoursesViewModel(store, new ConfirmingDialog(), notifications);
        using var classes = new ClassesViewModel(store, new ConfirmingDialog(), notifications);
        using var students = new StudentsViewModel(store, new ConfirmingDialog(), notifications, selection);
        using var criteria = new CriteriaViewModel(store, new ConfirmingDialog(), notifications, scheduler);
        using var grades = new GradesViewModel(store, scheduler, null, selection);
        scheduler.AdvanceBy(TimeSpan.FromSeconds(1).Ticks);

        // Mismos identificadores que los datos actuales, como en una copia propia.
        await new BackupService(store, persistence).Restore(School("De la copia", 9m));
        scheduler.AdvanceBy(TimeSpan.FromSeconds(1).Ticks);

        var restored = Assert.Single(store.Root.Courses);
        Assert.Same(restored, courses.SelectedCourse);
        Assert.Same(restored, classes.SelectedCourse);
        Assert.Same(restored.Classes[0], classes.SelectedClass);
        Assert.Same(restored, students.SelectedCourse);
        Assert.Same(restored.Classes[0], students.SelectedClass);
        Assert.Same(restored, criteria.SelectedCourse);
        Assert.Same(restored.Criteria[0], Assert.Single(criteria.Criteria).Criterion);
        Assert.Same(restored, grades.SelectedCourse);
        Assert.Same(restored.Classes[0], grades.SelectedClass);
        Assert.Equal(9m, Assert.Single(grades.ScoreRows).Total);
    }

    DynamicSchoolStore CreateStore(Root root) => new(new DynamicRoot(root), persistence);

    BackupViewModel CreateViewModel(DynamicSchoolStore store, bool confirm = true) =>
        new(store, new BackupService(store, persistence), picker, new ConfirmingDialog(confirm), notifications);

    static Root School(string courseName, decimal score) => new()
    {
        Courses =
        {
            new Course
            {
                Id = "course",
                Name = courseName,
                Terms = { 1 },
                Criteria = { new Criterion { Id = "exam", Name = "Examen", Weight = 1m, Term = 1 } },
                Classes =
                {
                    new Class
                    {
                        Id = "class",
                        Name = "A",
                        Students = { new Student { Id = "ana", FirstName = "Ana" } },
                        Assessments = { new Assessment { StudentId = "ana", CriterionId = "exam", Score = score } }
                    }
                }
            }
        }
    };

    public void Dispose()
    {
        if (Directory.Exists(directory))
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    sealed class FakePicker : IBackupFilePicker
    {
        public string SuggestedName { get; private set; } = string.Empty;
        public byte[]? Saved { get; private set; }
        public byte[]? ToOpen { get; set; }
        public Exception? SaveError { get; set; }

        public Task<string?> Save(string suggestedName, byte[] content)
        {
            if (SaveError != null)
            {
                return Task.FromException<string?>(SaveError);
            }

            SuggestedName = suggestedName;
            Saved = content;
            return Task.FromResult<string?>(suggestedName);
        }

        public Task<byte[]?> Open() => Task.FromResult(ToOpen);
    }

    sealed class RecordingNotifications : INotificationService
    {
        public List<string> Messages { get; } = [];

        public Task Show(string message, Maybe<string> title)
        {
            Messages.Add(message);
            return Task.CompletedTask;
        }
    }
}
