using System.Text.Json;
using Microsoft.Extensions.Options;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;

namespace Plataforma.Sincronizacion.Aplicacion;

/// <summary>Pasos de la conciliación (ADR-015 punto 9; SPEC-SYN-005 §4) y sus estados en <c>syn_emergencia_paso</c>.</summary>
public static class PasosDeConciliacion
{
    public const int Cerrar = 1;
    public const int BandejaDeLaSucursal = 2;
    public const int Entregar = 3;
    public const int Verificar = 4;
    public const int Reabrir = 5;

    public const string EnCurso = "enCurso";
    public const string Completado = "completado";
    public const string Detenido = "detenido";

    /// <summary>Lo que queda en <c>resultado_verificacion</c> cuando todo cuadra.</summary>
    public const string SinDiferencias = "sin_diferencias";
}

/// <summary>Cómo terminó una vuelta de <see cref="ConciliarEmergencia"/> para una sucursal.</summary>
public enum VueltaDeConciliacionDeEmergencia
{
    /// <summary>Otra vuelta (o la aplicación de la sucursal) tenía el candado.</summary>
    Ocupada,

    /// <summary>La sucursal no tiene una emergencia en <c>conciliando</c>.</summary>
    SinEmergencia,

    /// <summary>El paso 2 espera un latido posterior al paso 1 con la bandeja vacía y todo aplicado.</summary>
    Esperando,

    /// <summary>La verificación encontró diferencias: el paso 4 queda <c>detenido</c> y la venta sigue suspendida.</summary>
    Detenida,

    /// <summary>Paso 5 hecho: la emergencia quedó <c>cerrada</c> con la orden <c>reanudarVenta</c>.</summary>
    Cerrada,
}

/// <summary>
/// En el central: lleva una emergencia <c>conciliando</c> hasta <c>cerrada</c> (SPEC-SYN-005 §8 y §11; ADR-015 puntos 1 y 9; IT-683). Toma el candado
/// <c>syn.aplicacion</c> de la sucursal (el de <see cref="AplicarPendientes"/>, fuera de la transacción) y sigue desde el primer paso no completado,
/// un paso por transacción, cada una con la fila de la emergencia <c>FOR UPDATE</c> (la vuelve a leer: si ya no está <c>conciliando</c>, nada):
/// 1. <see cref="IParticipanteDeConciliacionDeEmergencia.CerrarAsync"/> de cada participante.
/// 2. Un latido posterior al fin del paso 1 con <c>pendientes = 0</c> y <c>aplicado_hasta &gt;= secuencia_actual</c>; si no, sigue <c>enCurso</c> y el
///    detalle dice qué falta (una operación en revisión detiene <c>aplicado_hasta</c>, IT-419).
/// 3. y 4. <see cref="IParticipanteDeConciliacionDeEmergencia.EntregarAsync"/> y <see cref="IParticipanteDeConciliacionDeEmergencia.VerificarAsync"/>.
///    Una diferencia deja el paso 4 <c>detenido</c> con el resultado escrito, la emergencia <c>conciliando</c> y la venta suspendida; se verifica otra vez
///    en cada vuelta.
/// 5. En UNA transacción: <c>cerrada</c>, <c>cerrada_en</c>, <c>resultado_verificacion</c>, la orden <c>reanudarVenta { emergenciaId, epoca }</c> y la
///    bitácora del central. La pide quien pidió el cierre (<c>cerrada_por</c>) o, sin él, quien abrió.
/// Orden de bloqueos: candado de aplicación → <c>syn_emergencia</c> → filas de los participantes → <c>syn_emergencia_paso</c> → <c>syn_orden</c>.
/// </summary>
public sealed class ConciliarEmergencia(
    IConexionOperacion operacion, ICandadoPorClave candado, IEnumerable<IParticipanteDeConciliacionDeEmergencia> participantes, IReloj reloj,
    IGeneradorIdentificador identificadores, IOptions<OpcionesDeCambiosYOrdenes> opciones)
{
    public const string AccionCerrar = "cerrar";
    public const string AccionDiferencias = "verificacion_con_diferencias";

    private const int LargoDeDetalle = 500;

    private sealed record Emergencia(Guid Id, Guid OrganizacionId, Guid EmpresaId, Guid SucursalId, string Estado, int Epoca, DateTimeOffset AbiertaEn, Guid AbiertaPor, Guid? CerradaPor);

    private sealed record Paso(int Numero, string Estado, DateTimeOffset? Fin, string? Detalle);

    private enum Avance
    {
        Siguiente,
        Esperando,
        Detenida,
        Cerrada,
        SinEmergencia,
    }

    /// <summary>Las sucursales con una emergencia en <c>conciliando</c> (para la tarea del central).</summary>
    public Task<IReadOnlyList<Guid>> SucursalesPorConciliarAsync(CancellationToken cancelacion) =>
        new ComandosSql(operacion).ListarAsync(
            "SELECT sucursal_id FROM syn_emergencia WHERE estado = 'conciliando' ORDER BY abierta_en, id", l => l.GetGuid(0), cancelacion);

    public Task<VueltaDeConciliacionDeEmergencia> EjecutarAsync(Guid sucursalId, CancellationToken cancelacion) =>
        candado.EnExclusivaAsync(AplicarPendientes.Candado, sucursalId.ToString(), ct => VueltaAsync(sucursalId, ct), VueltaDeConciliacionDeEmergencia.Ocupada, cancelacion);

    private async Task<VueltaDeConciliacionDeEmergencia> VueltaAsync(Guid sucursalId, CancellationToken cancelacion)
    {
        for (var vuelta = 0; vuelta < PasosDeConciliacion.Reabrir; vuelta++)
        {
            var avance = (await operacion.EjecutarAsync(async ct => Resultado.Correcto(await PasoAsync(sucursalId, ct)), cancelacion)).Valor;
            switch (avance)
            {
                case Avance.Siguiente:
                    continue;
                case Avance.Esperando:
                    return VueltaDeConciliacionDeEmergencia.Esperando;
                case Avance.Detenida:
                    return VueltaDeConciliacionDeEmergencia.Detenida;
                case Avance.Cerrada:
                    return VueltaDeConciliacionDeEmergencia.Cerrada;
                default:
                    return VueltaDeConciliacionDeEmergencia.SinEmergencia;
            }
        }

        return VueltaDeConciliacionDeEmergencia.Esperando;
    }

    private async Task<Avance> PasoAsync(Guid sucursalId, CancellationToken ct)
    {
        var sql = new ComandosSql(operacion);
        var ids = await sql.ListarAsync(
            "SELECT id FROM syn_emergencia WHERE sucursal_id = @s AND estado = 'conciliando' LIMIT 1", l => l.GetGuid(0), ct, ("@s", sucursalId));
        if (ids.Count == 0)
        {
            return Avance.SinEmergencia;
        }

        // La fila bloqueada y leída otra vez: dos vueltas a la vez, o un cambio de estado mientras tanto, no dan dos transiciones.
        var e = await sql.PrimeroAsync(
            "SELECT id, organizacion_id, empresa_id, sucursal_id, estado, epoca, abierta_en, abierta_por, cerrada_por FROM syn_emergencia "
            + "WHERE id = @id AND sucursal_id = @s FOR UPDATE",
            l => new Emergencia(
                l.GetGuid(0), l.GetGuid(1), l.GetGuid(2), l.GetGuid(3), l.GetString(4), l.GetInt32(5), ComandosSql.Fecha(l, 6), l.GetGuid(7), ComandosSql.GuidONulo(l, 8)),
            ct, ("@id", ids[0]), ("@s", sucursalId));
        if (e is null || e.Estado != EstadosDeEmergencia.Conciliando)
        {
            return Avance.SinEmergencia;
        }

        var pasos = await sql.ListarAsync(
            "SELECT paso, estado, fin, detalle FROM syn_emergencia_paso WHERE emergencia_id = @m AND empresa_id = @e AND sucursal_id = @s ORDER BY paso",
            l => new Paso(l.GetInt32(0), l.GetString(1), l.IsDBNull(2) ? null : ComandosSql.Fecha(l, 2), ComandosSql.TextoONulo(l, 3)),
            ct, ("@m", e.Id), ("@e", e.EmpresaId), ("@s", e.SucursalId));
        var siguiente = Enumerable.Range(PasosDeConciliacion.Cerrar, PasosDeConciliacion.Reabrir)
            .First(n => pasos.FirstOrDefault(p => p.Numero == n) is not { Estado: PasosDeConciliacion.Completado });
        var actual = pasos.FirstOrDefault(p => p.Numero == siguiente);
        var emergencia = new EmergenciaEnConciliacion(e.Id, e.OrganizacionId, e.EmpresaId, e.SucursalId, e.Epoca, e.AbiertaEn);
        switch (siguiente)
        {
            case PasosDeConciliacion.Cerrar:
                foreach (var p in participantes)
                {
                    await p.CerrarAsync(emergencia, ct);
                }

                await AnotarAsync(sql, e, actual, siguiente, PasosDeConciliacion.Completado, Participantes(), ct);
                return Avance.Siguiente;

            case PasosDeConciliacion.BandejaDeLaSucursal:
                var falta = await FaltaDeLaSucursalAsync(sql, e, pasos.Single(p => p.Numero == PasosDeConciliacion.Cerrar).Fin!.Value, ct);
                await AnotarAsync(sql, e, actual, siguiente, falta is null ? PasosDeConciliacion.Completado : PasosDeConciliacion.EnCurso, falta, ct);
                return falta is null ? Avance.Siguiente : Avance.Esperando;

            case PasosDeConciliacion.Entregar:
                foreach (var p in participantes)
                {
                    await p.EntregarAsync(emergencia, ct);
                }

                await AnotarAsync(sql, e, actual, siguiente, PasosDeConciliacion.Completado, Participantes(), ct);
                return Avance.Siguiente;

            case PasosDeConciliacion.Verificar:
                var diferencias = new List<DiferenciaDeConciliacion>();
                foreach (var p in participantes)
                {
                    diferencias.AddRange(await p.VerificarAsync(emergencia, ct));
                }

                if (diferencias.Count == 0)
                {
                    await AnotarAsync(sql, e, actual, siguiente, PasosDeConciliacion.Completado, PasosDeConciliacion.SinDiferencias, ct);
                    return Avance.Siguiente;
                }

                await DetenerAsync(sql, e, actual, diferencias, ct);
                return Avance.Detenida;

            default:
                await ReabrirAsync(sql, e, actual, ct);
                return Avance.Cerrada;
        }
    }

    private string Participantes() => "participantes: " + (participantes.Any() ? string.Join(",", participantes.Select(p => p.Modulo)) : "ninguno");

    /// <summary>Paso 2: nulo si ya hubo un latido posterior al paso 1 con la bandeja vacía y todo lo recibido aplicado; si no, qué falta.</summary>
    private static async Task<string?> FaltaDeLaSucursalAsync(ComandosSql sql, Emergencia e, DateTimeOffset finDelPaso1, CancellationToken ct)
    {
        var filas = await sql.ListarAsync(
            "SELECT ultimo_latido_en, pendientes, secuencia_actual, aplicado_hasta FROM syn_estado_sucursal WHERE sucursal_id = @s AND empresa_id = @e",
            l => (Latido: l.IsDBNull(0) ? (DateTimeOffset?)null : ComandosSql.Fecha(l, 0), Pendientes: l.IsDBNull(1) ? (long?)null : l.GetInt64(1),
                Secuencia: l.IsDBNull(2) ? (long?)null : l.GetInt64(2), Aplicado: l.GetInt64(3)),
            ct, ("@s", e.SucursalId), ("@e", e.EmpresaId));
        var estado = filas.Count > 0 ? filas[0] : default;
        if (estado.Latido is not { } latido || latido <= finDelPaso1)
        {
            return "esperando un latido posterior al paso 1";
        }

        if (estado.Pendientes is not 0)
        {
            return $"la sucursal tiene {estado.Pendientes?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "?"} eventos sin enviar";
        }

        if (estado.Secuencia is not { } secuencia || estado.Aplicado < secuencia)
        {
            var revision = await sql.ContarAsync(
                "SELECT COUNT(*) FROM syn_revision WHERE sucursal_id = @s AND empresa_id = @e AND estado <> 'cerrada'", ct, ("@s", e.SucursalId), ("@e", e.EmpresaId));
            return string.Create(
                System.Globalization.CultureInfo.InvariantCulture,
                $"aplicado_hasta {estado.Aplicado} menor que secuencia_actual {estado.Secuencia?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "?"}; operaciones en revision: {revision}");
        }

        return null;
    }

    private async Task DetenerAsync(ComandosSql sql, Emergencia e, Paso? actual, List<DiferenciaDeConciliacion> diferencias, CancellationToken ct)
    {
        var resultado = Recortar(JsonSerializer.Serialize(diferencias.Select(d => new { modulo = d.Modulo, concepto = d.Concepto, central = d.Central, sucursal = d.Sucursal })));
        var yaEstaba = actual is { Estado: PasosDeConciliacion.Detenido } && actual.Detalle == resultado;
        await AnotarAsync(sql, e, actual, PasosDeConciliacion.Verificar, PasosDeConciliacion.Detenido, resultado, ct);
        if (yaEstaba)
        {
            return;
        }

        var ahora = reloj.Ahora;
        _ = await sql.EjecutarAsync(
            "UPDATE syn_emergencia SET resultado_verificacion = @r, version = version + 1 WHERE id = @id AND empresa_id = @e AND sucursal_id = @s",
            ct, ("@r", resultado), ("@id", e.Id), ("@e", e.EmpresaId), ("@s", e.SucursalId));
        await EscritorDeBitacora.EscribirAsync(
            operacion, AbrirEmergencia.EntidadDeBitacora, e.Id, AccionDiferencias, null,
            EscritorDeBitacora.Serializar(new Dictionary<string, object?> { ["paso"] = PasosDeConciliacion.Verificar, ["resultado"] = resultado }),
            null, null, null, ct, e.EmpresaId, e.SucursalId, ahora);
    }

    /// <summary>Paso 5, todo en la transacción del paso: cerrada, la orden reanudarVenta, el paso completado y la bitácora.</summary>
    private async Task ReabrirAsync(ComandosSql sql, Emergencia e, Paso? actual, CancellationToken ct)
    {
        var ahora = reloj.Ahora;
        _ = await sql.EjecutarAsync(
            "UPDATE syn_emergencia SET estado = 'cerrada', cerrada_en = @ahora, resultado_verificacion = @r, version = version + 1 WHERE id = @id AND empresa_id = @e AND sucursal_id = @s",
            ct, ("@ahora", ahora), ("@r", PasosDeConciliacion.SinDiferencias), ("@id", e.Id), ("@e", e.EmpresaId), ("@s", e.SucursalId));
        var ordenId = identificadores.Nuevo();
        var solicitadaPor = e.CerradaPor ?? e.AbiertaPor;
        await OrdenesDelCentral.RegistrarAsync(
            sql, ordenId, e.OrganizacionId, e.EmpresaId, e.SucursalId, TiposDeOrden.ReanudarVenta, JsonSerializer.Serialize(new { emergenciaId = e.Id, epoca = e.Epoca }),
            solicitadaPor, ahora.AddHours(opciones.Value.VigenciaDeOrdenHoras), ahora, ct);
        await AnotarAsync(sql, e, actual, PasosDeConciliacion.Reabrir, PasosDeConciliacion.Completado, "orden " + ordenId.ToString(), ct);
        await EscritorDeBitacora.EscribirAsync(
            operacion, AbrirEmergencia.EntidadDeBitacora, e.Id, AccionCerrar,
            EscritorDeBitacora.Serializar(new Dictionary<string, object?> { ["estado"] = EstadosDeEmergencia.Conciliando }),
            EscritorDeBitacora.Serializar(new Dictionary<string, object?>
            {
                ["estado"] = EstadosDeEmergencia.Cerrada,
                ["resultadoVerificacion"] = PasosDeConciliacion.SinDiferencias,
                ["ordenId"] = ordenId,
                ["solicitadaPor"] = solicitadaPor,
            }),
            null, null, null, ct, e.EmpresaId, e.SucursalId, ahora);
    }

    /// <summary>Escribe el renglón del paso: lo crea la primera vez y lo actualiza si cambió.</summary>
    private async Task AnotarAsync(ComandosSql sql, Emergencia e, Paso? actual, int paso, string estado, string? detalle, CancellationToken ct)
    {
        var ahora = reloj.Ahora;
        var fin = estado == PasosDeConciliacion.EnCurso ? (DateTimeOffset?)null : ahora;
        detalle = detalle is null ? null : Recortar(detalle);
        if (actual is null)
        {
            _ = await sql.EjecutarAsync(
                "INSERT INTO syn_emergencia_paso (id, empresa_id, sucursal_id, emergencia_id, paso, estado, inicio, fin, detalle, creado_en) "
                + "VALUES (@id, @e, @s, @m, @p, @estado, @ahora, @fin, @detalle, @ahora)",
                ct, ("@id", identificadores.Nuevo()), ("@e", e.EmpresaId), ("@s", e.SucursalId), ("@m", e.Id), ("@p", paso), ("@estado", estado), ("@ahora", ahora),
                ("@fin", fin), ("@detalle", detalle));
            return;
        }

        if (actual.Estado == estado && actual.Detalle == detalle)
        {
            return;
        }

        _ = await sql.EjecutarAsync(
            "UPDATE syn_emergencia_paso SET estado = @estado, fin = @fin, detalle = @detalle, version = version + 1 "
            + "WHERE emergencia_id = @m AND paso = @p AND empresa_id = @e AND sucursal_id = @s",
            ct, ("@estado", estado), ("@fin", fin), ("@detalle", detalle), ("@m", e.Id), ("@p", paso), ("@e", e.EmpresaId), ("@s", e.SucursalId));
    }

    private static string Recortar(string texto) => texto.Length > LargoDeDetalle ? texto[..LargoDeDetalle] : texto;
}
