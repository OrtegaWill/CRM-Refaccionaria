using System.Text.Json;
using Xunit;

namespace Plataforma.Herramientas.GeneradorDemo.Pruebas;

/// <summary>
/// IT-719 (DEC-270, SPEC-DEMO-001 R4 y AC-DEMO-03): con el historial reducido de 7 días, las pantallas que quedaban vacías tienen filas y lo que se sembró pasó por las rutas reales
/// (sin esas rutas, el producto lo rechaza y el generador falla). Reutiliza el fixture de <see cref="HistorialReducidoPruebas"/>; la suma de 75 días se mide en la generación completa.
/// </summary>
[Collection("GeneradorDemo")]
public sealed class PantallasDelHistorialPruebas(HistorialReducido h) : IClassFixture<HistorialReducido>
{
    private static readonly string[] Listas = ["tablas", "historial"];

    private Task<long> N(string sql) => h.MySql.EscalarAsync(h.BaseA, sql);

    [Fact(Timeout = 600_000)]
    public async Task IT719_2_RC_17_y_el_resto_de_las_reglas_dan_cero_con_las_tablas_nuevas()
    {
        Assert.True(h.Codigos.All(c => c == 0), $"códigos {string.Join(",", h.Codigos)}: {h.Errores}");
        var validacion = JsonElement.Parse(await File.ReadAllTextAsync(Path.Combine(h.SalidaA, "validacion.json")));
        Assert.Equal(0, validacion.GetProperty("violaciones").GetInt32());
        Assert.Equal("PASA", validacion.GetProperty("verificarDatos").GetString());
        var exigidas = JsonElement.Parse(await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "Datos", "pantallas.json"))).GetProperty("exigidas")
            .EnumerateArray().SelectMany(m => Listas.Where(k => m.TryGetProperty(k, out _)).SelectMany(k => m.GetProperty(k).EnumerateArray().Select(t => t.GetString()!))).ToList();
        foreach (var tabla in exigidas)
        {
            if (!Plataforma.Herramientas.GeneradorDemo.Validacion.ReglasDeConsistencia.TablaExigidaConDias(tabla, HistorialReducido.Dias))
            {
                continue; // IT-763: con 7 días no hay cierre técnico con saldo por pagar; desde 8 días la tabla se exige.
            }

            Assert.True(await N($"SELECT COUNT(*) FROM `{tabla}`") > 0, $"RC-17: la tabla {tabla} está vacía");
        }
    }

    [Fact(Timeout = 600_000)]
    public async Task IT719_3_Credito_devolucion_de_abono_saldo_a_favor_aplicado_proveedor_y_saldos_iniciales()
    {
        Assert.True(await N("SELECT COUNT(*) FROM fin_devolucion_de_abono") >= 1);
        Assert.True(await N("SELECT COUNT(*) FROM fin_saldo_favor") >= 1);
        // Ninguna aplicación pasa del saldo a favor que la origina (BR-FIN-003): el producto la rechaza y el generador falla.
        Assert.Equal(0, await N("SELECT COUNT(*) FROM (SELECT saldo_favor_id, SUM(CASE WHEN compensa_a_id IS NULL THEN importe ELSE -importe END) AS usado FROM fin_saldo_favor_aplicacion GROUP BY saldo_favor_id) a JOIN fin_saldo_favor f ON f.id = a.saldo_favor_id WHERE a.usado > f.importe"));
        Assert.True(await N("SELECT COUNT(*) FROM fin_saldo_favor_proveedor_aplicacion WHERE compensa_a_id IS NULL") >= 1, "un saldo a favor de proveedor aplicado");
        Assert.True(await N("SELECT COUNT(*) FROM com_documento_proveedor WHERE tipo = 'notaCredito'") >= 1);
        Assert.True(await N("SELECT COUNT(*) FROM fin_saldo_inicial_carga") >= 1);
        Assert.True(await N("SELECT COUNT(*) FROM fin_saldo_inicial_partida") >= 3);
        Assert.True(await N("SELECT COUNT(*) FROM fin_saldo_inicial_partida WHERE revertida = 1") >= 1);
        Assert.Equal(1, await N("SELECT COUNT(*) FROM fin_saldo_inicial_reversa_operacion"));
        var validacion = JsonElement.Parse(await File.ReadAllTextAsync(Path.Combine(h.SalidaA, "validacion.json")));
        Assert.Equal("PASA", validacion.GetProperty("verificarDatos").GetString());
    }

    [Fact(Timeout = 600_000)]
    public async Task IT719_4_Inventario_negativo_pendiente_autorizado_devolucion_a_proveedor_con_su_salida_y_kardex_integro()
    {
        Assert.True(await N("SELECT COUNT(*) FROM inv_negativo_pendiente WHERE autorizacion_id IS NOT NULL") >= 1);
        Assert.Equal(0, await N("SELECT COUNT(*) FROM inv_negativo_pendiente WHERE autorizacion_id IS NULL"));
        Assert.True(await N("SELECT COUNT(*) FROM com_devolucion") >= 1);
        Assert.Equal(0, await N("SELECT COUNT(*) FROM com_devolucion_linea l LEFT JOIN inv_movimiento m ON m.id = l.movimiento_id WHERE m.id IS NULL OR m.sentido <> -1 OR m.cantidad <> l.cantidad"));
        // BR-INV-001 y BR-INV-002 (RC-05 y RC-06): con el negativo, la existencia sigue siendo la suma de los movimientos.
        Assert.Equal(0, await N(
            "SELECT COUNT(*) FROM inv_saldo s LEFT JOIN (SELECT concepto_id, almacen_id, SUM(sentido * cantidad) AS suma FROM inv_movimiento GROUP BY concepto_id, almacen_id) m " +
            "ON m.concepto_id = s.concepto_id AND m.almacen_id = s.almacen_id WHERE s.existencia <> COALESCE(m.suma, 0)"));
    }

    [Fact(Timeout = 600_000)]
    public async Task IT719_4_BR_INV_006_la_excepcion_de_negativo_no_queda_encendida_al_terminar()
    {
        Assert.True(await N("SELECT COUNT(*) FROM inv_negativo_pendiente") >= 1, "la corrida debe haber usado la excepción");
        Assert.Equal(0, await N("SELECT COUNT(*) FROM core_parametro_valor v JOIN core_parametro_definicion d ON d.id = v.parametro_id WHERE d.codigo = 'inv.negativo_permitido' AND LOWER(v.valor) IN ('true', '1')"));
    }

    [Fact(Timeout = 600_000)]
    public async Task IT719_5_Maestros_ventas_en_espera_avisos_y_conteos_de_las_pantallas()
    {
        Assert.True(await N("SELECT COUNT(*) FROM cat_impuesto") >= 3);
        Assert.True(await N("SELECT COUNT(*) FROM ter_tipo_unidad") >= 4);
        Assert.True(await N("SELECT COUNT(*) FROM inv_ubicacion") >= 6);
        Assert.True(await N("SELECT COUNT(*) FROM crm_segmento") >= 3);
        Assert.True(await N("SELECT COUNT(*) FROM pos_venta_espera") >= 1);
        // Una venta en espera no toca el inventario (BR-INV-004): ningún movimiento la cita.
        Assert.Equal(0, await N("SELECT COUNT(*) FROM inv_movimiento m JOIN pos_venta_espera e ON e.id = m.origen_id"));
        Assert.Equal(await N("SELECT COUNT(*) FROM core_modulo WHERE obligatorio = 0"), await N("SELECT COUNT(*) FROM core_modulo_habilitado"));
        Assert.True(await N("SELECT COUNT(*) FROM core_aviso") >= 1);
        Assert.True(await N("SELECT COUNT(*) FROM core_aviso_lectura") >= 1);
        Assert.True(await N("SELECT COUNT(*) FROM tal_cita") == 0 && await N("SELECT COUNT(*) FROM core_licencia") == 0 && await N("SELECT COUNT(*) FROM inv_traspaso_entrante") == 0,
            "tal_cita, core_licencia e inv_traspaso_entrante no tienen escritor sembrable y van a sinDatos");
    }
}
