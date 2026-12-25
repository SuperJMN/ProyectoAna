using System.Linq;
using EvaluacionesApp.Desktop.Dynamic;

namespace EvaluacionesApp.Desktop.ViewModels;

/// <summary>Textos que explican qué se pierde al eliminar un curso o una clase.</summary>
public static class DeletionMessages
{
    public static string ForCourse(DynamicCourse course)
    {
        return Describe(
            $"Se eliminará el curso «{course.Name}»",
            Count(course.Classes.Count, "clase", "clases"),
            Count(course.Classes.Sum(cls => cls.Students.Count), "alumno", "alumnos"),
            Count(course.EnumerateLeafCriteria().Count(), "criterio de evaluación", "criterios de evaluación"),
            Count(course.Classes.Sum(CountScores), "nota", "notas"));
    }

    public static string ForClass(DynamicClass cls)
    {
        return Describe(
            $"Se eliminará la clase «{cls.Name}»",
            Count(cls.Students.Count, "alumno", "alumnos"),
            Count(CountScores(cls), "nota", "notas"));
    }

    static string Describe(string start, params string?[] contents)
    {
        var lost = contents.OfType<string>().ToList();
        var detail = lost.Count switch
        {
            0 => string.Empty,
            1 => $", con {lost[0]}",
            _ => $", con {string.Join(", ", lost.SkipLast(1))} y {lost[^1]}"
        };
        return $"{start}{detail}. Esta acción no se puede deshacer.";
    }

    static string? Count(int count, string singular, string plural)
    {
        return count == 0 ? null : $"{count} {(count == 1 ? singular : plural)}";
    }

    static int CountScores(DynamicClass cls) => cls.Assessments.Count(assessment => assessment.Score.HasValue);
}
