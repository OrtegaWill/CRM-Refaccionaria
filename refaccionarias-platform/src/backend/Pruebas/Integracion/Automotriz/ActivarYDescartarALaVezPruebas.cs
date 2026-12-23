using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.Json;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Automotriz;

/// <summary>
/// IT-800 (SPEC-AUT-001 §5.1 «Versiones del catálogo»; BR-AUT-005, AC-AUT-04, BR-CORE-001): activar y descartar la misma versión a la vez, y descartar dos veces a la vez. Gana una sola
/// petición y la otra recibe un 409; el catálogo visible queda completo (la versión nueva o la anterior), nunca mezclado ni con aplicaciones deshechas y a la vez activas. Los helpers son una
/// copia privada de los de <c>VersionesPruebas</c>. Códigos, estados y eventos, literales propios (L4). Todo dato es inventado.
/// </summary>
public sealed class ActivarYDescartarALaVezPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static readonly IReadOnlyDictionary<string, string?> Ajustes = new Dictionary<string, string?> { ["Plataforma:Sesion:VidaAccesoMinutos"] = "600" };
    private const string Ruta = "/api/v1/aut/versiones";
    private const string Cabecera = "numeroParte,marca,modelo,anio,motor,region,posicion,lado,fuente,nota\n";

    /// <summary>Los dos códigos 409 con que la petición perdedora puede salir: llegó después del cerrojo y la versión ya cambió de estado o de número de versión.</summary>
    private static readonly string[] Perdedoras = ["aut.version.transicion_invalida", "core.version_obsoleta"];

    private Task<EscenarioDeSesion> EscenarioAsync() => EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, Ajustes);

    private static byte[] Zip(params (string Nombre, byte[] Contenido)[] entradas)
    {
        using var memoria = new MemoryStream();
        using (var zip = new ZipArchive(memoria, ZipArchiveMode.Create, true))
        {
            foreach (var (nombre, contenido) in entradas)
            {
                using var flujo = zip.CreateEntry(nombre).Open();
                flujo.Write(contenido);
            }
        }

        return memoria.ToArray();
    }

    private static (string, byte[]) Csv(string nombre, string texto) => (nombre, Encoding.UTF8.GetBytes(texto));

    private static string Fila(string parte, string posicion = "delantera") =>
        $"{parte},MARCA-PRUEBA,MODELO-PRUEBA,2020,Motor de prueba A,MX,{posicion},ambos,Fuente de prueba,Nota de prueba\n";

    private static byte[] Paquete(string aplicaciones) =>
        Zip(
            Csv("marcas.csv", "clave,nombre\nMARCA-PRUEBA,Marca de prueba\n"),
            Csv("modelos.csv", "marca,clave,nombre\nMARCA-PRUEBA,MODELO-PRUEBA,Modelo de prueba\n"),
            Csv("configuraciones.csv", "marca,modelo,anio,motor,region\nMARCA-PRUEBA,MODELO-PRUEBA,2020,Motor de prueba A,MX\n"),
            Csv("tiposParte.csv", "clave,nombre,nivel,padre,dependeDeMotor\nTIPO-PRUEBA,Tipo de prueba,tipo,,true\n"),
            Csv("partes.csv", "numero,tipoParte,marcaParte,descripcion\nPRB-0001,TIPO-PRUEBA,,Parte uno\nPRB-0002,TIPO-PRUEBA,,Parte dos\nPRB-0003,TIPO-PRUEBA,,Parte tres\n"),
            Csv("aplicaciones.csv", Cabecera + aplicaciones),
            Csv("referenciasCruzadas.csv", "numeroOrigen,numeroDestino,tipo,fuente,nota\nPRB-0001,PRB-0002,equivalente,Fuente de prueba,\n"));

    private static async Task<RespuestaHttp> CargarAsync(EscenarioDeSesion e, string token, int numero, byte[] zip)
    {
        using var contenido = new MultipartFormDataContent();
        contenido.Add(new ByteArrayContent(zip), "archivo", "paquete-de-prueba.zip");
        contenido.Add(new StringContent(numero.ToString(System.Globalization.CultureInfo.InvariantCulture)), "numero");
        using var peticion = new HttpRequestMessage(HttpMethod.Post, Ruta) { Content = contenido };
        peticion.Headers.Add("X-Dispositivo", EscenarioDeSesion.TokenDeDispositivo);
        peticion.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("N"));
        peticion.Headers.TryAddWithoutValidation("Authorization", "Bearer " + token);
        var respuesta = await e.Cliente.SendAsync(peticion);
        var texto = await respuesta.Content.ReadAsStringAsync();
        return new RespuestaHttp(respuesta.StatusCode, texto, texto.Length > 0 ? JsonElement.Parse(texto) : null, respuesta);
    }

    private static Task<RespuestaHttp> AccionAsync(EscenarioDeSesion e, string token, string id, string accion, object cuerpo) =>
        e.ConClaveAsync(HttpMethod.Post, $"{Ruta}/{id}/{accion}", token, cuerpo, Guid.NewGuid().ToString("N"));

    private static string Id(RespuestaHttp r) => r.Cuerpo.GetProperty("id").GetString()!;

    private static string EfectivasSql() =>
        "SELECT COALESCE(GROUP_CONCAT(CONCAT(p.numero_normalizado, '/', a.posicion) ORDER BY p.numero_normalizado, a.posicion SEPARATOR ';'), '') FROM aut_aplicacion a JOIN aut_parte_referencia p ON p.id = a.parte_referencia_id "
        + $"LEFT JOIN aut_version_catalogo v ON v.empresa_id = a.empresa_id AND v.estado = 'activa' WHERE a.empresa_id = UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}') AND a.estado = 'vigente' "
        + "AND (a.version_desde IS NULL OR (v.numero IS NOT NULL AND a.version_desde <= v.numero AND (a.version_hasta IS NULL OR a.version_hasta > v.numero)))";

    private static Task<string> EfectivasAsync(EscenarioDeSesion e) => e.ConsultarEscalarAsync<string>(EfectivasSql());

    private static Task<string> EstadoAsync(EscenarioDeSesion e, string id) =>
        e.ConsultarEscalarAsync<string>($"SELECT estado FROM aut_version_catalogo WHERE id = UUID_TO_BIN('{id}')");

    private static Task<long> BitacoraAsync(EscenarioDeSesion e, string id, string accion) =>
        e.ContarAsync("core_bitacora", $"entidad = 'aut_version_catalogo' AND accion = '{accion}' AND entidad_id = UUID_TO_BIN('{id}')");

    /// <summary>Las peticiones salen juntas: todas esperan la misma puerta, que se abre cuando ya están todas listas.</summary>
    private static async Task<RespuestaHttp[]> ALaVezAsync(params Func<Task<RespuestaHttp>>[] acciones)
    {
        var puerta = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var tareas = acciones.Select(async accion =>
        {
            await puerta.Task.WaitAsync(TimeSpan.FromSeconds(60));
            return await accion();
        }).ToArray();
        puerta.SetResult();
        return await Task.WhenAll(tareas);
    }

    private static void AssertPerdedora(RespuestaHttp r)
    {
        Assert.True(r.Estado == HttpStatusCode.Conflict, r.Texto);
        Assert.Contains(r.Codigo, Perdedoras);
    }

    [Fact(Timeout = 240_000)]
    public async Task IT800_1_activar_y_descartar_a_la_vez_dejan_un_solo_ganador_y_un_409()
    {
        using var e = await EscenarioAsync();
        var admin = await e.AdminAutAsync();
        var carga = await CargarAsync(e, admin, 1, Paquete(Fila("PRB-0001")));
        Assert.Equal(HttpStatusCode.Created, carga.Estado);
        var id = Id(carga);

        var r = await ALaVezAsync(
            () => AccionAsync(e, admin, id, "activar", new { version = 1 }),
            () => AccionAsync(e, admin, id, "descartar", new { motivo = "Paquete de prueba equivocado", version = 1 }));

        Assert.Single(r, x => x.Estado == HttpStatusCode.OK);
        AssertPerdedora(r.Single(x => x.Estado != HttpStatusCode.OK));
        var estado = await EstadoAsync(e, id);
        Assert.Contains(estado, new[] { "activa", "descartada" });
        if (estado == "activa")
        {
            Assert.Equal(1, await e.ContarAsync("aut_version_catalogo", "estado = 'activa'"));
            Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'aut.version.activada'"));
            Assert.Equal((1L, 0L), (await BitacoraAsync(e, id, "activar"), await BitacoraAsync(e, id, "descartar")));
            Assert.Equal("PRB0001/delantera", await EfectivasAsync(e));
        }
        else
        {
            Assert.Equal(0, await e.ContarAsync("aut_version_catalogo", "estado = 'activa'"));
            Assert.Equal(0, await e.ContarAsync("syn_bandeja_salida", "tipo = 'aut.version.activada'"));
            Assert.Equal((0L, 1L), (await BitacoraAsync(e, id, "activar"), await BitacoraAsync(e, id, "descartar")));
            Assert.Equal(string.Empty, await EfectivasAsync(e));
        }
    }

    [Fact(Timeout = 240_000)]
    public async Task IT800_2_dos_descartes_a_la_vez_dejan_uno_solo_y_una_sola_bitacora()
    {
        using var e = await EscenarioAsync();
        var admin = await e.AdminAutAsync();
        var carga = await CargarAsync(e, admin, 1, Paquete(Fila("PRB-0001")));
        Assert.Equal(HttpStatusCode.Created, carga.Estado);
        var id = Id(carga);

        var r = await ALaVezAsync(
            () => AccionAsync(e, admin, id, "descartar", new { motivo = "Primer descarte de prueba", version = 1 }),
            () => AccionAsync(e, admin, id, "descartar", new { motivo = "Segundo descarte de prueba", version = 1 }));

        Assert.Single(r, x => x.Estado == HttpStatusCode.OK);
        AssertPerdedora(r.Single(x => x.Estado != HttpStatusCode.OK));
        Assert.Equal("descartada", await EstadoAsync(e, id));
        Assert.Equal(1, await BitacoraAsync(e, id, "descartar"));
        Assert.Equal(0, await e.ContarAsync("aut_version_catalogo", "estado = 'activa'"));
        Assert.Equal(0, await e.ContarAsync("syn_bandeja_salida", "tipo = 'aut.version.activada'"));
        Assert.Equal(string.Empty, await EfectivasAsync(e));
    }

    [Fact(Timeout = 240_000)]
    public async Task IT800_3_activar_la_nueva_y_descartar_la_anterior_activa_a_la_vez_no_deja_el_catalogo_vacio()
    {
        using var e = await EscenarioAsync();
        var admin = await e.AdminAutAsync();
        var v1 = await CargarAsync(e, admin, 1, Paquete(Fila("PRB-0001")));
        Assert.Equal(HttpStatusCode.Created, v1.Estado);
        var activada = await AccionAsync(e, admin, Id(v1), "activar", new { version = 1 });
        Assert.Equal(HttpStatusCode.OK, activada.Estado);
        var versionDeV1 = activada.Cuerpo.GetProperty("version").GetInt32();
        var v2 = await CargarAsync(e, admin, 2, Paquete(Fila("PRB-0002")));
        Assert.Equal(HttpStatusCode.Created, v2.Estado);

        var r = await ALaVezAsync(
            () => AccionAsync(e, admin, Id(v2), "activar", new { version = 1 }),
            () => AccionAsync(e, admin, Id(v1), "descartar", new { motivo = "Intento de descartar la activa", version = versionDeV1 }));

        Assert.Equal(HttpStatusCode.OK, r[0].Estado);
        AssertPerdedora(r[1]);
        Assert.Equal(("activa", "reemplazada"), (await EstadoAsync(e, Id(v2)), await EstadoAsync(e, Id(v1))));
        Assert.Equal(1, await e.ContarAsync("aut_version_catalogo", "estado = 'activa'"));
        Assert.Equal(0, await BitacoraAsync(e, Id(v1), "descartar"));
        Assert.Equal(2, await e.ContarAsync("syn_bandeja_salida", "tipo = 'aut.version.activada'"));
        Assert.Equal("PRB0002/delantera", await EfectivasAsync(e));
    }
}
