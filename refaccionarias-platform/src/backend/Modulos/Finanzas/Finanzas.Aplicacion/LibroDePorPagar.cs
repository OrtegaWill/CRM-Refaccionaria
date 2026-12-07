using System.Data.Common;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Finanzas.Contratos;
using Plataforma.Finanzas.Dominio;

namespace Plataforma.Finanzas.Aplicacion;

/// <summary>El proveedor ya bloqueado: prueba de que se tomo su candado (<c>fin_proveedor_candado</c>). Los bloqueos de documentos y saldos a favor lo exigen.</summary>
public sealed record ProveedorBloqueado(Guid EmpresaId, Guid ProveedorId);

/// <summary>Un documento por pagar tal como esta en la base.</summary>
public sealed record DocumentoPagarFila(
    Guid Id, Guid SucursalId, Guid ProveedorId, string OrigenTipo, Guid OrigenId, string FolioProveedor, DateOnly FechaDocumento, DateOnly Vence, DateOnly? FechaProgramada,
    decimal Importe, decimal Saldo, string Estado, string Moneda, int Version);

/// <summary>Una fila del libro de aplicaciones de un documento por pagar.</summary>
public sealed record AplicacionPagarFila(Guid Id, Guid DocumentoPagarId, string OrigenTipo, Guid OrigenId, string Tipo, decimal Importe, Guid? CompensaAId, DateTimeOffset CreadoEn);

/// <summary>Un saldo a favor de proveedor tal como esta en la base.</summary>
public sealed record SaldoFavorProveedorFila(Guid Id, Guid ProveedorId, string OrigenTipo, Guid OrigenId, decimal Importe, decimal Saldo, string Estado);

/// <summary>
/// El libro de documentos por pagar (SPEC-FIN-002): candado del proveedor y el unico camino que mueve un saldo (BR-FIN-004). Orden unico de bloqueos: candado del proveedor,
/// documentos por identificador, saldos a favor por identificador. Con el candado ya tomado, lo leido con <c>FOR UPDATE</c> es lo ultimo confirmado.
/// </summary>
public sealed class LibroDePorPagar(ComandosSql sql, IReloj reloj, IGeneradorIdentificador identificadores)
{
    public const string SeleccionDeDocumento =
        "SELECT id, sucursal_id, proveedor_id, origen_tipo, origen_id, folio_proveedor, fecha_documento, vence, fecha_programada, importe, saldo, estado, moneda, version FROM fin_documento_pagar WHERE empresa_id = @e";

    public static DocumentoPagarFila MapaDeDocumento(DbDataReader l) =>
        new(l.GetGuid(0), l.GetGuid(1), l.GetGuid(2), l.GetString(3), l.GetGuid(4), l.GetString(5), Lectura.Dia(l, 6), Lectura.Dia(l, 7), l.IsDBNull(8) ? null : Lectura.Dia(l, 8), l.GetDecimal(9), l.GetDecimal(10), l.GetString(11), l.GetString(12), l.GetInt32(13));

    public const string SeleccionDeAplicacion =
        "SELECT id, documento_pagar_id, origen_tipo, origen_id, tipo, importe, compensa_a_id, creado_en FROM fin_pago_proveedor_aplicacion WHERE empresa_id = @e";

    public static AplicacionPagarFila MapaDeAplicacion(DbDataReader l) =>
        new(l.GetGuid(0), l.GetGuid(1), l.GetString(2), l.GetGuid(3), l.GetString(4), l.GetDecimal(5), Lectura.GuidONulo(l, 6), ComandosSql.Fecha(l, 7));

    public const string SeleccionDeSaldoFavor = "SELECT id, proveedor_id, origen_tipo, origen_id, importe, saldo, estado FROM fin_saldo_favor_proveedor WHERE empresa_id = @e";

    public static SaldoFavorProveedorFila MapaDeSaldoFavor(DbDataReader l) => new(l.GetGuid(0), l.GetGuid(1), l.GetString(2), l.GetGuid(3), l.GetDecimal(4), l.GetDecimal(5), l.GetString(6));

    /// <summary>
    /// El primer bloqueo de toda operacion que cambia o decide sobre el dinero de un proveedor: su fila de <c>fin_proveedor_candado</c> (un solo <c>INSERT ... ON DUPLICATE KEY UPDATE</c>:
    /// quien llega segundo espera al primero, sin carrera ni interbloqueo; <c>INSERT IGNORE</c> tomaria un candado compartido y se interbloquearia).
    /// </summary>
    public async Task<ProveedorBloqueado> BloquearProveedorAsync(Guid empresaId, Guid proveedorId, CancellationToken cancelacion)
    {
        _ = await sql.EjecutarAsync(
            "INSERT INTO fin_proveedor_candado (empresa_id, tercero_id, creado_en) VALUES (@e, @t, @ahora) ON DUPLICATE KEY UPDATE creado_en = creado_en", cancelacion,
            ("@e", empresaId), ("@t", proveedorId), ("@ahora", Utiles.Truncar(reloj.Ahora)));
        return new ProveedorBloqueado(empresaId, proveedorId);
    }

    public Task<DocumentoPagarFila?> LeerPorOrigenAsync(Guid empresaId, OrigenDeOperacion origen, CancellationToken cancelacion) =>
        sql.PrimeroAsync(SeleccionDeDocumento + " AND origen_tipo = @ot AND origen_id = @oi", MapaDeDocumento, cancelacion, ("@e", empresaId), ("@ot", origen.Tipo), ("@oi", origen.Id));

    public Task<SaldoFavorProveedorFila?> LeerSaldoFavorPorOrigenAsync(Guid empresaId, OrigenDeOperacion origen, CancellationToken cancelacion) =>
        sql.PrimeroAsync(SeleccionDeSaldoFavor + " AND origen_tipo = @ot AND origen_id = @oi", MapaDeSaldoFavor, cancelacion, ("@e", empresaId), ("@ot", origen.Tipo), ("@oi", origen.Id));

    /// <summary>Bloquea un documento por identificador (con el proveedor ya bloqueado).</summary>
    public Task<DocumentoPagarFila?> BloquearDocumentoAsync(ProveedorBloqueado proveedor, Guid id, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(proveedor);
        return sql.PrimeroAsync(SeleccionDeDocumento + " AND id = @id AND proveedor_id = @p FOR UPDATE", MapaDeDocumento, cancelacion, ("@e", proveedor.EmpresaId), ("@id", id), ("@p", proveedor.ProveedorId));
    }

    /// <summary>
    /// Bloquea los documentos abiertos con saldo del proveedor en la sucursal (DN-22), del mas antiguo al mas reciente: vencimiento, fecha del documento e identificador (SPEC-FIN-002 §5.2).
    /// El proveedor debe estar bloqueado: con su candado nadie mas cambia esos saldos.
    /// </summary>
    public Task<IReadOnlyList<DocumentoPagarFila>> BloquearAbiertosAsync(ProveedorBloqueado proveedor, Guid sucursalId, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(proveedor);
        return sql.ListarAsync(
            SeleccionDeDocumento + " AND proveedor_id = @p AND sucursal_id = @s AND estado = 'abierto' AND saldo > 0 ORDER BY vence, fecha_documento, id FOR UPDATE", MapaDeDocumento, cancelacion,
            ("@e", proveedor.EmpresaId), ("@p", proveedor.ProveedorId), ("@s", sucursalId));
    }

    public Task<SaldoFavorProveedorFila?> BloquearSaldoFavorAsync(ProveedorBloqueado proveedor, Guid id, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(proveedor);
        return sql.PrimeroAsync(SeleccionDeSaldoFavor + " AND id = @id AND proveedor_id = @p FOR UPDATE", MapaDeSaldoFavor, cancelacion, ("@e", proveedor.EmpresaId), ("@id", id), ("@p", proveedor.ProveedorId));
    }

    /// <summary>Suma neta de lo aplicado al documento: la reversa resta. La cancelacion cuenta como aplicada (deja el saldo en cero).</summary>
    public async Task<decimal> AplicadoAsync(Guid empresaId, Guid documentoId, CancellationToken cancelacion) =>
        Convert.ToDecimal(
            await sql.EscalarAsync(
                "SELECT COALESCE(SUM(CASE WHEN tipo = 'reversa' THEN -importe ELSE importe END), 0) FROM fin_pago_proveedor_aplicacion WHERE empresa_id = @e AND documento_pagar_id = @d", cancelacion,
                ("@e", empresaId), ("@d", documentoId)),
            System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>Lo aplicado sin contar la cancelacion: las aplicaciones vigentes de RP-FIN-05.</summary>
    public async Task<decimal> AplicadoVigenteAsync(Guid empresaId, Guid documentoId, CancellationToken cancelacion) =>
        Convert.ToDecimal(
            await sql.EscalarAsync(
                "SELECT COALESCE(SUM(CASE WHEN tipo = 'reversa' THEN -importe WHEN tipo = 'cancelacion' THEN 0 ELSE importe END), 0) FROM fin_pago_proveedor_aplicacion WHERE empresa_id = @e AND documento_pagar_id = @d", cancelacion,
                ("@e", empresaId), ("@d", documentoId)),
            System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>Inserta una fila del libro y recalcula saldo y estado del documento con el libro completo: el saldo no se escribe por otro camino (BR-FIN-004). El documento debe estar bloqueado.</summary>
    public async Task<(Guid AplicacionId, decimal Saldo, string Estado)> AplicarAsync(
        Actor actor, DocumentoPagarFila documento, OrigenDeOperacion origen, string tipo, decimal importe, Guid? compensaAId, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(documento);
        var id = identificadores.Nuevo();
        var antes = await AplicadoAsync(actor.EmpresaId, documento.Id, cancelacion);
        var saldoDespues = documento.Importe - antes - (tipo == "reversa" ? -importe : importe);
        _ = await sql.EjecutarAsync(
            "INSERT INTO fin_pago_proveedor_aplicacion (id, empresa_id, sucursal_id, documento_pagar_id, origen_tipo, origen_id, tipo, importe, compensa_a_id, saldo_despues, " + Utiles.ColumnasDeCreacion + ") "
            + "VALUES (@id, @e, @s, @d, @ot, @oi, @tipo, @imp, @c, @sd, " + Utiles.ValoresDeCreacion + ")",
            cancelacion, Utiles.Origen(actor, reloj.Ahora).Con(
                ("@id", id), ("@e", actor.EmpresaId), ("@s", documento.SucursalId), ("@d", documento.Id), ("@ot", origen.Tipo), ("@oi", origen.Id), ("@tipo", tipo), ("@imp", importe), ("@c", compensaAId), ("@sd", saldoDespues)));
        var (saldo, estado) = await RecalcularAsync(actor, documento, cancelacion);
        return (id, saldo, estado);
    }

    /// <summary>Recalcula saldo y estado con la suma del libro. Un saldo fuera de <c>0..importe</c> lo rechaza la base y revierte todo.</summary>
    public async Task<(decimal Saldo, string Estado)> RecalcularAsync(Actor actor, DocumentoPagarFila documento, CancellationToken cancelacion)
    {
        var aplicado = await AplicadoAsync(actor.EmpresaId, documento.Id, cancelacion);
        var canceladas = Convert.ToInt64(
            await sql.EscalarAsync("SELECT COUNT(*) FROM fin_pago_proveedor_aplicacion WHERE empresa_id = @e AND documento_pagar_id = @d AND tipo = 'cancelacion'", cancelacion, ("@e", actor.EmpresaId), ("@d", documento.Id)),
            System.Globalization.CultureInfo.InvariantCulture);
        var saldo = documento.Importe - aplicado;
        var estado = ReglasDeFinanzas.EstadoDeDocumento(saldo, canceladas > 0 || documento.Estado == "cancelado");
        _ = await sql.EjecutarAsync(
            "UPDATE fin_documento_pagar SET saldo = @saldo, estado = @estado, " + Utiles.AsignacionDeCambio + " WHERE id = @d AND empresa_id = @e",
            cancelacion, Utiles.Origen(actor, reloj.Ahora).Con(("@saldo", saldo), ("@estado", estado), ("@d", documento.Id), ("@e", actor.EmpresaId)));
        return (saldo, estado);
    }

    public Task<IReadOnlyList<AplicacionPagarFila>> AplicacionesDeAsync(Guid empresaId, Guid documentoId, CancellationToken cancelacion) =>
        sql.ListarAsync(SeleccionDeAplicacion + " AND documento_pagar_id = @d ORDER BY creado_en, id", MapaDeAplicacion, cancelacion, ("@e", empresaId), ("@d", documentoId));
}
