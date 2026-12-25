using System;
using System.Collections.Generic;
using System.Linq;
using System.Reactive.Concurrency;
using System.Threading.Tasks;
using EvaluacionesApp.Desktop.Dynamic;
using EvaluacionesApp.Desktop.Persistence;
using EvaluacionesApp.Desktop.ViewModels;
using EvaluacionesApp.Tests.Support;
using EvaluacionesApp.Desktop.Features.Grades;
using Xunit;

namespace EvaluacionesApp.Tests;

public class ScoreRowTests
{
    [Fact]
    public async Task Calculates_totals_reactively()
    {
        var scheduler = ImmediateScheduler.Instance;
        var root = new Root
        {
            Courses =
            [
                new Course
                {
                    Id = "course-1",
                    Criteria =
                    [
                        new Criterion { Id = "crit-1", Weight = 2, ClassId = string.Empty, Term = 1 },
                        new Criterion { Id = "crit-2", Weight = 1, ClassId = string.Empty, Term = 1 }
                    ],
                    Classes =
                    [
                        new Class
                        {
                            Id = "class-1",
                            Students =
                            [
                                new Student { Id = Guid.NewGuid().ToString(), FirstName = "Ana" }
                            ]
                        }
                    ]
                }
            ]
        };

        using var store = TestStoreFactory.Create(root);
        var course = store.Root.Courses[0];
        var cls = course.Classes[0];
        var student = cls.Students[0];
        var leaves = new List<DynamicCriterion>(course.Criteria);

        var row = new ScoreRow(cls, student, leaves, 1, scheduler);
        row.SetCriteria(BuildTree(course));

        Assert.Null(row.Total);
        Assert.Equal("Faltan 2 notas por poner", row.PendingText);

        row["crit-1"].Value = 8m;
        Assert.Equal(8m, row.Total);
        Assert.Equal("Falta 1 nota por poner", row.PendingText);

        row["crit-2"].Value = 5m;
        Assert.Equal(7m, row.Total!.Value, 6);
        Assert.Null(row.PendingText);

        course.Criteria[1].Weight = 2m;
        row.SetCriteria(BuildTree(course));

        Assert.Equal(6.5m, row.Total);
    }

    static List<ScopedCriterionNode> BuildTree(DynamicCourse course)
    {
        return course.Criteria.Select(criterion => ScopedCriterionNode.Build(criterion, 1)!).ToList();
    }

    [Fact]
    public async Task Creates_missing_assessments_on_demand()
    {
        var scheduler = ImmediateScheduler.Instance;
        var root = new Root
        {
            Courses =
            [
                new Course
                {
                    Id = "course-1",
                    Criteria =
                    [
                        new Criterion { Id = "crit-1", Weight = 1, ClassId = string.Empty, Term = 1 }
                    ],
                    Classes =
                    [
                        new Class
                        {
                            Id = "class-1",
                            Students =
                            [
                                new Student { Id = Guid.NewGuid().ToString(), FirstName = "Ana" }
                            ]
                        }
                    ]
                }
            ]
        };

        using var store = TestStoreFactory.Create(root);
        var course = store.Root.Courses[0];
        var cls = course.Classes[0];
        var student = cls.Students[0];
        var row = new ScoreRow(cls, student, course.Criteria, 1, scheduler);

        var binding = row["crit-extra"];

        Assert.Null(binding.Value);
        Assert.Contains(cls.Assessments, assessment =>
            assessment.StudentId == student.Id && assessment.CriterionId == "crit-extra");
    }
}
