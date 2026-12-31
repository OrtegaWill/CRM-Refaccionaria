using System.Text;
using Microsoft.AspNetCore.Http;
using Plataforma.Compartido.Rutas;
using Xunit;

namespace Plataforma.Pruebas.Unitarias.Compartido;

/// <summary>IT-1420 (catalogo-api §1): <c>LeerAsync</c> trata un <c>charset</c> que .NET no reconoce como petición mal formada y sigue leyendo los que sí. Datos ficticios.</summary>
public sealed class LecturaConCharsetPruebas
{
    private sealed record Cuerpo(string? Nombre);

    private static Task<Cuerpo?> LeerAsync(string parametro, Encoding codificacion)
    {
        var http = new DefaultHttpContext();
        http.Request.ContentType = "application/json" + parametro;
        http.Request.Body = new MemoryStream(codificacion.GetBytes("{\"nombre\":\"Peña\"}"));
        return RespuestasApi.LeerAsync<Cuerpo>(http, CancellationToken.None);
    }

    [Theory]
    [InlineData("; charset=no-existe")]
    [InlineData("; charset=utf-7")]
    [InlineData("; charset=\"utf-8\"")]
    public async Task AC_1420_1_charset_no_reconocido_devuelve_null(string parametro) =>
        Assert.Null(await LeerAsync(parametro, Encoding.UTF8));

    [Theory]
    [InlineData("")]
    [InlineData("; charset=utf-8")]
    [InlineData("; charset=UTF-8")]
    public async Task AC_1420_1_charset_reconocido_devuelve_el_objeto(string parametro) =>
        Assert.Equal("Peña", (await LeerAsync(parametro, Encoding.UTF8))?.Nombre);

    [Theory]
    [InlineData("us-ascii", "us-ascii", "Pe?a")]
    [InlineData("utf-16", "utf-16", "Peña")]
    public async Task AC_1420_1_otro_charset_reconocido_se_lee_con_el(string charset, string codificacion, string esperado) =>
        Assert.Equal(esperado, (await LeerAsync("; charset=" + charset, Encoding.GetEncoding(codificacion)))?.Nombre);
}
