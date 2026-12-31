using System.Text.Json.Serialization;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;
using Plataforma.Finanzas.Contratos;
using Plataforma.Finanzas.Dominio;
using Plataforma.Terceros.Contratos;

namespace Plataforma.Finanzas.Aplicacion;

public sealed record AplicacionDeDocumentoDto(Guid Id, string Tipo, Guid OrigenId, decimal Importe, DateTimeOffset CreadoEn, Guid? CompensaAId);

public sealed record DocumentoPorCobrarDto(
    Guid Id, Guid TerceroId, Guid? DocumentoVentaId, string Folio, DateOnly FechaDocumento, decimal Importe, decimal Saldo, DateOnly Vence, bool Vencido, int DiasVencido, string Estado, Guid SucursalId,
    IReadOnlyList<AplicacionDeDocumentoDto>? Aplicaciones, string Origen,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ReferenciaAnterior,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? CargaId,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Guid? PartidaId);

/// <summary>De dónde viene un saldo inicial: la partida, su carga y la referencia del sistema anterior.</summary>
internal sealed record PartidaDeOrigen(Guid PartidaId, Guid CargaId, string Referencia);

public sealed record DocumentoDeMovimiento(Guid Id, string Folio);

public sealed record MovimientoDeCuenta(
    DateTimeOffset Fecha, string Tipo, DocumentoDeMovimiento Documento, string? Referencia, decimal Cargo, decimal Abono, decimal Saldo,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Origen);

public sealed record DocumentoAbiertoDto(Guid Id, string Folio, DateOnly FechaDocumento, decimal Importe, decimal Saldo, DateOnly Vence, int DiasVencido);

public sealed record LineaDeEstado(decimal Limite, int DiasPlazo, string Estado);

public sealed record SaldoFavorDeEstado(decimal Saldo);

public sealed record VencidoDeEstado(bool Bloqueado, decimal Importe);

public sealed record EstadoDeCuenta(
    PersonaDto Tercero, LineaDeEstado? Linea, string Moneda, DateTimeOffset? Desde, DateTimeOffset? Hasta, decimal SaldoInicial, IReadOnlyList<MovimientoDeCuenta> Movimientos, decimal SaldoFinal,
    IReadOnlyList<DocumentoAbiertoDto> DocumentosAbiertos, SaldoFavorDeEstado SaldoFavor, VencidoDeEstado Vencido, decimal Disponible);

public sealed record ReversaDeAbonoDto(Guid Id, string Motivo, DateTimeOffset CreadoEn);

/// <summary>Una fila del libro que dejó un abono: <c>tipo</c> es <c>abono</c> (dinero) o <c>descuento</c> (descuento por liquidación, SPEC-FIN-001 §15.6).</summary>
public sealed record AplicacionDeAbonoDto(Guid DocumentoPorCobrarId, string Folio, decimal Importe, decimal SaldoDespues, string Tipo);

/// <summary><c>importe</c> es solo el dinero; lo descontado va aparte, en <c>descuento</c>, que se omite si no hubo.</summary>
public sealed record AbonoDto(
    Guid Id, string Folio, Guid TerceroId, PersonaDto Tercero, decimal Importe, IReadOnlyList<AplicacionDeAbonoDto> Aplicaciones, SaldoFavorGenerado? SaldoFavor, string Estado, ReversaDeAbonoDto? Reversa,
    PersonaDto RegistradoPor, DateTimeOffset CreadoEn, int Version,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DescuentoAplicado? Descuento);

public sealed record SaldoFavorDto(
    Guid Id, Guid TerceroId, OrigenDeOperacion Origen, decimal Importe, decimal Aplicado, decimal Saldo, string Estado, DateTimeOffset CreadoEn,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ReferenciaAnterior);

public sealed record ListaDeSaldosFavor(IReadOnlyList<SaldoFavorDto> Datos, int Pagina, int Tamano, int Total, decimal SaldoTotal);

public sealed record FiltroDePorCobrar(Guid? TerceroId, string? Estado, bool? Vencidos, DateTimeOffset? Desde, DateTimeOffset? Hasta);

public sealed record FiltroDeAbonos(Guid? TerceroId, DateTimeOffset? Desde, DateTimeOffset? Hasta, string? Folio);

/// <summary>
/// Lecturas de FIN (SPEC-FIN-001 §5.1): documentos por cobrar, estado de cuenta, abonos y saldos a favor. Todo se acota por la empresa de la sesión (el crédito es de la empresa).
/// El cajero (<c>fin.abono.registrar</c>) solo ve a un cliente a la vez: <c>terceroId</c> es obligatorio sin <c>fin.credito.administrar</c>.
/// </summary>
public sealed class ConsultarFinanzas(
    ComandosSql sql, LibroDeCobranza libro, CalculoDeCredito calculo, ITerceros terceros, IUsuarios usuarios, IMotivos motivos, IConfiguracionDeEmpresa empresa, IPermisos permisos, Abonos abonos)
{
    private async Task<bool?> AccesoAsync(CancellationToken cancelacion)
    {
        if (await permisos.TieneAsync(PermisosDeFinanzas.CreditoAdministrar, cancelacion))
        {
            return true;
        }

        return await permisos.TieneAsync(PermisosDeFinanzas.AbonoRegistrar, cancelacion) ? false : null;
    }

    private static DocumentoPorCobrarDto Documento(DocumentoFila d, int gracia, DateOnly hoy, IReadOnlyList<AplicacionDeDocumentoDto>? aplicaciones, PartidaDeOrigen? partida) =>
        new(d.Id, d.TerceroId, d.DocumentoVentaId, d.Folio, d.FechaDocumento, d.Importe, d.Saldo, d.Vence, ReglasDeFinanzas.EstaVencido(d.Saldo, d.Vence, gracia, hoy), ReglasDeFinanzas.DiasVencido(d.Saldo, d.Vence, hoy),
            d.Estado, d.SucursalId, aplicaciones, d.OrigenTipo == SaldosIniciales.Origen ? "saldoInicial" : "venta", partida?.Referencia, partida?.CargaId, partida?.PartidaId);

    /// <summary>Las partidas de saldo inicial de estos documentos o saldos a favor (<paramref name="columna"/>), por su identificador.</summary>
    private async Task<IReadOnlyDictionary<Guid, PartidaDeOrigen>> PartidasDeAsync(Guid empresaId, string columna, IReadOnlyList<Guid> ids, CancellationToken cancelacion)
    {
        if (ids.Count == 0)
        {
            return new Dictionary<Guid, PartidaDeOrigen>();
        }

        var filas = await sql.ListarAsync(
            $"SELECT {columna}, id, carga_id, referencia_anterior FROM fin_saldo_inicial_partida WHERE empresa_id = @e AND {columna} IN (" + Utiles.Lista("@p", ids.Count) + ")",
            l => (Clave: l.GetGuid(0), Partida: new PartidaDeOrigen(l.GetGuid(1), l.GetGuid(2), l.GetString(3))), cancelacion,
            [("@e", empresaId), .. ids.Select((g, i) => ($"@p{i}", (object?)g))]);
        return filas.ToDictionary(f => f.Clave, f => f.Partida);
    }

    public async Task<Resultado<PaginaDeDatos<DocumentoPorCobrarDto>>> ListarPorCobrarAsync(SesionActual sesion, FiltroDePorCobrar filtro, ParametrosDePagina pagina, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        var completo = await AccesoAsync(cancelacion);
        if (completo is null)
        {
            return Resultado.Fallo<PaginaDeDatos<DocumentoPorCobrarDto>>(ErroresFinanzas.PermisoDenegado());
        }

        if (completo == false && filtro.TerceroId is null)
        {
            return Resultado.Fallo<PaginaDeDatos<DocumentoPorCobrarDto>>(ErroresFinanzas.DatoInvalido("terceroId", "Es obligatorio."));
        }

        if (filtro.Estado is not (null or "abierto" or "saldado" or "cancelado"))
        {
            return Resultado.Fallo<PaginaDeDatos<DocumentoPorCobrarDto>>(ErroresFinanzas.DatoInvalido("estado", "Debe ser abierto, saldado o cancelado."));
        }

        var gracia = await calculo.DiasDeGraciaAsync(cancelacion);
        var hoy = await calculo.HoyAsync(cancelacion);
        // BR-FIN-002: vencido es vence + gracia < hoy. La gracia se resta de hoy para no aplicar funciones a la columna y que el índice (fin/0007) acote por vence.
        const string Filtro = " AND (@t IS NULL OR tercero_id = @t) AND (@est IS NULL OR estado = @est) AND (@desde IS NULL OR creado_en >= @desde) AND (@hasta IS NULL OR creado_en < @hasta) "
            + "AND (@venc IS NULL OR (@venc = 1 AND saldo > 0 AND vence < DATE_SUB(@hoy, INTERVAL @gracia DAY)) OR (@venc = 0 AND NOT (saldo > 0 AND vence < DATE_SUB(@hoy, INTERVAL @gracia DAY))))";
        (string, object?)[] p =
        [
            ("@e", sesion.EmpresaId), ("@t", filtro.TerceroId), ("@est", filtro.Estado), ("@desde", filtro.Desde?.UtcDateTime), ("@hasta", filtro.Hasta?.UtcDateTime), ("@venc", filtro.Vencidos is null ? null : filtro.Vencidos.Value ? 1 : 0),
            ("@gracia", gracia), ("@hoy", hoy),
        ];
        var total = (int)await sql.ContarAsync("SELECT COUNT(*) FROM fin_documento_cobrar WHERE empresa_id = @e" + Filtro, cancelacion, p);
        var filas = await sql.ListarAsync(
            LibroDeCobranza.SeleccionDeDocumento + Filtro + " ORDER BY vence, fecha_documento, id LIMIT @n OFFSET @o", LibroDeCobranza.MapaDeDocumento, cancelacion, [.. p, ("@n", pagina.Tamano), ("@o", pagina.Saltar)]);
        var partidas = await PartidasDeAsync(sesion.EmpresaId, "documento_cobrar_id", [.. filas.Where(d => d.OrigenTipo == SaldosIniciales.Origen).Select(d => d.Id)], cancelacion);
        return Resultado.Correcto(new PaginaDeDatos<DocumentoPorCobrarDto>([.. filas.Select(d => Documento(d, gracia, hoy, null, partidas.GetValueOrDefault(d.Id)))], pagina.Pagina, pagina.Tamano, total));
    }

    public async Task<Resultado<DocumentoPorCobrarDto>> ObtenerPorCobrarAsync(SesionActual sesion, Guid id, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        if (await AccesoAsync(cancelacion) is null)
        {
            return Resultado.Fallo<DocumentoPorCobrarDto>(ErroresFinanzas.PermisoDenegado());
        }

        var d = await sql.PrimeroAsync(LibroDeCobranza.SeleccionDeDocumento + " AND id = @id", LibroDeCobranza.MapaDeDocumento, cancelacion, ("@e", sesion.EmpresaId), ("@id", id));
        if (d is null)
        {
            return Resultado.Fallo<DocumentoPorCobrarDto>(ErroresFinanzas.NoExiste());
        }

        var aplicaciones = (await libro.AplicacionesDeAsync(sesion.EmpresaId, d.Id, cancelacion)).Select(a => new AplicacionDeDocumentoDto(a.Id, a.Tipo, a.OrigenId, a.Importe, a.CreadoEn, a.CompensaAId)).ToList();
        var partidas = await PartidasDeAsync(sesion.EmpresaId, "documento_cobrar_id", d.OrigenTipo == SaldosIniciales.Origen ? [d.Id] : [], cancelacion);
        return Resultado.Correcto(Documento(d, await calculo.DiasDeGraciaAsync(cancelacion), await calculo.HoyAsync(cancelacion), aplicaciones, partidas.GetValueOrDefault(d.Id)));
    }

    public async Task<Resultado<EstadoDeCuenta>> EstadoDeCuentaAsync(SesionActual sesion, Guid terceroId, DateTimeOffset? desde, DateTimeOffset? hasta, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        if (await AccesoAsync(cancelacion) is null)
        {
            return Resultado.Fallo<EstadoDeCuenta>(ErroresFinanzas.PermisoDenegado());
        }

        var tercero = await terceros.ObtenerAsync(sesion.EmpresaId, terceroId, cancelacion);
        if (tercero is null)
        {
            return Resultado.Fallo<EstadoDeCuenta>(ErroresFinanzas.NoExiste());
        }

        var linea = await libro.LeerLineaAsync(sesion.EmpresaId, terceroId, cancelacion);
        var gracia = await calculo.DiasDeGraciaAsync(cancelacion);
        var hoy = await calculo.HoyAsync(cancelacion);

        // Cada documento es un cargo por su importe y cada fila del libro, un abono (o un cargo si es una reversa). Se ordenan por hora, y a igual hora el cargo va primero.
        var cargos = await sql.ListarAsync(
            "SELECT creado_en, id, folio, importe, origen_tipo FROM fin_documento_cobrar WHERE empresa_id = @e AND tercero_id = @t",
            l => (Fecha: ComandosSql.Fecha(l, 0), Id: l.GetGuid(1), Folio: Lectura.TextoONulo(l, 2) ?? string.Empty, Importe: l.GetDecimal(3), Origen: l.GetString(4) == SaldosIniciales.Origen ? "saldoInicial" : null), cancelacion,
            ("@e", sesion.EmpresaId), ("@t", terceroId));
        var libroDeAplicaciones = await sql.ListarAsync(
            "SELECT a.creado_en, a.id, a.tipo, a.importe, a.documento_cobrar_id, d.folio, a.origen_tipo, a.origen_id, ab.folio "
            + "FROM fin_abono_aplicacion a JOIN fin_documento_cobrar d ON d.id = a.documento_cobrar_id AND d.empresa_id = a.empresa_id "
            + "LEFT JOIN fin_abono ab ON ab.id = a.origen_id AND ab.empresa_id = a.empresa_id AND a.origen_tipo = 'fin.abono' WHERE a.empresa_id = @e AND d.tercero_id = @t",
            l => (Fecha: ComandosSql.Fecha(l, 0), Id: l.GetGuid(1), Tipo: l.GetString(2), Importe: l.GetDecimal(3), Documento: l.GetGuid(4), Folio: Lectura.TextoONulo(l, 5) ?? string.Empty,
                OrigenTipo: l.GetString(6), OrigenId: l.GetGuid(7), FolioDeAbono: Lectura.TextoONulo(l, 8) ?? string.Empty),
            cancelacion, ("@e", sesion.EmpresaId), ("@t", terceroId));
        var todos = cargos.Select(c => (c.Fecha, Orden: 0, c.Id, Movimiento: ("cargo", new DocumentoDeMovimiento(c.Id, c.Folio), (string?)null, c.Importe, 0m, c.Origen)))
            .Concat(libroDeAplicaciones.Select(a => (a.Fecha, Orden: 1, a.Id, Movimiento: (a.Tipo, new DocumentoDeMovimiento(a.Documento, a.Folio), (string?)(a.FolioDeAbono.Length > 0 ? a.FolioDeAbono : a.OrigenTipo),
                a.Tipo == "reversa" ? a.Importe : 0m, a.Tipo == "reversa" ? 0m : a.Importe, (string?)null))))
            .OrderBy(x => x.Fecha).ThenBy(x => x.Orden).ThenBy(x => x.Id, Comparer<Guid>.Create(Utiles.Comparar)).ToList();
        var saldo = 0m;
        var saldoInicial = 0m;
        var movimientos = new List<MovimientoDeCuenta>();
        foreach (var x in todos)
        {
            saldo += x.Movimiento.Item4 - x.Movimiento.Item5;
            if (desde is not null && x.Fecha < desde)
            {
                saldoInicial = saldo;
            }
            else if (hasta is null || x.Fecha < hasta)
            {
                movimientos.Add(new MovimientoDeCuenta(x.Fecha, x.Movimiento.Item1 == "saldoFavor" ? "saldoFavor" : x.Movimiento.Item1, x.Movimiento.Item2, x.Movimiento.Item3, x.Movimiento.Item4, x.Movimiento.Item5, saldo, x.Movimiento.Item6));
            }
        }

        var abiertos = await sql.ListarAsync(
            LibroDeCobranza.SeleccionDeDocumento + " AND tercero_id = @t AND saldo > 0 AND estado = 'abierto' ORDER BY vence, fecha_documento, id", LibroDeCobranza.MapaDeDocumento, cancelacion, ("@e", sesion.EmpresaId), ("@t", terceroId));
        var (saldoActual, _, vencido, _) = await calculo.SaldosAsync(sesion.EmpresaId, terceroId, cancelacion);
        var favores = Convert.ToDecimal(
            await sql.EscalarAsync("SELECT COALESCE(SUM(saldo), 0) FROM fin_saldo_favor WHERE empresa_id = @e AND tercero_id = @t", cancelacion, ("@e", sesion.EmpresaId), ("@t", terceroId)), System.Globalization.CultureInfo.InvariantCulture);
        return Resultado.Correcto(new EstadoDeCuenta(
            new PersonaDto(tercero.Id, tercero.Nombre), linea is null ? null : new LineaDeEstado(linea.Limite, linea.DiasPlazo, linea.Estado), await empresa.MonedaAsync(sesion.EmpresaId, cancelacion) ?? "MXN", desde, hasta,
            saldoInicial, movimientos, movimientos.Count > 0 ? movimientos[^1].Saldo : saldoInicial,
            [.. abiertos.Select(d => new DocumentoAbiertoDto(d.Id, d.Folio, d.FechaDocumento, d.Importe, d.Saldo, d.Vence, ReglasDeFinanzas.DiasVencido(d.Saldo, d.Vence, hoy)))], new SaldoFavorDeEstado(favores),
            new VencidoDeEstado(abiertos.Any(d => ReglasDeFinanzas.EstaVencido(d.Saldo, d.Vence, gracia, hoy)), vencido), linea is null ? 0m : ReglasDeFinanzas.Disponible(linea.Limite, saldoActual)));
    }

    public async Task<Resultado<PaginaDeDatos<AbonoDto>>> ListarAbonosAsync(SesionActual sesion, FiltroDeAbonos filtro, ParametrosDePagina pagina, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        if (!await permisos.TieneAsync(PermisosDeFinanzas.AbonoRegistrar, cancelacion))
        {
            return Resultado.Fallo<PaginaDeDatos<AbonoDto>>(ErroresFinanzas.PermisoDenegado());
        }

        const string Filtro = " AND (@t IS NULL OR tercero_id = @t) AND (@desde IS NULL OR creado_en >= @desde) AND (@hasta IS NULL OR creado_en < @hasta) AND (@folio IS NULL OR folio = @folio)";
        (string, object?)[] p = [("@e", sesion.EmpresaId), ("@t", filtro.TerceroId), ("@desde", filtro.Desde?.UtcDateTime), ("@hasta", filtro.Hasta?.UtcDateTime), ("@folio", filtro.Folio)];
        var total = (int)await sql.ContarAsync("SELECT COUNT(*) FROM fin_abono WHERE empresa_id = @e" + Filtro, cancelacion, p);
        var filas = await sql.ListarAsync(Abonos.SeleccionDeAbono + Filtro + " ORDER BY creado_en DESC, id DESC LIMIT @n OFFSET @o", Abonos.MapaDeAbono, cancelacion, [.. p, ("@n", pagina.Tamano), ("@o", pagina.Saltar)]);
        var datos = new List<AbonoDto>();
        foreach (var fila in filas)
        {
            datos.Add(await ArmarAsync(sesion.EmpresaId, fila, cancelacion));
        }

        return Resultado.Correcto(new PaginaDeDatos<AbonoDto>(datos, pagina.Pagina, pagina.Tamano, total));
    }

    public async Task<Resultado<AbonoDto>> ObtenerAbonoAsync(SesionActual sesion, Guid id, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        if (!await permisos.TieneAsync(PermisosDeFinanzas.AbonoRegistrar, cancelacion))
        {
            return Resultado.Fallo<AbonoDto>(ErroresFinanzas.PermisoDenegado());
        }

        var fila = await abonos.LeerAsync(sesion.EmpresaId, id, cancelacion);
        return fila is null ? Resultado.Fallo<AbonoDto>(ErroresFinanzas.NoExiste()) : Resultado.Correcto(await ArmarAsync(sesion.EmpresaId, fila, cancelacion));
    }

    private async Task<AbonoDto> ArmarAsync(Guid empresaId, AbonoFila fila, CancellationToken cancelacion)
    {
        var (registrado, aplicaciones) = await abonos.ArmarConFilasAsync(empresaId, fila, cancelacion);
        var tercero = await terceros.ObtenerAsync(empresaId, fila.TerceroId, cancelacion);
        var personas = await usuarios.ObtenerAsync(fila.CreadoPor is { } u ? [u] : [], cancelacion);
        ReversaDeAbonoDto? reversa = null;
        if (fila.ReversaId is { } r)
        {
            reversa = new ReversaDeAbonoDto(r, fila.ReversaMotivoId is { } m ? await motivos.DescripcionAsync(empresaId, m, cancelacion) ?? string.Empty : string.Empty, fila.RevertidoEn ?? fila.CreadoEn);
        }

        var quien = fila.CreadoPor is { } id && personas.TryGetValue(id, out var persona) ? new PersonaDto(persona.Id, persona.Nombre) : new PersonaDto(fila.CreadoPor ?? Guid.Empty, "Sistema");
        return new AbonoDto(
            fila.Id, fila.Folio, fila.TerceroId, new PersonaDto(fila.TerceroId, tercero?.Nombre ?? string.Empty), fila.Importe, aplicaciones, registrado.SaldoFavor, fila.Estado, reversa, quien, fila.CreadoEn, fila.Version, registrado.Descuento);
    }

    public async Task<Resultado<ListaDeSaldosFavor>> ListarSaldosFavorAsync(SesionActual sesion, Guid terceroId, bool? conSaldo, ParametrosDePagina pagina, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        if (!await permisos.TieneAsync(PermisosDeFinanzas.AbonoRegistrar, cancelacion))
        {
            return Resultado.Fallo<ListaDeSaldosFavor>(ErroresFinanzas.PermisoDenegado());
        }

        const string Filtro = " AND tercero_id = @t AND (@con IS NULL OR (@con = 1 AND saldo > 0) OR (@con = 0 AND saldo = 0))";
        (string, object?)[] p = [("@e", sesion.EmpresaId), ("@t", terceroId), ("@con", conSaldo is null ? null : conSaldo.Value ? 1 : 0)];
        var total = (int)await sql.ContarAsync("SELECT COUNT(*) FROM fin_saldo_favor WHERE empresa_id = @e" + Filtro, cancelacion, p);
        var saldoTotal = Convert.ToDecimal(
            await sql.EscalarAsync("SELECT COALESCE(SUM(saldo), 0) FROM fin_saldo_favor WHERE empresa_id = @e AND tercero_id = @t", cancelacion, ("@e", sesion.EmpresaId), ("@t", terceroId)), System.Globalization.CultureInfo.InvariantCulture);
        var filas = await sql.ListarAsync(SaldosFavorInternos.Seleccion + Filtro + " ORDER BY creado_en, id LIMIT @n OFFSET @o", SaldosFavorInternos.Mapa, cancelacion, [.. p, ("@n", pagina.Tamano), ("@o", pagina.Saltar)]);
        var partidas = await PartidasDeAsync(sesion.EmpresaId, "saldo_favor_id", [.. filas.Where(f => f.OrigenTipo == SaldosIniciales.Origen).Select(f => f.Id)], cancelacion);
        return Resultado.Correcto(new ListaDeSaldosFavor(
            [.. filas.Select(f => new SaldoFavorDto(f.Id, f.TerceroId, new OrigenDeOperacion(f.OrigenTipo, f.OrigenId), f.Importe, f.Importe - f.Saldo, f.Saldo, f.Saldo > 0m ? "vigente" : "agotado", f.CreadoEn, partidas.GetValueOrDefault(f.Id)?.Referencia))],
            pagina.Pagina, pagina.Tamano, total, saldoTotal));
    }
}

/// <summary>La sección de crédito de la vista única del cliente (SPEC-FIN-001 §5.1): sus documentos por cobrar y sus abonos, de lo más reciente a lo más antiguo.</summary>
public sealed class HistorialDeTercero(ComandosSql sql) : ISeccionHistorialTercero
{
    public string Modulo => DeclaracionFinanzas.Codigo;

    public string Titulo => "Crédito";

    public string PermisoRequerido => PermisosDeFinanzas.CreditoAdministrar;

    public async Task<PaginaDeSeccion> ObtenerAsync(Guid empresaId, Guid terceroId, DateTimeOffset? desde, DateTimeOffset? hasta, int pagina, int tamano, CancellationToken cancelacion)
    {
        const string Union =
            "SELECT 'documento_cobrar' AS tipo, id, COALESCE(folio, '') AS folio, creado_en, CONCAT('Saldo ', saldo) AS resumen, importe, estado "
            + "FROM fin_documento_cobrar WHERE empresa_id = @e AND tercero_id = @t AND (@desde IS NULL OR creado_en >= @desde) AND (@hasta IS NULL OR creado_en < @hasta) "
            + "UNION ALL SELECT 'abono', id, folio, creado_en, 'Abono', importe, CASE estado WHEN 'revertido' THEN 'revertido' ELSE 'vigente' END "
            + "FROM fin_abono WHERE empresa_id = @e AND tercero_id = @t AND (@desde IS NULL OR creado_en >= @desde) AND (@hasta IS NULL OR creado_en < @hasta)";
        (string, object?)[] p = [("@e", empresaId), ("@t", terceroId), ("@desde", desde?.UtcDateTime), ("@hasta", hasta?.UtcDateTime)];
        var total = (int)await sql.ContarAsync("SELECT COUNT(*) FROM (" + Union + ") u", cancelacion, p);
        var filas = await sql.ListarAsync(
            "SELECT tipo, id, folio, creado_en, resumen, importe, estado FROM (" + Union + ") u ORDER BY creado_en DESC, id DESC LIMIT @n OFFSET @o",
            l => new ElementoDeHistorial(l.GetString(0), l.GetGuid(1), l.GetString(2), ComandosSql.Fecha(l, 3), l.GetString(4), l.GetDecimal(5), l.GetString(6)), cancelacion,
            [.. p, ("@n", tamano), ("@o", new ParametrosDePagina(Math.Max(pagina, 1), tamano).Saltar)]);
        return new PaginaDeSeccion(total, filas);
    }
}
