using System.Net;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Transversales;

/// <summary>
/// IT-039 (DEC-143, punto 1): el prefijo de una serie no puede estar vacío, repetido en la empresa ni terminar en dígito; antes del primer folio se corrige,
/// después no. Por HTTP, contra el anfitrión real. Los códigos de error son literales de la especificación.
/// </summary>
public sealed class SeriesDeFolioPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static readonly IReadOnlyDictionary<string, string?> Ajustes = new Dictionary<string, string?> { ["Plataforma:Sesion:VidaAccesoMinutos"] = "600" };

    private const string Series = "/api/v1/core/series";

    private static Task<RespuestaHttp> Crear(EscenarioDeSesion e, string token, string tipo, string? prefijo) =>
        e.PublicarAsync(Series, token, new { tipoDocumento = tipo, prefijo, siguiente = 1, longitud = 6 });

    private static Task<RespuestaHttp> Documento(EscenarioDeSesion e, string token) =>
        e.EnviarAsync(HttpMethod.Post, "/api/v1/pruebat/documento", token, new { falla = false }, EscenarioDeSesion.LaDeDesarrollo);

    [Theory(Timeout = 120_000)]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("AB1")]
    [InlineData("S1V-1")]
    [InlineData("DEMASIADOLARGO-")]
    public async Task AC_IT039_2_un_prefijo_vacio_que_termina_en_digito_o_muy_largo_se_rechaza(string? prefijo)
    {
        using var e = await EscenarioTransversal.CrearAsync(MySql, RutaDeMigracionesDelProducto, Ajustes);
        var (_, _, admin) = await e.AdminCore002Async();

        var r = await Crear(e, admin, "pruebat-documento", prefijo);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, r.Estado);
        Assert.Equal("core.datos_invalidos", r.Codigo);
        Assert.Equal(0, await e.ContarAsync("core_serie_folio"));
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_IT039_2_un_prefijo_repetido_en_la_empresa_se_rechaza_al_crear_y_al_corregir()
    {
        using var e = await EscenarioTransversal.CrearAsync(MySql, RutaDeMigracionesDelProducto, Ajustes);
        var (_, _, admin) = await e.AdminCore002Async();
        Assert.Equal(HttpStatusCode.Created, (await Crear(e, admin, "pruebat-documento", "S1X-")).Estado);

        var repetida = await Crear(e, admin, "pruebat-otro", "S1X-");
        var otra = await Crear(e, admin, "pruebat-otro", "S1Y-");
        var corrige = await e.ReemplazarAsync($"/api/v1/core/series/{otra.Propiedad("id")}", admin, new { prefijo = "S1X-", version = 1 });

        Assert.Equal("core.serie.prefijo_repetido", repetida.Codigo);
        Assert.Equal(HttpStatusCode.Created, otra.Estado);
        Assert.Equal("core.serie.prefijo_repetido", corrige.Codigo);
        Assert.Equal(2, await e.ContarAsync("core_serie_folio"));
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_IT039_2_una_serie_sin_folios_se_corrige_y_con_folios_no_se_cambia_su_prefijo_ni_su_longitud()
    {
        using var e = await EscenarioTransversal.CrearAsync(MySql, RutaDeMigracionesDelProducto, Ajustes);
        var (_, _, admin) = await e.AdminCore002Async();
        var (_, capturista) = await e.UsuarioConLimitesAsync("capturista", (ModuloTransversalesPrueba.CrearDocumento, null));
        var serie = await Crear(e, admin, ModuloTransversalesPrueba.TipoDeFolio, "AA-");
        var id = serie.Propiedad("id");

        var antes = await e.ReemplazarAsync($"/api/v1/core/series/{id}", admin, new { prefijo = "BB-", longitud = 8, version = 1 });
        Assert.Equal(HttpStatusCode.OK, antes.Estado);
        Assert.Equal("BB-", antes.Propiedad("prefijo"));
        Assert.Equal("BB-00000001", (await Documento(e, capturista)).Propiedad("folio"));

        var prefijo = await e.ReemplazarAsync($"/api/v1/core/series/{id}", admin, new { prefijo = "CC-", version = 2 });
        var longitud = await e.ReemplazarAsync($"/api/v1/core/series/{id}", admin, new { longitud = 5, version = 2 });
        var desactivar = await e.ReemplazarAsync($"/api/v1/core/series/{id}", admin, new { activa = false, version = 2 });
        var sinCambio = await e.ReemplazarAsync($"/api/v1/core/series/{id}", admin, new { prefijo = "BB-", longitud = 8, siguiente = 10, version = 3 });

        Assert.Equal("core.serie.con_folios", prefijo.Codigo);
        Assert.Equal("core.serie.con_folios", longitud.Codigo);
        Assert.Equal(HttpStatusCode.OK, desactivar.Estado);
        Assert.Equal(HttpStatusCode.OK, sinCambio.Estado);
        Assert.Equal("BB-|8|1", await e.ConsultarEscalarAsync<string>("SELECT CONCAT_WS('|', prefijo, longitud, folios_emitidos) FROM core_serie_folio"));
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_IT039_2_cambiar_el_prefijo_a_la_vez_que_sale_el_primer_folio_nunca_deja_un_folio_con_el_prefijo_viejo_y_la_serie_con_otro()
    {
        using var e = await EscenarioTransversal.CrearAsync(MySql, RutaDeMigracionesDelProducto, Ajustes);
        var (_, _, admin) = await e.AdminCore002Async();
        var (_, capturista) = await e.UsuarioConLimitesAsync("capturista", (ModuloTransversalesPrueba.CrearDocumento, null));
        var id = (await Crear(e, admin, ModuloTransversalesPrueba.TipoDeFolio, "AA-")).Propiedad("id");

        var cambio = Task.Run(() => e.ReemplazarAsync($"/api/v1/core/series/{id}", admin, new { prefijo = "CC-", version = 1 }));
        var folio = Task.Run(() => Documento(e, capturista));
        var respuestas = await Task.WhenAll(cambio, folio);

        var emitido = respuestas[1].Propiedad("folio")!;
        var prefijoFinal = await e.ConsultarEscalarAsync<string>("SELECT prefijo FROM core_serie_folio");
        Assert.Equal(HttpStatusCode.Created, respuestas[1].Estado);
        // O el cambio ganó (el primer folio ya sale con el prefijo nuevo) o perdió y se rechazó: nunca las dos cosas.
        if (respuestas[0].Estado == HttpStatusCode.OK)
        {
            Assert.Equal("CC-000001", emitido);
            Assert.Equal("CC-", prefijoFinal);
        }
        else
        {
            Assert.Equal("core.serie.con_folios", respuestas[0].Codigo);
            Assert.Equal("AA-000001", emitido);
            Assert.Equal("AA-", prefijoFinal);
        }
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_IT039_1_una_sucursal_nueva_por_administracion_nace_con_sus_20_series()
    {
        using var e = await EscenarioTransversal.CrearAsync(MySql, RutaDeMigracionesDelProducto, Ajustes);
        var (_, _, admin) = await e.AdminCore002Async();

        var r = await e.PublicarAsync("/api/v1/core/sucursales", admin, new { codigo = "S8", nombre = "Sucursal Dos" });

        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        var id = r.Propiedad("id")!;
        Assert.Equal(20, await e.ContarAsync("core_serie_folio", $"sucursal_id = UUID_TO_BIN('{id}')"));
        Assert.Equal("S8V-000001", await e.ConsultarEscalarAsync<string>($"SELECT CONCAT(prefijo, LPAD(siguiente, longitud, '0')) FROM core_serie_folio WHERE sucursal_id = UUID_TO_BIN('{id}') AND tipo_documento = 'ven.documento'"));
        Assert.Equal("S8T-000001", await e.ConsultarEscalarAsync<string>($"SELECT CONCAT(prefijo, LPAD(siguiente, longitud, '0')) FROM core_serie_folio WHERE sucursal_id = UUID_TO_BIN('{id}') AND tipo_documento = 'inv.traspaso'"));
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_IT039_1_si_las_series_de_la_sucursal_nueva_fallan_no_queda_ni_sucursal_ni_series()
    {
        using var e = await EscenarioTransversal.CrearAsync(MySql, RutaDeMigracionesDelProducto, Ajustes);
        var (_, _, admin) = await e.AdminCore002Async();
        // Todos los prefijos posibles de la serie de ventas de S8 ya los usa otra serie: crear las de S8 falla después de insertar la sucursal.
        for (var intento = 0; intento < 60; intento++)
        {
            _ = await Crear(e, admin, $"ocupa.{intento}", Plataforma.Core.Dominio.SeriesDeFolio.Prefijo("S8", 'V', intento));
        }

        var antes = await e.ContarAsync("core_sucursal");
        var r = await e.PublicarAsync("/api/v1/core/sucursales", admin, new { codigo = "S8", nombre = "Sucursal Dos" });

        Assert.NotEqual(HttpStatusCode.Created, r.Estado);
        Assert.Equal(antes, await e.ContarAsync("core_sucursal"));
        Assert.Equal(0, await e.ContarAsync("core_serie_folio", "tipo_documento = 'ven.cotizacion'"));
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_IT039_2_corregir_prefijos_y_emitir_folios_a_la_vez_no_produce_bloqueos_mutuos()
    {
        using var e = await EscenarioTransversal.CrearAsync(MySql, RutaDeMigracionesDelProducto, Ajustes);
        var (_, _, admin) = await e.AdminCore002Async();
        var (_, capturista) = await e.UsuarioConLimitesAsync("capturista", (ModuloTransversalesPrueba.CrearDocumento, null));
        var id = (await Crear(e, admin, ModuloTransversalesPrueba.TipoDeFolio, "AA-")).Propiedad("id");

        var tareas = Enumerable.Range(0, 8).Select(i => Task.Run(() => e.ReemplazarAsync($"/api/v1/core/series/{id}", admin, new { prefijo = $"P{(char)('A' + i)}-", version = 1 })))
            .Concat(Enumerable.Range(0, 8).Select(_ => Task.Run(() => Documento(e, capturista)))).ToArray();
        var respuestas = await Task.WhenAll(tareas);

        Assert.All(respuestas, r => Assert.True(r.Estado is HttpStatusCode.OK or HttpStatusCode.Created or HttpStatusCode.Conflict or HttpStatusCode.UnprocessableEntity, $"{r.Estado} {r.Texto}"));
    }
}
