namespace Plataforma.Taller.Dominio;

/// <summary>
/// Reglas puras de las actividades del trabajo y sus tramos (SPEC-TAL-003 §6.1 puntos 2, 3, 4 y 8, §6.4; IT-530, OC-15). Estados: pendiente → en curso ⇄ pausada → terminada; o cancelada
/// con motivo. Un técnico tiene una sola actividad corriendo (N5, recomendada): lo respalda la llave única <c>en_curso_tecnico</c> de la base.
/// </summary>
public static class Actividades
{
    public const string Diagnostico = "diagnostico";
    public const string Trabajo = "trabajo";
    public const string Retrabajo = "retrabajo";
    public const string Incidencia = "incidencia";

    public const string Pendiente = "pendiente";
    public const string EnCurso = "en_curso";
    public const string Pausada = "pausada";
    public const string Terminada = "terminada";
    public const string Cancelada = "cancelada";

    public const int DescripcionMaxima = 300;
    public const int MotivoMaximo = 300;
    public const int ObservacionesMaximas = 4000;

    public const string Iniciar = "iniciar";
    public const string Pausar = "pausar";
    public const string Terminar = "terminar";
    public const string Cancelar = "cancelar";

    /// <summary>Las clases que se crean con <c>POST …/actividades</c>; la incidencia tiene su propia ruta.</summary>
    public static readonly IReadOnlyList<string> ClasesQueSeCrean = [Diagnostico, Trabajo, Retrabajo];

    /// <summary>Crear un trabajo o un retrabajo exige además <c>tal.asignacion.administrar</c>.</summary>
    public static bool ExigeAdministrar(string clase) => clase is Trabajo or Retrabajo;

    /// <summary>Iniciar un trabajo o un retrabajo exige responsable vigente con bahía, en cualquier estado (422 <c>tal.asignacion.requerida</c>).</summary>
    public static bool ExigeResponsableConBahia(string clase) => clase is Trabajo or Retrabajo;

    /// <summary>Abierta: cuenta como «actividades-abiertas» al terminar el trabajo e impide reasignar si corre o está pausada.</summary>
    public static bool EstaAbierta(string estado) => estado is Pendiente or EnCurso or Pausada;

    /// <summary>
    /// Estados de la orden en que se inicia, pausa, termina o cancela una actividad: <c>autorizada</c>, <c>en_proceso</c> y <c>en_espera_refaccion</c>; en <c>en_diagnostico</c>, solo las de clase
    /// diagnóstico (§6.1 punto 2). Crearla se admite en los mismos.
    /// </summary>
    public static bool AdmiteEnOrden(string estadoDeOrden, string clase) =>
        estadoDeOrden is EstadosDeOrden.Autorizada or EstadosDeOrden.EnProceso or EstadosDeOrden.EnEsperaRefaccion
        || (estadoDeOrden == EstadosDeOrden.EnDiagnostico && clase == Diagnostico);

    /// <summary>¿La acción es válida desde el estado de la actividad? Iniciar también reanuda; terminar desde en curso o pausada; cancelar desde cualquiera abierta.</summary>
    public static bool AdmiteAccion(string estado, string accion) => accion switch
    {
        Iniciar => estado is Pendiente or Pausada,
        Pausar => estado == EnCurso,
        Terminar => estado is EnCurso or Pausada,
        Cancelar => EstaAbierta(estado),
        _ => false,
    };

    /// <summary>El estado al que lleva la acción.</summary>
    public static string Destino(string accion) => accion switch
    {
        Iniciar => EnCurso,
        Pausar => Pausada,
        Terminar => Terminada,
        Cancelar => Cancelada,
        _ => throw new ArgumentOutOfRangeException(nameof(accion), accion, "Acción desconocida."),
    };

    /// <summary>Fila 9: iniciar el primer trabajo pasa la orden de <c>autorizada</c> a <c>en_proceso</c>.</summary>
    public static bool PasaAEnProceso(string estadoDeOrden, string clase) => estadoDeOrden == EstadosDeOrden.Autorizada && clase is Trabajo or Retrabajo;

    /// <summary>
    /// Minutos reales: la suma de los tramos cerrados, en segundos (con sus milésimas), llevada a minutos con redondeo al más cercano y la mitad hacia arriba (§6.1 punto 8). De 10:00 a 11:30 son 90.
    /// </summary>
    public static int MinutosReales(IEnumerable<(DateTime Inicio, DateTime Fin)> tramosCerrados)
    {
        ArgumentNullException.ThrowIfNull(tramosCerrados);
        var milisegundos = tramosCerrados.Sum(t => (long)(t.Fin - t.Inicio).TotalMilliseconds);
        return (int)decimal.Round(milisegundos / 60_000m, 0, MidpointRounding.AwayFromZero);
    }

    /// <summary>¿Se traslapan dos intervalos? Un tramo abierto llega hasta <paramref name="ahora"/>. Tocarse en un extremo no es traslape.</summary>
    public static bool Traslapan(DateTime inicioA, DateTime finA, DateTime inicioB, DateTime? finB, DateTime ahora) => inicioA < (finB ?? ahora) && inicioB < finA;

    /// <summary>El estado como viaja en JSON (camelCase).</summary>
    public static string EstadoApi(string estado) => estado == EnCurso ? "enCurso" : estado;

    /// <summary>
    /// Las faltas de «terminar el trabajo» (§6.1 punto 8), todas juntas y en este orden: actividades abiertas, mano de obra sin realizar, refacciones pendientes y complementario pendiente.
    /// Las incidencias no cuentan (nacen terminadas). Vacía si cumple.
    /// </summary>
    public static IReadOnlyList<FaltaParaTerminar> FaltasParaTerminar(
        IEnumerable<(Guid Id, string Estado)> actividades, IEnumerable<(Guid Id, string Tipo, string Estado, decimal Pendiente)> lineas, bool complementarioPendiente)
    {
        ArgumentNullException.ThrowIfNull(actividades);
        ArgumentNullException.ThrowIfNull(lineas);
        var faltas = new List<FaltaParaTerminar>();
        var abiertas = actividades.Where(a => EstaAbierta(a.Estado)).Select(a => a.Id).ToList();
        if (abiertas.Count > 0)
        {
            faltas.Add(new FaltaParaTerminar("actividades-abiertas", null, abiertas));
        }

        var lista = lineas.ToList();
        var manoDeObra = lista.Where(l => l.Tipo == LineasDeOrden.ManoObra && l.Estado == AutorizacionesDelCliente.Autorizada).Select(l => l.Id).ToList();
        if (manoDeObra.Count > 0)
        {
            faltas.Add(new FaltaParaTerminar("mano-obra-sin-realizar", manoDeObra, null));
        }

        var refacciones = lista.Where(l => l.Tipo == LineasDeOrden.Refaccion && l.Estado == AutorizacionesDelCliente.Autorizada && l.Pendiente > 0m).Select(l => l.Id).ToList();
        if (refacciones.Count > 0)
        {
            faltas.Add(new FaltaParaTerminar("refaccion-pendiente", refacciones, null));
        }

        if (complementarioPendiente)
        {
            faltas.Add(new FaltaParaTerminar("complementario-pendiente", null, null));
        }

        return faltas;
    }
}

/// <summary>Una condición que impide terminar el trabajo, con las líneas o actividades que la causan.</summary>
public sealed record FaltaParaTerminar(string Condicion, IReadOnlyList<Guid>? Lineas, IReadOnlyList<Guid>? Actividades);
