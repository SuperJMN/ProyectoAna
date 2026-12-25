using System;
using System.IO;
using System.Threading.Tasks;
using Avalonia.Platform.Storage;
using Zafiro.Avalonia.Misc;

namespace EvaluacionesApp.Desktop.Features.DataBackup;

public sealed class StorageBackupFilePicker : IBackupFilePicker
{
    private static readonly FilePickerFileType SaveType = new("Copia de seguridad")
    {
        Patterns = ["*.json"],
        MimeTypes = ["application/json"],
        AppleUniformTypeIdentifiers = ["public.json"]
    };

    // En Android, algunos proveedores de archivos no reconocen el tipo JSON y lo mostrarían deshabilitado.
    private static readonly FilePickerFileType OpenType = new("Copia de seguridad")
    {
        Patterns = ["*.json"],
        MimeTypes = ["application/json", "application/octet-stream", "text/plain"],
        AppleUniformTypeIdentifiers = ["public.json"]
    };

    private static IStorageProvider Storage => ApplicationUtils.TopLevel()
        .GetValueOrThrow("La ventana de la aplicación no está disponible.")
        .StorageProvider;

    public async Task<string?> Save(string suggestedName, byte[] content)
    {
        using var file = await Storage.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Guardar copia de seguridad",
            SuggestedFileName = suggestedName,
            DefaultExtension = "json",
            FileTypeChoices = [SaveType]
        });

        if (file == null)
        {
            return null;
        }

        await using var stream = await file.OpenWriteAsync();
        await stream.WriteAsync(content);
        await stream.FlushAsync();
        return file.Name;
    }

    public async Task<byte[]?> Open()
    {
        var files = await Storage.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Cargar copia de seguridad",
            AllowMultiple = false,
            FileTypeFilter = [OpenType]
        });

        if (files.Count == 0)
        {
            return null;
        }

        using var file = files[0];
        await using var stream = await file.OpenReadAsync();
        using var content = new MemoryStream();
        await stream.CopyToAsync(content);
        return content.ToArray();
    }
}
