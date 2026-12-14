using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Fiscal.Aplicacion.Cola;
using Plataforma.Fiscal.Aplicacion.Proveedores;

namespace Plataforma.Fiscal.Aplicacion.Comprobantes;

public sealed record PeticionDeSustitucion(
    Guid? ComprobanteId, Guid? ReceptorTerceroId, string? UsoCfdi, string? FormaPago, string? Observaciones, Guid? AutorizacionId, int? Version);

/// <summary>
/// <c>POST /comprobantes/{id}/sustituir</c> (SPEC-FIS-001 §6.1 punto 13, «Corregir y sustituir», motivo 01): crea otro <c>ingreso</c> de la misma venta con documento <c>sustituye</c>,
/// <c>sustituye_a_id</c> y relación 04. <b>El original no se toca hasta que el sustituto está timbrado</b>: entonces la cola encola su cancelación con 01 y el folio del sustituto.
/// Una sustitución a la vez; con egresos vivos no se sustituye (F14); una global no se sustituye en E1 (F7). Si la cancelación del original no procedió y hay dos vigentes, pedirlo otra vez
/// vuelve a encolar la cancelación del original con el mismo sustituto.
/// </summary>
public sealed class SustituirComprobante(
    IConexionOperacion operacion, ComandosSql sql, IReloj reloj, IPermisos permisos, IAutorizaciones autorizaciones, ProcesadorDeCola cola, SolicitarComprobante solicitar,
    RegistroFiscal registro, IGeneradorIdentificador identificadores, LecturaDeComprobantes lectura)
{
    public async Task<Resultado<ResultadoDeSolicitud>> SustituirAsync(SesionActual sesion, Guid id, PeticionDeSustitucion p, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(p);
        var errores = new List<DetalleError>();
        if (p.ComprobanteId is null || p.ComprobanteId == Guid.Empty)
        {
            errores.Add(new DetalleError("comprobanteId", "Es obligatorio."));
        }

        if (string.IsNullOrWhiteSpace(p.UsoCfdi))
        {
            errores.Add(new DetalleError("usoCfdi", "Es obligatorio."));
        }

        var observaciones = p.Observaciones?.Trim();
        if (string.IsNullOrEmpty(observaciones) || observaciones.Length > CancelarComprobante.MaximoDeObservaciones)
        {
            errores.Add(new DetalleError("observaciones", $"Es obligatorio: qué se corrige (hasta {CancelarComprobante.MaximoDeObservaciones} caracteres)."));
        }

        if (p.Version is null)
        {
            errores.Add(new DetalleError("version", "Es obligatorio."));
        }

        if (errores.Count > 0)
        {
            return Resultado.Fallo<ResultadoDeSolicitud>(ErroresFiscales.DatosInvalidos(errores));
        }

        var nuevoId = p.ComprobanteId!.Value;
        return await operacion.EjecutarAsync(
            async ct =>
            {
                // El mismo comprobanteId: el sustituto ya pedido (200) o un identificador usado con otros datos (409).
                if (await sql.ContarAsync("SELECT COUNT(*) FROM fis_comprobante WHERE id = @n AND empresa_id = @e", ct, ("@n", nuevoId), ("@e", sesion.EmpresaId)) > 0)
                {
                    return await ExistenteAsync(sesion, id, nuevoId, ct);
                }

                var o = await ReglasDeCancelacion.BloquearAsync(sql, sesion, id, ct);
                if (o is null)
                {
                    return Resultado.Fallo<ResultadoDeSolicitud>(ErroresFiscales.NoExiste("Comprobante"));
                }

                // Otra petición con el mismo comprobanteId pudo confirmar mientras se esperaba el bloqueo.
                if (await sql.ContarAsync("SELECT COUNT(*) FROM fis_comprobante WHERE id = @n AND empresa_id = @e FOR SHARE", ct, ("@n", nuevoId), ("@e", sesion.EmpresaId)) > 0)
                {
                    return await ExistenteAsync(sesion, id, nuevoId, ct);
                }

                if (o.Version != p.Version)
                {
                    return Resultado.Fallo<ResultadoDeSolicitud>(ErroresFiscales.VersionObsoleta("Comprobante"));
                }

                if (o.Tipo != SolicitarComprobante.Tipo)
                {
                    return Resultado.Fallo<ResultadoDeSolicitud>(ErroresFiscales.TransicionNoValida("Solo se sustituye la factura de una venta; una global o una nota de crédito no se sustituyen en E1 (F7)"));
                }

                if (o.Estado != "timbrado")
                {
                    return Resultado.Fallo<ResultadoDeSolicitud>(ErroresFiscales.TransicionNoValida("Solo se sustituye un comprobante timbrado"));
                }

                var vivo = await ReglasDeCancelacion.SustitutoVivoAsync(sql, sesion, id, ct);
                if (vivo is { Estado: not "timbrado" })
                {
                    return Resultado.Fallo<ResultadoDeSolicitud>(ErroresFiscales.SustitucionEnCurso());
                }

                var autorizacion = await ReglasDeCancelacion.LimiteAsync(permisos, autorizaciones, o, "sustituir", ProcesadorDeCola.MotivoSustitucion, p.AutorizacionId, observaciones, ct);
                if (!autorizacion.EsCorrecto)
                {
                    return Resultado.Fallo<ResultadoDeSolicitud>(autorizacion.Error!);
                }

                if (await ReglasDeCancelacion.EgresosVivosAsync(sql, sesion, id, ct) is { Count: > 0 } egresos)
                {
                    return Resultado.Fallo<ResultadoDeSolicitud>(ErroresFiscales.ConRelacionados(egresos));
                }

                var ahora = Utiles.Truncar(reloj.Ahora);
                if (vivo is { } timbrado)
                {
                    // Dos vigentes (la cancelación del original no procedió): se vuelve a pedir con el mismo sustituto (S9, pregunta 3).
                    _ = await cola.EncolarCancelacionAsync(
                        sesion.EmpresaId, sesion.SucursalId, id, ProcesadorDeCola.MotivoSustitucion, timbrado.Uuid, null, observaciones, sesion.UsuarioId, sesion.DispositivoId, ahora, ct);
                    await BitacoraAsync(sesion, o, timbrado.Id, autorizacion.Valor, observaciones!, "sustituirOtraVez", ahora, ct);
                    return Resultado.Correcto(new ResultadoDeSolicitud(true, (await lectura.ObtenerAsync(sesion.EmpresaId, sesion.SucursalId, timbrado.Id, ct))!));
                }

                // El consolidado (IT-613 D2) ampara varias ventas: sustituirlo queda para otra ficha.
                if (await sql.ContarAsync(
                    "SELECT COUNT(*) FROM fis_comprobante_documento WHERE comprobante_id = @c AND empresa_id = @e AND sucursal_id = @s AND papel = 'ampara' AND activo = 1",
                    ct, ("@c", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId)) > 1)
                {
                    return Resultado.Fallo<ResultadoDeSolicitud>(ErroresFiscales.TransicionNoValida("Un comprobante consolidado no se sustituye; cancélelo y vuelva a facturar"));
                }

                var documento = await sql.EscalarAsync(
                    "SELECT documento_venta_id FROM fis_comprobante_documento WHERE comprobante_id = @c AND empresa_id = @e AND sucursal_id = @s AND papel = 'ampara' AND activo = 1",
                    ct, ("@c", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));
                if (documento is not Guid d)
                {
                    return Resultado.Fallo<ResultadoDeSolicitud>(ErroresFiscales.TransicionNoValida("El comprobante no ampara una venta"));
                }

                // Sin pedir otro, el sustituto conserva el receptor del original (en la venta al público, quien la pidió; F15).
                var receptor = p.ReceptorTerceroId ?? await sql.EscalarAsync(
                    "SELECT receptor_tercero_id FROM fis_comprobante WHERE id = @c AND empresa_id = @e AND sucursal_id = @s", ct, ("@c", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId)) as Guid?;

                var r = await solicitar.SustitutoEnTransaccionAsync(
                    sesion, new PeticionDeComprobante(nuevoId, d, receptor, p.UsoCfdi, p.FormaPago, null, null), new SolicitarComprobante.Sustitucion(id, o.Uuid!), ct);
                if (!r.EsCorrecto)
                {
                    return r.Error!.Codigo == SolicitarComprobante.Carrera ? Resultado.Fallo<ResultadoDeSolicitud>(ErroresFiscales.ComprobanteYaRegistrado()) : r;
                }

                await BitacoraAsync(sesion, o, nuevoId, autorizacion.Valor, observaciones!, "sustituir", ahora, ct);
                return r;
            },
            cancelacion);
    }

    private async Task<Resultado<ResultadoDeSolicitud>> ExistenteAsync(SesionActual sesion, Guid originalId, Guid nuevoId, CancellationToken ct)
    {
        var sustituye = await sql.EscalarAsync(
            "SELECT sustituye_a_id FROM fis_comprobante WHERE id = @n AND empresa_id = @e AND sucursal_id = @s", ct, ("@n", nuevoId), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));
        return sustituye is Guid b && b == originalId
            ? Resultado.Correcto(new ResultadoDeSolicitud(true, (await lectura.ObtenerAsync(sesion.EmpresaId, sesion.SucursalId, nuevoId, ct))!))
            : Resultado.Fallo<ResultadoDeSolicitud>(ErroresFiscales.ComprobanteYaRegistrado());
    }

    private async Task BitacoraAsync(SesionActual sesion, ComprobanteBloqueado o, Guid sustitutoId, Guid? autorizacionId, string observaciones, string accion, DateTimeOffset ahora, CancellationToken ct)
    {
        _ = await sql.EjecutarAsync(
            "INSERT INTO fis_bitacora (id, empresa_id, sucursal_id, comprobante_id, operacion, resultado, mensaje, referencia, creado_en, creado_por, dispositivo_id) " +
            "VALUES (@id, @e, @s, @c, 'sustituir', @r, @m, @ref, @ahora, @u, @d)",
            ct, ("@id", identificadores.Nuevo()), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@c", o.Id), ("@r", accion), ("@m", observaciones),
            ("@ref", ReferenciaDeEnvio.De(o.Id).Valor), ("@ahora", ahora), ("@u", sesion.UsuarioId), ("@d", sesion.DispositivoId));
        await registro.BitacoraAsync(
            "fis_comprobante",
            o.Id,
            accion,
            new Dictionary<string, object?> { ["estado"] = o.Estado, ["version"] = o.Version },
            new Dictionary<string, object?> { ["sustitutoId"] = sustitutoId, ["autorizacionId"] = autorizacionId, ["observaciones"] = observaciones },
            ct);
    }
}
