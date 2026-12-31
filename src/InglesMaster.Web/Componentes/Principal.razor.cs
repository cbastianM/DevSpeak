using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace InglesMaster.Web.Componentes;

/// <summary>La pantalla entera. Las partes siguen la misma división que la app de Windows.</summary>
public partial class Principal
{
    public sealed record Usuario(string Uid, string Nombre);

    private enum Pestana { Practicar, Calendario, Repasar, Configuracion }

    [Inject] private IJSRuntime JS { get; set; } = null!;

    private IJSObjectReference _js = null!;
    private DotNetObjectReference<Principal>? _yo;
    private Usuario? _usuario;
    private Almacen? _almacen;
    private Pestana _pestana;
    private bool _listo;
    private string? _fallo;
    private string? _avisoIngreso;

    private static DateOnly Today => DateOnly.FromDateTime(DateTime.Now);

    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (!firstRender)
            return;

        try
        {
            _js = await JS.InvokeAsync<IJSObjectReference>("import", "./js/devspeak.js");
            _yo = DotNetObjectReference.Create(this);
            await _js.InvokeVoidAsync("iniciar", _yo);
        }
        catch (JSException ex)
        {
            _fallo = $"No se pudo conectar. Revisa tu internet. ({ex.Message})";
            StateHasChanged();
        }
    }

    [JSInvokable]
    public async Task AlCambiarUsuario(Usuario? usuario)
    {
        _listo = true;
        var mismo = usuario is not null && usuario.Uid == _usuario?.Uid;
        _usuario = usuario;
        if (mismo)
            return;

        _almacen = null;
        StateHasChanged();

        if (usuario is not null)
        {
            try
            {
                _almacen = await Almacen.CargarAsync(_js, usuario.Uid, Today);
                _almacen.Cambio += StateHasChanged;
                await PrepararVozAsync();
                PrepararPlan();
            }
            catch (JSException ex)
            {
                _almacen = null;
                _fallo = ex.Message.Contains("sin-inscripcion")
                    ? "Tu cuenta no está inscrita en el curso de GeoPractica. Pide al docente que te inscriba."
                    : $"No se pudo cargar tu progreso. No se ha cambiado nada. ({ex.Message})";
            }
        }

        StateHasChanged();
    }

    private async Task EntrarAsync()
    {
        _avisoIngreso = null;
        var error = await _js.InvokeAsync<string?>("entrar");
        _avisoIngreso = error switch
        {
            null or "auth/popup-closed-by-user" or "auth/cancelled-popup-request" => null,
            "auth/popup-blocked" => "El navegador bloqueó la ventana de Google. Permite las ventanas emergentes.",
            "auth/unauthorized-domain" => "Esta página no está autorizada para iniciar sesión en el curso. Avisa al docente.",
            _ => $"No se pudo entrar ({error})."
        };
    }

    private async Task SalirAsync()
    {
        await CallarAsync();
        await _js.InvokeVoidAsync("salir");
    }

    private string Activa(Pestana pestana) => _pestana == pestana ? "activa" : "";

    private void Ir(Pestana pestana)
    {
        CerrarSignificado();
        _notaPlan = "";
        // La configuración siempre se abre con el plan guardado, no con cambios a medias.
        if (pestana == Pestana.Configuracion)
            CargarFormulario();
        _pestana = pestana;
    }

    public void Dispose()
    {
        if (_almacen is not null)
            _almacen.Cambio -= StateHasChanged;
        _yo?.Dispose();
    }
}
