using System;
using System.Collections.Generic;
using System.Linq;
using EvaluacionesApp.Desktop.Persistence;
using ReactiveUI;

namespace EvaluacionesApp.Desktop.Features.Students;

/// <summary>Lista de alumnos pegada como texto, con el resultado a la vista antes de añadirla.</summary>
public sealed class StudentListViewModel : ReactiveObject
{
    private readonly HashSet<string> existingNames;
    private string text = string.Empty;
    private IReadOnlyList<ParsedStudent> newStudents = [];
    private int alreadyPresent;

    public StudentListViewModel(IEnumerable<string> existingNames)
    {
        this.existingNames = existingNames.ToHashSet(StringComparer.CurrentCultureIgnoreCase);
        CanAdd = this.WhenAnyValue(x => x.NewStudents, students => students.Count > 0);
    }

    public string Text
    {
        get => text;
        set
        {
            this.RaiseAndSetIfChanged(ref text, value ?? string.Empty);
            var students = StudentListParser.Parse(text);
            var added = students.Where(student => !existingNames.Contains(student.FullName)).ToList();
            alreadyPresent = students.Count - added.Count;
            NewStudents = added;
            this.RaisePropertyChanged(nameof(Summary));
        }
    }

    public IReadOnlyList<ParsedStudent> NewStudents
    {
        get => newStudents;
        private set => this.RaiseAndSetIfChanged(ref newStudents, value);
    }

    public string Summary
    {
        get
        {
            if (NewStudents.Count == 0 && alreadyPresent == 0)
            {
                return string.Empty;
            }

            var added = NewStudents.Count == 1 ? "Se añadirá 1 alumno" : $"Se añadirán {NewStudents.Count} alumnos";
            return alreadyPresent switch
            {
                0 => $"{added}.",
                1 => $"{added}. 1 ya está en la clase y se omite.",
                _ => $"{added}. {alreadyPresent} ya están en la clase y se omiten."
            };
        }
    }

    public IObservable<bool> CanAdd { get; }

    public IReadOnlyList<Student> CreateStudents()
    {
        return NewStudents
            .Select(student => new Student
            {
                Id = Guid.NewGuid().ToString(),
                FirstName = student.FirstName,
                LastName = student.LastName
            })
            .ToList();
    }
}
