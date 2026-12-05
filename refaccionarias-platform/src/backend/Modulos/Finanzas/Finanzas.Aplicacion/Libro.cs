using System.Data.Common;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Finanzas.Contratos;
using Plataforma.Finanzas.Dominio;

namespace Plataforma.Finanzas.Aplicacion;

/// <summary>Una línea de crédito tal como está en la base.</summary>
public sealed record LineaFila(Guid Id, Guid TerceroId, decimal Limite, int DiasPlazo, string Estado, int Version, DateTimeOffset CreadoEn, DateTimeOffset? ActualizadoEn);

/// <summary>El cliente ya bloqueado: prueba de que se tomó su candado (<c>fin_cliente_candado</c>) y su línea, si la tiene, leída con el candado puesto. Los bloqueos de documentos y saldos lo exigen.</summary>
public sealed record ClienteBloqueado(Guid EmpresaId, Guid TerceroId, LineaFila? Linea);

/// <summary>Un documento por cobrar tal como está en la base.</summary>
public sealed record DocumentoFila(
    Guid Id, Guid SucursalId, Guid TerceroId, Guid? DocumentoVentaId, string? FolioSerie, long? FolioNumero, DateOnly FechaDocumento, decimal Importe, decimal Saldo, DateOnly Vence, string Estado, int Version, string? FolioGuardado,
    string OrigenTipo)
{
    public string Folio => FolioGuardado ?? string.Empty;
}

/// <summary>Una fila del libro de aplicaciones de un documento por cobrar.</summary>
public sealed record AplicacionFila(Guid Id, Guid DocumentoCobrarId, string OrigenTipo, Guid OrigenId, string Tipo, decimal Importe, Guid? CompensaAId, DateTimeOffset CreadoEn);

/// <summary>Una aplicación del libro en el cuerpo de un evento (SPEC-FIN-001 §5.1, «Eventos publicados»).</summary>
public sealed record AplicacionDeEvento(Guid AplicacionId, Guid DocumentoPorCobrarId, OrigenDeOperacion Origen, string Tipo, decimal Importe, Guid? CompensaAId, DateTimeOffset CreadoEn);

/// <summary>Los valores finales de un documento que cambió en una llamada.</summary>
public sealed record SaldoPorCobrar(Guid DocumentoPorCobrarId, decimal Saldo, string Estado);

/// <summary>
/// El libro de documentos por cobrar: bloqueos por identificador y el único camino que mueve un saldo (BR-FIN-004). El orden de los bloqueos es siempre el mismo:
/// candado del cliente, su línea de crédito, documentos por cobrar y saldos a favor. Cada lectura que decide algo se hace con la fila ya bloqueada; la base corre en lectura
/// confirmada, así que lo leído después de bloquear es lo último confirmado.
/// </summary>
public sealed class LibroDeCobranza(ComandosSql sql, IReloj reloj, IGeneradorIdentificador identificadores)
{
    public const string SeleccionDeDocumento =
        "SELECT id, sucursal_id, tercero_id, documento_venta_id, folio_serie, folio_numero, fecha_documento, importe, saldo, vence, estado, version, folio, origen_tipo FROM fin_documento_cobrar WHERE empresa_id = @e";

    public static DocumentoFila MapaDeDocumento(DbDataReader l) =>
        new(l.GetGuid(0), l.GetGuid(1), l.GetGuid(2), Lectura.GuidONulo(l, 3), Lectura.TextoONulo(l, 4), Lectura.LargoONulo(l, 5), Lectura.Dia(l, 6), l.GetDecimal(7), l.GetDecimal(8), Lectura.Dia(l, 9), l.GetString(10), l.GetInt32(11), Lectura.TextoONulo(l, 12), l.GetString(13));

    public const string SeleccionDeLinea =
        "SELECT id, tercero_id, limite, dias_plazo, estado, version, creado_en, actualizado_en FROM fin_linea_credito WHERE empresa_id = @e";

    public static LineaFila MapaDeLinea(DbDataReader l) =>
        new(l.GetGuid(0), l.GetGuid(1), l.GetDecimal(2), l.GetInt32(3), l.GetString(4), l.GetInt32(5), ComandosSql.Fecha(l, 6), Lectura.FechaONula(l, 7));

    public const string SeleccionDeAplicacion =
        "SELECT id, documento_cobrar_id, origen_tipo, origen_id, tipo, importe, compensa_a_id, creado_en FROM fin_abono_aplicacion WHERE empresa_id = @e";

    public static AplicacionFila MapaDeAplicacion(DbDataReader l) =>
        new(l.GetGuid(0), l.GetGuid(1), l.GetString(2), l.GetGuid(3), l.GetString(4), l.GetDecimal(5), Lectura.GuidONulo(l, 6), ComandosSql.Fecha(l, 7));

    /// <summary>
    /// El primer bloqueo de toda operación que cambia o decide sobre el dinero de un cliente, sin excepción y sin ramas: su fila de <c>fin_cliente_candado</c>, que existe siempre
    /// (se crea o se toma con un solo <c>INSERT … ON DUPLICATE KEY UPDATE</c> sobre la llave primaria: quien llega segundo espera al primero, sin carrera ni interbloqueo).
    /// Con el candado ya tomado se lee y bloquea la línea. Devuelve el contexto del cliente: sin él no se puede bloquear ni leer para escribir línea, documentos ni saldos
    /// (SPEC-FIN-001 §5.1). Orden: candado, línea, documentos por identificador, saldos por identificador.
    /// </summary>
    public async Task<ClienteBloqueado> BloquearClienteAsync(Guid empresaId, Guid terceroId, CancellationToken cancelacion)
    {
        // Un solo enunciado que crea la fila o, si ya existe, la toma con candado exclusivo (el INSERT IGNORE toma uno compartido y varios a la vez se interbloquean al subirlo).
        _ = await sql.EjecutarAsync(
            "INSERT INTO fin_cliente_candado (empresa_id, tercero_id, creado_en) VALUES (@e, @t, @ahora) ON DUPLICATE KEY UPDATE creado_en = creado_en", cancelacion,
            ("@e", empresaId), ("@t", terceroId), ("@ahora", Utiles.Truncar(reloj.Ahora)));
        var linea = await sql.PrimeroAsync(SeleccionDeLinea + " AND tercero_id = @t FOR UPDATE", MapaDeLinea, cancelacion, ("@e", empresaId), ("@t", terceroId));
        return new ClienteBloqueado(empresaId, terceroId, linea);
    }

    public Task<LineaFila?> LeerLineaAsync(Guid empresaId, Guid terceroId, CancellationToken cancelacion) =>
        sql.PrimeroAsync(SeleccionDeLinea + " AND tercero_id = @t", MapaDeLinea, cancelacion, ("@e", empresaId), ("@t", terceroId));

    /// <summary>Bloquea los documentos por identificador, en orden de identificador.</summary>
    public async Task<IReadOnlyList<DocumentoFila>> BloquearDocumentosAsync(ClienteBloqueado cliente, IReadOnlyCollection<Guid> ids, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(cliente);
        if (ids.Count == 0)
        {
            return [];
        }

        var empresaId = cliente.EmpresaId;
        var ordenados = ids.Distinct().OrderBy(i => i, Comparer<Guid>.Create(Utiles.Comparar)).ToList();
        return await sql.ListarAsync(
            SeleccionDeDocumento + " AND id IN (" + Utiles.Lista("@d", ordenados.Count) + ") ORDER BY id FOR UPDATE", MapaDeDocumento, cancelacion,
            [("@e", empresaId), .. ordenados.Select((d, i) => ($"@d{i}", (object?)d))]);
    }

    /// <summary>
    /// Bloquea todos los documentos abiertos del cliente: se leen los identificadores, se bloquean por identificador en una sola lectura y se devuelven de la más antigua a la
    /// más reciente por vencimiento, fecha del documento e identificador. Lo leído ya bloqueado es lo que decide.
    /// </summary>
    public async Task<IReadOnlyList<DocumentoFila>> BloquearAbiertosAsync(ClienteBloqueado cliente, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(cliente);
        var empresaId = cliente.EmpresaId;
        var terceroId = cliente.TerceroId;
        var ids = await sql.ListarAsync(
            "SELECT id FROM fin_documento_cobrar WHERE empresa_id = @e AND tercero_id = @t AND saldo > 0 AND estado = 'abierto'", l => l.GetGuid(0), cancelacion, ("@e", empresaId), ("@t", terceroId));
        var bloqueados = await BloquearDocumentosAsync(cliente, ids, cancelacion);
        return [.. bloqueados.Where(d => d.TerceroId == terceroId && d.Saldo > 0m && d.Estado == "abierto").OrderBy(d => d.Vence).ThenBy(d => d.FechaDocumento).ThenBy(d => d.Id, Comparer<Guid>.Create(Utiles.Comparar))];
    }

    public Task<DocumentoFila?> BloquearPorVentaAsync(ClienteBloqueado cliente, Guid documentoVentaId, CancellationToken cancelacion) =>
        sql.PrimeroAsync(SeleccionDeDocumento + " AND documento_venta_id = @v FOR UPDATE", MapaDeDocumento, cancelacion, ("@e", cliente.EmpresaId), ("@v", documentoVentaId));

    public Task<DocumentoFila?> LeerPorVentaAsync(Guid empresaId, Guid documentoVentaId, CancellationToken cancelacion) =>
        sql.PrimeroAsync(SeleccionDeDocumento + " AND documento_venta_id = @v", MapaDeDocumento, cancelacion, ("@e", empresaId), ("@v", documentoVentaId));

    /// <summary>La suma de lo que el cliente debe en toda la empresa. Se pide con la línea ya bloqueada: nadie más puede mover saldos de este cliente.</summary>
    public async Task<decimal> SaldoDelClienteAsync(Guid empresaId, Guid terceroId, CancellationToken cancelacion) =>
        Convert.ToDecimal(
            await sql.EscalarAsync(
                "SELECT COALESCE(SUM(saldo), 0) FROM fin_documento_cobrar WHERE empresa_id = @e AND tercero_id = @t AND saldo > 0", cancelacion, ("@e", empresaId), ("@t", terceroId)),
            System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>Los documentos con saldo del cliente (sin bloquearlos), para calcular lo vencido.</summary>
    public Task<IReadOnlyList<(DateOnly Vence, decimal Saldo)>> ConSaldoAsync(Guid empresaId, Guid terceroId, CancellationToken cancelacion) =>
        sql.ListarAsync(
            "SELECT vence, saldo FROM fin_documento_cobrar WHERE empresa_id = @e AND tercero_id = @t AND saldo > 0", l => (Lectura.Dia(l, 0), l.GetDecimal(1)), cancelacion, ("@e", empresaId), ("@t", terceroId));

    /// <summary>
    /// Inserta una fila del libro y recalcula el saldo y el estado del documento a partir del libro completo: el saldo nunca se escribe por otro camino (BR-FIN-004).
    /// El documento debe estar bloqueado por quien llama.
    /// </summary>
    public async Task<(AplicacionDeEvento Aplicacion, SaldoPorCobrar Documento)> AplicarAsync(
        Actor actor, DocumentoFila documento, OrigenDeOperacion origen, string tipo, decimal importe, Guid? compensaAId, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentNullException.ThrowIfNull(documento);
        var id = identificadores.Nuevo();
        var ahora = Utiles.Truncar(reloj.Ahora);
        var aplicadoAntes = Convert.ToDecimal(
            await sql.EscalarAsync(
                "SELECT COALESCE(SUM(CASE WHEN tipo = 'reversa' THEN -importe ELSE importe END), 0) FROM fin_abono_aplicacion WHERE empresa_id = @e AND documento_cobrar_id = @d", cancelacion,
                ("@e", actor.EmpresaId), ("@d", documento.Id)),
            System.Globalization.CultureInfo.InvariantCulture);
        var saldoDespues = documento.Importe - aplicadoAntes - (tipo == "reversa" ? -importe : importe);
        _ = await sql.EjecutarAsync(
            "INSERT INTO fin_abono_aplicacion (id, empresa_id, sucursal_id, documento_cobrar_id, origen_tipo, origen_id, tipo, importe, compensa_a_id, saldo_despues, " + Utiles.ColumnasDeCreacion + ") "
            + "VALUES (@id, @e, @s, @d, @ot, @oi, @tipo, @imp, @c, @sd, " + Utiles.ValoresDeCreacion + ")",
            cancelacion, Utiles.Origen(actor, reloj.Ahora).Con(
                ("@id", id), ("@e", actor.EmpresaId), ("@s", actor.SucursalId), ("@d", documento.Id), ("@ot", origen.Tipo), ("@oi", origen.Id), ("@tipo", tipo), ("@imp", importe), ("@c", compensaAId), ("@sd", saldoDespues)));
        var estado = await RecalcularAsync(actor, documento, cancelacion);
        return (new AplicacionDeEvento(id, documento.Id, origen, tipo, importe, compensaAId, ahora), estado);
    }

    /// <summary>Recalcula <c>saldo</c> y <c>estado</c> del documento con la suma del libro. Un saldo fuera de <c>0..importe</c> lo rechaza la base (restricción) y revierte todo.</summary>
    public async Task<SaldoPorCobrar> RecalcularAsync(Actor actor, DocumentoFila documento, CancellationToken cancelacion)
    {
        var filas = await sql.ListarAsync(
            "SELECT COALESCE(SUM(CASE WHEN tipo = 'reversa' THEN -importe ELSE importe END), 0), COALESCE(SUM(tipo = 'cancelacion'), 0) FROM fin_abono_aplicacion "
            + "WHERE empresa_id = @e AND documento_cobrar_id = @d",
            l => (Aplicado: l.GetDecimal(0), Canceladas: Convert.ToInt64(l.GetValue(1), System.Globalization.CultureInfo.InvariantCulture)), cancelacion, ("@e", actor.EmpresaId), ("@d", documento.Id));
        var saldo = documento.Importe - filas[0].Aplicado;
        var cancelado = filas[0].Canceladas > 0 || documento.Estado == "cancelado";
        var nuevoEstado = ReglasDeFinanzas.EstadoDeDocumento(saldo, cancelado);
        _ = await sql.EjecutarAsync(
            "UPDATE fin_documento_cobrar SET saldo = @saldo, estado = @estado, " + Utiles.AsignacionDeCambio + " WHERE id = @d AND empresa_id = @e",
            cancelacion, Utiles.Origen(actor, reloj.Ahora).Con(("@saldo", saldo), ("@estado", nuevoEstado), ("@d", documento.Id), ("@e", actor.EmpresaId)));
        return new SaldoPorCobrar(documento.Id, saldo, nuevoEstado);
    }

    /// <summary>Marca como cancelado un documento ya devuelto por completo (saldo cero): el libro no lleva fila de cancelación porque no hay importe que cancelar.</summary>
    public async Task<SaldoPorCobrar> MarcarCanceladoAsync(Actor actor, DocumentoFila documento, CancellationToken cancelacion)
    {
        _ = await sql.EjecutarAsync(
            "UPDATE fin_documento_cobrar SET estado = 'cancelado', " + Utiles.AsignacionDeCambio + " WHERE id = @d AND empresa_id = @e", cancelacion, Utiles.Origen(actor, reloj.Ahora).Con(("@d", documento.Id), ("@e", actor.EmpresaId)));
        return new SaldoPorCobrar(documento.Id, documento.Saldo, "cancelado");
    }

    public Task<IReadOnlyList<AplicacionFila>> AplicacionesDeAsync(Guid empresaId, Guid documentoCobrarId, CancellationToken cancelacion) =>
        sql.ListarAsync(SeleccionDeAplicacion + " AND documento_cobrar_id = @d ORDER BY creado_en, id", MapaDeAplicacion, cancelacion, ("@e", empresaId), ("@d", documentoCobrarId));
}
