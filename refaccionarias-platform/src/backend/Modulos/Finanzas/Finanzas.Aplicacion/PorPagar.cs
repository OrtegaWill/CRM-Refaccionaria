using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;
using Plataforma.Finanzas.Contratos;
using Plataforma.Finanzas.Dominio;
using Plataforma.Terceros.Contratos;

namespace Plataforma.Finanzas.Aplicacion;

/// <summary>
/// <see cref="IPorPagar"/> (SPEC-FIN-002 §5.1): se llama dentro de la transaccion de COM, que es su duena. Cada operacion toma primero el candado del proveedor, anota bitacora
/// y publica su evento en la misma transaccion (regla dura 11).
/// </summary>
public sealed class PorPagar(
    IContextoOperacion contexto, IConexionOperacion operacion, ComandosSql sql, LibroDePorPagar libro, ITerceros terceros, RegistroDeCambios registro, IReloj reloj, IGeneradorIdentificador identificadores) : IPorPagar
{
    public const string Moneda = "MXN";

    public async Task<Resultado<DocumentoPorPagarRegistrado>> RegistrarDocumentoAsync(
        Guid proveedorId, OrigenDeOperacion origen, string folioProveedor, DateOnly fechaDocumento, DateOnly vence, decimal importe, string moneda, CancellationToken cancelacion)
    {
        ExigirTransaccion();
        ArgumentNullException.ThrowIfNull(origen);
        var actor = Actor.De(contexto.SesionRequerida);
        var errores = new List<DetalleError>();
        ValidarOrigen(origen, errores);
        var folio = folioProveedor?.Trim() ?? string.Empty;
        if (folio.Length is 0 or > 60)
        {
            errores.Add(new DetalleError("folioProveedor", "Es obligatorio y de 60 caracteres como máximo."));
        }

        if (!ImporteValido(importe))
        {
            errores.Add(new DetalleError("importe", "Debe ser mayor que cero y de dos decimales como máximo."));
        }

        if (vence < fechaDocumento)
        {
            errores.Add(new DetalleError("vence", "No puede ser anterior a la fecha del documento."));
        }

        if (moneda != Moneda)
        {
            errores.Add(new DetalleError("moneda", "Solo se admite MXN."));
        }

        if (errores.Count > 0)
        {
            return Resultado.Fallo<DocumentoPorPagarRegistrado>(ErroresFinanzas.DatosInvalidos(errores));
        }

        if (!await EsProveedorAsync(actor.EmpresaId, proveedorId, cancelacion))
        {
            return Resultado.Fallo<DocumentoPorPagarRegistrado>(ErroresFinanzas.ProveedorNoValido());
        }

        _ = await libro.BloquearProveedorAsync(actor.EmpresaId, proveedorId, cancelacion);
        var existente = await libro.LeerPorOrigenAsync(actor.EmpresaId, origen, cancelacion);
        if (existente is not null)
        {
            return Igual(existente, proveedorId, folio, fechaDocumento, vence, importe)
                ? Resultado.Correcto(new DocumentoPorPagarRegistrado(existente.Id, existente.Saldo))
                : Resultado.Fallo<DocumentoPorPagarRegistrado>(ErroresFinanzas.OrigenPorPagarConDatosDistintos(existente.Id));
        }

        var id = identificadores.Nuevo();
        try
        {
            _ = await sql.EjecutarAsync(
                "INSERT INTO fin_documento_pagar (id, empresa_id, sucursal_id, proveedor_id, origen_tipo, origen_id, folio_proveedor, fecha_documento, vence, importe, saldo, estado, moneda, " + Utiles.ColumnasDeCreacion + ") "
                + "VALUES (@id, @e, @s, @p, @ot, @oi, @fol, @f, @vence, @imp, @imp, 'abierto', 'MXN', " + Utiles.ValoresDeCreacion + ")",
                cancelacion, Utiles.Origen(actor, reloj.Ahora).Con(
                    ("@id", id), ("@e", actor.EmpresaId), ("@s", actor.SucursalId), ("@p", proveedorId), ("@ot", origen.Tipo), ("@oi", origen.Id), ("@fol", folio), ("@f", fechaDocumento), ("@vence", vence), ("@imp", importe)));
        }
        catch (Exception ex) when (RespuestasApi.EsLlaveRepetida(ex))
        {
            var otro = await libro.LeerPorOrigenAsync(actor.EmpresaId, origen, cancelacion);
            return otro is not null && Igual(otro, proveedorId, folio, fechaDocumento, vence, importe)
                ? Resultado.Correcto(new DocumentoPorPagarRegistrado(otro.Id, otro.Saldo))
                : Resultado.Fallo<DocumentoPorPagarRegistrado>(ErroresFinanzas.OrigenPorPagarConDatosDistintos(otro?.Id ?? Guid.Empty));
        }

        await registro.BitacoraAsync(
            "fin_documento_pagar", id, "crear", null,
            new Dictionary<string, object?>
            {
                ["proveedor_id"] = proveedorId,
                ["origen_tipo"] = origen.Tipo,
                ["origen_id"] = origen.Id,
                ["folio_proveedor"] = folio,
                ["importe"] = importe,
                ["vence"] = vence.ToString("O", System.Globalization.CultureInfo.InvariantCulture),
            },
            cancelacion);
        await registro.EventoAsync(
            actor, EventosDeFinanzas.DocumentoPagarRegistrado,
            new { documentoPorPagarId = id, proveedorId, origen, folioProveedor = folio, fechaDocumento, vence, importe, saldo = importe, moneda = Moneda }, cancelacion);
        return Resultado.Correcto(new DocumentoPorPagarRegistrado(id, importe));
    }

    public async Task<Resultado<SaldoFavorProveedorRegistrado>> RegistrarSaldoFavorAsync(Guid proveedorId, OrigenDeOperacion origen, decimal importe, CancellationToken cancelacion)
    {
        ExigirTransaccion();
        ArgumentNullException.ThrowIfNull(origen);
        var actor = Actor.De(contexto.SesionRequerida);
        var errores = new List<DetalleError>();
        ValidarOrigen(origen, errores);
        if (!ImporteValido(importe))
        {
            errores.Add(new DetalleError("importe", "Debe ser mayor que cero y de dos decimales como máximo."));
        }

        if (errores.Count > 0)
        {
            return Resultado.Fallo<SaldoFavorProveedorRegistrado>(ErroresFinanzas.DatosInvalidos(errores));
        }

        if (!await EsProveedorAsync(actor.EmpresaId, proveedorId, cancelacion))
        {
            return Resultado.Fallo<SaldoFavorProveedorRegistrado>(ErroresFinanzas.ProveedorNoValido());
        }

        _ = await libro.BloquearProveedorAsync(actor.EmpresaId, proveedorId, cancelacion);
        var existente = await libro.LeerSaldoFavorPorOrigenAsync(actor.EmpresaId, origen, cancelacion);
        if (existente is not null)
        {
            return existente.ProveedorId == proveedorId && existente.Importe == importe
                ? Resultado.Correcto(new SaldoFavorProveedorRegistrado(existente.Id))
                : Resultado.Fallo<SaldoFavorProveedorRegistrado>(ErroresFinanzas.OrigenPorPagarConDatosDistintos(existente.Id));
        }

        var id = identificadores.Nuevo();
        try
        {
            _ = await sql.EjecutarAsync(
                "INSERT INTO fin_saldo_favor_proveedor (id, empresa_id, sucursal_id, proveedor_id, origen_tipo, origen_id, importe, saldo, estado, " + Utiles.ColumnasDeCreacion + ") "
                + "VALUES (@id, @e, @s, @p, @ot, @oi, @imp, @imp, 'vigente', " + Utiles.ValoresDeCreacion + ")",
                cancelacion, Utiles.Origen(actor, reloj.Ahora).Con(("@id", id), ("@e", actor.EmpresaId), ("@s", actor.SucursalId), ("@p", proveedorId), ("@ot", origen.Tipo), ("@oi", origen.Id), ("@imp", importe)));
        }
        catch (Exception ex) when (RespuestasApi.EsLlaveRepetida(ex))
        {
            var otro = await libro.LeerSaldoFavorPorOrigenAsync(actor.EmpresaId, origen, cancelacion);
            return otro is not null && otro.ProveedorId == proveedorId && otro.Importe == importe
                ? Resultado.Correcto(new SaldoFavorProveedorRegistrado(otro.Id))
                : Resultado.Fallo<SaldoFavorProveedorRegistrado>(ErroresFinanzas.OrigenPorPagarConDatosDistintos(otro?.Id ?? Guid.Empty));
        }

        await registro.BitacoraAsync(
            "fin_saldo_favor_proveedor", id, "crear", null, new Dictionary<string, object?> { ["proveedor_id"] = proveedorId, ["origen_tipo"] = origen.Tipo, ["origen_id"] = origen.Id, ["importe"] = importe }, cancelacion);
        await registro.EventoAsync(
            actor, EventosDeFinanzas.SaldoFavorProveedorMovido, new { proveedorId, movimiento = "alta", saldoFavorId = id, origen, importe, saldo = importe }, cancelacion);
        return Resultado.Correcto(new SaldoFavorProveedorRegistrado(id));
    }

    public async Task<Resultado<PorPagarCancelado>> CancelarAsync(OrigenDeOperacion origen, CancellationToken cancelacion)
    {
        ExigirTransaccion();
        ArgumentNullException.ThrowIfNull(origen);
        var actor = Actor.De(contexto.SesionRequerida);
        var errores = new List<DetalleError>();
        ValidarOrigen(origen, errores);
        if (errores.Count > 0)
        {
            return Resultado.Fallo<PorPagarCancelado>(ErroresFinanzas.DatosInvalidos(errores));
        }

        var documentoPrevio = await libro.LeerPorOrigenAsync(actor.EmpresaId, origen, cancelacion);
        if (documentoPrevio is not null)
        {
            var proveedor = await libro.BloquearProveedorAsync(actor.EmpresaId, documentoPrevio.ProveedorId, cancelacion);
            var documento = await libro.BloquearDocumentoAsync(proveedor, documentoPrevio.Id, cancelacion);
            if (documento is null)
            {
                return Resultado.Fallo<PorPagarCancelado>(ErroresFinanzas.NoExiste());
            }

            if (documento.Estado == "cancelado")
            {
                return Resultado.Correcto(new PorPagarCancelado(true));
            }

            // Con el documento bloqueado, el libro es la verdad: RP-FIN-05.
            var vigente = await libro.AplicadoVigenteAsync(actor.EmpresaId, documento.Id, cancelacion);
            if (vigente > 0m)
            {
                return Resultado.Fallo<PorPagarCancelado>(ErroresFinanzas.PorPagarConAplicacionesVigentes(vigente));
            }

            var (aplicacionId, saldo, estado) = await libro.AplicarAsync(actor, documento, origen, "cancelacion", documento.Importe, null, cancelacion);
            await registro.BitacoraAsync(
                "fin_documento_pagar", documento.Id, "cancelar", new Dictionary<string, object?> { ["estado"] = documento.Estado, ["saldo"] = documento.Saldo },
                new Dictionary<string, object?> { ["estado"] = estado, ["saldo"] = saldo, ["aplicacion_id"] = aplicacionId }, cancelacion);
            await registro.EventoAsync(
                actor, EventosDeFinanzas.DocumentoPagarCancelado, new { documentoPorPagarId = documento.Id, proveedorId = documento.ProveedorId, origen, importeCancelado = documento.Importe, aplicacionId }, cancelacion);
            return Resultado.Correcto(new PorPagarCancelado(true));
        }

        var favorPrevio = await libro.LeerSaldoFavorPorOrigenAsync(actor.EmpresaId, origen, cancelacion);
        if (favorPrevio is null)
        {
            return Resultado.Fallo<PorPagarCancelado>(ErroresFinanzas.NoExiste());
        }

        var bloqueado = await libro.BloquearProveedorAsync(actor.EmpresaId, favorPrevio.ProveedorId, cancelacion);
        var favor = await libro.BloquearSaldoFavorAsync(bloqueado, favorPrevio.Id, cancelacion);
        if (favor is null)
        {
            return Resultado.Fallo<PorPagarCancelado>(ErroresFinanzas.NoExiste());
        }

        if (favor.Estado == "cancelado")
        {
            return Resultado.Correcto(new PorPagarCancelado(true));
        }

        var usado = Convert.ToDecimal(
            await sql.EscalarAsync(
                "SELECT COALESCE(SUM(CASE WHEN compensa_a_id IS NOT NULL THEN -importe ELSE importe END), 0) FROM fin_saldo_favor_proveedor_aplicacion WHERE empresa_id = @e AND saldo_favor_id = @sf", cancelacion,
                ("@e", actor.EmpresaId), ("@sf", favor.Id)),
            System.Globalization.CultureInfo.InvariantCulture);
        if (usado > 0m)
        {
            return Resultado.Fallo<PorPagarCancelado>(ErroresFinanzas.PorPagarConAplicacionesVigentes(usado));
        }

        _ = await sql.EjecutarAsync(
            "UPDATE fin_saldo_favor_proveedor SET estado = 'cancelado', saldo = 0, " + Utiles.AsignacionDeCambio + " WHERE id = @id AND empresa_id = @e", cancelacion,
            Utiles.Origen(actor, reloj.Ahora).Con(("@id", favor.Id), ("@e", actor.EmpresaId)));
        await registro.BitacoraAsync(
            "fin_saldo_favor_proveedor", favor.Id, "cancelar", new Dictionary<string, object?> { ["estado"] = favor.Estado, ["saldo"] = favor.Saldo },
            new Dictionary<string, object?> { ["estado"] = "cancelado", ["saldo"] = 0m }, cancelacion);
        await registro.EventoAsync(
            actor, EventosDeFinanzas.SaldoFavorProveedorMovido, new { proveedorId = favor.ProveedorId, movimiento = "cancelacion", saldoFavorId = favor.Id, origen, importe = favor.Importe, saldo = 0m }, cancelacion);
        return Resultado.Correcto(new PorPagarCancelado(true));
    }

    public async Task<PorPagarConsultado?> ConsultarAsync(OrigenDeOperacion origen, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(origen);
        var empresaId = contexto.SesionRequerida.EmpresaId;
        var d = await libro.LeerPorOrigenAsync(empresaId, origen, cancelacion);
        if (d is not null)
        {
            return new PorPagarConsultado(d.Id, d.Importe, d.Saldo, d.Estado);
        }

        var f = await libro.LeerSaldoFavorPorOrigenAsync(empresaId, origen, cancelacion);
        return f is null ? null : new PorPagarConsultado(f.Id, f.Importe, f.Saldo, f.Estado == "cancelado" ? "cancelado" : f.Saldo > 0m ? "vigente" : "agotado");
    }

    private static bool ImporteValido(decimal importe) => importe > 0m && ReglasDeFinanzas.EsImporteValido(importe);

    private static void ValidarOrigen(OrigenDeOperacion origen, List<DetalleError> errores)
    {
        if (string.IsNullOrWhiteSpace(origen.Tipo) || origen.Tipo.Length > 60 || origen.Id == Guid.Empty)
        {
            errores.Add(new DetalleError("origen", "Es obligatorio: tipo (60 caracteres como máximo) e identificador."));
        }
    }

    private static bool Igual(DocumentoPagarFila d, Guid proveedorId, string folio, DateOnly fecha, DateOnly vence, decimal importe) =>
        d.ProveedorId == proveedorId && d.FolioProveedor == folio && d.FechaDocumento == fecha && d.Vence == vence && d.Importe == importe;

    private async Task<bool> EsProveedorAsync(Guid empresaId, Guid proveedorId, CancellationToken cancelacion)
    {
        var t = await terceros.ObtenerAsync(empresaId, proveedorId, cancelacion);
        return t is { EsPublicoGeneral: false, Estado: "activo" } && t.Roles.Contains("proveedor");
    }

    private void ExigirTransaccion()
    {
        if (operacion.Transaccion is null)
        {
            throw new InvalidOperationException("El contrato de por pagar se llama dentro de la transacción de la compra que lo usa (SPEC-FIN-002 §5.1).");
        }
    }
}
