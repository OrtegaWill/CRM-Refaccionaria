using System.Net;
using Plataforma.Catalogo.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Catalogo;

/// <summary>
/// Dinero y aislamiento de los precios (IT-023, revisión): la autorización de un precio bajo el costo es de ese precio y se usa una vez; la
/// huella del cambio masivo cubre todo lo que se aplica; una lista de otra empresa no existe; el cambio masivo bajo el costo exige autorización
/// y no aplica nada sin ella; dos cambios masivos a la vez no se duplican.
/// </summary>
public sealed class PreciosSeguridadPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static readonly IReadOnlyDictionary<string, string?> Ajustes = new Dictionary<string, string?> { ["Plataforma:Sesion:VidaAccesoMinutos"] = "600" };

    private Task<EscenarioDeSesion> EscenarioAsync() => EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, Ajustes);

    private static async Task<string> AprobarAsync(EscenarioDeSesion e, RespuestaHttp pide, string supervisor)
    {
        Assert.Equal(HttpStatusCode.PreconditionRequired, pide.Estado);
        var solicitud = pide.Propiedad("solicitudId")!;
        Assert.Equal(HttpStatusCode.OK, (await e.PublicarAsync($"/api/v1/core/autorizaciones/{solicitud}/aprobar", supervisor, new { motivo = "Liquidación" })).Estado);
        return solicitud;
    }

    [Fact(Timeout = 120_000)]
    public async Task DEC_116_3_la_autorizacion_de_un_precio_bajo_el_costo_no_sirve_para_otro_importe_otro_concepto_otra_lista_ni_dos_veces()
    {
        using var e = await EscenarioAsync();
        var admin = await e.UsuarioAsync("admin");
        var ana = await e.UsuarioAsync("ana", PermisosDeCatalogo.PrecioAdministrar, PermisosDeCatalogo.PrecioConsultar, PermisosDeCatalogo.ProductoConsultar);
        var sup = await e.UsuarioAsync("sup", PermisosDeCatalogo.PrecioAutorizar);
        var unidad = await e.UnidadAsync(admin);
        var a = await e.ConceptoOkAsync(admin, unidad, "A-1", costo: 80m);
        var b = await e.ConceptoOkAsync(admin, unidad, "B-1", costo: 80m);
        var l1 = await e.ListaAsync(admin, "L1");
        var l2 = await e.ListaAsync(admin, "L2");
        var solicitud = await AprobarAsync(e, await e.PrecioAsync(ana, a, l1, 70m), sup);

        var otroImporte = await e.PrecioAsync(ana, a, l1, 71m, autorizacionId: solicitud);
        var otroConcepto = await e.PrecioAsync(ana, b, l1, 70m, autorizacionId: solicitud);
        var otraLista = await e.PrecioAsync(ana, a, l2, 70m, autorizacionId: solicitud);

        Assert.All(new[] { otroImporte, otroConcepto, otraLista }, r =>
        {
            Assert.Equal(HttpStatusCode.UnprocessableEntity, r.Estado);
            Assert.Equal("core.autorizacion.no_valida", r.Codigo);
        });
        Assert.Equal(0, await e.ContarAsync("cat_precio"));
        Assert.Equal(HttpStatusCode.Created, (await e.PrecioAsync(ana, a, l1, 70m, autorizacionId: solicitud)).Estado);

        // Una autorización se usa una sola vez: el mismo precio, otra vez, vuelve a pedirse.
        e.Reloj.Avanzar(TimeSpan.FromHours(1));
        Assert.Equal(HttpStatusCode.Created, (await e.PrecioAsync(ana, a, l1, 100m)).Estado);
        e.Reloj.Avanzar(TimeSpan.FromHours(1));
        var otraVez = await e.PrecioAsync(ana, a, l1, 70m, autorizacionId: solicitud);
        Assert.Equal("core.autorizacion.no_valida", otraVez.Codigo);
        Assert.Equal(2, await e.ContarAsync("cat_precio"));
    }

    private async Task<(EscenarioDeSesion E, string Admin, string Lista, string[] Conceptos, string Unidad)> PreparadoAsync(int cantidad, decimal precio = 100m, decimal? costo = null)
    {
        var e = await EscenarioAsync();
        var admin = await e.UsuarioAsync("admin");
        var unidad = await e.UnidadAsync(admin);
        var lista = await e.ListaAsync(admin);
        var conceptos = new List<string>();
        for (var i = 0; i < cantidad; i++)
        {
            var id = await e.ConceptoOkAsync(admin, unidad, "S-" + i, costo);
            Assert.Equal(HttpStatusCode.Created, (await e.PrecioAsync(admin, id, lista, precio + i)).Estado);
            conceptos.Add(id);
        }

        e.Reloj.Avanzar(TimeSpan.FromMinutes(5));
        return (e, admin, lista, [.. conceptos], unidad);
    }

    private static object Cuerpo(string lista, IEnumerable<string> conceptos, bool simular, string? huella = null, decimal valor = 10m, string tipo = "porcentaje", string? redondeo = null,
        DateTimeOffset? desde = null, string motivo = "Aumento", object? autorizacionId = null) => new
        {
            listaPrecioId = lista,
            alcance = new { conceptoIds = conceptos },
            ajuste = new { tipo, valor, redondeo },
            vigenteDesde = desde,
            motivo,
            simular,
            huella,
            autorizacionId,
        };

    private const string Masivo = "/api/v1/cat/precios/cambio-masivo";

    [Fact(Timeout = 180_000)]
    public async Task DEC_116_6_una_huella_vieja_no_aplica_si_cambio_un_precio_despues_de_simular()
    {
        var (e, admin, lista, conceptos, _) = await PreparadoAsync(4);
        using var _e = e;
        var t1 = e.Reloj.Ahora.AddDays(1);
        var huella = (await e.PublicarAsync(Masivo, admin, Cuerpo(lista, conceptos, true, desde: t1))).Propiedad("huella");
        e.Reloj.Avanzar(TimeSpan.FromMinutes(5));
        Assert.Equal(HttpStatusCode.Created, (await e.PrecioAsync(admin, conceptos[1], lista, 555m)).Estado);

        var vieja = await e.PublicarAsync(Masivo, admin, Cuerpo(lista, conceptos, false, huella, desde: t1));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, vieja.Estado);
        Assert.Equal("cat.precio.simulacion_obsoleta", vieja.Codigo);
        Assert.Equal(5, await e.ContarAsync("cat_precio")); // 4 + el cambio de después de simular; el masivo no escribió nada
        var nueva = (await e.PublicarAsync(Masivo, admin, Cuerpo(lista, conceptos, true, desde: t1))).Propiedad("huella");
        Assert.NotEqual(huella, nueva);
        Assert.Equal(HttpStatusCode.OK, (await e.PublicarAsync(Masivo, admin, Cuerpo(lista, conceptos, false, nueva, desde: t1))).Estado);
    }

    [Fact(Timeout = 180_000)]
    public async Task DEC_116_6_la_huella_cubre_vigencia_ajuste_redondeo_alcance_y_motivo()
    {
        var (e, admin, lista, conceptos, _) = await PreparadoAsync(4);
        using var _e = e;
        var t1 = e.Reloj.Ahora.AddDays(1);
        var huella = (await e.PublicarAsync(Masivo, admin, Cuerpo(lista, conceptos, true, desde: t1, redondeo: "0.50"))).Propiedad("huella");

        async Task<string?> Aplicar(object cuerpo) => (await e.PublicarAsync(Masivo, admin, cuerpo)).Codigo;
        var otraFecha = await Aplicar(Cuerpo(lista, conceptos, false, huella, desde: t1.AddDays(1), redondeo: "0.50"));
        var otroValor = await Aplicar(Cuerpo(lista, conceptos, false, huella, valor: 11m, desde: t1, redondeo: "0.50"));
        var otroTipo = await Aplicar(Cuerpo(lista, conceptos, false, huella, tipo: "importe", desde: t1, redondeo: "0.50"));
        var otroRedondeo = await Aplicar(Cuerpo(lista, conceptos, false, huella, desde: t1, redondeo: "0.00"));
        var otroAlcance = await Aplicar(Cuerpo(lista, conceptos.Take(3), false, huella, desde: t1, redondeo: "0.50"));
        var otroMotivo = await Aplicar(Cuerpo(lista, conceptos, false, huella, desde: t1, redondeo: "0.50", motivo: "Otro motivo"));
        var sinFecha = await Aplicar(Cuerpo(lista, conceptos, false, huella, redondeo: "0.50"));

        Assert.All(new[] { otraFecha, otroValor, otroTipo, otroRedondeo, otroAlcance, otroMotivo, sinFecha }, c => Assert.Equal("cat.precio.simulacion_obsoleta", c));
        Assert.Equal(4, await e.ContarAsync("cat_precio"));
        var buena = await e.PublicarAsync(Masivo, admin, Cuerpo(lista, conceptos, false, huella, desde: t1, redondeo: "0.50"));
        Assert.Equal(HttpStatusCode.OK, buena.Estado);
        Assert.Equal(8, await e.ContarAsync("cat_precio"));
        Assert.Equal(4, await e.ContarAsync("cat_precio", $"vigente_desde = '{t1.UtcDateTime:yyyy-MM-dd HH:mm:ss}'"));
    }

    [Fact(Timeout = 180_000)]
    public async Task DEC_116_3_el_cambio_masivo_bajo_el_costo_pide_autorizacion_ligada_a_su_huella_y_sin_ella_no_aplica_nada()
    {
        var (e, admin, lista, conceptos, _) = await PreparadoAsync(3, 100m, costo: 90m);
        using var _e = e;
        var sup = await e.UsuarioAsync("sup", PermisosDeCatalogo.PrecioAutorizar);
        var huella20 = (await e.PublicarAsync(Masivo, admin, Cuerpo(lista, conceptos, true, valor: -20m))).Propiedad("huella");
        var huella30 = (await e.PublicarAsync(Masivo, admin, Cuerpo(lista, conceptos, true, valor: -30m))).Propiedad("huella");

        var pide = await e.PublicarAsync(Masivo, admin, Cuerpo(lista, conceptos, false, huella20, valor: -20m));
        Assert.Equal(3, await e.ContarAsync("cat_precio")); // sin autorización no se aplica NADA
        var solicitud = await AprobarAsync(e, pide, sup);
        var deOtraSimulacion = await e.PublicarAsync(Masivo, admin, Cuerpo(lista, conceptos, false, huella30, valor: -30m, autorizacionId: solicitud));
        var deOtraFecha = await e.PublicarAsync(Masivo, admin, Cuerpo(lista, conceptos, false, huella20, valor: -20m, desde: e.Reloj.Ahora.AddDays(1), autorizacionId: solicitud));

        Assert.Equal("core.autorizacion.no_valida", deOtraSimulacion.Codigo);
        Assert.Equal("cat.precio.simulacion_obsoleta", deOtraFecha.Codigo);
        Assert.Equal(3, await e.ContarAsync("cat_precio"));
        var aplicada = await e.PublicarAsync(Masivo, admin, Cuerpo(lista, conceptos, false, huella20, valor: -20m, autorizacionId: solicitud));
        Assert.Equal(HttpStatusCode.OK, aplicada.Estado);
        Assert.Equal(6, await e.ContarAsync("cat_precio"));
        Assert.True(await e.ContarAsync("core_bitacora", "entidad = 'cat_lista_precio' AND accion = 'cambio_masivo' AND autorizacion_id IS NOT NULL") >= 1);
        var otraVez = await e.PublicarAsync(Masivo, admin, Cuerpo(lista, conceptos, false, huella20, valor: -20m, autorizacionId: solicitud));
        Assert.NotEqual(HttpStatusCode.OK, otraVez.Estado);
        Assert.Equal(6, await e.ContarAsync("cat_precio"));
    }

    [Fact(Timeout = 180_000)]
    public async Task DEC_116_3_si_despues_de_autorizar_otro_producto_queda_bajo_el_costo_la_huella_es_obsoleta_y_no_se_aplica_nada()
    {
        var (e, admin, lista, _, unidad) = await PreparadoAsync(0);
        using var _e = e;
        var sup = await e.UsuarioAsync("sup", PermisosDeCatalogo.PrecioAutorizar);
        var a = await e.ConceptoOkAsync(admin, unidad, "BC-A", costo: 90m);
        var b = await e.ConceptoOkAsync(admin, unidad, "BC-B", costo: 50m);
        Assert.Equal(HttpStatusCode.Created, (await e.PrecioAsync(admin, a, lista, 100m)).Estado);
        Assert.Equal(HttpStatusCode.Created, (await e.PrecioAsync(admin, b, lista, 100m)).Estado);
        e.Reloj.Avanzar(TimeSpan.FromMinutes(5));
        string[] conceptos = [a, b];
        var simulada = await e.PublicarAsync(Masivo, admin, Cuerpo(lista, conceptos, true, valor: -20m));
        var huella = simulada.Propiedad("huella");
        var solicitud = await AprobarAsync(e, await e.PublicarAsync(Masivo, admin, Cuerpo(lista, conceptos, false, huella, valor: -20m)), sup);

        // Después de autorizar sube el costo de OTRO producto: ahora también queda bajo el costo y nadie lo autorizó.
        Assert.Equal(HttpStatusCode.OK, (await e.ReemplazarAsync($"/api/v1/cat/conceptos/{b}", admin, new { costoReferencia = 95m, version = 1 })).Estado);
        var aplicada = await e.PublicarAsync(Masivo, admin, Cuerpo(lista, conceptos, false, huella, valor: -20m, autorizacionId: solicitud));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, aplicada.Estado);
        Assert.Equal("cat.precio.simulacion_obsoleta", aplicada.Codigo);
        // El costo no sale. Se busca como número JSON («:95», «95.»): un «95» suelto puede estar en la correlación, que es hexadecimal y aleatoria.
        Assert.DoesNotContain(":95", aplicada.Texto, StringComparison.Ordinal);
        Assert.DoesNotContain("95.", aplicada.Texto, StringComparison.Ordinal);
        Assert.Equal(2, await e.ContarAsync("cat_precio"));
        var nueva = await e.PublicarAsync(Masivo, admin, Cuerpo(lista, conceptos, true, valor: -20m));
        Assert.NotEqual(huella, nueva.Propiedad("huella"));
    }

    [Fact(Timeout = 180_000)]
    public async Task CP_CAT_dos_cambios_masivos_a_la_vez_sobre_los_mismos_productos_solo_uno_se_aplica()
    {
        var (e, admin, lista, conceptos, _) = await PreparadoAsync(6);
        using var _e = e;
        var huella = (await e.PublicarAsync(Masivo, admin, Cuerpo(lista, conceptos, true))).Propiedad("huella");

        var respuestas = await Task.WhenAll(Enumerable.Range(0, 3).Select(_ => e.PublicarAsync(Masivo, admin, Cuerpo(lista, conceptos, false, huella))));

        Assert.Equal(1, respuestas.Count(r => r.Estado == HttpStatusCode.OK));
        Assert.All(respuestas.Where(r => r.Estado != HttpStatusCode.OK), r =>
        {
            Assert.Equal(HttpStatusCode.UnprocessableEntity, r.Estado);
            Assert.Contains(r.Codigo, new[] { "cat.precio.simulacion_obsoleta", "cat.precio.vigencia_traslape" });
        });
        Assert.Equal(12, await e.ContarAsync("cat_precio"));
        Assert.Equal(6, await e.ContarAsync("cat_precio", "vigente_hasta IS NULL AND estado = 'activo'"));
    }

    [Fact(Timeout = 120_000)]
    public async Task BR_CORE_001_una_lista_de_otra_empresa_responde_404_al_definir_un_precio_y_en_el_cambio_masivo()
    {
        var (e, admin, lista, conceptos, _) = await PreparadoAsync(2);
        using var _e = e;
        var ajena = Guid.NewGuid();
        await e.EjecutarAsync(
            "INSERT INTO cat_lista_precio (id, empresa_id, clave, nombre, moneda_id, incluye_impuesto, activa, creado_en) "
            + $"VALUES (UUID_TO_BIN('{ajena}'), UUID_TO_BIN('{EscenarioDeSesion.OtraEmpresaId}'), 'AJENA', 'Ajena', UUID_TO_BIN('{MonedaMxn}'), 1, 1, UTC_TIMESTAMP(3))");

        var definir = await e.PrecioAsync(admin, conceptos[0], ajena.ToString(), 50m);
        var simular = await e.PublicarAsync(Masivo, admin, Cuerpo(ajena.ToString(), conceptos, true));
        var aplicar = await e.PublicarAsync(Masivo, admin, Cuerpo(ajena.ToString(), conceptos, false, "x"));

        Assert.Equal(HttpStatusCode.NotFound, definir.Estado);
        Assert.Equal(HttpStatusCode.NotFound, simular.Estado);
        Assert.Equal(HttpStatusCode.NotFound, aplicar.Estado);
        Assert.Equal(2, await e.ContarAsync("cat_precio"));
        Assert.Equal(HttpStatusCode.OK, (await e.PublicarAsync(Masivo, admin, Cuerpo(lista, conceptos, true))).Estado);
    }

    private const string MonedaMxn = "00000000-0000-7000-8000-000000d10001";
}
