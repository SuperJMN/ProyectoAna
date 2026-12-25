using System.Text.Json;
using EvaluacionesApp.Desktop.Persistence;
using EvaluacionesApp.Desktop.Services;

namespace EvaluacionesApp.Tests;

public sealed class PersistenceServiceTests
{
    [Fact]
    public async Task Save_and_load_preserves_courses_classes_students_criteria_terms_and_scores()
    {
        var path = CreateDataPath();
        var service = new PersistenceService(path);
        var root = new Root
        {
            Version = "1.0",
            Courses =
            {
                new Course
                {
                    Id = "course-1",
                    Name = "1 ESO",
                    Number = 1,
                    Terms = { 2, 1 },
                    Criteria =
                    {
                        new Criterion
                        {
                            Id = "criterion-parent",
                            Name = "Parent",
                            Weight = 2m,
                            Term = 2,
                            Children =
                            {
                                new Criterion
                                {
                                    Id = "criterion-child",
                                    Name = "Child",
                                    Weight = 0.75m,
                                    Term = 2
                                }
                            }
                        }
                    },
                    Classes =
                    {
                        new Class
                        {
                            Id = "class-a",
                            Name = "A",
                            Students =
                            {
                                new Student
                                {
                                    Id = "student-1",
                                    FirstName = "Ana",
                                    LastName = "Garcia",
                                    Positivos = 3,
                                    Negativos = 1,
                                    Observaciones = "Works well"
                                }
                            },
                            Assessments =
                            {
                                new Assessment
                                {
                                    StudentId = "student-1",
                                    CriterionId = "criterion-child",
                                    Score = 8.5m
                                }
                            }
                        }
                    }
                }
            }
        };

        await service.Save(root);

        var loaded = await service.Load();
        var course = Assert.Single(loaded.Courses);
        Assert.Equal("1.0", loaded.Version);
        Assert.Equal("course-1", course.Id);
        Assert.Equal("1 ESO", course.Name);
        Assert.Equal(1, course.Number);
        Assert.Equal(new[] { 1, 2 }, course.Terms);

        var cls = Assert.Single(course.Classes);
        Assert.Equal("class-a", cls.Id);
        Assert.Equal("A", cls.Name);

        var student = Assert.Single(cls.Students);
        Assert.Equal("Ana", student.FirstName);
        Assert.Equal("Garcia", student.LastName);
        Assert.Equal(3, student.Positivos);
        Assert.Equal(1, student.Negativos);
        Assert.Equal("Works well", student.Observaciones);

        var parent = Assert.Single(course.Criteria);
        Assert.Equal("criterion-parent", parent.Id);
        Assert.Equal("Parent", parent.Name);
        Assert.Equal(1m, parent.Weight);
        Assert.Equal(2, parent.Term);

        var child = Assert.Single(parent.Children);
        Assert.Equal("criterion-child", child.Id);
        Assert.Equal("Child", child.Name);
        Assert.Equal(0.75m, child.Weight);
        Assert.Equal(2, child.Term);

        var score = Assert.Single(cls.Assessments);
        Assert.Equal("student-1", score.StudentId);
        Assert.Equal("criterion-child", score.CriterionId);
        Assert.Equal(8.5m, score.Score);
    }

    [Fact]
    public async Task Save_deduplicates_scores_by_student_and_criterion_preserving_last_score()
    {
        var service = new PersistenceService(CreateDataPath());
        var root = new Root
        {
            Courses =
            {
                new Course
                {
                    Id = "course-1",
                    Name = "1 ESO",
                    Classes =
                    {
                        new Class
                        {
                            Id = "class-a",
                            Name = "A",
                            Assessments =
                            {
                                new Assessment { StudentId = "student-1", CriterionId = "criterion-1", Score = 5m },
                                new Assessment { StudentId = "student-1", CriterionId = "criterion-1", Score = 7m }
                            }
                        }
                    }
                }
            }
        };

        await service.Save(root);
        var loaded = await service.Load();

        var cls = Assert.Single(Assert.Single(loaded.Courses).Classes);
        var score = Assert.Single(cls.Assessments);
        Assert.Equal("student-1", score.StudentId);
        Assert.Equal("criterion-1", score.CriterionId);
        Assert.Equal(7m, score.Score);
    }

    [Fact]
    public async Task Save_omits_scores_without_value()
    {
        var service = new PersistenceService(CreateDataPath());
        var root = new Root
        {
            Courses =
            {
                new Course
                {
                    Id = "course-1",
                    Name = "1 ESO",
                    Classes =
                    {
                        new Class
                        {
                            Id = "class-a",
                            Name = "A",
                            Assessments =
                            {
                                new Assessment { StudentId = "student-1", CriterionId = "criterion-1", Score = 7m },
                                new Assessment { StudentId = "student-1", CriterionId = "criterion-2", Score = null }
                            }
                        }
                    }
                }
            }
        };

        await service.Save(root);
        var loaded = await service.Load();

        var cls = Assert.Single(Assert.Single(loaded.Courses).Classes);
        var score = Assert.Single(cls.Assessments);
        Assert.Equal("criterion-1", score.CriterionId);
        Assert.Equal(7m, score.Score);
    }

    [Theory]
    [InlineData("{ invalid json")]
    [InlineData("")]
    [InlineData("\0\0\0\0")]
    [InlineData("null")]
    [InlineData("{\"courses\":[null]}")]
    [InlineData("{\"courses\":[{\"classes\":[{\"students\":[null]}]}]}")]
    public async Task Load_uses_the_automatic_copy_when_the_data_file_is_corrupt(string damaged)
    {
        var path = CreateDataPath();
        await SaveCourses(path, "Primera", "Segunda");
        await File.WriteAllTextAsync(path, damaged);

        var service = new PersistenceService(path);
        var loaded = await service.Load();

        Assert.Equal("Primera", Assert.Single(loaded.Courses).Name);
        Assert.Equal(LoadOutcome.Recovered, service.LastLoadOutcome);
        Assert.Equal(damaged, await File.ReadAllTextAsync(Assert.Single(Quarantined(path))));

        // El siguiente guardado no puede convertir el archivo dañado en la copia automática.
        await service.Save(loaded);
        var copy = new PersistenceService(path + ".bak");
        Assert.Equal("Primera", Assert.Single((await copy.Load()).Courses).Name);
    }

    [Fact]
    public async Task Load_prefers_the_interrupted_save_over_the_older_copy()
    {
        var path = CreateDataPath();
        await SaveCourses(path, "Primera", "Segunda");
        File.Move(path, path + ".tmp");
        await File.WriteAllTextAsync(path, "{");

        var loaded = await new PersistenceService(path).Load();

        Assert.Equal("Segunda", Assert.Single(loaded.Courses).Name);
        Assert.False(File.Exists(path + ".tmp"));
    }

    [Fact]
    public async Task Load_skips_a_damaged_interrupted_save()
    {
        var path = CreateDataPath();
        await SaveCourses(path, "Primera", "Segunda");
        File.Delete(path);
        await File.WriteAllTextAsync(path + ".tmp", "{ \"courses\": [");

        var loaded = await new PersistenceService(path).Load();

        Assert.Equal("Primera", Assert.Single(loaded.Courses).Name);
    }

    [Fact]
    public async Task Load_starts_empty_and_keeps_the_damaged_files_when_no_copy_is_valid()
    {
        var path = CreateDataPath();
        await SaveCourses(path, "Primera", "Segunda");
        await File.WriteAllTextAsync(path, "{ principal");
        await File.WriteAllTextAsync(path + ".bak", "{ copia");

        var service = new PersistenceService(path);
        var loaded = await service.Load();
        await service.Save(loaded);
        await service.Save(loaded);

        Assert.Empty(loaded.Courses);
        Assert.Equal(LoadOutcome.Unrecoverable, service.LastLoadOutcome);
        var kept = Quarantined(path).Select(File.ReadAllText).Order().ToList();
        Assert.Equal(["{ copia", "{ principal"], kept);
    }

    [Fact]
    public async Task Load_without_any_file_is_a_normal_first_run()
    {
        var service = new PersistenceService(CreateDataPath());

        Assert.Empty((await service.Load()).Courses);
        Assert.Equal(LoadOutcome.Loaded, service.LastLoadOutcome);
    }

    [Fact]
    public async Task Save_does_not_deadlock_when_blocking_on_synchronization_context()
    {
        var path = CreateDataPath();
        var service = new PersistenceService(path);
        var root = new Root();

        var completed = await Task.Run(() =>
        {
            var prevContext = SynchronizationContext.Current;
            try
            {
                var mockContext = new BlockingSynchronizationContext();
                SynchronizationContext.SetSynchronizationContext(mockContext);

                var task = service.Save(root);
                return task.Wait(2000);
            }
            finally
            {
                SynchronizationContext.SetSynchronizationContext(prevContext);
            }
        });

        Assert.True(completed, "Save deadlocked when called with an active SynchronizationContext");
        Assert.True(File.Exists(path));
        Assert.False(File.Exists(path + ".tmp"));
    }

    private sealed class BlockingSynchronizationContext : SynchronizationContext
    {
        public override void Post(SendOrPostCallback d, object? state)
        {
            // Simulates UI thread blocked waiting, so queued callbacks are never executed
        }

        public override void Send(SendOrPostCallback d, object? state)
        {
        }
    }

    [Fact]
    public async Task Save_successive_calls_create_backup_and_cleanup_temp()
    {
        var path = CreateDataPath();
        var service = new PersistenceService(path);

        var root1 = new Root { Version = "1.0", Courses = { new Course { Id = "c1", Name = "Course 1" } } };
        await service.Save(root1);
        Assert.True(File.Exists(path));
        Assert.False(File.Exists(path + ".tmp"));
        Assert.False(File.Exists(path + ".bak"));

        var root2 = new Root { Version = "2.0", Courses = { new Course { Id = "c2", Name = "Course 2" } } };
        await service.Save(root2);
        Assert.True(File.Exists(path));
        Assert.True(File.Exists(path + ".bak"));
        Assert.False(File.Exists(path + ".tmp"));

        var loaded = await service.Load();
        Assert.Equal("2.0", loaded.Version);
        Assert.Equal("Course 2", Assert.Single(loaded.Courses).Name);
    }

    [Fact]
    public async Task Load_recovers_from_interrupted_temp_file_when_primary_missing()
    {
        var path = CreateDataPath();
        var tempPath = path + ".tmp";
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);

        // Simulate an interrupted save where only .tmp was written
        var service = new PersistenceService(path);
        var root = new Root { Version = "recovered-from-tmp", Courses = { new Course { Id = "c-tmp", Name = "Recovered Course" } } };

        // Write root to tempPath directly
        var serviceTemp = new PersistenceService(tempPath);
        await serviceTemp.Save(root);
        // Now tempPath exists, and path does not exist
        Assert.True(File.Exists(tempPath));
        Assert.False(File.Exists(path));

        var loaded = await service.Load();
        Assert.Equal("recovered-from-tmp", loaded.Version);
        Assert.Equal("Recovered Course", Assert.Single(loaded.Courses).Name);
        Assert.True(File.Exists(path));
        Assert.False(File.Exists(tempPath));
    }

    [Fact]
    public async Task Load_recovers_from_backup_file_when_primary_missing()
    {
        var path = CreateDataPath();
        var backupPath = path + ".bak";
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);

        var service = new PersistenceService(path);
        var root = new Root { Version = "recovered-from-bak", Courses = { new Course { Id = "c-bak", Name = "Backup Course" } } };

        // Save root as backupPath
        var serviceBak = new PersistenceService(backupPath);
        await serviceBak.Save(root);
        Assert.True(File.Exists(backupPath));
        Assert.False(File.Exists(path));

        var loaded = await service.Load();
        Assert.Equal("recovered-from-bak", loaded.Version);
        Assert.Equal("Backup Course", Assert.Single(loaded.Courses).Name);
    }

    static async Task SaveCourses(string path, params string[] names)
    {
        var service = new PersistenceService(path);
        foreach (var name in names)
        {
            await service.Save(new Root { Courses = { new Course { Id = "c", Name = name } } });
        }
    }

    static string[] Quarantined(string path) =>
        Directory.GetFiles(Path.GetDirectoryName(path)!, "*.corrupt-*.json");

    static string CreateDataPath()
    {
        var directory = Path.Combine(Path.GetTempPath(), "evaluaciones-tests", Guid.NewGuid().ToString("N"));
        return Path.Combine(directory, "persistencia.json");
    }
}
