using System.Text;
using Plataforma.Compartido;

namespace Plataforma.Taller.Dominio;

/// <summary>Los doce estados de la orden de servicio, como se guardan (SPEC-TAL-001, tabla B). «Sin estado» es la orden que todavía no existe.</summary>
public static class EstadosDeOrden
{
    public const string Recibida = "recibida";
    public const string EnDiagnostico = "en_diagnostico";
    public const string Presupuestada = "presupuestada";
    public const string Autorizada = "autorizada";
    public const string Rechazada = "rechazada";
    public const string EnEsperaRefaccion = "en_espera_refaccion";
    public const string EnProceso = "en_proceso";
    public const string EnControlCalidad = "en_control_calidad";
    public const string Terminada = "terminada";
    public const string ListaEntrega = "lista_entrega";
    public const string Entregada = "entregada";
    public const string Cancelada = "cancelada";

    public static IReadOnlyList<string> Todos { get; } =
        [Recibida, EnDiagnostico, Presupuestada, Autorizada, Rechazada, EnEsperaRefaccion, EnProceso, EnControlCalidad, Terminada, ListaEntrega, Entregada, Cancelada];

    /// <summary>Finales: no se reabren; un regreso es una orden nueva.</summary>
    public static bool EsFinal(string estado) => estado is Entregada or Cancelada;

    /// <summary>Asignar técnicos se admite en los estados abiertos hasta <c>en_control_calidad</c>, incluido (SPEC-TAL-003 §6.1 punto 2).</summary>
    public static bool AdmiteAsignacion(string estado) =>
        estado is Recibida or EnDiagnostico or Presupuestada or Autorizada or Rechazada or EnEsperaRefaccion or EnProceso or EnControlCalidad;

    /// <summary>El valor de enumerado como viaja en la API: <c>en_diagnostico</c> es <c>enDiagnostico</c>.</summary>
    public static string ACamelCase(string estado)
    {
        var resultado = new StringBuilder(estado.Length);
        var mayuscula = false;
        foreach (var c in estado)
        {
            if (c == '_')
            {
                mayuscula = true;
            }
            else
            {
                resultado.Append(mayuscula ? char.ToUpperInvariant(c) : c);
                mayuscula = false;
            }
        }

        return resultado.ToString();
    }
}

/// <summary>
/// La tabla B de SPEC-TAL-001: los pares (de, a) permitidos. Son 21 filas que, con la fila 19 abierta en sus cuatro orígenes, dan 24 pares. Las condiciones de cada fila
/// (BR-TAL-*) y el permiso de quien la dispara los agrega la iteración que la usa; aquí solo vive qué cambio de estado existe.
/// </summary>
public static class TransicionesDeOrden
{
    private static readonly HashSet<(string? De, string A)> Pares =
    [
        (null, EstadosDeOrden.Recibida), // 1
        (EstadosDeOrden.Recibida, EstadosDeOrden.EnDiagnostico), // 2
        (EstadosDeOrden.EnDiagnostico, EstadosDeOrden.Presupuestada), // 3
        (EstadosDeOrden.Recibida, EstadosDeOrden.Presupuestada), // 4
        (EstadosDeOrden.Presupuestada, EstadosDeOrden.Autorizada), // 5
        (EstadosDeOrden.Presupuestada, EstadosDeOrden.Rechazada), // 6
        (EstadosDeOrden.Rechazada, EstadosDeOrden.Presupuestada), // 7
        (EstadosDeOrden.Autorizada, EstadosDeOrden.EnEsperaRefaccion), // 8
        (EstadosDeOrden.Autorizada, EstadosDeOrden.EnProceso), // 9
        (EstadosDeOrden.EnProceso, EstadosDeOrden.EnEsperaRefaccion), // 10
        (EstadosDeOrden.EnEsperaRefaccion, EstadosDeOrden.EnProceso), // 11
        (EstadosDeOrden.EnProceso, EstadosDeOrden.EnControlCalidad), // 12
        (EstadosDeOrden.EnControlCalidad, EstadosDeOrden.EnProceso), // 13
        (EstadosDeOrden.EnControlCalidad, EstadosDeOrden.Terminada), // 14
        (EstadosDeOrden.Rechazada, EstadosDeOrden.Terminada), // 15
        (EstadosDeOrden.Terminada, EstadosDeOrden.ListaEntrega), // 16
        (EstadosDeOrden.ListaEntrega, EstadosDeOrden.Terminada), // 17
        (EstadosDeOrden.ListaEntrega, EstadosDeOrden.Entregada), // 18
        (EstadosDeOrden.Recibida, EstadosDeOrden.Cancelada), // 19
        (EstadosDeOrden.EnDiagnostico, EstadosDeOrden.Cancelada), // 19
        (EstadosDeOrden.Presupuestada, EstadosDeOrden.Cancelada), // 19
        (EstadosDeOrden.Autorizada, EstadosDeOrden.Cancelada), // 19
        (EstadosDeOrden.EnEsperaRefaccion, EstadosDeOrden.Cancelada), // 20
        (EstadosDeOrden.EnProceso, EstadosDeOrden.Cancelada), // 21
    ];

    public static int Cantidad => Pares.Count;

    public static bool Existe(string? de, string a) => Pares.Contains((de, a));
}

/// <summary>Con quién, cuándo y por qué se cambia el estado; es lo que queda en el renglón de <c>tal_orden_evento</c>.</summary>
/// <param name="UsuarioId">Quien lo hace; nulo cuando lo hace el sistema (filas 8, 10, 11, 16 y 17).</param>
/// <param name="DispositivoId">La PC desde donde se hace; nulo si lo hace el sistema.</param>
/// <param name="Momento">Hora del servidor, en tiempo universal y truncada a milisegundos.</param>
/// <param name="Nota">Texto libre de hasta 500 caracteres.</param>
/// <param name="Detalle">JSON con identificadores y cantidades, sin importes ni datos personales (modelo común D).</param>
/// <param name="AutorizacionId">La autorización de CORE que respalda el cambio, si la hubo.</param>
public sealed record ContextoDeCambio(Guid? UsuarioId, Guid? DispositivoId, DateTime Momento, string? Nota = null, string? Detalle = null, Guid? AutorizacionId = null);

/// <summary>Un renglón nuevo de <c>tal_orden_evento</c>: toda operación sobre la orden deja uno, cambie o no el estado.</summary>
public sealed record EventoDeOrden(
    int Numero, string Accion, string? EstadoAnterior, string? EstadoNuevo, Guid? UsuarioId, Guid? DispositivoId, DateTime Momento, string? Nota, string? Detalle, Guid? AutorizacionId);

/// <summary>
/// La orden de servicio, en lo que toca a su estado. <see cref="CambiarEstado"/> es el único punto del dominio que asigna <see cref="Estado"/> y <see cref="EstadoDesde"/> y
/// que agrega el renglón de bitácora (SPEC-TAL-001, modelo común B); ningún otro código lo hace. Dos cambios en una transacción dejan dos renglones, en orden.
/// </summary>
public sealed class Orden
{
    private readonly List<EventoDeOrden> _eventos = [];
    private int _ultimoNumero;

    private Orden(string? estado, DateTime? estadoDesde, int ultimoNumeroDeEvento)
    {
        Estado = estado;
        EstadoDesde = estadoDesde;
        _ultimoNumero = ultimoNumeroDeEvento;
    }

    /// <summary>Estado actual; nulo mientras la orden no se ha abierto.</summary>
    public string? Estado { get; private set; }

    public DateTime? EstadoDesde { get; private set; }

    /// <summary>Los renglones de bitácora que este objeto agregó y que quien guarda debe insertar, en orden.</summary>
    public IReadOnlyList<EventoDeOrden> Eventos => _eventos;

    /// <summary>Una orden que todavía no existe: el único cambio posible es abrirla (fila 1).</summary>
    public static Orden Nueva() => new(null, null, 0);

    /// <summary>Reconstruye la orden con lo guardado (ya bloqueada con <c>FOR UPDATE</c>, modelo común E).</summary>
    public static Orden Rehidratar(string estado, DateTime estadoDesde, int ultimoNumeroDeEvento)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(estado);
        return new Orden(estado, estadoDesde, ultimoNumeroDeEvento);
    }

    /// <summary>
    /// Valida el cambio contra la tabla B, escribe estado y estado_desde y agrega el renglón de bitácora. Fuera de la tabla devuelve <c>tal.orden.transicion_invalida</c> y
    /// no cambia nada.
    /// </summary>
    public Resultado CambiarEstado(string destino, string accion, ContextoDeCambio contexto)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(destino);
        ArgumentException.ThrowIfNullOrWhiteSpace(accion);
        ArgumentNullException.ThrowIfNull(contexto);

        if (!TransicionesDeOrden.Existe(Estado, destino))
        {
            return Resultado.Fallo(ErroresTaller.TransicionInvalida(Estado, destino));
        }

        var anterior = Estado;
        Estado = destino;
        EstadoDesde = contexto.Momento;
        _eventos.Add(new EventoDeOrden(++_ultimoNumero, accion, anterior, destino, contexto.UsuarioId, contexto.DispositivoId, contexto.Momento, contexto.Nota, contexto.Detalle, contexto.AutorizacionId));
        return Resultado.Correcto();
    }

    /// <summary>Un renglón de bitácora que no cambia el estado (por ejemplo, editar la recepción).</summary>
    public void Registrar(string accion, ContextoDeCambio contexto)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(accion);
        ArgumentNullException.ThrowIfNull(contexto);
        _eventos.Add(new EventoDeOrden(++_ultimoNumero, accion, null, null, contexto.UsuarioId, contexto.DispositivoId, contexto.Momento, contexto.Nota, contexto.Detalle, contexto.AutorizacionId));
    }
}
