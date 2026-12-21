using System.Net;
using System.Text;
using Plataforma.Catalogo.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Catalogo;

/// <summary>
/// DEC-125 puntos 5 y 6 (IT-028): la plantilla de importación se descarga vacía y con BOM, el CSV de Excel (Windows-1252) se lee igual que el UTF-8, un
/// .xlsx responde un 422 que pide guardarlo como CSV, y una lista nueva sin «impuestoIncluido» toma el valor de la empresa.
/// </summary>
public sealed class ImportacionYListasPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static readonly IReadOnlyDictionary<string, string?> Ajustes = new Dictionary<string, string?> { ["Plataforma:Sesion:VidaAccesoMinutos"] = "600" };

    private Task<EscenarioDeSesion> EscenarioAsync() => EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, Ajustes);

    private static async Task<RespuestaHttp> Importar(EscenarioDeSesion e, string token, byte[] bytes, string nombre, bool simular, string? huella = null, string? clave = null, string? separador = null)
    {
        using var contenido = separador is null ? new MultipartFormDataContent() : new MultipartFormDataContent(separador);
        contenido.Add(new ByteArrayContent(bytes), "archivo", nombre);
        contenido.Add(new StringContent(simular ? "true" : "false"), "simular");
        if (huella is not null)
        {
            contenido.Add(new StringContent(huella), "huella");
        }

        using var peticion = new HttpRequestMessage(HttpMethod.Post, "/api/v1/cat/importaciones") { Content = contenido };
        peticion.Headers.Add("X-Dispositivo", EscenarioDeSesion.TokenDeDispositivo);
        if (clave is not null)
        {
            peticion.Headers.Add("Idempotency-Key", clave);
        }

        peticion.Headers.TryAddWithoutValidation("Authorization", "Bearer " + token);
        var respuesta = await e.Cliente.SendAsync(peticion);
        var texto = await respuesta.Content.ReadAsStringAsync();
        return new RespuestaHttp(respuesta.StatusCode, texto, texto.Length > 0 ? System.Text.Json.JsonElement.Parse(texto) : null, respuesta);
    }

    [Fact(Timeout = 180_000)]
    public async Task BR_CORE_IDEMPOTENCIA_el_reintento_de_la_importacion_con_otro_separador_devuelve_lo_guardado_y_un_cuerpo_distinto_da_422()
    {
        using var e = await EscenarioAsync();
        var admin = await e.UsuarioAsync("admin");
        _ = await e.UnidadAsync(admin, "PZA");
        var bytes = Encoding.UTF8.GetBytes("codigo,nombre,tipo,unidad\nMP-1,Pieza de prueba,producto,PZA\n");
        var primera = await Importar(e, admin, bytes, "a.csv", simular: true, clave: "clave-imp-1", separador: "separador-uno-A1");
        Assert.Equal(HttpStatusCode.Created, primera.Estado);
        var antes = await e.ContarAsync("core_idempotencia");

        var reintento = await Importar(e, admin, bytes, "a.csv", simular: true, clave: "clave-imp-1", separador: "otro-separador-B22");
        Assert.Equal(HttpStatusCode.Created, reintento.Estado);
        Assert.Equal(primera.Texto, reintento.Texto);
        Assert.Equal("true", reintento.Original.Headers.GetValues("Idempotency-Replayed").Single());
        Assert.Equal(antes, await e.ContarAsync("core_idempotencia"));

        var otroByte = (byte[])bytes.Clone();
        otroByte[^5] ^= 0x01;
        Assert.Equal("core.idempotencia.cuerpo_distinto", (await Importar(e, admin, otroByte, "a.csv", simular: true, clave: "clave-imp-1", separador: "tercero-C")).Codigo);
        Assert.Equal("core.idempotencia.cuerpo_distinto", (await Importar(e, admin, bytes, "a.csv", simular: false, clave: "clave-imp-1", separador: "tercero-C")).Codigo);
        Assert.Equal("core.idempotencia.cuerpo_distinto", (await Importar(e, admin, bytes, "otro.csv", simular: true, clave: "clave-imp-1", separador: "tercero-C")).Codigo);
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_IT028_plantilla_se_descarga_como_CSV_UTF8_con_BOM_solo_con_encabezados_y_exige_administrar()
    {
        using var e = await EscenarioAsync();
        var admin = await e.UsuarioAsync("admin");
        var lector = await e.UsuarioAsync("lector", PermisosDeCatalogo.ProductoConsultar);

        using var peticion = new HttpRequestMessage(HttpMethod.Get, "/api/v1/cat/importaciones/plantilla");
        peticion.Headers.Add("X-Dispositivo", EscenarioDeSesion.TokenDeDispositivo);
        peticion.Headers.TryAddWithoutValidation("Authorization", "Bearer " + admin);
        var respuesta = await e.Cliente.SendAsync(peticion);
        var bytes = await respuesta.Content.ReadAsByteArrayAsync();

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        Assert.Equal("text/csv", respuesta.Content.Headers.ContentType?.MediaType);
        Assert.Equal("utf-8", respuesta.Content.Headers.ContentType?.CharSet);
        Assert.Equal([0xEF, 0xBB, 0xBF], bytes[..3]);
        Assert.Equal("codigo,nombre,tipo,unidad,categoria,marca,descripcion,costo_referencia,codigo_barras,lista,precio,impuesto\r\n", Encoding.UTF8.GetString(bytes[3..]));
        Assert.Equal(HttpStatusCode.Forbidden, (await e.ObtenerAsync("/api/v1/cat/importaciones/plantilla", lector)).Estado);
    }

    [Fact(Timeout = 180_000)]
    public async Task AC_IT028_6_el_CSV_en_UTF8_con_y_sin_BOM_y_en_Windows1252_se_lee_con_los_mismos_acentos_y_enes()
    {
        using var e = await EscenarioAsync();
        var admin = await e.UsuarioAsync("admin");
        _ = await e.UnidadAsync(admin, "PZA");
        const string Nombre = "Tapón de cárter, niño; ÑANDÚ";
        var windows = CodePagesEncodingProvider.Instance.GetEncoding(1252, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback)!;
        var variantes = new (string Codigo, byte[] Bytes)[]
        {
            ("U-SIN", new UTF8Encoding(false).GetBytes($"codigo,nombre,tipo,unidad\nU-SIN,\"{Nombre}\",producto,PZA\n")),
            ("U-CON", [.. new UTF8Encoding(true).GetPreamble(), .. new UTF8Encoding(false).GetBytes($"codigo,nombre,tipo,unidad\nU-CON,\"{Nombre}\",producto,PZA\n")]),
            ("W-1252", windows.GetBytes($"codigo,nombre,tipo,unidad\nW-1252,\"{Nombre}\",producto,PZA\n")),
        };
        // Sanidad: el de Windows-1252 no es UTF-8 válido, y por eso la prueba tiene sentido.
        Assert.Throws<DecoderFallbackException>(() => new UTF8Encoding(false, true).GetString(variantes[2].Bytes));

        foreach (var (codigo, bytes) in variantes)
        {
            var simulada = await Importar(e, admin, bytes, codigo + ".csv", simular: true);
            Assert.True(simulada.Estado == HttpStatusCode.Created, codigo + ": " + simulada.Texto);
            var aplicada = await Importar(e, admin, bytes, codigo + ".csv", simular: false, huella: simulada.Propiedad("huella"));
            Assert.True(aplicada.Estado == HttpStatusCode.Created, codigo + ": " + aplicada.Texto);
            Assert.Equal(Nombre, await e.ConsultarEscalarAsync<string>($"SELECT nombre FROM cat_concepto WHERE codigo = '{codigo}'"));
        }
    }

    [Theory(Timeout = 120_000)]
    [InlineData("inventario.xlsx", new byte[] { 0x50, 0x4B, 3, 4, 20, 0 })]
    [InlineData("disfrazado.csv", new byte[] { 0x50, 0x4B, 3, 4, 20, 0 })]
    public async Task AC_IT028_6_un_archivo_de_Excel_responde_422_que_pide_guardarlo_como_CSV(string nombre, byte[] bytes)
    {
        using var e = await EscenarioAsync();
        var admin = await e.UsuarioAsync("admin");

        var r = await Importar(e, admin, bytes, nombre, simular: true);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, r.Estado);
        Assert.Equal("cat.importacion.archivo_no_valido", r.Codigo);
        Assert.Contains("CSV", r.Texto, StringComparison.Ordinal);
        Assert.Equal(0, await e.ContarAsync("cat_importacion"));
    }

    [Theory(Timeout = 120_000)]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AC_IT028_5_una_lista_nueva_sin_impuesto_incluido_toma_el_valor_de_la_empresa_y_el_explicito_manda(bool empresaConImpuesto)
    {
        using var e = await EscenarioAsync();
        var admin = await e.UsuarioAsync("admin");
        await e.EjecutarAsync($"UPDATE core_empresa SET precios_con_impuesto = {(empresaConImpuesto ? 1 : 0)} WHERE id = UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}')");

        var omitida = await e.PublicarAsync("/api/v1/cat/listas-precio", admin, new { clave = "OMITIDA", nombre = "Sin valor" });
        var contraria = await e.PublicarAsync("/api/v1/cat/listas-precio", admin, new { clave = "EXPLICITA", nombre = "Con valor", impuestoIncluido = !empresaConImpuesto });

        Assert.Equal(HttpStatusCode.Created, omitida.Estado);
        Assert.Equal(empresaConImpuesto, omitida.Cuerpo.GetProperty("impuestoIncluido").GetBoolean());
        Assert.Equal(!empresaConImpuesto, contraria.Cuerpo.GetProperty("impuestoIncluido").GetBoolean());
    }
}
