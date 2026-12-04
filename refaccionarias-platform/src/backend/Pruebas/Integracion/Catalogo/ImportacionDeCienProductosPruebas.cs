using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Catalogo;

/// <summary>CP-CAT-02 / AC-CAT-02 (BR-CAT-001): archivo de 100 productos con 2 códigos repetidos. Literales propios (L4). Datos ficticios.</summary>
public sealed class ImportacionDeCienProductosPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    [Fact(Timeout = 300_000)]
    public async Task CP_CAT_02_AC_CAT_02_100_productos_con_2_codigos_repetidos_no_crea_ninguno_y_el_reporte_indica_las_2_filas()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, new Dictionary<string, string?> { ["Plataforma:Sesion:VidaAccesoMinutos"] = "600" });
        var admin = await e.UsuarioAsync("admin");
        _ = await e.UnidadAsync(admin, "PZA");
        // 98 códigos distintos y, al final, 2 que repiten uno anterior: 100 productos. Con encabezado, las repetidas son las líneas 100 y 101 del archivo.
        var codigos = Enumerable.Range(1, 98).Select(i => "CIEN-" + i.ToString("000", CultureInfo.InvariantCulture)).Append("CIEN-007").Append("CIEN-042").ToList();
        var csv = "codigo,nombre,tipo,unidad\n" + string.Concat(codigos.Select((c, i) => $"{c},Producto ficticio {i + 1},producto,PZA\n"));
        Assert.Equal(100, codigos.Count);

        var simulada = await ImportarAsync(e, admin, csv, simular: true);
        Assert.True(simulada.Estado == HttpStatusCode.Created, simulada.Texto);
        Assert.Equal(2, simulada.Cuerpo.GetProperty("filasConError").GetInt32());

        var real = await ImportarAsync(e, admin, csv, simular: false, huella: simulada.Propiedad("huella"));
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "cat.importacion.con_errores"), (real.Estado, real.Codigo));
        Assert.Equal(0, await e.ContarAsync("cat_concepto"));

        var reporte = await e.ObtenerAsync($"/api/v1/cat/importaciones/{real.Propiedad("importacionId")}", admin);
        var errores = reporte.Cuerpo.GetProperty("errores").EnumerateArray().ToList();
        Assert.Equal(2, errores.Count);
        Assert.All(errores, x => Assert.Equal("cat.importacion.fila_repetida", x.GetProperty("codigo").GetString()));
        Assert.Equal([100, 101], errores.Select(x => x.GetProperty("fila").GetInt32()).Order());
    }

    private static async Task<RespuestaHttp> ImportarAsync(EscenarioDeSesion e, string token, string csv, bool simular, string? huella = null)
    {
        using var contenido = new MultipartFormDataContent
        {
            { new ByteArrayContent(Encoding.UTF8.GetBytes(csv)), "archivo", "cien.csv" },
            { new StringContent(simular ? "true" : "false"), "simular" },
        };
        if (huella is not null)
        {
            contenido.Add(new StringContent(huella), "huella");
        }

        using var peticion = new HttpRequestMessage(HttpMethod.Post, "/api/v1/cat/importaciones") { Content = contenido };
        peticion.Headers.Add("X-Dispositivo", EscenarioDeSesion.TokenDeDispositivo);
        peticion.Headers.TryAddWithoutValidation("Authorization", "Bearer " + token);
        var respuesta = await e.Cliente.SendAsync(peticion);
        var texto = await respuesta.Content.ReadAsStringAsync();
        return new RespuestaHttp(respuesta.StatusCode, texto, texto.Length > 0 ? JsonElement.Parse(texto) : null, respuesta);
    }
}
