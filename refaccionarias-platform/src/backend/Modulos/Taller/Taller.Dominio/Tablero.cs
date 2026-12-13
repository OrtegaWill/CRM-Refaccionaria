namespace Plataforma.Taller.Dominio;

/// <summary>
/// Reglas puras del tablero y del expediente (SPEC-TAL-001 §6.1 punto 4 «Tablero» y «Expediente»; IT-575, OC-20). El tablero es una consulta: no captura datos (FR-TAL-045) y no juzga
/// con umbrales inventados; «lleva N días» se muestra (DEC-265 D3).
/// </summary>
public static class Tablero
{
    /// <summary>Máximo de tarjetas por respuesta; con más, <c>truncado</c> es verdadero.</summary>
    public const int MaximoDeTarjetas = 300;

    /// <summary>Horas tras las que un tramo abierto se avisa (SPEC-TAL-003 §6.1 «Tiempo real»: «el tablero marca los que llevan más de 12 horas»).</summary>
    public const int HorasDeTramoAbierto = 12;

    public const string AlertaRetraso = "retraso";
    public const string AlertaComplementarioPendiente = "complementarioPendiente";
    public const string AlertaSinAceptacion = "sinAceptacion";
    public const string AlertaPresupuestoVencido = "presupuestoVencido";
    public const string AlertaRefaccionFaltante = "refaccionFaltante";

    /// <summary>Aviso de incidencia de SPEC-TAL-003 §6.1, mientras la orden esté abierta (código propuesto, DEC-265 D2).</summary>
    public const string AlertaIncidencia = "incidencia";

    /// <summary>Tramo abierto más de 12 horas de SPEC-TAL-003 (código propuesto, DEC-265 D2).</summary>
    public const string AlertaTramoAbierto = "tramoAbierto";

    /// <summary>
    /// Columnas en el orden de <c>procesos-taller.md</c> §4; <c>rechazada</c> va tras <c>presupuestada</c> y <c>terminada</c> antes de <c>lista_entrega</c>, como en el ciclo de vida (§2).
    /// </summary>
    public static readonly IReadOnlyList<string> Columnas =
    [
        EstadosDeOrden.Recibida, EstadosDeOrden.EnDiagnostico, EstadosDeOrden.Presupuestada, EstadosDeOrden.Rechazada, EstadosDeOrden.Autorizada, EstadosDeOrden.EnProceso,
        EstadosDeOrden.EnEsperaRefaccion, EstadosDeOrden.EnControlCalidad, EstadosDeOrden.Terminada, EstadosDeOrden.ListaEntrega,
    ];

    /// <summary><c>rechazada</c> y <c>terminada</c> salen solo si tienen órdenes; las demás, siempre.</summary>
    public static bool SiempreVisible(string estado) => estado is not (EstadosDeOrden.Rechazada or EstadosDeOrden.Terminada);

    /// <summary>Días completos desde que la orden entró a su estado; nunca negativo.</summary>
    public static int DiasEnEstado(DateTimeOffset ahora, DateTimeOffset estadoDesde) => Math.Max(0, (int)Math.Floor((ahora - estadoDesde).TotalDays));

    /// <summary>Retraso: la fecha prometida ya pasó. Sin fecha prometida no hay retraso.</summary>
    public static bool Retrasada(DateTimeOffset ahora, DateTimeOffset? fechaPrometida) => fechaPrometida is { } f && f < ahora;

    /// <summary>Las alertas de una tarjeta, siempre en el mismo orden.</summary>
    public static IReadOnlyList<string> Alertas(
        bool retraso, bool complementarioPendiente, bool sinAceptacion, bool presupuestoVencido, bool refaccionFaltante, bool incidencia, bool tramoAbierto)
    {
        var alertas = new List<string>(7);
        void Si(bool condicion, string alerta)
        {
            if (condicion)
            {
                alertas.Add(alerta);
            }
        }

        Si(retraso, AlertaRetraso);
        Si(complementarioPendiente, AlertaComplementarioPendiente);
        Si(sinAceptacion, AlertaSinAceptacion);
        Si(presupuestoVencido, AlertaPresupuestoVencido);
        Si(refaccionFaltante, AlertaRefaccionFaltante);
        Si(incidencia, AlertaIncidencia);
        Si(tramoAbierto, AlertaTramoAbierto);
        return alertas;
    }

    /// <summary>
    /// Lo que el expediente muestra de una línea de una orden no cancelada: una refacción, con lo consumido (nunca lo presupuestado); un trabajo (mano de obra o concepto), si quedó autorizado
    /// o realizado. Lo demás no aparece.
    /// </summary>
    public static bool RefaccionVisible(string tipo, decimal consumida) => tipo == LineasDeOrden.Refaccion && consumida > 0m;

    public static bool TrabajoVisible(string tipo, string estado) =>
        tipo != LineasDeOrden.Refaccion && estado is AutorizacionesDelCliente.Autorizada or CorreccionesDeAutorizacion.Realizada;
}
