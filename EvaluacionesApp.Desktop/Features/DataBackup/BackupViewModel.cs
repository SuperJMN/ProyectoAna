using System;
using System.IO;
using System.Linq;
using System.Reactive;
using System.Reactive.Disposables;
using System.Reactive.Disposables.Fluent;
using System.Reactive.Linq;
using System.Threading.Tasks;
using EvaluacionesApp.Desktop.Dynamic;
using EvaluacionesApp.Desktop.Persistence;
using EvaluacionesApp.Desktop.Services;
using ReactiveUI;
using Zafiro.Avalonia.Dialogs;
using Zafiro.UI;
using Zafiro.UI.Shell.Utils;

namespace EvaluacionesApp.Desktop.Features.DataBackup;

[Section(name: "Backup", icon: "mdi-backup-restore", sortIndex: 7, FriendlyName = "Copias")]
public class BackupViewModel : ReactiveObject, IDisposable
{
    private readonly IDynamicSchoolStore store;
    private readonly BackupService backups;
    private readonly IBackupFilePicker picker;
    private readonly IDialog dialogService;
    private readonly INotificationService notifications;
    private readonly CompositeDisposable anchors = new();

    public BackupViewModel(
        IDynamicSchoolStore store,
        BackupService backups,
        IBackupFilePicker picker,
        IDialog dialogService,
        INotificationService notifications)
    {
        this.store = store;
        this.backups = backups;
        this.picker = picker;
        this.dialogService = dialogService;
        this.notifications = notifications;

        SaveBackup = ReactiveCommand.CreateFromTask(DoSaveBackup).DisposeWith(anchors);
        SaveBackup.ThrownExceptions
            .Subscribe(ex => _ = notifications.Show(ex.Message, "No se pudo guardar la copia"))
            .DisposeWith(anchors);

        LoadBackup = ReactiveCommand.CreateFromTask(DoLoadBackup).DisposeWith(anchors);
        LoadBackup.ThrownExceptions
            .Subscribe(ex => _ = notifications.Show(ex.Message, "No se pudo cargar la copia"))
            .DisposeWith(anchors);
    }

    public ReactiveCommand<Unit, Unit> SaveBackup { get; }

    public ReactiveCommand<Unit, Unit> LoadBackup { get; }

    async Task DoSaveBackup()
    {
        var name = await picker.Save($"evaluaciones-{DateTime.Now:yyyy-MM-dd-HHmm}.json", backups.Create());
        if (name != null)
        {
            await notifications.Show($"La copia está en «{name}».", "Copia guardada");
        }
    }

    async Task DoLoadBackup()
    {
        var content = await picker.Open();
        if (content == null)
        {
            return;
        }

        Root backup;
        try
        {
            backup = PersistenceService.ReadBackup(content);
        }
        catch (InvalidDataException)
        {
            await notifications.Show("El archivo elegido no es una copia de esta aplicación o está dañado. Tus datos no han cambiado.", "No se pudo cargar la copia");
            return;
        }

        var confirmation = await dialogService.ShowConfirmation(
            "Cargar copia de seguridad",
            $"La copia contiene {Describe(backup)}. Sustituirá todo lo que tienes ahora: {Describe(store.Root.ToDomain())}.",
            "Sí, sustituir",
            "Cancelar");
        if (!confirmation.HasValue || !confirmation.Value)
        {
            return;
        }

        var previousData = await backups.Restore(backup);
        var message = previousData == null
            ? "Ya puedes seguir trabajando con los datos de la copia."
            : $"Los datos anteriores se han conservado en {previousData}";
        await notifications.Show(message, "Copia cargada");
    }

    static string Describe(Root root)
    {
        var classes = root.Courses.SelectMany(course => course.Classes).ToList();
        return string.Join(", ",
            Count(root.Courses.Count, "curso", "cursos"),
            Count(classes.Count, "clase", "clases"),
            Count(classes.Sum(cls => cls.Students.Count), "alumno", "alumnos"))
            + " y " + Count(classes.Sum(cls => cls.Assessments.Count(assessment => assessment.Score.HasValue)), "nota", "notas");
    }

    static string Count(int count, string singular, string plural) => count == 1 ? $"1 {singular}" : $"{count} {plural}";

    public void Dispose() => anchors.Dispose();
}
