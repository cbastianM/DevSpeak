using InglesMaster.Core;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace InglesMaster.Web.Componentes;

public partial class Principal
{
    /// <summary>Una frase confirmada por el reconocedor del navegador.</summary>
    public sealed record Oido(string Texto, float Confianza);

    private const string PistaInicial = "Aquí aparecerá lo que digas al grabar.";

    private string _texto = "";
    private string _titulo = "";
    private string _subtitulo = "";
    private string _estado = "Pulsa Grabar, lee el texto en voz alta y pulsa Detener.";
    private string _pista = PistaInicial;
    private ReadingResult? _resultado;
    private int? _puntuacion;
    private bool _editando;
    private bool _grabando;
    private bool _ocupado;
    private bool _hayGrabacion;

    private void Limpiar()
    {
        _resultado = null;
        _puntuacion = null;
        _pista = PistaInicial;
        CerrarSignificado();
    }

    /// <summary>Un texto que ya no es el de una lectura ni el de una tarjeta.</summary>
    private void EscribirTexto(ChangeEventArgs e)
    {
        _texto = e.Value?.ToString() ?? "";
        Limpiar();
        _practicando = null;
        _leccion = null;
        _frase = -1;
        _titulo = "Texto propio";
        _subtitulo = "Escribe o pega cualquier texto en inglés.";
    }

    private async Task TextoNuevoAsync()
    {
        if (_ocupado || _grabando)
            return;

        await CallarAsync();
        EscribirTexto(new ChangeEventArgs { Value = "" });
        _editando = true;
    }

    private async Task GrabarAsync()
    {
        if (_ocupado)
            return;

        _ocupado = true;
        try
        {
            if (_grabando)
                await DetenerYEvaluarAsync();
            else
                await EmpezarAsync();
        }
        catch (JSException ex)
        {
            _grabando = false;
            _estado = $"Algo falló: {ex.Message}";
        }
        finally
        {
            _ocupado = false;
        }
    }

    private async Task EmpezarAsync()
    {
        if (string.IsNullOrWhiteSpace(_texto))
        {
            _estado = "Escribe o pega primero un texto en inglés.";
            return;
        }

        if (!await _js.InvokeAsync<bool>("puedeReconocer"))
        {
            _estado = "Este navegador no reconoce voz. Abre la página en Chrome o Edge.";
            return;
        }

        await CallarAsync();
        Limpiar();
        _editando = false;
        _pista = "Te escucho…";
        _resultado = ReadingEvaluator.Evaluate(_texto, [], stillReading: true);
        _grabando = true;
        _estado = "Grabando… lee el texto y pulsa Detener.";
        await _js.InvokeVoidAsync("grabar", _yo);
    }

    private static List<Word> Palabras(IEnumerable<Oido> oido) =>
        oido.SelectMany(o => Words.Split(o.Texto, o.Confianza)).ToList();

    [JSInvokable]
    public void AlOir(Oido[] frases, string provisional)
    {
        // Puede llegar después de pulsar Detener; entonces manda el resultado final.
        if (!_grabando || _ocupado)
            return;

        List<Word> oido = [.. Palabras(frases), .. Words.Split(provisional)];
        _resultado = ReadingEvaluator.Evaluate(_texto, oido, stillReading: true);
        StateHasChanged();
    }

    [JSInvokable]
    public async Task AlFallarGrabacion(string error)
    {
        await _js.InvokeAsync<Oido[]>("detener");
        _grabando = false;
        Limpiar();
        _estado = error switch
        {
            "not-allowed" or "service-not-allowed" => "No hay permiso para usar el micrófono. Actívalo en el navegador.",
            "audio-capture" => "No se encontró ningún micrófono.",
            "network" => "El reconocimiento de voz necesita internet y no pudo conectar.",
            _ => $"No se pudo reconocer la voz ({error})."
        };
        StateHasChanged();
    }

    private async Task DetenerYEvaluarAsync()
    {
        _estado = "Analizando…";
        StateHasChanged();
        var oido = Palabras(await _js.InvokeAsync<Oido[]>("detener"));
        _grabando = false;
        _hayGrabacion = await _js.InvokeAsync<bool>("hayGrabacion");

        if (oido.Count == 0)
        {
            Limpiar();
            _estado = "No entendí ninguna palabra. Revisa el micrófono.";
            return;
        }

        _resultado = ReadingEvaluator.Evaluate(_texto, oido);
        _puntuacion = _resultado.Score;
        _estado = $"Puntuación: {_resultado.Score} de 100.{AnotarLectura(_resultado.Score)}{ActualizarRepaso(_texto, _resultado)}";
    }

    private async Task ReproducirAsync() => await _js.InvokeVoidAsync("reproducir");

    private async Task PulsarPalabraAsync(WordResult palabra, int posicion)
    {
        Consultar(_texto, posicion + 1, 0);
        if (palabra.Status == WordStatus.Wrong)
            _estado = $"«{palabra.Word}»: se entendió «{palabra.Heard}».";
        await HablarAsync([palabra.Word], VelocidadPalabra);
    }

    private static string Clase(WordStatus estado) => estado switch
    {
        WordStatus.Correct => "bien",
        WordStatus.Doubtful => "dudosa",
        WordStatus.Pending => "pendiente",
        WordStatus.Missing => "falta",
        _ => "mal"
    };

    private static string Aviso(WordResult palabra) => palabra.Status switch
    {
        WordStatus.Correct => "Bien",
        WordStatus.Doubtful => "Se entendió, pero con poca seguridad",
        WordStatus.Wrong => $"Se entendió «{palabra.Heard}»",
        WordStatus.Pending => "Todavía sin leer",
        _ => "No se oyó"
    };

    /// <summary>El texto leído, con cada palabra del color de su resultado.</summary>
    private RenderFragment TextoEvaluado(ReadingResult resultado) => builder =>
    {
        var texto = _texto;
        var posicion = 0;
        var terminos = Glossary.FindTerms(texto);
        bool DentroDeTermino(int i) => terminos.Any(t => t.Start < i && t.Start + t.Length > i);

        foreach (var palabra in resultado.Words)
        {
            // Las palabras vienen en orden, así que se localizan una detrás de otra.
            var inicio = Math.Max(posicion, texto.IndexOf(palabra.Word, posicion, StringComparison.Ordinal));
            var fin = inicio + palabra.Word.Length;

            builder.OpenElement(0, "span");
            builder.AddAttribute(1, "class", terminos.Any(t => t.Start < posicion && t.Start + t.Length > posicion) ? "termino" : null);
            builder.AddContent(2, texto[posicion..inicio]);
            builder.CloseElement();

            builder.OpenElement(3, "button");
            builder.AddAttribute(4, "class", $"palabra {Clase(palabra.Status)}{(DentroDeTermino(fin) ? " termino" : "")}");
            builder.AddAttribute(5, "title", Aviso(palabra));
            builder.AddAttribute(6, "onclick", EventCallback.Factory.Create(this, () => PulsarPalabraAsync(palabra, inicio)));
            builder.AddContent(7, palabra.Word);
            builder.CloseElement();

            posicion = fin;
        }

        builder.AddContent(8, texto[Math.Min(posicion, texto.Length)..]);
    };
}
