using System.Data.Common;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Taller.Dominio;
using Plataforma.Ventas.Contratos;

namespace Plataforma.Taller.Aplicacion;

/// <summary>Una versión del presupuesto tal como está guardada (SPEC-TAL-001, modelo común D).</summary>
internal sealed record FilaPresupuesto(
    Guid Id, int VersionNumero, bool EsComplementario, string Estado, string Moneda, bool ConImpuesto, string? Observaciones, DateOnly? VigenteHasta, decimal Subtotal, decimal DescuentoTotal,
    decimal Impuestos, decimal Total, string? Huella, DateTimeOffset? EnviadoEn, Guid? EnviadoPor, string? MotivoDescarte);

/// <summary>La línea viva de la orden, con lo último que calculó VEN (nulo antes del primer cálculo).</summary>
internal sealed record FilaLinea(
    Guid Id, int Numero, string Tipo, bool Libre, Guid ConceptoId, string Codigo, string Descripcion, string UnidadClave, string UnidadNombre, Guid? AlmacenId, Guid? TecnicoId, int? Tiempo,
    Guid? HallazgoId, string? Compatibilidad, decimal? PrecioConvenido, decimal? DescuentoManual, decimal Cantidad, string Estado, Guid PresupuestoId, decimal Autorizada, decimal Consumida,
    decimal NoRequerida, decimal Cobrada, bool ManejaExistencias, Guid? ListaPrecioId, decimal? PrecioLista, string? DescuentoTipo, decimal? DescuentoPorcentaje, decimal? DescuentoMonto,
    decimal? PrecioAplicado, decimal? Base, decimal? Impuestos, decimal? Importe, Guid? SustituyeAId = null, string? OrigenPrecio = null);

/// <summary>La copia inmutable de una línea en una versión enviada (<c>tal_presupuesto_linea</c>). <see cref="OrigenPrecio"/>: de dónde salió <see cref="PrecioLista"/> (tal/0011, IT-619).</summary>
internal sealed record FilaCopia(
    Guid Id, Guid OrdenLineaId, int Numero, decimal Cantidad, string Tipo, Guid ConceptoId, bool Libre, string Codigo, string Descripcion, string UnidadClave, string UnidadNombre, Guid? AlmacenId,
    Guid? ListaPrecioId, decimal PrecioLista, decimal? PrecioConvenido, decimal? DescuentoManual, string DescuentoTipo, decimal DescuentoPorcentaje, decimal DescuentoMonto, decimal PrecioAplicado,
    decimal Base, decimal Impuestos, decimal Importe, string? OrigenPrecio = null);

/// <summary>Una autorización interna de CORE que ampara una excepción de la línea copiada.</summary>
public sealed record AutorizacionInternaDto(string Accion, Guid AutorizacionId, Guid? AutorizadorId);

/// <summary>Columnas y lectores de las tablas del presupuesto: una sola definición para escribir, consultar e imprimir.</summary>
internal static class PresupuestoSql
{
    public const string ColumnasDePresupuesto =
        "id, version_numero, es_complementario, estado, moneda, precios_con_impuesto, observaciones, vigente_hasta, subtotal, descuento_total, impuestos, total, huella, enviado_en, enviado_por, "
        + "motivo_descarte";

    public const string ColumnasDeLinea =
        "id, numero, tipo, libre, concepto_id, codigo, descripcion, unidad_clave, unidad_nombre, almacen_id, tecnico_id, tiempo_estimado_min, hallazgo_id, compatibilidad, precio_convenido, "
        + "descuento_manual, cantidad_presupuestada, estado, presupuesto_id, cantidad_autorizada, cantidad_consumida, cantidad_no_requerida, cantidad_cobrada, maneja_existencias, lista_precio_id, "
        + "precio_lista, descuento_tipo, descuento_porcentaje, descuento_monto, precio_aplicado, base, impuestos, importe, sustituye_a_id, precio_origen";

    public const string ColumnasDeCopia =
        "id, orden_linea_id, numero, cantidad, tipo, concepto_id, libre, codigo, descripcion, unidad_clave, unidad_nombre, almacen_id, lista_precio_id, precio_lista, precio_convenido, "
        + "descuento_manual, descuento_tipo, descuento_porcentaje, descuento_monto, precio_aplicado, base, impuestos, importe, precio_origen";

    /// <summary>Cuántas columnas lee <see cref="LeerCopia"/>: la primera columna que se agregue detrás de <see cref="ColumnasDeCopia"/> va en esta posición (D4: nunca un índice fijo).</summary>
    public static readonly int ColumnasDeCopiaCuenta = ColumnasDeCopia.Split(", ").Length;

    public static FilaPresupuesto LeerPresupuesto(DbDataReader l) =>
        new(l.GetGuid(0), l.GetInt32(1), l.GetBoolean(2), l.GetString(3), l.GetString(4), l.GetBoolean(5), Utiles.TextoONulo(l, 6),
            l.IsDBNull(7) ? null : DateOnly.FromDateTime(l.GetDateTime(7)), l.GetDecimal(8), l.GetDecimal(9), l.GetDecimal(10), l.GetDecimal(11), Utiles.TextoONulo(l, 12),
            ComandosSql.FechaONula(l, 13), Utiles.GuidONulo(l, 14), Utiles.TextoONulo(l, 15));

    public static FilaLinea LeerLinea(DbDataReader l) =>
        new(l.GetGuid(0), l.GetInt32(1), l.GetString(2), l.GetBoolean(3), l.GetGuid(4), l.GetString(5), l.GetString(6), l.GetString(7), l.GetString(8), Utiles.GuidONulo(l, 9), Utiles.GuidONulo(l, 10),
            l.IsDBNull(11) ? null : l.GetInt32(11), Utiles.GuidONulo(l, 12), Utiles.TextoONulo(l, 13), Utiles.DecimalONulo(l, 14), Utiles.DecimalONulo(l, 15), l.GetDecimal(16), l.GetString(17),
            l.GetGuid(18), l.GetDecimal(19), l.GetDecimal(20), l.GetDecimal(21), l.GetDecimal(22), l.GetBoolean(23), Utiles.GuidONulo(l, 24), Utiles.DecimalONulo(l, 25), Utiles.TextoONulo(l, 26),
            Utiles.DecimalONulo(l, 27), Utiles.DecimalONulo(l, 28), Utiles.DecimalONulo(l, 29), Utiles.DecimalONulo(l, 30), Utiles.DecimalONulo(l, 31), Utiles.DecimalONulo(l, 32), Utiles.GuidONulo(l, 33),
            Utiles.TextoONulo(l, 34));

    public static FilaCopia LeerCopia(DbDataReader l) =>
        new(l.GetGuid(0), l.GetGuid(1), l.GetInt32(2), l.GetDecimal(3), l.GetString(4), l.GetGuid(5), l.GetBoolean(6), l.GetString(7), l.GetString(8), l.GetString(9), l.GetString(10),
            Utiles.GuidONulo(l, 11), Utiles.GuidONulo(l, 12), l.GetDecimal(13), Utiles.DecimalONulo(l, 14), Utiles.DecimalONulo(l, 15), l.GetString(16), l.GetDecimal(17), l.GetDecimal(18),
            l.GetDecimal(19), l.GetDecimal(20), l.GetDecimal(21), l.GetDecimal(22), Utiles.TextoONulo(l, 23));
}

/// <summary>
/// Arma el <see cref="PresupuestoDetalle"/> siempre completo y, al final, <see cref="Visible"/> quita los importes a quien no tiene <c>tal.importe.consultar</c> (modelo común E).
/// El evento lleva el objeto completo; ninguna respuesta lo lleva sin pasar por <see cref="Visible"/>.
/// </summary>
internal static class ArmadoDePresupuesto
{
    public static string TipoApi(string tipo) => tipo == LineasDeOrden.ManoObra ? "manoObra" : tipo;

    /// <summary>Las cantidades de la línea; <c>reservada</c> y <c>porSurtir</c> salen de INV al leer (<see cref="EsperaDeRefacciones"/>, K2) y son cero en lo que no se surte.</summary>
    private static CantidadesDeLinea Cantidades(FilaLinea l, decimal presupuestada, SurtidoDeLinea? surtido = null) =>
        new(presupuestada, l.Autorizada, l.Consumida, l.NoRequerida, l.Cobrada, surtido?.Reservada ?? 0m, surtido?.PorSurtir ?? 0m);

    /// <summary>Una línea del borrador con lo que VEN acaba de calcular.</summary>
    public static LineaOrdenDto DeCalculo(FilaLinea l, LineaCalculada? c) => new(
        l.Id, l.Numero, TipoApi(l.Tipo), l.Libre, l.ConceptoId, l.Codigo, l.Descripcion, new UnidadDeLinea(l.UnidadClave, l.UnidadNombre), Cantidades(l, l.Cantidad), l.Estado, l.AlmacenId,
        c?.Existencia is { } x ? new ExistenciaDto(x.Disponible) : null, c?.PrecioLista, l.PrecioConvenido, c?.PrecioAplicado,
        c is null ? null : new DescuentoDto(c.Descuento.Tipo, c.Descuento.Porcentaje, c.Descuento.Monto), l.DescuentoManual, c is null ? null : [.. c.Impuestos.Select(i => new ImpuestoDto(i.Clave, i.Nombre, i.Tasa, i.Monto))],
        c?.Importe, l.TecnicoId, l.Tiempo, l.HallazgoId, l.Compatibilidad, []);

    /// <summary>Una línea con lo último que se guardó de VEN, sin desglose de impuestos (un borrador descartado no tiene copia).</summary>
    public static LineaOrdenDto DeGuardada(FilaLinea l) => new(
        l.Id, l.Numero, TipoApi(l.Tipo), l.Libre, l.ConceptoId, l.Codigo, l.Descripcion, new UnidadDeLinea(l.UnidadClave, l.UnidadNombre), Cantidades(l, l.Cantidad), l.Estado, l.AlmacenId, null,
        l.PrecioLista, l.PrecioConvenido, l.PrecioAplicado, l.DescuentoTipo is { } tipo ? new DescuentoDto(tipo, l.DescuentoPorcentaje ?? 0m, l.DescuentoMonto ?? 0m) : null, l.DescuentoManual, [], l.Importe,
        l.TecnicoId, l.Tiempo, l.HallazgoId, l.Compatibilidad, []);

    /// <summary>Una línea de una versión enviada: precios, impuestos y autorizaciones de la copia; cantidades vivas y datos de trabajo de la línea de la orden.</summary>
    public static LineaOrdenDto DeCopia(
        FilaCopia c, FilaLinea? viva, IReadOnlyList<ImpuestoDto> impuestos, IReadOnlyList<AutorizacionInternaDto> autorizaciones, SurtidoDeLinea? surtido = null) => new(
        c.OrdenLineaId, c.Numero, TipoApi(c.Tipo), c.Libre, c.ConceptoId, c.Codigo, c.Descripcion, new UnidadDeLinea(c.UnidadClave, c.UnidadNombre),
        viva is null ? new CantidadesDeLinea(c.Cantidad, 0m, 0m, 0m, 0m, 0m, 0m) : Cantidades(viva, c.Cantidad, surtido), viva?.Estado ?? LineasDeOrden.Propuesta, c.AlmacenId, null, c.PrecioLista,
        c.PrecioConvenido, c.PrecioAplicado, new DescuentoDto(c.DescuentoTipo, c.DescuentoPorcentaje, c.DescuentoMonto), c.DescuentoManual, impuestos, c.Importe, viva?.TecnicoId, viva?.Tiempo, viva?.HallazgoId,
        viva?.Compatibilidad, [.. autorizaciones]);

    public static PresupuestoDetalle Detalle(
        FilaPresupuesto p, IReadOnlyList<LineaOrdenDto> lineas, IReadOnlyList<AdvertenciaDto> advertencias, TotalesDeCalculo totales, bool vencido, int ordenVersion) => new(
        p.Id, p.VersionNumero, p.EsComplementario, p.Estado, vencido, p.VigenteHasta, p.Moneda, p.ConImpuesto, totales.Subtotal, totales.DescuentoTotal, totales.Impuestos, totales.Total,
        p.Observaciones, lineas, advertencias, p.Huella, p.EnviadoEn, p.EnviadoPor, ordenVersion);

    public static TotalesDeCalculo TotalesGuardados(FilaPresupuesto p) => new(p.Subtotal, p.DescuentoTotal, p.Impuestos, p.Total);

    /// <summary>
    /// Sin <c>tal.importe.consultar</c> se omiten todos los importes: de la línea, precio de lista, convenido y aplicado, descuento (el aplicado y el manual), impuestos e importe; del presupuesto, subtotal, descuento,
    /// impuestos y total. Las autorizaciones internas se quedan (no llevan importes).
    /// </summary>
    public static PresupuestoDetalle Visible(PresupuestoDetalle d, bool importes) => importes
        ? d
        : d with
        {
            Subtotal = null,
            DescuentoTotal = null,
            Impuestos = null,
            Total = null,
            Lineas = [.. d.Lineas.Select(l => l with { PrecioLista = null, PrecioConvenido = null, PrecioAplicado = null, Descuento = null, DescuentoManual = null, Impuestos = null, Importe = null })],
        };
}

/// <summary>Lecturas y escrituras que comparten elaborar, enviar, descartar y consultar. Toda consulta lleva la empresa y la sucursal de quien opera (BR-CORE-001 y 002).</summary>
internal static class EscrituraDePresupuesto
{
    /// <summary>Las líneas de la orden en orden de número; con <paramref name="bloquear"/>, <c>FOR UPDATE</c> (modelo común E: después de la orden).</summary>
    public static Task<IReadOnlyList<FilaLinea>> LineasAsync(ComandosSql sql, Actor actor, Guid ordenId, bool bloquear, CancellationToken ct) => sql.ListarAsync(
        $"SELECT {PresupuestoSql.ColumnasDeLinea} FROM tal_orden_linea WHERE orden_id = @o AND empresa_id = @e AND sucursal_id = @s ORDER BY numero{(bloquear ? " FOR UPDATE" : string.Empty)}",
        PresupuestoSql.LeerLinea, ct, ("@o", ordenId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId));

    /// <summary>Una versión de la orden por su número (el <c>{version}</c> de la ruta).</summary>
    public static Task<FilaPresupuesto?> VersionAsync(ComandosSql sql, Actor actor, Guid ordenId, int numero, bool bloquear, CancellationToken ct) => sql.PrimeroAsync(
        $"SELECT {PresupuestoSql.ColumnasDePresupuesto} FROM tal_presupuesto WHERE orden_id = @o AND version_numero = @n AND empresa_id = @e AND sucursal_id = @s{(bloquear ? " FOR UPDATE" : string.Empty)}",
        PresupuestoSql.LeerPresupuesto, ct, ("@o", ordenId), ("@n", numero), ("@e", actor.EmpresaId), ("@s", actor.SucursalId));

    /// <summary>Guarda en cada línea la copia de precio que calculó VEN, con el origen del precio de lista (IT-619), y en la versión sus totales. TAL no calcula: guarda lo que responde VEN.</summary>
    public static async Task GuardarCalculoAsync(ComandosSql sql, Actor actor, Guid presupuestoId, CalculoDePrecios calculado, DateTimeOffset ahora, CancellationToken ct)
    {
        foreach (var c in calculado.Lineas)
        {
            _ = await sql.EjecutarAsync(
                "UPDATE tal_orden_linea SET codigo = @cod, unidad_clave = @uc, unidad_nombre = @un, lista_precio_id = @lp, precio_lista = @pl, precio_origen = @po, descuento_tipo = @dt, descuento_porcentaje = @dp, "
                + $"descuento_monto = @dmo, precio_aplicado = @pa, base = @b, impuestos = @imp, importe = @i, {Utiles.AsignacionDeCambio} WHERE id = @l AND empresa_id = @e AND sucursal_id = @s", ct,
                Utiles.Origen(actor, ahora).Con(
                    ("@cod", c.Codigo), ("@uc", c.Unidad.Clave), ("@un", c.Unidad.Nombre), ("@lp", c.ListaPrecioId == Guid.Empty ? null : c.ListaPrecioId), ("@pl", c.PrecioLista), ("@po", c.OrigenPrecio),
                    ("@dt", c.Descuento.Tipo), ("@dp", c.Descuento.Porcentaje), ("@dmo", c.Descuento.Monto), ("@pa", c.PrecioAplicado), ("@b", c.Base), ("@imp", c.Impuestos.Sum(x => x.Monto)), ("@i", c.Importe),
                    ("@l", c.LineaId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId)));
        }

        var t = calculado.Totales;
        _ = await sql.EjecutarAsync(
            $"UPDATE tal_presupuesto SET moneda = @m, precios_con_impuesto = @ci, subtotal = @st, descuento_total = @dt, impuestos = @imp, total = @tot, {Utiles.AsignacionDeCambio} "
            + "WHERE id = @p AND empresa_id = @e AND sucursal_id = @s", ct,
            Utiles.Origen(actor, ahora).Con(
                ("@m", calculado.Moneda), ("@ci", calculado.PreciosConImpuesto), ("@st", t.Subtotal), ("@dt", t.DescuentoTotal), ("@imp", t.Impuestos), ("@tot", t.Total), ("@p", presupuestoId),
                ("@e", actor.EmpresaId), ("@s", actor.SucursalId)));
    }

    /// <summary>El dominio de la orden con su último renglón, para validar un cambio de estado o registrar una acción.</summary>
    public static async Task<Orden> DominioAsync(ComandosSql sql, FilaDeOrden orden, CancellationToken ct)
    {
        var ultimo = (int)await sql.ContarAsync("SELECT COALESCE(MAX(numero), 0) FROM tal_orden_evento WHERE orden_id = @o", ct, ("@o", orden.Id));
        return Orden.Rehidratar(orden.Estado, orden.EstadoDesde.UtcDateTime, ultimo);
    }

    /// <summary>Escribe el estado que dejó el dominio, sube la versión de la orden y deja sus renglones (toda operación sobre la orden o sus partes, modelo común E).</summary>
    public static async Task CerrarAsync(ComandosSql sql, RegistroDeTaller registro, Actor actor, FilaDeOrden orden, Orden dominio, DateTimeOffset ahora, CancellationToken ct)
    {
        var cambia = dominio.Estado != orden.Estado;
        _ = await sql.EjecutarAsync(
            $"UPDATE tal_orden SET estado = @estado, estado_desde = @desde, {Utiles.AsignacionDeCambio} WHERE id = @i AND empresa_id = @e AND sucursal_id = @s", ct,
            Utiles.Origen(actor, ahora).Con(
                ("@estado", dominio.Estado), ("@desde", cambia ? Utiles.Truncar(ahora) : Utiles.Truncar(orden.EstadoDesde)), ("@i", orden.Id), ("@e", actor.EmpresaId), ("@s", actor.SucursalId)));
        await registro.RenglonesAsync(actor, orden.Id, dominio, ct);
    }
}

/// <summary>
/// La copia firme de lo autorizado (SPEC-TAL-002 §6.1 punto 3 y T4; SPEC-TAL-004 §6.1 punto 6, paso 5): lista, convenido, descuento e impuestos tal como se guardaron, aunque el catálogo haya
/// cambiado (BR-CAT-002). Una sola definición para calcular lo autorizado (<c>AutorizarPresupuesto</c>) y para el cierre (<c>CierreTecnico</c>).
/// </summary>
internal static class CopiasFirmes
{
    /// <summary>La copia firme de una línea copiada en una versión enviada, con el origen del precio que se guardó al enviarla (IT-619).</summary>
    public static CopiaFirme De(FilaCopia c, bool conImpuesto, IEnumerable<ImpuestoFirme> impuestos) =>
        new(c.ListaPrecioId ?? Guid.Empty, c.PrecioLista, c.PrecioConvenido, c.DescuentoTipo, c.DescuentoPorcentaje, conImpuesto, [.. impuestos], c.OrigenPrecio);

    /// <summary>La copia firme de una sustituta heredada: nunca estuvo en una versión enviada; sus precios son los de la propia línea y sus impuestos, los de <c>tal_sustitucion_impuesto</c>.</summary>
    public static CopiaFirme DeSustituta(FilaLinea l, bool conImpuesto, IEnumerable<ImpuestoFirme> impuestos) =>
        new(l.ListaPrecioId ?? Guid.Empty, l.PrecioLista ?? 0m, l.PrecioConvenido, l.DescuentoTipo ?? "ninguno", l.DescuentoPorcentaje ?? 0m, conImpuesto, [.. impuestos], l.OrigenPrecio);

    /// <summary>Los impuestos copiados de las líneas de una versión, por copia.</summary>
    public static async Task<ILookup<Guid, ImpuestoFirme>> ImpuestosDeVersionAsync(ComandosSql sql, Actor actor, Guid presupuestoId, CancellationToken ct) =>
        (await sql.ListarAsync(
            "SELECT i.presupuesto_linea_id, i.clave, i.nombre, i.tasa FROM tal_presupuesto_linea_impuesto i INNER JOIN tal_presupuesto_linea c ON c.id = i.presupuesto_linea_id "
            + "WHERE c.presupuesto_id = @p AND i.empresa_id = @e AND i.sucursal_id = @s ORDER BY i.clave",
            l => (Copia: l.GetGuid(0), Impuesto: new ImpuestoFirme(l.GetString(1), l.GetString(2), l.GetDecimal(3))), ct,
            ("@p", presupuestoId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId))).ToLookup(x => x.Copia, x => x.Impuesto);

    /// <summary>VEN calcula las copias de una versión en su forma firme, con la cantidad de la versión.</summary>
    public static async Task<Resultado<CalculoDePrecios>> CalcularVersionAsync(
        ComandosSql sql, ICalculoPorOrigen calculo, Actor actor, Guid clienteId, FilaPresupuesto version, IReadOnlyList<FilaCopia> copias, CancellationToken ct)
    {
        var impuestos = await ImpuestosDeVersionAsync(sql, actor, version.Id, ct);
        var lineas = copias.Select(c => new LineaPorCalcularDeOrigen(c.OrdenLineaId, c.ConceptoId, c.Cantidad, c.AlmacenId, null, null, De(c, version.ConImpuesto, impuestos[c.Id]))).ToList();
        return await calculo.CalcularAsync(new CalcularPorOrigenPeticion(clienteId, lineas, false), ct);
    }

    /// <summary>
    /// La copia firme vigente de cada línea de la orden, por línea: la de su versión (<c>presupuesto_linea_id</c>) o, en una sustituta heredada, la suya. Una línea sin ninguna de las dos
    /// (el cargo por diagnóstico) no aparece: quien llama decide cómo viaja.
    /// </summary>
    public static async Task<IReadOnlyDictionary<Guid, (CopiaFirme Firme, decimal PrecioAplicado, decimal Descuento)>> DeLaOrdenAsync(
        ComandosSql sql, Actor actor, Guid ordenId, IReadOnlyList<FilaLinea> lineas, CancellationToken ct)
    {
        var columnas = string.Join(", ", PresupuestoSql.ColumnasDeCopia.Split(", ").Select(c => "c." + c));
        var copias = await sql.ListarAsync(
            $"SELECT {columnas}, p.precios_con_impuesto FROM tal_orden_linea l INNER JOIN tal_presupuesto_linea c ON c.id = l.presupuesto_linea_id INNER JOIN tal_presupuesto p ON p.id = c.presupuesto_id "
            + "WHERE l.orden_id = @o AND l.empresa_id = @e AND l.sucursal_id = @s",
            l => (Copia: PresupuestoSql.LeerCopia(l), ConImpuesto: l.GetBoolean(PresupuestoSql.ColumnasDeCopiaCuenta)), ct, ("@o", ordenId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId));
        var impuestos = (await sql.ListarAsync(
            "SELECT i.presupuesto_linea_id, i.clave, i.nombre, i.tasa FROM tal_presupuesto_linea_impuesto i INNER JOIN tal_orden_linea l ON l.presupuesto_linea_id = i.presupuesto_linea_id "
            + "WHERE l.orden_id = @o AND i.empresa_id = @e AND i.sucursal_id = @s ORDER BY i.clave",
            l => (Copia: l.GetGuid(0), Impuesto: new ImpuestoFirme(l.GetString(1), l.GetString(2), l.GetDecimal(3))), ct,
            ("@o", ordenId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId))).ToLookup(x => x.Copia, x => x.Impuesto);
        var resultado = copias.ToDictionary(
            x => x.Copia.OrdenLineaId, x => (De(x.Copia, x.ConImpuesto, impuestos[x.Copia.Id]), x.Copia.PrecioAplicado, x.Copia.DescuentoPorcentaje));

        var sustitutas = await sql.ListarAsync(
            "SELECT id, linea_nueva_id, precios_con_impuesto FROM tal_sustitucion WHERE orden_id = @o AND hereda = 1 AND empresa_id = @e AND sucursal_id = @s",
            l => (Id: l.GetGuid(0), Linea: l.GetGuid(1), ConImpuesto: l.GetBoolean(2)), ct, ("@o", ordenId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId));
        if (sustitutas.Count > 0)
        {
            var deSustitucion = (await sql.ListarAsync(
                "SELECT i.sustitucion_id, i.clave, i.nombre, i.tasa FROM tal_sustitucion_impuesto i INNER JOIN tal_sustitucion s ON s.id = i.sustitucion_id "
                + "WHERE s.orden_id = @o AND i.empresa_id = @e AND i.sucursal_id = @s ORDER BY i.clave",
                l => (Sustitucion: l.GetGuid(0), Impuesto: new ImpuestoFirme(l.GetString(1), l.GetString(2), l.GetDecimal(3))), ct,
                ("@o", ordenId), ("@e", actor.EmpresaId), ("@s", actor.SucursalId))).ToLookup(x => x.Sustitucion, x => x.Impuesto);
            var porId = lineas.ToDictionary(l => l.Id);
            foreach (var s in sustitutas.Where(s => !resultado.ContainsKey(s.Linea) && porId.ContainsKey(s.Linea)))
            {
                var l = porId[s.Linea];
                resultado[s.Linea] = (DeSustituta(l, s.ConImpuesto, deSustitucion[s.Id]), l.PrecioAplicado ?? 0m, l.DescuentoPorcentaje ?? 0m);
            }
        }

        return resultado;
    }
}
