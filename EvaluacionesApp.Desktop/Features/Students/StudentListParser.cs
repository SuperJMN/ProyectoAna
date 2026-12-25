using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace EvaluacionesApp.Desktop.Features.Students;

public sealed record ParsedStudent(string FirstName, string LastName)
{
    public string FullName => string.Join(", ", new[] { LastName, FirstName }.Where(text => text.Length > 0));
}

/// <summary>
/// Interpreta una lista de alumnos con uno por línea: «Apellidos, Nombre», «Nombre Apellidos» o
/// columnas copiadas de una hoja de cálculo, con el nombre en la última.
/// </summary>
public static partial class StudentListParser
{
    public static IReadOnlyList<ParsedStudent> Parse(string? text)
    {
        return (text ?? string.Empty)
            .Split(['\n', '\r'], StringSplitOptions.RemoveEmptyEntries)
            .Select(ParseLine)
            .OfType<ParsedStudent>()
            .ToList();
    }

    static ParsedStudent? ParseLine(string line)
    {
        var content = LineNumber().Replace(line, string.Empty);
        var separator = new[] { '\t', ';', ',' }.FirstOrDefault(content.Contains);
        var parts = (separator == default ? [content] : content.Split(separator))
            .Select(part => Whitespace().Replace(part, " ").Trim(' ', '"'))
            .Where(part => part.Length > 0)
            .ToList();

        if (parts.Count == 0 || parts.All(IsHeader))
        {
            return null;
        }

        if (parts.Count > 1)
        {
            return new ParsedStudent(parts[^1], string.Join(' ', parts.SkipLast(1)));
        }

        // Una sola columna puede traer aún «Apellidos, Nombre», por ejemplo tras el número de lista.
        if (separator != ',' && parts[0].Contains(','))
        {
            return ParseLine(parts[0]);
        }

        var words = parts[0].Split(' ', 2);
        return new ParsedStudent(words[0], words.Length > 1 ? words[1] : string.Empty);
    }

    static bool IsHeader(string text)
    {
        return text.ToLowerInvariant() is "nombre" or "apellido" or "apellidos" or "alumno" or "alumnos"
            or "primer apellido" or "segundo apellido" or "apellido 1" or "apellido 2" or "nº" or "n.º";
    }

    [GeneratedRegex(@"^\s*\d+\s*[.)\-;,\t]?\s*")]
    private static partial Regex LineNumber();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();
}
