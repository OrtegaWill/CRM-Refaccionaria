using System.Net;
using System.Text.Json;
using Plataforma.Catalogo.Contratos;
using Plataforma.Core.Dominio;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Catalogo;

/// <summary>
/// IT-607 (SPEC-CAT-002 §5 y §6, DV2-12; segunda mitad de AC-V2-06): <c>GET /cat/precios-sucursal/fuera-de-politica</c> lista los precios abiertos o programados de la
/// sucursal de la sesión que hoy (o en su inicio, si es futuro) no se aplicarían, con su motivo. Ruta, permiso, motivos y campos con literales propios (L4); los
/// porcentajes e importes son de ejemplo, no datos del negocio (DP-26).
/// </summary>
public sealed class FueraDePoliticaPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static readonly IReadOnlyDictionary<string, string?> Ajustes = new Dictionary<string, string?> { ["Plataforma:Sesion:VidaAccesoMinutos"] = "600" };
    private const string Politicas = "/api/v1/cat/politicas-precio-sucursal";
    private const string Precios = "/api/v1/cat/precios-sucursal";
    private const string Fuera = "/api/v1/cat/precios-sucursal/fuera-de-politica";

    private sealed record Base(EscenarioDeSesion E, string Admin, string Gerente, string Lista, string A, string B, string C);

    /// <summary>Tres conceptos con precio de empresa 100.00 en la lista y una política de -10 % a +5 %.</summary>
    private async Task<Base> BaseAsync()
    {
        var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, Ajustes);
        var admin = await e.UsuarioAsync("admin", [.. EscenarioCatalogo.TodosLosPermisos, PermisosDeCatalogo.PrecioSucursalAdministrar]);
        _ = await e.CrearUsuarioConRolAsync("gerente", [PermisosDeCatalogo.PrecioSucursalAdministrar, PermisosDeCatalogo.PrecioConsultar], TipoDeAlcance.Sucursal);
        var gerente = await e.TokenDeAsync("gerente");
        var unidad = await e.UnidadAsync(admin);
        var lista = await e.ListaAsync(admin);
        var ids = new List<string>();
        foreach (var codigo in new[] { "FP-A", "FP-B", "FP-C" })
        {
            var r = await e.ConceptoAsync(admin, unidad, codigo);
            Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
            ids.Add(r.Propiedad("id")!);
            Assert.Equal(HttpStatusCode.Created, (await e.PrecioAsync(admin, ids[^1], lista, 100m)).Estado);
        }

        var politica = await e.ReemplazarAsync(Politicas, admin, new { listaPrecioId = lista, variacionMinPct = -10m, variacionMaxPct = 5m });
        Assert.True(politica.Estado == HttpStatusCode.OK, politica.Texto);
        return new Base(e, admin, gerente, lista, ids[0], ids[1], ids[2]);
    }

    private static async Task<string> PrecioAsync(Base b, string concepto, decimal importe, DateTimeOffset? desde = null)
    {
        var r = await b.E.PublicarAsync(Precios, b.Gerente, new { conceptoId = concepto, listaPrecioId = b.Lista, importe, motivo = "Competencia local", vigenteDesde = desde });
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        return r.Cuerpo.GetProperty("precio").GetProperty("id").GetString()!;
    }

    private static async Task<JsonElement> FueraAsync(Base b, string consulta = "")
    {
        var r = await b.E.ObtenerAsync(Fuera + consulta, b.Gerente);
        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
        return r.Cuerpo;
    }

    private static JsonElement Uno(JsonElement pagina, string id) => pagina.GetProperty("datos").EnumerateArray().Single(x => x.GetProperty("id").GetString() == id);

    [Fact(Timeout = 120_000)]
    public async Task AC_V2_06_la_politica_cambiada_deja_fuera_el_precio_y_el_limite_exacto_no_sale()
    {
        var b = await BaseAsync();
        using var e = b.E;
        var a = await PrecioAsync(b, b.A, 95m);
        _ = await PrecioAsync(b, b.B, 97m);
        Assert.Equal(0, (await FueraAsync(b)).GetProperty("total").GetInt32());

        // La política cambia a -3 % a +5 %: A (95.00) queda fuera; B (97.00, el mínimo exacto) sigue dentro.
        var cambio = await e.ReemplazarAsync(Politicas, b.Admin, new { listaPrecioId = b.Lista, variacionMinPct = -3m, version = 1 });
        Assert.True(cambio.Estado == HttpStatusCode.OK, cambio.Texto);

        var pagina = await FueraAsync(b);
        Assert.Equal(1, pagina.GetProperty("total").GetInt32());
        var x = Uno(pagina, a);
        Assert.Equal("fueraDeRango", x.GetProperty("motivo").GetString());
        Assert.Equal(95.00m, x.GetProperty("importe").GetDecimal());
        Assert.Equal(100.00m, x.GetProperty("precioEmpresa").GetDecimal());
        Assert.Equal(97.00m, x.GetProperty("rango").GetProperty("minimo").GetDecimal());
        Assert.Equal(105.00m, x.GetProperty("rango").GetProperty("maximo").GetDecimal());
        Assert.Equal(b.A, x.GetProperty("conceptoId").GetString());
        Assert.Equal("FP-A", x.GetProperty("concepto").GetProperty("codigo").GetString());
        Assert.False(x.TryGetProperty("costoReferencia", out _));

        // Un centavo debajo del mínimo exacto también sale.
        e.Reloj.Avanzar(TimeSpan.FromMinutes(1));
        await e.EjecutarAsync($"UPDATE cat_precio_sucursal SET importe = 96.99 WHERE concepto_id = UUID_TO_BIN('{b.B}')");
        Assert.Equal(2, (await FueraAsync(b)).GetProperty("total").GetInt32());
    }

    [Fact(Timeout = 120_000)]
    public async Task SPEC_CAT_002_6_motivos_sin_politica_sin_precio_de_empresa_y_programado_juzgado_en_su_inicio()
    {
        var b = await BaseAsync();
        using var e = b.E;
        var ahora = e.Reloj.Ahora;
        var a = await PrecioAsync(b, b.A, 95m);
        var programado = await PrecioAsync(b, b.B, 104m, ahora.AddDays(3));

        // El precio de la empresa de B sube a 120.00 en dos días: en el inicio del programado (día 3) el rango es 108.00 a 126.00 y 104.00 queda fuera, aunque hoy entraría.
        Assert.Equal(HttpStatusCode.Created, (await e.PrecioAsync(b.Admin, b.B, b.Lista, 120m, ahora.AddDays(2))).Estado);
        var x = Uno(await FueraAsync(b), programado);
        Assert.Equal("fueraDeRango", x.GetProperty("motivo").GetString());
        Assert.Equal(120.00m, x.GetProperty("precioEmpresa").GetDecimal());
        Assert.Equal(108.00m, x.GetProperty("rango").GetProperty("minimo").GetDecimal());
        Assert.Equal(ahora.AddDays(3).ToUnixTimeMilliseconds(), x.GetProperty("evaluadoEn").GetDateTimeOffset().ToUnixTimeMilliseconds());

        // Sin precio de la empresa (C): no hay rango.
        var c = await PrecioAsync(b, b.C, 99m);
        await e.EjecutarAsync($"UPDATE cat_precio SET estado = 'cancelado' WHERE concepto_id = UUID_TO_BIN('{b.C}')");
        var sinEmpresa = Uno(await FueraAsync(b), c);
        Assert.Equal("sinPrecioEmpresa", sinEmpresa.GetProperty("motivo").GetString());
        Assert.Equal(JsonValueKind.Null, sinEmpresa.GetProperty("precioEmpresa").ValueKind);
        Assert.Equal(JsonValueKind.Null, sinEmpresa.GetProperty("rango").ValueKind);

        // La política se apaga: todos quedan sin política.
        Assert.Equal(HttpStatusCode.OK, (await e.ReemplazarAsync(Politicas, b.Admin, new { listaPrecioId = b.Lista, activa = false, version = 1 })).Estado);
        var pagina = await FueraAsync(b);
        Assert.Equal(3, pagina.GetProperty("total").GetInt32());
        Assert.All(pagina.GetProperty("datos").EnumerateArray(), y => Assert.Equal("sinPolitica", y.GetProperty("motivo").GetString()));
        Assert.Equal(JsonValueKind.Null, Uno(pagina, a).GetProperty("rango").ValueKind);
        Assert.Equal(100.00m, Uno(pagina, a).GetProperty("precioEmpresa").GetDecimal());

        // Paginado, en orden de código del concepto.
        var segunda = await FueraAsync(b, "?pagina=2&tamano=1");
        Assert.Equal(3, segunda.GetProperty("total").GetInt32());
        Assert.Equal(programado, segunda.GetProperty("datos")[0].GetProperty("id").GetString());

        // Un cerrado o cancelado no se lista.
        e.Reloj.Avanzar(TimeSpan.FromMinutes(1));
        Assert.Equal(HttpStatusCode.OK, (await e.PublicarAsync($"{Precios}/{programado}/cancelar", b.Gerente, new { motivo = "Ya no" })).Estado);
        Assert.Equal(2, (await FueraAsync(b)).GetProperty("total").GetInt32());
    }

    [Fact(Timeout = 120_000)]
    public async Task SPEC_CAT_002_9_solo_la_sucursal_de_la_sesion_y_con_el_permiso_de_precio_de_sucursal()
    {
        var b = await BaseAsync();
        using var e = b.E;
        var vendedor = await e.UsuarioAsync("vendedor", PermisosDeCatalogo.PrecioConsultar);

        // Un precio de otra sucursal fuera del rango no aparece.
        await e.EjecutarAsync(
            "INSERT INTO cat_precio_sucursal (id, empresa_id, sucursal_id, concepto_id, lista_precio_id, importe, vigente_desde, motivo, creado_en) VALUES "
            + $"(UUID_TO_BIN('{Guid.NewGuid()}'), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), UUID_TO_BIN('{EscenarioDeSesion.OtraSucursalId}'), UUID_TO_BIN('{b.A}'), UUID_TO_BIN('{b.Lista}'), 50, "
            + "UTC_TIMESTAMP(3), 'Otra', UTC_TIMESTAMP(3))");

        Assert.Equal(0, (await FueraAsync(b)).GetProperty("total").GetInt32());
        Assert.Equal(HttpStatusCode.Forbidden, (await e.ObtenerAsync(Fuera, vendedor)).Estado);
        Assert.Equal(HttpStatusCode.BadRequest, (await e.ObtenerAsync(Fuera + "?tamano=x", b.Gerente)).Estado);
    }
}
