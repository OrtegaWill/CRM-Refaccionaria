using System.Text.Json;
using Plataforma.Herramientas.GeneradorDemo.Historial;
using Plataforma.Herramientas.GeneradorDemo.Paquete;
using Xunit;

namespace Plataforma.Herramientas.GeneradorDemo.Pruebas;

/// <summary>
/// Historial reducido (7 días, volumen chico) generado dos veces con la misma semilla en bases distintas, reanudado sobre la primera, validado y volcado.
/// Lo comparten CP-DEMO-201 a 204 y 206. La fecha de fin es pasada a propósito: así una fecha con el reloj real queda fuera del historial (M6).
/// </summary>
public sealed class HistorialReducido : IAsyncLifetime
{
    public static readonly DateOnly Fin = new(2026, 9, 30);
    public const int Dias = 7;

    public MySqlDeLasPruebas MySql { get; } = new();

    public string BaseA { get; private set; } = string.Empty;

    public string BaseB { get; private set; } = string.Empty;

    public string SalidaA { get; private set; } = string.Empty;

    public string SalidaB { get; private set; } = string.Empty;

    public int[] Codigos { get; private set; } = [];

    public int CodigoValidar { get; private set; } = -1;

    public int CodigoVolcar { get; private set; } = -1;

    public string Errores { get; private set; } = string.Empty;

    public string[] Secretos { get; private set; } = [];

    public long VentasAntesDeReanudar { get; private set; }

    public async Task InitializeAsync()
    {
        await MySql.InitializeAsync();
        BaseA = await MySql.CrearBaseAsync("hisa");
        BaseB = await MySql.CrearBaseAsync("hisb");
        SalidaA = Directory.CreateTempSubdirectory("demo-his-a-").FullName;
        SalidaB = Directory.CreateTempSubdirectory("demo-his-b-").FullName;
        var volumen = Path.Combine(SalidaA, "..", Path.GetFileName(SalidaA) + "-volumen.json");
        await File.WriteAllTextAsync(volumen, """
            {"productos":80,"categorias":4,"marcas":4,"proveedores":3,"clientes":12,"clientesConCredito":3,"clientesInactivos":1,
             "productosAgotados":4,"productosBajoMinimo":8,"productosInactivos":4,"productosDeAltoValor":4}
            """);
        var errores = new StringWriter();
        using var limite = new CancellationTokenSource(TimeSpan.FromMinutes(8));
        var a = new Generador(new Opciones(BaseA, 7, Dias, Fin, volumen, SalidaA, false, null), MySql.Cadena, TextWriter.Null, errores);
        var b = new Generador(new Opciones(BaseB, 7, Dias, Fin, volumen, SalidaB, false, null), MySql.Cadena, TextWriter.Null, errores);
        var codigoA = await a.EjecutarAsync(limite.Token);
        var codigoB = await b.EjecutarAsync(limite.Token);
        VentasAntesDeReanudar = await MySql.EscalarAsync(BaseA, "SELECT COUNT(*) FROM ven_documento");
        var reanudada = new Generador(new Opciones(BaseA, 7, Dias, Fin, volumen, SalidaA, false, null), MySql.Cadena, TextWriter.Null, errores);
        var codigoReanudada = await reanudada.EjecutarAsync(limite.Token);
        Codigos = [codigoA, codigoB, codigoReanudada];
        Secretos = [.. a.SecretosDeLaCorrida?.Todos() ?? [], .. b.SecretosDeLaCorrida?.Todos() ?? [], .. reanudada.SecretosDeLaCorrida?.Todos() ?? []];
        var vacio = new Dictionary<string, string?>();
        CodigoValidar = await Entrada.LecturaAsync("validar", ["--base", BaseA, "--salida", SalidaA], MySql.Cadena, TextWriter.Null, errores, vacio);
        CodigoVolcar = await Entrada.LecturaAsync("volcar", ["--base", BaseA, "--salida", SalidaA], MySql.Cadena, TextWriter.Null, errores, vacio);
        Errores = errores.ToString();
        File.Delete(volumen);
    }

    public async Task DisposeAsync()
    {
        await MySql.DisposeAsync();
        foreach (var carpeta in new[] { SalidaA, SalidaB })
        {
            if (Directory.Exists(carpeta))
            {
                Directory.Delete(carpeta, true);
            }
        }
    }
}

[Collection("GeneradorDemo")]
public sealed class HistorialReducidoPruebas(HistorialReducido h) : IClassFixture<HistorialReducido>
{
    private static Dictionary<string, long> Conteos(string salida) =>
        JsonSerializer.Deserialize<Dictionary<string, long>>(File.ReadAllText(Path.Combine(salida, "conteos.json")))!;

    [Fact(Timeout = 600_000)]
    public async Task CP_DEMO_201_Historial_reducido_con_conteos_esperados_y_cero_violaciones()
    {
        Assert.True(h.Codigos.All(c => c == 0), $"códigos {string.Join(",", h.Codigos)}: {h.Errores}");
        var c = Conteos(h.SalidaA);
        Assert.Equal(2 * HistorialReducido.Dias, c["pos_turno"]);
        Assert.Equal(2 * HistorialReducido.Dias, c["pos_corte"]);
        Assert.Equal(HistorialReducido.Dias, c["pos_corte.arqueo"]);
        Assert.Equal(1, c["pos_corte.con_diferencia_autorizada"]);
        Assert.Equal(4, c["com_compra"]);
        Assert.True(c["com_compra.parcial"] >= 1, "la compra 4 queda con recepción parcial");
        Assert.Equal(3, c["inv_traspaso"]);
        Assert.Equal(1, c["inv_conteo"]);
        Assert.InRange(c["ven_devolucion"] + c["ven_cancelacion"], HistorialReducido.Dias - 2, HistorialReducido.Dias);
        Assert.InRange(c["ven_documento.a_credito"], HistorialReducido.Dias - 2, HistorialReducido.Dias);
        Assert.True(c["fin_abono"] >= 2 && c["fin_pago_proveedor"] >= 1 && c["com_documento_proveedor"] >= 2);
        Assert.True(c["crm_tarea"] >= HistorialReducido.Dias && c["crm_oportunidad"] >= 2 && c["crm_interaccion"] >= 3);
        Assert.True(c["inv_ajuste"] >= 2, "un ajuste, una merma y el del conteo");
        Assert.InRange(c["ven_documento"], 10 * HistorialReducido.Dias, Historia.VentasPorDia * HistorialReducido.Dias);
        Assert.Equal(0, c["fis_comprobante"]);
        Assert.Equal(0, c["tal_orden"]);
        Assert.Equal(0, h.CodigoValidar);
        var validacion = JsonElement.Parse(await File.ReadAllTextAsync(Path.Combine(h.SalidaA, "validacion.json")));
        Assert.Equal(0, validacion.GetProperty("violaciones").GetInt32());
        Assert.Equal("PASA", validacion.GetProperty("verificarDatos").GetString());
    }

    [Fact(Timeout = 600_000)]
    public async Task CP_DEMO_202_M6_Fechas_de_ventas_del_historial_y_ninguna_con_la_fecha_real()
    {
        Assert.Equal("2026-09-24", (await Texto("SELECT DATE_FORMAT(MIN(fecha_local), '%Y-%m-%d') FROM ven_documento")));
        Assert.Equal("2026-09-30", (await Texto("SELECT DATE_FORMAT(MAX(fecha_local), '%Y-%m-%d') FROM ven_documento")));
        foreach (var tabla in new[] { "ven_documento", "pos_pago", "pos_turno", "inv_movimiento" })
        {
            Assert.Equal(0, await h.MySql.EscalarAsync(h.BaseA, $"SELECT COUNT(*) FROM {tabla} WHERE creado_en >= '2026-10-02'"));
        }
    }

    [Fact(Timeout = 600_000)]
    public async Task CP_DEMO_203_Saldos_iguales_a_movimientos_ventas_con_detalle_y_pagos_iguales_al_total()
    {
        Assert.Equal(0, await h.MySql.EscalarAsync(h.BaseA,
            "SELECT COUNT(*) FROM inv_saldo s LEFT JOIN (SELECT concepto_id, almacen_id, SUM(sentido * cantidad) AS suma FROM inv_movimiento GROUP BY concepto_id, almacen_id) m " +
            "ON m.concepto_id = s.concepto_id AND m.almacen_id = s.almacen_id WHERE s.existencia <> COALESCE(m.suma, 0)"));
        Assert.Equal(0, await h.MySql.EscalarAsync(h.BaseA, "SELECT COUNT(*) FROM ven_documento d WHERE NOT EXISTS (SELECT 1 FROM ven_documento_linea l WHERE l.documento_id = d.id)"));
        Assert.Equal(0, await h.MySql.EscalarAsync(h.BaseA,
            "SELECT COUNT(*) FROM ven_documento d LEFT JOIN (SELECT pagado_id, SUM(importe - cambio) AS neto FROM pos_pago WHERE pagado_tipo = 'ven.documento' AND compensa_a_id IS NULL GROUP BY pagado_id) p " +
            "ON p.pagado_id = d.id WHERE d.a_credito = 0 AND d.estado = 'confirmado' AND COALESCE(p.neto, 0) <> d.total"));
    }

    [Fact(Timeout = 600_000)]
    public async Task CP_DEMO_204_Misma_semilla_y_fecha_dan_los_mismos_conteos_y_totales_por_dia_y_reanudar_no_duplica()
    {
        var a = Conteos(h.SalidaA);
        var b = Conteos(h.SalidaB);
        foreach (var clave in new[] { "ven_documento", "ven_documento_linea", "pos_pago", "pos_turno", "pos_corte", "cat_concepto", "ter_tercero" })
        {
            Assert.Equal(a[clave], b[clave]);
        }

        Assert.Equal(await ConteosDelHistorial.TotalesPorDiaAsync(h.MySql.CadenaDe(h.BaseA), default), await ConteosDelHistorial.TotalesPorDiaAsync(h.MySql.CadenaDe(h.BaseB), default));
        Assert.Equal(h.VentasAntesDeReanudar, a["ven_documento"]);
    }

    [Fact(Timeout = 600_000)]
    public async Task SPEC_DEMO_001_5_Los_escenarios_responden_lo_esperado_y_los_rechazos_no_dejan_documentos()
    {
        var escenarios = JsonElement.Parse(await File.ReadAllTextAsync(Path.Combine(h.SalidaA, "rechazos-esperados.json")));
        var nombres = escenarios.EnumerateArray().Select(x => x.GetProperty("escenario").GetString()).ToList();
        foreach (var esperado in new[] { "Producto agotado", "Producto inactivo", "Descuento", "Operación sin permiso", "Duplicado por idempotencia", "Usuario inactivo", "Dispositivo no autorizado" })
        {
            Assert.Contains(esperado, nombres);
        }

        Assert.All(escenarios.EnumerateArray(), x => Assert.True(x.GetProperty("cumple").GetBoolean(), x.ToString()));
    }

    [Fact(Timeout = 600_000)]
    public async Task CP_DEMO_206_Manifiesto_sin_secretos_y_sha256_del_volcado()
    {
        Assert.Equal(0, h.CodigoVolcar);
        var texto = await File.ReadAllTextAsync(Path.Combine(h.SalidaA, Volcador.ArchivoDeManifiesto));
        var manifiesto = JsonElement.Parse(texto);
        Assert.Equal(Volcador.Sha256DeArchivo(Path.Combine(h.SalidaA, Volcador.ArchivoDeVolcado)), manifiesto.GetProperty("sha256Volcado").GetString());
        Assert.Equal(64, manifiesto.GetProperty("huellaMigraciones").GetString()!.Length);
        Assert.Equal("2026-09-24", manifiesto.GetProperty("historial").GetProperty("desde").GetString());
        Assert.Equal(0, manifiesto.GetProperty("validacion").GetProperty("violaciones").GetInt32());
        Assert.NotEmpty(h.Secretos);
        Assert.All(h.Secretos, s => Assert.DoesNotContain(s, texto, StringComparison.Ordinal));
        Assert.DoesNotContain("password", texto, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("contrasena", texto, StringComparison.OrdinalIgnoreCase);
    }

    private async Task<string> Texto(string sql)
    {
        await using var conexion = new MySqlConnector.MySqlConnection(h.MySql.CadenaDe(h.BaseA));
        await conexion.OpenAsync();
        await using var comando = new MySqlConnector.MySqlCommand(sql, conexion);
        return (string)(await comando.ExecuteScalarAsync())!;
    }
}
