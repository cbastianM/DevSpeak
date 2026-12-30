using InglesMaster.Core;
using Microsoft.AspNetCore.Components;

namespace InglesMaster.Web.Componentes;

/// <summary>La pestaña de repaso de las palabras falladas.</summary>
public partial class Principal
{
    private ReviewCard? _tarjeta;     // la elegida en la lista
    private ReviewCard? _practicando; // la tarjeta cuya frase se está leyendo

    private ReviewDeck Tarjetas => _almacen!.Repaso;

    private ReviewCard? TarjetaVisible
    {
        get
        {
            var hoy = Tarjetas.Due(Today);
            return _tarjeta is not null && hoy.Contains(_tarjeta) ? _tarjeta : hoy.FirstOrDefault();
        }
    }

    private string TituloRepaso
    {
        get
        {
            var hoy = Tarjetas.Due(Today).Count;
            return hoy == 0 ? "Repasar" : $"Repasar ({hoy})";
        }
    }

    private string ResumenRepaso
    {
        get
        {
            var hoy = Tarjetas.Due(Today).Count;
            return Tarjetas.Cards.Count == 0
                ? "Todavía no hay palabras. Las que falles al leer aparecerán aquí."
                : hoy == 0
                    ? $"No toca repasar nada hoy. El próximo repaso es el {Tarjetas.Cards.Min(c => c.Due):d}."
                    : $"Para hoy: {hoy}. Guardadas en total: {Tarjetas.Cards.Count}.";
        }
    }

    /// <summary>Califica la práctica y guarda los fallos de una lectura. Devuelve el aviso para la pantalla.</summary>
    private string ActualizarRepaso(string texto, ReadingResult resultado)
    {
        var nota = "";
        var practicada = _practicando;
        _practicando = null;

        if (practicada is not null)
        {
            if (resultado.Said(practicada.SpokenForm()))
            {
                practicada.Pass(Today);
                nota = $" «{practicada.Word}» bien: vuelve el {practicada.Due:d}.";
            }
            else
            {
                practicada.Fail(Today);
                nota = $" «{practicada.Word}» todavía no: sigue en el repaso de hoy.";
            }
        }

        var practicadas = Words.Split(practicada?.SpokenForm() ?? "").Select(w => w.Key).ToHashSet();
        var fallos = Failures.Find(texto, resultado)
            .Where(f => !practicadas.Contains(Words.Normalize(f.Word)))
            .ToList();

        foreach (var fallo in fallos)
            Tarjetas.AddFailure(fallo, Today);

        if (fallos.Count > 0)
            nota += $" Para repasar: {string.Join(", ", fallos.Select(f => f.Word))}.";

        if (practicada is not null || fallos.Count > 0)
            _almacen!.GuardarRepaso();

        return nota;
    }

    private void ElegirTarjeta(ReviewCard tarjeta)
    {
        CerrarSignificado();
        _tarjeta = tarjeta;
    }

    private void CambiarSignificado(ReviewCard tarjeta, ChangeEventArgs e)
    {
        tarjeta.Meaning = e.Value?.ToString() ?? "";
        _almacen!.GuardarRepaso();
    }

    private async Task PracticarTarjetaAsync(ReviewCard tarjeta)
    {
        Ir(Pestana.Practicar);
        if (_ocupado || _grabando)
        {
            _estado = "Termina primero la grabación actual.";
            return;
        }

        await CallarAsync();
        _texto = tarjeta.Sentence;
        Limpiar();
        _editando = false;
        _leccion = null;
        _frase = -1;
        _titulo = $"Repaso: {tarjeta.Word}";
        _subtitulo = tarjeta.Meaning;
        _practicando = tarjeta;
        _estado = $"Practica «{tarjeta.Word}»: pulsa Grabar y lee la frase.";
    }

    private void YaLaSe(ReviewCard tarjeta)
    {
        tarjeta.Pass(Today);
        _almacen!.GuardarRepaso();
    }

    private void Quitar(ReviewCard tarjeta)
    {
        if (_practicando == tarjeta)
            _practicando = null;

        Tarjetas.Remove(tarjeta);
        _almacen!.GuardarRepaso();
    }
}
