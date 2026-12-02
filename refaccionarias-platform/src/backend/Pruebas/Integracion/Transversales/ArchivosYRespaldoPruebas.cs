using System.Net;
using System.Net.Http.Headers;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Core.Aplicacion.Transversales;
using Plataforma.Core.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Transversales;

/// <summary>Disco de prueba: el porcentaje de uso que la prueba diga.</summary>
internal sealed class DiscoDePrueba : IMedidorDeDisco
{
    public double Porcentaje { get; set; } = 40;

    public double PorcentajeDeUso(string ruta) => Porcentaje;
}

/// <summary>
/// SPEC-CORE-002 §5.1, §8 y §10 (IT-021, pasos 7 y 8): archivos con tipo y tamaño permitidos, sin sobrescritura y con el disco vigilado
/// (85 % y 95 %), y el estado del respaldo con su semáforo (CP-CORE-55 a 58).
/// </summary>
public sealed class ArchivosYRespaldoPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql), IDisposable
{
    private readonly List<string> _carpetas = [];

    /// <summary>Borra las carpetas temporales de archivos que crearon las pruebas.</summary>
    public void Dispose()
    {
        foreach (var carpeta in _carpetas)
        {
            Directory.Delete(carpeta, recursive: true);
        }
    }

    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3, 4];

    private async Task<(EscenarioDeSesion E, string Token, DiscoDePrueba Disco, string Carpeta)> EscenarioAsync()
    {
        var disco = new DiscoDePrueba();
        var carpeta = Directory.CreateTempSubdirectory("plataforma-archivos-").FullName;
        _carpetas.Add(carpeta);
        var e = await EscenarioTransversal.CrearAsync(
            MySql, RutaDeMigracionesDelProducto, new Dictionary<string, string?> { ["Plataforma:Archivos:Ruta"] = carpeta }, s => s.AddSingleton<IMedidorDeDisco>(disco));
        var (_, _, token) = await e.AdminCore002Async();
        return (e, token, disco, carpeta);
    }

    private static async Task<RespuestaHttp> Subir(EscenarioDeSesion e, string token, byte[] contenido, string tipo = "image/png", string nombre = "foto.png", string entidad = "pruebat-documento", Guid? entidadId = null)
    {
        using var formulario = new MultipartFormDataContent();
        var archivo = new ByteArrayContent(contenido);
        archivo.Headers.ContentType = new MediaTypeHeaderValue(tipo);
        formulario.Add(archivo, "archivo", nombre);
        formulario.Add(new StringContent(entidad), "entidad");
        formulario.Add(new StringContent((entidadId ?? Guid.Parse("00000000-0000-7000-8000-0000000000e1")).ToString()), "entidadId");
        using var peticion = new HttpRequestMessage(HttpMethod.Post, "/api/v1/core/archivos") { Content = formulario };
        peticion.Headers.Add("X-Dispositivo", EscenarioDeSesion.TokenDeDispositivo);
        peticion.Headers.TryAddWithoutValidation("Authorization", "Bearer " + token);
        var respuesta = await e.Cliente.SendAsync(peticion);
        var texto = await respuesta.Content.ReadAsStringAsync();
        System.Text.Json.JsonElement? json = respuesta.Content.Headers.ContentType?.MediaType == "application/json" ? System.Text.Json.JsonElement.Parse(texto) : null;
        return new RespuestaHttp(respuesta.StatusCode, texto, json, respuesta);
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_IT021_3_un_archivo_permitido_se_guarda_se_lee_con_su_tipo_y_se_lista_por_entidad()
    {
        var (e, token, _, carpeta) = await EscenarioAsync();
        using var _e = e;

        var subido = await Subir(e, token, Png);

        Assert.Equal(HttpStatusCode.Created, subido.Estado);
        Assert.Equal("foto.png", subido.Propiedad("nombre"));
        Assert.Equal("image/png", subido.Propiedad("tipo"));
        Assert.Equal(Png.Length, subido.Cuerpo.GetProperty("tamano").GetInt64());
        var id = subido.Propiedad("id")!;
        using var peticion = new HttpRequestMessage(HttpMethod.Get, $"/api/v1/core/archivos/{id}");
        peticion.Headers.Add("X-Dispositivo", EscenarioDeSesion.TokenDeDispositivo);
        peticion.Headers.TryAddWithoutValidation("Authorization", "Bearer " + token);
        var lectura = await e.Cliente.SendAsync(peticion);
        Assert.Equal(HttpStatusCode.OK, lectura.StatusCode);
        Assert.Equal("image/png", lectura.Content.Headers.ContentType?.MediaType);
        Assert.Equal(Png, await lectura.Content.ReadAsByteArrayAsync());

        var lista = await e.ObtenerAsync("/api/v1/core/archivos?entidad=pruebat-documento&entidadId=00000000-0000-7000-8000-0000000000e1", token);
        Assert.Single(lista.Cuerpo.EnumerateArray());
        Assert.Equal(1, await e.ContarAsync("core_bitacora", "entidad = 'archivo' AND accion = 'alta'"));
        Assert.Single(Directory.GetFiles(carpeta, "*", SearchOption.AllDirectories));
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_IT021_3_no_hay_sobrescritura_dos_cargas_del_mismo_nombre_son_dos_archivos()
    {
        var (e, token, _, carpeta) = await EscenarioAsync();
        using var _e = e;

        var uno = await Subir(e, token, Png);
        var dos = await Subir(e, token, [.. Png, 9, 9]);

        Assert.NotEqual(uno.Propiedad("id"), dos.Propiedad("id"));
        Assert.Equal(2, Directory.GetFiles(carpeta, "*", SearchOption.AllDirectories).Length);
        Assert.Equal(2, await e.ContarAsync("core_archivo"));
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_IT021_3_se_rechaza_el_tipo_no_permitido_el_contenido_que_no_es_del_tipo_y_el_archivo_demasiado_grande_sin_dejar_nada()
    {
        var (e, token, _, carpeta) = await EscenarioAsync();
        using var _e = e;

        var texto = await Subir(e, token, [1, 2, 3], "text/plain", "x.txt");
        Assert.Equal(HttpStatusCode.UnprocessableEntity, texto.Estado);
        Assert.Equal("core.archivo.tipo_no_permitido", texto.Codigo);
        var disfrazado = await Subir(e, token, [1, 2, 3, 4, 5], "image/png", "falso.png");
        Assert.Equal("core.archivo.tipo_no_permitido", disfrazado.Codigo);

        _ = await e.ReemplazarAsync("/api/v1/core/parametros/core.archivo.tamano_maximo_mb", token, new { nivel = "empresa", valor = 1 });
        var grande = await Subir(e, token, [.. Png, .. new byte[(1024 * 1024) + 10]]);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, grande.Estado);
        Assert.Equal("core.archivo.demasiado_grande", grande.Codigo);

        Assert.Empty(Directory.GetFiles(carpeta, "*", SearchOption.AllDirectories));
        Assert.Equal(0, await e.ContarAsync("core_archivo"));
        Assert.Equal("core.archivo.entidad_no_permitida", (await Subir(e, token, Png, entidad: "inventada")).Codigo);
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_IT021_3_el_disco_al_95_por_ciento_rechaza_la_carga_y_al_85_todavia_la_acepta()
    {
        var (e, token, disco, _) = await EscenarioAsync();
        using var _e = e;

        disco.Porcentaje = 90;
        Assert.Equal(HttpStatusCode.Created, (await Subir(e, token, Png)).Estado);
        disco.Porcentaje = 95;
        var lleno = await Subir(e, token, Png);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, lleno.Estado);
        Assert.Equal("core.archivo.disco_lleno", lleno.Codigo);
        // Se rechaza la carga de archivos nuevos, no la operación: las demás rutas siguen funcionando.
        Assert.Equal(HttpStatusCode.OK, (await e.ObtenerAsync("/api/v1/core/modulos", token)).Estado);
        Assert.Equal(1, await e.ContarAsync("core_archivo"));
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_IT021_3_el_permiso_es_el_de_la_entidad_vinculada()
    {
        var (e, token, _, _) = await EscenarioAsync();
        using var _e = e;
        var id = (await Subir(e, token, Png)).Propiedad("id")!;
        var (_, sinPermiso) = await e.UsuarioSinPermisosConSesionAsync();
        var (_, soloLee) = await e.UsuarioConLimitesAsync("lector", (ModuloTransversalesPrueba.LeerArchivo, null));

        Assert.Equal(HttpStatusCode.Forbidden, (await Subir(e, sinPermiso, Png)).Estado);
        Assert.Equal(HttpStatusCode.Forbidden, (await Subir(e, soloLee, Png)).Estado);
        Assert.Equal(HttpStatusCode.Forbidden, (await e.ObtenerAsync($"/api/v1/core/archivos/{id}", sinPermiso)).Estado);
        Assert.Equal(HttpStatusCode.OK, (await e.ObtenerAsync("/api/v1/core/archivos?entidad=pruebat-documento&entidadId=00000000-0000-7000-8000-0000000000e1", soloLee)).Estado);
        Assert.Equal(HttpStatusCode.NotFound, (await e.ObtenerAsync($"/api/v1/core/archivos/{Guid.NewGuid()}", token)).Estado);
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_IT021_3_un_archivo_de_otra_sucursal_no_se_ve_ni_se_lista_aunque_sea_de_la_misma_empresa()
    {
        var (e, token, _, _) = await EscenarioAsync();
        using var _e = e;
        var propio = (await Subir(e, token, Png)).Propiedad("id")!;
        var ajeno = Guid.NewGuid();
        var entidadId = "00000000-0000-7000-8000-0000000000e1";
        await e.EjecutarAsync(
            "INSERT INTO core_archivo (id, empresa_id, sucursal_id, nombre, tipo, tamano, resumen, creado_en) VALUES "
            + $"(UUID_TO_BIN('{ajeno}'), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), UUID_TO_BIN('{EscenarioDeSesion.OtraSucursalId}'), 'ajeno.png', 'image/png', 4, UNHEX(REPEAT('00', 32)), UTC_TIMESTAMP(3))");
        await e.EjecutarAsync(
            "INSERT INTO core_archivo_vinculo (id, archivo_id, entidad, entidad_id, creado_en) VALUES "
            + $"(UUID_TO_BIN(UUID()), UUID_TO_BIN('{ajeno}'), 'pruebat-documento', UUID_TO_BIN('{entidadId}'), UTC_TIMESTAMP(3))");

        var lista = await e.ObtenerAsync($"/api/v1/core/archivos?entidad=pruebat-documento&entidadId={entidadId}", token);

        Assert.Equal([propio], lista.Cuerpo.EnumerateArray().Select(x => x.GetProperty("id").GetString()));
        Assert.Equal(HttpStatusCode.NotFound, (await e.ObtenerAsync($"/api/v1/core/archivos/{ajeno}", token)).Estado);
        Assert.Equal(HttpStatusCode.OK, (await e.ObtenerAsync($"/api/v1/core/archivos/{propio}", token)).Estado);
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_IT021_3_el_estado_del_respaldo_pone_el_semaforo_en_rojo_si_fallo_o_tiene_mas_de_26_horas()
    {
        var (e, token, disco, _) = await EscenarioAsync();
        using var _e = e;
        disco.Porcentaje = 62.5;

        var sin = await e.ObtenerAsync("/api/v1/core/respaldos/estado", token);
        Assert.Equal("sin-respaldo", sin.Propiedad("resultado"));
        Assert.Equal("rojo", sin.Propiedad("semaforo"));
        Assert.Equal(62.5, sin.Cuerpo.GetProperty("discoUsoPorcentaje").GetDouble());

        var inicio = e.Reloj.Ahora;
        await e.EnOperacionAsync(async s => { await s.GetRequiredService<ITareasProgramadas>().RegistrarAsync("respaldo", true, "ok", inicio, inicio.AddMinutes(3), CancellationToken.None); return 0; });
        var bueno = await e.ObtenerAsync("/api/v1/core/respaldos/estado", token);
        Assert.Equal("correcto", bueno.Propiedad("resultado"));
        Assert.Equal("verde", bueno.Propiedad("semaforo"));
        Assert.Equal(inicio.AddMinutes(3), bueno.Cuerpo.GetProperty("ultimoRespaldoEn").GetDateTimeOffset());

        e.Reloj.Avanzar(TimeSpan.FromHours(25));
        Assert.Equal("verde", (await e.ObtenerAsync("/api/v1/core/respaldos/estado", await e.TokenDeAsync("admin"))).Propiedad("semaforo")); // DEC-121: la antigüedad es de 26 horas
        e.Reloj.Avanzar(TimeSpan.FromHours(2));
        var token2 = await e.TokenDeAsync("admin");
        Assert.Equal("rojo", (await e.ObtenerAsync("/api/v1/core/respaldos/estado", token2)).Propiedad("semaforo"));

        var ahora = e.Reloj.Ahora;
        await e.EnOperacionAsync(async s => { await s.GetRequiredService<ITareasProgramadas>().RegistrarAsync("respaldo", false, "disco lleno", ahora, ahora.AddMinutes(1), CancellationToken.None); return 0; });
        var fallido = await e.ObtenerAsync("/api/v1/core/respaldos/estado", token2);
        Assert.Equal("fallido", fallido.Propiedad("resultado"));
        Assert.Equal("rojo", fallido.Propiedad("semaforo"));

        var (_, sinPermiso) = await e.UsuarioSinPermisosConSesionAsync();
        Assert.Equal(HttpStatusCode.Forbidden, (await e.ObtenerAsync("/api/v1/core/respaldos/estado", sinPermiso)).Estado);
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_IT021_3_una_tarea_programada_que_falla_se_registra_y_no_se_propaga()
    {
        var (e, _, _, _) = await EscenarioAsync();
        using var _e = e;

        var bien = await e.EnOperacionAsync(s => s.GetRequiredService<ITareasProgramadas>().EjecutarAsync("prueba.buena", _ => Task.FromResult<string?>("listo"), CancellationToken.None));
        var mal = await e.EnOperacionAsync(s => s.GetRequiredService<ITareasProgramadas>().EjecutarAsync("prueba.mala", _ => throw new InvalidOperationException("falla"), CancellationToken.None));

        Assert.True(bien);
        Assert.False(mal);
        Assert.Equal(1, await e.ContarAsync("core_tarea_ejecucion", "tarea = 'prueba.buena' AND resultado = 'correcto' AND detalle = 'listo'"));
        Assert.Equal(1, await e.ContarAsync("core_tarea_ejecucion", "tarea = 'prueba.mala' AND resultado = 'fallido'"));
    }
}
