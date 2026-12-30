using InglesMaster.Core;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.JSInterop;

namespace InglesMaster.Web.Componentes;

/// <summary>El significado al instante de lo que se pulsa o selecciona en un texto.</summary>
public partial class Principal
{
    private sealed record Posicion(int Inicio, int Longitud);

    private GlossaryMatch? _significado; // lo que muestra la ficha
    private string _textoSignificado = "";
    private string _notaSignificado = "";

    private void CerrarSignificado() => _significado = null;

    private async Task PulsarTextoAsync(string id, string texto, MouseEventArgs e)
    {
        var p = await _js.InvokeAsync<Posicion?>("posicion", id, e.ClientX, e.ClientY);
        if (p is null || p.Inicio < 0 || p.Inicio + p.Longitud > texto.Length)
            return;

        var elegido = texto.Substring(p.Inicio, p.Longitud).Trim();
        if (elegido.Length > 0)
            Consultar(texto, texto.IndexOf(elegido, p.Inicio, StringComparison.Ordinal), elegido.Length);
        else
            Consultar(texto, p.Inicio, 0);
    }

    /// <summary>Con un simple clic solo se abre si hay algo que contar; al seleccionar se abre siempre.</summary>
    private void Consultar(string texto, int inicio, int longitud)
    {
        var encontrado = Glossary.Lookup(texto, inicio, longitud);
        if (encontrado is null || (encontrado.Meaning is null && longitud == 0))
        {
            CerrarSignificado();
            return;
        }

        _significado = encontrado;
        _textoSignificado = texto;
        _notaSignificado = "";
    }

    private void SignificadoAlRepaso()
    {
        if (_significado is not { } encontrado)
            return;

        var frase = Sentences.Split(_textoSignificado).LastOrDefault(s => s.Start <= encontrado.Start).Text ?? encontrado.Form;
        var nueva = Tarjetas.AddVocabulary(encontrado.Term, frase, encontrado.Meaning ?? "", Today, encontrado.Form);

        _almacen!.GuardarRepaso();
        _notaSignificado = nueva ? "Añadida al repaso." : "Ya estaba en el repaso.";
    }

    /// <summary>Un texto con los términos del glosario resaltados, que se pueden pulsar.</summary>
    private RenderFragment TextoConTerminos(string id, string texto, string clase) => builder =>
    {
        builder.OpenElement(0, "div");
        builder.SetKey(id + texto);
        builder.AddAttribute(1, "id", id);
        builder.AddAttribute(2, "class", $"texto {clase}");
        builder.AddAttribute(3, "onclick", EventCallback.Factory.Create<MouseEventArgs>(this, e => PulsarTextoAsync(id, texto, e)));

        var posicion = 0;
        foreach (var (inicio, longitud) in Glossary.FindTerms(texto))
        {
            builder.AddContent(4, texto[posicion..inicio]);
            builder.OpenElement(5, "span");
            builder.AddAttribute(6, "class", "termino");
            builder.AddContent(7, texto.Substring(inicio, longitud));
            builder.CloseElement();
            posicion = inicio + longitud;
        }

        builder.AddContent(8, texto[posicion..]);
        builder.CloseElement();
    };
}
