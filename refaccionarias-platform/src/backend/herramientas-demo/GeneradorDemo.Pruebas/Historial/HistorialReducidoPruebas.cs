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

    /// <summary>Día y venta tras la que se corta la primera corrida sobre A (m6): a media jornada, después del almacén con su ajuste autorizado y de la venta a crédito.</summary>
    public static readonly (int Dia, int Venta) Interrupcion = (3, 6);

    public bool InterrumpidaAMediaJornada { get; private set; }

    public long VentasAlInterrumpir { get; private set; }

    public long TurnosAbiertosAlInterrumpir { get; private set; }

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
        // m6: la primera corrida sobre A se corta a media jornada; la segunda la reanuda desde ese día y la tercera (días completos) no rehace ningún día, pero registra otra PC del generador y marca otro aviso como leído.
        var interrumpida = new Generador(new Opciones(BaseA, 7, Dias, Fin, volumen, SalidaA, false, null), MySql.Cadena, TextWriter.Null, errores) { InterrupcionDePrueba = Interrupcion };
        try
        {
            await interrumpida.EjecutarAsync(limite.Token);
        }
        catch (OperationCanceledException) when (!limite.IsCancellationRequested)
        {
            InterrumpidaAMediaJornada = true;
        }

        VentasAlInterrumpir = await MySql.EscalarAsync(BaseA, "SELECT COUNT(*) FROM ven_documento");
        TurnosAbiertosAlInterrumpir = await MySql.EscalarAsync(BaseA, "SELECT COUNT(*) FROM pos_turno WHERE estado = 'abierto'");
        var a = new Generador(new Opciones(BaseA, 7, Dias, Fin, volumen, SalidaA, false, null), MySql.Cadena, TextWriter.Null, errores);
        var b = new Generador(new Opciones(BaseB, 7, Dias, Fin, volumen, SalidaB, false, null), MySql.Cadena, TextWriter.Null, errores);
        var codigoA = await a.EjecutarAsync(limite.Token);
        var codigoB = await b.EjecutarAsync(limite.Token);
        VentasAntesDeReanudar = await MySql.EscalarAsync(BaseA, "SELECT COUNT(*) FROM ven_documento");
        var reanudada = new Generador(new Opciones(BaseA, 7, Dias, Fin, volumen, SalidaA, false, null), MySql.Cadena, TextWriter.Null, errores);
        var codigoReanudada = await reanudada.EjecutarAsync(limite.Token);
        Codigos = [codigoA, codigoB, codigoReanudada];
        Secretos = [.. interrumpida.SecretosDeLaCorrida?.Todos() ?? [], .. a.SecretosDeLaCorrida?.Todos() ?? [], .. b.SecretosDeLaCorrida?.Todos() ?? [], .. reanudada.SecretosDeLaCorrida?.Todos() ?? []];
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
        Assert.Equal(4 + 2, c["com_compra"]); // 4 directas y las de las 2 órdenes enviadas (días 0 y 4, IT-595)
        Assert.True(c["com_compra.parcial"] >= 1, "la compra 4 queda con recepción parcial");
        Assert.Equal(3, c["inv_traspaso"]);
        Assert.Equal(1, c["inv_conteo"]);
        Assert.InRange(c["ven_devolucion"] + c["ven_cancelacion"], HistorialReducido.Dias - 2, HistorialReducido.Dias);
        Assert.InRange(c["ven_documento.a_credito"], HistorialReducido.Dias - 2, HistorialReducido.Dias);
        Assert.True(c["fin_abono"] >= 2 && c["fin_pago_proveedor"] >= 1 && c["com_documento_proveedor"] >= 2);
        Assert.True(c["crm_tarea"] >= HistorialReducido.Dias && c["crm_oportunidad"] >= 2 && c["crm_interaccion"] >= 3);
        Assert.True(c["inv_ajuste"] >= 2, "un ajuste, una merma y el del conteo");
        // Las ventas del día y, desde §2 bis (DEC-269), los documentos de los cierres del taller (a lo más uno por día).
        Assert.InRange(c["ven_documento"], 10 * HistorialReducido.Dias, ((Historia.VentasPorDia + 1) * HistorialReducido.Dias) + 1); // + la cotización convertida (IT-595)
        Assert.Equal(0, c["fis_comprobante"]);
        Assert.Equal(HistorialReducido.Dias, c["tal_orden"]); // §2 bis (DEC-269): una orden de taller por día
        // IT-595: una cotización de mostrador por día (días 0 a 6: convertida la 2, perdida la 3, vencida la 0 y vigentes las demás).
        Assert.Equal(HistorialReducido.Dias, c["ven_cotizacion"]);
        Assert.Equal(1, c["ven_cotizacion.convertida"]);
        Assert.Equal(1, c["ven_cotizacion.perdida"]);
        Assert.Equal(1, c["ven_cotizacion.vencida"]);
        Assert.Equal(4, c["ven_cotizacion.abierta"]);
        Assert.Equal(3, c["com_requisicion"]); // las de las 2 órdenes y la rechazada del día 3
        Assert.Equal(1, c["com_requisicion.rechazada"]);
        Assert.Equal(4, c["com_cotizacion_proveedor"]);
        Assert.Equal(2, c["com_orden.enviada"]);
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
        // Fecha real = posterior al fin del historial. Cada tabla debe tener filas: así el «cero» no pasa por estar vacía.
        // Sentencias completas, sin armar el nombre: la regla de BR-INV-001 (Arquitectura) lee los textos del código.
        foreach (var (filas, conFechaReal) in new[]
        {
            ("SELECT COUNT(*) FROM ven_documento", "SELECT COUNT(*) FROM ven_documento WHERE creado_en >= '2026-10-02'"),
            ("SELECT COUNT(*) FROM pos_pago", "SELECT COUNT(*) FROM pos_pago WHERE creado_en >= '2026-10-02'"),
            ("SELECT COUNT(*) FROM pos_turno", "SELECT COUNT(*) FROM pos_turno WHERE creado_en >= '2026-10-02'"),
            ("SELECT COUNT(*) FROM inv_movimiento", "SELECT COUNT(*) FROM inv_movimiento WHERE creado_en >= '2026-10-02'"),
            ("SELECT COUNT(*) FROM inv_ajuste", "SELECT COUNT(*) FROM inv_ajuste WHERE creado_en >= '2026-10-02'"),
            ("SELECT COUNT(*) FROM com_compra", "SELECT COUNT(*) FROM com_compra WHERE creado_en >= '2026-10-02'"),
            ("SELECT COUNT(*) FROM com_recepcion", "SELECT COUNT(*) FROM com_recepcion WHERE creado_en >= '2026-10-02'"),
            ("SELECT COUNT(*) FROM com_devolucion", "SELECT COUNT(*) FROM com_devolucion WHERE creado_en >= '2026-10-02'"),
            ("SELECT COUNT(*) FROM ven_devolucion", "SELECT COUNT(*) FROM ven_devolucion WHERE creado_en >= '2026-10-02'"),
            ("SELECT COUNT(*) FROM ven_cancelacion", "SELECT COUNT(*) FROM ven_cancelacion WHERE creado_en >= '2026-10-02'"),
            ("SELECT COUNT(*) FROM ven_cotizacion", "SELECT COUNT(*) FROM ven_cotizacion WHERE creado_en >= '2026-10-02'"),
            ("SELECT COUNT(*) FROM tal_orden", "SELECT COUNT(*) FROM tal_orden WHERE creado_en >= '2026-10-02'"),
            ("SELECT COUNT(*) FROM crm_tarea", "SELECT COUNT(*) FROM crm_tarea WHERE creado_en >= '2026-10-02'"),
            ("SELECT COUNT(*) FROM crm_interaccion", "SELECT COUNT(*) FROM crm_interaccion WHERE creado_en >= '2026-10-02'"),
            ("SELECT COUNT(*) FROM crm_oportunidad", "SELECT COUNT(*) FROM crm_oportunidad WHERE creado_en >= '2026-10-02'"),
        })
        {
            Assert.True(await h.MySql.EscalarAsync(h.BaseA, filas) > 0, $"sin filas: {filas}");
            Assert.Equal((conFechaReal, 0L), (conFechaReal, await h.MySql.EscalarAsync(h.BaseA, conFechaReal)));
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
        // AC-DEMO-11 (IT-1423): conteos.json completo, las mismas claves y los mismos valores. B corre de una vez; A corre tres veces (cortada a media jornada,
        // reanudada y repetida sobre la base ya completa). Solo se excluyen las claves que dependen del número de corridas; más de 5 no se admiten.
        string[] excluidas =
        [
            // Cada corrida registra su propia PC del generador, porque la llave de la anterior ya no existe (PreparacionDeSesion): A tiene dos más que B.
            "syn_dispositivo",
            // Cada corrida que llega al final lee otro aviso del vendedor (OperacionesDePantallas.AvisosAsync): A llega dos veces y B una (hallazgo, IT-1423).
            "core_aviso_lectura",
        ];
        Assert.Equal(a.Keys.Order(StringComparer.Ordinal), b.Keys.Order(StringComparer.Ordinal));
        var distintas = a.Keys.Except(excluidas).Where(k => a[k] != b[k]).Order(StringComparer.Ordinal).Select(k => $"{k}: A={a[k]} B={b[k]}").ToList();
        Assert.True(distintas.Count == 0, "conteos.json distinto: " + string.Join("; ", distintas));
        // Las excluidas quedan acotadas a lo que explica su motivo.
        Assert.Equal(2, a["syn_dispositivo"] - b["syn_dispositivo"]);
        Assert.Equal(1, a["core_aviso_lectura"] - b["core_aviso_lectura"]);

        Assert.Equal(await ConteosDelHistorial.TotalesPorDiaAsync(h.MySql.CadenaDe(h.BaseA), default), await ConteosDelHistorial.TotalesPorDiaAsync(h.MySql.CadenaDe(h.BaseB), default));
        Assert.Equal(h.VentasAntesDeReanudar, a["ven_documento"]);
    }

    [Fact(Timeout = 600_000)]
    public async Task CP_DEMO_204_M6_Reanudar_a_media_jornada_termina_igual_que_una_corrida_sin_cortes()
    {
        await Task.CompletedTask;
        Assert.True(h.InterrumpidaAMediaJornada, h.Errores);
        var (dia, venta) = HistorialReducido.Interrupcion;
        Assert.InRange(h.VentasAlInterrumpir, (dia * 10) + venta, (dia * Historia.VentasPorDia) + venta + 1);
        Assert.Equal(2, h.TurnosAbiertosAlInterrumpir);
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
    public async Task SPEC_DEMO_001_5_Escenarios_del_historial_por_separado()
    {
        // Varios métodos de pago: efectivo y tarjeta en la misma venta, y lo pagado (sin el cambio) es el total.
        Assert.True(
            await h.MySql.EscalarAsync(h.BaseA,
                "SELECT COUNT(*) FROM ven_documento d JOIN (SELECT pagado_id, SUM(importe - cambio) AS neto FROM pos_pago WHERE pagado_tipo = 'ven.documento' AND compensa_a_id IS NULL " +
                "GROUP BY pagado_id HAVING SUM(forma_pago_id = 'efectivo') > 0 AND SUM(forma_pago_id = 'tarjeta') > 0) p ON p.pagado_id = d.id WHERE d.estado = 'confirmado' AND p.neto = d.total") > 0,
            "sin venta con efectivo y tarjeta cuyo neto iguale el total");

        // Operación sin permiso: lo que respondió el servidor. La bitácora no se comprueba: el rechazo por permiso no deja fila (hallazgo, IT-1422).
        var escenarios = JsonElement.Parse(await File.ReadAllTextAsync(Path.Combine(h.SalidaA, "rechazos-esperados.json")));
        var sinPermiso = Assert.Single(escenarios.EnumerateArray(), x => x.GetProperty("escenario").GetString() == "Operación sin permiso");
        Assert.Equal(403, sinPermiso.GetProperty("estadoObtenido").GetInt32());
        Assert.Equal("core.permiso.denegado", sinPermiso.GetProperty("codigoObtenido").GetString());

        // Devolución parcial y total: cada devolución contra las líneas de su venta.
        Assert.True(
            await h.MySql.EscalarAsync(h.BaseA,
                "SELECT COUNT(*) FROM ven_devolucion v WHERE EXISTS (SELECT 1 FROM ven_documento_linea l LEFT JOIN ven_devolucion_linea x ON x.devolucion_id = v.id AND x.linea_id = l.id " +
                "WHERE l.documento_id = v.documento_id AND l.cantidad <> COALESCE(x.cantidad, 0))") > 0,
            "sin devolución parcial");
        Assert.True(
            await h.MySql.EscalarAsync(h.BaseA,
                "SELECT COUNT(*) FROM ven_devolucion v WHERE NOT EXISTS (SELECT 1 FROM ven_documento_linea l LEFT JOIN ven_devolucion_linea x ON x.devolucion_id = v.id AND x.linea_id = l.id " +
                "WHERE l.documento_id = v.documento_id AND l.cantidad <> COALESCE(x.cantidad, 0))") > 0,
            "sin devolución total");

        // Operación cancelada: aparte de las devoluciones, con la venta en estado cancelado.
        Assert.True(
            await h.MySql.EscalarAsync(h.BaseA, "SELECT COUNT(*) FROM ven_cancelacion c JOIN ven_documento d ON d.id = c.documento_id WHERE d.estado = 'cancelado'") > 0,
            "sin venta cancelada");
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

        // m6: tampoco en el volcado (las contraseñas solo quedan como resumen; los códigos de activación, como SHA-256).
        await using (var archivo = File.OpenRead(Path.Combine(h.SalidaA, Volcador.ArchivoDeVolcado)))
        await using (var gz = new System.IO.Compression.GZipStream(archivo, System.IO.Compression.CompressionMode.Decompress))
        using (var lector = new StreamReader(gz))
        {
            var volcado = await lector.ReadToEndAsync();
            Assert.Contains("INSERT INTO `ven_documento`", volcado, StringComparison.Ordinal);
            Assert.Contains("INSERT INTO `fis_catalogo_valor` ", volcado, StringComparison.Ordinal);
            Assert.Contains("INSERT INTO `syn_codigo_activacion` ", volcado, StringComparison.Ordinal);
            Assert.Empty(BusquedaDeSecretos.Fugas(volcado, h.Secretos));
        }

        // m6: la huella de migraciones del manifiesto es la que da huella.sh del instalador sobre la misma carpeta.
        if (OperatingSystem.IsLinux())
        {
            var raiz = Raiz();
            var inicio = new System.Diagnostics.ProcessStartInfo("bash") { RedirectStandardOutput = true, UseShellExecute = false };
            inicio.ArgumentList.Add(Path.Combine(raiz, "instalador", "comun", "huella.sh"));
            inicio.ArgumentList.Add(Path.Combine(raiz, "database", "migrations"));
            using var proceso = System.Diagnostics.Process.Start(inicio)!;
            var huella = (await proceso.StandardOutput.ReadToEndAsync()).Trim();
            await proceso.WaitForExitAsync();
            Assert.Equal(0, proceso.ExitCode);
            Assert.Equal(huella, manifiesto.GetProperty("huellaMigraciones").GetString());
        }
    }

    // M2 de SPEC-DEMO-001 §10 (IT-1425): marcas propias de una llave privada. El PEM, de cualquier tipo, lleva «PRIVATE KEY»; el PKCS#8 en Base64 de un par
    // P-256, como el de las PC del generador, empieza siempre igual.
    private const string MarcaDePem = "PRIVATE KEY";
    private const string InicioDePkcs8DeP256 = "MIGHAgEAMBMGByqGSM49AgEGCCqGSM49AwEHBG0wawIBAQQg";

    [Fact(Timeout = 600_000)]
    public async Task CP_DEMO_206_M2_Ninguna_llave_privada_en_el_registro_el_manifiesto_ni_el_volcado()
    {
        // Control: las dos marcas reconocen una llave como las de las PC del generador; sin esto, el «no aparece» de abajo no diría nada.
        using (var clave = PcEnMemoria.NuevaClave())
        {
            Assert.True(clave.ExportPkcs8PrivateKeyPem().Contains(MarcaDePem, StringComparison.Ordinal), "la marca de PEM no reconoce la llave");
            Assert.True(Convert.ToBase64String(clave.ExportPkcs8PrivateKey()).StartsWith(InicioDePkcs8DeP256, StringComparison.Ordinal), "el inicio de PKCS#8 no reconoce la llave");
        }

        Assert.Equal(0, h.CodigoVolcar);
        // Cada corrida reescribe generacion.log: el de A es el de la repetición sobre la base ya completa y el de B, el de una corrida entera. Se miran los dos.
        foreach (var (donde, salida) in new[] { ("generacion.log de A", h.SalidaA), ("generacion.log de B", h.SalidaB) })
        {
            var registro = await File.ReadAllTextAsync(Path.Combine(salida, "generacion.log"));
            Assert.Contains("\"paso\":\"pc.generador\"", registro, StringComparison.Ordinal); // la corrida activó una PC: hubo llave
            SinLlavePrivada(donde, registro);
        }

        SinLlavePrivada("manifiesto", await File.ReadAllTextAsync(Path.Combine(h.SalidaA, Volcador.ArchivoDeManifiesto)));

        await using var archivo = File.OpenRead(Path.Combine(h.SalidaA, Volcador.ArchivoDeVolcado));
        await using var gz = new System.IO.Compression.GZipStream(archivo, System.IO.Compression.CompressionMode.Decompress);
        using var lector = new StreamReader(gz);
        var volcado = await lector.ReadToEndAsync();
        Assert.Contains("INSERT INTO `syn_dispositivo` ", volcado, StringComparison.Ordinal); // el volcado trae las PC
        SinLlavePrivada("volcado", volcado);
    }

    /// <summary>Con <c>Assert.False</c> y no con <c>DoesNotContain</c>: la falla no debe repetir la llave en la salida de la CI.</summary>
    private static void SinLlavePrivada(string donde, string texto)
    {
        Assert.False(texto.Contains(MarcaDePem, StringComparison.Ordinal), donde + ": lleva el PEM de una llave privada");
        Assert.False(texto.Contains(InicioDePkcs8DeP256, StringComparison.Ordinal), donde + ": lleva una llave privada PKCS#8 en Base64");
    }

    /// <summary>La carpeta <c>refaccionarias-platform</c> (la que tiene <c>database/migrations</c> e <c>instalador</c>).</summary>
    private static string Raiz()
    {
        for (var d = new DirectoryInfo(AppContext.BaseDirectory); d is not null; d = d.Parent)
        {
            if (Directory.Exists(Path.Combine(d.FullName, "database", "migrations")) && Directory.Exists(Path.Combine(d.FullName, "instalador")))
            {
                return d.FullName;
            }
        }

        throw new DirectoryNotFoundException("refaccionarias-platform");
    }

    private async Task<string> Texto(string sql)
    {
        await using var conexion = new MySqlConnector.MySqlConnection(h.MySql.CadenaDe(h.BaseA));
        await conexion.OpenAsync();
        await using var comando = new MySqlConnector.MySqlCommand(sql, conexion);
        return (string)(await comando.ExecuteScalarAsync())!;
    }
}
