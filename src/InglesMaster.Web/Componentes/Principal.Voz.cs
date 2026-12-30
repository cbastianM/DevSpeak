using InglesMaster.Core;
using Microsoft.JSInterop;

namespace InglesMaster.Web.Componentes;

/// <summary>Escuchar el texto: entero, frase por frase o una palabra.</summary>
public partial class Principal
{
    private sealed record Voz(string Id, string Nombre);

    private const double VelocidadPalabra = 0.85; // una palabra suelta se entiende mejor algo más lenta

    private List<Voz> _voces = [];
    private string? _voz;
    private double _velocidad = 1;
    private int _lectura;      // cambia al parar, para abandonar la lectura anterior
    private bool _leyendo;
    private int _frase = -1;

    private async Task PrepararVozAsync()
    {
        _voces = await _js.InvokeAsync<List<Voz>>("voces");
        _voz = _voces.FirstOrDefault(v => v.Nombre.Contains("en-US"))?.Id ?? _voces.FirstOrDefault()?.Id;
    }

    private async Task CallarAsync()
    {
        _lectura++;
        _leyendo = false;
        await _js.InvokeVoidAsync("callar");
    }

    private async Task HablarAsync(IReadOnlyList<string> partes, double factor = 1)
    {
        // Mientras se graba, la voz del equipo entraría por el micrófono.
        if (_grabando || _ocupado || partes.Count == 0)
            return;

        await CallarAsync();
        var lectura = _lectura;
        _leyendo = true;
        StateHasChanged();
        try
        {
            foreach (var parte in partes)
            {
                if (lectura != _lectura)
                    break;
                await _js.InvokeVoidAsync("hablar", parte, _voz, _velocidad * factor);
            }
        }
        catch (JSException ex)
        {
            _estado = $"No se pudo leer en voz alta: {ex.Message}";
        }

        if (lectura == _lectura)
            _leyendo = false;
        StateHasChanged();
    }

    private Task EscucharAsync(string texto) =>
        _leyendo ? CallarAsync() : HablarAsync(Sentences.Split(texto).Select(s => s.Text).ToList());

    private Task DecirFraseAsync(int indice)
    {
        var frases = Sentences.Split(_texto);
        if (frases.Count == 0 || _grabando || _ocupado)
            return Task.CompletedTask;

        _frase = indice % frases.Count;
        var frase = frases[_frase];
        _estado = $"Frase {_frase + 1} de {frases.Count}: {frase.Text}";
        return HablarAsync([frase.Text]);
    }
}
