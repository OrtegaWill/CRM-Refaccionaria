using System.Globalization;
using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Automotriz.Aplicacion;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Automotriz;

/// <summary>
/// Criterios de aceptación de E1 de AUT con el escenario literal de <c>criterios-aceptacion.md</c> (IT-336). AC-AUT-04: dada la versión 3 activa, la importación de la 4 se
/// interrumpe a la mitad; la 3 sigue activa y completa y reimportar la 4 no duplica registros. La 4 pasa de 5,000 filas para que se aplique por lotes. Todo dato es inventado.
/// </summary>
public sealed class CriteriosLiteralesE1AutomotrizPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Ruta = "/api/v1/aut/versiones";

    /// <summary>1 marca, 100 modelos, 500 configuraciones, 1 tipo y 11 partes (613 filas), 5,500 aplicaciones y 2 referencias.</summary>
    private const int FilasDeLaCuatro = 6115;

    /// <summary>Cinco secciones chicas y tres lotes de aplicaciones: 613 + 3,000 filas, algo más de la mitad.</summary>
    private const int LotesHastaLaMitad = 8;

    private const int FilasALaMitad = 3613;

    private static readonly IReadOnlyDictionary<string, string?> Ajustes = new Dictionary<string, string?>
    {
        ["Plataforma:Sesion:VidaAccesoMinutos"] = "600",
        ["Automotriz:Paquete:SegundosEntreRevisiones"] = "3600", // el procesador de fondo no corre solo: la prueba manda y «corta el servidor»
        ["Automotriz:Paquete:FilasPorLote"] = "1000",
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

    private const string CabeceraDeAplicaciones = "numeroParte,marca,modelo,anio,motor,region,posicion,lado,fuente,nota\n";

    private static string Aplicacion(int parte, int modelo, int anio, string nota) =>
        string.Create(CultureInfo.InvariantCulture, $"PRB-{parte},MARCA-PRUEBA,MOD-{modelo},{anio},Motor de prueba A,MX,delantera,ambos,Fuente de prueba,{nota}\n");

    private static byte[] VersionTres() => Zip(
        ("marcas.csv", "clave,nombre\nMARCA-PRUEBA,Marca de prueba\n"),
        ("modelos.csv", "marca,clave,nombre\nMARCA-PRUEBA,MOD-0,Modelo de prueba 0\n"),
        ("configuraciones.csv", "marca,modelo,anio,motor,region\nMARCA-PRUEBA,MOD-0,2010,Motor de prueba A,MX\n"),
        ("tiposParte.csv", "clave,nombre,nivel,padre,dependeDeMotor\nTIPO-PRUEBA,Tipo de prueba,tipo,,true\n"),
        ("partes.csv", "numero,tipoParte,marcaParte,descripcion\nPRB-1000,TIPO-PRUEBA,,Parte de la version 3\nPRB-1001,TIPO-PRUEBA,,Parte de prueba\nPRB-9000,TIPO-PRUEBA,,Parte que la version 4 ya no trae\n"),
        ("aplicaciones.csv", CabeceraDeAplicaciones + Aplicacion(1000, 0, 2010, "Nota de la version 3") + Aplicacion(1001, 0, 2010, string.Empty) + Aplicacion(9000, 0, 2010, string.Empty)),
        ("referenciasCruzadas.csv", "numeroOrigen,numeroDestino,tipo,fuente,nota\nPRB-1000,PRB-1001,equivalente,Fuente de prueba,\nPRB-1001,PRB-9000,equivalente,Fuente de prueba,\n"));

    /// <summary>«El mismo archivo» son los mismos bytes: un ZIP armado de nuevo lleva otra hora y tendría otro hash.</summary>
    private static readonly byte[] ArchivoDeLaCuatro = VersionCuatro();

    /// <summary>Cambia nombres y una nota de lo de la 3, deja de traer una aplicación y una referencia, y agrega miles.</summary>
    private static byte[] VersionCuatro()
    {
        var modelos = new StringBuilder("marca,clave,nombre\n");
        var configuraciones = new StringBuilder("marca,modelo,anio,motor,region\n");
        for (var m = 0; m < 100; m++)
        {
            _ = modelos.Append(CultureInfo.InvariantCulture, $"MARCA-PRUEBA,MOD-{m},Modelo de la version 4 numero {m}\n");
            for (var a = 2010; a < 2015; a++)
            {
                _ = configuraciones.Append(CultureInfo.InvariantCulture, $"MARCA-PRUEBA,MOD-{m},{a},Motor de prueba A,MX\n");
            }
        }

        var partes = new StringBuilder("numero,tipoParte,marcaParte,descripcion\n");
        var aplicaciones = new StringBuilder(CabeceraDeAplicaciones);
        for (var p = 1000; p < 1011; p++)
        {
            _ = partes.Append(CultureInfo.InvariantCulture, $"PRB-{p},TIPO-PRUEBA,,Parte de la version 4\n");
            for (var m = 0; m < 100; m++)
            {
                for (var a = 2010; a < 2015; a++)
                {
                    _ = aplicaciones.Append(Aplicacion(p, m, a, p == 1000 && m == 0 && a == 2010 ? "Nota de la version 4" : string.Empty));
                }
            }
        }

        return Zip(
            ("marcas.csv", "clave,nombre\nMARCA-PRUEBA,Marca de la version 4\n"), ("modelos.csv", modelos.ToString()), ("configuraciones.csv", configuraciones.ToString()),
            ("tiposParte.csv", "clave,nombre,nivel,padre,dependeDeMotor\nTIPO-PRUEBA,Tipo de prueba,tipo,,true\n"), ("partes.csv", partes.ToString()), ("aplicaciones.csv", aplicaciones.ToString()),
            ("referenciasCruzadas.csv", "numeroOrigen,numeroDestino,tipo,fuente,nota\nPRB-1000,PRB-1001,equivalente,Fuente de prueba,\nPRB-1002,PRB-1003,equivalente,Fuente de prueba,\n"));
    }

    private static async Task<RespuestaHttp> CargarAsync(EscenarioDeSesion e, string token, int numero, byte[] zip)
    {
        using var contenido = new MultipartFormDataContent { { new ByteArrayContent(zip), "archivo", "paquete-de-prueba.zip" }, { new StringContent(numero.ToString(CultureInfo.InvariantCulture)), "numero" } };
        using var peticion = new HttpRequestMessage(HttpMethod.Post, Ruta) { Content = contenido };
        peticion.Headers.Add("X-Dispositivo", EscenarioDeSesion.TokenDeDispositivo);
        peticion.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("N")); // clave nueva en cada envío: lo que no duplica es la versión, no la idempotencia
        peticion.Headers.TryAddWithoutValidation("Authorization", "Bearer " + token);
        var respuesta = await e.Cliente.SendAsync(peticion);
        var texto = await respuesta.Content.ReadAsStringAsync();
        return new RespuestaHttp(respuesta.StatusCode, texto, texto.Length > 0 ? JsonElement.Parse(texto) : null, respuesta);
    }

    private static Task<RespuestaHttp> AccionAsync(EscenarioDeSesion e, string token, string id, string accion, object cuerpo) =>
        e.ConClaveAsync(HttpMethod.Post, $"{Ruta}/{id}/{accion}", token, cuerpo, Guid.NewGuid().ToString("N"));

    private static Task<bool> CorrerAsync(EscenarioDeSesion e, int? lotes = null) =>
        e.EnOperacionAsync(s => s.GetRequiredService<CargaEnSegundoPlano>().ProcesarSiguienteAsync(CancellationToken.None, lotes));

    private static string Efectiva(string alias) =>
        $"LEFT JOIN aut_version_catalogo v ON v.empresa_id = {alias}.empresa_id AND v.estado = 'activa' WHERE {alias}.empresa_id = UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}') AND {alias}.estado = 'vigente' "
        + $"AND ({alias}.version_desde IS NULL OR (v.numero IS NOT NULL AND {alias}.version_desde <= v.numero AND ({alias}.version_hasta IS NULL OR {alias}.version_hasta > v.numero)))";

    private static Task<long> AplicacionesEfectivasAsync(EscenarioDeSesion e) => e.ConsultarEscalarAsync<long>("SELECT COUNT(*) FROM aut_aplicacion a " + Efectiva("a"));

    /// <summary>Todo lo que se ve de la versión activa, con sus nombres y textos: solo para catálogos chicos.</summary>
    private static async Task<(string Aplicaciones, string Referencias)> LoQueSeVeAsync(EscenarioDeSesion e)
    {
        var aplicaciones = await e.ConsultarEscalarAsync<string>(
            "SELECT COALESCE(GROUP_CONCAT(CONCAT_WS('|', p.numero_normalizado, p.descripcion, ma.nombre, mo.nombre, c.anio, c.motor, a.posicion, a.lado, a.fuente, COALESCE(a.nota, '')) ORDER BY p.numero_normalizado SEPARATOR ';'), '') "
            + "FROM aut_aplicacion a JOIN aut_parte_referencia p ON p.id = a.parte_referencia_id JOIN aut_configuracion c ON c.id = a.configuracion_id "
            + "JOIN aut_modelo_vehiculo mo ON mo.id = c.modelo_id JOIN aut_marca_vehiculo ma ON ma.id = mo.marca_id " + Efectiva("a"));
        var referencias = await e.ConsultarEscalarAsync<string>(
            "SELECT COALESCE(GROUP_CONCAT(CONCAT_WS('|', r.numero_origen_normalizado, r.numero_destino_normalizado, r.tipo) ORDER BY r.numero_origen_normalizado, r.numero_destino_normalizado SEPARATOR ';'), '') "
            + "FROM aut_referencia_cruzada r " + Efectiva("r"));
        return (aplicaciones, referencias);
    }

    private const string AplicacionesDeLaTres =
        "PRB1000|Parte de la version 3|Marca de prueba|Modelo de prueba 0|2010|Motor de prueba A|delantera|ambos|Fuente de prueba|Nota de la version 3;"
        + "PRB1001|Parte de prueba|Marca de prueba|Modelo de prueba 0|2010|Motor de prueba A|delantera|ambos|Fuente de prueba|;"
        + "PRB9000|Parte que la version 4 ya no trae|Marca de prueba|Modelo de prueba 0|2010|Motor de prueba A|delantera|ambos|Fuente de prueba|";

    private const string ReferenciasDeLaTres = "PRB1000|PRB1001|equivalente;PRB1001|PRB9000|equivalente";

    private static async Task<(string Admin, string Tres)> ConLaVersionTresActivaAsync(EscenarioDeSesion e)
    {
        var admin = await e.AdminAutAsync();
        var tres = await CargarAsync(e, admin, 3, VersionTres());
        tres.Es(HttpStatusCode.Created);
        var id = tres.Cuerpo.GetProperty("id").GetString()!;
        (await AccionAsync(e, admin, id, "activar", new { version = tres.Cuerpo.GetProperty("version").GetInt32() })).Es(HttpStatusCode.OK);
        Assert.Equal((AplicacionesDeLaTres, ReferenciasDeLaTres), await LoQueSeVeAsync(e));
        return (admin, id);
    }

    private static async Task LaTresSigueActivaYCompletaAsync(EscenarioDeSesion e, string admin, string tres)
    {
        var vista = await e.ObtenerAsync($"{Ruta}/{tres}", admin);
        vista.Es(HttpStatusCode.OK);
        Assert.Equal("activa", vista.Cuerpo.GetProperty("estado").GetString());
        Assert.Equal(3, vista.Cuerpo.GetProperty("numero").GetInt32());
        Assert.Equal(1, await e.ContarAsync("aut_version_catalogo", "estado = 'activa'"));
        Assert.Equal((AplicacionesDeLaTres, ReferenciasDeLaTres), await LoQueSeVeAsync(e));
    }

    /// <summary>Los totales de la 3 más la 4, sin una sola fila repetida por su llave natural: 3 aplicaciones y 2 referencias de la 3, 5,498 y 1 nuevas de la 4.</summary>
    private static async Task SinDuplicadosAsync(EscenarioDeSesion e)
    {
        Assert.Equal(1, await e.ContarAsync("aut_marca_vehiculo"));
        Assert.Equal(100, await e.ContarAsync("aut_modelo_vehiculo"));
        Assert.Equal(500, await e.ContarAsync("aut_configuracion"));
        Assert.Equal(1, await e.ContarAsync("aut_tipo_parte"));
        Assert.Equal(12, await e.ContarAsync("aut_parte_referencia"));
        Assert.Equal(5501, await e.ContarAsync("aut_aplicacion"));
        Assert.Equal(3, await e.ContarAsync("aut_referencia_cruzada"));
        Assert.Equal(0, await e.ConsultarEscalarAsync<long>(
            "SELECT COUNT(*) FROM (SELECT 1 FROM aut_aplicacion GROUP BY empresa_id, parte_referencia_id, configuracion_id, posicion, lado HAVING COUNT(*) > 1) d"));
    }

    private static async Task LaCuatroQuedaCompletaAlActivarlaAsync(EscenarioDeSesion e, string admin, string cuatro)
    {
        var lista = await e.ObtenerAsync($"{Ruta}/{cuatro}", admin);
        Assert.Equal("validada", lista.Cuerpo.GetProperty("estado").GetString());
        (await AccionAsync(e, admin, cuatro, "activar", new { version = lista.Cuerpo.GetProperty("version").GetInt32() })).Es(HttpStatusCode.OK);
        Assert.Equal(5500, await AplicacionesEfectivasAsync(e));
        Assert.Equal(2, await e.ConsultarEscalarAsync<long>("SELECT COUNT(*) FROM aut_referencia_cruzada r " + Efectiva("r")));
        var otraVez = await CargarAsync(e, admin, 4, ArchivoDeLaCuatro);
        otraVez.Es(HttpStatusCode.OK);
        Assert.Equal(cuatro, otraVez.Cuerpo.GetProperty("id").GetString());
        await SinDuplicadosAsync(e);
    }

    [Fact(Timeout = 480_000)]
    public async Task AC_AUT_04_la_carga_de_la_version_4_cortada_a_la_mitad_deja_la_3_activa_y_completa_y_reimportar_la_4_no_duplica()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, Ajustes);
        var (admin, tres) = await ConLaVersionTresActivaAsync(e);

        var cuatro = await CargarAsync(e, admin, 4, ArchivoDeLaCuatro);
        cuatro.Es(HttpStatusCode.Accepted);
        var id = cuatro.Cuerpo.GetProperty("id").GetString()!;
        Assert.Equal(FilasDeLaCuatro, cuatro.Cuerpo.GetProperty("totalFilas").GetInt32());

        // Se «corta el servidor» a la mitad.
        Assert.True(await CorrerAsync(e, LotesHastaLaMitad));
        var cortada = await e.ObtenerAsync($"{Ruta}/{id}", admin);
        Assert.Equal("cargando", cortada.Cuerpo.GetProperty("estado").GetString());
        Assert.Equal(FilasALaMitad, cortada.Cuerpo.GetProperty("filasProcesadas").GetInt32());
        Assert.Equal(3001, await e.ContarAsync("aut_aplicacion")); // 3 de la versión 3 y 2,998 nuevas ya escritas
        await LaTresSigueActivaYCompletaAsync(e, admin, tres);
        (await AccionAsync(e, admin, id, "activar", new { version = cortada.Cuerpo.GetProperty("version").GetInt32() })).Es(HttpStatusCode.Conflict, "aut.version.en_proceso");

        // Reimportar la 4 a medio camino: es la misma versión y no escribe nada.
        var otra = await CargarAsync(e, admin, 4, ArchivoDeLaCuatro);
        otra.Es(HttpStatusCode.OK);
        Assert.Equal(id, otra.Cuerpo.GetProperty("id").GetString());
        Assert.Equal(3001, await e.ContarAsync("aut_aplicacion"));
        Assert.Equal(2, await e.ContarAsync("aut_version_catalogo"));

        // Sigue hasta el final de las aplicaciones (ya marcadas las que la 4 no trae) y se vuelve a cortar antes de las referencias.
        Assert.True(await CorrerAsync(e, 3));
        Assert.Equal(5501, await e.ContarAsync("aut_aplicacion"));
        await LaTresSigueActivaYCompletaAsync(e, admin, tres);

        Assert.True(await CorrerAsync(e));
        var lista = await e.ObtenerAsync($"{Ruta}/{id}", admin);
        var resumen = lista.Cuerpo.GetProperty("resumen").GetProperty("aplicaciones");
        Assert.Equal(5498, resumen.GetProperty("creados").GetInt32());
        Assert.Equal(1, resumen.GetProperty("actualizados").GetInt32());
        Assert.Equal(1, resumen.GetProperty("sinCambio").GetInt32());
        Assert.Equal(1, resumen.GetProperty("retirados").GetInt32());
        Assert.Equal(5498, await e.ContarAsync("aut_version_marca", $"version_catalogo_id = UUID_TO_BIN('{id}') AND accion = 'creada' AND tabla = 'aplicacion'"));
        await SinDuplicadosAsync(e);
        (await CargarAsync(e, admin, 4, ArchivoDeLaCuatro)).Es(HttpStatusCode.OK);
        await SinDuplicadosAsync(e);
        await LaTresSigueActivaYCompletaAsync(e, admin, tres);

        await LaCuatroQuedaCompletaAlActivarlaAsync(e, admin, id);
    }

    /// <summary>Carga la 4 hasta la mitad y hace fallar el lote siguiente las veces que hagan falta para que quede «incompleta».</summary>
    private static async Task<string> ConLaCuatroIncompletaAsync(EscenarioDeSesion e, string admin)
    {
        var cuatro = await CargarAsync(e, admin, 4, ArchivoDeLaCuatro);
        cuatro.Es(HttpStatusCode.Accepted);
        var id = cuatro.Cuerpo.GetProperty("id").GetString()!;
        Assert.True(await CorrerAsync(e, LotesHastaLaMitad));
        await e.EjecutarAsync(
            $"CREATE TRIGGER aut_prueba_corte BEFORE UPDATE ON aut_version_catalogo FOR EACH ROW BEGIN IF NEW.filas_procesadas = {FilasALaMitad + 1000} THEN SIGNAL SQLSTATE '45000' SET MESSAGE_TEXT = 'fallo de prueba'; END IF; END");
        for (var i = 0; i < CargaEnSegundoPlano.IntentosMaximos; i++)
        {
            Assert.True(await CorrerAsync(e));
        }

        await e.EjecutarAsync("DROP TRIGGER aut_prueba_corte");
        var vista = await e.ObtenerAsync($"{Ruta}/{id}", admin);
        Assert.Equal("incompleta", vista.Cuerpo.GetProperty("estado").GetString());
        Assert.Equal(FilasALaMitad, vista.Cuerpo.GetProperty("filasProcesadas").GetInt32());
        return id;
    }

    [Fact(Timeout = 480_000)]
    public async Task AC_AUT_04_una_version_4_que_queda_incompleta_deja_la_3_activa_y_completa_y_descartada_se_vuelve_a_importar_sin_duplicar()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, Ajustes);
        var (admin, tres) = await ConLaVersionTresActivaAsync(e);
        var id = await ConLaCuatroIncompletaAsync(e, admin);
        await LaTresSigueActivaYCompletaAsync(e, admin, tres);

        var incompleta = await e.ObtenerAsync($"{Ruta}/{id}", admin);
        var version = incompleta.Cuerpo.GetProperty("version").GetInt32();
        (await AccionAsync(e, admin, id, "activar", new { version })).Es(HttpStatusCode.UnprocessableEntity, "aut.version.incompleta");
        (await AccionAsync(e, admin, id, "descartar", new { motivo = "Carga de prueba interrumpida", version })).Es(HttpStatusCode.OK);
        await LaTresSigueActivaYCompletaAsync(e, admin, tres);

        var nueva = await CargarAsync(e, admin, 4, ArchivoDeLaCuatro);
        nueva.Es(HttpStatusCode.Accepted);
        Assert.True(await CorrerAsync(e));
        await SinDuplicadosAsync(e);
        await LaTresSigueActivaYCompletaAsync(e, admin, tres);

        await LaCuatroQuedaCompletaAlActivarlaAsync(e, admin, nueva.Cuerpo.GetProperty("id").GetString()!);
    }

    [Fact(Timeout = 480_000)]
    public async Task AC_AUT_04_reenviar_el_archivo_de_una_version_4_incompleta_la_reanuda_sin_duplicar()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, Ajustes);
        var (admin, tres) = await ConLaVersionTresActivaAsync(e);
        var id = await ConLaCuatroIncompletaAsync(e, admin);
        var antes = (await e.ObtenerAsync($"{Ruta}/{id}", admin)).Cuerpo.GetProperty("version").GetInt32();

        // SPEC-AUT-001 §5.1: «si estaba incompleta continúa donde quedó (reanudar)»; más de 5,000 filas responde 202 «cargando».
        var reenvio = await CargarAsync(e, admin, 4, ArchivoDeLaCuatro);
        reenvio.Es(HttpStatusCode.Accepted);
        Assert.Equal(id, reenvio.Cuerpo.GetProperty("id").GetString());
        Assert.Equal("cargando", reenvio.Cuerpo.GetProperty("estado").GetString());
        Assert.Equal(FilasALaMitad, reenvio.Cuerpo.GetProperty("filasProcesadas").GetInt32());
        Assert.Equal(antes + 1, reenvio.Cuerpo.GetProperty("version").GetInt32());
        Assert.Equal(3001, await e.ContarAsync("aut_aplicacion"));
        Assert.Equal(2, await e.ContarAsync("aut_version_catalogo"));
        Assert.Equal(1, await e.ContarAsync("core_bitacora", $"entidad_id = UUID_TO_BIN('{id}') AND accion = 'reanudar'"));
        await LaTresSigueActivaYCompletaAsync(e, admin, tres);

        // Un segundo reenvío ya la encuentra «cargando»: responde como siempre y no vuelve a reanudar.
        (await CargarAsync(e, admin, 4, ArchivoDeLaCuatro)).Es(HttpStatusCode.OK);
        Assert.Equal(1, await e.ContarAsync("core_bitacora", $"entidad_id = UUID_TO_BIN('{id}') AND accion = 'reanudar'"));

        Assert.True(await CorrerAsync(e));
        var lista = await e.ObtenerAsync($"{Ruta}/{id}", admin);
        Assert.Equal("validada", lista.Cuerpo.GetProperty("estado").GetString());
        // Lo ya cargado no se vuelve a aplicar: el resumen y las marcas son los de una sola pasada.
        var resumen = lista.Cuerpo.GetProperty("resumen").GetProperty("aplicaciones");
        Assert.Equal(5498, resumen.GetProperty("creados").GetInt32());
        Assert.Equal(1, resumen.GetProperty("actualizados").GetInt32());
        Assert.Equal(1, resumen.GetProperty("sinCambio").GetInt32());
        Assert.Equal(1, resumen.GetProperty("retirados").GetInt32());
        Assert.Equal(5498, await e.ContarAsync("aut_version_marca", $"version_catalogo_id = UUID_TO_BIN('{id}') AND accion = 'creada' AND tabla = 'aplicacion'"));
        await SinDuplicadosAsync(e);
        await LaTresSigueActivaYCompletaAsync(e, admin, tres);

        await LaCuatroQuedaCompletaAlActivarlaAsync(e, admin, id);
    }
}
