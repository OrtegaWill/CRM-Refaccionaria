using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;

namespace Plataforma.Ventas.Aplicacion;

/// <summary>
/// Comprobaciones de los datos de VEN después de migrar o restaurar (SPEC-CORE-002; PI-PLA-06 y 07): referencias huérfanas, folios (BR-CORE-006), totales contra
/// las líneas (BR-VEN-007, BR-VEN-008), saldo por pagar, devoluciones (BR-VEN-013), cancelaciones (BR-VEN-009) y anticipos (BR-VEN-012). Solo lee.
/// </summary>
public sealed class VerificacionDeDatosDeVentas(IConexionOperacion operacion, ComandosSql sql, ISeriesParaVerificacion series) : IVerificacionDeDatos
{
    private static readonly RelacionInterna[] Relaciones =
    [
        new("ven_documento_linea", "documento_id", "ven_documento"),
        new("ven_documento_linea_impuesto", "linea_id", "ven_documento_linea"),
        new("ven_documento_linea_autorizacion", "linea_id", "ven_documento_linea"),
        new("ven_documento_pago_aplicado", "documento_id", "ven_documento"),
        new("ven_cotizacion_linea", "cotizacion_id", "ven_cotizacion"),
        new("ven_cotizacion_linea_impuesto", "linea_id", "ven_cotizacion_linea"),
        new("ven_cotizacion_linea_autorizacion", "linea_id", "ven_cotizacion_linea"),
        new("ven_cancelacion", "documento_id", "ven_documento"),
        new("ven_devolucion", "documento_id", "ven_documento"),
        new("ven_devolucion_linea", "devolucion_id", "ven_devolucion"),
        new("ven_devolucion_linea", "linea_id", "ven_documento_linea"),
        new("ven_devolucion_linea_impuesto", "devolucion_linea_id", "ven_devolucion_linea"),
        new("ven_anticipo_aplicacion", "anticipo_id", "ven_anticipo"),
        new("ven_anticipo_aplicacion", "documento_id", "ven_documento"),
        new("ven_anticipo_aplicacion", "compensa_a_id", "ven_anticipo_aplicacion"),
    ];

    private static readonly (string Tabla, string Tipo)[] Folios =
    [
        ("ven_documento", ConfirmarVenta.TipoDeFolio),
        ("ven_cotizacion", AdministrarCotizaciones.TipoDeFolio),
        ("ven_devolucion", DevolverVenta.TipoDeFolio),
        ("ven_anticipo", Anticipos.TipoDeFolio),
    ];

    public string Modulo => "ven";

    public async Task<IReadOnlyList<ComprobacionDeDatos>> ComprobarAsync(CancellationToken cancelacion) =>
        (await operacion.EjecutarAsync(
            async ct =>
            {
                var resultados = new List<ComprobacionDeDatos>(await ReferenciasHuerfanas.ComprobarAsync(sql, Modulo, Relaciones, ct));
                var guardadas = await series.ListarAsync(ct);
                foreach (var (tabla, tipo) in Folios)
                {
                    resultados.Add(await FoliosAsync(tabla, tipo, guardadas, ct));
                }
                resultados.Add(await TotalesAsync(ct));
                resultados.Add(await SaldosAsync(ct));
                resultados.Add(await DevolucionesAsync(ct));
                resultados.Add(await CancelacionesAsync(ct));
                resultados.Add(await AnticiposAsync(ct));
                return Resultado.Correcto<IReadOnlyList<ComprobacionDeDatos>>(resultados);
            },
            cancelacion)).Valor;

    /// <summary>Total e impuestos del documento: la suma exacta de sus líneas llevada a centavos una sola vez (SPEC-VEN-001 §6.1, DEC-142; BR-VEN-007 y BR-VEN-008).</summary>
    private Task<ComprobacionDeDatos> TotalesAsync(CancellationToken ct) => ContrastarAsync(
        "ven.totales",
        "SELECT COUNT(*) FROM ven_documento",
        "SELECT d.folio FROM ven_documento d LEFT JOIN ( " +
        " SELECT l.documento_id, SUM(l.base + COALESCE(i.monto, 0)) AS total, SUM(COALESCE(i.monto, 0)) AS impuestos FROM ven_documento_linea l " +
        " LEFT JOIN (SELECT linea_id, SUM(monto) AS monto FROM ven_documento_linea_impuesto GROUP BY linea_id) i ON i.linea_id = l.id GROUP BY l.documento_id) s ON s.documento_id = d.id " +
        "WHERE d.total <> ROUND(COALESCE(s.total, 0), 2) OR d.impuestos <> ROUND(COALESCE(s.impuestos, 0), 2) ",
        ct);

    /// <summary>Lo que se debe de una venta confirmada es su total menos lo pasado a crédito, pagado, cubierto con anticipos y saldo a favor, y lo devuelto contra el saldo; cancelada no debe nada (SPEC-VEN-001; SPEC-VEN-003).</summary>
    private Task<ComprobacionDeDatos> SaldosAsync(CancellationToken ct) => ContrastarAsync(
        "ven.saldos",
        "SELECT COUNT(*) FROM ven_documento",
        "SELECT d.folio FROM ven_documento d LEFT JOIN (SELECT documento_id, SUM(importe) AS importe, SUM(importe_saldo_pendiente) AS pendiente FROM ven_devolucion GROUP BY documento_id) v " +
        "ON v.documento_id = d.id WHERE d.importe_devuelto <> COALESCE(v.importe, 0) OR d.saldo_por_pagar <> IF(d.estado = 'cancelado', 0, " +
        "d.total - d.importe_a_credito - d.importe_pagado - d.importe_anticipos - d.importe_saldo_favor - COALESCE(v.pendiente, 0)) ",
        ct);

    /// <summary>Lo devuelto que guarda cada línea es la suma de sus devoluciones, y no pasa de lo vendido (BR-VEN-013).</summary>
    private Task<ComprobacionDeDatos> DevolucionesAsync(CancellationToken ct) => ContrastarAsync(
        "ven.devoluciones.cantidades",
        "SELECT COUNT(*) FROM ven_documento_linea",
        "SELECT BIN_TO_UUID(l.id) FROM ven_documento_linea l LEFT JOIN (SELECT linea_id, SUM(cantidad) AS cantidad FROM ven_devolucion_linea GROUP BY linea_id) v ON v.linea_id = l.id " +
        "WHERE l.cantidad_devuelta <> COALESCE(v.cantidad, 0) OR COALESCE(v.cantidad, 0) > l.cantidad ",
        ct);

    /// <summary>Una venta está cancelada si y solo si tiene su cancelación con motivo (BR-VEN-009).</summary>
    private Task<ComprobacionDeDatos> CancelacionesAsync(CancellationToken ct) => ContrastarAsync(
        "ven.cancelaciones",
        "SELECT COUNT(*) FROM ven_documento",
        "SELECT d.folio FROM ven_documento d LEFT JOIN ven_cancelacion c ON c.documento_id = d.id WHERE (d.estado = 'cancelado') <> (c.id IS NOT NULL) ",
        ct);

    /// <summary>De un anticipo no se aplica y devuelve más que su importe; una compensación resta lo aplicado (BR-VEN-012; SPEC-VEN-003).</summary>
    private Task<ComprobacionDeDatos> AnticiposAsync(CancellationToken ct) => ContrastarAsync(
        "ven.anticipos",
        "SELECT COUNT(*) FROM ven_anticipo",
        "SELECT a.folio FROM ven_anticipo a JOIN (SELECT anticipo_id, SUM(IF(compensa_a_id IS NULL, importe, -importe)) AS usado FROM ven_anticipo_aplicacion GROUP BY anticipo_id) u " +
        "ON u.anticipo_id = a.id WHERE u.usado > a.importe OR u.usado < 0 ",
        ct);


    /// <summary>Cuenta lo revisado y las filas que rompen la invariante; <paramref name="malos"/> devuelve una fila por falla con su folio o identificador.</summary>
    private async Task<ComprobacionDeDatos> ContrastarAsync(string codigo, string revisados, string malos, CancellationToken ct)
    {
        var fallas = await sql.ContarAsync($"SELECT COUNT(*) FROM ({malos}) m", ct);
        var muestras = fallas == 0 ? [] : await sql.ListarAsync($"{malos} LIMIT {ReferenciasHuerfanas.Muestras}", l => l.GetString(0), ct);
        return new ComprobacionDeDatos(codigo, await sql.ContarAsync(revisados, ct), fallas, muestras);
    }

    /// <summary>Folios repetidos en una sucursal, sin serie, o que la serie volvería a entregar (BR-CORE-006).</summary>
    private async Task<ComprobacionDeDatos> FoliosAsync(string tabla, string tipo, IReadOnlyList<SerieParaVerificacion> guardadas, CancellationToken ct)
    {
        var revisados = await sql.ContarAsync($"SELECT COUNT(*) FROM {tabla}", ct);
        var malos = new List<string>(await sql.ListarAsync(
            $"SELECT MIN(folio) FROM {tabla} GROUP BY sucursal_id, folio_serie, folio_numero HAVING COUNT(*) > 1 LIMIT 100", l => "repetido " + l.GetString(0), ct));
        foreach (var sucursal in await sql.ListarAsync($"SELECT DISTINCT sucursal_id FROM {tabla}", l => l.GetGuid(0), ct))
        {
            if (guardadas.FirstOrDefault(s => s.SucursalId == sucursal && s.TipoDocumento == tipo) is not { } serie)
            {
                malos.Add($"sin serie {tipo} en la sucursal {sucursal}");
                continue;
            }

            malos.AddRange(await sql.ListarAsync(
                $"SELECT folio FROM {tabla} WHERE sucursal_id = @s AND folio_serie = @p AND folio_numero >= @sig LIMIT 100",
                l => "adelante de la serie " + l.GetString(0), ct, ("@s", sucursal), ("@p", serie.Prefijo), ("@sig", serie.Siguiente)));
        }

        return new ComprobacionDeDatos($"{Modulo}.folios.{tabla}", revisados, malos.Count, [.. malos.Take(ReferenciasHuerfanas.Muestras)]);
    }
}
