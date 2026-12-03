using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Catalogo.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Catalogo;

/// <summary>
/// SPEC-CAT-001 §6.1, §7, §8 y §10 (IT-023): precio vigente con vigencia, cambio sin efecto en lo ya vendido (BR-CAT-002), precio bajo el costo
/// con autorización (DEC-116 punto 3), cancelación de lo programado (punto 4), cambio masivo de todo o nada (punto 6) y concurrencia.
/// </summary>
public sealed class PreciosPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static readonly IReadOnlyDictionary<string, string?> Ajustes = new Dictionary<string, string?> { ["Plataforma:Sesion:VidaAccesoMinutos"] = "600" };

    private Task<EscenarioDeSesion> EscenarioAsync() => EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, Ajustes);

    private static readonly Guid Empresa = EscenarioDeSesion.EmpresaId;

    [Fact(Timeout = 120_000)]
    public async Task AC_CAT_01_el_precio_vigente_es_el_que_contiene_la_fecha_y_un_cambio_cierra_el_anterior()
    {
        using var e = await EscenarioAsync();
        var admin = await e.UsuarioAsync("admin");
        var unidad = await e.UnidadAsync(admin);
        var concepto = await e.ConceptoOkAsync(admin, unidad, "BAL-1");
        var lista = await e.ListaAsync(admin);
        var ahora = e.Reloj.Ahora;

        var primero = await e.PrecioAsync(admin, concepto, lista, 100m);
        Assert.Equal(HttpStatusCode.Created, primero.Estado);
        Assert.Equal(System.Text.Json.JsonValueKind.Null, primero.Cuerpo.GetProperty("anterior").ValueKind);
        var segundo = await e.PrecioAsync(admin, concepto, lista, 120m, ahora.AddDays(1));

        Assert.Equal(HttpStatusCode.Created, segundo.Estado);
        Assert.Equal(100m, segundo.Cuerpo.GetProperty("anterior").GetProperty("importe").GetDecimal());
        Assert.Equal(ahora.AddDays(1), segundo.Cuerpo.GetProperty("anterior").GetProperty("vigenteHasta").GetDateTimeOffset());
        await using var alcance = e.Servicios.CreateAsyncScope();
        var precios = alcance.ServiceProvider.GetRequiredService<IPrecios>();
        Assert.Equal(100m, (await precios.VigenteAsync(Empresa, Guid.Parse(concepto), Guid.Parse(lista), ahora.AddHours(5), default))!.Importe);
        Assert.Equal(120m, (await precios.VigenteAsync(Empresa, Guid.Parse(concepto), Guid.Parse(lista), ahora.AddDays(1), default))!.Importe);
        Assert.Null(await precios.VigenteAsync(Empresa, Guid.Parse(concepto), Guid.Parse(lista), ahora.AddDays(-1), default));
        var porHttp = await e.ObtenerAsync($"/api/v1/cat/precios?conceptoId={concepto}&listaPrecioId={lista}&vigenteEn={Uri.EscapeDataString(ahora.AddDays(2).ToString("O"))}", admin);
        Assert.Equal(1, porHttp.Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(120m, porHttp.Cuerpo.GetProperty("datos")[0].GetProperty("importe").GetDecimal());
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_CAT_02_un_cambio_de_precio_no_toca_la_copia_de_lo_vendido()
    {
        using var e = await EscenarioAsync();
        var admin = await e.UsuarioAsync("admin");
        var unidad = await e.UnidadAsync(admin);
        var concepto = await e.ConceptoOkAsync(admin, unidad, "BAL-2");
        var lista = await e.ListaAsync(admin);
        _ = await e.PrecioAsync(admin, concepto, lista, 100m);
        await using var alcance = e.Servicios.CreateAsyncScope();
        var precios = alcance.ServiceProvider.GetRequiredService<IPrecios>();
        var copia = (await precios.CopiaParaLaLineaAsync(Empresa, Guid.Parse(concepto), Guid.Parse(lista), e.Reloj.Ahora, default))!;

        e.Reloj.Avanzar(TimeSpan.FromHours(1));
        Assert.Equal(HttpStatusCode.Created, (await e.PrecioAsync(admin, concepto, lista, 150m)).Estado);

        Assert.Equal(100m, copia.Precio.Importe);
        Assert.Equal("BAL-2", copia.Codigo);
        Assert.Equal(("PZA", "Pieza PZA", null, null, null), (copia.UnidadClave, copia.UnidadNombre, copia.CategoriaId, copia.CategoriaNombre, copia.MarcaNombre)); // SC-015
        var nueva = (await precios.CopiaParaLaLineaAsync(Empresa, Guid.Parse(concepto), Guid.Parse(lista), e.Reloj.Ahora, default))!;
        Assert.Equal(150m, nueva.Precio.Importe);
        Assert.Equal(100m, (await precios.VigenteAsync(Empresa, Guid.Parse(concepto), Guid.Parse(lista), e.Reloj.Ahora.AddHours(-1), default))!.Importe);
    }

    [Fact(Timeout = 120_000)]
    public async Task BR_CAT_002_las_validaciones_de_vigencia_y_de_importe()
    {
        using var e = await EscenarioAsync();
        var admin = await e.UsuarioAsync("admin");
        var unidad = await e.UnidadAsync(admin);
        var concepto = await e.ConceptoOkAsync(admin, unidad, "BAL-3");
        var lista = await e.ListaAsync(admin);
        var ahora = e.Reloj.Ahora;
        _ = await e.PrecioAsync(admin, concepto, lista, 100m);

        var negativo = await e.PrecioAsync(admin, concepto, lista, -1m);
        var pasado = await e.PrecioAsync(admin, concepto, lista, 110m, ahora.AddDays(-1));
        var traslape = await e.PrecioAsync(admin, concepto, lista, 110m);
        var mismo = await e.PrecioAsync(admin, concepto, lista, 100m, ahora.AddDays(1));
        var decimales = await e.PrecioAsync(admin, concepto, lista, 10.123m);

        Assert.Equal("cat.precio.negativo", negativo.Codigo);
        Assert.Equal("cat.precio.vigencia_en_el_pasado", pasado.Codigo);
        Assert.Equal("cat.precio.vigencia_traslape", traslape.Codigo);
        Assert.Equal("cat.precio.sin_cambio", mismo.Codigo);
        Assert.Equal("core.datos_invalidos", decimales.Codigo);
        Assert.All(new[] { negativo, pasado, traslape, mismo, decimales }, r => Assert.Equal(HttpStatusCode.UnprocessableEntity, r.Estado));
    }

    [Fact(Timeout = 120_000)]
    public async Task DEC_116_3_un_precio_bajo_el_costo_exige_autorizacion_y_el_costo_no_se_revela()
    {
        using var e = await EscenarioAsync();
        var admin = await e.UsuarioAsync("admin");
        var ana = await e.UsuarioAsync("ana", PermisosDeCatalogo.PrecioAdministrar, PermisosDeCatalogo.PrecioConsultar, PermisosDeCatalogo.ProductoConsultar);
        var sup = await e.UsuarioAsync("sup", PermisosDeCatalogo.PrecioAutorizar);
        var unidad = await e.UnidadAsync(admin);
        var concepto = await e.ConceptoOkAsync(admin, unidad, "BAL-4", costo: 80m);
        var lista = await e.ListaAsync(admin);

        var pide = await e.PrecioAsync(ana, concepto, lista, 70m);

        Assert.Equal(HttpStatusCode.PreconditionRequired, pide.Estado);
        Assert.Equal("requiere-autorizacion", pide.Tipo);
        Assert.DoesNotContain("limiteUsuario\":80", pide.Texto, StringComparison.Ordinal);
        Assert.Equal(0, await e.ContarAsync("cat_precio"));
        var solicitud = pide.Propiedad("solicitudId")!;
        var aprobada = await e.PublicarAsync($"/api/v1/core/autorizaciones/{solicitud}/aprobar", sup, new { motivo = "Liquidación" });
        Assert.Equal(HttpStatusCode.OK, aprobada.Estado);
        var guardado = await e.PrecioAsync(ana, concepto, lista, 70m, autorizacionId: solicitud);
        Assert.Equal(HttpStatusCode.Created, guardado.Estado);
        Assert.Equal(0, guardado.Cuerpo.GetProperty("advertencias").GetArrayLength());
        Assert.Equal(1, await e.ContarAsync("cat_precio"));
        Assert.True(await e.ContarAsync("core_bitacora", "entidad = 'cat_concepto' AND accion = 'precio' AND autorizacion_id IS NOT NULL") >= 1);
    }

    [Fact(Timeout = 120_000)]
    public async Task DEC_116_3_la_advertencia_de_margen_solo_la_ve_quien_consulta_el_costo()
    {
        using var e = await EscenarioAsync();
        var admin = await e.UsuarioAsync("admin");
        var unidad = await e.UnidadAsync(admin);
        var concepto = await e.ConceptoOkAsync(admin, unidad, "BAL-5", costo: 80m);
        var lista = await e.ListaAsync(admin);
        var margen = await e.ReemplazarAsync("/api/v1/cat/margenes-minimos", admin, new { conceptoId = concepto, porcentaje = 30 });
        Assert.Equal(HttpStatusCode.OK, margen.Estado);

        var r = await e.PrecioAsync(admin, concepto, lista, 100m);

        Assert.Equal(HttpStatusCode.Created, r.Estado);
        Assert.Equal("cat.precio.bajo_el_margen_minimo", r.Cuerpo.GetProperty("advertencias")[0].GetProperty("codigo").GetString());
    }

    [Fact(Timeout = 120_000)]
    public async Task DEC_116_4_un_precio_programado_se_cancela_y_el_anterior_vuelve_a_quedar_abierto()
    {
        using var e = await EscenarioAsync();
        var admin = await e.UsuarioAsync("admin");
        var unidad = await e.UnidadAsync(admin);
        var concepto = await e.ConceptoOkAsync(admin, unidad, "BAL-6");
        var lista = await e.ListaAsync(admin);
        _ = await e.PrecioAsync(admin, concepto, lista, 100m);
        var programado = await e.PrecioAsync(admin, concepto, lista, 130m, e.Reloj.Ahora.AddDays(3));
        var id = programado.Cuerpo.GetProperty("precio").GetProperty("id").GetString()!;
        var vigente = (await e.ObtenerAsync($"/api/v1/cat/precios?conceptoId={concepto}&listaPrecioId={lista}", admin)).Cuerpo.GetProperty("datos").EnumerateArray()
            .Single(p => p.GetProperty("importe").GetDecimal() == 100m).GetProperty("id").GetString()!;

        var cancelado = await e.PublicarAsync($"/api/v1/cat/precios/{id}/cancelar", admin, new { motivo = "Se capturó mal" });

        Assert.Equal(HttpStatusCode.OK, cancelado.Estado);
        Assert.Equal("cancelado", cancelado.Propiedad("estado"));
        Assert.Equal(1, await e.ContarAsync("cat_precio", $"id = UUID_TO_BIN('{vigente}') AND vigente_hasta IS NULL"));
        var otra = await e.PublicarAsync($"/api/v1/cat/precios/{vigente}/cancelar", admin, new { });
        Assert.Equal("cat.precio.no_cancelable", otra.Codigo);
        Assert.Equal("cat.precio.no_cancelable", (await e.PublicarAsync($"/api/v1/cat/precios/{id}/cancelar", admin, new { })).Codigo);
        Assert.Equal(HttpStatusCode.Created, (await e.PrecioAsync(admin, concepto, lista, 140m, e.Reloj.Ahora.AddDays(3))).Estado);
    }

    private async Task<(EscenarioDeSesion E, string Admin, string Lista, string[] Conceptos)> MasivoAsync(int cantidad, decimal precio = 100m)
    {
        var e = await EscenarioAsync();
        var admin = await e.UsuarioAsync("admin");
        var unidad = await e.UnidadAsync(admin);
        var lista = await e.ListaAsync(admin);
        var conceptos = new List<string>();
        for (var i = 0; i < cantidad; i++)
        {
            var id = await e.ConceptoOkAsync(admin, unidad, "M-" + i);
            Assert.Equal(HttpStatusCode.Created, (await e.PrecioAsync(admin, id, lista, precio + i)).Estado);
            conceptos.Add(id);
        }

        e.Reloj.Avanzar(TimeSpan.FromMinutes(5));
        return (e, admin, lista, [.. conceptos]);
    }

    [Fact(Timeout = 180_000)]
    public async Task DEC_116_6_el_cambio_masivo_se_simula_y_se_aplica_todo_o_nada_con_redondeo()
    {
        var (e, admin, lista, conceptos) = await MasivoAsync(5);
        using var _ = e;
        object Cuerpo(bool simular, string? huella = null, decimal valor = 10m) => new
        {
            listaPrecioId = lista,
            alcance = new { conceptoIds = conceptos },
            ajuste = new { tipo = "porcentaje", valor, redondeo = "0.50" },
            motivo = "Aumento",
            simular,
            huella,
        };

        var simulada = await e.PublicarAsync("/api/v1/cat/precios/cambio-masivo", admin, Cuerpo(true));
        Assert.Equal(HttpStatusCode.OK, simulada.Estado);
        Assert.Equal(5, simulada.Cuerpo.GetProperty("totales").GetProperty("cambiados").GetInt32());
        var previa = simulada.Cuerpo.GetProperty("previsualizacion");
        Assert.Equal(5, previa.GetArrayLength());
        Assert.Equal(110m, previa.EnumerateArray().Single(p => p.GetProperty("codigo").GetString() == "M-0").GetProperty("importeNuevo").GetDecimal());
        Assert.Equal(111m, previa.EnumerateArray().Single(p => p.GetProperty("codigo").GetString() == "M-1").GetProperty("importeNuevo").GetDecimal());
        Assert.Equal(114.5m, previa.EnumerateArray().Single(p => p.GetProperty("codigo").GetString() == "M-4").GetProperty("importeNuevo").GetDecimal());
        Assert.Equal(5, await e.ContarAsync("cat_precio"));

        var sinHuella = await e.PublicarAsync("/api/v1/cat/precios/cambio-masivo", admin, Cuerpo(false));
        Assert.Equal("cat.precio.simulacion_requerida", sinHuella.Codigo);
        Assert.Equal(5, await e.ContarAsync("cat_precio"));
        var obsoleta = await e.PublicarAsync("/api/v1/cat/precios/cambio-masivo", admin, Cuerpo(false, "huella-que-no-es"));
        Assert.Equal("cat.precio.simulacion_obsoleta", obsoleta.Codigo);
        Assert.Equal(5, await e.ContarAsync("cat_precio"));

        var aplicada = await e.PublicarAsync("/api/v1/cat/precios/cambio-masivo", admin, Cuerpo(false, simulada.Propiedad("huella")));
        Assert.Equal(HttpStatusCode.OK, aplicada.Estado);
        Assert.Equal(5, aplicada.Cuerpo.GetProperty("cambiados").GetInt32());
        Assert.Equal(10, await e.ContarAsync("cat_precio"));
        Assert.Equal(5, await e.ContarAsync("cat_precio", "vigente_hasta IS NULL"));
        Assert.Equal(10, await e.ContarAsync("syn_bandeja_salida", "tipo = 'cat.precio.cambiado'"));
    }

    [Fact(Timeout = 180_000)]
    public async Task DEC_116_6_si_un_solo_resultado_queda_negativo_no_se_aplica_nada()
    {
        var (e, admin, lista, conceptos) = await MasivoAsync(4, 10m);
        using var _ = e;

        var r = await e.PublicarAsync("/api/v1/cat/precios/cambio-masivo", admin, new
        {
            listaPrecioId = lista,
            alcance = new { conceptoIds = conceptos },
            ajuste = new { tipo = "importe", valor = -11m },
            motivo = "Rebaja",
            simular = false,
        });

        Assert.Equal(HttpStatusCode.UnprocessableEntity, r.Estado);
        Assert.Equal("cat.precio.negativo", r.Codigo);
        Assert.Equal(4, await e.ContarAsync("cat_precio"));
        Assert.Equal(4, await e.ContarAsync("cat_precio", "vigente_hasta IS NULL"));
        var vacio = await e.PublicarAsync("/api/v1/cat/precios/cambio-masivo", admin, new
        {
            listaPrecioId = lista,
            alcance = new { marcaId = Guid.NewGuid() },
            ajuste = new { tipo = "importe", valor = 1m },
            motivo = "x",
            simular = true,
        });
        Assert.Equal("cat.precio.cambio_masivo_vacio", vacio.Codigo);
    }

    [Fact(Timeout = 120_000)]
    public async Task CP_CAT_concurrencia_dos_precios_a_la_vez_para_el_mismo_concepto_y_lista_solo_uno_gana()
    {
        using var e = await EscenarioAsync();
        var admin = await e.UsuarioAsync("admin");
        var unidad = await e.UnidadAsync(admin);
        var concepto = await e.ConceptoOkAsync(admin, unidad, "BAL-7");
        var lista = await e.ListaAsync(admin);

        var respuestas = await Task.WhenAll(Enumerable.Range(1, 6).Select(i => e.PrecioAsync(admin, concepto, lista, 100m + i)));

        Assert.Equal(1, respuestas.Count(r => r.Estado == HttpStatusCode.Created));
        Assert.All(respuestas.Where(r => r.Estado != HttpStatusCode.Created), r => Assert.Equal("cat.precio.vigencia_traslape", r.Codigo));
        Assert.Equal(1, await e.ContarAsync("cat_precio"));
        Assert.Equal(1, await e.ContarAsync("cat_precio", "vigente_hasta IS NULL AND estado = 'activo'"));
    }

    [Fact(Timeout = 120_000)]
    public async Task CP_CAT_una_lista_inactiva_o_un_concepto_inactivo_no_admiten_precio()
    {
        using var e = await EscenarioAsync();
        var admin = await e.UsuarioAsync("admin");
        var unidad = await e.UnidadAsync(admin);
        var concepto = await e.ConceptoOkAsync(admin, unidad, "BAL-8");
        var lista = await e.ListaAsync(admin);
        var desactivada = await e.ReemplazarAsync($"/api/v1/cat/listas-precio/{lista}", admin, new { activa = false, version = 1 });
        Assert.Equal(HttpStatusCode.OK, desactivada.Estado);

        Assert.Equal("cat.lista.inactiva", (await e.PrecioAsync(admin, concepto, lista, 10m)).Codigo);
        var otraLista = await e.ListaAsync(admin, "OTRA");
        var baja = await e.PublicarAsync($"/api/v1/cat/conceptos/{concepto}/desactivar", admin, new { motivo = "Ya no se vende", version = 1 });
        Assert.Equal(HttpStatusCode.OK, baja.Estado);
        Assert.Equal("cat.precio.concepto_no_valido", (await e.PrecioAsync(admin, concepto, otraLista, 10m)).Codigo);
    }

    [Fact(Timeout = 120_000)]
    public async Task DEC_116_1_la_lista_indica_si_su_precio_incluye_impuesto_y_solo_hay_moneda_mxn()
    {
        using var e = await EscenarioAsync();
        var admin = await e.UsuarioAsync("admin");

        var lista = await e.PublicarAsync("/api/v1/cat/listas-precio", admin, new { clave = "MAY", nombre = "Mayoreo", impuestoIncluido = false });
        var otraMoneda = await e.PublicarAsync("/api/v1/cat/listas-precio", admin, new { clave = "USD", nombre = "Dólares", monedaId = Guid.NewGuid() });
        var porOmision = await e.PublicarAsync("/api/v1/cat/listas-precio", admin, new { clave = "MOST", nombre = "Mostrador" });

        Assert.False(lista.Cuerpo.GetProperty("impuestoIncluido").GetBoolean());
        Assert.True(porOmision.Cuerpo.GetProperty("impuestoIncluido").GetBoolean());
        Assert.Equal("cat.lista.moneda_no_valida", otraMoneda.Codigo);
        Assert.Equal("cat.lista.clave_repetida", (await e.PublicarAsync("/api/v1/cat/listas-precio", admin, new { clave = "MAY", nombre = "Otra" })).Codigo);
    }
}
