using System.Globalization;
using InglesMaster.Core;
using Microsoft.JSInterop;

namespace InglesMaster.Web.Componentes;

/// <summary>El calendario del plan, la lectura de cada día y la práctica por partes.</summary>
public partial class Principal
{
    private sealed record Casilla(DateOnly Fecha, string Numero, string Titulo, string Marca, string Clases, string? Aviso);

    private static readonly CultureInfo Spanish = CultureInfo.GetCultureInfo("es-ES");

    private const int SemanasVisibles = 5;

    private StudyCalendar _calendario = null!;
    private DateOnly _pagina;    // lunes de la primera semana que se ve
    private DateOnly _elegido;   // día elegido en el calendario
    private Lesson? _leccion;    // la lectura que está en el editor, si no se ha cambiado
    private int _parte;
    private string _notaVocabulario = "";

    private PlanProgress Avance => _almacen!.Progreso;

    private CalendarDay DiaElegido => _calendario.Day(_elegido, Avance.Score);

    private void PrepararPlan()
    {
        _calendario = new StudyCalendar(_almacen!.Inicio, StudyPlan.Lessons);
        ElegirDia(Today);

        // Se abre lo más atrasado; si se va al día, lo de hoy.
        var pendiente = StudyPlan.Lessons
            .Where((leccion, i) => _calendario.DateOf(i) <= Today && !Avance.IsCompleted(leccion))
            .FirstOrDefault();
        var abrir = pendiente ?? _calendario.Day(Today, Avance.Score).Lesson ?? StudyPlan.Lessons[0];
        AbrirLeccion(abrir, PrimeraPendiente(abrir));
    }

    private void ElegirDia(DateOnly fecha)
    {
        _elegido = fecha;
        _notaVocabulario = "";
        // Se ve la semana anterior (si ya es parte del plan), la elegida y las siguientes.
        var anterior = StudyCalendar.MondayOf(fecha).AddDays(-7);
        _pagina = anterior < _calendario.Start ? StudyCalendar.MondayOf(fecha) : anterior;
    }

    private string TituloMes
    {
        get
        {
            var desde = _pagina.ToString("MMMM yyyy", Spanish);
            var hasta = _pagina.AddDays(SemanasVisibles * 7 - 1).ToString("MMMM yyyy", Spanish);
            var titulo = desde == hasta ? desde : $"{desde} – {hasta}";
            return char.ToUpper(titulo[0], Spanish) + titulo[1..];
        }
    }

    private IEnumerable<Casilla> Casillas =>
        Enumerable.Range(0, SemanasVisibles * 7).Select(i => CasillaDe(_pagina.AddDays(i)));

    private Casilla CasillaDe(DateOnly fecha)
    {
        var dia = _calendario.Day(fecha, Avance.Score);
        var titulo = "";
        var marca = "";
        var clases = "casilla";

        if (dia.Lesson is { } leccion)
        {
            titulo = dia.IsReview ? $"↻ {leccion.Title}" : leccion.Title;
            clases += dia.IsReview ? " repaso" : " lectura";

            if (!dia.IsReview)
            {
                if (Avance.IsCompleted(leccion))
                {
                    marca = "✓";
                    clases += " hecha";
                }
                else if (Avance.IsStarted(leccion))
                    marca = $"{Avance.PassedParts(leccion)}/{leccion.Parts.Count}";
                else if (fecha < Today)
                    marca = "!";
            }
        }

        if (fecha == _elegido)
            clases += " elegida";
        else if (fecha == Today)
            clases += " hoy";
        else if (fecha < Today)
            clases += " pasada";

        // El nombre del mes aparece en la primera casilla y cada día 1.
        var numero = fecha == _pagina || fecha.Day == 1 ? fecha.ToString("d MMM", Spanish) : fecha.Day.ToString();

        return new Casilla(fecha, numero, titulo, marca, clases,
            dia.Lesson is null ? null : $"{dia.Lesson.Title} · doble clic para practicar");
    }

    private void PulsarDia(DateOnly fecha)
    {
        CerrarSignificado();
        _elegido = fecha;
        _notaVocabulario = "";
    }

    private int PrimeraPendiente(Lesson leccion)
    {
        for (var i = 0; i < leccion.Parts.Count; i++)
        {
            if (Avance.Get(leccion.PartId(i))?.Passed != true)
                return i;
        }

        return 0;
    }

    private void AbrirLeccion(Lesson leccion, int parte)
    {
        _texto = leccion.Parts[parte];
        Limpiar();
        _editando = false;
        _practicando = null;
        _frase = -1;
        _leccion = leccion;
        _parte = parte;
        _titulo = leccion.Title;
        _subtitulo = $"Semana {leccion.Week}, día {leccion.Day} · Nivel {leccion.Level} · {leccion.Focus}";
    }

    private async Task CambiarParteAsync(int paso)
    {
        if (_leccion is null || _ocupado || _grabando)
            return;

        await CallarAsync();
        AbrirLeccion(_leccion, Math.Clamp(_parte + paso, 0, _leccion.Parts.Count - 1));
        _estado = "Escúchala primero y después pulsa Grabar.";
    }

    /// <summary>Guarda la puntuación si se estaba leyendo una parte del plan. Devuelve el aviso.</summary>
    private string AnotarLectura(int puntos)
    {
        if (_leccion is null)
            return "";

        Avance.Record(_leccion.PartId(_parte), puntos, Today);
        _almacen!.GuardarProgreso();

        if (Avance.IsCompleted(_leccion))
            return " Lectura completada.";

        return puntos >= LessonProgress.PassingScore
            ? " Parte superada: sigue con la siguiente."
            : $" Para superar la parte necesitas {LessonProgress.PassingScore} puntos.";
    }

    private void CambiarPagina(int paso) => _pagina = _pagina.AddDays(paso * SemanasVisibles * 7);

    private async Task EmpezarEstaSemanaAsync()
    {
        if (!await _js.InvokeAsync<bool>("confirmar",
                "La primera lectura pasará al lunes de esta semana. Tus puntuaciones se conservan. ¿Cambiar la fecha?"))
            return;

        _almacen!.GuardarInicio(StudyCalendar.MondayOf(Today));
        _calendario = new StudyCalendar(_almacen.Inicio, StudyPlan.Lessons);
        ElegirDia(Today);
    }

    private async Task PracticarElegidaAsync()
    {
        if (DiaElegido.Lesson is not { } leccion)
            return;

        Ir(Pestana.Practicar);
        if (_ocupado || _grabando)
        {
            _estado = "Termina primero la grabación actual.";
            return;
        }

        await CallarAsync();
        AbrirLeccion(leccion, PrimeraPendiente(leccion));
        _estado = "Escúchala primero y después pulsa Grabar.";
    }

    private void VocabularioAlRepaso()
    {
        if (DiaElegido.Lesson is not { } leccion)
            return;

        var nuevas = leccion.Vocabulary.Count(item =>
            Tarjetas.AddVocabulary(item.Term, leccion.SentenceWith(item.Term), item.Meaning, Today));

        _almacen!.GuardarRepaso();
        _notaVocabulario = nuevas == 0
            ? "Este vocabulario ya estaba en el repaso."
            : $"Términos añadidos al repaso: {nuevas}.";
    }
}
