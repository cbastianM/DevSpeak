using System.Globalization;
using InglesMaster.Core;
using Microsoft.AspNetCore.Components;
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
    private DateOnly _desde;     // fecha y días elegidos para recalcular el plan
    private int _dias;
    private string _notaPlan = "";
    private string _nivel = "";      // nivel actual y nivel deseado, elegidos en el formulario
    private string _meta = "";
    private IReadOnlyList<Lesson> _lecciones = [];

    private static readonly (DayOfWeek Dia, string Nombre)[] DiasSemana =
    [
        (DayOfWeek.Monday, "Lun"), (DayOfWeek.Tuesday, "Mar"), (DayOfWeek.Wednesday, "Mié"),
        (DayOfWeek.Thursday, "Jue"), (DayOfWeek.Friday, "Vie"), (DayOfWeek.Saturday, "Sáb"), (DayOfWeek.Sunday, "Dom")
    ];

    private PlanProgress Avance => _almacen!.Progreso;

    private bool SinNivel => _almacen!.Plan.From is null;

    private IEnumerable<string> Metas =>
        StudyPlan.Levels.SkipWhile(nivel => _nivel.Length > 0 && nivel != _nivel);

    private bool PuedeCalcular => _dias != 0 && _nivel.Length > 0 && _meta.Length > 0;

    private CalendarDay DiaElegido => _calendario.Day(_elegido, Avance.Score);

    private void PrepararPlan()
    {
        var plan = _almacen!.Plan;
        _desde = Today;
        _dias = plan.Days;
        _nivel = plan.From ?? "";
        _meta = plan.To ?? "";
        _notaPlan = "";
        _lecciones = plan.Lessons();
        _calendario = new StudyCalendar(plan, _lecciones);
        ElegirDia(Today < _calendario.Start ? _calendario.Start : Today); // un plan futuro se abre en su primer día

        // Sin saber su nivel no hay plan: primero se pregunta.
        if (SinNivel)
            _pestana = Pestana.Calendario;
        else
            AbrirPendiente();
    }

    // Se abre lo más atrasado; si se va al día, lo de hoy.
    private void AbrirPendiente()
    {
        var pendiente = _lecciones
            .Where((leccion, i) => _calendario.DateOf(i) <= Today && !Avance.IsCompleted(leccion))
            .FirstOrDefault();
        var abrir = pendiente ?? _calendario.Day(Today, Avance.Score).Lesson
            ?? _lecciones.FirstOrDefault(l => !Avance.IsCompleted(l)) ?? _lecciones[0];
        AbrirLeccion(abrir, PrimeraPendiente(abrir));
    }

    private void ElegirDia(DateOnly fecha)
    {
        _elegido = fecha;
        _notaVocabulario = "";
        // Se ve la semana anterior (si ya es parte del plan), la elegida y las siguientes.
        var anterior = StudyCalendar.MondayOf(fecha).AddDays(-7);
        _pagina = anterior < StudyCalendar.MondayOf(_calendario.First) ? StudyCalendar.MondayOf(fecha) : anterior;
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
        _subtitulo = $"{leccion.Topic} · Nivel {leccion.Level} · {leccion.Focus}";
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

    // El plan nuevo: los niveles y días elegidos, desde la fecha elegida, solo con lo que falta.
    private PlanSettings PlanNuevo()
    {
        // Se acota la fecha: al escribirla a mano puede pasar por años imposibles.
        var minimo = Today.AddYears(-1);
        var maximo = Today.AddYears(2);
        var desde = _desde < minimo ? minimo : _desde > maximo ? maximo : _desde;

        return new PlanSettings(desde, _dias, From: _nivel, To: _meta)
            .WithDone(StudyPlan.Lessons.Where(Avance.IsCompleted).Select(l => l.Id));
    }

    private string VistaPrevia
    {
        get
        {
            if (_nivel.Length == 0 || _meta.Length == 0)
                return "Elige tu nivel actual y al que quieres llegar.";
            if (_dias == 0)
                return "Marca al menos un día de estudio.";

            var plan = PlanNuevo();
            var lecturas = plan.Lessons();
            var faltan = lecturas.Count(l => !Avance.IsCompleted(l));
            if (faltan == 0)
                return "Ya completaste todas las lecturas de esos niveles.";

            var fin = new StudyCalendar(plan, lecturas).End;
            return $"De {_nivel} a {_meta}: te faltan {faltan} lecturas y las terminarías el {FechaLarga(fin)}.";
        }
    }

    private static string FechaLarga(DateOnly fecha) => fecha.ToString("d 'de' MMMM 'de' yyyy", Spanish);

    private void MarcarDia(DayOfWeek dia, ChangeEventArgs e)
    {
        _dias = e.Value is true ? _dias | PlanSettings.Bit(dia) : _dias & ~PlanSettings.Bit(dia);
        _notaPlan = "";
    }

    private void ElegirNivel(ChangeEventArgs e)
    {
        _nivel = e.Value?.ToString() ?? "";
        if (_meta.Length > 0 && !Metas.Contains(_meta))
            _meta = _nivel; // la meta no puede quedar por debajo del nivel actual
        _notaPlan = "";
    }

    private void RecalcularFechas()
    {
        if (!PuedeCalcular)
            return;

        var nuevo = SinNivel;
        var plan = PlanNuevo();
        _desde = plan.Start;
        _almacen!.GuardarPlan(plan);
        _lecciones = plan.Lessons();
        _calendario = new StudyCalendar(plan, _lecciones);
        ElegirDia(plan.Start);
        if (!_grabando && !_ocupado)
            AbrirPendiente();
        _notaPlan = nuevo ? "Tu plan está listo." : "Plan recalculado. Tus puntuaciones se conservan.";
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
