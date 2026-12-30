using System.Globalization;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using Plataforma.Anfitrion.Sucursal.Comandos;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Sincronizacion.Central;
using Plataforma.Sincronizacion.Aplicacion;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Sincronizacion;

/// <summary>
/// IT-836 (B5a): el comando <c>conciliar-base</c> calcula los totales de SPEC-SYN-002 §8.10 sobre otra base, solo lectura, con la misma lógica que
/// <see cref="ConciliarDelDia"/>, y señala lo que difiere. Datos ficticios; el punto de entrada es el real (<see cref="ComandosDelServidor.EjecutarAsync"/>).
/// </summary>
public sealed class ConciliarBasePruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Dia = "2026-11-29";

    private static Action<WebApplicationBuilder> Entorno(string cadenaDeProduccion) => constructor =>
    {
        constructor.Environment.EnvironmentName = "Production";
        constructor.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Plataforma:BaseDatos:CadenaConexion"] = cadenaDeProduccion,
            ["Plataforma:Migraciones:Ruta"] = RutaDeMigracionesDelProducto,
            ["Plataforma:Migraciones:EjecutarAlArrancar"] = "false",
        });
    };

    private static Task<(int Salida, string Texto, string Errores)> CorrerAsync(string cadenaDeProduccion, params string[] args) =>
        CorrerAsync(Entorno(cadenaDeProduccion), args);

    private static async Task<(int Salida, string Texto, string Errores)> CorrerAsync(Action<WebApplicationBuilder> entorno, string[] args)
    {
        var salida = new StringWriter();
        var errores = new StringWriter();
        var codigo = await ComandosDelServidor.EjecutarAsync(args, salida, errores, entorno);
        return (codigo, salida.ToString(), errores.ToString());
    }

    /// <summary>El entorno más un módulo que solo existe en la prueba y que, al pedirle los totales, hace <paramref name="alTotalizar"/>.</summary>
    private static Action<WebApplicationBuilder> ConModuloDePrueba(string cadenaDeProduccion, Func<IServiceProvider, CancellationToken, Task> alTotalizar) => constructor =>
    {
        Entorno(cadenaDeProduccion)(constructor);
        _ = constructor.Services.AddScoped<IExportadorDeLineaBase>(p => new ModuloDePrueba(ct => alTotalizar(p, ct)));
    };

    private sealed class ModuloDePrueba(Func<CancellationToken, Task> alTotalizar) : IExportadorDeLineaBase
    {
        public string Modulo => "zz_prueba";

        public IAsyncEnumerable<BloqueDeLineaBase> ExportarAsync(Guid empresaId, Guid sucursalId, CancellationToken cancelacion) => throw new NotSupportedException();

        public Task CargarAsync(BloqueDeLineaBase bloque, ContextoDeCarga contexto, CancellationToken cancelacion) => throw new NotSupportedException();

        public async Task<TotalesDeModulo> TotalesAsync(Guid sucursalId, DateOnly desde, DateOnly hasta, CancellationToken cancelacion)
        {
            await alTotalizar(cancelacion);
            return new TotalesDeModulo(Modulo, new Dictionary<string, decimal>());
        }
    }

    private static string[] Comando(string cadenaAlterna, params string[] mas) =>
        ["conciliar-base", "--cadena-conexion", cadenaAlterna, "--sucursal", "S1", .. mas];

    private static async Task InsertarVentasAsync(EscenarioDeSesion e, decimal devolucion, decimal cancelacion, decimal venta = 100m)
    {
        var f = EscenarioDeSesion.EmpresaId;
        var s = EscenarioDeSesion.SucursalId;
        string Id() => Guid.NewGuid().ToString();
        await e.EjecutarAsync(
            "SET foreign_key_checks = 0; "
            + $"INSERT INTO ven_documento (id, empresa_id, sucursal_id, folio_serie, folio_numero, folio, cliente_id, cliente_nombre, vendedor_id, moneda, precios_con_impuesto, subtotal, descuento_total, impuestos, total, saldo_por_pagar, fecha_local, huella, creado_en) VALUES (UUID_TO_BIN('{Id()}'), UUID_TO_BIN('{f}'), UUID_TO_BIN('{s}'), 'PRB-', 999, 'PRB-0999', UUID_TO_BIN('{Id()}'), 'Cliente ficticio', UUID_TO_BIN('{Id()}'), 'MXN', 1, {venta.ToString(CultureInfo.InvariantCulture)}, 0, 0, {venta.ToString(CultureInfo.InvariantCulture)}, 0, '{Dia}', REPEAT('0', 64), '{Dia} 11:00:00'); "
            + $"INSERT INTO ven_devolucion (id, empresa_id, sucursal_id, documento_id, folio_serie, folio_numero, folio, resolucion, motivo_id, importe, importe_caja, creado_en) VALUES (UUID_TO_BIN('{Id()}'), UUID_TO_BIN('{f}'), UUID_TO_BIN('{s}'), UUID_TO_BIN('{Id()}'), 'PDV-', 1, 'PDV-0001', 'saldoFavor', UUID_TO_BIN('{Id()}'), {devolucion.ToString(CultureInfo.InvariantCulture)}, {devolucion.ToString(CultureInfo.InvariantCulture)}, '{Dia} 12:00:00'); "
            + $"INSERT INTO ven_cancelacion (id, empresa_id, sucursal_id, documento_id, motivo_id, importe, creado_en) VALUES (UUID_TO_BIN('{Id()}'), UUID_TO_BIN('{f}'), UUID_TO_BIN('{s}'), UUID_TO_BIN('{Id()}'), UUID_TO_BIN('{Id()}'), {cancelacion.ToString(CultureInfo.InvariantCulture)}, '{Dia} 13:00:00'); "
            + MovimientoDeInventario(3m) + MovimientoDeInventario(5m)
            + "SET foreign_key_checks = 1");
    }

    private static string MovimientoDeInventario(decimal cantidad, string tipo = "entrada_compra", int sentido = 1, string dia = Dia) =>
        "INSERT INTO inv_movimiento (id, empresa_id, sucursal_id, concepto_id, almacen_id, tipo, sentido, cantidad, costo_unitario, origen_tipo, origen_id, origen_linea_id, existencia_resultante, costo_promedio_resultante, creado_en) VALUES "
        + $"(UUID_TO_BIN(UUID()), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), UUID_TO_BIN('{EscenarioDeSesion.SucursalId}'), UUID_TO_BIN(UUID()), UUID_TO_BIN(UUID()), '{tipo}', {sentido}, {cantidad.ToString(CultureInfo.InvariantCulture)}, 2, 'prueba', UUID_TO_BIN(UUID()), UUID_TO_BIN(UUID()), {cantidad.ToString(CultureInfo.InvariantCulture)}, 2, '{dia} 14:00:00'); ";

    /// <summary>Un almacén, 3 y 5 de entrada en el día, una venta de 2 al día siguiente y el saldo que queda (6 si está sano; nulo, sin fila de saldo).</summary>
    private static async Task InsertarInventarioAsync(EscenarioDeSesion e, decimal? saldo, string tipoDeLaSegundaEntrada = "entrada_compra")
    {
        var f = EscenarioDeSesion.EmpresaId;
        var s = EscenarioDeSesion.SucursalId;
        await e.EjecutarAsync(
            "SET foreign_key_checks = 0; "
            + $"INSERT INTO inv_almacen (id, empresa_id, sucursal_id, clave, nombre, creado_en) VALUES (UUID_TO_BIN(UUID()), UUID_TO_BIN('{f}'), UUID_TO_BIN('{s}'), 'A1', 'Almacen ficticio', '{Dia} 10:00:00'); "
            + MovimientoDeInventario(3m) + MovimientoDeInventario(5m, tipoDeLaSegundaEntrada) + MovimientoDeInventario(2m, "salida_venta", -1, "2026-11-30")
            + (saldo is { } x
                ? $"INSERT INTO inv_saldo (id, empresa_id, sucursal_id, concepto_id, almacen_id, existencia, actualizado_en) VALUES (UUID_TO_BIN(UUID()), UUID_TO_BIN('{f}'), UUID_TO_BIN('{s}'), UUID_TO_BIN(UUID()), UUID_TO_BIN(UUID()), {x.ToString(CultureInfo.InvariantCulture)}, '{Dia} 14:00:00'); "
                : string.Empty)
            + "SET foreign_key_checks = 1");
    }

    /// <summary>La suma de verificación del contenido de cada tabla: cambia con un alta, una baja y también con una modificación.</summary>
    private static async Task<Dictionary<string, long>> HuellasAsync(string cadena)
    {
        await using var conexion = new MySqlConnection(cadena);
        await conexion.OpenAsync();
        var tablas = new List<string>();
        await using (var lista = new MySqlCommand("SELECT table_name FROM information_schema.tables WHERE table_schema = DATABASE() AND table_type = 'BASE TABLE' ORDER BY table_name", conexion))
        await using (var lector = await lista.ExecuteReaderAsync())
        {
            while (await lector.ReadAsync())
            {
                tablas.Add(lector.GetString(0));
            }
        }

        var huellas = new Dictionary<string, long>();
        foreach (var tabla in tablas)
        {
            await using var suma = new MySqlCommand($"CHECKSUM TABLE `{tabla}`", conexion);
            await using var lector = await suma.ExecuteReaderAsync();
            Assert.True(await lector.ReadAsync());
            huellas[tabla] = Convert.ToInt64(lector.GetValue(1), CultureInfo.InvariantCulture);
        }

        return huellas;
    }

    private static IEnumerable<string> Lineas(string modulo, JsonElement totales) =>
        totales.EnumerateObject().Select(t => $"{modulo}/{t.Name}={t.Value.GetDecimal().ToString("0.######", CultureInfo.InvariantCulture)}");

    /// <summary>Lo que <see cref="ConciliarDelDia"/> calculó y guardó del día, una línea por módulo y total.</summary>
    private static async Task<List<string>> TotalesGuardadosAsync(string cadena)
    {
        await using var conexion = new MySqlConnection(cadena);
        await conexion.OpenAsync();
        await using var consulta = new MySqlCommand($"SELECT modulo, totales_sucursal FROM syn_conciliacion WHERE dia = '{Dia}'", conexion);
        await using var lector = await consulta.ExecuteReaderAsync();
        var lineas = new List<string>();
        while (await lector.ReadAsync())
        {
            using var totales = JsonDocument.Parse(lector.GetString(1));
            lineas.AddRange(Lineas(lector.GetString(0), totales.RootElement));
        }

        lineas.Sort(StringComparer.Ordinal);
        return lineas;
    }

    private static JsonElement Modulo(JsonDocument json, string dia, string modulo) =>
        json.RootElement.GetProperty("dias").EnumerateArray().Single(d => d.GetProperty("dia").GetString() == dia)
            .GetProperty("modulos").EnumerateArray().Single(m => m.GetProperty("modulo").GetString() == modulo).GetProperty("totales");

    [Fact(Timeout = 300_000)]
    public async Task AC_IT836_1_sobre_la_misma_base_conciliar_base_da_los_mismos_totales_que_ConciliarDelDia_y_no_escribe_nada()
    {
        await using var e = await SucursalEnlazada.CrearAsync(
            MySql, RutaDeMigracionesDelProducto, serviciosCentral: ModuloDeVentasDePrueba.Servicios(new()), serviciosSucursal: ModuloDeVentasDePrueba.Servicios(new()));
        _ = await e.Central.EjecutarSqlAsync(ModuloDeVentasDePrueba.TablaDeVentas);
        await e.Sucursal.EjecutarAsync(ModuloDeVentasDePrueba.TablaDeVentas);
        _ = await e.EnAlcanceAsync(async s =>
        {
            await LineaBasePruebas.VenderAsync(s, 1);
            return 0;
        });
        Assert.Equal(VueltaDelEnlace.Enviada, await e.VueltaAsync());
        _ = await e.Central.AplicarAsync(EscenarioDeSesion.SucursalId);
        var conciliada = await e.EnAlcanceAsync(p => p.GetRequiredService<ConciliarDelDia>().EjecutarAsync(new DateOnly(2026, 11, 29), CancellationToken.None));
        Assert.Equal(VueltaDeConciliacion.Cuadra, conciliada.Vuelta);
        await InsertarVentasAsync(e.Sucursal, 10.5m, 4m);
        // ConciliarDelDia sobre los datos ya cambiados (el central no los tiene): lo que guarda la sucursal es la referencia de todos los módulos.
        var conDatos = await e.EnAlcanceAsync(p => p.GetRequiredService<ConciliarDelDia>().EjecutarAsync(new DateOnly(2026, 11, 29), CancellationToken.None));
        Assert.Equal(VueltaDeConciliacion.Alerta, conDatos.Vuelta);
        // El módulo «pruebad» solo existe en el anfitrión de la prueba, no en el del comando.
        var deConciliarDelDia = (await TotalesGuardadosAsync(e.Sucursal.Cadena))
            .Where(l => !l.StartsWith(ModuloDeVentasDePrueba.Modulo + "/", StringComparison.Ordinal)).ToList();
        var antes = await HuellasAsync(e.Sucursal.Cadena);

        var (salida, texto, errores) = await CorrerAsync("Server=127.0.0.1;Port=1;Database=nunca;User=nadie;Password=nada;Connection Timeout=2", Comando(e.Sucursal.Cadena, "--desde", Dia, "--hasta", Dia));

        Assert.True(salida == 0, errores + texto);
        using var json = JsonDocument.Parse(texto);
        var deConciliarBase = json.RootElement.GetProperty("dias").EnumerateArray().Single().GetProperty("modulos").EnumerateArray()
            .SelectMany(m => Lineas(m.GetProperty("modulo").GetString()!, m.GetProperty("totales")))
            .Order(StringComparer.Ordinal).ToList();
        Assert.Equal(deConciliarDelDia, deConciliarBase);
        var core = Modulo(json, Dia, "core");
        Assert.Contains(core.EnumerateObject(), p => p.Value.GetDecimal() != 0m);
        var ventas = Modulo(json, Dia, "ven");
        Assert.Equal(1m, ventas.GetProperty("devoluciones").GetDecimal());
        Assert.Equal(10.5m, ventas.GetProperty("importeDevoluciones").GetDecimal());
        Assert.Equal(1m, ventas.GetProperty("cancelaciones").GetDecimal());
        var inventario = Modulo(json, Dia, "inv");
        Assert.Equal(2m, inventario.GetProperty("movimientos").GetDecimal());
        Assert.Equal(8m, inventario.GetProperty("existenciaAlCierre").GetDecimal());
        Assert.Equal("sin_comparacion", json.RootElement.GetProperty("resultado").GetString());
        Assert.Equal(antes, await HuellasAsync(e.Sucursal.Cadena));
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_IT836_2_sobre_una_copia_alterada_los_totales_difieren_y_el_comando_lo_senala()
    {
        using var produccion = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var copia = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var igual = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        await InsertarVentasAsync(produccion, 10.5m, 4m);
        await InsertarVentasAsync(igual, 10.5m, 4m);
        await InsertarVentasAsync(copia, 10.5m, 4m, venta: 120m);
        var archivo = Path.Combine(Path.GetTempPath(), "it836-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            var deProduccion = await CorrerAsync(produccion.Cadena, Comando(produccion.Cadena, "--desde", Dia, "--hasta", Dia));
            Assert.True(deProduccion.Salida == 0, deProduccion.Errores + deProduccion.Texto);
            await File.WriteAllTextAsync(archivo, deProduccion.Texto);

            var conIgual = await CorrerAsync(igual.Cadena, Comando(igual.Cadena, "--desde", Dia, "--hasta", Dia, "--contra", archivo));
            var conCopia = await CorrerAsync(copia.Cadena, Comando(copia.Cadena, "--desde", Dia, "--hasta", Dia, "--contra", archivo));

            Assert.True(conIgual.Salida == 0, conIgual.Errores + conIgual.Texto);
            Assert.Equal("cuadra", JsonDocument.Parse(conIgual.Texto).RootElement.GetProperty("resultado").GetString());
            Assert.Equal(ComandosDelServidor.Rechazado, conCopia.Salida);
            using var json = JsonDocument.Parse(conCopia.Texto);
            Assert.Equal("difiere", json.RootElement.GetProperty("resultado").GetString());
            var diferencias = json.RootElement.GetProperty("diferencias").EnumerateArray().ToList();
            Assert.Contains(diferencias, d => d.GetProperty("modulo").GetString() == "ven" && d.GetProperty("clave").GetString() == "importeVentas"
                && d.GetProperty("esperado").GetDecimal() == 100m && d.GetProperty("obtenido").GetDecimal() == 120m);
            Assert.DoesNotContain(diferencias, d => d.GetProperty("clave").GetString() is "importeCancelaciones" or "importeDevoluciones");

            foreach (var (propio, ajeno) in new[] { ("\"sucursal\":\"S1\"", "\"sucursal\":\"S2\""), ("\"formato\":1", "\"formato\":2") })
            {
                Assert.Contains(propio, deProduccion.Texto, StringComparison.Ordinal);
                await File.WriteAllTextAsync(archivo, deProduccion.Texto.Replace(propio, ajeno, StringComparison.Ordinal));

                var deOtro = await CorrerAsync(igual.Cadena, Comando(igual.Cadena, "--desde", Dia, "--hasta", Dia, "--contra", archivo));

                Assert.Equal(ComandosDelServidor.UsoIncorrecto, deOtro.Salida);
                Assert.Contains("otra sucursal o de otro formato", deOtro.Errores, StringComparison.Ordinal);
                Assert.Empty(deOtro.Texto);
            }
        }
        finally
        {
            File.Delete(archivo);
        }
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_IT836_6_el_saldo_del_dia_no_cuenta_lo_posterior_y_delata_un_inv_saldo_danado_o_vacio_y_un_tipo_de_movimiento_cambiado()
    {
        using var produccion = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var igual = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var danado = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var vacio = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var otroTipo = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        await InsertarInventarioAsync(produccion, 6m);
        await InsertarInventarioAsync(igual, 6m);
        await InsertarInventarioAsync(danado, 7m);
        await InsertarInventarioAsync(vacio, null);
        await InsertarInventarioAsync(otroTipo, 6m, "entrada_ajuste");
        var archivo = Path.Combine(Path.GetTempPath(), "it836-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            var deProduccion = await CorrerAsync(produccion.Cadena, Comando(produccion.Cadena, "--desde", Dia, "--hasta", Dia));
            Assert.True(deProduccion.Salida == 0, deProduccion.Errores + deProduccion.Texto);
            await File.WriteAllTextAsync(archivo, deProduccion.Texto);
            using var json = JsonDocument.Parse(deProduccion.Texto);
            var inventario = Modulo(json, Dia, "inv");
            Assert.Equal(8m, inventario.GetProperty("existenciaAlCierre").GetDecimal());
            // El saldo actual es 6 (hubo una venta después): el del día es 8.
            Assert.Equal(8m, inventario.GetProperty("saldoExistencia").GetDecimal());
            Assert.Equal(2m, inventario.GetProperty("movimientos.entrada_compra").GetDecimal());
            Assert.Equal(8m, inventario.GetProperty("cantidad.entrada_compra").GetDecimal());
            Assert.False(inventario.TryGetProperty("movimientos.salida_venta", out _));

            async Task<List<string>> DifiereEnAsync(EscenarioDeSesion otra)
            {
                var r = await CorrerAsync(otra.Cadena, Comando(otra.Cadena, "--desde", Dia, "--hasta", Dia, "--contra", archivo));
                using var comparado = JsonDocument.Parse(r.Texto);
                var claves = comparado.RootElement.GetProperty("diferencias").EnumerateArray()
                    .Select(d => d.GetProperty("modulo").GetString() + "/" + d.GetProperty("clave").GetString()).Order(StringComparer.Ordinal).ToList();
                Assert.Equal(claves.Count == 0 ? ComandosDelServidor.Correcto : ComandosDelServidor.Rechazado, r.Salida);
                return claves;
            }

            Assert.Empty(await DifiereEnAsync(igual));
            Assert.Equal(["inv/saldoExistencia"], await DifiereEnAsync(danado));
            Assert.Equal(["inv/saldoExistencia"], await DifiereEnAsync(vacio));
            Assert.Equal(
                ["inv/cantidad.entrada_ajuste", "inv/cantidad.entrada_compra", "inv/movimientos.entrada_ajuste", "inv/movimientos.entrada_compra"],
                await DifiereEnAsync(otroTipo));
        }
        finally
        {
            File.Delete(archivo);
        }
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_IT836_3_el_dia_cerrado_es_el_de_la_zona_de_la_sucursal_no_el_de_UTC_y_un_dia_no_cerrado_se_rechaza()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        // Una zona cuyo día local siempre difiere del de UTC a la hora en que corre la prueba: +14 desde las 10:00 UTC, −11 antes de las 11:00.
        var ahora = DateTimeOffset.UtcNow;
        var zona = ahora.Hour >= 10 ? "Pacific/Kiritimati" : "Pacific/Pago_Pago";
        await e.EjecutarAsync($"UPDATE core_empresa SET zona_horaria = '{zona}'");
        var hoyLocal = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(ahora, ZonasHorarias.Buscar(zona)!).DateTime);
        Assert.NotEqual(DateOnly.FromDateTime(ahora.UtcDateTime), hoyLocal);

        var porOmision = await CorrerAsync(e.Cadena, Comando(e.Cadena));
        var noCerrado = await CorrerAsync(e.Cadena, Comando(e.Cadena, "--desde", hoyLocal.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), "--hasta", hoyLocal.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)));

        Assert.True(porOmision.Salida == 0, porOmision.Errores + porOmision.Texto);
        using var json = JsonDocument.Parse(porOmision.Texto);
        Assert.Equal(hoyLocal.AddDays(-1).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), json.RootElement.GetProperty("hasta").GetString());
        Assert.Equal(hoyLocal.AddDays(-7).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), json.RootElement.GetProperty("desde").GetString());
        Assert.Equal(7, json.RootElement.GetProperty("dias").GetArrayLength());
        Assert.Equal(ComandosDelServidor.UsoIncorrecto, noCerrado.Salida);
        Assert.Contains("cerrado", noCerrado.Errores, StringComparison.Ordinal);
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_IT836_4_la_cadena_de_conexion_alterna_nunca_se_imprime_ni_con_exito_ni_con_falla_ni_con_uso_incorrecto()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        const string Secreto = "texto-ficticio-de-prueba";
        var caida = $"Server=127.0.0.1;Port=1;Database=no_existe;User=nadie;Password={Secreto};Connection Timeout=2";
        var clave = new MySqlConnectionStringBuilder(e.Cadena).Password;

        var bien = await CorrerAsync(e.Cadena, Comando(e.Cadena, "--desde", Dia, "--hasta", Dia));
        var falla = await CorrerAsync(e.Cadena, Comando(caida, "--desde", Dia, "--hasta", Dia));
        var uso = await CorrerAsync(e.Cadena, "conciliar-base", "--cadena-conexion", caida, "--desde", Dia);

        Assert.Equal(0, bien.Salida);
        Assert.Equal(ComandosDelServidor.Rechazado, falla.Salida);
        Assert.Equal(ComandosDelServidor.UsoIncorrecto, uso.Salida);
        foreach (var texto in new[] { bien.Texto + bien.Errores, falla.Texto + falla.Errores, uso.Texto + uso.Errores })
        {
            Assert.DoesNotContain(Secreto, texto, StringComparison.Ordinal);
            Assert.DoesNotContain("127.0.0.1", texto, StringComparison.Ordinal);
            if (!string.IsNullOrEmpty(clave))
            {
                Assert.DoesNotContain(clave, texto, StringComparison.Ordinal);
            }
        }

        // Sin cadena alterna (ni opción ni variable) no hay a qué base conectar: uso incorrecto, sin tocar la de producción.
        Assert.Equal(ComandosDelServidor.UsoIncorrecto, (await CorrerAsync(e.Cadena, "conciliar-base", "--desde", Dia, "--hasta", Dia)).Salida);
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_IT836_4_ni_un_argumento_suelto_ni_una_cadena_mal_formada_ni_una_excepcion_escriben_la_cadena_ni_un_fragmento()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        const string Secreto = "texto-ficticio-de-prueba";
        const string Trozo = "otro-trozo-ficticio";
        var caida = $"Server=127.0.0.1;Port=1;Database=no_existe;User=nadie;Password={Secreto};Connection Timeout=2";
        // Una contraseña con «;» sin comillas deja un trozo que el lector de la cadena toma por el nombre de una opción.
        var partida = $"Server=127.0.0.1;Port=1;User=nadie;Password={Secreto};{Trozo}=1";
        var normal = Entorno(e.Cadena);
        var casos = new (string Nombre, Action<WebApplicationBuilder> Entorno, string[] Args, int Salida)[]
        {
            ("sin el nombre de la opción", normal, ["conciliar-base", caida], ComandosDelServidor.UsoIncorrecto),
            ("sin comillas, partida por el espacio", normal, ["conciliar-base", "--cadena-conexion", "Server=127.0.0.1;User", $"Id=nadie;Password={Secreto}"], ComandosDelServidor.UsoIncorrecto),
            ("como nombre de opción sin valor", normal, ["conciliar-base", "--Password:" + Secreto], ComandosDelServidor.UsoIncorrecto),
            ("como nombre de opción desconocida", normal, Comando(caida, "--Password:" + Secreto, "x"), ComandosDelServidor.UsoIncorrecto),
            ("mal formada", normal, Comando(partida, "--desde", Dia, "--hasta", Dia), ComandosDelServidor.Rechazado),
            ("en el lugar del archivo de --contra", normal, Comando(e.Cadena, "--desde", Dia, "--hasta", Dia, "--contra", caida), ComandosDelServidor.UsoIncorrecto),
            ("en una excepción cualquiera", ConModuloDePrueba(e.Cadena, (_, _) => throw new InvalidOperationException(caida)), Comando(e.Cadena, "--desde", Dia, "--hasta", Dia), ComandosDelServidor.Rechazado),
        };

        foreach (var caso in casos)
        {
            var r = await CorrerAsync(caso.Entorno, caso.Args);

            Assert.True(caso.Salida == r.Salida, $"{caso.Nombre}: salió {r.Salida}");
            Assert.False(string.IsNullOrWhiteSpace(r.Errores), caso.Nombre);
            foreach (var prohibido in new[] { Secreto, Trozo, "127.0.0.1", "Password", "Server=" })
            {
                Assert.False((r.Texto + r.Errores).Contains(prohibido, StringComparison.OrdinalIgnoreCase), $"{caso.Nombre}: escribió «{prohibido}»");
            }
        }
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_IT836_5_una_escritura_en_la_sesion_del_comando_la_rechaza_la_base_por_ser_de_solo_lectura()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var antes = await HuellasAsync(e.Cadena);
        var escribe = ConModuloDePrueba(e.Cadena, async (p, ct) =>
            _ = await new ComandosSql(p.GetRequiredService<IConexionOperacion>()).EjecutarAsync("UPDATE core_empresa SET zona_horaria = 'UTC'", ct));

        var r = await CorrerAsync(escribe, Comando(e.Cadena, "--desde", Dia, "--hasta", Dia));

        Assert.Equal(ComandosDelServidor.Rechazado, r.Salida);
        Assert.Contains("MySqlException", r.Errores, StringComparison.Ordinal);
        Assert.Equal(antes, await HuellasAsync(e.Cadena));
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_IT836_5_la_base_alterna_se_abre_de_solo_lectura_y_no_deja_bitacora_ni_eventos()
    {
        using var produccion = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var alterna = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        await InsertarVentasAsync(alterna, 10.5m, 4m);
        var antesAlterna = await HuellasAsync(alterna.Cadena);
        var antesProduccion = await HuellasAsync(produccion.Cadena);

        var r = await CorrerAsync(produccion.Cadena, Comando(alterna.Cadena, "--desde", Dia, "--hasta", Dia));

        Assert.True(r.Salida == 0, r.Errores + r.Texto);
        Assert.Equal(antesAlterna, await HuellasAsync(alterna.Cadena));
        Assert.Equal(antesProduccion, await HuellasAsync(produccion.Cadena));
        Assert.Equal(1, await alterna.ContarAsync("ven_devolucion"));
        Assert.Equal(0, await produccion.ContarAsync("ven_devolucion"));
    }
}
