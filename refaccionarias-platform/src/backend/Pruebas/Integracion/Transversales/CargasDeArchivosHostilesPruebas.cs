using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Core.Aplicacion.Transversales;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Transversales;

/// <summary>
/// PS-43 (IT-1001, FR-CORE-016, CP-CORE-55): cargas de archivos hostiles. El nombre del cliente no es ruta ni nombre físico, el tope de la
/// petición está puesto en la ruta y los cuerpos límite (firma parcial, vacío, multiparte truncado) se rechazan sin dejar rastro.
/// </summary>
public sealed partial class CargasDeArchivosHostilesPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql), IDisposable
{
    private readonly List<string> _carpetas = [];

    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3, 4];

    [GeneratedRegex("^[0-9a-f]{32}$")]
    private static partial Regex TreintaYDosHexadecimales();

    public void Dispose()
    {
        foreach (var carpeta in _carpetas)
        {
            Directory.Delete(carpeta, recursive: true);
        }
    }

    private async Task<(EscenarioDeSesion E, string Token, string Carpeta)> EscenarioAsync()
    {
        var carpeta = Directory.CreateTempSubdirectory("plataforma-cargas-hostiles-").FullName;
        _carpetas.Add(carpeta);
        var e = await EscenarioTransversal.CrearAsync(
            MySql, RutaDeMigracionesDelProducto, new Dictionary<string, string?> { ["Plataforma:Archivos:Ruta"] = carpeta }, s => s.AddSingleton<IMedidorDeDisco>(new DiscoDePrueba()));
        var (_, _, token) = await e.AdminCore002Async();
        return (e, token, carpeta);
    }

    private static async Task<RespuestaHttp> Enviar(EscenarioDeSesion e, string token, HttpContent contenido)
    {
        using var peticion = new HttpRequestMessage(HttpMethod.Post, "/api/v1/core/archivos") { Content = contenido };
        peticion.Headers.Add("X-Dispositivo", EscenarioDeSesion.TokenDeDispositivo);
        peticion.Headers.TryAddWithoutValidation("Authorization", "Bearer " + token);
        var respuesta = await e.Cliente.SendAsync(peticion);
        var texto = await respuesta.Content.ReadAsStringAsync();
        System.Text.Json.JsonElement? json = respuesta.Content.Headers.ContentType?.MediaType == "application/json" ? System.Text.Json.JsonElement.Parse(texto) : null;
        return new RespuestaHttp(respuesta.StatusCode, texto, json, respuesta);
    }

    private static Task<RespuestaHttp> Subir(EscenarioDeSesion e, string token, byte[] cuerpo, string nombre, string tipo = "image/png")
    {
        var formulario = new MultipartFormDataContent();
        var archivo = new ByteArrayContent(cuerpo);
        archivo.Headers.ContentType = new MediaTypeHeaderValue(tipo);
        formulario.Add(archivo, "archivo", nombre);
        formulario.Add(new StringContent("pruebat-documento"), "entidad");
        formulario.Add(new StringContent("00000000-0000-7000-8000-0000000000e1"), "entidadId");
        return Enviar(e, token, formulario);
    }

    [Theory(Timeout = 120_000)]
    [InlineData("../../x.png", "x.png")]
    [InlineData("a/b/c.png", "c.png")]
    [InlineData("C:/Windows/x.png", "x.png")]
    public async Task PS43_T1_un_nombre_con_ruta_se_guarda_solo_como_su_ultimo_segmento(string enviado, string esperado)
    {
        var (e, token, _) = await EscenarioAsync();
        using var _e = e;

        var subido = await Subir(e, token, Png, enviado);

        // Resultado exacto por nombre: hoy el servidor acepta y se queda con el último segmento (Archivos.cs: Path.GetFileName).
        Assert.Equal(HttpStatusCode.Created, subido.Estado);
        Assert.Equal(esperado, subido.Propiedad("nombre"));
        Assert.Equal(1, await e.ContarAsync("core_archivo", $"nombre = '{esperado}'"));
        Assert.Equal(1, await e.ContarAsync("core_archivo"));
        Assert.Equal(0, await e.ContarAsync("core_archivo", "nombre LIKE '%/%' OR nombre LIKE '%..%' OR nombre LIKE '%:%'"));
    }

    [Fact(Timeout = 120_000)]
    public async Task PS43_T2_el_archivo_en_disco_lo_nombra_el_servidor_y_no_lleva_el_nombre_del_cliente()
    {
        var (e, token, carpeta) = await EscenarioAsync();
        using var _e = e;

        var subido = await Subir(e, token, Png, "../../secreto-del-cliente.png");

        Assert.Equal(HttpStatusCode.Created, subido.Estado);
        var id = Guid.Parse(subido.Propiedad("id")!);
        var archivos = Directory.GetFiles(carpeta, "*", SearchOption.AllDirectories);
        var unico = Assert.Single(archivos);
        var relativa = Path.GetRelativePath(carpeta, unico).Split(Path.DirectorySeparatorChar);
        Assert.Equal(2, relativa.Length);
        Assert.Equal(EscenarioDeSesion.EmpresaId.ToString("N"), relativa[0]);
        Assert.Equal(id.ToString("N"), relativa[1]);
        Assert.Matches(TreintaYDosHexadecimales(), relativa[1]);
        Assert.DoesNotContain(archivos, a => a.Contains("secreto-del-cliente", StringComparison.Ordinal));
        // Nada se escribió fuera de la carpeta de archivos por el «../..» del cliente.
        Assert.False(File.Exists(Path.Combine(Path.GetDirectoryName(carpeta)!, "secreto-del-cliente.png")));
        Assert.Equal(Png, await File.ReadAllBytesAsync(unico));
    }

    [Fact(Timeout = 120_000)]
    public async Task PS43_T3_la_ruta_de_carga_lleva_el_tope_de_la_peticion_y_la_lectura_no()
    {
        var (e, _, _) = await EscenarioAsync();
        using var _e = e;
        var rutas = e.Servicios.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .Where(r => r.RoutePattern.RawText!.TrimStart('/') == "api/v1/core/archivos")
            .ToList();

        var carga = Assert.Single(rutas, r => r.Metadata.GetMetadata<HttpMethodMetadata>()!.HttpMethods.Contains("POST"));
        var lectura = Assert.Single(rutas, r => r.Metadata.GetMetadata<HttpMethodMetadata>()!.HttpMethods.Contains("GET"));

        // 100 MB (máximo del parámetro de tamaño) + 1 MB de multiparte, con literal propio.
        Assert.Equal(105_906_176L, carga.Metadata.GetMetadata<Microsoft.AspNetCore.Http.Metadata.IRequestSizeLimitMetadata>()?.MaxRequestBodySize);
        Assert.Null(lectura.Metadata.GetMetadata<Microsoft.AspNetCore.Http.Metadata.IRequestSizeLimitMetadata>());
    }

    [Fact(Timeout = 120_000)]
    public async Task PS43_T4a_una_firma_parcial_de_dos_bytes_se_rechaza_como_tipo_no_permitido()
    {
        var (e, token, carpeta) = await EscenarioAsync();
        using var _e = e;

        var respuesta = await Subir(e, token, [0x89, 0x50], "parcial.png");

        Assert.Equal(HttpStatusCode.UnprocessableEntity, respuesta.Estado);
        Assert.Equal("core.archivo.tipo_no_permitido", respuesta.Codigo);
        await SinRastroAsync(e, carpeta);
    }

    [Fact(Timeout = 120_000)]
    public async Task PS43_T4b_un_archivo_vacio_se_rechaza_como_datos_invalidos()
    {
        var (e, token, carpeta) = await EscenarioAsync();
        using var _e = e;

        var respuesta = await Subir(e, token, [], "vacio.png");

        Assert.Equal(HttpStatusCode.UnprocessableEntity, respuesta.Estado);
        Assert.Equal("core.datos_invalidos", respuesta.Codigo);
        await SinRastroAsync(e, carpeta);
    }

    [Fact(Timeout = 120_000)]
    public async Task PS43_T4c_un_multiparte_truncado_responde_400()
    {
        var (e, token, carpeta) = await EscenarioAsync();
        using var _e = e;
        var truncado = new StringContent("--frontera\r\nContent-Disposition: form-data; name=\"archivo\"; filename=\"a.png\"\r\nContent-Type: image/png\r\n\r\ncontenido sin cierre", Encoding.ASCII);
        truncado.Headers.ContentType = MediaTypeHeaderValue.Parse("multipart/form-data; boundary=frontera");

        var respuesta = await Enviar(e, token, truncado);

        Assert.Equal(HttpStatusCode.BadRequest, respuesta.Estado);
        await SinRastroAsync(e, carpeta);
    }

    private static async Task SinRastroAsync(EscenarioDeSesion e, string carpeta)
    {
        Assert.Equal(0, await e.ContarAsync("core_archivo"));
        Assert.Equal(0, await e.ContarAsync("core_archivo_vinculo"));
        Assert.Empty(Directory.GetFiles(carpeta, "*", SearchOption.AllDirectories));
    }
}
