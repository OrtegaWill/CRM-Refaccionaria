using System.Data;
using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using Plataforma.Automotriz.Aplicacion;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Automotriz;

/// <summary>
/// SPEC-AUT-001 §5.1 «Versiones del catálogo», carga en segundo plano (IT-048, parte 3c; DEC-116 punto 10, DEC-156): más de 5,000 filas dan 202 con avance, se aplican por lotes
/// y se retoman tras un paro sin repetir ni dejar a medias. El procesador de fondo se apaga con un intervalo largo para que cada prueba mande a mano. Todo dato es inventado.
/// </summary>
public sealed class CargaEnSegundoPlanoPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Ruta = "/api/v1/aut/versiones";

    private static IReadOnlyDictionary<string, string?> Ajustes(string intervalo = "3600", string? tope = null) => new Dictionary<string, string?>
    {
        ["Plataforma:Sesion:VidaAccesoMinutos"] = "600",
        ["Automotriz:Paquete:SegundosEntreRevisiones"] = intervalo,
        ["Automotriz:Paquete:FilasPorLote"] = "1000",
        ["Automotriz:Paquete:FilasEnSegundoPlano"] = tope,
    };

    private static byte[] Zip(params (string Nombre, string Texto)[] entradas)
    {
        using var memoria = new MemoryStream();
        using (var zip = new ZipArchive(memoria, ZipArchiveMode.Create, true))
        {
            foreach (var (nombre, texto) in entradas)
            {
                using var flujo = zip.CreateEntry(nombre).Open();
                flujo.Write(Encoding.UTF8.GetBytes(texto));
            }
        }

        return memoria.ToArray();
    }

    /// <summary>Solo marcas: <paramref name="filas"/> filas válidas, sin depender de nada.</summary>
    private static byte[] SoloMarcas(int filas)
    {
        var t = new StringBuilder("clave,nombre\n");
        for (var i = 0; i < filas; i++)
        {
            _ = t.Append("MARCA-").Append(i).Append(",Marca de prueba ").Append(i).Append('\n');
        }

        return Zip(("marcas.csv", t.ToString()));
    }

    /// <summary>100 modelos, 500 configuraciones, 11 partes y 5,500 aplicaciones: 6,112 filas con aplicaciones, que es lo que el cierre y el descarte deben deshacer.</summary>
    private static byte[] ConAplicaciones()
    {
        var modelos = new StringBuilder("marca,clave,nombre\n");
        var configs = new StringBuilder("marca,modelo,anio,motor,region\n");
        for (var m = 0; m < 100; m++)
        {
            _ = modelos.Append("MARCA-PRUEBA,MOD-").Append(m).Append(",Modelo de prueba ").Append(m).Append('\n');
            for (var a = 2010; a < 2015; a++)
            {
                _ = configs.Append("MARCA-PRUEBA,MOD-").Append(m).Append(',').Append(a).Append(",Motor de prueba A,MX\n");
            }
        }

        var partes = new StringBuilder("numero,tipoParte,marcaParte,descripcion\n");
        var apps = new StringBuilder("numeroParte,marca,modelo,anio,motor,region,posicion,lado,fuente,nota\n");
        for (var p = 0; p < 11; p++)
        {
            _ = partes.Append("PRB-").Append(1000 + p).Append(",TIPO-PRUEBA,,Parte de prueba\n");
            for (var m = 0; m < 100; m++)
            {
                for (var a = 2010; a < 2015; a++)
                {
                    _ = apps.Append("PRB-").Append(1000 + p).Append(",MARCA-PRUEBA,MOD-").Append(m).Append(',').Append(a).Append(",Motor de prueba A,MX,delantera,ambos,Fuente de prueba,\n");
                }
            }
        }

        return Zip(
            ("marcas.csv", "clave,nombre\nMARCA-PRUEBA,Marca de prueba\n"), ("modelos.csv", modelos.ToString()), ("configuraciones.csv", configs.ToString()),
            ("tiposParte.csv", "clave,nombre,nivel,padre,dependeDeMotor\nTIPO-PRUEBA,Tipo de prueba,tipo,,true\n"), ("partes.csv", partes.ToString()), ("aplicaciones.csv", apps.ToString()));
    }

    private static async Task<RespuestaHttp> CargarAsync(EscenarioDeSesion e, string token, int numero, byte[] zip)
    {
        using var contenido = new MultipartFormDataContent { { new ByteArrayContent(zip), "archivo", "paquete-de-prueba.zip" }, { new StringContent(numero.ToString(System.Globalization.CultureInfo.InvariantCulture)), "numero" } };
        using var peticion = new HttpRequestMessage(HttpMethod.Post, Ruta) { Content = contenido };
        peticion.Headers.Add("X-Dispositivo", EscenarioDeSesion.TokenDeDispositivo);
        peticion.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("N"));
        peticion.Headers.TryAddWithoutValidation("Authorization", "Bearer " + token);
        var respuesta = await e.Cliente.SendAsync(peticion);
        var texto = await respuesta.Content.ReadAsStringAsync();
        return new RespuestaHttp(respuesta.StatusCode, texto, texto.Length > 0 ? JsonElement.Parse(texto) : null, respuesta);
    }

    private static Task<bool> CorrerAsync(EscenarioDeSesion e, int? lotes = null) =>
        e.EnOperacionAsync(s => s.GetRequiredService<CargaEnSegundoPlano>().ProcesarSiguienteAsync(CancellationToken.None, lotes));

    [Fact(Timeout = 600_000)]
    public async Task AC_AUT_04_mas_de_5000_filas_dan_202_cargando_con_avance_se_aplican_por_lotes_y_quedan_validadas_sin_perder_nada()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, Ajustes());
        var admin = await e.AdminAutAsync();

        var r = await CargarAsync(e, admin, 1, SoloMarcas(5001));
        var segunda = await CargarAsync(e, admin, 2, SoloMarcas(10));
        var id = r.Cuerpo.GetProperty("id").GetString()!;

        Assert.Equal(HttpStatusCode.Accepted, r.Estado);
        Assert.Equal("cargando", r.Cuerpo.GetProperty("estado").GetString());
        Assert.Equal(0, r.Cuerpo.GetProperty("avance").GetInt32());
        Assert.Equal(5001, r.Cuerpo.GetProperty("totalFilas").GetInt32());
        Assert.Equal(0, await e.ContarAsync("aut_marca_vehiculo"));
        segunda.Es(HttpStatusCode.Conflict, "aut.version.pendiente");

        Assert.True(await CorrerAsync(e, 2));
        var medio = await e.ObtenerAsync($"{Ruta}/{id}", admin);
        Assert.Equal("cargando", medio.Cuerpo.GetProperty("estado").GetString());
        Assert.InRange(medio.Cuerpo.GetProperty("avance").GetInt32(), 1, 99);
        Assert.Equal(2000, medio.Cuerpo.GetProperty("filasProcesadas").GetInt32());
        Assert.Equal(2000, await e.ContarAsync("aut_marca_vehiculo"));
        (await e.ConClaveAsync(HttpMethod.Post, $"{Ruta}/{id}/activar", admin, new { version = medio.Cuerpo.GetProperty("version").GetInt32() }, "act-1")).Es(HttpStatusCode.Conflict, "aut.version.en_proceso");

        Assert.True(await CorrerAsync(e));
        var listo = await e.ObtenerAsync($"{Ruta}/{id}", admin);
        Assert.Equal("validada", listo.Cuerpo.GetProperty("estado").GetString());
        Assert.Equal(100, listo.Cuerpo.GetProperty("avance").GetInt32());
        Assert.Equal(5001, listo.Cuerpo.GetProperty("filasProcesadas").GetInt32());
        Assert.Equal(5001, listo.Cuerpo.GetProperty("resumen").GetProperty("marcas").GetProperty("creados").GetInt32());
        Assert.Equal(5001, await e.ContarAsync("aut_marca_vehiculo"));
        Assert.False(await CorrerAsync(e));
        Assert.Equal(1, await e.ContarAsync("aut_version_catalogo", "contenido IS NULL"));
    }

    [Fact(Timeout = 600_000)]
    public async Task BR_AUT_005_dos_procesadores_a_la_vez_sobre_una_carga_de_varios_lotes_dejan_los_mismos_datos_resumen_y_avance_que_uno_solo()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, Ajustes());
        var admin = await e.AdminAutAsync();
        var r = await CargarAsync(e, admin, 1, SoloMarcas(5001));
        var id = r.Cuerpo.GetProperty("id").GetString()!;
        Assert.Equal(HttpStatusCode.Accepted, r.Estado);

        var corridas = await Task.WhenAll(CorrerAsync(e), CorrerAsync(e));

        Assert.All(corridas, c => Assert.True(c));
        var listo = await e.ObtenerAsync($"{Ruta}/{id}", admin);
        Assert.Equal("validada", listo.Cuerpo.GetProperty("estado").GetString());
        Assert.Equal(100, listo.Cuerpo.GetProperty("avance").GetInt32());
        Assert.Equal(5001, listo.Cuerpo.GetProperty("filasProcesadas").GetInt32());
        var marcas = listo.Cuerpo.GetProperty("resumen").GetProperty("marcas");
        Assert.Equal(5001, marcas.GetProperty("creados").GetInt32());
        Assert.Equal(0, marcas.GetProperty("actualizados").GetInt32());
        Assert.Equal(0, marcas.GetProperty("sinCambio").GetInt32());
        Assert.Equal(0, marcas.GetProperty("retirados").GetInt32());
        Assert.Equal(5001, await e.ContarAsync("aut_marca_vehiculo"));
        Assert.Equal(1, await e.ContarAsync("aut_version_catalogo", "estado = 'validada' AND intentos = 0 AND contenido IS NULL"));
        Assert.Equal(1, await e.ContarAsync("core_bitacora", "entidad = 'aut_version_catalogo' AND accion = 'validar'"));
    }

    /// <summary>
    /// IT-065: reproduce sin azar el interbloqueo de la CI. Una tercera conexión retiene el cerrojo de versión hasta que los dos procesadores esperan por él; al
    /// soltarlo deben pasar en fila. Si el cerrojo se pide primero compartido y después exclusivo, los dos lo obtienen compartido y se interbloquean: uno pierde su
    /// lote y cuenta un intento.
    /// </summary>
    [Fact(Timeout = 120_000)]
    public async Task BR_AUT_005_dos_procesadores_que_esperan_el_mismo_cerrojo_pasan_en_fila_sin_interbloqueo_ni_intentos_perdidos()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, Ajustes());
        var admin = await e.AdminAutAsync();
        var r = await CargarAsync(e, admin, 1, SoloMarcas(5001));
        Assert.Equal(HttpStatusCode.Accepted, r.Estado);
        var id = r.Cuerpo.GetProperty("id").GetString()!;
        // El primer lote va antes: así los dos procesadores ya no validan y llegan al cerrojo enseguida, aun con el servidor cargado (la espera tiene tope en MySQL).
        Assert.True(await CorrerAsync(e, 1));
        var baseDeDatos = await e.ConsultarEscalarAsync<string>("SELECT DATABASE()");

        Task<bool[]> corridas;
        await using (var retiene = new MySqlConnection(e.Cadena))
        {
            await retiene.OpenAsync();
            await using var transaccion = await retiene.BeginTransactionAsync(IsolationLevel.ReadCommitted);
            await using (var tomar = new MySqlCommand("SELECT COUNT(*) FROM aut_cerrojo WHERE nombre = 'version' FOR UPDATE", retiene, transaccion))
            {
                Assert.Equal(1L, Convert.ToInt64(await tomar.ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture));
            }

            // Cada procesador se detiene tras un lote aplicado por él.
            corridas = Task.WhenAll(Task.Run(() => CorrerAsync(e, 1)), Task.Run(() => CorrerAsync(e, 1)));
            var esperando = 0L;
            for (var i = 0; i < 600 && esperando < 2; i++)
            {
                await Task.Delay(100);
                esperando = await e.ConsultarEscalarAsync<long>(
                    "SELECT COUNT(*) FROM information_schema.innodb_trx t JOIN information_schema.processlist p ON p.id = t.trx_mysql_thread_id "
                    + $"WHERE t.trx_state = 'LOCK WAIT' AND p.db = '{baseDeDatos}'");
            }

            Assert.Equal(2L, esperando);
            await transaccion.CommitAsync();
        }

        Assert.All(await corridas.WaitAsync(TimeSpan.FromSeconds(60)), c => Assert.True(c));
        var medio = await e.ObtenerAsync($"{Ruta}/{id}", admin);
        Assert.Equal("cargando", medio.Cuerpo.GetProperty("estado").GetString());
        Assert.Equal(3000, medio.Cuerpo.GetProperty("filasProcesadas").GetInt32());
        Assert.Equal(3000, medio.Cuerpo.GetProperty("resumen").GetProperty("marcas").GetProperty("creados").GetInt32());
        Assert.Equal(3000, await e.ContarAsync("aut_marca_vehiculo"));
        Assert.Equal(1, await e.ContarAsync("aut_version_catalogo", "estado = 'cargando' AND intentos = 0 AND detalle IS NULL"));
    }

    [Fact(Timeout = 600_000)]
    public async Task El_procesador_de_fondo_lleva_una_carga_hasta_validada_sin_que_nadie_lo_mande()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, Ajustes("1"));
        var admin = await e.AdminAutAsync();

        var r = await CargarAsync(e, admin, 1, SoloMarcas(5001));
        var id = r.Cuerpo.GetProperty("id").GetString()!;

        Assert.Equal(HttpStatusCode.Accepted, r.Estado);
        var estado = "cargando";
        for (var i = 0; i < 240 && estado == "cargando"; i++)
        {
            await Task.Delay(500);
            estado = (await e.ObtenerAsync($"{Ruta}/{id}", admin)).Cuerpo.GetProperty("estado").GetString()!;
        }

        Assert.Equal("validada", estado);
        Assert.Equal(5001, await e.ContarAsync("aut_marca_vehiculo"));
    }

    [Fact(Timeout = 600_000)]
    public async Task BR_AUT_005_un_paro_a_media_carga_se_retoma_en_el_lote_que_sigue_sin_repetir_y_descartar_la_deshace_toda()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, Ajustes());
        var admin = await e.AdminAutAsync();
        var id = (await CargarAsync(e, admin, 1, ConAplicaciones())).Cuerpo.GetProperty("id").GetString()!;

        // Cinco secciones chicas y dos lotes de aplicaciones, y se «corta el servidor».
        Assert.True(await CorrerAsync(e, 7));
        var cortada = await e.ObtenerAsync($"{Ruta}/{id}", admin);
        Assert.Equal("cargando", cortada.Cuerpo.GetProperty("estado").GetString());
        Assert.Equal(2000, await e.ContarAsync("aut_aplicacion"));
        Assert.Equal(2000, await e.ContarAsync("aut_version_marca", "accion = 'creada' AND tabla = 'aplicacion'"));

        // Al volver, sigue donde iba: ni una aplicación ni una marca repetidas.
        Assert.True(await CorrerAsync(e));
        var lista = await e.ObtenerAsync($"{Ruta}/{id}", admin);
        Assert.Equal("validada", lista.Cuerpo.GetProperty("estado").GetString());
        Assert.Equal(5500, await e.ContarAsync("aut_aplicacion"));
        Assert.Equal(5500, await e.ContarAsync("aut_version_marca"));
        Assert.Equal(5500, lista.Cuerpo.GetProperty("resumen").GetProperty("aplicaciones").GetProperty("creados").GetInt32());
        Assert.Equal(0, lista.Cuerpo.GetProperty("resumen").GetProperty("aplicaciones").GetProperty("sinCambio").GetInt32());

        var descartada = await AccionAsync(e, admin, id, "descartar", new { motivo = "Prueba de descarte", version = lista.Cuerpo.GetProperty("version").GetInt32() });
        descartada.Es(HttpStatusCode.OK);
        Assert.Equal("descartada", descartada.Cuerpo.GetProperty("estado").GetString());
        Assert.Equal(5500, await e.ContarAsync("aut_aplicacion", "estado = 'retirada'"));
    }

    [Fact(Timeout = 600_000)]
    public async Task BR_AUT_005_el_avance_se_confirma_en_la_misma_transaccion_del_lote_y_un_fallo_a_medio_lote_no_deja_filas_sin_registrar()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, Ajustes());
        var admin = await e.AdminAutAsync();
        var id = (await CargarAsync(e, admin, 1, SoloMarcas(5001))).Cuerpo.GetProperty("id").GetString()!;

        // Un disparador hace fallar el registro de avance del segundo lote: si el avance no va con las filas, estas quedarían aplicadas sin constar.
        await e.EjecutarAsync("CREATE TRIGGER aut_prueba_avance BEFORE UPDATE ON aut_version_catalogo FOR EACH ROW BEGIN IF NEW.filas_procesadas = 2000 THEN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'fallo de prueba'; END IF; END");
        Assert.True(await CorrerAsync(e));
        var caida = await e.ObtenerAsync($"{Ruta}/{id}", admin);
        Assert.Equal("cargando", caida.Cuerpo.GetProperty("estado").GetString());
        Assert.Equal(1000, caida.Cuerpo.GetProperty("filasProcesadas").GetInt32());
        Assert.Equal(1000, await e.ContarAsync("aut_marca_vehiculo"));

        await e.EjecutarAsync("DROP TRIGGER aut_prueba_avance");
        Assert.True(await CorrerAsync(e));
        var lista = await e.ObtenerAsync($"{Ruta}/{id}", admin);
        Assert.Equal("validada", lista.Cuerpo.GetProperty("estado").GetString());
        Assert.Equal(5001, await e.ContarAsync("aut_marca_vehiculo"));
        Assert.Equal(5001, lista.Cuerpo.GetProperty("resumen").GetProperty("marcas").GetProperty("creados").GetInt32());
    }

    [Fact(Timeout = 600_000)]
    public async Task Un_paquete_que_pasa_del_tope_por_parametro_es_422_y_uno_con_errores_en_segundo_plano_queda_con_errores_sin_tocar_datos()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, Ajustes(tope: "6000"),
            servicios: s => s.AddSingleton(new LimitesDePaquete { FilasEnSegundoPlano = 6000 })); // el anfitrión lee los límites antes de que se sumen los ajustes de la prueba
        var admin = await e.AdminAutAsync();
        var demasiado = await CargarAsync(e, admin, 1, SoloMarcas(6001));
        var malas = new StringBuilder("clave,nombre\n");
        for (var i = 0; i < 5001; i++)
        {
            _ = malas.Append(i == 4000 ? ",Sin clave\n" : $"M-{i},Marca de prueba\n");
        }

        Assert.True(demasiado.Estado == HttpStatusCode.UnprocessableEntity, demasiado.Texto);
        var r = await CargarAsync(e, admin, 2, Zip(("marcas.csv", malas.ToString())));
        Assert.True(r.Estado == HttpStatusCode.Accepted, r.Texto);
        Assert.True(await CorrerAsync(e));
        var id = r.Cuerpo.GetProperty("id").GetString()!;
        var vista = await e.ObtenerAsync($"{Ruta}/{id}", admin);

        demasiado.Es(HttpStatusCode.UnprocessableEntity, "aut.version.archivo_demasiado_grande");
        Assert.Equal("conErrores", vista.Cuerpo.GetProperty("estado").GetString());
        Assert.True(vista.Cuerpo.GetProperty("totalErrores").GetInt32() >= 1);
        Assert.Equal(0, await e.ContarAsync("aut_marca_vehiculo"));
    }

    private static Task<RespuestaHttp> AccionAsync(EscenarioDeSesion e, string token, string id, string accion, object cuerpo) =>
        e.ConClaveAsync(HttpMethod.Post, $"{Ruta}/{id}/{accion}", token, cuerpo, Guid.NewGuid().ToString("N"));
}
