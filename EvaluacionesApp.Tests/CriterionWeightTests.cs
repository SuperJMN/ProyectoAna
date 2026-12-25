using System.Reactive.Concurrency;
using System.Reactive.Linq;
using EvaluacionesApp.Desktop.Features.Criteria;
using EvaluacionesApp.Desktop.Persistence;
using EvaluacionesApp.Tests.Support;

namespace EvaluacionesApp.Tests;

public sealed class CriterionWeightTests
{
    [Theory]
    [InlineData("50", 0.5)]
    [InlineData("33.33", 0.3333)]
    [InlineData("33,33", 0.3333)]
    [InlineData("12,5 %", 0.125)]
    [InlineData("0", 0)]
    public void Percent_text_accepts_comma_and_dot(string text, double expected)
    {
        Assert.True(CriterionWeights.TryParsePercent(text, out var weight));
        Assert.Equal((decimal)expected, weight);
    }

    [Theory]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("1.234,5")]
    [InlineData("79228162514264337593543950335")]
    public void Percent_text_rejects_invalid_text(string text)
    {
        Assert.False(CriterionWeights.TryParsePercent(text, out _));
    }

    [Fact]
    public void Weight_that_fills_the_whole_is_applied()
    {
        using var context = new Context(0.5m, 0.2m);

        context.Type("50");

        Assert.Equal(0.5m, context.Written.Weight);
        Assert.False(context.Row.HasErrors);
        Assert.False(context.Closing.CanAdjust);
    }

    [Theory]
    [InlineData("51")]
    [InlineData("70")]
    [InlineData("500")]
    [InlineData("-5")]
    [InlineData("abc")]
    public void Rejected_weight_keeps_the_value_from_before_typing(string text)
    {
        using var context = new Context(0.5m, 0.2m);

        context.Type(text);

        Assert.Equal(0.2m, context.Written.Weight);
        Assert.True(context.Row.HasErrors);
        Assert.NotEmpty(context.Row.GetErrors(nameof(CriterionRow.WeightText)).Cast<object>());
    }

    [Fact]
    public async Task Rejected_weight_does_not_block_saving_other_changes()
    {
        using var context = new Context(0.5m, 0.2m);
        context.Type("70");
        var saves = context.Store.SaveCount;

        await context.ViewModel.AddRootCriterion.Execute();

        Assert.True(context.Store.SaveCount > saves);
    }

    [Fact]
    public void Rejected_weight_is_applied_when_a_sibling_leaves_room()
    {
        using var context = new Context(0.5m, 0.2m);
        context.Type("70");
        context.Row.Commit.Execute().Subscribe();
        Assert.Equal("70", context.Row.WeightText);

        context.Select("oral");
        context.Type("30");
        Assert.Equal(0.2m, context.Written.Weight);
        context.Row.Commit.Execute().Subscribe();

        context.Select("written");
        Assert.Equal(0.7m, context.Written.Weight);
        Assert.False(context.Row.HasErrors);
    }

    [Fact]
    public async Task Rejected_weight_can_be_applied_reducing_the_others_in_proportion()
    {
        using var context = new Context(0.6m, 0.4m);
        await context.ViewModel.Rows.OfType<CriterionGroupRow>().First().Add.Execute();
        context.Row = context.ViewModel.Rows.OfType<CriterionRow>().Single(row => row.StartsEditing);
        context.Type("20");
        Assert.True(context.Row.CanReduceOthers);

        await context.Row.ReduceOthers.Execute();

        Assert.Equal(0.48m, context.Oral.Weight);
        Assert.Equal(0.32m, context.Written.Weight);
        Assert.Equal(0.2m, context.Row.Criterion.Weight);
        Assert.False(context.Row.HasErrors);
        Assert.False(context.Row.CanReduceOthers);
        Assert.True(context.Store.SaveCount > 0);
    }

    [Theory]
    [InlineData("abc")]
    [InlineData("500")]
    [InlineData("-5")]
    public void Impossible_weights_do_not_offer_reducing_the_others(string text)
    {
        using var context = new Context(0.5m, 0.2m);

        context.Type(text);

        Assert.False(context.Row.CanReduceOthers);
    }

    [Fact]
    public void Final_share_multiplies_the_shares_of_the_branch()
    {
        using var context = new Context(0.5m, 0.5m, otherRoot: 0.4m, root: 0.6m);

        Assert.Equal(0.3m, context.Row.FinalShare);
        Assert.Equal("30 %", context.Row.FinalShareText);

        context.Select("exam");
        context.Type("40");

        context.Select("written");
        Assert.Equal("25 %", context.Row.FinalShareText);
    }

    [Fact]
    public void Closing_row_reports_what_is_missing()
    {
        using var context = new Context(0.5m, 0.2m);
        Assert.Equal("Suma 70 %: falta un 30 %", context.Closing.SumText);

        context.Type("50");

        Assert.Equal("Suma 100 % ✓", context.Closing.SumText);
    }

    [Fact]
    public void Name_is_edited_in_the_row_and_never_left_empty()
    {
        using var context = new Context(0.5m, 0.5m);
        context.Row.Name = "Prueba escrita";
        context.Row.Commit.Execute().Subscribe();
        Assert.Equal("Prueba escrita", context.Written.Name);

        context.Row.Name = "P";
        context.Row.Name = string.Empty;
        Assert.True(context.Row.HasErrors);
        Assert.Equal("Prueba escrita", context.Written.Name);

        context.Row.Commit.Execute().Subscribe();
        Assert.Equal("Prueba escrita", context.Row.Name);
        Assert.False(context.Row.HasErrors);
    }

    [Fact]
    public async Task Collapsed_criteria_hide_their_rows_and_stay_collapsed_after_changes()
    {
        using var context = new Context(0.5m, 0.5m);
        context.Select("exam");

        await context.Row.ToggleExpanded.Execute();
        Assert.Equal(2, context.ViewModel.Rows.Count(row => row.IsVisible));

        await context.ViewModel.AddRootCriterion.Execute();
        Assert.Equal(3, context.ViewModel.Rows.Count(row => row.IsVisible));

        context.Select("exam");
        await context.Row.AddChild.Execute();
        Assert.All(context.ViewModel.Rows, row => Assert.True(row.IsVisible));
    }

    [Fact]
    public void Root_criteria_of_the_same_term_cannot_exceed_the_whole()
    {
        using var context = new Context(0.5m, 0.5m, otherRoot: 0.4m, root: 0.6m);
        context.Select("exam");

        context.Type("61");

        Assert.Equal(0.6m, context.Exam.Weight);
        Assert.True(context.Row.HasErrors);
    }

    [Fact]
    public void Root_criteria_of_other_terms_are_not_counted()
    {
        using var context = new Context(0.5m, 0.5m, otherRoot: 0.9m, root: 0.6m, otherRootTerm: 2);
        context.Select("exam");

        context.Type("100");

        Assert.Equal(1m, context.Exam.Weight);
        Assert.False(context.Row.HasErrors);
    }

    [Fact]
    public async Task New_child_takes_only_the_remaining_weight()
    {
        using var context = new Context(0.5m, 0.2m);
        context.Select("exam");

        await context.Row.AddChild.Execute();

        Assert.Equal(0.3m, context.ViewModel.Rows.OfType<CriterionRow>().Single(row => row.StartsEditing).Criterion.Weight);
        Assert.Equal(1m, CriterionWeights.Total(context.Exam.Children));
    }

    [Fact]
    public async Task New_root_gets_zero_when_there_is_nothing_left()
    {
        using var context = new Context(0.5m, 0.5m);

        await context.ViewModel.AddRootCriterion.Execute();

        Assert.Equal(0m, context.ViewModel.Rows.OfType<CriterionRow>().Single(row => row.StartsEditing).Criterion.Weight);
    }

    [Fact]
    public void Old_data_over_the_whole_can_be_lowered_but_not_raised()
    {
        using var context = new Context(1m, 0.8m);
        Assert.Equal(0.8m, context.Written.Weight);
        Assert.True(context.Closing.CanAdjust);

        context.Type("90");
        Assert.Equal(0.8m, context.Written.Weight);

        context.Type("60");
        Assert.Equal(0.6m, context.Written.Weight);
        Assert.False(context.Row.HasErrors);
    }

    [Fact]
    public async Task Adjusting_keeps_proportions_and_saves()
    {
        using var context = new Context(1m, 0.6m);

        await context.Closing.Adjust.Execute();

        Assert.Equal(0.625m, context.Oral.Weight);
        Assert.Equal(0.375m, context.Written.Weight);
        Assert.False(context.Closing.CanAdjust);
        Assert.True(CriterionWeights.TryParsePercent(context.Row.WeightText, out var shown));
        Assert.Equal(0.375m, shown);
        Assert.True(context.Store.SaveCount > 0);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(0)]
    public void Adjusting_three_equal_weights_sums_exactly_the_whole(int weight)
    {
        using var store = RecordingSchoolStore.FromDomain(new Root
        {
            Courses =
            {
                new Course
                {
                    Id = "course",
                    Criteria = Enumerable.Range(1, 3)
                        .Select(i => new Criterion { Id = $"c{i}", Name = $"C{i}", Weight = weight, Term = 1 })
                        .ToList()
                }
            }
        });
        var criteria = store.Root.Courses.Single().Criteria;

        CriterionWeights.AdjustToWhole(criteria);

        Assert.Equal(1m, CriterionWeights.Total(criteria));
        Assert.All(criteria, criterion => Assert.InRange(criterion.Weight, 0.3333m, 0.3334m));
    }

    [Fact]
    public void Remaining_never_rounds_up()
    {
        using var context = new Context(0.3333333m, 0.2m);

        Assert.Equal(0.6666m, CriterionWeights.Remaining([context.Oral]));
    }

    private sealed class Context : IDisposable
    {
        public Context(decimal oral, decimal written, decimal? otherRoot = null, decimal root = 1m, int otherRootTerm = 1)
        {
            var course = new Course
            {
                Id = "course",
                Name = "1 ESO",
                Terms = { 1, 2 },
                Criteria =
                {
                    new Criterion
                    {
                        Id = "exam",
                        Name = "Examen 1",
                        Weight = root,
                        Term = 1,
                        Children =
                        {
                            new Criterion { Id = "oral", Name = "Oral", Weight = oral, Term = 1 },
                            new Criterion { Id = "written", Name = "Escrito", Weight = written, Term = 1 }
                        }
                    }
                }
            };
            if (otherRoot.HasValue)
            {
                course.Criteria.Add(new Criterion { Id = "other", Name = "Trabajo", Weight = otherRoot.Value, Term = otherRootTerm });
            }

            Store = RecordingSchoolStore.FromDomain(new Root { Courses = { course } });
            ViewModel = new CriteriaViewModel(
                Store,
                new ConfirmingDialog(),
                new NullNotificationService(),
                ImmediateScheduler.Instance,
                TimeSpan.Zero,
                TimeSpan.Zero);
            Select("written");
        }

        public RecordingSchoolStore Store { get; }

        public CriteriaViewModel ViewModel { get; }

        public CriterionRow Row { get; set; } = null!;

        // Cierre del grupo de Oral y Escrito.
        public CriterionGroupRow Closing => ViewModel.Rows.OfType<CriterionGroupRow>().First();

        public Desktop.Dynamic.DynamicCriterion Exam => Store.Root.Courses.Single().Criteria.Single(c => c.Id == "exam");

        public Desktop.Dynamic.DynamicCriterion Oral => Exam.Children.Single(c => c.Id == "oral");

        public Desktop.Dynamic.DynamicCriterion Written => Exam.Children.Single(c => c.Id == "written");

        public void Select(string id)
        {
            Row = ViewModel.Rows.OfType<CriterionRow>().Single(row => row.Criterion.Id == id);
        }

        // Como en la interfaz: el texto cambia con cada pulsación.
        public void Type(string text)
        {
            Row.WeightText = string.Empty;
            for (var length = 1; length <= text.Length; length++)
            {
                Row.WeightText = text[..length];
            }
        }

        public void Dispose()
        {
            ViewModel.Dispose();
            Store.Dispose();
        }
    }
}
