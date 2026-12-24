using System.Data.Common;
using System.Text.Json.Serialization;
using Plataforma.Catalogo.Contratos;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;
using Plataforma.Inventarios.Dominio;

namespace Plataforma.Inventarios.Aplicacion;

public sealed record OrigenDto(string Tipo, Guid Id, Guid? LineaId);

public sealed record SaldoDto(
    Guid ConceptoId, string Codigo, string Nombre, Guid AlmacenId, decimal Existencia, decimal Reservado, decimal Disponible, decimal EnTransito,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? CostoPromedio, Guid? UltimoMovimientoId);

public sealed record MovimientoDto(
    Guid Id, DateTimeOffset CreadoEn, string Tipo, int Sentido, decimal Cantidad,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? CostoUnitario,
    decimal ExistenciaResultante, OrigenDto Origen, Guid? CompensaAId, Guid? CompensadoPorId, PersonaDto Usuario, Guid? AutorizacionId);

public sealed record ReservaDto(
    Guid Id, Guid ConceptoId, string Codigo, string Nombre, Guid AlmacenId, decimal Cantidad, decimal CantidadConsumida, decimal Pendiente, DateTimeOffset? VigenteHasta,
    string Estado, OrigenDto Origen, string? LiberadaMotivo, PersonaDto CreadaPor, DateTimeOffset CreadaEn, int Version);

public sealed record NegativoDto(
    Guid Id, Guid ConceptoId, string Codigo, string Nombre, Guid AlmacenId, decimal Cantidad, decimal CantidadRegularizada, Guid MovimientoId, Guid? AutorizacionId,
    string Estado, DateTimeOffset CreadoEn, DateTimeOffset? RegularizadoEn);

public sealed record RenglonDeValuacion(
    Guid ConceptoId, string Codigo, string Nombre, Guid AlmacenId, decimal Existencia, decimal CostoPromedio, decimal Valor,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool Negativa);

public sealed record ValuacionDto(IReadOnlyList<RenglonDeValuacion> Datos, int Pagina, int Tamano, int Total, DateTimeOffset Fecha, string Moneda, decimal ValorTotal);

public sealed record FiltroDeSaldos(Guid? ConceptoId, Guid? AlmacenId, string? Q, bool SoloConExistencia);

public sealed record FiltroDeKardex(Guid ConceptoId, Guid AlmacenId, DateTimeOffset? Desde, DateTimeOffset? Hasta, string? Tipo, bool Descendente);

public sealed record FiltroDeReservas(Guid? ConceptoId, Guid? AlmacenId, string? Estado, string? OrigenTipo, Guid? OrigenId, bool Vencidas);

public sealed record FiltroDeNegativos(string? Estado, Guid? ConceptoId, Guid? AlmacenId);

/// <summary>Nombres cortos y estables que viajan en la API: camelCase (SPEC-INV-001 §5.1).</summary>
internal static class Nombres
{
    public static string Camel(string texto)
    {
        var partes = texto.Split('_');
        return partes[0] + string.Concat(partes.Skip(1).Select(p => char.ToUpperInvariant(p[0]) + p[1..]));
    }

    public static string Serpiente(string texto) =>
        string.Concat(texto.Select(c => char.IsUpper(c) ? "_" + char.ToLowerInvariant(c) : c.ToString()));

    public static PersonaDto Persona(IReadOnlyDictionary<Guid, UsuarioResumen> usuarios, Guid? id) =>
        id is { } g && usuarios.TryGetValue(g, out var u) ? new PersonaDto(u.Id, u.Nombre) : new PersonaDto(id ?? Guid.Empty, "Sistema");

    public static PersonaDto? PersonaONula(IReadOnlyDictionary<Guid, UsuarioResumen> usuarios, Guid? id) => id is null ? null : Persona(usuarios, id);
}

/// <summary>
/// Lecturas de INV: saldos, kardex, reservas, negativos y valuación (SPEC-INV-001 §5.1). Todo se acota por la empresa y la sucursal de la sesión. El código y el nombre de
/// los productos vienen de CAT por contrato, nunca de sus tablas; el costo solo sale con <c>cat.costo.consultar</c> (se omite del objeto, no viaja en <c>null</c>).
/// </summary>
public sealed class ConsultarExistencias(ComandosSql sql, IConceptos conceptos, IUsuarios usuarios, IPermisos permisos, IReloj reloj, IConfiguracionDeEmpresa empresa,
    IZonaDeLaSucursal zona, IPeriodosDeReporte periodos)
{
    /// <summary>Tope de productos que un filtro de texto o de categoría puede traer de CAT para acotar la consulta.</summary>
    public const int TopeDeFiltroDeConceptos = 5000;

    private Task<bool> VerCostoAsync(CancellationToken ct) => permisos.TieneAsync(PermisosDeCatalogoCosto.CostoConsultar, ct);

    internal async Task<IReadOnlyDictionary<Guid, ConceptoResumen>> ResumenesAsync(SesionActual sesion, IEnumerable<Guid> ids, CancellationToken ct) =>
        await conceptos.ObtenerVariosAsync(sesion.EmpresaId, [.. ids.Distinct()], ct);

    /// <summary>Los productos que cumplen un filtro de texto o de categoría, o nulo si no hay filtro. Una lista vacía es «ninguno».</summary>
    internal async Task<IReadOnlyList<Guid>?> FiltroDeConceptosAsync(SesionActual sesion, string? q, Guid? categoriaId, CancellationToken ct) =>
        string.IsNullOrWhiteSpace(q) && categoriaId is null ? null : await conceptos.BuscarIdsAsync(sesion.EmpresaId, q, categoriaId, TopeDeFiltroDeConceptos, ct);

    internal static (string Condicion, (string, object?)[] Parametros) EnLista(string columna, IReadOnlyList<Guid> ids, string prefijo) =>
        ($" AND {columna} IN ({string.Join(", ", ids.Select((_, i) => prefijo + i))})", [.. ids.Select((id, i) => (prefijo + i, (object?)id))]);

    // ---- saldos ----

    public async Task<Resultado<PaginaDeDatos<SaldoDto>>> ListarSaldosAsync(SesionActual sesion, FiltroDeSaldos filtro, ParametrosDePagina pagina, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(filtro);
        var condicion = "s.empresa_id = @e AND s.sucursal_id = @s";
        var parametros = new List<(string, object?)> { ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId) };
        if (filtro.ConceptoId is { } c)
        {
            condicion += " AND s.concepto_id = @c";
            parametros.Add(("@c", c));
        }

        if (filtro.AlmacenId is { } a)
        {
            condicion += " AND s.almacen_id = @a";
            parametros.Add(("@a", a));
        }

        if (filtro.SoloConExistencia)
        {
            condicion += " AND s.existencia <> 0";
        }

        var ids = await FiltroDeConceptosAsync(sesion, filtro.Q, null, ct);
        if (ids is not null)
        {
            if (ids.Count == 0)
            {
                return Resultado.Correcto(new PaginaDeDatos<SaldoDto>([], pagina.Pagina, pagina.Tamano, 0));
            }

            var (cond, pars) = EnLista("s.concepto_id", ids, "@q");
            condicion += cond;
            parametros.AddRange(pars);
        }

        var total = (int)await sql.ContarAsync("SELECT COUNT(*) FROM inv_saldo s WHERE " + condicion, ct, [.. parametros]);
        var filas = await sql.ListarAsync(
            "SELECT s.concepto_id, s.almacen_id, s.existencia, s.reservado, s.en_transito, s.ultimo_movimiento_id, k.costo_promedio FROM inv_saldo s "
            + "LEFT JOIN inv_costo k ON k.empresa_id = s.empresa_id AND k.sucursal_id = s.sucursal_id AND k.concepto_id = s.concepto_id "
            + "WHERE " + condicion + " ORDER BY s.almacen_id, s.concepto_id LIMIT @n OFFSET @o",
            l => (Concepto: l.GetGuid(0), Almacen: l.GetGuid(1), Existencia: l.GetDecimal(2), Reservado: l.GetDecimal(3), EnTransito: l.GetDecimal(4), Ultimo: Lectura.GuidONulo(l, 5), Costo: Lectura.DecimalONulo(l, 6)),
            ct, [.. parametros, ("@n", pagina.Tamano), ("@o", pagina.Saltar)]);
        var nombres = await ResumenesAsync(sesion, filas.Select(f => f.Concepto), ct);
        var verCosto = await VerCostoAsync(ct);
        var datos = filas
            .Select(f => nombres.TryGetValue(f.Concepto, out var r)
                ? new SaldoDto(f.Concepto, r.Codigo, r.Nombre, f.Almacen, f.Existencia, f.Reservado, Saldos.Disponible(f.Existencia, f.Reservado), f.EnTransito, verCosto ? f.Costo : null, f.Ultimo)
                : null)
            .OfType<SaldoDto>()
            .ToList();
        return Resultado.Correcto(new PaginaDeDatos<SaldoDto>(datos, pagina.Pagina, pagina.Tamano, total));
    }

    // ---- kardex ----

    private const string ColumnasDeMovimiento =
        "m.id, m.creado_en, m.tipo, m.sentido, m.cantidad, m.costo_unitario, m.existencia_resultante, m.origen_tipo, m.origen_id, m.origen_linea_id, m.compensa_a_id, "
        + "(SELECT MIN(c.id) FROM inv_movimiento c WHERE c.compensa_a_id = m.id), m.creado_por, m.autorizacion_id";

    private sealed record FilaDeMovimiento(
        Guid Id, DateTimeOffset CreadoEn, string Tipo, int Sentido, decimal Cantidad, decimal Costo, decimal Existencia, string OrigenTipo, Guid OrigenId, Guid LineaId,
        Guid? CompensaA, Guid? CompensadoPor, Guid? Usuario, Guid? Autorizacion);

    private static FilaDeMovimiento MapaDeMovimiento(DbDataReader l) => new(
        l.GetGuid(0), ComandosSql.Fecha(l, 1), l.GetString(2), l.GetInt32(3), l.GetDecimal(4), l.GetDecimal(5), l.GetDecimal(6), l.GetString(7), l.GetGuid(8), l.GetGuid(9),
        Lectura.GuidONulo(l, 10), Lectura.GuidONulo(l, 11), Lectura.GuidONulo(l, 12), Lectura.GuidONulo(l, 13));

    private async Task<IReadOnlyList<MovimientoDto>> ComoDtoAsync(IReadOnlyList<FilaDeMovimiento> filas, CancellationToken ct)
    {
        var personas = await usuarios.ObtenerAsync(filas.Where(f => f.Usuario is not null).Select(f => f.Usuario!.Value), ct);
        var verCosto = await VerCostoAsync(ct);
        return
        [
            .. filas.Select(f => new MovimientoDto(
                f.Id, f.CreadoEn, f.Tipo, f.Sentido, f.Cantidad, verCosto ? f.Costo : null, f.Existencia, new OrigenDto(f.OrigenTipo, f.OrigenId, f.LineaId), f.CompensaA, f.CompensadoPor,
                Nombres.Persona(personas, f.Usuario), f.Autorizacion)),
        ];
    }

    public async Task<Resultado<PaginaDeDatos<MovimientoDto>>> ListarMovimientosAsync(SesionActual sesion, FiltroDeKardex filtro, ParametrosDePagina pagina, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(filtro);
        if (await sql.ContarAsync("SELECT COUNT(*) FROM inv_almacen WHERE id = @a AND empresa_id = @e AND sucursal_id = @s", ct, ("@a", filtro.AlmacenId), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId)) == 0)
        {
            return Resultado.Fallo<PaginaDeDatos<MovimientoDto>>(ErroresInventarios.NoExiste());
        }

        const string Filtros =
            "m.empresa_id = @e AND m.sucursal_id = @s AND m.concepto_id = @c AND m.almacen_id = @a AND (@desde IS NULL OR m.creado_en >= @desde) AND (@hasta IS NULL OR m.creado_en <= @hasta) AND (@t IS NULL OR m.tipo = @t)";
        (string, object?)[] p =
        [
            ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@c", filtro.ConceptoId), ("@a", filtro.AlmacenId),
            ("@desde", filtro.Desde is { } d ? Utiles.Truncar(d) : null), ("@hasta", filtro.Hasta is { } h ? Utiles.Truncar(h) : null), ("@t", filtro.Tipo),
        ];
        var total = (int)await sql.ContarAsync("SELECT COUNT(*) FROM inv_movimiento m WHERE " + Filtros, ct, p);
        var orden = filtro.Descendente ? "m.creado_en DESC, m.secuencia DESC" : "m.creado_en, m.secuencia";
        var filas = await sql.ListarAsync(
            $"SELECT {ColumnasDeMovimiento} FROM inv_movimiento m WHERE {Filtros} ORDER BY {orden} LIMIT @n OFFSET @o", MapaDeMovimiento, ct, [.. p, ("@n", pagina.Tamano), ("@o", pagina.Saltar)]);
        return Resultado.Correcto(new PaginaDeDatos<MovimientoDto>(await ComoDtoAsync(filas, ct), pagina.Pagina, pagina.Tamano, total));
    }

    public async Task<Resultado<MovimientoDto>> ObtenerMovimientoAsync(SesionActual sesion, Guid id, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        var filas = await sql.ListarAsync(
            $"SELECT {ColumnasDeMovimiento} FROM inv_movimiento m WHERE m.id = @id AND m.empresa_id = @e AND m.sucursal_id = @s", MapaDeMovimiento, ct,
            ("@id", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));
        return filas.Count == 0 ? Resultado.Fallo<MovimientoDto>(ErroresInventarios.NoExiste()) : Resultado.Correcto((await ComoDtoAsync(filas, ct))[0]);
    }

    // ---- reservas ----

    private const string ColumnasDeReserva =
        "r.id, r.concepto_id, r.almacen_id, r.cantidad, r.cantidad_consumida, r.vigente_hasta, r.estado, r.origen_tipo, r.origen_id, r.origen_linea_id, r.liberada_motivo, r.creado_por, r.creado_en, r.version";

    public async Task<Resultado<ReservaDto>> ObtenerReservaAsync(SesionActual sesion, Guid id, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        var filas = await ReservasAsync(sesion, "r.id = @id", [("@id", id)], 1, 0, ct);
        return filas.Count == 0 ? Resultado.Fallo<ReservaDto>(ErroresInventarios.NoExiste()) : Resultado.Correcto(filas[0]);
    }

    private async Task<IReadOnlyList<ReservaDto>> ReservasAsync(SesionActual sesion, string condicion, (string, object?)[] parametros, int tomar, int saltar, CancellationToken ct)
    {
        var filas = await sql.ListarAsync(
            $"SELECT {ColumnasDeReserva} FROM inv_reserva r WHERE r.empresa_id = @e AND r.sucursal_id = @s AND {condicion} ORDER BY r.creado_en DESC, r.id DESC LIMIT @n OFFSET @o",
            l => (Id: l.GetGuid(0), Concepto: l.GetGuid(1), Almacen: l.GetGuid(2), Cantidad: l.GetDecimal(3), Consumida: l.GetDecimal(4), Vigente: Lectura.FechaONula(l, 5), Estado: l.GetString(6),
                OrigenTipo: l.GetString(7), OrigenId: l.GetGuid(8), Linea: l.GetGuid(9), Motivo: Lectura.TextoONulo(l, 10), Usuario: Lectura.GuidONulo(l, 11), CreadaEn: ComandosSql.Fecha(l, 12), Version: l.GetInt32(13)),
            ct, [("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), .. parametros, ("@n", tomar), ("@o", saltar)]);
        var nombres = await ResumenesAsync(sesion, filas.Select(f => f.Concepto), ct);
        var personas = await usuarios.ObtenerAsync(filas.Where(f => f.Usuario is not null).Select(f => f.Usuario!.Value), ct);
        return
        [
            .. filas.Where(f => nombres.ContainsKey(f.Concepto)).Select(f => new ReservaDto(
                f.Id, f.Concepto, nombres[f.Concepto].Codigo, nombres[f.Concepto].Nombre, f.Almacen, f.Cantidad, f.Consumida, f.Cantidad - f.Consumida, f.Vigente, f.Estado,
                new OrigenDto(f.OrigenTipo, f.OrigenId, f.Linea), f.Motivo, Nombres.Persona(personas, f.Usuario), f.CreadaEn, f.Version)),
        ];
    }

    public async Task<Resultado<PaginaDeDatos<ReservaDto>>> ListarReservasAsync(SesionActual sesion, FiltroDeReservas filtro, ParametrosDePagina pagina, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(filtro);
        var estado = filtro.Vencidas ? EstadosDeReserva.Activa : filtro.Estado ?? EstadosDeReserva.Activa;
        // Diseño 2026-12: «todos» quita el filtro de estado; sin estado sigue siendo «activa», como siempre.
        var todos = estado == FiltroDeEstado.Todos;
        if (!todos && estado is not (EstadosDeReserva.Activa or EstadosDeReserva.Consumida or EstadosDeReserva.Liberada))
        {
            return Resultado.Fallo<PaginaDeDatos<ReservaDto>>(ErroresInventarios.DatoInvalido("estado", "Debe ser activa, consumida, liberada o todos."));
        }

        var condicion = "(@est IS NULL OR r.estado = @est) AND (@c IS NULL OR r.concepto_id = @c) AND (@a IS NULL OR r.almacen_id = @a) AND (@ot IS NULL OR r.origen_tipo = @ot) AND (@oi IS NULL OR r.origen_id = @oi)";
        (string, object?)[] p = [("@est", todos ? null : estado), ("@c", filtro.ConceptoId), ("@a", filtro.AlmacenId), ("@ot", filtro.OrigenTipo), ("@oi", filtro.OrigenId)];
        if (filtro.Vencidas)
        {
            condicion += " AND r.vigente_hasta IS NOT NULL AND r.vigente_hasta <= @ahora";
            p = [.. p, ("@ahora", Utiles.Truncar(reloj.Ahora))];
        }

        var total = (int)await sql.ContarAsync("SELECT COUNT(*) FROM inv_reserva r WHERE r.empresa_id = @e AND r.sucursal_id = @s AND " + condicion, ct, [("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), .. p]);
        return Resultado.Correcto(new PaginaDeDatos<ReservaDto>(await ReservasAsync(sesion, condicion, p, pagina.Tamano, pagina.Saltar, ct), pagina.Pagina, pagina.Tamano, total));
    }

    // ---- negativos ----

    public async Task<Resultado<PaginaDeDatos<NegativoDto>>> ListarNegativosAsync(SesionActual sesion, FiltroDeNegativos filtro, ParametrosDePagina pagina, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(filtro);
        var estado = filtro.Estado ?? "pendiente";
        // Diseño 2026-12: «todos» quita el filtro de estado; sin estado sigue siendo «pendiente», como siempre.
        var todos = estado == FiltroDeEstado.Todos;
        if (!todos && estado is not ("pendiente" or "regularizado"))
        {
            return Resultado.Fallo<PaginaDeDatos<NegativoDto>>(ErroresInventarios.DatoInvalido("estado", "Debe ser pendiente, regularizado o todos."));
        }

        const string Condicion = "empresa_id = @e AND sucursal_id = @s AND (@est IS NULL OR estado = @est) AND (@c IS NULL OR concepto_id = @c) AND (@a IS NULL OR almacen_id = @a)";
        (string, object?)[] p = [("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@est", todos ? null : estado), ("@c", filtro.ConceptoId), ("@a", filtro.AlmacenId)];
        var total = (int)await sql.ContarAsync("SELECT COUNT(*) FROM inv_negativo_pendiente WHERE " + Condicion, ct, p);
        var filas = await sql.ListarAsync(
            "SELECT id, concepto_id, almacen_id, cantidad, cantidad_regularizada, movimiento_id, autorizacion_id, estado, creado_en, regularizado_en FROM inv_negativo_pendiente WHERE "
            + Condicion + " ORDER BY creado_en DESC, id DESC LIMIT @n OFFSET @o",
            l => (Id: l.GetGuid(0), Concepto: l.GetGuid(1), Almacen: l.GetGuid(2), Cantidad: l.GetDecimal(3), Regularizada: l.GetDecimal(4), Movimiento: l.GetGuid(5), Autorizacion: Lectura.GuidONulo(l, 6),
                Estado: l.GetString(7), CreadoEn: ComandosSql.Fecha(l, 8), RegularizadoEn: Lectura.FechaONula(l, 9)),
            ct, [.. p, ("@n", pagina.Tamano), ("@o", pagina.Saltar)]);
        var nombres = await ResumenesAsync(sesion, filas.Select(f => f.Concepto), ct);
        var datos = filas.Where(f => nombres.ContainsKey(f.Concepto))
            .Select(f => new NegativoDto(
                f.Id, f.Concepto, nombres[f.Concepto].Codigo, nombres[f.Concepto].Nombre, f.Almacen, f.Cantidad, f.Regularizada, f.Movimiento, f.Autorizacion, f.Estado, f.CreadoEn, f.RegularizadoEn))
            .ToList();
        return Resultado.Correcto(new PaginaDeDatos<NegativoDto>(datos, pagina.Pagina, pagina.Tamano, total));
    }

    // ---- valuación ----

    /// <summary>
    /// Existencia y costo promedio a una fecha, con el último movimiento de cada producto y almacén hasta esa fecha: <c>existencia_resultante</c> da la existencia y
    /// <c>costo_promedio_resultante</c> del último movimiento del producto en la sucursal da el costo (SC-013). Una existencia negativa se valúa y se señala.
    /// </summary>
    public async Task<Resultado<ValuacionDto>> ValuarAsync(SesionActual sesion, DateTimeOffset fecha, bool soloFecha, Guid? almacenId, Guid? conceptoId, Guid? categoriaId, ParametrosDePagina pagina, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        if (!await VerCostoAsync(ct))
        {
            return Resultado.Fallo<ValuacionDto>(ErroresInventarios.PermisoDenegado());
        }

        // Una fecha sola es un día LOCAL de la sucursal (zona de la empresa), como en el reporte de existencias (IT-059, SPEC-REP-001 §6.1): se corta al inicio del día
        // siguiente en esa zona, nunca en UTC. Un instante completo se respeta tal cual.
        DateTimeOffset corte;
        if (soloFecha)
        {
            var dia = DateOnly.FromDateTime(fecha.UtcDateTime);
            if (dia > await zona.FechaLocalAsync(reloj.Ahora, ct))
            {
                return Resultado.Fallo<ValuacionDto>(ErroresInventarios.DatoInvalido("fecha", "No puede ser futura."));
            }

            corte = (await periodos.ResolverAsync(sesion.EmpresaId, sesion.SucursalId, dia, dia, ct)).FinExcluido;
        }
        else
        {
            if (fecha > reloj.Ahora)
            {
                return Resultado.Fallo<ValuacionDto>(ErroresInventarios.DatoInvalido("fecha", "No puede ser futura."));
            }

            corte = fecha.AddMilliseconds(1);
        }

        var condicion = "m.empresa_id = @e AND m.sucursal_id = @s AND m.creado_en < @corte";
        var parametros = new List<(string, object?)> { ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@corte", Utiles.Truncar(corte)) };
        if (almacenId is { } a)
        {
            condicion += " AND m.almacen_id = @a";
            parametros.Add(("@a", a));
        }

        if (conceptoId is { } c)
        {
            condicion += " AND m.concepto_id = @c";
            parametros.Add(("@c", c));
        }

        var ids = await FiltroDeConceptosAsync(sesion, null, categoriaId, ct);
        if (ids is not null)
        {
            if (ids.Count == 0)
            {
                return Resultado.Correcto(new ValuacionDto([], pagina.Pagina, pagina.Tamano, 0, fecha, (await empresa.MonedaAsync(sesion.EmpresaId, ct) ?? string.Empty), 0m));
            }

            var (cond, pars) = EnLista("m.concepto_id", ids, "@k");
            condicion += cond;
            parametros.AddRange(pars);
        }

        // Una fila por producto y almacén (su último movimiento hasta el corte), con el costo del último movimiento del producto en la sucursal.
        var cte =
            "WITH ult AS (SELECT m.concepto_id, m.almacen_id, m.existencia_resultante, m.costo_promedio_resultante, "
            + "ROW_NUMBER() OVER (PARTITION BY m.concepto_id, m.almacen_id ORDER BY m.creado_en DESC, m.secuencia DESC) AS n FROM inv_movimiento m WHERE " + condicion + "), "
            + "costo AS (SELECT m.concepto_id, m.costo_promedio_resultante AS costo, ROW_NUMBER() OVER (PARTITION BY m.concepto_id ORDER BY m.creado_en DESC, m.secuencia DESC) AS n "
            + "FROM inv_movimiento m WHERE m.empresa_id = @e AND m.sucursal_id = @s AND m.creado_en < @corte), "
            + "v AS (SELECT u.concepto_id, u.almacen_id, u.existencia_resultante AS existencia, k.costo AS costo FROM ult u JOIN costo k ON k.concepto_id = u.concepto_id AND k.n = 1 "
            + "WHERE u.n = 1 AND u.existencia_resultante <> 0) ";
        var totales = await sql.ListarAsync(
            cte + "SELECT COUNT(*), COALESCE(SUM(ROUND(existencia * costo, 2)), 0) FROM v", l => (Total: l.GetInt32(0), Valor: l.GetDecimal(1)), ct, [.. parametros]);
        var filas = await sql.ListarAsync(
            cte + "SELECT concepto_id, almacen_id, existencia, costo FROM v ORDER BY almacen_id, concepto_id LIMIT @n OFFSET @o",
            l => (Concepto: l.GetGuid(0), Almacen: l.GetGuid(1), Existencia: l.GetDecimal(2), Costo: l.GetDecimal(3)), ct, [.. parametros, ("@n", pagina.Tamano), ("@o", pagina.Saltar)]);
        var nombres = await ResumenesAsync(sesion, filas.Select(f => f.Concepto), ct);
        var datos = filas.Where(f => nombres.ContainsKey(f.Concepto))
            .Select(f => new RenglonDeValuacion(
                f.Concepto, nombres[f.Concepto].Codigo, nombres[f.Concepto].Nombre, f.Almacen, f.Existencia, f.Costo, Math.Round(f.Existencia * f.Costo, 2, MidpointRounding.AwayFromZero), f.Existencia < 0))
            .ToList();
        return Resultado.Correcto(new ValuacionDto(datos, pagina.Pagina, pagina.Tamano, totales[0].Total, fecha, (await empresa.MonedaAsync(sesion.EmpresaId, ct) ?? string.Empty), totales[0].Valor));
    }
}

/// <summary>El permiso de costo es de CAT: se nombra aquí una vez para no repetir el literal.</summary>
internal static class PermisosDeCatalogoCosto
{
    public const string CostoConsultar = Plataforma.Catalogo.Contratos.PermisosDeCatalogo.CostoConsultar;
}
