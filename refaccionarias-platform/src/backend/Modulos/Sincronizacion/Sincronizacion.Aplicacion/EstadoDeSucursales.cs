using System.Data.Common;
using System.Text.Json;
using Microsoft.Extensions.Options;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;

namespace Plataforma.Sincronizacion.Aplicacion;

/// <summary>
/// Monitoreo de las sucursales en el portal (SPEC-SYN-003 §7.5; IT-623). Valores técnicos revisables, no datos del negocio.
/// </summary>
public sealed class OpcionesDeMonitoreo
{
    public const string Seccion = "Plataforma:Sincronizacion:Monitoreo";

    /// <summary>
    /// <c>syn.monitoreo.minutos_sin_conexion</c> (IT-623, D1): sin valor en la especificación; 20 minutos, mayor que la espera máxima de reintento del
    /// envío (15 min), para que una sucursal que solo está esperando no salga «sin conexión».
    /// </summary>
    public int MinutosSinConexion { get; set; } = 20;
}

/// <summary>Estados de una sucursal en el portal (§7.5). Se devuelve uno solo (IT-623, D3).</summary>
public static class EstadosDeSucursal
{
    public const string SinEnlace = "sinEnlace";
    public const string AlDia = "alDia";
    public const string SinConexion = "sinConexion";
    public const string Atrasada = "atrasada";
    public const string ConError = "conError";
    public const string ActualizacionNecesaria = "actualizacionNecesaria";
}

/// <summary>
/// Estado de una sucursal visto desde el central. Lo que la sucursal no ha informado va nulo, nunca cero (disco, respaldo, pendientes, versión,
/// desfase). <see cref="Enlace"/> es el estado del enlace vigente (nulo sin enlace o revocado).
/// </summary>
public sealed record EstadoDeSucursalDto(
    Guid SucursalId, string Nombre, string Estado, string? Enlace, DateTimeOffset? UltimaLlamada, string? Version, long? Pendientes, JsonElement? Disco, JsonElement? Respaldo,
    int? DesfaseSegundos, bool DesfaseMarcado, string? Alerta, DateTimeOffset? AlertaEn, long? RecibidoHasta, long? AplicadoHasta, long RevisionesAbiertas);

/// <summary>
/// Consulta del estado de las sucursales (SPEC-SYN-003 §6 y §7.5; FR-SYN-012; IT-623). Lee solo tablas de SYN (`syn_sucursal_enlace`,
/// `syn_estado_sucursal`, `syn_revision`), siempre con la empresa que resolvió el alcance de la sesión: la sucursal llega ya cruzada con él.
/// El nombre llega de CORE junto con el permiso ya resuelto (IT-652; SYN no lee tablas de CORE).
/// </summary>
public sealed class ConsultarEstadoDeSucursales(
    IConexionOperacion operacion, IReloj reloj, IOptions<OpcionesDelEnlace> enlace, IOptions<OpcionesDeMonitoreo> monitoreo)
{
    private const string Consulta =
        "SELECT se.estado, es.ultima_llamada_en, es.version_aplicacion, es.pendientes, es.disco, es.respaldo, es.desfase_segundos, es.marca_desfase, es.alerta, "
        + "es.alerta_en, es.recibido_hasta, es.aplicado_hasta, "
        + "(SELECT COUNT(*) FROM syn_revision r WHERE r.sucursal_id = @s AND r.empresa_id = @e AND r.estado = 'enRevision') "
        + "FROM (SELECT 1 AS uno) x "
        + "LEFT JOIN syn_sucursal_enlace se ON se.sucursal_vigente = @s AND se.empresa_id = @e "
        + "LEFT JOIN syn_estado_sucursal es ON es.sucursal_id = @s AND es.empresa_id = @e";

    /// <summary>El estado de cada sucursal dada, con su empresa y su nombre según el alcance; en el mismo orden.</summary>
    public async Task<IReadOnlyList<EstadoDeSucursalDto>> EjecutarAsync(
        IReadOnlyList<(Guid EmpresaId, Guid SucursalId, string Nombre)> sucursales, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sucursales);
        var ahora = reloj.Ahora;
        return (await operacion.EjecutarAsync(
            async ct =>
            {
                var sql = new ComandosSql(operacion);
                var estados = new List<EstadoDeSucursalDto>(sucursales.Count);
                foreach (var (empresaId, sucursalId, nombre) in sucursales)
                {
                    var filas = await sql.ListarAsync(Consulta, l => Leer(l, sucursalId, nombre), ct, ("@s", sucursalId), ("@e", empresaId));
                    var fila = filas[0];
                    estados.Add(fila with { Estado = Calcular(fila, ahora, enlace.Value, monitoreo.Value) });
                }

                return Resultado.Correcto<IReadOnlyList<EstadoDeSucursalDto>>(estados);
            },
            cancelacion)).Valor;
    }

    /// <summary>
    /// Un solo estado, por prioridad (D3): sin enlace; con error (alerta, desfase marcado o revisión abierta); actualización necesaria; sin conexión
    /// (nunca llamó o hace más de <see cref="OpcionesDeMonitoreo.MinutosSinConexion"/>); atrasada (pendientes más lo recibido sin aplicar pasa de un
    /// lote, D2); al día.
    /// </summary>
    public static string Calcular(EstadoDeSucursalDto fila, DateTimeOffset ahora, OpcionesDelEnlace enlace, OpcionesDeMonitoreo monitoreo)
    {
        ArgumentNullException.ThrowIfNull(fila);
        ArgumentNullException.ThrowIfNull(enlace);
        ArgumentNullException.ThrowIfNull(monitoreo);
        if (fila.Enlace is null or ReglasDelEnlace.PorEnlazar)
        {
            return EstadosDeSucursal.SinEnlace;
        }

        if (fila.Alerta is not null || fila.DesfaseMarcado || fila.RevisionesAbiertas > 0)
        {
            return EstadosDeSucursal.ConError;
        }

        if (fila.Version is not null && VersionDeLaSucursal.NoSoportada(fila.Version, enlace.VersionMinima))
        {
            return EstadosDeSucursal.ActualizacionNecesaria;
        }

        if (fila.UltimaLlamada is not { } llamada || ahora - llamada > TimeSpan.FromMinutes(monitoreo.MinutosSinConexion))
        {
            return EstadosDeSucursal.SinConexion;
        }

        var atraso = (fila.Pendientes ?? 0) + ((fila.RecibidoHasta ?? 0) - (fila.AplicadoHasta ?? 0));
        return atraso > enlace.EventosPorLote ? EstadosDeSucursal.Atrasada : EstadosDeSucursal.AlDia;
    }

    private static EstadoDeSucursalDto Leer(DbDataReader l, Guid sucursalId, string nombre) => new(
        sucursalId,
        nombre,
        string.Empty,
        l.IsDBNull(0) ? null : l.GetString(0),
        ComandosSql.FechaONula(l, 1),
        l.IsDBNull(2) ? null : l.GetString(2),
        l.IsDBNull(3) ? null : l.GetInt64(3),
        Json(l, 4),
        Json(l, 5),
        l.IsDBNull(6) ? null : l.GetInt32(6),
        !l.IsDBNull(7) && l.GetInt32(7) == 1,
        l.IsDBNull(8) ? null : l.GetString(8),
        ComandosSql.FechaONula(l, 9),
        l.IsDBNull(10) ? null : l.GetInt64(10),
        l.IsDBNull(11) ? null : l.GetInt64(11),
        l.GetInt64(12));

    private static JsonElement? Json(DbDataReader l, int i) => l.IsDBNull(i) ? null : JsonElement.Parse(l.GetString(i));
}
