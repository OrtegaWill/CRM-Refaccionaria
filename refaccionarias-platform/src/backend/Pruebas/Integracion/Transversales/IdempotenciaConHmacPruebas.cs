using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using Plataforma.Compartido;
using Plataforma.Compartido.Migraciones;
using Plataforma.Compartido.Modulos;
using Plataforma.Core.Contratos;
using Plataforma.Fiscal.Aplicacion;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Taller;
using Plataforma.Pruebas.Integracion.Ventas;
using Plataforma.Sincronizacion.Contratos;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Transversales;

/// <summary>
/// IT-450 (DEC-252; SPEC-CORE-002 §6.3, ADR-011): la idempotencia guarda un HMAC del cuerpo con una llave derivada de la llave maestra del servidor (versión 2), reconoce
/// las filas legadas de SHA-256 (versión 1) hasta que vencen y, sin llave, no ejecuta una repetición que no puede verificar. De extremo a extremo en VEN y TAL.
/// La llave maestra de la prueba se crea al azar en una carpeta temporal y se pone en la configuración del anfitrión ya levantado (se lee en cada petición).
/// </summary>
public sealed class IdempotenciaConHmacPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    private static string NuevaLlaveMaestra()
    {
        var ruta = Path.Combine(Directory.CreateTempSubdirectory("it450-").FullName, "llave-de-prueba");
        ProtectorDeSecretos.CrearArchivoDeLlave(ruta);
        return ruta;
    }

    private static void PonerLlave(EscenarioDeSesion e, string? ruta) =>
        e.Servicios.GetRequiredService<IConfiguration>()[ProtectorDeSecretos.ClaveDeConfiguracion] = ruta ?? string.Empty;

    /// <summary>HMAC esperado, calculado aquí: HKDF-SHA256 de la llave maestra con «plataforma|core.idempotencia.v2» y HMAC-SHA256 del mensaje.</summary>
    private static byte[] HmacEsperado(string rutaDeLlave, Guid usuario, string ruta, byte[] cuerpo)
    {
        var llave = HKDF.DeriveKey(HashAlgorithmName.SHA256, File.ReadAllBytes(rutaDeLlave), 32, [], Encoding.UTF8.GetBytes("plataforma|core.idempotencia.v2"));
        byte[] mensaje = [.. Encoding.UTF8.GetBytes("core.idempotencia.v2"), 0, .. usuario.ToByteArray(), 0, .. Encoding.UTF8.GetBytes(ruta), 0, (byte)'\n', .. cuerpo];
        return HMACSHA256.HashData(llave, mensaje);
    }

    private static async Task<(Guid Usuario, byte Version, byte[] Resumen)> FilaAsync(EscenarioDeSesion e, string clave)
    {
        await using var conexion = new MySqlConnection(e.Cadena);
        await conexion.OpenAsync();
        await using var comando = new MySqlCommand("SELECT BIN_TO_UUID(usuario_id), version_resumen, resumen_cuerpo FROM core_idempotencia WHERE clave = @c", conexion);
        _ = comando.Parameters.AddWithValue("@c", clave);
        await using var lector = await comando.ExecuteReaderAsync();
        Assert.True(await lector.ReadAsync(), "No hay fila de idempotencia para " + clave);
        return (Guid.Parse(lector.GetString(0)), lector.GetByte(1), (byte[])lector[2]);
    }

    private static bool Repetida(RespuestaHttp r) => r.Original.Headers.TryGetValues("Idempotency-Replayed", out var v) && v.Contains("true");

    [Fact(Timeout = 240_000)]
    public async Task CP_450_4_6_7_venta_con_hmac_repite_rechaza_otro_cuerpo_reconoce_la_fila_legada_y_sin_llave_no_ejecuta()
    {
        using var e = await EscenarioVentas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var t = await e.TiendaAsync();
        var producto = await e.ProductoAsync(t, "HMAC-1", 100m, existencia: 10m);
        var llave = NuevaLlaveMaestra();
        PonerLlave(e, llave);
        LineaDePrueba[] lineas = [new(producto, 2m)];
        var documentoId = EscenarioVentas.NuevoId();

        // CP-450-4: la fila queda en la versión 2 con el HMAC esperado; repetir devuelve lo guardado; otro cuerpo, 422.
        var primera = await e.VenderAsync(t.Admin, documentoId, lineas, 200m, clave: "hmac-venta");
        Assert.True(primera.Estado == HttpStatusCode.Created, primera.Texto);
        var (usuario, version, resumen) = await FilaAsync(e, "hmac-venta");
        Assert.Equal(2, version);
        var cuerpo = JsonSerializer.SerializeToUtf8Bytes(EscenarioVentas.CuerpoDeVenta(documentoId, lineas, 200m), Web);
        Assert.Equal(HmacEsperado(llave, usuario, "POST /api/v1/ven/documentos", cuerpo), resumen);
        Assert.NotEqual(SHA256.HashData([(byte)'\n', .. cuerpo]), resumen);

        var repetida = await e.VenderAsync(t.Admin, documentoId, lineas, 200m, clave: "hmac-venta");
        Assert.Equal((HttpStatusCode.Created, primera.Texto, true), (repetida.Estado, repetida.Texto, Repetida(repetida)));
        var otroCuerpo = await e.VenderAsync(t.Admin, documentoId, lineas, 200m, clave: "hmac-venta", observaciones: "otra");
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "core.idempotencia.cuerpo_distinto"), (otroCuerpo.Estado, otroCuerpo.Codigo));
        Assert.Equal(1, await e.ContarAsync("ven_documento"));

        // CP-450-6: una fila legada (versión 1, SHA-256) sigue reconociéndose con el servidor ya con llave: no se ejecuta ni se da un 422 falso.
        var legadoId = EscenarioVentas.NuevoId();
        var cuerpoLegado = JsonSerializer.SerializeToUtf8Bytes(EscenarioVentas.CuerpoDeVenta(legadoId, lineas, 200m), Web);
        await e.EjecutarAsync(
            "INSERT INTO core_idempotencia (id, usuario_id, ruta, clave, resumen_cuerpo, version_resumen, estado_http, tipo_contenido, respuesta, creado_en, vence_en) VALUES "
            + $"(UUID_TO_BIN(UUID()), UUID_TO_BIN('{usuario}'), 'POST /api/v1/ven/documentos', 'legada', 0x{Convert.ToHexString(SHA256.HashData([(byte)'\n', .. cuerpoLegado]))}, 1, 201, "
            + "'application/json', '{\"legada\":true}', UTC_TIMESTAMP(3), UTC_TIMESTAMP(3) + INTERVAL 1 HOUR)");
        var legada = await e.VenderAsync(t.Admin, legadoId, lineas, 200m, clave: "legada");
        Assert.Equal((HttpStatusCode.Created, "{\"legada\":true}", true), (legada.Estado, legada.Texto, Repetida(legada)));
        var legadaOtroCuerpo = await e.VenderAsync(t.Admin, legadoId, lineas, 200m, clave: "legada", observaciones: "otra");
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "core.idempotencia.cuerpo_distinto"), (legadaOtroCuerpo.Estado, legadaOtroCuerpo.Codigo));
        Assert.Equal(1, await e.ContarAsync("ven_documento"));

        // CP-450-7: sin la llave, una fila de la versión 2 no se puede verificar: 503 sin ejecutar nada. Con la llave de vuelta, la repetición vuelve a funcionar.
        PonerLlave(e, null);
        var sinLlave = await e.VenderAsync(t.Admin, documentoId, lineas, 200m, clave: "hmac-venta");
        Assert.Equal((HttpStatusCode.ServiceUnavailable, "core.idempotencia.llave_no_disponible"), (sinLlave.Estado, sinLlave.Codigo));
        Assert.Equal(1, await e.ContarAsync("ven_documento"));
        PonerLlave(e, llave);
        var deVuelta = await e.VenderAsync(t.Admin, documentoId, lineas, 200m, clave: "hmac-venta");
        Assert.Equal((HttpStatusCode.Created, primera.Texto, true), (deVuelta.Estado, deVuelta.Texto, Repetida(deVuelta)));
    }

    [Fact(Timeout = 240_000)]
    public async Task CP_450_5_8_orden_de_taller_sin_llave_guarda_la_version_legada_y_con_llave_el_hmac_sin_duplicar()
    {
        using var e = await EscenarioTaller.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var m = await EscenarioTaller.MundoAsync(e);
        var cuerpo = EscenarioTaller.Apertura(m.Cliente, m.Unidad);

        // CP-450-8: sin llave maestra la fila nueva queda en la versión 1 y la idempotencia sigue funcionando.
        PonerLlave(e, null);
        var sinLlave = await m.AbrirAsync(cuerpo, clave: "orden-legada");
        Assert.True(sinLlave.Estado == HttpStatusCode.Created, sinLlave.Texto);
        Assert.Equal(1, (await FilaAsync(e, "orden-legada")).Version);
        var sinLlaveRepetida = await m.AbrirAsync(cuerpo, clave: "orden-legada");
        Assert.Equal((HttpStatusCode.Created, sinLlave.Texto, true), (sinLlaveRepetida.Estado, sinLlaveRepetida.Texto, Repetida(sinLlaveRepetida)));

        // La fila legada se sigue reconociendo cuando el servidor ya tiene llave (CP-450-6 en TAL).
        var llave = NuevaLlaveMaestra();
        PonerLlave(e, llave);
        var legadaConLlave = await m.AbrirAsync(cuerpo, clave: "orden-legada");
        Assert.Equal((HttpStatusCode.Created, sinLlave.Texto, true), (legadaConLlave.Estado, legadaConLlave.Texto, Repetida(legadaConLlave)));

        // CP-450-5: con llave, la orden nueva (otra unidad) guarda el HMAC esperado; repetir no abre otra orden; otro cuerpo, 422.
        var (_, otraUnidad) = await m.OtraUnidadAsync("ECO-2");
        cuerpo = EscenarioTaller.Apertura(m.Cliente, otraUnidad);
        var primera = await m.AbrirAsync(cuerpo, clave: "orden-hmac");
        Assert.True(primera.Estado == HttpStatusCode.Created, primera.Texto);
        var (usuario, version, resumen) = await FilaAsync(e, "orden-hmac");
        Assert.Equal(2, version);
        Assert.Equal(HmacEsperado(llave, usuario, "POST " + EscenarioTaller.Ruta, JsonSerializer.SerializeToUtf8Bytes(cuerpo, Web)), resumen);
        var repetida = await m.AbrirAsync(cuerpo, clave: "orden-hmac");
        Assert.Equal((HttpStatusCode.Created, primera.Texto, true), (repetida.Estado, repetida.Texto, Repetida(repetida)));
        var otro = new Dictionary<string, object?>(cuerpo) { ["motivoIngreso"] = "otro motivo de la prueba" };
        var otroCuerpo = await m.AbrirAsync(otro, clave: "orden-hmac");
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "core.idempotencia.cuerpo_distinto"), (otroCuerpo.Estado, otroCuerpo.Codigo));
        Assert.Equal(2, await e.ContarAsync("tal_orden"));
    }

    [Fact(Timeout = 120_000)]
    public async Task CP_450_9_la_migracion_deja_en_version_1_las_filas_que_ya_existian_y_no_admite_la_version_0()
    {
        var cadena = await MySql.CrearBaseVaciaAsync();
        ModuloDeclaracion[] modulos = [DeclaracionCore.Declaracion, DeclaracionSincronizacion.Declaracion];
        var anterior = Directory.CreateTempSubdirectory("it450-anterior-").FullName;
        foreach (var modulo in new[] { "core", "syn" })
        {
            _ = Directory.CreateDirectory(Path.Combine(anterior, modulo));
            foreach (var guion in Directory.EnumerateFiles(Path.Combine(RutaDeMigracionesDelProducto, modulo), "*.sql")
                .Where(g => modulo != "core" || string.CompareOrdinal(Path.GetFileName(g), "0019_") < 0))
            {
                File.Copy(guion, Path.Combine(anterior, modulo, Path.GetFileName(guion)));
            }
        }

        _ = await new EjecutorMigraciones(cadena, anterior, new RelojSistema()).EjecutarAsync(modulos);
        await EjecutarAsync(cadena,
            "INSERT INTO core_idempotencia (id, usuario_id, ruta, clave, resumen_cuerpo, estado_http, creado_en, vence_en) VALUES "
            + "(UUID_TO_BIN(UUID()), UUID_TO_BIN(UUID()), 'POST /x', 'previa', REPEAT(0x01, 32), 201, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3) + INTERVAL 1 HOUR)");

        var aplicadas = await new EjecutorMigraciones(cadena, RutaDeMigracionesDelProducto, new RelojSistema()).EjecutarAsync(modulos);

        Assert.Contains("core:0019", aplicadas);
        await using var conexion = new MySqlConnection(cadena);
        await conexion.OpenAsync();
        Assert.Equal(1, Convert.ToInt32(await new MySqlCommand("SELECT version_resumen FROM core_idempotencia WHERE clave = 'previa'", conexion).ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture));
        _ = await Assert.ThrowsAsync<MySqlException>(() => EjecutarAsync(cadena,
            "INSERT INTO core_idempotencia (id, usuario_id, ruta, clave, resumen_cuerpo, version_resumen, creado_en, vence_en) VALUES "
            + "(UUID_TO_BIN(UUID()), UUID_TO_BIN(UUID()), 'POST /x', 'cero', REPEAT(0x01, 32), 0, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3))"));
    }

    [Fact]
    public void CP_450_2b_las_comparaciones_de_resumenes_son_de_tiempo_constante()
    {
        var carpeta = Path.Combine(RaizDelRepositorio.Raiz(), "src", "backend", "Anfitrion.Sucursal", "Idempotencia");
        var filtro = File.ReadAllText(Path.Combine(carpeta, "IdempotenciaMiddleware.cs"));
        var resumen = File.ReadAllText(Path.Combine(carpeta, "ResumenDePeticion.cs"));

        Assert.Contains("CryptographicOperations.FixedTimeEquals(", resumen, StringComparison.Ordinal);
        Assert.Contains("ResumenDePeticion.Coinciden(previa.Resumen, resumen)", filtro, StringComparison.Ordinal);
        Assert.DoesNotContain("SequenceEqual", filtro + resumen, StringComparison.Ordinal);
    }

    private static async Task EjecutarAsync(string cadena, string sql)
    {
        await using var conexion = new MySqlConnection(cadena);
        await conexion.OpenAsync();
        _ = await new MySqlCommand(sql, conexion).ExecuteNonQueryAsync();
    }
}
