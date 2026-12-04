using System.Net;
using System.Text.RegularExpressions;
using Plataforma.Caja.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Caja;

/// <summary>Cajas, turnos, movimientos, arqueo, corte, reapertura y ventas en espera (SPEC-POS-001 §5.1, IT-041 parte 1). Datos ficticios.</summary>
public sealed class CajaPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private sealed record Marco(EscenarioDeSesion E, string Admin, string Cajero, string Otro, string Supervisor, string Caja, string Motivo);

    private async Task<Marco> PrepararAsync()
    {
        var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, EscenarioCaja.Ajustes);
        var admin = await e.ConPermisosAsync("admin", EscenarioCaja.PermisosDeAdministrador);
        var cajero = await e.ConPermisosAsync("cajero", EscenarioCaja.PermisosDeCajero);
        var otro = await e.ConPermisosAsync("otro", EscenarioCaja.PermisosDeCajero);
        var supervisor = await e.ConPermisosAsync("supervisor", EscenarioCaja.PermisosDeSupervisor);
        await e.FormasAsync(admin);
        return new Marco(e, admin, cajero, otro, supervisor, await e.CajaAsync(admin), await e.MotivoAsync(admin));
    }

    [Fact(Timeout = 240_000)]
    public async Task CP_POS_50_BR_POS_005_un_turno_por_caja_y_por_cajero_tambien_con_aperturas_a_la_vez()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var caja2 = await e.CajaAsync(m.Admin, "C2");
        var carrera = await Task.WhenAll(new[] { m.Cajero, m.Otro, m.Supervisor }.Concat(new[] { m.Cajero, m.Otro }).Select(t => e.PublicarAsync("/api/v1/pos/turnos", t, new { cajaId = m.Caja, fondoInicial = 100m })));
        Assert.Equal(1, carrera.Count(r => r.Estado == HttpStatusCode.Created));
        Assert.Equal(1, await e.ContarAsync("pos_turno", "estado = 'abierto'"));

        var mismoCajero = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => e.PublicarAsync("/api/v1/pos/turnos", m.Admin, new { cajaId = caja2, fondoInicial = 0m })));
        Assert.Equal(1, mismoCajero.Count(r => r.Estado == HttpStatusCode.Created));
        var dueno = carrera.Single(r => r.Estado == HttpStatusCode.Created);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, carrera.First(r => r.Estado != HttpStatusCode.Created).Estado);
        Assert.Equal("100.00", dueno.Cuerpo.GetProperty("fondoInicial").GetDecimal().ToString("0.00", System.Globalization.CultureInfo.InvariantCulture));
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'pos.turno.abierto'") - 1);
    }

    [Fact(Timeout = 240_000)]
    public async Task BR_POS_005_los_errores_dicen_cual_regla_y_un_turno_ajeno_no_existe_para_otro_cajero()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var turno = await e.TurnoAsync(m.Cajero, m.Caja, 50m);
        Assert.Equal("BR-POS-005", (await e.PublicarAsync("/api/v1/pos/turnos", m.Otro, new { cajaId = m.Caja, fondoInicial = 0m })).Codigo);
        var otraCaja = await e.CajaAsync(m.Admin, "C2");
        var doble = await e.PublicarAsync("/api/v1/pos/turnos", m.Cajero, new { cajaId = otraCaja, fondoInicial = 0m });
        Assert.Equal("pos.turno.usuario_con_turno_abierto", doble.Codigo);
        Assert.Equal(turno, doble.Propiedad("turnoId"));
        Assert.Equal(HttpStatusCode.NotFound, (await e.ObtenerAsync($"/api/v1/pos/turnos/{turno}", m.Otro)).Estado);
        Assert.Equal(HttpStatusCode.OK, (await e.ObtenerAsync($"/api/v1/pos/turnos/{turno}", m.Supervisor)).Estado);
        Assert.Equal("pos.turno.no_abierto", (await e.ObtenerAsync("/api/v1/pos/turnos/actual", m.Otro)).Codigo);
        Assert.Equal(turno, (await e.ObtenerAsync("/api/v1/pos/turnos/actual", m.Cajero)).Propiedad("id"));
        Assert.Equal(HttpStatusCode.NotFound, (await e.PublicarAsync("/api/v1/pos/turnos", m.Otro, new { cajaId = Guid.NewGuid(), fondoInicial = 0m })).Estado);
        Assert.Equal(HttpStatusCode.MethodNotAllowed, (await e.EliminarAsync($"/api/v1/pos/turnos/{turno}/corte", m.Cajero)).Estado);
    }

    private const string ConTurnos = "core.catalogo.efectivo_con_turnos_abiertos";

    private static async Task<(string Id, int Version)> FormaAsync(EscenarioDeSesion e, string admin, string clave)
    {
        var f = (await e.ObtenerAsync("/api/v1/core/catalogos/formas-pago?tamano=50", admin)).Cuerpo.GetProperty("datos").EnumerateArray()
            .Single(x => x.GetProperty("clave").GetString() == clave);
        return (f.GetProperty("id").GetString()!, f.GetProperty("version").GetInt32());
    }

    private static Task<RespuestaHttp> EditarFormaAsync(EscenarioDeSesion e, string admin, (string Id, int Version) f, string clave, string tipo, bool activo) =>
        e.ReemplazarAsync($"/api/v1/core/catalogos/formas-pago/{f.Id}", admin, new { clave, descripcion = "Forma " + clave, tipo, requiereReferencia = false, activo, version = f.Version });

    /// <summary>Una forma en efectivo propia de la empresa, que sí se puede editar (las de la plataforma no).</summary>
    private static async Task<(string Id, int Version)> EfectivoPropioAsync(EscenarioDeSesion e, string admin)
    {
        var r = await e.PublicarAsync("/api/v1/core/catalogos/formas-pago", admin, new { clave = "caja-chica", descripcion = "Caja chica", tipo = "efectivo", requiereReferencia = false });
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        return await FormaAsync(e, admin, "caja-chica");
    }

    [Fact(Timeout = 240_000)]
    public async Task DEC_173_una_forma_en_efectivo_no_se_desactiva_con_turnos_abiertos_y_si_sin_ellos()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var efectivo = await EfectivoPropioAsync(e, m.Admin);
        var vales = await FormaAsync(e, m.Admin, "vales");
        var turno = await e.TurnoAsync(m.Supervisor, m.Caja, 10m);

        var rechazada = await EditarFormaAsync(e, m.Admin, efectivo, "caja-chica", "efectivo", false);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, rechazada.Estado);
        Assert.Equal(ConTurnos, rechazada.Codigo);
        Assert.Equal(1, await e.ContarAsync("core_forma_pago", "clave = 'caja-chica' AND activo = 1"));
        Assert.Equal(0, await e.ContarAsync("core_bitacora", "entidad = 'forma_pago' AND accion = 'desactivar'"));

        // Solo la desactivación y solo el efectivo: renombrar la descripción y desactivar otra forma siguen igual.
        Assert.Equal(HttpStatusCode.OK, (await EditarFormaAsync(e, m.Admin, efectivo, "caja-chica", "efectivo", true)).Estado);
        Assert.Equal(HttpStatusCode.OK, (await EditarFormaAsync(e, m.Admin, vales, "vales", "otro", false)).Estado);

        // Un turno abierto de otra empresa no estorba; sin turnos propios, se desactiva.
        Assert.Equal(HttpStatusCode.Created, (await e.CorteAsync(m.Supervisor, turno, 1, 10m)).Estado);
        _ = await TurnoDeOtraEmpresaAsync(e, turno);
        var desactivada = await EditarFormaAsync(e, m.Admin, await FormaAsync(e, m.Admin, "caja-chica"), "caja-chica", "efectivo", false);
        Assert.True(desactivada.Estado == HttpStatusCode.OK, desactivada.Texto);
    }

    [Fact(Timeout = 240_000)]
    public async Task DEC_173_la_desactivacion_espera_a_un_turno_que_se_esta_abriendo_y_se_rechaza_al_confirmarse()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var efectivo = await EfectivoPropioAsync(e, m.Admin);
        var turno = await e.TurnoAsync(m.Cajero, m.Caja);

        // El turno queda cerrado y una apertura nueva va en vuelo: insertada y sin confirmar, como la ve la desactivación que llega a la vez.
        await e.EjecutarAsync($"UPDATE pos_turno SET estado = 'cerrado', cerrado_en = abierto_en WHERE id = UUID_TO_BIN('{turno}')");
        await using var conexion = new MySqlConnector.MySqlConnection(e.Cadena);
        await conexion.OpenAsync();
        await using var enVuelo = await conexion.BeginTransactionAsync(System.Data.IsolationLevel.ReadCommitted);
        await using (var orden = new MySqlConnector.MySqlCommand(AperturaCopiadaDe(turno), conexion, enVuelo))
        {
            Assert.Equal(1, await orden.ExecuteNonQueryAsync());
        }

        var desactivacion = EditarFormaAsync(e, m.Admin, efectivo, "caja-chica", "efectivo", false);
        // WaitAsync no cancela la petición: deja de esperarla a los 3 s y libera su temporizador. Si termina antes, falla.
        await Assert.ThrowsAsync<TimeoutException>(() => desactivacion.WaitAsync(TimeSpan.FromSeconds(3)));
        Assert.False(desactivacion.IsCompleted);
        await enVuelo.CommitAsync();

        var r = await desactivacion.WaitAsync(TimeSpan.FromSeconds(60));
        Assert.Equal(ConTurnos, r.Codigo);
        Assert.Equal(1, await e.ContarAsync("core_forma_pago", "clave = 'caja-chica' AND activo = 1"));
    }

    private static Task<RespuestaHttp> CrearFormaAsync(EscenarioDeSesion e, string admin, string clave, string tipo, bool activo = true) =>
        e.PublicarAsync("/api/v1/core/catalogos/formas-pago", admin, new { clave, descripcion = "Forma " + clave, tipo, requiereReferencia = false, activo });

    private static async Task<string> TurnoDeOtraEmpresaAsync(EscenarioDeSesion e, string turnoModelo)
    {
        var cajaAjena = Guid.CreateVersion7();
        var turno = Guid.CreateVersion7();
        await e.EjecutarAsync(
            "INSERT INTO pos_caja (id, empresa_id, sucursal_id, clave, nombre, activa, creado_en) VALUES "
            + $"(UUID_TO_BIN('{cajaAjena}'), UUID_TO_BIN('{EscenarioDeSesion.OtraEmpresaId}'), UUID_TO_BIN('{EscenarioDeSesion.SucursalDeOtraEmpresaId}'), 'AJENA', 'Caja ajena', 1, UTC_TIMESTAMP(3))");
        await e.EjecutarAsync(
            "INSERT INTO pos_turno (id, empresa_id, sucursal_id, caja_id, usuario_id, estado, abierto_en, fondo_inicial, reaperturas, creado_en) "
            + $"SELECT UUID_TO_BIN('{turno}'), UUID_TO_BIN('{EscenarioDeSesion.OtraEmpresaId}'), UUID_TO_BIN('{EscenarioDeSesion.SucursalDeOtraEmpresaId}'), UUID_TO_BIN('{cajaAjena}'), usuario_id, 'abierto', abierto_en, 0, 0, creado_en FROM pos_turno WHERE id = UUID_TO_BIN('{turnoModelo}')");
        return turno.ToString();
    }

    private static void Rechazada(RespuestaHttp r)
    {
        Assert.True(r.Estado == HttpStatusCode.UnprocessableEntity, r.Texto);
        Assert.Equal(ConTurnos, r.Codigo);
    }

    [Fact(Timeout = 240_000)]
    public async Task DEC_175_con_turnos_abiertos_no_cambia_la_forma_de_efectivo_vigente_y_sin_ellos_si()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var vigente = await EfectivoPropioAsync(e, m.Admin);
        Assert.Equal(HttpStatusCode.Created, (await CrearFormaAsync(e, m.Admin, "aaa-baja", "efectivo", false)).Estado);
        Assert.Equal(HttpStatusCode.Created, (await CrearFormaAsync(e, m.Admin, "bbb-vales", "otro")).Estado);
        var baja = await FormaAsync(e, m.Admin, "aaa-baja");
        var vales = await FormaAsync(e, m.Admin, "bbb-vales");
        var turno = await e.TurnoAsync(m.Supervisor, m.Caja, 10m);
        var bitacora = await e.ContarAsync("core_bitacora", "entidad = 'forma_pago'");

        // Cada vía que cambia la vigente se rechaza y no deja nada: tipo, clave, alta, reactivación y conversión.
        Rechazada(await EditarFormaAsync(e, m.Admin, vigente, "caja-chica", "otro", true));
        Rechazada(await EditarFormaAsync(e, m.Admin, vigente, "zzz-chica", "efectivo", true));
        Rechazada(await CrearFormaAsync(e, m.Admin, "aaa-nueva", "efectivo"));
        Rechazada(await EditarFormaAsync(e, m.Admin, baja, "aaa-baja", "efectivo", true));
        Rechazada(await EditarFormaAsync(e, m.Admin, vales, "bbb-vales", "efectivo", true));
        Assert.Equal(1, await e.ContarAsync("core_forma_pago", "clave = 'caja-chica' AND tipo = 'efectivo' AND activo = 1 AND version = 1"));
        Assert.Equal(0, await e.ContarAsync("core_forma_pago", "clave IN ('aaa-nueva', 'zzz-chica')"));
        Assert.Equal(1, await e.ContarAsync("core_forma_pago", "clave = 'aaa-baja' AND activo = 0 AND version = 1"));
        Assert.Equal(1, await e.ContarAsync("core_forma_pago", "clave = 'bbb-vales' AND tipo = 'otro' AND version = 1"));
        Assert.Equal(bitacora, await e.ContarAsync("core_bitacora", "entidad = 'forma_pago'"));

        // Lo que no cambia la vigente sigue permitido con el turno abierto: efectivo de clave mayor, efectivo inactivo y otro tipo de clave menor.
        var mayor = await CrearFormaAsync(e, m.Admin, "zzz-mayor", "efectivo");
        Assert.True(mayor.Estado == HttpStatusCode.Created, mayor.Texto);
        Assert.Equal(HttpStatusCode.Created, (await CrearFormaAsync(e, m.Admin, "aaa-apagada", "efectivo", false)).Estado);
        Assert.Equal(HttpStatusCode.Created, (await CrearFormaAsync(e, m.Admin, "aaa-otra", "otro")).Estado);

        // Sin turnos propios, aunque otra empresa tenga uno abierto, cada vía se permite.
        Assert.Equal(HttpStatusCode.Created, (await e.CorteAsync(m.Supervisor, turno, 1, 10m)).Estado);
        _ = await TurnoDeOtraEmpresaAsync(e, turno);
        async Task Permitida(Task<RespuestaHttp> pedido)
        {
            var r = await pedido;
            Assert.True(r.Estado is HttpStatusCode.OK or HttpStatusCode.Created, r.Texto);
        }

        await Permitida(EditarFormaAsync(e, m.Admin, vales, "bbb-vales", "efectivo", true));
        await Permitida(EditarFormaAsync(e, m.Admin, baja, "aaa-baja", "efectivo", true));
        await Permitida(CrearFormaAsync(e, m.Admin, "aaa-a", "efectivo"));
        await Permitida(EditarFormaAsync(e, m.Admin, await FormaAsync(e, m.Admin, "aaa-a"), "aaa-a", "otro", true));
    }

    [Fact(Timeout = 240_000)]
    public async Task DEC_175_el_alta_de_un_efectivo_de_clave_menor_espera_a_un_turno_que_se_esta_abriendo_y_se_rechaza()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var turno = await e.TurnoAsync(m.Cajero, m.Caja);

        await e.EjecutarAsync($"UPDATE pos_turno SET estado = 'cerrado', cerrado_en = abierto_en WHERE id = UUID_TO_BIN('{turno}')");
        await using var conexion = new MySqlConnector.MySqlConnection(e.Cadena);
        await conexion.OpenAsync();
        await using var enVuelo = await conexion.BeginTransactionAsync(System.Data.IsolationLevel.ReadCommitted);
        await using (var orden = new MySqlConnector.MySqlCommand(AperturaCopiadaDe(turno), conexion, enVuelo))
        {
            Assert.Equal(1, await orden.ExecuteNonQueryAsync());
        }

        var alta = CrearFormaAsync(e, m.Admin, "aaa-nueva", "efectivo");
        await Assert.ThrowsAsync<TimeoutException>(() => alta.WaitAsync(TimeSpan.FromSeconds(3)));
        await enVuelo.CommitAsync();

        Rechazada(await alta.WaitAsync(TimeSpan.FromSeconds(60)));
        Assert.Equal(0, await e.ContarAsync("core_forma_pago", "clave = 'aaa-nueva'"));
    }

    private static string AperturaCopiadaDe(string turno) =>
        "INSERT INTO pos_turno (id, empresa_id, sucursal_id, caja_id, usuario_id, estado, abierto_en, fondo_inicial, reaperturas, creado_en) "
        + $"SELECT UUID_TO_BIN('{Guid.CreateVersion7()}'), empresa_id, sucursal_id, caja_id, usuario_id, 'abierto', abierto_en, 0, 0, creado_en FROM pos_turno WHERE id = UUID_TO_BIN('{turno}')";

    /// <summary>
    /// Lo que de lo esperado aparece en un texto. Antes se quitan los valores aleatorios (identificadores, correlación y marcas de
    /// tiempo, solo con su forma completa), porque sus dígitos pueden formar por azar un importe corto.
    /// </summary>
    private static string[] Fugas(string texto)
    {
        var limpio = Regex.Replace(texto, "[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}", "<id>");
        limpio = Regex.Replace(limpio, "(?<=\"correlacion\":\")[0-9a-f]{32}(?=\")", "<id>");
        limpio = Regex.Replace(limpio, "(?<=\")\\d{4}-\\d{2}-\\d{2}T\\d{2}:\\d{2}:\\d{2}(\\.\\d+)?(Z|[+-]\\d{2}:\\d{2})?(?=\")", "<fecha>");
        return new[] { "esperado", "1234", "321.45", "2012", "777.77", "diferencia\":" }.Where(s => limpio.Contains(s, StringComparison.Ordinal)).ToArray();
    }

    [Fact]
    public void AC_POS_02_la_busqueda_de_lo_esperado_ignora_los_valores_aleatorios_y_no_deja_pasar_una_fuga()
    {
        const string Aleatorios = """{"id":"019a2012-1234-7777-a321-123411304b85","correlacion":"019a1234201277778321123411304b85","abiertoEn":"2026-12-03T14:20:12.1234201Z"}""";
        Assert.Empty(Fugas(Aleatorios));

        foreach (var (texto, fuga) in new[]
        {
            ("""{"esperado":{}}""", "esperado"),
            ("""{"importe":1234.56}""", "1234"),
            ("""{"centavos":123456}""", "1234"),
            ("""{"id":"019a2012-1234-7777-a321-123411304b85","disponible":"321.45"}""", "321.45"),
            ("""{"detalle":"Hay 2012.33 en el turno 019a2012-1234-7777-a321-123411304b85."}""", "2012"),
            ("""{"correlacion":"Hay 777.77"}""", "777.77"),
            ("""{"abiertoEn":"2026-12-03T14:00:00Z 1234.56"}""", "1234"),
            ("""{"diferencia":0}""", "diferencia\":"),
        })
        {
            Assert.Equal([fuga], Fugas(texto));
        }
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_POS_02_el_corte_es_a_ciegas_lo_esperado_no_sale_por_ninguna_ruta_error_ni_evento_antes_de_cerrar()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var turno = await e.TurnoAsync(m.Cajero, m.Caja, 777.77m);
        await e.PagoAsync(turno, "efectivo", 1234.56m);
        await e.PagoAsync(turno, "tarjeta", 321.45m);

        var actual = await e.ObtenerAsync("/api/v1/pos/turnos/actual", m.Cajero);
        var arqueo = await e.PublicarAsync($"/api/v1/pos/turnos/{turno}/arqueo", m.Cajero, new { arqueoId = Guid.CreateVersion7(), declarado = new[] { new { formaPagoId = "efectivo", importe = 10m } } });
        var excede = await e.MovimientoAsync(m.Cajero, turno, "retiro", 99999m, m.Motivo);
        var pide = await e.CorteAsync(m.Cajero, turno, 1, 10m);
        var lista = await e.ObtenerAsync($"/api/v1/pos/turnos?estado=abierto", m.Cajero);
        foreach (var r in new[] { actual, arqueo, excede, pide, lista })
        {
            var fugas = Fugas(r.Texto.Replace("fondoInicial\":777.77", string.Empty, StringComparison.Ordinal))
                .Where(secreto => !(secreto == "777.77" && r == actual)) // el fondo lo declara quien abre: no es lo esperado
                .ToArray();
            Assert.True(fugas.Length == 0, $"Sale antes de cerrar: {string.Join(", ", fugas)} en {r.Texto}");
        }

        Assert.Equal(HttpStatusCode.Created, arqueo.Estado);
        Assert.Equal("pos.movimiento.excede_efectivo", excede.Codigo);
        Assert.Equal(HttpStatusCode.PreconditionRequired, pide.Estado);
        Assert.Equal(0, await e.ConsultarEscalarAsync<long>("SELECT COUNT(*) FROM syn_bandeja_salida WHERE tipo LIKE 'pos.%' AND (CAST(cuerpo AS CHAR) LIKE '%esperado%' OR CAST(cuerpo AS CHAR) LIKE '%diferencia%' OR CAST(cuerpo AS CHAR) LIKE '%1234.56%')"));
        Assert.Equal(0, await e.ContarAsync("core_bitacora", "entidad = 'pos_corte' AND CAST(valores_nuevos AS CHAR) LIKE '%esperado%'"));

        // Quien autoriza diferencias sí lo ve; el cajero no, ni siquiera con otra ruta.
        var supervisor = await e.ObtenerAsync($"/api/v1/pos/turnos/{turno}", m.Supervisor);
        Assert.Equal(777.77m + 1234.56m, supervisor.Cuerpo.GetProperty("resumen").GetProperty("esperado").Importe("efectivo"));

        // En su propio turno, quien autoriza diferencias recibe además el esperado y la diferencia del arqueo.
        var turnoDelSupervisor = await e.TurnoAsync(m.Supervisor, await e.CajaAsync(m.Admin, "C2"), 40m);
        var suyo = await e.PublicarAsync($"/api/v1/pos/turnos/{turnoDelSupervisor}/arqueo", m.Supervisor, new { arqueoId = Guid.CreateVersion7(), declarado = new[] { new { formaPagoId = "efectivo", importe = 35m } } });
        Assert.Equal(HttpStatusCode.Created, suyo.Estado);
        Assert.Equal(40m, suyo.Cuerpo.GetProperty("esperado").Importe("efectivo"));
        Assert.Equal(-5m, suyo.Cuerpo.GetProperty("diferencia").Importe("efectivo"));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await e.PublicarAsync($"/api/v1/pos/turnos/{turno}/arqueo", m.Supervisor, new { arqueoId = Guid.CreateVersion7(), declarado = Array.Empty<object>() })).Estado);
    }

    [Fact(Timeout = 240_000)]
    public async Task CP_POS_53_un_retiro_de_1000_baja_1000_el_efectivo_esperado_del_turno()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        // El turno es de quien autoriza diferencias: su arqueo devuelve el esperado sin cerrar.
        var turno = await e.TurnoAsync(m.Supervisor, m.Caja, 1500m);
        async Task<decimal> EsperadoAsync()
        {
            var r = await e.PublicarAsync($"/api/v1/pos/turnos/{turno}/arqueo", m.Supervisor, new { arqueoId = Guid.CreateVersion7(), declarado = new[] { new { formaPagoId = "efectivo", importe = 0m } } });
            Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
            return r.Cuerpo.GetProperty("esperado").Importe("efectivo");
        }

        var antes = await EsperadoAsync();
        var retiro = await e.MovimientoAsync(m.Supervisor, turno, "retiro", 1000m, m.Motivo);
        Assert.True(retiro.Estado == HttpStatusCode.Created, retiro.Texto);
        var despues = await EsperadoAsync();

        Assert.Equal((1500m, 500m, 1000m), (antes, despues, antes - despues));
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_POS_02_el_esperado_cuadra_con_el_calculo_independiente_y_el_cierre_lo_muestra_al_cajero()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var turno = await e.TurnoAsync(m.Supervisor, m.Caja, 500m);
        await e.PagoAsync(turno, "efectivo", 1000m, 120m);
        await e.PagoAsync(turno, "efectivo", -200m);
        await e.PagoAsync(turno, "tarjeta", 300m);
        Assert.Equal(HttpStatusCode.Created, (await e.MovimientoAsync(m.Supervisor, turno, "entrada", 100m, m.Motivo)).Estado);
        Assert.Equal(HttpStatusCode.Created, (await e.MovimientoAsync(m.Supervisor, turno, "salida", 50m, m.Motivo)).Estado);
        Assert.Equal(HttpStatusCode.Created, (await e.MovimientoAsync(m.Supervisor, turno, "retiro", 150m, m.Motivo)).Estado);

        // 500 + (1000 − 120) − 200 + 100 − 50 − 150 = 1080; tarjeta 300.
        var corte = await e.CorteAsync(m.Supervisor, turno, 1, 1080m, 300m);
        Assert.Equal(HttpStatusCode.Created, corte.Estado);
        var c = corte.Cuerpo.GetProperty("corte");
        Assert.Equal(1080m, c.GetProperty("esperado").Importe("efectivo"));
        Assert.Equal(300m, c.GetProperty("esperado").Importe("tarjeta"));
        Assert.Equal(0m, c.GetProperty("diferenciaTotal").GetDecimal());
        Assert.Equal("cerrado", corte.Cuerpo.GetProperty("turno").GetProperty("estado").GetString());

        // El evento trae lo necesario para recalcular el esperado, y coincide.
        var cuerpo = await e.ConsultarEscalarAsync<string>("SELECT CAST(cuerpo AS CHAR) FROM syn_bandeja_salida WHERE tipo = 'pos.turno.cerrado'");
        Assert.Contains("\"esperado\": 1080", cuerpo, StringComparison.Ordinal);
        Assert.Equal(1, await e.ContarAsync("core_bitacora", "entidad = 'pos_turno' AND accion = 'cerrar'"));
    }

    [Fact(Timeout = 240_000)]
    public async Task CP_POS_02_AC_POS_02_BR_POS_003_con_5000_esperados_y_4950_declarados_la_diferencia_es_menos_50_y_sobre_la_tolerancia_pide_autorizacion()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        Assert.Equal(HttpStatusCode.OK, (await e.ReemplazarAsync("/api/v1/core/parametros/pos.tolerancia_diferencia", m.Admin, new { nivel = "sucursal", valor = 20m })).Estado);
        var turno = await e.TurnoAsync(m.Cajero, m.Caja, 5000m);

        var pide = await e.CorteAsync(m.Cajero, turno, 1, 4950m);
        Assert.True(pide.Estado == HttpStatusCode.PreconditionRequired, pide.Texto);
        Assert.Equal("pos.corte.autorizar_diferencia", pide.Propiedad("accion"));
        Assert.Equal(0, await e.ContarAsync("pos_corte", "tipo = 'corte'"));
        Assert.Equal("abierto", (await e.ObtenerAsync("/api/v1/pos/turnos/actual", m.Cajero)).Propiedad("estado"));

        var solicitud = pide.Propiedad("solicitudId")!;
        Assert.Equal(HttpStatusCode.OK, (await e.PublicarAsync($"/api/v1/core/autorizaciones/{solicitud}/aprobar", m.Supervisor, new { motivo = "Se recontó el cajón" })).Estado);
        var cierre = await e.CorteAsync(m.Cajero, turno, 1, 4950m, autorizacion: Guid.Parse(solicitud));
        Assert.True(cierre.Estado == HttpStatusCode.Created, cierre.Texto);
        var corte = cierre.Cuerpo.GetProperty("corte");
        Assert.Equal((5000.00m, -50.00m, -50.00m), (corte.GetProperty("esperado").Importe("efectivo"), corte.GetProperty("diferencia").Importe("efectivo"), corte.GetProperty("diferenciaTotal").GetDecimal()));
    }

    [Fact(Timeout = 240_000)]
    public async Task BR_POS_003_con_la_tolerancia_sin_definir_toda_diferencia_pide_autorizacion_y_el_turno_sigue_abierto()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var turno = await e.TurnoAsync(m.Cajero, m.Caja, 100m);

        var pide = await e.CorteAsync(m.Cajero, turno, 1, 100.01m);
        Assert.Equal(HttpStatusCode.PreconditionRequired, pide.Estado);
        Assert.Equal("pos.corte.autorizar_diferencia", pide.Propiedad("accion"));
        Assert.Equal(0.01m, await ValorPedidoAsync(m, pide));
        Assert.Equal("abierto", (await e.ObtenerAsync("/api/v1/pos/turnos/actual", m.Cajero)).Propiedad("estado"));
        Assert.Equal(0, await e.ContarAsync("pos_corte", "tipo = 'corte'"));

        // Cuenta otra vez con otra diferencia: otra solicitud; se aprueba solo la segunda.
        var segunda = await e.CorteAsync(m.Cajero, turno, 1, 99m);
        Assert.NotEqual(pide.Propiedad("solicitudId"), segunda.Propiedad("solicitudId"));
        Assert.Equal(HttpStatusCode.OK, (await e.PublicarAsync($"/api/v1/core/autorizaciones/{segunda.Propiedad("solicitudId")}/aprobar", m.Supervisor, new { motivo = "Se recontó el cajón" })).Estado);
        Assert.Equal("core.autorizacion.no_valida", (await e.CorteAsync(m.Cajero, turno, 1, 100.01m, autorizacion: Guid.Parse(segunda.Propiedad("solicitudId")!))).Codigo);
        var cierre = await e.CorteAsync(m.Cajero, turno, 1, 99m, autorizacion: Guid.Parse(segunda.Propiedad("solicitudId")!));
        Assert.Equal(HttpStatusCode.Created, cierre.Estado);
        Assert.Equal(-1m, cierre.Cuerpo.GetProperty("corte").GetProperty("diferenciaTotal").GetDecimal());
        Assert.Equal(3, cierre.Cuerpo.GetProperty("corte").GetProperty("declaraciones").GetInt32());
    }

    [Fact(Timeout = 240_000)]
    public async Task BR_POS_003_con_tolerancia_definida_se_compara_por_forma_y_una_forma_fuera_basta_aunque_otra_compense()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        Assert.Equal(HttpStatusCode.OK, (await e.ReemplazarAsync("/api/v1/core/parametros/pos.tolerancia_diferencia", m.Admin, new { nivel = "sucursal", valor = 5m })).Estado);
        var turno = await e.TurnoAsync(m.Cajero, m.Caja, 100m);
        await e.PagoAsync(turno, "tarjeta", 50m);

        // efectivo −3 (dentro) y tarjeta +3 (dentro): cierra solo.
        var dentro = await e.CorteAsync(m.Cajero, turno, 1, 97m, 53m);
        Assert.Equal(HttpStatusCode.Created, dentro.Estado);
        Assert.Null(dentro.Cuerpo.GetProperty("corte").GetProperty("autorizacionId").GetString());

        var turno2 = await e.TurnoAsync(m.Otro, m.Caja, 100m);
        await e.PagoAsync(turno2, "tarjeta", 50m);

        // efectivo −10 (fuera) compensado por tarjeta +10 (fuera): pide la suma de los valores absolutos, 20, con la tolerancia como límite.
        var fuera = await e.CorteAsync(m.Otro, turno2, 1, 90m, 60m);
        Assert.Equal(HttpStatusCode.PreconditionRequired, fuera.Estado);
        Assert.Equal(20m, await ValorPedidoAsync(m, fuera));
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_POS_001_un_movimiento_que_llega_mientras_se_cierra_entra_completo_o_no_entra_y_nunca_queda_fuera_del_corte()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var turno = await e.TurnoAsync(m.Supervisor, m.Caja, 100m);
        var tareas = Enumerable.Range(0, 8).Select(_ => e.MovimientoAsync(m.Supervisor, turno, "entrada", 10m, m.Motivo)).ToList();
        var corteTarea = e.CorteAsync(m.Supervisor, turno, 1, 100m);
        var resultados = await Task.WhenAll(tareas);
        var corte = await corteTarea;
        Assert.Equal(HttpStatusCode.Created, corte.Estado);
        var aceptados = resultados.Count(r => r.Estado == HttpStatusCode.Created);
        Assert.All(resultados.Where(r => r.Estado != HttpStatusCode.Created), r => Assert.Equal("BR-POS-001", r.Codigo));
        Assert.Equal(100m + (10m * aceptados), corte.Cuerpo.GetProperty("corte").GetProperty("esperado").Importe("efectivo"));
        Assert.Equal(aceptados, await e.ContarAsync("pos_movimiento_caja"));

        // Cerrado el turno, ningún movimiento entra.
        Assert.Equal("BR-POS-001", (await e.MovimientoAsync(m.Supervisor, turno, "entrada", 1m, m.Motivo)).Codigo);
    }

    [Fact(Timeout = 240_000)]
    public async Task BR_POS_001_retirar_no_deja_el_efectivo_en_negativo_sin_revelar_cuanto_hay_ni_con_dos_retiros_a_la_vez()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var turno = await e.TurnoAsync(m.Cajero, m.Caja, 123.45m);
        var excede = await e.MovimientoAsync(m.Cajero, turno, "retiro", 123.46m, m.Motivo);
        Assert.Equal("pos.movimiento.excede_efectivo", excede.Codigo);
        Assert.DoesNotContain("123.4", excede.Texto, StringComparison.Ordinal);
        Assert.Equal("pos.movimiento.motivo_requerido", (await e.MovimientoAsync(m.Cajero, turno, "salida", 1m, Guid.NewGuid().ToString())).Codigo);
        Assert.Equal("core.datos_invalidos", (await e.MovimientoAsync(m.Cajero, turno, "salida", 0m, m.Motivo)).Codigo);
        Assert.Equal(HttpStatusCode.Created, (await e.MovimientoAsync(m.Cajero, turno, "salida", 23.45m, m.Motivo)).Estado);

        var carrera = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => e.MovimientoAsync(m.Cajero, turno, "retiro", 60m, m.Motivo)));
        Assert.Equal(1, carrera.Count(r => r.Estado == HttpStatusCode.Created));
        Assert.Equal("BR-POS-001", (await e.MovimientoAsync(m.Otro, turno, "entrada", 1m, m.Motivo)).Codigo);
    }

    [Fact(Timeout = 240_000)]
    public async Task CP_POS_54_BR_POS_004_reabrir_solo_el_ultimo_turno_de_la_caja_con_permiso_y_motivo_sin_borrar_el_corte_anterior()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var primero = await e.TurnoAsync(m.Cajero, m.Caja, 10m);
        Assert.Equal(HttpStatusCode.Created, (await e.CorteAsync(m.Cajero, primero, 1, 10m)).Estado);
        var segundo = await e.TurnoAsync(m.Otro, m.Caja, 20m);
        Assert.Equal(HttpStatusCode.Created, (await e.CorteAsync(m.Otro, segundo, 1, 20m)).Estado);

        Assert.Equal("pos.turno.no_es_el_ultimo", (await e.PublicarAsync($"/api/v1/pos/turnos/{primero}/reabrir", m.Supervisor, new { motivo = "Error de captura", version = 2 })).Codigo);
        Assert.Equal(HttpStatusCode.Forbidden, (await e.PublicarAsync($"/api/v1/pos/turnos/{segundo}/reabrir", m.Cajero, new { motivo = "x", version = 2 })).Estado);
        Assert.Equal("pos.turno.motivo_requerido", (await e.PublicarAsync($"/api/v1/pos/turnos/{segundo}/reabrir", m.Supervisor, new { motivo = " ", version = 2 })).Codigo);
        Assert.Equal("core.version_obsoleta", (await e.PublicarAsync($"/api/v1/pos/turnos/{segundo}/reabrir", m.Supervisor, new { motivo = "Faltó un retiro", version = 1 })).Codigo);

        var abre = await e.PublicarAsync($"/api/v1/pos/turnos/{segundo}/reabrir", m.Supervisor, new { motivo = "Faltó un retiro", version = 2 });
        Assert.Equal(HttpStatusCode.OK, abre.Estado);
        Assert.Equal("abierto", abre.Propiedad("estado"));
        Assert.Equal(1, abre.Cuerpo.GetProperty("reaperturas").GetInt32());
        Assert.Equal(1, await e.ContarAsync("pos_corte", "estado = 'anulado' AND anulado_motivo = 'Faltó un retiro' AND anulado_por IS NOT NULL"));
        Assert.Equal("pos.turno.transicion_invalida", (await e.PublicarAsync($"/api/v1/pos/turnos/{segundo}/reabrir", m.Supervisor, new { motivo = "otra", version = 3 })).Codigo);
        Assert.Equal(1, await e.ContarAsync("core_bitacora", "entidad = 'pos_turno' AND accion = 'reabrir'"));
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'pos.turno.reabierto'"));

        // El corte nuevo convive con el anulado y la caja ya tiene el turno abierto.
        Assert.Equal("BR-POS-005", (await e.PublicarAsync("/api/v1/pos/turnos", m.Cajero, new { cajaId = m.Caja, fondoInicial = 0m })).Codigo);
        Assert.Equal(HttpStatusCode.Created, (await e.CorteAsync(m.Otro, segundo, 3, 20m)).Estado);
        Assert.Equal(2, await e.ContarAsync("pos_corte", "tipo = 'corte' AND turno_id = UUID_TO_BIN('" + segundo + "')"));
    }

    [Fact(Timeout = 240_000)]
    public async Task NFR_INT_02_repetir_con_el_mismo_identificador_devuelve_lo_mismo_tambien_a_la_vez()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var turno = await e.TurnoAsync(m.Cajero, m.Caja, 100m);
        var movimiento = Guid.CreateVersion7();
        var cuerpo = new { movimientoId = movimiento, tipo = "entrada", importe = 5m, motivoId = m.Motivo };
        var ruta = $"/api/v1/pos/turnos/{turno}/movimientos";
        var juntas = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => e.ConClaveAsync(HttpMethod.Post, ruta, m.Cajero, cuerpo, "clave-mov-1")));
        Assert.All(juntas, r => Assert.Equal(HttpStatusCode.Created, r.Estado));
        Assert.Single(juntas.Select(r => r.Propiedad("id")).Distinct());
        Assert.Equal(1, await e.ContarAsync("pos_movimiento_caja"));

        // Otra clave con el mismo identificador de la terminal: 409 y no duplica el dinero.
        var otra = await e.ConClaveAsync(HttpMethod.Post, ruta, m.Cajero, cuerpo, "clave-mov-2");
        Assert.Equal(HttpStatusCode.Conflict, otra.Estado);
        Assert.Equal("pos.movimiento.ya_registrado", otra.Codigo);
        Assert.Equal(1, await e.ContarAsync("pos_movimiento_caja"));

        var corteId = Guid.CreateVersion7();
        var primero = await e.CorteAsync(m.Cajero, turno, 1, 105m, corteId: corteId);
        Assert.Equal(HttpStatusCode.Created, primero.Estado);
        var repetido = await e.CorteAsync(m.Cajero, turno, 1, 105m, corteId: corteId);
        Assert.Equal(HttpStatusCode.Conflict, repetido.Estado);
        Assert.Equal("pos.corte.ya_registrado", repetido.Codigo);
        Assert.Equal(1, await e.ContarAsync("pos_corte", "tipo = 'corte'"));
    }

    [Fact(Timeout = 240_000)]
    public async Task BR_CORE_001_las_cajas_se_administran_con_permiso_version_y_sin_cruzar_sucursal_ni_borrar()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        Assert.Equal(HttpStatusCode.Forbidden, (await e.PublicarAsync("/api/v1/pos/cajas", m.Cajero, new { clave = "X", nombre = "X" })).Estado);
        Assert.Equal("pos.caja.clave_repetida", (await e.PublicarAsync("/api/v1/pos/cajas", m.Admin, new { clave = "C1", nombre = "Otra" })).Codigo);
        var pc = await e.PcAsync();
        var c2 = await e.CajaAsync(m.Admin, "C2", pc);
        Assert.Equal("pos.caja.dispositivo_ya_asignado", (await e.PublicarAsync("/api/v1/pos/cajas", m.Admin, new { clave = "C3", nombre = "Tres", dispositivoId = pc })).Codigo);
        Assert.Equal(HttpStatusCode.OK, (await e.ObtenerAsync($"/api/v1/pos/cajas/{c2}", m.Cajero)).Estado);

        var cambia = await e.ReemplazarAsync($"/api/v1/pos/cajas/{c2}", m.Admin, new { nombre = "Caja dos", version = 1 });
        Assert.Equal("Caja dos", cambia.Propiedad("nombre"));
        Assert.Equal(pc.ToString(), cambia.Propiedad("dispositivoId"));
        Assert.Equal("core.version_obsoleta", (await e.ReemplazarAsync($"/api/v1/pos/cajas/{c2}", m.Admin, new { nombre = "Otra", version = 1 })).Codigo);
        Assert.Null((await e.ReemplazarAsync($"/api/v1/pos/cajas/{c2}", m.Admin, new { dispositivoId = (Guid?)null, version = 2 })).Propiedad("dispositivoId"));

        _ = await e.TurnoAsync(m.Cajero, c2, 0m);
        Assert.Equal("pos.caja.con_turno_abierto", (await e.ReemplazarAsync($"/api/v1/pos/cajas/{c2}", m.Admin, new { activa = false, version = 3 })).Codigo);
        Assert.Equal(HttpStatusCode.MethodNotAllowed, (await e.EliminarAsync($"/api/v1/pos/cajas/{c2}", m.Admin)).Estado);

        // Una caja de otra sucursal no existe para esta.
        var ajena = Guid.NewGuid();
        await e.EjecutarAsync($"INSERT INTO pos_caja (id, empresa_id, sucursal_id, clave, nombre, creado_en) VALUES (UUID_TO_BIN('{ajena}'), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), UUID_TO_BIN('{EscenarioDeSesion.OtraSucursalId}'), 'Z', 'Ajena', UTC_TIMESTAMP(3))");
        Assert.Equal(HttpStatusCode.NotFound, (await e.ObtenerAsync($"/api/v1/pos/cajas/{ajena}", m.Admin)).Estado);
        Assert.Equal(HttpStatusCode.NotFound, (await e.ReemplazarAsync($"/api/v1/pos/cajas/{ajena}", m.Admin, new { nombre = "Hackeada", version = 1 })).Estado);
        Assert.Equal(HttpStatusCode.NotFound, (await e.PublicarAsync("/api/v1/pos/turnos", m.Otro, new { cajaId = ajena, fondoInicial = 0m })).Estado);
        Assert.Equal(2, (await e.ObtenerAsync("/api/v1/pos/cajas", m.Admin)).Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(2, await e.ContarAsync("syn_bandeja_salida", "tipo = 'pos.caja.registrada'"));
        Assert.Equal(2, await e.ContarAsync("syn_bandeja_salida", "tipo = 'pos.caja.actualizada'"));
    }

    [Fact(Timeout = 240_000)]
    public async Task UC_VEN_01_una_venta_en_espera_se_recupera_una_sola_vez_aunque_dos_terminales_lo_intenten()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var id = Guid.CreateVersion7();
        var cuerpo = new { id, etiqueta = "Cliente del mostrador", lineas = new[] { new { lineaId = Guid.CreateVersion7(), conceptoId = Guid.NewGuid(), codigo = "PZ-1", nombre = "Pieza ficticia", cantidad = 2.5m } } };
        Assert.Equal(HttpStatusCode.Forbidden, (await e.PublicarAsync("/api/v1/pos/ventas-espera", m.Admin.Length > 0 ? await e.ConPermisosAsync("sinventa", PermisosDeCaja.TurnoAbrir) : m.Admin, cuerpo)).Estado);
        var crea = await e.PublicarAsync("/api/v1/pos/ventas-espera", m.Cajero, cuerpo);
        Assert.Equal(HttpStatusCode.Created, crea.Estado);
        Assert.Equal("Pieza ficticia", crea.Cuerpo.GetProperty("lineas")[0].GetProperty("nombre").GetString());
        Assert.Equal("core.datos_invalidos", (await e.PublicarAsync("/api/v1/pos/ventas-espera", m.Cajero, new { id = Guid.CreateVersion7(), lineas = Array.Empty<object>() })).Codigo);
        Assert.Equal(1, (await e.ObtenerAsync("/api/v1/pos/ventas-espera", m.Otro)).Cuerpo.GetProperty("total").GetInt32());

        var carrera = await Task.WhenAll(new[] { m.Cajero, m.Otro, m.Supervisor }.Select(t => e.EliminarAsync($"/api/v1/pos/ventas-espera/{id}", t)));
        Assert.Equal(1, carrera.Count(r => r.Estado == HttpStatusCode.OK));
        Assert.Equal(2, carrera.Count(r => r.Estado == HttpStatusCode.NotFound));
        Assert.Equal(0, await e.ContarAsync("pos_venta_espera"));
    }

    /// <summary>El importe que pide un 428 del corte, que solo lee quien autoriza (DEC-153): el cajero recibe el 428 sin él.</summary>
    private static async Task<decimal> ValorPedidoAsync(Marco m, RespuestaHttp solicitud) =>
        (await m.E.ObtenerAsync($"/api/v1/core/autorizaciones/{solicitud.Propiedad("solicitudId")}", m.Supervisor)).Cuerpo.GetProperty("valorSolicitado").GetDecimal();

    private static async Task AprobarAsync(Marco m, RespuestaHttp solicitud) =>
        Assert.Equal(HttpStatusCode.OK, (await m.E.PublicarAsync($"/api/v1/core/autorizaciones/{solicitud.Propiedad("solicitudId")}/aprobar", m.Supervisor, new { motivo = "Se recontó el cajón" })).Estado);

    [Fact(Timeout = 240_000)]
    public async Task BR_POS_003_la_autorizacion_de_la_diferencia_se_liga_al_turno_al_signo_y_a_cada_forma_de_pago()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var caja2 = await e.CajaAsync(m.Admin, "C2");
        var turno = await e.TurnoAsync(m.Cajero, m.Caja, 100m);
        var turnoAjeno = await e.TurnoAsync(m.Otro, caja2, 100m);

        // Un faltante de 20 autorizado no sirve para un sobrante de 20.
        var faltante = await e.CorteAsync(m.Cajero, turno, 1, 80m);
        Assert.Equal(HttpStatusCode.PreconditionRequired, faltante.Estado);
        Assert.Equal(20m, await ValorPedidoAsync(m, faltante));
        await AprobarAsync(m, faltante);
        var solicitud = Guid.Parse(faltante.Propiedad("solicitudId")!);
        Assert.Equal("core.autorizacion.no_valida", (await e.CorteAsync(m.Cajero, turno, 1, 120m, autorizacion: solicitud)).Codigo);

        // Tampoco sirve en el turno de otra persona, aunque la diferencia sea la misma.
        Assert.Equal("core.autorizacion.no_valida", (await e.CorteAsync(m.Otro, turnoAjeno, 1, 80m, autorizacion: solicitud)).Codigo);
        Assert.Equal("abierto", (await e.ObtenerAsync("/api/v1/pos/turnos/actual", m.Otro)).Propiedad("estado"));

        // Mismo valor absoluto, otra forma de pago: efectivo −10 y tarjeta +10 no es efectivo +10 y tarjeta −10.
        await e.PagoAsync(turnoAjeno, "tarjeta", 50m);
        var cruzada = await e.CorteAsync(m.Otro, turnoAjeno, 1, 90m, 60m);
        Assert.Equal(HttpStatusCode.PreconditionRequired, cruzada.Estado);
        await AprobarAsync(m, cruzada);
        var invertida = await e.CorteAsync(m.Otro, turnoAjeno, 1, 110m, 40m, autorizacion: Guid.Parse(cruzada.Propiedad("solicitudId")!));
        Assert.Equal("core.autorizacion.no_valida", invertida.Codigo);
        Assert.Equal(HttpStatusCode.Created, (await e.CorteAsync(m.Otro, turnoAjeno, 1, 90m, 60m, autorizacion: Guid.Parse(cruzada.Propiedad("solicitudId")!))).Estado);

        // Y la propia sí sirve para lo que se autorizó.
        Assert.Equal(HttpStatusCode.Created, (await e.CorteAsync(m.Cajero, turno, 1, 80m, autorizacion: solicitud)).Estado);
    }

    [Fact(Timeout = 240_000)]
    public async Task BR_POS_003_una_autorizacion_ya_usada_no_sirve_de_nuevo_al_reabrir_y_las_declaraciones_cuentan_desde_la_reapertura()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var turno = await e.TurnoAsync(m.Cajero, m.Caja, 100m);
        var pide = await e.CorteAsync(m.Cajero, turno, 1, 80m);
        await AprobarAsync(m, pide);
        var solicitud = Guid.Parse(pide.Propiedad("solicitudId")!);
        var cierre = await e.CorteAsync(m.Cajero, turno, 1, 80m, autorizacion: solicitud);
        Assert.Equal(HttpStatusCode.Created, cierre.Estado);
        Assert.Equal(2, cierre.Cuerpo.GetProperty("corte").GetProperty("declaraciones").GetInt32());

        Assert.Equal(HttpStatusCode.OK, (await e.PublicarAsync($"/api/v1/pos/turnos/{turno}/reabrir", m.Supervisor, new { motivo = "Faltó contar un fajo", version = 2 })).Estado);

        // La misma autorización, con la misma diferencia, ya se consumió: se rechaza y el turno sigue abierto.
        var segundoUso = await e.CorteAsync(m.Cajero, turno, 3, 80m, autorizacion: solicitud);
        Assert.NotEqual(HttpStatusCode.Created, segundoUso.Estado);
        Assert.Equal("core.autorizacion.no_valida", segundoUso.Codigo);
        Assert.Equal("abierto", (await e.ObtenerAsync("/api/v1/pos/turnos/actual", m.Cajero)).Propiedad("estado"));
        Assert.Equal(0, await e.ContarAsync("pos_corte", "tipo = 'corte' AND estado = 'vigente'"));

        // Con la cuenta bien, la declaración es la primera desde la reapertura.
        var bien = await e.CorteAsync(m.Cajero, turno, 3, 100m);
        Assert.Equal(HttpStatusCode.Created, bien.Estado);
        Assert.Equal(1, bien.Cuerpo.GetProperty("corte").GetProperty("declaraciones").GetInt32());
    }

    [Fact(Timeout = 240_000)]
    public async Task BR_POS_003_un_corte_repetido_solo_lo_recibe_de_vuelta_quien_lo_hizo_en_ese_turno_y_para_los_demas_no_existe()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var turno = await e.TurnoAsync(m.Cajero, m.Caja, 100m);
        var corteId = Guid.CreateVersion7();
        Assert.Equal(HttpStatusCode.Created, (await e.CorteAsync(m.Cajero, turno, 1, 100m, corteId: corteId)).Estado);

        var turnoDeOtro = await e.TurnoAsync(m.Otro, m.Caja, 5m);
        var ajeno = await e.CorteAsync(m.Otro, turnoDeOtro, 1, 5m, corteId: corteId);
        Assert.Equal(HttpStatusCode.NotFound, ajeno.Estado);
        Assert.DoesNotContain("esperado", ajeno.Texto, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(HttpStatusCode.NotFound, (await e.CorteAsync(m.Supervisor, turno, 2, 100m, corteId: corteId)).Estado);
        Assert.Equal(HttpStatusCode.NotFound, (await e.CorteAsync(m.Cajero, turnoDeOtro, 1, 100m, corteId: corteId)).Estado);
        Assert.Equal("pos.corte.ya_registrado", (await e.CorteAsync(m.Cajero, turno, 1, 100m, corteId: corteId)).Codigo);
    }

    [Fact(Timeout = 240_000)]
    public async Task BR_POS_001_el_fondo_y_los_movimientos_van_a_la_forma_de_efectivo_activa_y_sin_ninguna_activa_no_desaparecen()
    {
        var m = await PrepararAsync();
        using var e = m.E;
        // IT-062: una forma en efectivo inactiva, aunque su clave sea la menor, no se queda con el fondo.
        Assert.Equal(HttpStatusCode.Created, (await e.PublicarAsync("/api/v1/core/catalogos/formas-pago", m.Admin, new { clave = "aaa-baja", descripcion = "Efectivo dado de baja", tipo = "efectivo", requiereReferencia = false })).Estado);
        await e.EjecutarAsync("UPDATE core_forma_pago SET activo = 0 WHERE clave = 'aaa-baja'");
        var turno = await e.TurnoAsync(m.Cajero, m.Caja, 100m);
        Assert.Equal(HttpStatusCode.Created, (await e.MovimientoAsync(m.Cajero, turno, "entrada", 10m, m.Motivo)).Estado);
        await e.PagoAsync(turno, "efectivo", 50m);
        decimal Esperado(RespuestaHttp r, string forma) => r.Cuerpo.GetProperty("resumen").GetProperty("esperado").Importe(forma);
        Assert.Equal(160m, Esperado(await e.ObtenerAsync($"/api/v1/pos/turnos/{turno}", m.Supervisor), "efectivo"));

        // La única activa se desactiva con el turno abierto: el fondo y los movimientos no desaparecen.
        await e.EjecutarAsync("UPDATE core_forma_pago SET activo = 0 WHERE clave = 'efectivo'");
        Assert.Equal("pos.movimiento.excede_efectivo", (await e.MovimientoAsync(m.Cajero, turno, "retiro", 160.01m, m.Motivo)).Codigo);

        // Con dos activas, el fondo y los movimientos van a la de clave menor; la otra solo suma sus pagos.
        await e.EjecutarAsync("UPDATE core_forma_pago SET activo = 1 WHERE clave = 'efectivo'");
        Assert.Equal(HttpStatusCode.Created, (await e.PublicarAsync("/api/v1/core/catalogos/formas-pago", m.Admin, new { clave = "efectivo2", descripcion = "Efectivo dos", tipo = "efectivo", requiereReferencia = false })).Estado);
        await e.PagoAsync(turno, "efectivo2", 7m);
        var vista = await e.ObtenerAsync($"/api/v1/pos/turnos/{turno}", m.Supervisor);
        Assert.Equal((160m, 7m), (Esperado(vista, "efectivo"), Esperado(vista, "efectivo2")));

        // La de clave menor se desactiva y queda otra activa: el fondo y los movimientos pasan a la activa, sin perder un centavo.
        await e.EjecutarAsync("UPDATE core_forma_pago SET activo = 0 WHERE clave = 'efectivo'");
        vista = await e.ObtenerAsync($"/api/v1/pos/turnos/{turno}", m.Supervisor);
        Assert.Equal((50m, 117m), (Esperado(vista, "efectivo"), Esperado(vista, "efectivo2")));
    }
}
