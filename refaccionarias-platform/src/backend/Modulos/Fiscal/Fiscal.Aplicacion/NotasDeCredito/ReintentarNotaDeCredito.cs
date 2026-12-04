using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Fiscal.Aplicacion.Comprobantes;
using Plataforma.Ventas.Contratos;

namespace Plataforma.Fiscal.Aplicacion.NotasDeCredito;

public sealed record PeticionDeReintento(Guid? ComprobanteId, string? Motivo, int? Version);

/// <summary>
/// <c>POST /comprobantes/{id}/reintentar</c> (SPEC-FIS-001, enmienda de DEC-195; BR-FIS-003): una persona vuelve a pedir la nota de crédito cuyo egreso terminó <c>rechazado</c>,
/// <c>descartado</c> o <c>cancelado</c>. En una transacción, y sin llamar al proveedor, nace un egreso nuevo con los datos vigentes, armado por el mismo camino que la tarea
/// (<see cref="EmisionDeNotasDeCredito"/>). Si falta algo no se guarda nada. El fallido no cambia. No hay repetición automática.
/// </summary>
public sealed class ReintentarNotaDeCredito(
    IConexionOperacion operacion, ComandosSql sql, EmisionDeNotasDeCredito emision, IDocumentosParaIntegracion documentos, LecturaDeComprobantes lectura)
{
    public const int MaximoDeMotivo = 300;

    /// <summary>
    /// Verdadero (1) si la devolución del egreso <c>c</c> tiene un egreso vivo. Comparte las reglas con <c>acciones</c> y con el filtro <c>reintentable</c>.
    /// </summary>
    internal const string DevolucionConEgresoVivo =
        "EXISTS (SELECT 1 FROM fis_comprobante_documento m " +
        "JOIN fis_comprobante_documento v ON v.devolucion_id = m.devolucion_id AND v.empresa_id = m.empresa_id AND v.sucursal_id = m.sucursal_id AND v.papel = 'corrige' AND v.activo = 1 " +
        "JOIN fis_comprobante g ON g.id = v.comprobante_id AND g.empresa_id = v.empresa_id AND g.sucursal_id = v.sucursal_id AND g.estado NOT IN ('rechazado', 'descartado', 'cancelado') " +
        "WHERE m.comprobante_id = c.id AND m.empresa_id = c.empresa_id AND m.sucursal_id = c.sucursal_id AND m.papel = 'corrige')";

    /// <summary>Un egreso <c>c</c> que admite el reintento: fallido, sin reintento propio y sin otro egreso vivo de su devolución.</summary>
    internal const string CondicionReintentable =
        "c.tipo = 'egreso' AND c.estado IN ('rechazado', 'descartado', 'cancelado') " +
        "AND NOT EXISTS (SELECT 1 FROM fis_comprobante h WHERE h.reintento_de_id = c.id AND h.empresa_id = c.empresa_id AND h.sucursal_id = c.sucursal_id) " +
        "AND NOT " + DevolucionConEgresoVivo;

    public async Task<Resultado<ResultadoDeSolicitud>> ReintentarAsync(SesionActual sesion, Guid id, PeticionDeReintento p, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(p);
        var errores = new List<DetalleError>();
        if (p.ComprobanteId is null || p.ComprobanteId == Guid.Empty)
        {
            errores.Add(new DetalleError("comprobanteId", "Es obligatorio."));
        }

        var motivo = p.Motivo?.Trim();
        if (string.IsNullOrEmpty(motivo) || motivo.Length > MaximoDeMotivo)
        {
            errores.Add(new DetalleError("motivo", $"Es obligatorio: qué se corrigió (hasta {MaximoDeMotivo} caracteres)."));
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
        (string, object?)[] es = [("@e", sesion.EmpresaId), ("@s", sesion.SucursalId)];
        return await operacion.EjecutarAsync(
            async ct =>
            {
                // El mismo comprobanteId: el reintento ya pedido (200) o un identificador usado con otros datos (409).
                if (await ExistenteAsync(sesion, id, nuevoId, string.Empty, ct) is { } antes)
                {
                    return antes;
                }

                var fallido = Utiles.Primero(await sql.ListarAsync(
                    "SELECT tipo, estado, version FROM fis_comprobante WHERE id = @c AND empresa_id = @e AND sucursal_id = @s FOR UPDATE",
                    l => Tuple.Create(l.GetString(0), l.GetString(1), l.GetInt32(2)), ct, [.. es, ("@c", id)]));
                if (fallido is null)
                {
                    return Resultado.Fallo<ResultadoDeSolicitud>(ErroresFiscales.NoExiste("Comprobante"));
                }

                // Otra petición con el mismo comprobanteId pudo confirmar mientras se esperaba el bloqueo.
                if (await ExistenteAsync(sesion, id, nuevoId, " FOR SHARE", ct) is { } mientras)
                {
                    return mientras;
                }

                var (tipo, estado, version) = fallido;
                if (version != p.Version)
                {
                    return Resultado.Fallo<ResultadoDeSolicitud>(ErroresFiscales.VersionObsoleta("Comprobante"));
                }

                if (tipo != EmisionDeNotasDeCredito.Tipo || estado is not ("rechazado" or "descartado" or "cancelado"))
                {
                    return Resultado.Fallo<ResultadoDeSolicitud>(ErroresFiscales.TransicionNoValida("Solo se reintenta una nota de crédito rechazada, descartada o cancelada"));
                }

                if (await ReintentoDeAsync(sesion, id, ct) is { } reintento)
                {
                    return Resultado.Fallo<ResultadoDeSolicitud>(ErroresFiscales.NotaYaReintentada(reintento));
                }

                var origen = Utiles.Primero(await sql.ListarAsync(
                    "SELECT documento_venta_id, devolucion_id FROM fis_comprobante_documento WHERE comprobante_id = @c AND empresa_id = @e AND sucursal_id = @s AND papel = 'corrige'",
                    l => Tuple.Create(l.GetGuid(0), l.GetGuid(1)), ct, [.. es, ("@c", id)]));
                if (origen is null)
                {
                    return Resultado.Fallo<ResultadoDeSolicitud>(ErroresFiscales.TransicionNoValida("La nota de crédito no viene de una devolución"));
                }

                var (documentoId, devolucionId) = origen;
                if (await EgresoVivoAsync(sesion, devolucionId, ct) is { } vivo)
                {
                    return Resultado.Fallo<ResultadoDeSolicitud>(ErroresFiscales.NotaYaViva(vivo));
                }

                var devolucion = (await documentos.DevolucionesAsync(sesion.EmpresaId, sesion.SucursalId, [documentoId], ct)).FirstOrDefault(d => d.Id == devolucionId);
                if (devolucion is null)
                {
                    return Resultado.Fallo<ResultadoDeSolicitud>(ErroresFiscales.TransicionNoValida("La devolución de la nota de crédito no se encontró"));
                }

                var configuracion = await emision.ConfiguracionAsync(sesion.SucursalId, ct);
                var intento = await emision.EmitirAsync(
                    sesion.EmpresaId, sesion.SucursalId, devolucion, configuracion, new ReintentoPedido(sesion, id, nuevoId, motivo!), ct);
                return intento.Resultado switch
                {
                    ResultadoDeNotaDeCredito.Emitida => Resultado.Correcto(new ResultadoDeSolicitud(false, (await lectura.ObtenerAsync(sesion.EmpresaId, sesion.SucursalId, nuevoId, ct))!)),
                    ResultadoDeNotaDeCredito.Carrera => Resultado.Fallo<ResultadoDeSolicitud>(await CarreraAsync(sesion, id, devolucionId, ct)),
                    _ => Resultado.Fallo<ResultadoDeSolicitud>(intento.Causa!),
                };
            },
            cancelacion);
    }

    private async Task<Resultado<ResultadoDeSolicitud>?> ExistenteAsync(SesionActual sesion, Guid id, Guid nuevoId, string bloqueo, CancellationToken ct)
    {
        var existente = Utiles.Primero(await sql.ListarAsync(
            "SELECT sucursal_id, reintento_de_id FROM fis_comprobante WHERE id = @n AND empresa_id = @e" + bloqueo,
            l => Tuple.Create(l.GetGuid(0), Utiles.GuidONulo(l, 1)), ct, ("@n", nuevoId), ("@e", sesion.EmpresaId)));
        if (existente is null)
        {
            return null;
        }

        return existente.Item1 == sesion.SucursalId && existente.Item2 == id
            ? Resultado.Correcto(new ResultadoDeSolicitud(true, (await lectura.ObtenerAsync(sesion.EmpresaId, sesion.SucursalId, nuevoId, ct))!))
            : Resultado.Fallo<ResultadoDeSolicitud>(ErroresFiscales.ComprobanteYaRegistrado());
    }

    /// <summary>La llave única chocó al escribir: se dice cuál de las tres cosas pasó.</summary>
    private async Task<ErrorRegla> CarreraAsync(SesionActual sesion, Guid id, Guid devolucionId, CancellationToken ct)
    {
        if (await ReintentoDeAsync(sesion, id, ct) is { } reintento)
        {
            return ErroresFiscales.NotaYaReintentada(reintento);
        }

        return await EgresoVivoAsync(sesion, devolucionId, ct) is { } vivo ? ErroresFiscales.NotaYaViva(vivo) : ErroresFiscales.ComprobanteYaRegistrado();
    }

    private async Task<object?> ReintentoDeAsync(SesionActual sesion, Guid id, CancellationToken ct) =>
        await sql.ListarAsync<object>(
            "SELECT id, CONCAT(serie, folio), estado FROM fis_comprobante WHERE reintento_de_id = @c AND empresa_id = @e AND sucursal_id = @s",
            l => new { id = l.GetGuid(0), folio = l.GetString(1), estado = l.GetString(2) }, ct, ("@c", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId)) is [var primero, ..] ? primero : null;

    private async Task<object?> EgresoVivoAsync(SesionActual sesion, Guid devolucionId, CancellationToken ct) =>
        await sql.ListarAsync<object>(
            "SELECT c.id, CONCAT(c.serie, c.folio), c.estado FROM fis_comprobante_documento d " +
            "JOIN fis_comprobante c ON c.id = d.comprobante_id AND c.empresa_id = d.empresa_id AND c.sucursal_id = d.sucursal_id " +
            "WHERE d.devolucion_id = @dev AND d.empresa_id = @e AND d.sucursal_id = @s AND d.papel = 'corrige' AND d.activo = 1 AND c.estado NOT IN ('rechazado', 'descartado', 'cancelado')",
            l => new { id = l.GetGuid(0), folio = l.GetString(1), estado = l.GetString(2) }, ct, ("@dev", devolucionId), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId)) is [var primero, ..] ? primero : null;
}
