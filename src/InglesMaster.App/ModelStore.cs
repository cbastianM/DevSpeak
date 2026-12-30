using System.IO;

namespace InglesMaster.App;

/// <summary>Dónde se guardan los modelos de voz.</summary>
public static class ModelStore
{
    /// <summary>
    /// La carpeta "modelos" junto a la solución. Si la app se copió a otro sitio
    /// y no hay solución, junto al ejecutable.
    /// </summary>
    public static string Folder { get; set; } = FindFolder();

    private static string FindFolder()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "InglesMaster.slnx")))
                return Path.Combine(directory.FullName, "modelos");
        }

        return Path.Combine(AppContext.BaseDirectory, "modelos");
    }
}