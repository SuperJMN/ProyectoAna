using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reactive.Concurrency;
using System.Reactive.Linq;
using System.Threading;
using System.Threading.Tasks;
using EvaluacionesApp.Desktop.Dynamic;
using EvaluacionesApp.Desktop.Features.Criteria;
using EvaluacionesApp.Desktop.Features.Students;
using EvaluacionesApp.Desktop.Persistence;
using EvaluacionesApp.Tests.Support;
using EvaluacionesApp.Desktop.Features.Grades.Converters;
using EvaluacionesApp.Desktop.ViewModels;
using EvaluacionesApp.Desktop.Features.Grades;
using Microsoft.Reactive.Testing;
using Reactive.Bindings;
using Zafiro.UI.Navigation.Sections;
using Zafiro.UI.Shell;

namespace EvaluacionesApp.Tests;

public class GradesViewModelTests
{
    [Fact]
    public async Task Initialization_populates_courses_classes_and_rows()
    {
        var scheduler = new TestScheduler();
        using var store = RecordingSchoolStore.FromDomain(CreateRoot());
        using var viewModel = new GradesViewModel(store, scheduler, TimeSpan.Zero);

        await viewModel.Initialization;
        Pump(scheduler);

        Assert.Equal(2, viewModel.Courses.Count);
        Assert.Equal("course-1", viewModel.SelectedCourse?.Id);
        Assert.Equal("class-1a", viewModel.SelectedClass?.Id);
        Assert.Equal(3, viewModel.LeafCriteria.Count);
        Assert.Equal(2, viewModel.ScoreRows.Count);
    }

    [Fact]
    public async Task Scores_are_saved_within_a_second_without_further_action()
    {
        var scheduler = new TestScheduler();
        using var store = RecordingSchoolStore.FromDomain(CreateRoot());
        using var viewModel = new GradesViewModel(store, scheduler);
        await viewModel.Initialization;
        scheduler.AdvanceBy(TimeSpan.FromSeconds(1).Ticks);
        var saves = store.SaveCount;

        viewModel.ScoreRows[0][viewModel.LeafCriteria[0].Id].Text = "3";
        scheduler.AdvanceBy(TimeSpan.FromSeconds(1).Ticks);

        Assert.True(store.SaveCount > saves);
    }

    [Fact]
    public async Task Score_entered_while_another_save_is_running_is_saved_afterwards()
    {
        var scheduler = new TestScheduler();
        using var store = new SlowSchoolStore(new DynamicRoot(CreateRoot()));
        using var viewModel = new GradesViewModel(store, scheduler);
        await viewModel.Initialization;
        scheduler.AdvanceBy(TimeSpan.FromSeconds(1).Ticks);
        var binding = viewModel.ScoreRows[0][viewModel.LeafCriteria[0].Id];

        binding.Text = "3";
        scheduler.AdvanceBy(TimeSpan.FromSeconds(1).Ticks);
        binding.Text = "4";
        scheduler.AdvanceBy(TimeSpan.FromSeconds(1).Ticks);
        Assert.Equal(1, store.SaveCount);

        store.FinishFirstSave();
        for (var i = 0; i < 100 && store.SaveCount < 2; i++)
        {
            scheduler.AdvanceBy(TimeSpan.FromSeconds(1).Ticks);
            await Task.Delay(20);
        }

        Assert.Equal(2, store.SaveCount);
    }

    sealed class SlowSchoolStore(DynamicRoot root) : IDynamicSchoolStore
    {
        private readonly TaskCompletionSource firstSave = new();

        public DynamicRoot Root { get; } = root;

        public int SaveCount { get; private set; }

        public void FinishFirstSave() => firstSave.SetResult();

        public Task SaveAsync(CancellationToken cancellationToken = default) => ++SaveCount == 1 ? firstSave.Task : Task.CompletedTask;

        public void Dispose() => Root.Dispose();
    }

    [Fact]
    public async Task Changing_course_updates_selected_class()
    {
        var scheduler = new TestScheduler();
        using var store = RecordingSchoolStore.FromDomain(CreateRoot());
        using var viewModel = new GradesViewModel(store, scheduler, TimeSpan.Zero);

        await viewModel.Initialization;
        Pump(scheduler);

        viewModel.SelectedCourse = viewModel.Courses.Last();
        Pump(scheduler);

        Assert.Equal(viewModel.SelectedCourse?.Classes.First(), viewModel.SelectedClass);
    }

    [Fact]
    public async Task Adding_criterion_from_criteria_view_updates_grades_reactively()
    {
        var scheduler = new TestScheduler();
        using var store = RecordingSchoolStore.FromDomain(CreateRoot());
        using var gradesViewModel = new GradesViewModel(store, scheduler, TimeSpan.Zero);
        using var criteriaViewModel = new CriteriaViewModel(
            store,
            new ConfirmingDialog(),
            new NullNotificationService(),
            scheduler,
            TimeSpan.Zero,
            TimeSpan.Zero);

        await gradesViewModel.Initialization;
        Pump(scheduler);

        var initialLeafCount = gradesViewModel.LeafCriteria.Count;

        await criteriaViewModel.AddRootCriterion.Execute();
        Pump(scheduler);

        var newCriterion = criteriaViewModel.SelectedCourse!.Criteria.Last();
        Assert.Equal(initialLeafCount + 1, gradesViewModel.LeafCriteria.Count);
        Assert.Contains(gradesViewModel.LeafCriteria, criterion => criterion.Id == newCriterion.Id);
    }

    [Fact]
    public async Task Adding_student_rebuilds_rows()
    {
        var scheduler = new TestScheduler();
        using var store = RecordingSchoolStore.FromDomain(CreateRoot());
        using var viewModel = new GradesViewModel(store, scheduler, TimeSpan.Zero);

        await viewModel.Initialization;
        Pump(scheduler);

        var cls = viewModel.SelectedClass!;
        var newStudentId = Guid.NewGuid().ToString();
        cls.AddStudent(new Student { Id = newStudentId, FirstName = "Student", LastName = "3" });

        scheduler.AdvanceBy(TimeSpan.FromMilliseconds(250).Ticks);
        Pump(scheduler);

        Assert.Contains(viewModel.ScoreRows, row => row.Student.Id == newStudentId);
    }

    [Fact]
    public async Task Adding_student_from_students_section_updates_grades_selected_class_rows()
    {
        var scheduler = new TestScheduler();
        using var store = RecordingSchoolStore.FromDomain(CreateRootWithTwoClasses());
        var selection = new SchoolSelectionState();
        using var gradesViewModel = new GradesViewModel(store, scheduler, TimeSpan.Zero, selection);
        using var studentsViewModel = new StudentsViewModel(store, new ConfirmingDialog(), new NullNotificationService(), selection);

        await gradesViewModel.Initialization;
        Pump(scheduler);

        studentsViewModel.SelectedClass = studentsViewModel.SelectedCourse!.Classes.Last();
        var targetClass = studentsViewModel.SelectedClass!;

        await studentsViewModel.AddStudent.Execute();
        var addedStudent = studentsViewModel.SelectedStudent!;

        scheduler.AdvanceBy(TimeSpan.FromMilliseconds(250).Ticks);
        Pump(scheduler);

        Assert.Same(targetClass, gradesViewModel.SelectedClass);
        Assert.Contains(gradesViewModel.ScoreRows, row => row.Student.Id == addedStudent.Id);
    }

    [Fact]
    public async Task ScoreDetailsScopeKey_tracks_selected_class_and_term()
    {
        var scheduler = new TestScheduler();
        using var store = RecordingSchoolStore.FromDomain(CreateRootWithTwoClasses());
        using var viewModel = new GradesViewModel(store, scheduler, TimeSpan.Zero);

        await viewModel.Initialization;
        Pump(scheduler);

        Assert.Equal("class-1a:1", viewModel.ScoreDetailsScopeKey);

        viewModel.SelectedClass = viewModel.SelectedCourse!.Classes.Last();
        Pump(scheduler);

        Assert.Equal("class-1b:1", viewModel.ScoreDetailsScopeKey);

        viewModel.SelectedTerm = 2;
        Pump(scheduler);

        Assert.Equal("class-1b:2", viewModel.ScoreDetailsScopeKey);
    }

    [Fact]
    public async Task ScoreDetailsScopeKey_raises_change_when_class_or_term_changes()
    {
        var scheduler = new TestScheduler();
        using var store = RecordingSchoolStore.FromDomain(CreateRootWithTwoClasses());
        using var viewModel = new GradesViewModel(store, scheduler, TimeSpan.Zero);
        var changed = new List<string>();
        viewModel.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName is not null)
            {
                changed.Add(args.PropertyName);
            }
        };

        await viewModel.Initialization;
        Pump(scheduler);

        changed.Clear();

        viewModel.SelectedClass = viewModel.SelectedCourse!.Classes.Last();
        Pump(scheduler);

        Assert.Contains(nameof(GradesViewModel.ScoreDetailsScopeKey), changed);

        changed.Clear();
        viewModel.SelectedTerm = 2;
        Pump(scheduler);

        Assert.Contains(nameof(GradesViewModel.ScoreDetailsScopeKey), changed);
    }

    [Fact]
    public async Task Empty_state_explains_when_students_and_criteria_are_missing()
    {
        var scheduler = new TestScheduler();
        using var store = RecordingSchoolStore.FromDomain(CreateRootWithoutStudentsAndCriteria());
        using var viewModel = new GradesViewModel(store, scheduler, TimeSpan.Zero);

        await viewModel.Initialization;
        Pump(scheduler);

        Assert.True(viewModel.HasGradesEmptyState);
        Assert.False(viewModel.HasGradeBookContent);
        Assert.False(viewModel.HasStudentsForSelectedClass);
        Assert.False(viewModel.HasCriteriaForSelectedTerm);
        Assert.Equal("Faltan alumnos y criterios", viewModel.GradesEmptyStateTitle);
        Assert.True(viewModel.ShowOpenStudentsAction);
        Assert.True(viewModel.ShowOpenCriteriaAction);
    }

    [Fact]
    public async Task Empty_state_explains_when_students_are_missing()
    {
        var scheduler = new TestScheduler();
        using var store = RecordingSchoolStore.FromDomain(CreateRootWithoutStudents());
        using var viewModel = new GradesViewModel(store, scheduler, TimeSpan.Zero);

        await viewModel.Initialization;
        Pump(scheduler);

        Assert.True(viewModel.HasGradesEmptyState);
        Assert.False(viewModel.HasGradeBookContent);
        Assert.False(viewModel.HasStudentsForSelectedClass);
        Assert.True(viewModel.HasCriteriaForSelectedTerm);
        Assert.Equal("La clase no tiene alumnos", viewModel.GradesEmptyStateTitle);
        Assert.True(viewModel.ShowOpenStudentsAction);
        Assert.False(viewModel.ShowOpenCriteriaAction);
    }

    [Fact]
    public async Task Empty_state_explains_when_criteria_are_missing()
    {
        var scheduler = new TestScheduler();
        using var store = RecordingSchoolStore.FromDomain(CreateRootWithoutCriteria());
        using var viewModel = new GradesViewModel(store, scheduler, TimeSpan.Zero);

        await viewModel.Initialization;
        Pump(scheduler);

        Assert.True(viewModel.HasGradesEmptyState);
        Assert.False(viewModel.HasGradeBookContent);
        Assert.True(viewModel.HasStudentsForSelectedClass);
        Assert.False(viewModel.HasCriteriaForSelectedTerm);
        Assert.Equal("Sin criterios para este trimestre", viewModel.GradesEmptyStateTitle);
        Assert.False(viewModel.ShowOpenStudentsAction);
        Assert.True(viewModel.ShowOpenCriteriaAction);
    }

    [Fact]
    public async Task Empty_state_exposes_navigation_action_when_courses_are_missing()
    {
        var scheduler = new TestScheduler();
        var shell = new RecordingShell();
        using var store = RecordingSchoolStore.FromDomain(new Root());
        using var viewModel = new GradesViewModel(store, scheduler, TimeSpan.Zero, shell: shell);

        await viewModel.Initialization;
        Pump(scheduler);

        Assert.True(viewModel.HasGradesEmptyState);
        Assert.Equal("Sin cursos disponibles", viewModel.GradesEmptyStateTitle);
        Assert.True(viewModel.ShowOpenCoursesAction);
        Assert.False(viewModel.ShowOpenClassesAction);
        Assert.False(viewModel.ShowOpenStudentsAction);
        Assert.False(viewModel.ShowOpenCriteriaAction);

        await viewModel.OpenCourses.Execute();

        Assert.Equal("Courses", shell.RequestedSection);
    }

    [Fact]
    public async Task Empty_state_exposes_navigation_action_when_classes_are_missing()
    {
        var scheduler = new TestScheduler();
        var shell = new RecordingShell();
        using var store = RecordingSchoolStore.FromDomain(CreateRootWithoutClasses());
        using var viewModel = new GradesViewModel(store, scheduler, TimeSpan.Zero, shell: shell);

        await viewModel.Initialization;
        Pump(scheduler);

        Assert.True(viewModel.HasGradesEmptyState);
        Assert.Equal("Sin clases en este curso", viewModel.GradesEmptyStateTitle);
        Assert.False(viewModel.ShowOpenCoursesAction);
        Assert.True(viewModel.ShowOpenClassesAction);
        Assert.False(viewModel.ShowOpenStudentsAction);
        Assert.False(viewModel.ShowOpenCriteriaAction);

        await viewModel.OpenClasses.Execute();

        Assert.Equal("Classes", shell.RequestedSection);
    }

    [Fact]
    public async Task Empty_state_navigation_actions_point_to_missing_students_and_criteria()
    {
        var scheduler = new TestScheduler();
        var shell = new RecordingShell();
        using var store = RecordingSchoolStore.FromDomain(CreateRootWithoutStudentsAndCriteria());
        using var viewModel = new GradesViewModel(store, scheduler, TimeSpan.Zero, shell: shell);

        await viewModel.Initialization;
        Pump(scheduler);

        Assert.True(viewModel.ShowOpenStudentsAction);
        Assert.True(viewModel.ShowOpenCriteriaAction);

        await viewModel.OpenStudents.Execute();
        Assert.Equal("Students", shell.RequestedSection);

        await viewModel.OpenCriteria.Execute();
        Assert.Equal("Criteria", shell.RequestedSection);
    }

    [Fact]
    public async Task Empty_state_reacts_when_course_and_class_are_created_after_initialization()
    {
        var scheduler = new TestScheduler();
        using var store = RecordingSchoolStore.FromDomain(new Root());
        using var viewModel = new GradesViewModel(store, scheduler, TimeSpan.Zero);

        await viewModel.Initialization;
        Pump(scheduler);

        Assert.Equal("Sin cursos disponibles", viewModel.GradesEmptyStateTitle);

        var course = store.Root.AddCourse(new Course
        {
            Id = "course-created",
            Name = "Course Created",
            Terms = [1]
        });
        Pump(scheduler);

        Assert.Same(course, viewModel.SelectedCourse);
        Assert.Equal("Sin clases en este curso", viewModel.GradesEmptyStateTitle);

        var cls = course.AddClass(new Class
        {
            Id = "class-created",
            Name = "Class Created",
            Students = [],
            Assessments = []
        });
        Pump(scheduler);

        Assert.Same(cls, viewModel.SelectedClass);
        Assert.Equal("Faltan alumnos y criterios", viewModel.GradesEmptyStateTitle);
        Assert.True(viewModel.ShowOpenStudentsAction);
        Assert.True(viewModel.ShowOpenCriteriaAction);
    }

    [Fact]
    public async Task Empty_state_is_hidden_when_students_and_criteria_exist()
    {
        var scheduler = new TestScheduler();
        using var store = RecordingSchoolStore.FromDomain(CreateRoot());
        using var viewModel = new GradesViewModel(store, scheduler, TimeSpan.Zero);

        await viewModel.Initialization;
        Pump(scheduler);

        Assert.False(viewModel.HasGradesEmptyState);
        Assert.True(viewModel.HasGradeBookContent);
        Assert.True(viewModel.HasStudentsForSelectedClass);
        Assert.True(viewModel.HasCriteriaForSelectedTerm);
        Assert.False(viewModel.ShowOpenCoursesAction);
        Assert.False(viewModel.ShowOpenClassesAction);
        Assert.False(viewModel.ShowOpenStudentsAction);
        Assert.False(viewModel.ShowOpenCriteriaAction);
    }

    [Fact]
    public async Task Switching_term_excludes_legacy_criteria_from_other_terms()
    {
        var scheduler = new TestScheduler();
        var legacyCourse = new Course
        {
            Id = "course-legacy",
            Name = "Legacy Course",
            Classes =
            [
                new Class
                {
                    Id = "class-legacy",
                    Name = "Legacy Class",
                    Students =
                    [
                        new Student { Id = Guid.NewGuid().ToString(), FirstName = "Student" }
                    ],
                    Assessments = new List<Assessment>()
                }
            ],
            Criteria =
            [
                new Criterion { Id = "legacy", Name = "Legacy", Weight = 1, ClassId = string.Empty, Term = null },
                new Criterion { Id = "term-2", Name = "Term 2", Weight = 1, ClassId = string.Empty, Term = 2 }
            ]
        };

        var root = new Root { Courses = [legacyCourse] };

        using var store = RecordingSchoolStore.FromDomain(root);
        using var viewModel = new GradesViewModel(store, scheduler, TimeSpan.Zero);

        await viewModel.Initialization;
        Pump(scheduler);

        Assert.Contains(viewModel.LeafCriteria, criterion => criterion.Id == "legacy");

        viewModel.SelectedTerm = 2;
        Pump(scheduler);

        Assert.DoesNotContain(viewModel.LeafCriteria, criterion => criterion.Id == "legacy");
        Assert.Contains(viewModel.LeafCriteria, criterion => criterion.Id == "term-2");
    }

    [Fact]
    public async Task Updating_score_triggers_save()
    {
        var scheduler = new TestScheduler();
        using var store = RecordingSchoolStore.FromDomain(CreateRoot());
        using var viewModel = new GradesViewModel(store, scheduler, TimeSpan.Zero);

        await viewModel.Initialization;
        Pump(scheduler);

        var criterion = viewModel.LeafCriteria.First();
        var row = viewModel.ScoreRows.First();

        var initialSaveCount = store.SaveCount;

        row[criterion.Id].Value = 7m;

        scheduler.AdvanceBy(TimeSpan.FromMilliseconds(100).Ticks);
        Pump(scheduler);

        Assert.Equal(initialSaveCount + 1, store.SaveCount);
    }

    [Fact]
    public async Task Save_requests_are_throttled_when_interval_is_set()
    {
        var scheduler = new TestScheduler();
        using var store = RecordingSchoolStore.FromDomain(CreateRoot());
        var interval = TimeSpan.FromMilliseconds(500);
        using var viewModel = new GradesViewModel(store, scheduler, interval);

        await viewModel.Initialization;
        Pump(scheduler);

        var criterion = viewModel.LeafCriteria.First();
        var row = viewModel.ScoreRows.First();

        row[criterion.Id].Value = 8m;

        scheduler.AdvanceBy(TimeSpan.FromMilliseconds(200).Ticks);
        Pump(scheduler);

        Assert.Equal(0, store.SaveCount);

        scheduler.AdvanceBy(TimeSpan.FromMilliseconds(600).Ticks);
        Pump(scheduler);

        Assert.Equal(1, store.SaveCount);
    }

    [Fact]
    public async Task Score_rows_create_missing_assessments()
    {
        var scheduler = new TestScheduler();
        using var store = RecordingSchoolStore.FromDomain(CreateRoot());
        using var viewModel = new GradesViewModel(store, scheduler, TimeSpan.Zero);

        await viewModel.Initialization;
        Pump(scheduler);

        var row = viewModel.ScoreRows.First();
        var binding = row["criterion-extra"];

        Assert.Null(binding.Value);
        var cls = viewModel.SelectedClass!;
        Assert.Contains(cls.Assessments, assessment =>
            assessment.StudentId == row.Student.Id && assessment.CriterionId == "criterion-extra");
    }

    [Fact]
    public async Task Total_uses_all_leaf_scores()
    {
        var scheduler = new TestScheduler();
        using var store = RecordingSchoolStore.FromDomain(CreateRoot());
        using var viewModel = new GradesViewModel(store, scheduler, TimeSpan.Zero);

        await viewModel.Initialization;
        Pump(scheduler);

        var row = viewModel.ScoreRows.First();

        row["criterion-1a"].Value = 10m;
        row["criterion-1b"].Value = 4m;
        row["criterion-2"].Value = 6m;

        Pump(scheduler);

        Assert.Equal(7m, row.Total!.Value, 6);
    }

    [Fact]
    public async Task Total_respects_parent_weights_when_children_have_scores()
    {
        var scheduler = new TestScheduler();
        var root = new Root
        {
            Courses =
            [
                new Course
                {
                    Id = "course-weighted",
                    Name = "Weighted Course",
                    Classes =
                    [
                        new Class
                        {
                            Id = "class-weighted",
                            Name = "A",
                            Students =
                            [
                                new Student { Id = "student-weighted", FirstName = "Jaime" }
                            ],
                            Assessments = new List<Assessment>()
                        }
                    ],
                    Criteria =
                    [
                        new Criterion
                        {
                            Id = "c1",
                            Name = "C1",
                            Weight = 0.25m,
                            ClassId = string.Empty,
                            Term = 1,
                            Children =
                            [
                                new Criterion
                                {
                                    Id = "c1-1",
                                    Name = "C1.1",
                                    Weight = 0.5m,
                                    ClassId = string.Empty,
                                    Term = 1,
                                    Children =
                                    [
                                        new Criterion { Id = "c1-1-1", Name = "C1.1.1", Weight = 0.5m, ClassId = string.Empty, Term = 1 },
                                        new Criterion { Id = "c1-1-2", Name = "C1.1.2", Weight = 0.5m, ClassId = string.Empty, Term = 1 }
                                    ]
                                },
                                new Criterion
                                {
                                    Id = "c1-2",
                                    Name = "C1.2",
                                    Weight = 0.5m,
                                    ClassId = string.Empty,
                                    Term = 1,
                                    Children =
                                    [
                                        new Criterion { Id = "c1-2-1", Name = "C1.2.1", Weight = 0.5m, ClassId = string.Empty, Term = 1 },
                                        new Criterion { Id = "c1-2-2", Name = "C1.2.2", Weight = 0.5m, ClassId = string.Empty, Term = 1 }
                                    ]
                                }
                            ]
                        },
                        new Criterion { Id = "c2", Name = "C2", Weight = 0.75m, ClassId = string.Empty, Term = 1 }
                    ]
                }
            ]
        };

        using var store = RecordingSchoolStore.FromDomain(root);
        using var viewModel = new GradesViewModel(store, scheduler, TimeSpan.Zero);

        await viewModel.Initialization;
        Pump(scheduler);

        var row = viewModel.ScoreRows.First();

        row["c1-1-1"].Value = 10m;
        row["c1-1-2"].Value = 10m;
        row["c1-2-1"].Value = 10m;
        row["c1-2-2"].Value = 10m;

        Pump(scheduler);

        Assert.Equal(10m, row.Total!.Value, 4);

        row["c2"].Value = 2m;
        Pump(scheduler);

        Assert.Equal(4m, row.Total!.Value, 4);
    }

    [Fact]
    public async Task Select_next_student_follows_the_list_and_stops_at_the_last_one()
    {
        var root = CreateRoot();
        var cls = root.Courses[0].Classes[0];
        cls.Students =
        [
            new Student { Id = "s1", LastName = "Abad" },
            new Student { Id = "s2", LastName = "Blanco" }
        ];
        using var store = RecordingSchoolStore.FromDomain(root);
        using var viewModel = new GradesViewModel(store, ImmediateScheduler.Instance, TimeSpan.Zero);
        await viewModel.Initialization;
        Assert.Equal("s1", viewModel.SelectedScoreRow!.Student.Id);
        Assert.True(await viewModel.SelectNextStudent.CanExecute.FirstAsync());

        await viewModel.SelectNextStudent.Execute();

        Assert.Equal("s2", viewModel.SelectedScoreRow!.Student.Id);
        Assert.False(await viewModel.SelectNextStudent.CanExecute.FirstAsync());
    }

    [Fact]
    public async Task Students_keep_their_order_when_the_rows_are_rebuilt()
    {
        var root = CreateRoot();
        root.Courses[0].Classes[0].Students = Enumerable.Range(1, 6)
            .Select(i => new Student { Id = $"s{i}", LastName = $"Apellido {i}" })
            .ToList();
        using var store = RecordingSchoolStore.FromDomain(root);
        using var viewModel = new GradesViewModel(store, ImmediateScheduler.Instance, TimeSpan.Zero);
        await viewModel.Initialization;
        var expected = viewModel.SelectedClass!.Students.Select(student => student.Id).ToList();
        Assert.Equal(expected, viewModel.ScoreRows.Select(row => row.Student.Id));

        await viewModel.Reload.Execute();
        Assert.Equal(expected, viewModel.ScoreRows.Select(row => row.Student.Id));

        await viewModel.Reload.Execute();
        Assert.Equal(expected, viewModel.ScoreRows.Select(row => row.Student.Id));
    }

    [Fact]
    public async Task Total_matches_visible_subtotals_when_scores_are_missing()
    {
        var scheduler = new TestScheduler();
        using var store = RecordingSchoolStore.FromDomain(CreateRoot());
        using var viewModel = new GradesViewModel(store, scheduler, TimeSpan.Zero);

        await viewModel.Initialization;
        Pump(scheduler);

        var course = viewModel.SelectedCourse!;
        course.Criteria.First(c => c.Id == "criterion-1").Weight = 0.6m;
        course.Criteria.First(c => c.Id == "criterion-2").Weight = 0.4m;
        Pump(scheduler);

        var row = viewModel.ScoreRows.First();
        row["criterion-1a"].Value = 8m;
        row["criterion-1b"].Value = null;
        row["criterion-2"].Value = 5m;
        Pump(scheduler);

        Assert.Equal(6.8m, row.Total!.Value, 6);
    }

    [Fact]
    public async Task Parent_criterion_score_updates_when_children_change()
    {
        var scheduler = new TestScheduler();
        using var store = RecordingSchoolStore.FromDomain(CreateRoot());
        using var viewModel = new GradesViewModel(store, scheduler, TimeSpan.Zero);

        await viewModel.Initialization;
        Pump(scheduler);

        var row = viewModel.ScoreRows.First();
        var parent = viewModel.SelectedCourse!.Criteria.First(c => c.Id == "criterion-1");
        var node = ScopedCriterionNode.Build(parent, viewModel.SelectedTerm)!;
        var converter = new CriterionAggregateConverter();

        row["criterion-1a"].Value = 8m;
        row["criterion-1b"].Value = 4m;

        Pump(scheduler);

        var initial = converter.Convert(new object?[] { node, row }, typeof(string), null, CultureInfo.InvariantCulture) as string;
        Assert.Equal("6.67", initial);

        row["criterion-1a"].Value = 10m;

        Pump(scheduler);

        var updated = converter.Convert(new object?[] { node, row }, typeof(string), null, CultureInfo.InvariantCulture) as string;
        Assert.Equal("8.00", updated);
    }

    private static void Pump(TestScheduler scheduler)
    {
        scheduler.AdvanceBy(TimeSpan.FromMilliseconds(10).Ticks);
    }

    private static Root CreateRoot()
    {
        return new Root
        {
            Courses =
            [
                new Course
                {
                    Id = "course-1",
                    Name = "Course 1",
                    Classes =
                    [
                        new Class
                        {
                            Id = "class-1a",
                            Name = "Class 1A",
                            Students =
                            [
                                new Student { Id = Guid.NewGuid().ToString(), FirstName = "Student", LastName = "1" },
                                new Student { Id = Guid.NewGuid().ToString(), FirstName = "Student", LastName = "2" }
                            ],
                            Assessments = new List<Assessment>()
                        }
                    ],
                    Criteria =
                    [
                        new Criterion
                        {
                            Id = "criterion-1",
                            Name = "Criterion 1",
                            Weight = 1,
                            ClassId = string.Empty,
                            Term = 1,
                            Children =
                            [
                                new Criterion { Id = "criterion-1a", Name = "Criterion 1A", Weight = 2, ClassId = string.Empty, Term = 1 },
                                new Criterion { Id = "criterion-1b", Name = "Criterion 1B", Weight = 1, ClassId = string.Empty, Term = 1 }
                            ]
                        },
                        new Criterion { Id = "criterion-2", Name = "Criterion 2", Weight = 1, ClassId = string.Empty, Term = 1 }
                    ]
                },
                new Course
                {
                    Id = "course-2",
                    Name = "Course 2",
                    Classes =
                    [
                        new Class
                        {
                            Id = "class-2a",
                            Name = "Class 2A",
                            Students =
                            [
                                new Student { Id = Guid.NewGuid().ToString(), FirstName = "Student", LastName = "4" }
                            ],
                            Assessments = new List<Assessment>()
                        }
                    ],
                    Criteria =
                    [
                        new Criterion { Id = "criterion-3", Name = "Criterion 3", Weight = 1, ClassId = string.Empty, Term = 1 }
                    ]
                }
            ]
        };
    }

    private static Root CreateRootWithTwoClasses()
    {
        var root = CreateRoot();
        root.Courses[0].Classes.Add(new Class
        {
            Id = "class-1b",
            Name = "Class 1B",
            Students =
            [
                new Student { Id = Guid.NewGuid().ToString(), FirstName = "Student", LastName = "3" }
            ],
            Assessments = new List<Assessment>()
        });

        return root;
    }

    private static Root CreateRootWithoutStudentsAndCriteria()
    {
        return new Root
        {
            Courses =
            [
                new Course
                {
                    Id = "course-empty",
                    Name = "Course Empty",
                    Terms = [1],
                    Classes =
                    [
                        new Class
                        {
                            Id = "class-empty",
                            Name = "Class Empty",
                            Students = [],
                            Assessments = new List<Assessment>()
                        }
                    ]
                }
            ]
        };
    }

    private static Root CreateRootWithoutClasses()
    {
        return new Root
        {
            Courses =
            [
                new Course
                {
                    Id = "course-without-classes",
                    Name = "Course Without Classes",
                    Terms = [1]
                }
            ]
        };
    }

    private static Root CreateRootWithoutStudents()
    {
        var root = CreateRootWithoutStudentsAndCriteria();
        root.Courses[0].Criteria.Add(new Criterion { Id = "criterion-empty", Name = "Criterion Empty", Weight = 1, ClassId = string.Empty, Term = 1 });
        return root;
    }

    private static Root CreateRootWithoutCriteria()
    {
        var root = CreateRootWithoutStudentsAndCriteria();
        root.Courses[0].Classes[0].Students.Add(new Student { Id = "student-empty", FirstName = "Student" });
        return root;
    }

    private sealed class RecordingShell : IShell
    {
        public IEnumerable<ISection> Sections { get; } = [];

        public ReactiveProperty<ISection> SelectedSection { get; } = new((ISection)null!);

        public string? RequestedSection { get; private set; }

        public void GoToSection(string sectionId)
        {
            RequestedSection = sectionId;
        }
    }
}
