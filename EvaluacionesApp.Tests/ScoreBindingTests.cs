using System.Reactive.Concurrency;
using EvaluacionesApp.Desktop.Dynamic;
using EvaluacionesApp.Desktop.Features.Grades;
using Xunit;

namespace EvaluacionesApp.Tests;

public class ScoreBindingTests
{
    [Fact]
    public void Reflects_assessment_value_changes()
    {
        var assessment = new DynamicAssessment("stu-1", "crit-1", null);
        var binding = new ScoreBinding(assessment, ImmediateScheduler.Instance);

        Assert.Null(binding.Value);

        binding.Value = 8m;
        Assert.Equal(8m, assessment.Score);

        assessment.Score = 5m;
        Assert.Equal(5m, binding.Value);
    }

    [Theory]
    [InlineData("7.5", 7.5)]
    [InlineData("7,5", 7.5)]
    [InlineData("0", 0)]
    [InlineData("10", 10)]
    public void Text_accepts_scores_with_comma_or_dot(string text, double expected)
    {
        var (assessment, binding) = Create(null);

        binding.Text = text;

        Assert.Equal((decimal)expected, assessment.Score);
        Assert.False(binding.HasError);
        Assert.Equal(text, binding.Text);
    }

    [Theory]
    [InlineData("75")]
    [InlineData("10,01")]
    [InlineData("-3")]
    [InlineData("1.234,5")]
    [InlineData("1,234.5")]
    [InlineData("7..5")]
    [InlineData("abc")]
    public void Text_rejects_invalid_scores_and_keeps_the_last_valid_one(string text)
    {
        var (assessment, binding) = Create(6m);

        binding.Text = text;

        Assert.Equal(6m, assessment.Score);
        Assert.Equal(text, binding.Text);
        Assert.Equal("Escribe una nota entre 0 y 10. Se mantiene un 6.", binding.Error);

        binding.Text = "8";

        Assert.Equal(8m, assessment.Score);
        Assert.False(binding.HasError);
    }

    [Fact]
    public void Empty_text_clears_the_score()
    {
        var (assessment, binding) = Create(6m);

        binding.Text = string.Empty;

        Assert.Null(assessment.Score);
        Assert.False(binding.HasError);
    }

    [Fact]
    public void Text_follows_scores_changed_elsewhere()
    {
        var (assessment, binding) = Create(6m);
        binding.Text = "abc";

        assessment.Score = 9m;

        Assert.Equal("9", binding.Text);
        Assert.False(binding.HasError);
    }

    static (DynamicAssessment, ScoreBinding) Create(decimal? score)
    {
        var assessment = new DynamicAssessment("stu-1", "crit-1", score);
        return (assessment, new ScoreBinding(assessment, ImmediateScheduler.Instance));
    }
}
