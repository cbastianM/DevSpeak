using InglesMaster.Core;
using Microsoft.JSInterop;

namespace InglesMaster.Web;

/// <summary>Lo que se guarda de cada estudiante, tal como lo escribe InglesMaster.Core.</summary>
public sealed record DatosGuardados(string? Progreso, string? Repaso, string? Inicio);

/// <summary>
/// El progreso del estudiante que ha entrado. Core lee y escribe archivos, así que se usan los archivos
/// en memoria del navegador y su contenido se copia a Firestore.
/// </summary>
public sealed class Almacen
{
    private readonly IJSObjectReference _js;
    private readonly string _progreso, _repaso, _inicio;

    private Almacen(IJSObjectReference js, string carpeta)
    {
        _js = js;
        _progreso = Path.Combine(carpeta, "progreso.json");
        _repaso = Path.Combine(carpeta, "repaso.json");
        _inicio = Path.Combine(carpeta, "calendario.json");
    }

    public PlanProgress Progreso { get; private set; } = null!;
    public ReviewDeck Repaso { get; private set; } = null!;
    public DateOnly Inicio { get; private set; }

    /// <summary>Texto para mostrar mientras se guarda o si no se pudo.</summary>
    public string Estado { get; private set; } = "";

    public event Action? Cambio;

    public static async Task<Almacen> CargarAsync(IJSObjectReference js, string uid, DateOnly hoy)
    {
        var datos = await js.InvokeAsync<DatosGuardados?>("cargar");
        var almacen = new Almacen(js, Path.Combine(Path.GetTempPath(), "devspeak", uid));
        Directory.CreateDirectory(Path.GetDirectoryName(almacen._progreso)!);

        Escribir(almacen._progreso, datos?.Progreso);
        Escribir(almacen._repaso, datos?.Repaso);
        Escribir(almacen._inicio, datos?.Inicio);

        almacen.Progreso = PlanProgress.Load(almacen._progreso);
        almacen.Repaso = ReviewDeck.Load(almacen._repaso);
        var inicio = PlanStart.Load(almacen._inicio);
        almacen.Inicio = inicio ?? StudyCalendar.MondayOf(hoy);
        if (inicio is null)
            almacen.GuardarInicio(almacen.Inicio);

        return almacen;
    }

    private static void Escribir(string ruta, string? contenido)
    {
        if (contenido is null)
            File.Delete(ruta);
        else
            File.WriteAllText(ruta, contenido);
    }

    public void GuardarProgreso()
    {
        Progreso.Save();
        _ = SincronizarAsync();
    }

    public void GuardarRepaso()
    {
        Repaso.Save();
        _ = SincronizarAsync();
    }

    public void GuardarInicio(DateOnly inicio)
    {
        Inicio = inicio;
        PlanStart.Save(_inicio, inicio);
        _ = SincronizarAsync();
    }

    private async Task SincronizarAsync()
    {
        static string? Leer(string ruta) => File.Exists(ruta) ? File.ReadAllText(ruta) : null;

        Estado = "Guardando…";
        Cambio?.Invoke();
        try
        {
            var pendientes = await _js.InvokeAsync<int>("guardar",
                new DatosGuardados(Leer(_progreso), Leer(_repaso), Leer(_inicio)));
            if (pendientes == 0)
                Estado = "Progreso guardado";
        }
        catch (JSException)
        {
            Estado = "⚠ No se pudo guardar. Revisa tu conexión.";
        }

        Cambio?.Invoke();
    }
}
