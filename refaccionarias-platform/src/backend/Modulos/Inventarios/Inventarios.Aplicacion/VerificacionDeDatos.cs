using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;

namespace Plataforma.Inventarios.Aplicacion;

/// <summary>
/// Comprobaciones de los datos de INV después de migrar o restaurar (PI-PLA-06 y 07): saldos contra movimientos, reservas y tránsito (BR-INV-002), saldos
/// que faltan, referencias huérfanas y folios. Solo lee: usa la misma comparación que la tarea diaria, sin escribir en <c>inv_verificacion</c>.
/// </summary>
public sealed class VerificacionDeDatosDeInventarios(IConexionOperacion operacion, ComandosSql sql, TareasDeInventarios tareas, ISeriesParaVerificacion series) : IVerificacionDeDatos
{
    private static readonly RelacionInterna[] Relaciones =
    [
        new("inv_ubicacion", "almacen_id", "inv_almacen"),
        new("inv_ubicacion", "padre_id", "inv_ubicacion"),
        new("inv_producto_almacen", "almacen_id", "inv_almacen"),
        new("inv_producto_almacen", "ubicacion_id", "inv_ubicacion"),
        new("inv_saldo", "almacen_id", "inv_almacen"),
        new("inv_reserva", "almacen_id", "inv_almacen"),
        new("inv_conteo", "almacen_id", "inv_almacen"),
        new("inv_conteo", "ajuste_id", "inv_ajuste"),
        new("inv_conteo_linea", "conteo_id", "inv_conteo"),
        new("inv_ajuste", "almacen_id", "inv_almacen"),
        new("inv_ajuste", "conteo_id", "inv_conteo"),
        new("inv_ajuste", "traspaso_id", "inv_traspaso"),
        new("inv_ajuste_linea", "ajuste_id", "inv_ajuste"),
        new("inv_traspaso", "almacen_origen_id", "inv_almacen"),
        new("inv_traspaso", "almacen_destino_id", "inv_almacen"),
        new("inv_traspaso", "ajuste_id", "inv_ajuste"),
        new("inv_traspaso_linea", "traspaso_id", "inv_traspaso"),
    ];

    /// <summary>
    /// Las relaciones que tocan los movimientos van con la sentencia entera escrita: la regla de arquitectura de BR-INV-001 no admite el nombre de esa tabla
    /// suelto para armar una consulta. Cada fila es: tabla y columna, consulta que cuenta y consulta que lista las huérfanas (como mucho cien).
    /// </summary>
    private static readonly (string Nombre, string Contar, string Huerfanas)[] DeMovimientos =
    [
        ("movimientos.almacen_id",
            "SELECT COUNT(almacen_id) FROM inv_movimiento",
            "SELECT h.almacen_id FROM inv_movimiento h LEFT JOIN inv_almacen p ON p.id = h.almacen_id WHERE p.id IS NULL LIMIT 100"),
        ("movimientos.compensa_a_id",
            "SELECT COUNT(compensa_a_id) FROM inv_movimiento",
            "SELECT h.compensa_a_id FROM inv_movimiento h LEFT JOIN inv_movimiento p ON p.id = h.compensa_a_id WHERE h.compensa_a_id IS NOT NULL AND p.id IS NULL LIMIT 100"),
        ("inv_negativo_pendiente.movimiento_id",
            "SELECT COUNT(movimiento_id) FROM inv_negativo_pendiente",
            "SELECT h.movimiento_id FROM inv_negativo_pendiente h LEFT JOIN inv_movimiento p ON p.id = h.movimiento_id WHERE p.id IS NULL LIMIT 100"),
        ("inv_ajuste_linea.movimiento_id",
            "SELECT COUNT(movimiento_id) FROM inv_ajuste_linea",
            "SELECT h.movimiento_id FROM inv_ajuste_linea h LEFT JOIN inv_movimiento p ON p.id = h.movimiento_id WHERE h.movimiento_id IS NOT NULL AND p.id IS NULL LIMIT 100"),
    ];

    private static readonly (string Tabla, string TipoDeFolio)[] Documentos =
        [("inv_ajuste", "inv.ajuste"), ("inv_conteo", "inv.conteo"), ("inv_traspaso", "inv.traspaso")];

    public string Modulo => "inv";

    public async Task<IReadOnlyList<ComprobacionDeDatos>> ComprobarAsync(CancellationToken cancelacion) =>
        (await operacion.EjecutarAsync(
            async ct =>
            {
                var resultados = new List<ComprobacionDeDatos> { await SaldosAsync(ct), await FaltantesAsync(ct) };
                resultados.AddRange(await ReferenciasHuerfanas.ComprobarAsync(sql, Modulo, Relaciones, ct));
                foreach (var (nombre, contar, huerfanas) in DeMovimientos)
                {
                    var revisados = await sql.ContarAsync(contar, ct);
                    var sueltas = await sql.ListarAsync(huerfanas, l => l.GetGuid(0).ToString(), ct);
                    resultados.Add(new ComprobacionDeDatos($"inv.huerfanas.{nombre}", revisados, sueltas.Count, [.. sueltas.Take(ReferenciasHuerfanas.Muestras)]));
                }

                var guardadas = await series.ListarAsync(ct);
                foreach (var (tabla, tipo) in Documentos)
                {
                    resultados.Add(await FoliosAsync(tabla, tipo, guardadas, ct));
                }

                return Resultado.Correcto<IReadOnlyList<ComprobacionDeDatos>>(resultados);
            },
            cancelacion)).Valor;

    private async Task<ComprobacionDeDatos> SaldosAsync(CancellationToken ct)
    {
        var sucursales = await sql.ListarAsync("SELECT DISTINCT empresa_id, sucursal_id FROM inv_saldo", l => (Empresa: l.GetGuid(0), Sucursal: l.GetGuid(1)), ct);
        long revisados = 0;
        var total = 0;
        var diferencias = new List<DiferenciaDeSaldo>();
        foreach (var (empresa, sucursal) in sucursales)
        {
            // Los saldos que faltan los cuenta su propia comprobación.
            var comparados = await tareas.CompararSaldosAsync(empresa, sucursal, true, ct);
            revisados += comparados.Revisados;
            total += comparados.Total;
            diferencias.AddRange(comparados.Diferencias);
        }

        return new ComprobacionDeDatos(
            "inv.saldos", revisados, total,
            [.. diferencias.Take(ReferenciasHuerfanas.Muestras).Select(d => $"concepto {d.ConceptoId} almacén {d.AlmacenId}")]);
    }

    /// <summary>Movimientos o reservas activas que suman algo y no tienen fila de saldo: la comparación por saldo no los ve.</summary>
    private async Task<ComprobacionDeDatos> FaltantesAsync(CancellationToken ct)
    {
        var revisados = await sql.ContarAsync(
            "SELECT COUNT(*) FROM (SELECT sucursal_id, concepto_id, almacen_id FROM inv_movimiento GROUP BY sucursal_id, concepto_id, almacen_id HAVING SUM(sentido * cantidad) <> 0 "
            + "UNION SELECT sucursal_id, concepto_id, almacen_id FROM inv_reserva WHERE estado = 'activa' AND cantidad > cantidad_consumida) o", ct);
        var faltan = await sql.ListarAsync(
            "SELECT o.concepto_id, o.almacen_id FROM (SELECT sucursal_id, concepto_id, almacen_id FROM inv_movimiento GROUP BY sucursal_id, concepto_id, almacen_id HAVING SUM(sentido * cantidad) <> 0 "
            + "UNION SELECT sucursal_id, concepto_id, almacen_id FROM inv_reserva WHERE estado = 'activa' AND cantidad > cantidad_consumida) o "
            + "LEFT JOIN inv_saldo s ON s.sucursal_id = o.sucursal_id AND s.concepto_id = o.concepto_id AND s.almacen_id = o.almacen_id WHERE s.id IS NULL LIMIT 100",
            l => $"concepto {l.GetGuid(0)} almacén {l.GetGuid(1)}", ct);
        return new ComprobacionDeDatos("inv.saldos.faltantes", revisados, faltan.Count, [.. faltan.Take(ReferenciasHuerfanas.Muestras)]);
    }

    /// <summary>Folios repetidos en una sucursal, sin serie, o que la serie volvería a entregar (BR-CORE-006).</summary>
    private async Task<ComprobacionDeDatos> FoliosAsync(string tabla, string tipo, IReadOnlyList<SerieParaVerificacion> guardadas, CancellationToken ct)
    {
        var revisados = await sql.ContarAsync($"SELECT COUNT(*) FROM {tabla}", ct);
        var malos = new List<string>(await sql.ListarAsync($"SELECT folio FROM {tabla} GROUP BY sucursal_id, folio HAVING COUNT(*) > 1 LIMIT 100", l => "repetido " + l.GetString(0), ct));
        var sucursales = await sql.ListarAsync($"SELECT DISTINCT sucursal_id FROM {tabla}", l => l.GetGuid(0), ct);
        foreach (var sucursal in sucursales)
        {
            if (guardadas.FirstOrDefault(s => s.SucursalId == sucursal && s.TipoDocumento == tipo) is not { } serie)
            {
                malos.Add($"sin serie {tipo} en la sucursal {sucursal}");
                continue;
            }

            malos.AddRange(await sql.ListarAsync(
                $"SELECT folio FROM {tabla} WHERE sucursal_id = @s AND LEFT(folio, CHAR_LENGTH(@p)) = @p AND SUBSTRING(folio, CHAR_LENGTH(@p) + 1) REGEXP '^[0-9]+$' "
                + "AND CAST(SUBSTRING(folio, CHAR_LENGTH(@p) + 1) AS UNSIGNED) >= @sig LIMIT 100",
                l => "adelante de la serie " + l.GetString(0), ct, ("@s", sucursal), ("@p", serie.Prefijo), ("@sig", serie.Siguiente)));
        }

        return new ComprobacionDeDatos($"inv.folios.{tabla}", revisados, malos.Count, [.. malos.Take(ReferenciasHuerfanas.Muestras)]);
    }
}
