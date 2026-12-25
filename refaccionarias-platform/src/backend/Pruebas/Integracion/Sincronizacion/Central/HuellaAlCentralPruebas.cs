using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Sincronizacion.Aplicacion;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Sincronizacion.Central;

/// <summary>
/// IT-857 (SPEC-SYN-001 §7; ADR-018 decisiones 1, 2 y 7; DEC-276): la huella del equipo viaja al central en <c>syn.pc.actualizada</c> por suspender, reenvío y línea base;
/// una huella repetida va a revisión y solo viaja lo permitido. Como la activación por huella es de IT-844, la prueba prepara la PC en la base de la sucursal.
/// Literales propios (L4): la huella se compara byte a byte (<c>HEX</c>) contra los valores escritos aquí. Datos ficticios.
/// </summary>
public sealed class HuellaAlCentralPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Tipo = "syn.pc.actualizada";
    private const string HuellaA = "A1B2C3D4E5F60718293A4B5C6D7E8F90A1B2C3D4E5F60718293A4B5C6D7E8F90";
    private const string HuellaB = "0F1E2D3C4B5A69788796A5B4C3D2E1F00F1E2D3C4B5A69788796A5B4C3D2E1F0";
    private const string HuellaC = "5566778899AABBCCDDEEFF00112233445566778899AABBCCDDEEFF0011223344";

    private static string Bin(Guid id) => $"UUID_TO_BIN('{id}')";

    private static string Base64(string hex) => Convert.ToBase64String(Convert.FromHexString(hex));

    private static Task<SucursalEnlazada> EnlazadaAsync(MySqlDesechable mysql, string ruta) => SucursalEnlazada.CrearAsync(mysql, ruta);

    private static async Task<string?> HuellaEnCentralAsync(SucursalEnlazada e, Guid id) =>
        Convert.ToString(await e.Central.EscalarAsync($"SELECT HEX(huella) FROM syn_dispositivo WHERE id = {Bin(id)}"), System.Globalization.CultureInfo.InvariantCulture);

    private static async Task VueltaCompletaAsync(SucursalEnlazada e)
    {
        Assert.Equal(VueltaDelEnlace.Enviada, await e.VueltaAsync());
        var vuelta = await e.Central.AplicarAsync(EscenarioDeSesion.SucursalId);
        Assert.Equal(0, vuelta.Detenidas);
    }

    /// <summary>Una PC activa con clave que ya llegó al central; después la deja solo con huella en la sucursal (sin clave, protección tpm).</summary>
    private static async Task<(string Token, Guid Id)> PcDeLaSucursalAsync(SucursalEnlazada e, string nombre)
    {
        var token = await e.Sucursal.AdministradorAsync();
        using var pc = await e.Sucursal.NuevaPcActivaAsync(token, nombre);
        await VueltaCompletaAsync(e);
        return (token, pc.Id);
    }

    private static Task SoloConHuellaAsync(SucursalEnlazada e, Guid id, string hex) => e.Sucursal.EjecutarAsync(
        $"UPDATE syn_dispositivo SET clave_publica = NULL, huella = UNHEX('{hex}'), proteccion = 'tpm' WHERE id = {Bin(id)}");

    private static async Task AccionAsync(SucursalEnlazada e, string token, Guid id, string accion) =>
        Assert.Equal(HttpStatusCode.OK, (await e.Sucursal.EnviarAsync(
            HttpMethod.Post, $"/api/v1/syn/dispositivos/{id}/{accion}", token, new { }, EscenarioDeSesion.LaDeDesarrollo)).Estado);

    private static async Task<ResultadoDeAplicacion> AplicarAsync(SucursalEnlazada e, string cuerpo)
    {
        await using var alcance = e.Central.Servicios.CreateAsyncScope();
        var p = alcance.ServiceProvider;
        var resultado = await p.GetRequiredService<IConexionOperacion>().EjecutarAsync(
            async ct => Resultado.Correcto(await p.GetServices<IAplicadorDeEvento>().OfType<AplicadorDePcs>().Single().AplicarAsync(
                new SobreDeEvento(Guid.NewGuid(), Tipo, 1, EscenarioDeSesion.OrganizacionId, EscenarioDeSesion.EmpresaId, EscenarioDeSesion.SucursalId,
                    null, null, Guid.NewGuid(), 1, 99, DateTimeOffset.UtcNow, cuerpo), ct)), CancellationToken.None);
        return resultado.Valor;
    }

    private static Task<ResultadoDeAplicacion> AplicarAsync(SucursalEnlazada e, Guid id, string estado, string? huellaHex, int version, string nombre = "caja-857", byte[]? huella = null) =>
        AplicarAsync(e, PcsEnElCentral.Serializar(new PcReplicada(
            id, EscenarioDeSesion.EmpresaId, EscenarioDeSesion.SucursalId, nombre, "caja", estado, null, DateTimeOffset.UtcNow, version,
            huella ?? (huellaHex is null ? null : Convert.FromHexString(huellaHex)))));

    private static Task EnCentralAsync(SucursalEnlazada e, Guid id, string estado, string hex, string nombre) => e.Central.EjecutarSqlAsync(
        "INSERT INTO syn_dispositivo (id, empresa_id, sucursal_id, nombre, tipo, estado, clave_publica, huella, activada_en, creado_en, version) "
        + $"VALUES ({Bin(id)}, {Bin(EscenarioDeSesion.EmpresaId)}, {Bin(EscenarioDeSesion.SucursalId)}, '{nombre}', 'caja', '{estado}', NULL, UNHEX('{hex}'), UTC_TIMESTAMP(3), UTC_TIMESTAMP(3), 1)");

    private static Guid Pc(int n) => Guid.Parse("00000000-0000-7000-8000-" + (0x857000 + n).ToString("x12", System.Globalization.CultureInfo.InvariantCulture));

    [Fact(Timeout = 300_000)]
    public async Task IT857_1_una_PC_solo_con_huella_llega_al_central_sin_clave_y_con_la_huella_exacta()
    {
        await using var e = await EnlazadaAsync(MySql, RutaDeMigracionesDelProducto);
        var (token, id) = await PcDeLaSucursalAsync(e, "caja-857-1");

        // El central no la conoce (como una sucursal enlazada antes de esta ficha); la sucursal la deja solo con huella y la suspende.
        _ = await e.Central.EjecutarSqlAsync("DELETE FROM syn_dispositivo");
        await SoloConHuellaAsync(e, id, HuellaA);
        await AccionAsync(e, token, id, "suspender");
        await VueltaCompletaAsync(e);

        Assert.Equal(1, await e.EnCentralAsync($"SELECT COUNT(*) FROM syn_dispositivo WHERE id = {Bin(id)} AND estado = 'suspendida' AND clave_publica IS NULL AND proteccion IS NULL"));
        Assert.Equal(HuellaA, await HuellaEnCentralAsync(e, id));
        Assert.Equal(0, await e.EnCentralAsync("SELECT COUNT(*) FROM syn_revision"));
    }

    [Fact(Timeout = 300_000)]
    public async Task IT857_2_el_cambio_de_huella_de_una_PC_que_el_central_ya_tiene_se_aplica_por_el_UPDATE()
    {
        await using var e = await EnlazadaAsync(MySql, RutaDeMigracionesDelProducto);
        var (token, id) = await PcDeLaSucursalAsync(e, "caja-857-2");
        Assert.Equal(1, await e.EnCentralAsync($"SELECT COUNT(*) FROM syn_dispositivo WHERE id = {Bin(id)} AND huella IS NULL AND clave_publica IS NOT NULL"));

        await SoloConHuellaAsync(e, id, HuellaA);
        await AccionAsync(e, token, id, "suspender");
        await VueltaCompletaAsync(e);
        Assert.Equal(HuellaA, await HuellaEnCentralAsync(e, id));

        // Versión mayor con la huella B.
        await e.Sucursal.EjecutarAsync($"UPDATE syn_dispositivo SET huella = UNHEX('{HuellaB}') WHERE id = {Bin(id)}");
        await AccionAsync(e, token, id, "reactivar");
        await VueltaCompletaAsync(e);

        Assert.Equal(HuellaB, await HuellaEnCentralAsync(e, id));
        Assert.Equal(1, await e.EnCentralAsync($"SELECT COUNT(*) FROM syn_dispositivo WHERE id = {Bin(id)} AND estado = 'activa' AND clave_publica IS NULL"));
    }

    [Fact(Timeout = 300_000)]
    public async Task IT857_3_el_reenvio_publica_la_PC_con_su_huella_y_el_central_la_guarda()
    {
        await using var e = await EnlazadaAsync(MySql, RutaDeMigracionesDelProducto);
        var (_, id) = await PcDeLaSucursalAsync(e, "caja-857-3");
        await SoloConHuellaAsync(e, id, HuellaA);
        _ = await e.Central.EjecutarSqlAsync("DELETE FROM syn_dispositivo");

        Assert.Equal(VueltaDeReenvio.Reenviadas, await e.EnAlcanceAsync(p => p.GetRequiredService<ReenviarPcs>().EjecutarAsync(CancellationToken.None)));
        await VueltaCompletaAsync(e);

        Assert.Equal(HuellaA, await HuellaEnCentralAsync(e, id));
        Assert.Equal(1, await e.EnCentralAsync($"SELECT COUNT(*) FROM syn_dispositivo WHERE id = {Bin(id)} AND estado = 'activa' AND clave_publica IS NULL"));
    }

    [Fact(Timeout = 300_000)]
    public async Task IT857_4_la_linea_base_lleva_la_huella_en_base64_y_al_cargarse_en_el_central_deja_la_misma()
    {
        await using var e = await EnlazadaAsync(MySql, RutaDeMigracionesDelProducto);
        var (_, id) = await PcDeLaSucursalAsync(e, "caja-857-4");
        await SoloConHuellaAsync(e, id, HuellaA);
        _ = await e.Central.EjecutarSqlAsync("DELETE FROM syn_dispositivo");

        var bloque = await e.EnAlcanceAsync(async p =>
        {
            var exportador = p.GetServices<IExportadorDeLineaBase>().OfType<ExportadorDeLineaBaseDePcs>().Single();
            var bloques = new List<BloqueDeLineaBase>();
            await foreach (var b in exportador.ExportarAsync(EscenarioDeSesion.EmpresaId, EscenarioDeSesion.SucursalId, CancellationToken.None))
            {
                bloques.Add(b);
            }

            return bloques.Single();
        });
        using var documento = JsonDocument.Parse(bloque.Contenido);
        var delBloque = documento.RootElement.GetProperty("pcs").EnumerateArray().Single(p => p.GetProperty("id").GetGuid() == id);
        Assert.Equal(Base64(HuellaA), delBloque.GetProperty("huella").GetString());

        await CargarBloqueAsync(e, bloque);

        Assert.Equal(HuellaA, await HuellaEnCentralAsync(e, id));
    }

    private static async Task CargarBloqueAsync(SucursalEnlazada e, BloqueDeLineaBase bloque)
    {
        await using var alcance = e.Central.Servicios.CreateAsyncScope();
        var p = alcance.ServiceProvider;
        var exportador = p.GetServices<IExportadorDeLineaBase>().OfType<ExportadorDeLineaBaseDePcs>().Single();
        _ = await p.GetRequiredService<IConexionOperacion>().EjecutarAsync(async ct =>
        {
            await exportador.CargarAsync(bloque, new ContextoDeCarga(EscenarioDeSesion.OrganizacionId, EscenarioDeSesion.EmpresaId, EscenarioDeSesion.SucursalId), ct);
            return Resultado.Correcto();
        }, CancellationToken.None);
    }

    [Fact(Timeout = 300_000)]
    public async Task IT857_5_un_evento_viejo_sin_la_propiedad_huella_se_aplica_como_hoy_con_huella_nula()
    {
        await using var e = await EnlazadaAsync(MySql, RutaDeMigracionesDelProducto);
        var id = Pc(5);
        var viejo = "{\"id\":\"" + id + "\",\"empresaId\":\"" + EscenarioDeSesion.EmpresaId + "\",\"sucursalId\":\"" + EscenarioDeSesion.SucursalId
            + "\",\"nombre\":\"caja-vieja-857\",\"tipo\":\"caja\",\"estado\":\"activa\",\"clavePublica\":\"clave-ficticia\",\"activadaEn\":\"2026-12-24T10:00:00+00:00\",\"version\":2}";

        var resultado = await AplicarAsync(e, viejo);

        Assert.Equal(TipoDeAplicacion.Aplicado, resultado.Tipo);
        Assert.Equal(1, await e.EnCentralAsync($"SELECT COUNT(*) FROM syn_dispositivo WHERE id = {Bin(id)} AND estado = 'activa' AND clave_publica = 'clave-ficticia' AND huella IS NULL AND version = 2"));
    }

    [Fact(Timeout = 300_000)]
    public async Task IT857_6_una_huella_repetida_va_a_revision_sin_escribir_y_la_de_una_revocada_si_se_aplica()
    {
        await using var e = await EnlazadaAsync(MySql, RutaDeMigracionesDelProducto);
        var original = Pc(61);
        var otra = Pc(62);
        var ajena = Pc(63);
        await EnCentralAsync(e, original, "activa", HuellaA, "caja-original-857");
        await EnCentralAsync(e, ajena, "activa", HuellaC, "caja-ajena-857");

        // Camino INSERT: otra PC no revocada con la huella A.
        var nueva = await AplicarAsync(e, otra, "activa", HuellaA, 2, "caja-repetida-857");
        Assert.Equal(TipoDeAplicacion.Error, nueva.Tipo);
        Assert.Equal("syn.pc.huella_repetida", nueva.Detalle);
        Assert.Equal(2, await e.EnCentralAsync("SELECT COUNT(*) FROM syn_dispositivo"));
        Assert.Equal(0, await e.EnCentralAsync($"SELECT COUNT(*) FROM syn_dispositivo WHERE id = {Bin(otra)}"));
        Assert.Equal(1, await e.EnCentralAsync($"SELECT COUNT(*) FROM syn_dispositivo WHERE id = {Bin(original)} AND nombre = 'caja-original-857' AND estado = 'activa' AND version = 1"));
        Assert.Equal(HuellaA, await HuellaEnCentralAsync(e, original));

        // Camino UPDATE: una PC que el central ya tiene cambia a la huella A.
        var cambio = await AplicarAsync(e, ajena, "activa", HuellaA, 2, "caja-ajena-857");
        Assert.Equal("syn.pc.huella_repetida", cambio.Detalle);
        Assert.Equal(HuellaC, await HuellaEnCentralAsync(e, ajena));
        Assert.Equal(1, await e.EnCentralAsync($"SELECT COUNT(*) FROM syn_dispositivo WHERE id = {Bin(ajena)} AND version = 1"));

        // Una PC revocada con la misma huella sí se aplica: la revocada libera su huella (huella_vigente).
        var revocada = await AplicarAsync(e, otra, "revocada", HuellaA, 2, "caja-revocada-857");
        Assert.Equal(TipoDeAplicacion.Aplicado, revocada.Tipo);
        Assert.Equal(HuellaA, await HuellaEnCentralAsync(e, otra));
        Assert.Equal(3, await e.EnCentralAsync("SELECT COUNT(*) FROM syn_dispositivo"));
    }

    [Fact(Timeout = 300_000)]
    public async Task IT857_6b_en_la_linea_base_la_huella_repetida_se_rechaza_y_no_escribe_ninguna_PC_del_bloque()
    {
        await using var e = await EnlazadaAsync(MySql, RutaDeMigracionesDelProducto);
        var original = Pc(64);
        await EnCentralAsync(e, original, "activa", HuellaA, "caja-original-857");
        string Fila(Guid id, string huella) => PcsEnElCentral.Serializar(new PcReplicada(
            id, EscenarioDeSesion.EmpresaId, EscenarioDeSesion.SucursalId, "caja-bloque-857", "caja", "activa", null, DateTimeOffset.UtcNow, 2, Convert.FromHexString(huella)));

        // La primera PC del bloque es válida; la segunda choca con la huella de la original.
        var bloque = new BloqueDeLineaBase("syn", 1, "{\"formato\":1,\"pcs\":[" + Fila(Pc(65), HuellaB) + "," + Fila(Pc(66), HuellaA) + "]}");
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => CargarBloqueAsync(e, bloque));

        Assert.StartsWith("syn.linea_base.pc_rechazada", error.Message, StringComparison.Ordinal);
        Assert.Equal(1, await e.EnCentralAsync("SELECT COUNT(*) FROM syn_dispositivo"));
    }

    [Theory(Timeout = 300_000)]
    [InlineData(31)]
    [InlineData(33)]
    public async Task IT857_7_una_huella_de_longitud_distinta_de_32_se_rechaza_sin_escribir(int longitud)
    {
        await using var e = await EnlazadaAsync(MySql, RutaDeMigracionesDelProducto);
        var id = Pc(70 + longitud);
        var bytes = Convert.FromHexString(HuellaA + "00").AsSpan(0, longitud).ToArray();

        var resultado = await AplicarAsync(e, id, "activa", null, 2, huella: bytes);

        Assert.Equal(TipoDeAplicacion.Error, resultado.Tipo);
        Assert.Equal("syn.pc.cuerpo_no_valido", resultado.Detalle);
        Assert.Equal(0, await e.EnCentralAsync("SELECT COUNT(*) FROM syn_dispositivo"));
    }

    [Fact(Timeout = 300_000)]
    public async Task IT857_8_solo_viaja_lo_permitido_y_la_version_del_evento_sigue_siendo_1()
    {
        await using var e = await EnlazadaAsync(MySql, RutaDeMigracionesDelProducto);
        var (token, id) = await PcDeLaSucursalAsync(e, "caja-857-8");
        await SoloConHuellaAsync(e, id, HuellaA);
        await AccionAsync(e, token, id, "suspender");
        Assert.Equal(1, await e.EnSucursalAsync($"SELECT COUNT(*) FROM syn_dispositivo WHERE id = {Bin(id)} AND proteccion = 'tpm'"));

        var filtro = $"tipo = '{Tipo}' AND JSON_UNQUOTE(JSON_EXTRACT(cuerpo, '$.id')) = '{id}' AND JSON_UNQUOTE(JSON_EXTRACT(cuerpo, '$.estado')) = 'suspendida'";
        var cuerpo = await e.Sucursal.ConsultarEscalarAsync<string>($"SELECT cuerpo FROM syn_bandeja_salida WHERE {filtro} ORDER BY secuencia DESC LIMIT 1");
        Assert.Equal(1, await e.EnSucursalAsync($"SELECT version_tipo FROM syn_bandeja_salida WHERE {filtro} ORDER BY secuencia DESC LIMIT 1"));

        using var documento = JsonDocument.Parse(cuerpo);
        Assert.Equal(
            ["activadaEn", "clavePublica", "empresaId", "estado", "huella", "id", "nombre", "sucursalId", "tipo", "version"],
            documento.RootElement.EnumerateObject().Select(p => p.Name).OrderBy(n => n, StringComparer.Ordinal).ToArray());
        Assert.Equal(Base64(HuellaA), documento.RootElement.GetProperty("huella").GetString());
        Assert.Equal(JsonValueKind.Null, documento.RootElement.GetProperty("clavePublica").ValueKind);
    }

    [Theory(Timeout = 300_000)]
    [InlineData(31)]
    [InlineData(33)]
    public async Task IT857_9_la_linea_base_con_una_huella_de_31_o_33_bytes_rechaza_todo_el_bloque(int longitud)
    {
        await using var e = await EnlazadaAsync(MySql, RutaDeMigracionesDelProducto);
        string Fila(Guid id, byte[] huella) => PcsEnElCentral.Serializar(new PcReplicada(
            id, EscenarioDeSesion.EmpresaId, EscenarioDeSesion.SucursalId, "caja-bloque-" + id.ToString()[^3..], "caja", "activa", null, DateTimeOffset.UtcNow, 2, huella));
        var mala = Convert.FromHexString(HuellaA + "00").AsSpan(0, longitud).ToArray();

        // Primero una PC válida y después la de huella mal formada: ninguna debe quedar escrita.
        var bloque = new BloqueDeLineaBase("syn", 1, "{\"formato\":1,\"pcs\":[" + Fila(Pc(90), Convert.FromHexString(HuellaB)) + "," + Fila(Pc(91), mala) + "]}");
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => CargarBloqueAsync(e, bloque));

        Assert.StartsWith("syn.linea_base.pc_rechazada", error.Message, StringComparison.Ordinal);
        Assert.Equal(0, await e.EnCentralAsync("SELECT COUNT(*) FROM syn_dispositivo"));
    }

    [Fact(Timeout = 300_000)]
    public async Task IT857_10_la_violacion_1062_por_una_carrera_se_convierte_en_huella_repetida_sin_la_busqueda_previa()
    {
        await using var e = await EnlazadaAsync(MySql, RutaDeMigracionesDelProducto);
        var ganadora = Pc(100);
        var perdedora = Pc(101);

        // Otra conexión inserta la huella A y no confirma: la búsqueda previa de la aplicación (lectura consistente) no la ve y su INSERT espera el candado.
        await using var otra = new MySqlConnector.MySqlConnection(e.Central.Cadena);
        await otra.OpenAsync();
        await using var transaccion = await otra.BeginTransactionAsync();
        await using (var insertar = new MySqlConnector.MySqlCommand(
            "INSERT INTO syn_dispositivo (id, empresa_id, sucursal_id, nombre, tipo, estado, clave_publica, huella, activada_en, creado_en, version) "
            + $"VALUES ({Bin(ganadora)}, {Bin(EscenarioDeSesion.EmpresaId)}, {Bin(EscenarioDeSesion.SucursalId)}, 'caja-ganadora-857', 'caja', 'activa', NULL, UNHEX('{HuellaA}'), UTC_TIMESTAMP(3), UTC_TIMESTAMP(3), 1)",
            otra, transaccion))
        {
            _ = await insertar.ExecuteNonQueryAsync();
        }

        var aplicacion = AplicarAsync(e, perdedora, "activa", HuellaA, 2, "caja-perdedora-857");
        await Task.Delay(TimeSpan.FromSeconds(3));
        Assert.False(aplicacion.IsCompleted, "El INSERT debía esperar el candado de la otra conexión.");
        await transaccion.CommitAsync();

        // Se captura lo que sube: sin la conversión de la 1062 la violación llega como excepción, y eso debe fallar por aserción.
        ResultadoDeAplicacion? resultado = null;
        string? excepcion = null;
        try
        {
            resultado = await aplicacion;
        }
        catch (MySqlConnector.MySqlException ex)
        {
            excepcion = $"MySqlException {ex.ErrorCode}";
        }

        Assert.Null(excepcion);
        Assert.Equal(TipoDeAplicacion.Error, resultado?.Tipo);
        Assert.Equal("syn.pc.huella_repetida", resultado?.Detalle);
        Assert.Equal(1, await e.EnCentralAsync("SELECT COUNT(*) FROM syn_dispositivo"));
        Assert.Equal(0, await e.EnCentralAsync($"SELECT COUNT(*) FROM syn_dispositivo WHERE id = {Bin(perdedora)}"));
        Assert.Equal(HuellaA, await HuellaEnCentralAsync(e, ganadora));
    }
}
