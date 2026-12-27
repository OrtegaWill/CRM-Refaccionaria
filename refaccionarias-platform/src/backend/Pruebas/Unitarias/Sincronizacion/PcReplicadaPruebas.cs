using System.Text.Json;
using Plataforma.Sincronizacion.Aplicacion;
using Xunit;

namespace Plataforma.Pruebas.Unitarias.Sincronizacion;

/// <summary>
/// IT-857 (SPEC-SYN-001 §7; ADR-018 decisión 2): el contrato de <c>syn.pc.actualizada</c> v1 con la huella opcional, compatible hacia atrás y hacia delante.
/// Literales propios (L4): la huella se compara contra los bytes escritos aquí, no contra lo que el código devuelve.
/// </summary>
public sealed class PcReplicadaPruebas
{
    private const string Huella32EnHex = "A1B2C3D4E5F60718293A4B5C6D7E8F90A1B2C3D4E5F60718293A4B5C6D7E8F90";
    private const string Huella32EnBase64 = "obLD1OX2BxgpOktcbX6PkKGyw9Tl9gcYKTpLXG1+j5A=";
    private const string Id = "00000000-0000-7000-8000-000000857001";
    private const string Empresa = "00000000-0000-7000-8000-000000857002";
    private const string Sucursal = "00000000-0000-7000-8000-000000857003";

    private static string Json(string extra) =>
        "{\"id\":\"" + Id + "\",\"empresaId\":\"" + Empresa + "\",\"sucursalId\":\"" + Sucursal
        + "\",\"nombre\":\"caja-857\",\"tipo\":\"caja\",\"estado\":\"activa\",\"clavePublica\":\"clave-ficticia\",\"activadaEn\":\"2026-12-24T10:00:00+00:00\",\"version\":3" + extra + "}";

    [Fact]
    public void IT857_U1_un_json_v1_sin_huella_se_lee_con_huella_nula()
    {
        var pc = PcsEnElCentral.Leer(Json(string.Empty));

        Assert.NotNull(pc);
        Assert.Null(pc.Huella);
        Assert.Equal("clave-ficticia", pc.ClavePublica);
        Assert.Equal(3, pc.Version);
    }

    [Fact]
    public void IT857_U2_una_huella_nula_explicita_tambien_es_sin_huella()
    {
        Assert.Null(PcsEnElCentral.Leer(Json(",\"huella\":null"))!.Huella);
    }

    [Fact]
    public void IT857_U3_un_json_con_una_propiedad_desconocida_no_falla_como_lo_lee_el_central_anterior()
    {
        var pc = PcsEnElCentral.Leer(Json(",\"propiedadDelFuturo\":{\"x\":1}"));

        Assert.NotNull(pc);
        Assert.Equal("caja-857", pc.Nombre);
    }

    [Fact]
    public void IT857_U4_la_huella_de_32_bytes_se_lee_y_se_serializa_en_base64_sin_perder_un_byte()
    {
        var esperada = Convert.FromHexString(Huella32EnHex);

        var leida = PcsEnElCentral.Leer(Json(",\"huella\":\"" + Huella32EnBase64 + "\""))!;
        Assert.Equal(esperada, leida.Huella);

        var texto = PcsEnElCentral.Serializar(leida);
        using var documento = JsonDocument.Parse(texto);
        Assert.Equal(Huella32EnBase64, documento.RootElement.GetProperty("huella").GetString());
        Assert.Equal(esperada, PcsEnElCentral.Leer(texto)!.Huella);
    }

    [Fact]
    public void IT857_U5_el_constructor_de_nueve_argumentos_sigue_compilando_y_deja_la_huella_nula()
    {
        var pc = new PcReplicada(Guid.Parse(Id), Guid.Parse(Empresa), Guid.Parse(Sucursal), "caja-857", "caja", "activa", "x", null, 1);

        Assert.Null(pc.Huella);
    }

    [Fact]
    public void IT857_U6_el_tipo_y_la_version_del_evento_no_cambian()
    {
        Assert.Equal(1, PcsEnElCentral.VersionDelEvento);
        Assert.Equal("syn.pc.actualizada", PcsEnElCentral.TipoDeEvento);
    }

    [Fact]
    public void IT857_U7_el_cuerpo_serializado_tiene_solo_las_propiedades_permitidas()
    {
        var pc = new PcReplicada(
            Guid.Parse(Id), Guid.Parse(Empresa), Guid.Parse(Sucursal), "caja-857", "caja", "activa", null, null, 2, Convert.FromHexString(Huella32EnHex));

        using var documento = JsonDocument.Parse(PcsEnElCentral.Serializar(pc));

        Assert.Equal(
            ["activadaEn", "clavePublica", "empresaId", "estado", "huella", "id", "nombre", "sucursalId", "tipo", "version"],
            documento.RootElement.EnumerateObject().Select(p => p.Name).OrderBy(n => n, StringComparer.Ordinal).ToArray());
    }
}
