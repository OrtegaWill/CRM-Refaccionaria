using System.Globalization;
using System.Text.Json;
using Microsoft.Extensions.Options;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;
using Plataforma.Sincronizacion.Dominio;

namespace Plataforma.Sincronizacion.Aplicacion;

/// <summary>Estados de una emergencia en el central (SPEC-SYN-005 §4; ADR-015 punto 1). <c>normal</c> es el de una sucursal sin emergencia abierta.</summary>
public static class EstadosDeEmergencia
{
    public const string Normal = "normal";
    public const string Emergencia = "emergencia";
    public const string Conciliando = "conciliando";
    public const string Cerrada = "cerrada";

    /// <summary>Minutos sin latido para poder abrir (ADR-015 punto 2; DV2-04, pendiente de dato, sin valor por omisión).</summary>
    public const string ParametroMinutosSinLatido = "syn.emergencia.minutos_sin_latido";
}

public sealed record EmergenciaDto(
    Guid Id, Guid SucursalId, string Estado, int Epoca, string Motivo, Guid AbiertaPor, DateTimeOffset AbiertaEn, DateTimeOffset? UltimoLatidoVisto, Guid OrdenId,
    DateTimeOffset? CerradaEn);

/// <summary>Estado de emergencia de una sucursal enlazada: <c>normal</c> o el de su emergencia abierta, y su último latido.</summary>
public sealed record EstadoDeEmergenciaDto(Guid SucursalId, string Estado, Guid? EmergenciaId, int? Epoca, DateTimeOffset? AbiertaEn, DateTimeOffset? UltimoLatidoEn);

/// <summary>
/// En el central: el portal abre la emergencia de una sucursal de su empresa (SPEC-SYN-005 §6 paso 1 y §7; ADR-015 puntos 1 a 3; IT-597). Sin valor
/// de <c>syn.emergencia.minutos_sin_latido</c>, 422 <c>syn.emergencia.no_configurada</c>; con una emergencia abierta, 409 <c>syn.emergencia.activa</c>;
/// con un latido más reciente que ese plazo, 409 <c>syn.emergencia.sucursal_en_linea</c>. Si procede, en UNA transacción: la emergencia con su época
/// (contador propio por sucursal, D3), la orden <c>suspenderVenta</c> y la bitácora del central con el usuario del portal.
/// Orden de bloqueos (IT-1172): la fila de <c>syn_estado_sucursal</c> (<c>FOR UPDATE</c>) y después la del enlace (<c>FOR UPDATE</c>), el mismo orden que el
/// latido, la recepción y la adopción de época. El latido toma además el enlace en modo compartido (IT-618): al revés, los dos se bloqueaban entre sí. El
/// enlace serializa dos aperturas a la vez. Sin fila de estado (la sucursal nunca llamó) no hay qué bloquear y el latido se relee, sin bloqueo, ya con el
/// enlace tomado. La única abierta por sucursal (<c>uq_syn_emergencia_sucursal_abierta</c>) queda de respaldo. Las rutas del portal (permiso y segundo
/// factor) son de otra ficha (D5).
/// </summary>
public sealed class AbrirEmergencia(
    IConexionOperacion operacion, IParametros parametros, IReloj reloj, IGeneradorIdentificador identificadores, IOptions<OpcionesDeCambiosYOrdenes> opciones)
{
    public const string EntidadDeBitacora = "emergencia";

    public async Task<Resultado<EmergenciaDto>> EjecutarAsync(SesionDelPortal sesion, Guid sucursalId, string? motivo, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        var texto = motivo?.Trim();
        if (string.IsNullOrEmpty(texto) || texto.Length > 500)
        {
            return Resultado.Fallo<EmergenciaDto>(ErroresSincronizacion.DatosInvalidos([new DetalleError("motivo", "Es obligatorio, de hasta 500 caracteres.")]));
        }

        try
        {
            return await operacion.EjecutarAsync(ct => AbrirAsync(sesion, sucursalId, texto, ct), cancelacion);
        }
        catch (Exception ex) when (RespuestasApi.EsLlaveRepetida(ex))
        {
            return Resultado.Fallo<EmergenciaDto>(ErroresSincronizacion.EmergenciaYaAbierta());
        }
    }

    private async Task<Resultado<EmergenciaDto>> AbrirAsync(SesionDelPortal sesion, Guid sucursalId, string motivo, CancellationToken ct)
    {
        var sql = new ComandosSql(operacion);
        // La fila de estado primero, como el latido (IT-1172): al revés, se interbloquean.
        const string LeerLatido = "SELECT ultimo_latido_en FROM syn_estado_sucursal WHERE sucursal_id = @s AND empresa_id = @e";
        Task<IReadOnlyList<DateTimeOffset?>> LatidoAsync(string bloqueo) => sql.ListarAsync(
            LeerLatido + bloqueo, l => ComandosSql.FechaONula(l, 0), ct, ("@s", sucursalId), ("@e", sesion.EmpresaId));
        var latidos = await LatidoAsync(" FOR UPDATE");
        var enlaces = await sql.ListarAsync(
            "SELECT organizacion_id FROM syn_sucursal_enlace WHERE empresa_id = @e AND organizacion_id = @o AND sucursal_id = @s AND estado <> 'revocado' FOR UPDATE",
            l => l.GetGuid(0), ct, ("@e", sesion.EmpresaId), ("@o", sesion.OrganizacionId), ("@s", sucursalId));
        if (enlaces.Count == 0)
        {
            return Resultado.Fallo<EmergenciaDto>(ErroresSincronizacion.NoExiste("Sucursal"));
        }

        // El primer latido pudo confirmarse mientras se esperaba el enlace. Sin FOR UPDATE: pedir la fila con el enlace tomado reabre el ciclo.
        if (latidos.Count == 0)
        {
            latidos = await LatidoAsync(string.Empty);
        }

        var parametro = await parametros.ObtenerAsync(EstadosDeEmergencia.ParametroMinutosSinLatido, sucursalId, ct);
        if (!parametro.EsCorrecto || !int.TryParse(parametro.Valor.Valor, NumberStyles.None, CultureInfo.InvariantCulture, out var minutos) || minutos < 1)
        {
            return Resultado.Fallo<EmergenciaDto>(ErroresSincronizacion.EmergenciaNoConfigurada());
        }

        if (await sql.ContarAsync(
            "SELECT COUNT(*) FROM syn_emergencia WHERE sucursal_abierta = @s AND empresa_id = @e", ct, ("@s", sucursalId), ("@e", sesion.EmpresaId)) > 0)
        {
            return Resultado.Fallo<EmergenciaDto>(ErroresSincronizacion.EmergenciaYaAbierta());
        }

        var ahora = reloj.Ahora;
        var latido = latidos.Count > 0 ? latidos[0] : null;
        if (latido is { } ultimo && ultimo > ahora.AddMinutes(-minutos))
        {
            return Resultado.Fallo<EmergenciaDto>(ErroresSincronizacion.EmergenciaSucursalEnLinea());
        }

        var epoca = (int)await sql.ContarAsync(
            "SELECT COALESCE(MAX(epoca), 0) + 1 FROM syn_emergencia WHERE sucursal_id = @s", ct, ("@s", sucursalId));
        var id = identificadores.Nuevo();
        var ordenId = identificadores.Nuevo();
        await OrdenesDelCentral.RegistrarAsync(
            sql, ordenId, enlaces[0], sesion.EmpresaId, sucursalId, TiposDeOrden.SuspenderVenta, JsonSerializer.Serialize(new { emergenciaId = id, epoca }),
            sesion.UsuarioId, ahora.AddHours(opciones.Value.VigenciaDeOrdenHoras), ahora, ct);
        _ = await sql.EjecutarAsync(
            "INSERT INTO syn_emergencia (id, organizacion_id, empresa_id, sucursal_id, estado, epoca, motivo, abierta_por, abierta_en, ultimo_latido_visto, orden_id, creado_por, creado_en) "
            + "VALUES (@id, @o, @e, @s, 'emergencia', @epoca, @motivo, @u, @ahora, @latido, @orden, @u, @ahora)",
            ct, ("@id", id), ("@o", enlaces[0]), ("@e", sesion.EmpresaId), ("@s", sucursalId), ("@epoca", epoca), ("@motivo", motivo), ("@u", sesion.UsuarioId),
            ("@ahora", ahora), ("@latido", latido), ("@orden", ordenId));
        await EscritorDeBitacora.EscribirAsync(
            operacion, EntidadDeBitacora, id, "abrir", null,
            EscritorDeBitacora.Serializar(new Dictionary<string, object?>
            {
                ["estado"] = EstadosDeEmergencia.Emergencia,
                ["epoca"] = epoca,
                ["motivo"] = motivo,
                ["ultimoLatidoVisto"] = latido,
                ["minutosSinLatido"] = minutos,
                ["ordenId"] = ordenId,
            }),
            sesion.UsuarioId, null, null, ct, sesion.EmpresaId, sucursalId, ahora);
        return Resultado.Correcto(new EmergenciaDto(id, sucursalId, EstadosDeEmergencia.Emergencia, epoca, motivo, sesion.UsuarioId, ahora, latido, ordenId, null));
    }
}

/// <summary>Una fila de <c>GET /api/v1/portal/emergencias</c>: el estado de emergencia de la sucursal y su orden <c>suspenderVenta</c>, si hay una abierta.</summary>
public sealed record EstadoDeEmergenciaDelPortalDto(EstadoDeEmergenciaDto Estado, string? EstadoDeLaOrden, DateTimeOffset? OrdenEntregadaEn);

/// <summary>El detalle de una emergencia para el portal (IT-679a): lo de <see cref="EmergenciaDto"/> más quién la cerró y el resultado de la verificación.</summary>
public sealed record DetalleDeEmergenciaDto(EmergenciaDto Emergencia, Guid EmpresaId, Guid? CerradaPor, string? ResultadoVerificacion, string EstadoDeLaOrden, DateTimeOffset? OrdenEntregadaEn);

/// <summary>
/// En el central: lo que leen las rutas de emergencia del portal (SPEC-SYN-005 §5; IT-679a). Solo sucursales y emergencias de la empresa y la organización
/// de la sesión del portal; una emergencia ajena no existe (404). La lista del portal se limita además a las sucursales que la ruta ya cruzó con el alcance
/// (<c>sucursalesPermitidas</c> con <c>syn.emergencia.activar</c>): este caso no amplía nada de lo que recibe.
/// </summary>
public sealed class ConsultarEmergencias(IConexionOperacion operacion)
{
    private const string Columnas =
        "id, sucursal_id, estado, epoca, motivo, abierta_por, abierta_en, ultimo_latido_visto, orden_id, cerrada_en";

    private const string ConsultaPorSucursal =
        "SELECT se.sucursal_id, m.id, m.estado, m.epoca, m.abierta_en, es.ultimo_latido_en, o.estado, o.entregada_en FROM syn_sucursal_enlace se "
        + "LEFT JOIN syn_emergencia m ON m.sucursal_abierta = se.sucursal_id AND m.empresa_id = se.empresa_id "
        + "LEFT JOIN syn_orden o ON o.id = m.orden_id AND o.empresa_id = se.empresa_id "
        + "LEFT JOIN syn_estado_sucursal es ON es.sucursal_id = se.sucursal_id AND es.empresa_id = se.empresa_id "
        + "WHERE se.empresa_id = @e AND se.organizacion_id = @o AND se.estado <> 'revocado'";

    private static EstadoDeEmergenciaDelPortalDto LeerEstado(System.Data.Common.DbDataReader l) => new(
        new EstadoDeEmergenciaDto(
            l.GetGuid(0), l.IsDBNull(2) ? EstadosDeEmergencia.Normal : l.GetString(2), ComandosSql.GuidONulo(l, 1), l.IsDBNull(3) ? null : l.GetInt32(3),
            ComandosSql.FechaONula(l, 4), ComandosSql.FechaONula(l, 5)),
        ComandosSql.TextoONulo(l, 6), ComandosSql.FechaONula(l, 7));

    public async Task<IReadOnlyList<EstadoDeEmergenciaDto>> PorSucursalAsync(SesionDelPortal sesion, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        return (await operacion.EjecutarAsync(
            async ct => Resultado.Correcto(await new ComandosSql(operacion).ListarAsync(
                ConsultaPorSucursal + " ORDER BY se.sucursal_id", LeerEstado, ct, ("@e", sesion.EmpresaId), ("@o", sesion.OrganizacionId))),
            cancelacion)).Valor.Select(f => f.Estado).ToList();
    }

    /// <summary>
    /// El estado de cada sucursal enlazada (no revocada) de <paramref name="visibles"/>, que la ruta ya cruzó con el alcance de la sesión, filtrado por la
    /// organización y la empresa de cada una. Las sucursales sin enlace no aparecen. Ordenadas por identificador.
    /// </summary>
    public async Task<IReadOnlyList<EstadoDeEmergenciaDelPortalDto>> DeSucursalesAsync(
        Guid organizacionId, IReadOnlyCollection<(Guid EmpresaId, Guid SucursalId)> visibles, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(visibles);
        if (visibles.Count == 0)
        {
            return [];
        }

        return (await operacion.EjecutarAsync(
            async ct =>
            {
                var sql = new ComandosSql(operacion);
                var filas = new List<EstadoDeEmergenciaDelPortalDto>();
                foreach (var empresa in visibles.GroupBy(v => v.EmpresaId))
                {
                    var sucursales = empresa.Select(v => v.SucursalId).Distinct().ToList();
                    var nombres = sucursales.Select((_, i) => $"@s{i}").ToList();
                    var parametros = sucursales.Select((s, i) => ($"@s{i}", (object?)s)).Append(("@e", empresa.Key)).Append(("@o", organizacionId)).ToArray();
                    filas.AddRange(await sql.ListarAsync($"{ConsultaPorSucursal} AND se.sucursal_id IN ({string.Join(", ", nombres)})", LeerEstado, ct, parametros));
                }

                return Resultado.Correcto<IReadOnlyList<EstadoDeEmergenciaDelPortalDto>>([.. filas.OrderBy(f => f.Estado.SucursalId)]);
            },
            cancelacion)).Valor;
    }

    /// <summary>La sucursal de una emergencia de la organización, o nula si no existe en ella (para cruzarla con el alcance antes de leer el detalle).</summary>
    public async Task<Guid?> SucursalDeAsync(Guid organizacionId, Guid emergenciaId, CancellationToken cancelacion) =>
        (await operacion.EjecutarAsync(
            async ct => Resultado.Correcto(await new ComandosSql(operacion).ListarAsync(
                "SELECT sucursal_id FROM syn_emergencia WHERE id = @id AND organizacion_id = @o", l => l.GetGuid(0), ct, ("@id", emergenciaId), ("@o", organizacionId))),
            cancelacion)).Valor is [var sucursal] ? sucursal : null;

    public async Task<Resultado<EmergenciaDto>> UnaAsync(SesionDelPortal sesion, Guid emergenciaId, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        var fila = (await operacion.EjecutarAsync(
            async ct => Resultado.Correcto(await new ComandosSql(operacion).PrimeroAsync(
                $"SELECT {Columnas} FROM syn_emergencia WHERE id = @id AND empresa_id = @e AND organizacion_id = @o",
                l => new EmergenciaDto(
                    l.GetGuid(0), l.GetGuid(1), l.GetString(2), l.GetInt32(3), l.GetString(4), l.GetGuid(5), ComandosSql.Fecha(l, 6), ComandosSql.FechaONula(l, 7), l.GetGuid(8),
                    ComandosSql.FechaONula(l, 9)),
                ct, ("@id", emergenciaId), ("@e", sesion.EmpresaId), ("@o", sesion.OrganizacionId))),
            cancelacion)).Valor;
        return fila is null ? Resultado.Fallo<EmergenciaDto>(ErroresSincronizacion.NoExiste("Emergencia")) : Resultado.Correcto(fila);
    }

    /// <summary>
    /// El detalle del portal: la emergencia con quién la cerró, el resultado de la verificación y el estado de su orden <c>suspenderVenta</c>. Filtra por la
    /// organización y la empresa de la sesión, y por la sucursal que la ruta ya cruzó con el alcance; otra cosa no existe (404).
    /// </summary>
    public async Task<Resultado<DetalleDeEmergenciaDto>> DetalleAsync(SesionDelPortal sesion, Guid sucursalId, Guid emergenciaId, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        var fila = (await operacion.EjecutarAsync(
            async ct => Resultado.Correcto(await new ComandosSql(operacion).PrimeroAsync(
                "SELECT m.id, m.sucursal_id, m.estado, m.epoca, m.motivo, m.abierta_por, m.abierta_en, m.ultimo_latido_visto, m.orden_id, m.cerrada_en, "
                + "m.empresa_id, m.cerrada_por, m.resultado_verificacion, o.estado, o.entregada_en FROM syn_emergencia m "
                + "JOIN syn_orden o ON o.id = m.orden_id AND o.empresa_id = m.empresa_id "
                + "WHERE m.id = @id AND m.empresa_id = @e AND m.organizacion_id = @o AND m.sucursal_id = @s",
                l => new DetalleDeEmergenciaDto(
                    new EmergenciaDto(
                        l.GetGuid(0), l.GetGuid(1), l.GetString(2), l.GetInt32(3), l.GetString(4), l.GetGuid(5), ComandosSql.Fecha(l, 6), ComandosSql.FechaONula(l, 7),
                        l.GetGuid(8), ComandosSql.FechaONula(l, 9)),
                    l.GetGuid(10), ComandosSql.GuidONulo(l, 11), ComandosSql.TextoONulo(l, 12), l.GetString(13), ComandosSql.FechaONula(l, 14)),
                ct, ("@id", emergenciaId), ("@e", sesion.EmpresaId), ("@o", sesion.OrganizacionId), ("@s", sucursalId))),
            cancelacion)).Valor;
        return fila is null ? Resultado.Fallo<DetalleDeEmergenciaDto>(ErroresSincronizacion.NoExiste("Emergencia")) : Resultado.Correcto(fila);
    }
}

/// <summary>El resultado de pedir el cierre: la emergencia queda (o ya estaba) en <c>conciliando</c>, con quien pidió el cierre.</summary>
public sealed record CierreDeEmergenciaDto(Guid Id, Guid SucursalId, string Estado, Guid? CerradaPor);

/// <summary>
/// En el central: el portal pide el cierre de una emergencia (propuesta de enmienda a SPEC-SYN-005 §5 bis; ADR-015 punto 9; IT-679b). En UNA transacción y
/// con la fila de <c>syn_emergencia</c> bloqueada (<c>FOR UPDATE</c>): <c>emergencia</c> → <c>conciliando</c>, <c>cerrada_por</c> = el usuario del portal
/// (con él se firma después la orden <c>reanudarVenta</c>) y bitácora <c>emergencia</c>/<c>pedirCierre</c> <c>{ estadoAnterior, motivo }</c>. Idempotente por
/// estado: ya en <c>conciliando</c>, el mismo resultado sin otra transición ni otra bitácora (también dos a la vez: el bloqueo los ordena). Desde otro estado,
/// 409 <c>syn.emergencia.transicion_invalida</c>. La emergencia se busca por la organización, la empresa y la sucursal que la ruta ya cruzó con el alcance:
/// otra no existe (404). <c>cerrada_en</c> y <c>resultado_verificacion</c> son del paso 5 de la conciliación, no de aquí.
/// </summary>
public sealed class PedirCierreDeEmergencia(IConexionOperacion operacion, IReloj reloj)
{
    /// <summary>Código nuevo (IT-679b). Vive aquí mientras <c>ErroresSincronizacion.cs</c> está reservado a otra ficha (IT-684); después se muda allá.</summary>
    public const string CodigoTransicionInvalida = "syn.emergencia.transicion_invalida";

    public static ErrorRegla TransicionInvalida(string estado) =>
        new(CodigoTransicionInvalida, $"La emergencia está en «{estado}»; solo una en «emergencia» puede pasar a «conciliando».");

    public async Task<Resultado<CierreDeEmergenciaDto>> EjecutarAsync(
        SesionDelPortal sesion, Guid sucursalId, Guid emergenciaId, string? motivo, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        var texto = string.IsNullOrWhiteSpace(motivo) ? null : motivo.Trim();
        if (texto is { Length: > 500 })
        {
            return Resultado.Fallo<CierreDeEmergenciaDto>(ErroresSincronizacion.DatosInvalidos([new DetalleError("motivo", "Es opcional, de hasta 500 caracteres.")]));
        }

        return await operacion.EjecutarAsync(ct => PedirAsync(sesion, sucursalId, emergenciaId, texto, ct), cancelacion);
    }

    private async Task<Resultado<CierreDeEmergenciaDto>> PedirAsync(SesionDelPortal sesion, Guid sucursalId, Guid emergenciaId, string? motivo, CancellationToken ct)
    {
        var sql = new ComandosSql(operacion);
        var filas = await sql.ListarAsync(
            "SELECT estado, cerrada_por FROM syn_emergencia WHERE id = @id AND empresa_id = @e AND organizacion_id = @o AND sucursal_id = @s FOR UPDATE",
            l => (Estado: l.GetString(0), CerradaPor: ComandosSql.GuidONulo(l, 1)), ct,
            ("@id", emergenciaId), ("@e", sesion.EmpresaId), ("@o", sesion.OrganizacionId), ("@s", sucursalId));
        if (filas.Count == 0)
        {
            return Resultado.Fallo<CierreDeEmergenciaDto>(ErroresSincronizacion.NoExiste("Emergencia"));
        }

        var (estado, cerradaPor) = filas[0];
        if (estado == EstadosDeEmergencia.Conciliando)
        {
            return Resultado.Correcto(new CierreDeEmergenciaDto(emergenciaId, sucursalId, estado, cerradaPor));
        }

        if (estado != EstadosDeEmergencia.Emergencia)
        {
            return Resultado.Fallo<CierreDeEmergenciaDto>(TransicionInvalida(estado));
        }

        var ahora = reloj.Ahora;
        _ = await sql.EjecutarAsync(
            "UPDATE syn_emergencia SET estado = 'conciliando', cerrada_por = @u, version = version + 1 WHERE id = @id AND empresa_id = @e",
            ct, ("@u", sesion.UsuarioId), ("@id", emergenciaId), ("@e", sesion.EmpresaId));
        await EscritorDeBitacora.EscribirAsync(
            operacion, AbrirEmergencia.EntidadDeBitacora, emergenciaId, "pedirCierre",
            EscritorDeBitacora.Serializar(new Dictionary<string, object?> { ["estado"] = estado }),
            EscritorDeBitacora.Serializar(new Dictionary<string, object?>
            {
                ["estadoAnterior"] = estado,
                ["estado"] = EstadosDeEmergencia.Conciliando,
                ["motivo"] = motivo,
                ["cerradaPor"] = sesion.UsuarioId,
            }),
            sesion.UsuarioId, null, null, ct, sesion.EmpresaId, sucursalId, ahora);
        return Resultado.Correcto(new CierreDeEmergenciaDto(emergenciaId, sucursalId, EstadosDeEmergencia.Conciliando, sesion.UsuarioId));
    }
}
