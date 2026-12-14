using System.Net;
using Plataforma.Catalogo.Contratos;
using Plataforma.Core.Dominio;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Catalogo;

/// <summary>
/// SPEC-CAT-002 §5 a §9 (IT-596): política de precio de sucursal y precio de sucursal dentro de su rango (BR-CAT-003), con la sucursal de la sesión, autorización bajo
/// el costo, bitácora, evento, idempotencia y dos gerentes a la vez. Los porcentajes (-10 % y +5 %) y los importes son de ejemplo, no datos del negocio (DP-26).
/// </summary>
public sealed class PreciosDeSucursalPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static readonly IReadOnlyDictionary<string, string?> Ajustes = new Dictionary<string, string?> { ["Plataforma:Sesion:VidaAccesoMinutos"] = "600" };
    private const string Politicas = "/api/v1/cat/politicas-precio-sucursal";
    private const string Precios = "/api/v1/cat/precios-sucursal";

    private sealed record Base(EscenarioDeSesion E, string Admin, string Gerente, string Unidad, string Concepto, string Lista);

    /// <summary>Concepto con precio de empresa 100.00 en la lista; el gerente tiene el permiso nuevo con alcance de su sucursal.</summary>
    private async Task<Base> BaseAsync(decimal? costo = null)
    {
        var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, Ajustes);
        var admin = await e.UsuarioAsync("admin", [.. EscenarioCatalogo.TodosLosPermisos, PermisosDeCatalogo.PrecioSucursalAdministrar]);
        _ = await e.CrearUsuarioConRolAsync("gerente", [PermisosDeCatalogo.PrecioSucursalAdministrar, PermisosDeCatalogo.PrecioConsultar], TipoDeAlcance.Sucursal);
        var gerente = await e.TokenDeAsync("gerente");
        var unidad = await e.UnidadAsync(admin);
        var r = await e.ConceptoAsync(admin, unidad, "SUC-1", costo: costo);
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        var concepto = r.Propiedad("id")!;
        var lista = await e.ListaAsync(admin);
        Assert.Equal(HttpStatusCode.Created, (await e.PrecioAsync(admin, concepto, lista, 100m)).Estado);
        return new Base(e, admin, gerente, unidad, concepto, lista);
    }

    private static async Task<RespuestaHttp> PoliticaAsync(Base b, decimal min, decimal max, string? categoriaId = null)
    {
        var r = await b.E.ReemplazarAsync(Politicas, b.Admin, new { listaPrecioId = b.Lista, categoriaId, variacionMinPct = min, variacionMaxPct = max });
        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
        return r;
    }

    private static Task<RespuestaHttp> PrecioAsync(Base b, decimal importe, string? token = null, object? autorizacionId = null, DateTimeOffset? desde = null, string? clave = null) =>
        b.E.ConClaveAsync(HttpMethod.Post, Precios, token ?? b.Gerente, new { conceptoId = b.Concepto, listaPrecioId = b.Lista, importe, motivo = "Competencia local", autorizacionId, vigenteDesde = desde }, clave);

    [Fact(Timeout = 120_000)]
    public async Task AC_V2_01_sin_politica_de_la_lista_el_precio_de_sucursal_se_rechaza()
    {
        var b = await BaseAsync();
        using var e = b.E;

        var r = await PrecioAsync(b, 95m);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, r.Estado);
        Assert.Equal("cat.precio_sucursal.sin_politica", r.Codigo);
        Assert.Equal(0, await e.ContarAsync("cat_precio_sucursal"));
        Assert.Equal(0, await e.ContarAsync("syn_bandeja_salida", "tipo = 'cat.precio_sucursal.cambiado'"));
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_V2_02_fuera_del_rango_responde_422_con_el_rango_y_el_limite_exacto_entra()
    {
        var b = await BaseAsync();
        using var e = b.E;
        _ = await PoliticaAsync(b, -10m, 5m);

        var fuera = await PrecioAsync(b, 106m);
        var abajo = await PrecioAsync(b, 89.99m);
        var limite = await PrecioAsync(b, 105m);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, fuera.Estado);
        Assert.Equal("cat.precio_sucursal.fuera_de_politica", fuera.Codigo);
        Assert.Equal(90.00m, fuera.Cuerpo.GetProperty("rango").GetProperty("minimo").GetDecimal());
        Assert.Equal(105.00m, fuera.Cuerpo.GetProperty("rango").GetProperty("maximo").GetDecimal());
        Assert.Equal("cat.precio_sucursal.fuera_de_politica", abajo.Codigo);
        Assert.True(limite.Estado == HttpStatusCode.Created, limite.Texto);
        Assert.Equal(105m, limite.Cuerpo.GetProperty("precio").GetProperty("importe").GetDecimal());
        Assert.Equal(100m, limite.Importe("precioEmpresa"));
        Assert.Equal(90m, limite.Cuerpo.GetProperty("rango").GetProperty("minimo").GetDecimal());
        Assert.Equal(1, await e.ContarAsync("cat_precio_sucursal"));
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'cat.precio_sucursal.cambiado'"));
        Assert.Equal(1, await e.ContarAsync("core_bitacora", "entidad = 'cat_precio_sucursal' AND accion = 'alta' AND JSON_EXTRACT(valores_nuevos, '$.importe') = 105"));
    }

    [Fact(Timeout = 120_000)]
    public async Task BR_CAT_003_la_politica_de_la_categoria_gana_sobre_la_de_la_lista()
    {
        var b = await BaseConCategoriaAsync();
        using var e = b.E;
        _ = await PoliticaAsync(b, -10m, 5m);
        _ = await PoliticaAsync(b, -3m, 2m, b.CategoriaId);

        var r = await PrecioAsync(b.Base, 92m);

        Assert.Equal("cat.precio_sucursal.fuera_de_politica", r.Codigo);
        Assert.Equal(97m, r.Cuerpo.GetProperty("rango").GetProperty("minimo").GetDecimal());
        Assert.Equal(102m, r.Cuerpo.GetProperty("rango").GetProperty("maximo").GetDecimal());
        Assert.Equal(HttpStatusCode.Created, (await PrecioAsync(b.Base, 98m)).Estado);
    }

    private sealed record BaseConCategoria(Base Base, string CategoriaId)
    {
        public EscenarioDeSesion E => Base.E;
    }

    private static Task<RespuestaHttp> PoliticaAsync(BaseConCategoria b, decimal min, decimal max, string? categoriaId = null) => PoliticaAsync(b.Base, min, max, categoriaId);

    /// <summary>Como <see cref="BaseAsync"/>, con el concepto en una categoría.</summary>
    private async Task<BaseConCategoria> BaseConCategoriaAsync()
    {
        var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, Ajustes);
        var admin = await e.UsuarioAsync("admin", [.. EscenarioCatalogo.TodosLosPermisos, PermisosDeCatalogo.PrecioSucursalAdministrar]);
        _ = await e.CrearUsuarioConRolAsync("gerente", [PermisosDeCatalogo.PrecioSucursalAdministrar, PermisosDeCatalogo.PrecioConsultar], TipoDeAlcance.Sucursal);
        var gerente = await e.TokenDeAsync("gerente");
        var categoria = await e.PublicarAsync("/api/v1/cat/categorias", admin, new { clave = "FRE", nombre = "Frenos" });
        Assert.Equal(HttpStatusCode.Created, categoria.Estado);
        var categoriaId = categoria.Propiedad("id")!;
        var unidad = await e.UnidadAsync(admin);
        var r = await e.ConceptoAsync(admin, unidad, "SUC-K", extra: new { categoriaId });
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        var lista = await e.ListaAsync(admin);
        Assert.Equal(HttpStatusCode.Created, (await e.PrecioAsync(admin, r.Propiedad("id")!, lista, 100m)).Estado);
        return new BaseConCategoria(new Base(e, admin, gerente, unidad, r.Propiedad("id")!, lista), categoriaId);
    }

    [Fact(Timeout = 120_000)]
    public async Task BR_CORE_001_la_sucursal_sale_de_la_sesion_y_no_del_cuerpo()
    {
        var b = await BaseAsync();
        using var e = b.E;
        _ = await PoliticaAsync(b, -10m, 5m);

        var r = await e.PublicarAsync(Precios, b.Gerente, new { conceptoId = b.Concepto, listaPrecioId = b.Lista, importe = 95m, motivo = "Competencia", sucursalId = EscenarioDeSesion.OtraSucursalId });

        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        Assert.Equal(EscenarioDeSesion.SucursalId.ToString(), r.Cuerpo.GetProperty("precio").GetProperty("sucursalId").GetString());
        Assert.Equal(1, await e.ContarAsync("cat_precio_sucursal", $"sucursal_id = UUID_TO_BIN('{EscenarioDeSesion.SucursalId}')"));
        Assert.Equal(0, await e.ContarAsync("cat_precio_sucursal", $"sucursal_id = UUID_TO_BIN('{EscenarioDeSesion.OtraSucursalId}')"));
        var lista = await e.ObtenerAsync($"{Precios}?conceptoId={b.Concepto}", b.Gerente);
        Assert.Equal(1, lista.Cuerpo.GetProperty("total").GetInt32());
    }

    [Fact(Timeout = 120_000)]
    public async Task DEC_116_3_bajo_el_costo_pide_428_sin_revelar_el_costo_y_con_la_autorizacion_se_guarda()
    {
        var b = await BaseAsync(costo: 80.37m);
        using var e = b.E;
        var sup = await e.UsuarioAsync("sup", PermisosDeCatalogo.PrecioAutorizar);
        _ = await PoliticaAsync(b, -30m, 5m);

        var pide = await PrecioAsync(b, 75m);

        Assert.Equal(HttpStatusCode.PreconditionRequired, pide.Estado);
        Assert.Equal("requiere-autorizacion", pide.Tipo);
        Assert.DoesNotContain("80.37", pide.Texto, StringComparison.Ordinal);
        Assert.Equal(0, await e.ContarAsync("cat_precio_sucursal"));
        var solicitud = pide.Propiedad("solicitudId")!;
        Assert.Equal(HttpStatusCode.OK, (await e.PublicarAsync($"/api/v1/core/autorizaciones/{solicitud}/aprobar", sup, new { motivo = "Liquidación" })).Estado);
        var guardado = await PrecioAsync(b, 75m, autorizacionId: solicitud);
        Assert.True(guardado.Estado == HttpStatusCode.Created, guardado.Texto);
        Assert.DoesNotContain("80.37", guardado.Texto, StringComparison.Ordinal);
        Assert.Equal(0, guardado.Cuerpo.GetProperty("advertencias").GetArrayLength());
        Assert.Equal(1, await e.ContarAsync("cat_precio_sucursal", $"autorizacion_id = UUID_TO_BIN('{solicitud}')"));
        Assert.Equal(1, await e.ContarAsync("core_bitacora", "entidad = 'cat_precio_sucursal' AND autorizacion_id IS NOT NULL"));
    }

    [Fact(Timeout = 120_000)]
    public async Task SPEC_CAT_002_9_permisos_y_aislamiento()
    {
        var b = await BaseAsync();
        using var e = b.E;
        var vendedor = await e.UsuarioAsync("vendedor", PermisosDeCatalogo.PrecioConsultar);
        _ = await PoliticaAsync(b, -10m, 5m);

        Assert.Equal(HttpStatusCode.Forbidden, (await PrecioAsync(b, 95m, vendedor)).Estado);
        Assert.Equal(HttpStatusCode.Forbidden, (await e.ReemplazarAsync(Politicas, b.Gerente, new { listaPrecioId = b.Lista, variacionMinPct = -50m, variacionMaxPct = 50m })).Estado);
        Assert.Equal(HttpStatusCode.Forbidden, (await e.ObtenerAsync(Politicas, b.Gerente)).Estado);

        // Un precio de otra sucursal no existe para esta sesión, ni uno inventado.
        var ajeno = Guid.NewGuid();
        await e.EjecutarAsync(
            "INSERT INTO cat_precio_sucursal (id, empresa_id, sucursal_id, concepto_id, lista_precio_id, importe, vigente_desde, motivo, creado_en) VALUES "
            + $"(UUID_TO_BIN('{ajeno}'), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), UUID_TO_BIN('{EscenarioDeSesion.OtraSucursalId}'), UUID_TO_BIN('{b.Concepto}'), UUID_TO_BIN('{b.Lista}'), 99, "
            + "DATE_ADD(UTC_TIMESTAMP(3), INTERVAL 1 DAY), 'Otra', UTC_TIMESTAMP(3))");
        Assert.Equal(HttpStatusCode.NotFound, (await e.PublicarAsync($"{Precios}/{ajeno}/cancelar", b.Gerente, new { motivo = "x" })).Estado);
        Assert.Equal(HttpStatusCode.NotFound, (await e.PublicarAsync($"{Precios}/{Guid.NewGuid()}/cancelar", b.Gerente, new { motivo = "x" })).Estado);
        Assert.Equal(0, (await e.ObtenerAsync($"{Precios}?conceptoId={b.Concepto}", b.Gerente)).Cuerpo.GetProperty("total").GetInt32());
    }

    [Fact(Timeout = 120_000)]
    public async Task BR_CAT_002_validaciones_de_precio_cancelacion_e_idempotencia()
    {
        var b = await BaseAsync();
        using var e = b.E;
        _ = await PoliticaAsync(b, -10m, 5m);
        var ahora = e.Reloj.Ahora;

        Assert.Equal("cat.precio.negativo", (await PrecioAsync(b, -1m)).Codigo);
        Assert.Equal("cat.precio.vigencia_en_el_pasado", (await PrecioAsync(b, 95m, desde: ahora.AddDays(-1))).Codigo);
        var primero = await PrecioAsync(b, 95m, clave: "precio-suc-1");
        var repetido = await PrecioAsync(b, 95m, clave: "precio-suc-1");
        Assert.Equal(HttpStatusCode.Created, primero.Estado);
        Assert.Equal(primero.Texto, repetido.Texto);
        Assert.Equal(1, await e.ContarAsync("cat_precio_sucursal"));

        e.Reloj.Avanzar(TimeSpan.FromMinutes(1));
        Assert.Equal("cat.precio.sin_cambio", (await PrecioAsync(b, 95m)).Codigo);
        var programado = await PrecioAsync(b, 97m, desde: e.Reloj.Ahora.AddDays(2));
        Assert.True(programado.Estado == HttpStatusCode.Created, programado.Texto);
        Assert.Equal(95m, programado.Cuerpo.GetProperty("anterior").GetProperty("importe").GetDecimal());
        Assert.Equal("cat.precio.vigencia_traslape", (await PrecioAsync(b, 96m, desde: e.Reloj.Ahora.AddDays(1))).Codigo);

        var id = programado.Cuerpo.GetProperty("precio").GetProperty("id").GetString();
        var cancelado = await e.PublicarAsync($"{Precios}/{id}/cancelar", b.Gerente, new { motivo = "Ya no" });
        Assert.True(cancelado.Estado == HttpStatusCode.OK, cancelado.Texto);
        Assert.True(cancelado.Cuerpo.GetProperty("cancelado").GetBoolean());
        Assert.Equal(1, await e.ContarAsync("cat_precio_sucursal", "abierto = 1 AND importe = 95"));
        Assert.Equal(3, await e.ContarAsync("syn_bandeja_salida", "tipo = 'cat.precio_sucursal.cambiado'"));
        Assert.Equal(1, await e.ContarAsync("core_bitacora", "entidad = 'cat_precio_sucursal' AND accion = 'cancelacion'"));
    }

    [Fact(Timeout = 120_000)]
    public async Task SPEC_CAT_002_8_dos_gerentes_a_la_vez_uno_gana_y_los_demas_reciben_409()
    {
        var b = await BaseAsync();
        using var e = b.E;
        _ = await PoliticaAsync(b, -10m, 5m);

        var respuestas = await Task.WhenAll(Enumerable.Range(1, 6).Select(i => PrecioAsync(b, 90m + i, clave: $"concurrente-{i}")));

        Assert.Equal(1, respuestas.Count(r => r.Estado == HttpStatusCode.Created));
        Assert.All(respuestas.Where(r => r.Estado != HttpStatusCode.Created), r => Assert.True(r.Estado == HttpStatusCode.Conflict && r.Codigo == "core.version_obsoleta", r.Texto));
        Assert.Equal(1, await e.ContarAsync("cat_precio_sucursal"));
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'cat.precio_sucursal.cambiado'"));
    }

    [Fact(Timeout = 120_000)]
    public async Task SPEC_CAT_002_5_la_politica_se_cambia_en_su_lugar_con_version_y_bitacora()
    {
        var b = await BaseAsync();
        using var e = b.E;
        var creada = await PoliticaAsync(b, -10m, 5m);
        Assert.Equal(1, creada.Cuerpo.GetProperty("version").GetInt32());

        var sinVersion = await e.ReemplazarAsync(Politicas, b.Admin, new { listaPrecioId = b.Lista, variacionMinPct = -3m });
        var vieja = await e.ReemplazarAsync(Politicas, b.Admin, new { listaPrecioId = b.Lista, variacionMinPct = -3m, version = 7 });
        var invertida = await e.ReemplazarAsync(Politicas, b.Admin, new { listaPrecioId = b.Lista, variacionMinPct = 6m, version = 1 });
        var cambiada = await e.ReemplazarAsync(Politicas, b.Admin, new { listaPrecioId = b.Lista, variacionMinPct = -3m, version = 1 });

        Assert.Equal("core.datos_invalidos", sinVersion.Codigo);
        Assert.Equal(HttpStatusCode.Conflict, vieja.Estado);
        Assert.Equal("core.version_obsoleta", vieja.Codigo);
        Assert.Equal("core.datos_invalidos", invertida.Codigo);
        Assert.True(cambiada.Estado == HttpStatusCode.OK, cambiada.Texto);
        Assert.Equal(-3m, cambiada.Cuerpo.GetProperty("variacionMinPct").GetDecimal());
        Assert.Equal(5m, cambiada.Cuerpo.GetProperty("variacionMaxPct").GetDecimal());
        Assert.Equal(1, await e.ContarAsync("cat_politica_precio_sucursal"));
        Assert.Equal(1, await e.ContarAsync("core_bitacora", "entidad = 'cat_politica_precio_sucursal' AND accion = 'cambio' AND JSON_EXTRACT(valores_anteriores, '$.variacionMinPct') = -10"));
        var listado = await e.ObtenerAsync($"{Politicas}?listaPrecioId={b.Lista}", b.Admin);
        Assert.Equal(1, listado.Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal("cat.precio_sucursal.fuera_de_politica", (await PrecioAsync(b, 96m)).Codigo);
    }
}
