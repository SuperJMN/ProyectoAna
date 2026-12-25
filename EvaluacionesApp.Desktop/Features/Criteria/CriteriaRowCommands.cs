using System;
using System.Reactive;
using System.Threading.Tasks;
using EvaluacionesApp.Desktop.ViewModels;
using ReactiveUI;

namespace EvaluacionesApp.Desktop.Features.Criteria;

/// <summary>Operaciones de la sección que las filas ofrecen junto a cada criterio.</summary>
public sealed record CriteriaRowCommands(
    Func<ScopedCriterionNode?, Task> AddChild,
    Func<ScopedCriterionNode, Task> Delete,
    Func<Task> Save,
    Action<Exception> OnError)
{
    public ReactiveCommand<Unit, Unit> Create(Func<Task> execute, IObservable<bool>? canExecute = null)
    {
        var command = ReactiveCommand.CreateFromTask(execute, canExecute);
        command.ThrownExceptions.Subscribe(OnError);
        return command;
    }
}
