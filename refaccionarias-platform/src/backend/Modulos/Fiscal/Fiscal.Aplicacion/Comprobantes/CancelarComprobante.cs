using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;
using Plataforma.Fiscal.Aplicacion.Cola;
using Plataforma.Fiscal.Contratos;

namespace Plataforma.Fiscal.Aplicacion.Comprobantes;

public sealed record PeticionDeCancelacion(Guid? CancelacionId, string? Motivo, string? Observaciones, Guid? AutorizacionId, int? Version);

/// <summary>
/// <c>POST /comprobantes/{id}/cancelar</c> (SPEC-FIS-001 §6.1 punto 13): motivo 02 (ingreso, egreso o global) o 03 (solo ingreso). El 01 es «Corregir y sustituir» y el 04 no está disponible (F7).
/// Pasa a <c>cancelacionEnProceso</c> y entra a la cola: el comprobante sigue vigente y ampara la venta hasta el acuse. El <c>cancelacionId</c> de la terminal no se repite (la base lo impide).
/// </summary>
public sealed class CancelarComprobante(
    IConexionOperacion operacion, ComandosSql sql, IReloj reloj, IPermisos permisos, IAutorizaciones autorizaciones, ProcesadorDeCola cola, RegistroFiscal registro,
    LecturaDeComprobantes lectura)
{
    public const string SinRelacion = "02";
    public const string NoSeLlevoACabo = "03";
    public const int MaximoDeObservaciones = 500;

    public async Task<Resultado<ComprobanteDto>> CancelarAsync(SesionActual sesion, Guid id, PeticionDeCancelacion p, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(p);
        var errores = new List<DetalleError>();
        if (p.CancelacionId is null || p.CancelacionId == Guid.Empty)
        {
            errores.Add(new DetalleError("cancelacionId", "Es obligatorio."));
        }

        var motivo = p.Motivo?.Trim();
        if (string.IsNullOrEmpty(motivo))
        {
            errores.Add(new DetalleError("motivo", "Es obligatorio."));
        }

        var observaciones = p.Observaciones?.Trim();
        if (string.IsNullOrEmpty(observaciones) || observaciones.Length > MaximoDeObservaciones)
        {
            errores.Add(new DetalleError("observaciones", $"Es obligatorio: por qué se cancela (hasta {MaximoDeObservaciones} caracteres)."));
        }

        if (p.Version is null)
        {
            errores.Add(new DetalleError("version", "Es obligatorio."));
        }

        if (errores.Count > 0)
        {
            return Resultado.Fallo<ComprobanteDto>(ErroresFiscales.DatosInvalidos(errores));
        }

        if (motivo is not (SinRelacion or NoSeLlevoACabo))
        {
            return Resultado.Fallo<ComprobanteDto>(ErroresFiscales.MotivoNoValido(motivo switch
            {
                ProcesadorDeCola.MotivoSustitucion => "El motivo 01 no se elige al cancelar: use «Corregir y sustituir»",
                "04" => "El motivo 04 no está disponible (F7)",
                _ => "El motivo debe ser 02 (con errores, sin relación) o 03 (no se llevó a cabo)",
            }));
        }

        var cancelacionId = p.CancelacionId!.Value;
        return await operacion.EjecutarAsync(
            async ct =>
            {
                var usado = await sql.EscalarAsync("SELECT id FROM fis_comprobante WHERE cancelacion_id = @cid AND empresa_id = @e", ct, ("@cid", cancelacionId), ("@e", sesion.EmpresaId));
                if (usado is Guid u && u != id)
                {
                    return Resultado.Fallo<ComprobanteDto>(ErroresFiscales.ComprobanteYaRegistrado());
                }

                // Si es un sustituto, su original se bloquea primero (mismo orden que sustituir y que el acuse en la cola: original y después sustituto).
                var original = await sql.EscalarAsync(
                    "SELECT sustituye_a_id FROM fis_comprobante WHERE id = @c AND empresa_id = @e AND sucursal_id = @s", ct, ("@c", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId))
                    is Guid originalId
                    ? await ReglasDeCancelacion.BloquearOriginalAsync(sql, sesion, originalId, ct)
                    : null;
                var o = await ReglasDeCancelacion.BloquearAsync(sql, sesion, id, ct);
                if (o is null)
                {
                    return Resultado.Fallo<ComprobanteDto>(ErroresFiscales.NoExiste("Comprobante"));
                }

                if (o.CancelacionId == cancelacionId)
                {
                    // La misma solicitud otra vez: lo que haya quedado, sin pedir de nuevo.
                    return Resultado.Correcto((await lectura.ObtenerAsync(sesion.EmpresaId, sesion.SucursalId, id, ct))!);
                }

                if (o.Version != p.Version)
                {
                    return Resultado.Fallo<ComprobanteDto>(ErroresFiscales.VersionObsoleta("Comprobante"));
                }

                if (o.Estado != "timbrado")
                {
                    return Resultado.Fallo<ComprobanteDto>(ErroresFiscales.TransicionNoValida("Solo se cancela un comprobante timbrado"));
                }

                if (motivo == NoSeLlevoACabo && o.Tipo != SolicitarComprobante.Tipo)
                {
                    return Resultado.Fallo<ComprobanteDto>(ErroresFiscales.MotivoNoValido("El motivo 03 solo se usa con la factura de una venta (ingreso)"));
                }

                // Un sustituto se cancela con 02 o 03 solo si la cancelación 01 de su original no procedió, o si el original ya está cancelado (BR-FIS-002).
                if (original is { SustitutoCancelable: false })
                {
                    return Resultado.Fallo<ComprobanteDto>(ErroresFiscales.SustitutoConOriginalSinResolver());
                }

                if (await ReglasDeCancelacion.SustitutoVivoAsync(sql, sesion, id, ct) is not null)
                {
                    return Resultado.Fallo<ComprobanteDto>(ErroresFiscales.SustitucionEnCurso());
                }

                var autorizacion = await ReglasDeCancelacion.LimiteAsync(permisos, autorizaciones, o, "cancelar", motivo, p.AutorizacionId, observaciones, ct);
                if (!autorizacion.EsCorrecto)
                {
                    return Resultado.Fallo<ComprobanteDto>(autorizacion.Error!);
                }

                if (await ReglasDeCancelacion.EgresosVivosAsync(sql, sesion, id, ct) is { Count: > 0 } vivos)
                {
                    return Resultado.Fallo<ComprobanteDto>(ErroresFiscales.ConRelacionados(vivos));
                }

                var ahora = Utiles.Truncar(reloj.Ahora);
                try
                {
                    _ = await cola.EncolarCancelacionAsync(
                        sesion.EmpresaId, sesion.SucursalId, id, motivo, null, cancelacionId, observaciones, sesion.UsuarioId, sesion.DispositivoId, ahora, ct);
                }
                catch (Exception ex) when (RespuestasApi.EsLlaveRepetida(ex))
                {
                    return Resultado.Fallo<ComprobanteDto>(ErroresFiscales.ComprobanteYaRegistrado());
                }

                await registro.BitacoraAsync(
                    "fis_comprobante",
                    id,
                    "cancelar",
                    new Dictionary<string, object?> { ["estado"] = o.Estado, ["version"] = o.Version },
                    new Dictionary<string, object?>
                    {
                        ["estado"] = "cancelacionEnProceso",
                        ["motivo"] = motivo,
                        ["cancelacionId"] = cancelacionId,
                        ["autorizacionId"] = autorizacion.Valor,
                        ["observaciones"] = observaciones,
                    },
                    ct);
                return Resultado.Correcto((await lectura.ObtenerAsync(sesion.EmpresaId, sesion.SucursalId, id, ct))!);
            },
            cancelacion);
    }
}

/// <summary>El comprobante bloqueado para cancelarlo o sustituirlo.</summary>
internal sealed record ComprobanteBloqueado(Guid Id, string Tipo, string Estado, string? Uuid, decimal Total, int Version, string Serie, string Folio, Guid? CancelacionId);

/// <summary>El original de un sustituto, bloqueado: su estado y cómo quedó su cancelación 01.</summary>
internal sealed record OriginalBloqueado(string Estado, string? Motivo, bool Rechazada)
{
    /// <summary>
    /// SPEC-FIS-001 §6.1 punto 13: con el original cancelado el sustituto ya ampara la venta; con el original <c>timbrado</c>, solo si su cancelación 01 no procedió.
    /// Mientras la 01 esté en proceso o sin resolver, cancelar el sustituto dejaría la venta sin factura vigente tras el acuse.
    /// </summary>
    public bool SustitutoCancelable =>
        Estado == "cancelado" || (Estado == "timbrado" && string.Equals(Motivo, ProcesadorDeCola.MotivoSustitucion, StringComparison.Ordinal) && Rechazada);
}

/// <summary>Validaciones comunes a cancelar y sustituir (punto 13). Todas por empresa y sucursal de la sesión.</summary>
internal static class ReglasDeCancelacion
{
    /// <summary>Bloquea el comprobante (<c>FOR UPDATE</c>): dos peticiones sobre el mismo se ejecutan una tras otra.</summary>
    public static async Task<ComprobanteBloqueado?> BloquearAsync(ComandosSql sql, SesionActual sesion, Guid id, CancellationToken ct) =>
        Utiles.Primero(await sql.ListarAsync(
            "SELECT tipo, estado, CONVERT(uuid USING utf8mb4), total, version, serie, folio, cancelacion_id FROM fis_comprobante WHERE id = @c AND empresa_id = @e AND sucursal_id = @s FOR UPDATE",
            l => new ComprobanteBloqueado(id, l.GetString(0), l.GetString(1), Utiles.TextoONulo(l, 2), l.GetDecimal(3), l.GetInt32(4), l.GetString(5), l.GetString(6), l.IsDBNull(7) ? null : l.GetGuid(7)),
            ct, ("@c", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId)));

    /// <summary>Bloquea (<c>FOR UPDATE</c>) el original de un sustituto: la cola no lo cancela ni se vuelve a pedir su 01 mientras se decide.</summary>
    public static async Task<OriginalBloqueado?> BloquearOriginalAsync(ComandosSql sql, SesionActual sesion, Guid originalId, CancellationToken ct) =>
        Utiles.Primero(await sql.ListarAsync(
            "SELECT estado, cancelacion_motivo, cancelacion_rechazo IS NOT NULL FROM fis_comprobante WHERE id = @c AND empresa_id = @e AND sucursal_id = @s FOR UPDATE",
            l => new OriginalBloqueado(l.GetString(0), Utiles.TextoONulo(l, 1), Convert.ToInt64(l.GetValue(2), CultureInfo.InvariantCulture) != 0),
            ct, ("@c", originalId), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId)));

    /// <summary>El sustituto vivo del comprobante (no rechazado, descartado ni cancelado), si lo hay. Lectura con bloqueo: ve lo último confirmado, no la foto de la transacción.</summary>
    public static async Task<(Guid Id, string Estado, string? Uuid)?> SustitutoVivoAsync(ComandosSql sql, SesionActual sesion, Guid id, CancellationToken ct) =>
        Utiles.Primero(await sql.ListarAsync(
            "SELECT id, estado, CONVERT(uuid USING utf8mb4) FROM fis_comprobante WHERE sustituye_a_id = @c AND empresa_id = @e AND sucursal_id = @s " +
            "AND estado NOT IN ('rechazado', 'descartado', 'cancelado') LIMIT 1 FOR SHARE",
            l => Tuple.Create(l.GetGuid(0), l.GetString(1), Utiles.TextoONulo(l, 2)), ct, ("@c", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId))) is { } t
            ? (t.Item1, t.Item2, t.Item3)
            : null;

    /// <summary>Egresos vivos relacionados (punto 2, regla 5): se cancelan antes, en orden y a mano (F14).</summary>
    public static async Task<IReadOnlyList<object>> EgresosVivosAsync(ComandosSql sql, SesionActual sesion, Guid id, CancellationToken ct) =>
        await sql.ListarAsync<object>(
            "SELECT c.id, c.serie, c.folio, CONVERT(c.uuid USING utf8mb4), c.estado FROM fis_comprobante_relacion r " +
            "JOIN fis_comprobante c ON c.id = r.comprobante_id AND c.empresa_id = r.empresa_id AND c.sucursal_id = r.sucursal_id " +
            "WHERE r.relacionado_id = @c AND r.empresa_id = @e AND r.sucursal_id = @s AND c.tipo = 'egreso' AND c.estado NOT IN ('rechazado', 'descartado', 'cancelado') ORDER BY c.creado_en, c.id",
            l => new { id = l.GetGuid(0), serie = l.GetString(1), folio = l.GetString(2), uuid = Utiles.TextoONulo(l, 3), estado = l.GetString(4) },
            ct, ("@c", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));

    /// <summary>
    /// El límite por importe del rol en <c>fis.factura.cancelar</c> (punto 6; F14): sin límite no hay tope; sobre él, la autorización ligada a la acción, el comprobante, su total y el motivo
    /// (428 en el primer intento; un solo uso). Devuelve la autorización consumida, o nula si no hizo falta.
    /// </summary>
    public static async Task<Resultado<Guid?>> LimiteAsync(
        IPermisos permisos, IAutorizaciones autorizaciones, ComprobanteBloqueado o, string accion, string motivo, Guid? autorizacionId, string? observaciones, CancellationToken ct)
    {
        var concedido = (await permisos.DeLaSesionAsync(ct)).De(PermisosDeFiscal.FacturaCancelar);
        if (concedido is null)
        {
            return Resultado.Fallo<Guid?>(ErroresFiscales.PermisoDenegado());
        }

        if (concedido.Limite is not { } limite || o.Total <= limite)
        {
            return Resultado.Correcto<Guid?>(null);
        }

        var total = o.Total.ToString("0.00", CultureInfo.InvariantCulture);
        var huella = new Guid(SHA256.HashData(Encoding.UTF8.GetBytes($"fis.factura.{accion}|{o.Id:N}|{total}|{motivo}")).AsSpan(0, 16));
        var r = await autorizaciones.ExigirAsync(
            new PeticionDeAutorizacion(
                PermisosDeFiscal.FacturaCancelar, "fis_comprobante", huella, o.Total, UnidadDeValor.Importe, limite, MotivoRequerido: false, autorizacionId, observaciones,
                accion == "cancelar" ? "Cancelar una factura" : "Corregir y sustituir una factura",
                [new DetalleDeAutorizacion("Factura", o.Serie + o.Folio), new DetalleDeAutorizacion("Importe", total), new DetalleDeAutorizacion("Motivo", motivo)]),
            ct);
        return r.EsCorrecto ? Resultado.Correcto<Guid?>(r.Valor) : Resultado.Fallo<Guid?>(r.Error!);
    }
}
