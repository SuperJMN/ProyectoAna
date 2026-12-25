using System.Threading.Tasks;
using EvaluacionesApp.Desktop.Dynamic;
using EvaluacionesApp.Desktop.Persistence;

namespace EvaluacionesApp.Desktop.Services;

/// <summary>Copias de seguridad que el usuario guarda fuera de la aplicación.</summary>
public class BackupService
{
    private readonly IDynamicSchoolStore store;
    private readonly PersistenceService persistence;

    public BackupService(IDynamicSchoolStore store, PersistenceService persistence)
    {
        this.store = store;
        this.persistence = persistence;
    }

    public byte[] Create() => PersistenceService.CreateBackup(store.Root.ToDomain());

    /// <summary>
    /// Sustituye todos los datos por los de la copia. Devuelve la ruta donde quedan los anteriores.
    /// </summary>
    public async Task<string?> Restore(Root backup)
    {
        await store.SaveAsync();
        var previousData = await persistence.KeepCopyBeforeRestore();

        store.Root.ReplaceWith(backup);
        await store.SaveAsync();
        return previousData;
    }
}
