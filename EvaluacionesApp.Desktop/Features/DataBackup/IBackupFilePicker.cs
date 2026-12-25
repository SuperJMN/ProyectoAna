using System.Threading.Tasks;

namespace EvaluacionesApp.Desktop.Features.DataBackup;

public interface IBackupFilePicker
{
    /// <summary>Pregunta dónde guardar y escribe el contenido. Devuelve el nombre elegido, o <c>null</c> si se cancela.</summary>
    Task<string?> Save(string suggestedName, byte[] content);

    /// <summary>Pregunta qué archivo abrir y lo lee. Devuelve <c>null</c> si se cancela.</summary>
    Task<byte[]?> Open();
}
