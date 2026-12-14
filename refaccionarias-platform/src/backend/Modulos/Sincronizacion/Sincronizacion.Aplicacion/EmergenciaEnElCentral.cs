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
/// Orden de bloqueos: la fila del enlace de la sucursal (<c>FOR UPDATE</c>) serializa dos aperturas a la vez; después, la de <c>syn_estado_sucursal</c>
/// (<c>FOR UPDATE</c>, la misma que toma el latido, que no bloquea el enlace): apertura y latido se ordenan sin bloqueo mutuo. La única abierta por sucursal
/// (<c>uq_syn_emergencia_sucursal_abierta</c>) queda de respaldo. Las rutas del portal (permiso y segundo factor) son de otra ficha (D5).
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
        var enlaces = await sql.ListarAsync(
            "SELECT organizacion_id FROM syn_sucursal_enlace WHERE empresa_id = @e AND organizacion_id = @o AND sucursal_id = @s AND estado <> 'revocado' FOR UPDATE",
            l => l.GetGuid(0), ct, ("@e", sesion.EmpresaId), ("@o", sesion.OrganizacionId), ("@s", sucursalId));
        if (enlaces.Count == 0)
        {
            return Resultado.Fallo<EmergenciaDto>(ErroresSincronizacion.NoExiste("Sucursal"));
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
        var latidos = await sql.ListarAsync(
            "SELECT ultimo_latido_en FROM syn_estado_sucursal WHERE sucursal_id = @s AND empresa_id = @e FOR UPDATE",
            l => ComandosSql.FechaONula(l, 0), ct, ("@s", sucursalId), ("@e", sesion.EmpresaId));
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

/// <summary>
/// En el central: lo que leerán <c>GET /syn/emergencia</c> y <c>GET /syn/emergencia/{id}</c> (SPEC-SYN-005 §5). Solo sucursales y emergencias de la
/// empresa y la organización de la sesión del portal; una emergencia ajena no existe (404).
/// </summary>
public sealed class ConsultarEmergencias(IConexionOperacion operacion)
{
    private const string Columnas =
        "id, sucursal_id, estado, epoca, motivo, abierta_por, abierta_en, ultimo_latido_visto, orden_id, cerrada_en";

    public async Task<IReadOnlyList<EstadoDeEmergenciaDto>> PorSucursalAsync(SesionDelPortal sesion, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        return (await operacion.EjecutarAsync(
            async ct => Resultado.Correcto(await new ComandosSql(operacion).ListarAsync(
                "SELECT se.sucursal_id, m.id, m.estado, m.epoca, m.abierta_en, es.ultimo_latido_en FROM syn_sucursal_enlace se "
                + "LEFT JOIN syn_emergencia m ON m.sucursal_abierta = se.sucursal_id AND m.empresa_id = se.empresa_id "
                + "LEFT JOIN syn_estado_sucursal es ON es.sucursal_id = se.sucursal_id AND es.empresa_id = se.empresa_id "
                + "WHERE se.empresa_id = @e AND se.organizacion_id = @o AND se.estado <> 'revocado' ORDER BY se.sucursal_id",
                l => new EstadoDeEmergenciaDto(
                    l.GetGuid(0), l.IsDBNull(2) ? EstadosDeEmergencia.Normal : l.GetString(2), ComandosSql.GuidONulo(l, 1), l.IsDBNull(3) ? null : l.GetInt32(3),
                    ComandosSql.FechaONula(l, 4), ComandosSql.FechaONula(l, 5)),
                ct, ("@e", sesion.EmpresaId), ("@o", sesion.OrganizacionId))),
            cancelacion)).Valor;
    }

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
}
