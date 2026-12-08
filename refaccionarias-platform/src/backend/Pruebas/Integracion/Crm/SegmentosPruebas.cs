using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Plataforma.Crm.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Terceros;
using Plataforma.Terceros.Contratos;
using Xunit;
using Xunit.Abstractions;
using ModulosApagados = Plataforma.Pruebas.Integracion.Transversales.ModulosApagados;

namespace Plataforma.Pruebas.Integracion.Crm;

/// <summary>El puerto de compras de prueba (lo que en producción implementa VEN): la última compra y las compras en periodo salen de funciones dadas a mano. Datos ficticios (L4).</summary>
internal sealed class ComprasDeSegmentoFalsas : IComprasDeTerceros
{
    public Func<Guid, CompraDeTercero?> Ultima { get; set; } = _ => null;

    public Func<Guid, bool> EnPeriodo { get; set; } = _ => false;

    public List<AlcanceDeCompras> Alcances { get; } = [];

    public string Modulo => "ven";

    public Task<IReadOnlyDictionary<Guid, CompraDeTercero>> UltimasComprasAsync(AlcanceDeCompras alcance, IReadOnlyCollection<Guid> terceroIds, CancellationToken cancelacion)
    {
        Alcances.Add(alcance);
        return Task.FromResult<IReadOnlyDictionary<Guid, CompraDeTercero>>(terceroIds.Select(i => (i, c: Ultima(i))).Where(x => x.c is not null).ToDictionary(x => x.i, x => x.c!));
    }

    public Task<IReadOnlyDictionary<Guid, ComprasDeUnTercero>> ComprasEnPeriodoAsync(AlcanceDeCompras alcance, IReadOnlyCollection<Guid> terceroIds, DateOnly desde, DateOnly hasta, CancellationToken cancelacion)
    {
        Alcances.Add(alcance);
        return Task.FromResult<IReadOnlyDictionary<Guid, ComprasDeUnTercero>>(terceroIds.Where(EnPeriodo).ToDictionary(i => i, i => new ComprasDeUnTercero(i, 1, [new TotalPorMoneda("MXN", 10m)])));
    }

    public Task<PaginaDeTercerosSinCompra> SinCompraAsync(AlcanceDeCompras alcance, DateOnly hoy, int dias, int saltar, int tomar, CancellationToken cancelacion) => throw new NotSupportedException();
}

/// <summary>
/// SPEC-CRM-002 §5, §6 punto 6, §7 y §9; AC-CRM-07 (IT-437): segmentos. Criterios con esquema versionado, lista calculada al consultar con empresa y sucursal de la sesión, «sin compra» con N obligatorio.
/// Rutas, códigos y fechas con literales propios (L4). Datos ficticios.
/// </summary>
public sealed class SegmentosPruebas(MySqlDesechable mysql, ITestOutputHelper salida) : PruebaDeCrm(mysql)
{
    private const string Rutas = "/api/v1/crm/segmentos";
    private static readonly Guid E1 = EscenarioDeSesion.EmpresaId;
    private static readonly Guid S1 = EscenarioDeSesion.SucursalId;

    private Task<EscenarioDeSesion> EscenarioAsync(ComprasDeSegmentoFalsas compras) =>
        EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, EscenarioCrm.Ajustes, servicios: s =>
        {
            s.RemoveAll<IComprasDeTerceros>();
            s.AddSingleton<IComprasDeTerceros>(compras);
        });

    private static JsonElement Json(string texto) => JsonDocument.Parse(texto).RootElement.Clone();

    private static Task<RespuestaHttp> CrearAsync(EscenarioDeSesion e, UsuarioCrm quien, string nombre, string criterios, string? clave = null) =>
        e.ConClaveAsync(HttpMethod.Post, Rutas, quien.Token, new { nombre, criterios = Json(criterios) }, clave ?? Guid.NewGuid().ToString());

    private static async Task<string> CrearOkAsync(EscenarioDeSesion e, UsuarioCrm quien, string nombre, string criterios)
    {
        var r = await CrearAsync(e, quien, nombre, criterios);
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        return r.Propiedad("id")!;
    }

    private static async Task<List<string>> NombresAsync(EscenarioDeSesion e, UsuarioCrm quien, string id, string consulta = "")
    {
        var r = await e.ObtenerAsync($"{Rutas}/{id}/terceros{consulta}", quien.Token);
        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
        return [.. r.Cuerpo.GetProperty("datos").EnumerateArray().Select(x => x.GetProperty("nombre").GetString()!)];
    }

    private static async Task<string> TerceroAsync(EscenarioDeSesion e, string ter, string nombre, string[] roles, Guid? clasificacion = null)
    {
        var r = await e.PublicarAsync("/api/v1/ter/terceros", ter, new { tipoPersona = "moral", nombre, clasificacionId = clasificacion, roles, confirmaDistinto = true });
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        return r.Propiedad("id")!;
    }

    [Fact(Timeout = 180_000)]
    public async Task AC_CRM_07_el_segmento_devuelve_exactamente_los_terceros_esperados_por_clasificacion_rol_unidades_y_compras_sin_ajenos()
    {
        var compras = new ComprasDeSegmentoFalsas();
        using var e = await EscenarioAsync(compras);
        var ter = await EscenarioTerceros.UsuarioAsync(e, "ter");
        var gerente = await e.UsuarioAsync("gerente", PermisosDeCrm.OportunidadAdministrar);
        var c1 = Guid.Parse((await e.PublicarAsync("/api/v1/ter/clasificaciones", ter, new { clave = "C1", nombre = "Mayoreo" })).Propiedad("id")!);
        var c2 = Guid.Parse((await e.PublicarAsync("/api/v1/ter/clasificaciones", ter, new { clave = "C2", nombre = "Menudeo" })).Propiedad("id")!);
        var alfa = await TerceroAsync(e, ter, "Alfa", ["cliente"], c1);
        _ = await TerceroAsync(e, ter, "Beta", ["cliente", "proveedor"], c1);
        _ = await TerceroAsync(e, ter, "Gamma", ["cliente"], c2);
        _ = await TerceroAsync(e, ter, "Delta", ["proveedor"], c1);
        await e.EjecutarAsync(
            "INSERT INTO ter_tercero (id, empresa_id, tipo_persona, nombre, nombre_busqueda, creado_en) "
            + $"VALUES (UUID_TO_BIN(UUID()), UUID_TO_BIN('{EscenarioDeSesion.OtraEmpresaId}'), 'fisica', 'Ajeno', 'ajeno', UTC_TIMESTAMP(3))");
        _ = await e.TipoYUnidadAsync(ter, alfa);
        compras.EnPeriodo = id => id == Guid.Parse(alfa);

        var clientesDeC1 = await CrearOkAsync(e, gerente, "Clientes de mayoreo", $"{{\"version\":1,\"roles\":[\"cliente\"],\"clasificaciones\":[\"{c1}\"]}}");
        var clientes = await CrearOkAsync(e, gerente, "Clientes", "{\"version\":1,\"roles\":[\"cliente\"]}");
        var conUnidades = await CrearOkAsync(e, gerente, "Con unidades", "{\"version\":1,\"conUnidades\":true}");
        var conCompras = await CrearOkAsync(e, gerente, "Compraron", "{\"version\":1,\"roles\":[\"cliente\"],\"compras\":{\"desde\":\"2026-01-01\",\"hasta\":\"2026-12-31\"}}");

        Assert.Equal(["Alfa", "Beta"], await NombresAsync(e, gerente, clientesDeC1));
        Assert.Equal(["Alfa", "Beta", "Gamma"], await NombresAsync(e, gerente, clientes));
        Assert.Equal(["Alfa"], await NombresAsync(e, gerente, conUnidades));
        Assert.Equal(["Alfa"], await NombresAsync(e, gerente, conCompras));
    }

    [Theory(Timeout = 180_000)]
    [InlineData("{\"version\":1,\"zona\":\"norte\"}")]
    [InlineData("{\"version\":2,\"roles\":[\"cliente\"]}")]
    [InlineData("{\"version\":1,\"roles\":[\"administrador\"]}")]
    [InlineData("{\"version\":1,\"etiquetas\":[\"vip\"]}")]
    public async Task CP_CRM_401_un_criterio_desconocido_o_invalido_es_422_y_no_se_guarda(string criterios)
    {
        using var e = await EscenarioAsync(new ComprasDeSegmentoFalsas());
        var gerente = await e.UsuarioAsync("gerente", PermisosDeCrm.OportunidadAdministrar);

        var r = await CrearAsync(e, gerente, "Malo", criterios);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, r.Estado);
        Assert.Equal("crm.segmento.criterio_no_valido", r.Codigo);
        Assert.Equal(0, await e.ContarAsync("crm_segmento"));
        Assert.Equal(0, await e.EventosAsync("crm.segmento.guardado"));
    }

    [Fact(Timeout = 180_000)]
    public async Task CP_CRM_401_un_cambio_con_criterio_invalido_es_422_y_el_segmento_queda_igual()
    {
        using var e = await EscenarioAsync(new ComprasDeSegmentoFalsas());
        var gerente = await e.UsuarioAsync("gerente", PermisosDeCrm.OportunidadAdministrar);
        var id = await CrearOkAsync(e, gerente, "Bueno", "{\"version\":1,\"roles\":[\"cliente\"]}");

        var r = await e.ReemplazarAsync($"{Rutas}/{id}", gerente.Token, new { criterios = Json("{\"version\":1,\"zona\":\"sur\"}"), version = 1 });

        Assert.Equal(HttpStatusCode.UnprocessableEntity, r.Estado);
        Assert.Equal("crm.segmento.criterio_no_valido", r.Codigo);
        Assert.Equal(1, (await e.ObtenerAsync($"{Rutas}/{id}", gerente.Token)).Cuerpo.GetProperty("version").GetInt32());
    }

    [Fact(Timeout = 180_000)]
    public async Task CP_CRM_402_un_segmento_de_otra_empresa_es_404_y_la_lista_nunca_trae_terceros_de_otra_empresa()
    {
        using var e = await EscenarioAsync(new ComprasDeSegmentoFalsas());
        var ter = await EscenarioTerceros.UsuarioAsync(e, "ter");
        var gerente = await e.UsuarioAsync("gerente", PermisosDeCrm.OportunidadAdministrar);
        _ = await TerceroAsync(e, ter, "Propio", ["cliente"]);
        var propio = await CrearOkAsync(e, gerente, "Propio", "{\"version\":1,\"roles\":[\"cliente\"]}");
        var ajeno = Guid.NewGuid();
        await e.EjecutarAsync(
            "SET foreign_key_checks = 0; INSERT INTO crm_segmento (id, empresa_id, nombre, criterios, creado_en, creado_por, version) "
            + $"VALUES (UUID_TO_BIN('{ajeno}'), UUID_TO_BIN('{EscenarioDeSesion.OtraEmpresaId}'), 'Ajeno', '{{\"version\":1}}', UTC_TIMESTAMP(3), UUID_TO_BIN('{gerente.Id}'), 1); SET foreign_key_checks = 1");
        var terAjeno = Guid.NewGuid();
        await e.EjecutarAsync(
            "INSERT INTO ter_tercero (id, empresa_id, tipo_persona, nombre, nombre_busqueda, creado_en) "
            + $"VALUES (UUID_TO_BIN('{terAjeno}'), UUID_TO_BIN('{EscenarioDeSesion.OtraEmpresaId}'), 'fisica', 'Tercero Ajeno', 'tercero ajeno', UTC_TIMESTAMP(3))");
        await e.EjecutarAsync($"INSERT INTO ter_tercero_rol (id, empresa_id, tercero_id, rol, desde, creado_en) VALUES (UUID_TO_BIN(UUID()), UUID_TO_BIN('{EscenarioDeSesion.OtraEmpresaId}'), UUID_TO_BIN('{terAjeno}'), 'cliente', UTC_TIMESTAMP(3), UTC_TIMESTAMP(3))");

        Assert.Equal(HttpStatusCode.NotFound, (await e.ObtenerAsync($"{Rutas}/{ajeno}", gerente.Token)).Estado);
        Assert.Equal(HttpStatusCode.NotFound, (await e.ObtenerAsync($"{Rutas}/{ajeno}/terceros", gerente.Token)).Estado);
        Assert.Equal(HttpStatusCode.NotFound, (await e.ReemplazarAsync($"{Rutas}/{ajeno}", gerente.Token, new { nombre = "X", version = 1 })).Estado);
        var lista = await e.ObtenerAsync(Rutas, gerente.Token);
        Assert.Equal(["Propio"], lista.Cuerpo.GetProperty("datos").EnumerateArray().Select(x => x.GetProperty("nombre").GetString()));
        Assert.Equal(["Propio"], await NombresAsync(e, gerente, propio));
    }

    [Fact(Timeout = 180_000)]
    public async Task CP_CRM_403_sin_permiso_es_403_con_crm_apagado_se_niega_y_el_alta_deja_bitacora_evento_y_es_idempotente()
    {
        using var e = await EscenarioAsync(new ComprasDeSegmentoFalsas());
        var gerente = await e.UsuarioAsync("gerente", PermisosDeCrm.OportunidadAdministrar);
        var ana = await e.UsuarioAsync("ana", PermisosDeCrm.ActividadRegistrar);
        var criterios = "{\"version\":1,\"roles\":[\"cliente\"]}";

        var sinPermiso = await CrearAsync(e, ana, "Sin permiso", criterios);
        var primero = await CrearAsync(e, gerente, "Con permiso", criterios, "clave-segmento-1");
        var repetido = await CrearAsync(e, gerente, "Con permiso", criterios, "clave-segmento-1");
        var id = primero.Propiedad("id")!;

        Assert.Equal(HttpStatusCode.Forbidden, sinPermiso.Estado);
        Assert.Equal(HttpStatusCode.Forbidden, (await e.ObtenerAsync(Rutas, ana.Token)).Estado);
        Assert.Equal(HttpStatusCode.Forbidden, (await e.ObtenerAsync($"{Rutas}/{id}/terceros", ana.Token)).Estado);
        Assert.Equal(HttpStatusCode.Created, primero.Estado);
        Assert.Equal(id, repetido.Propiedad("id"));
        Assert.Equal(1, await e.ContarAsync("crm_segmento"));
        Assert.Equal(1, await e.ContarAsync("core_bitacora", "entidad = 'crm_segmento' AND accion = 'alta'"));
        Assert.Equal(1, await e.EventosAsync("crm.segmento.guardado"));

        await ModulosApagados.DeshabilitarAsync(e, "crm");

        var respuestas = new[]
        {
            await CrearAsync(e, gerente, "Otro", criterios), await e.ObtenerAsync(Rutas, gerente.Token), await e.ObtenerAsync($"{Rutas}/{id}", gerente.Token),
            await e.ObtenerAsync($"{Rutas}/{id}/terceros", gerente.Token), await e.ReemplazarAsync($"{Rutas}/{id}", gerente.Token, new { nombre = "X", version = 1 }),
        };
        Assert.All(respuestas, r => Assert.Equal(HttpStatusCode.Forbidden, r.Estado));
    }

    [Fact(Timeout = 180_000)]
    public async Task CP_CRM_406_un_cambio_con_version_vieja_es_409_el_nombre_repetido_es_422_y_el_cambio_deja_bitacora_y_evento()
    {
        using var e = await EscenarioAsync(new ComprasDeSegmentoFalsas());
        var gerente = await e.UsuarioAsync("gerente", PermisosDeCrm.OportunidadAdministrar);
        var id = await CrearOkAsync(e, gerente, "Uno", "{\"version\":1,\"roles\":[\"cliente\"]}");
        _ = await CrearOkAsync(e, gerente, "Dos", "{\"version\":1}");

        var bueno = await e.ReemplazarAsync($"{Rutas}/{id}", gerente.Token, new { criterios = Json("{\"version\":1,\"roles\":[\"proveedor\"]}"), version = 1 });
        var viejo = await e.ReemplazarAsync($"{Rutas}/{id}", gerente.Token, new { nombre = "Tres", version = 1 });
        var repetido = await e.ReemplazarAsync($"{Rutas}/{id}", gerente.Token, new { nombre = "Dos", version = 2 });

        Assert.Equal(HttpStatusCode.OK, bueno.Estado);
        Assert.Equal(2, bueno.Cuerpo.GetProperty("version").GetInt32());
        Assert.Equal(HttpStatusCode.Conflict, viejo.Estado);
        Assert.Equal("core.version_obsoleta", viejo.Codigo);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, repetido.Estado);
        Assert.Equal("core.datos_invalidos", repetido.Codigo);
        Assert.Equal(1, await e.ContarAsync("core_bitacora", "entidad = 'crm_segmento' AND accion = 'cambio'"));
        Assert.Equal(3, await e.EventosAsync("crm.segmento.guardado"));
    }

    [Fact(Timeout = 180_000)]
    public async Task CP_CRM_404_sin_diasSinCompra_no_se_filtra_por_compra_y_con_N_el_borde_es_exacto_y_nunca_comprar_cuenta()
    {
        var compras = new ComprasDeSegmentoFalsas();
        using var e = await EscenarioAsync(compras);
        var ter = await EscenarioTerceros.UsuarioAsync(e, "ter");
        var gerente = await e.UsuarioAsync("gerente", PermisosDeCrm.OportunidadAdministrar);
        var reciente = Guid.Parse(await TerceroAsync(e, ter, "Reciente", ["cliente"]));
        var justoN = Guid.Parse(await TerceroAsync(e, ter, "Justo en N", ["cliente"]));
        _ = await TerceroAsync(e, ter, "Nunca compro", ["cliente"]);
        _ = await TerceroAsync(e, ter, "Proveedor", ["proveedor"]);
        var hoy = DateOnly.FromDateTime(e.Reloj.Ahora.UtcDateTime);
        compras.Ultima = id => id == reciente ? new CompraDeTercero(Guid.NewGuid(), "F-1", hoy.AddDays(-29), 10m, "MXN") : id == justoN ? new CompraDeTercero(Guid.NewGuid(), "F-2", hoy.AddDays(-30), 10m, "MXN") : null;
        var clientes = await CrearOkAsync(e, gerente, "Clientes", "{\"version\":1,\"roles\":[\"cliente\"]}");
        var proveedores = await CrearOkAsync(e, gerente, "Proveedores", "{\"version\":1,\"roles\":[\"proveedor\"]}");

        var sinN = await NombresAsync(e, gerente, clientes);
        var llamadasSinN = compras.Alcances.Count;
        var conN = await NombresAsync(e, gerente, clientes, "?diasSinCompra=30");

        Assert.Equal(["Justo en N", "Nunca compro", "Reciente"], sinN);
        Assert.Equal(0, llamadasSinN);
        Assert.Equal(["Justo en N", "Nunca compro"], conN);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await e.ObtenerAsync($"{Rutas}/{clientes}/terceros?diasSinCompra=0", gerente.Token)).Estado);
        Assert.Equal(HttpStatusCode.BadRequest, (await e.ObtenerAsync($"{Rutas}/{clientes}/terceros?diasSinCompra=abc", gerente.Token)).Estado);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await e.ObtenerAsync($"{Rutas}/{proveedores}/terceros?diasSinCompra=30", gerente.Token)).Estado);
        Assert.Equal(compras.Alcances.Count, llamadasSinN + 1);
    }

    [Fact(Timeout = 300_000)]
    public async Task CP_CRM_405_el_paginado_es_estable_con_y_sin_compras_y_el_alcance_de_compras_es_la_sesion()
    {
        var compras = new ComprasDeSegmentoFalsas();
        using var e = await EscenarioAsync(compras);
        var gerente = await e.UsuarioAsync("gerente", PermisosDeCrm.OportunidadAdministrar);
        await SembrarClientesAsync(e, 450);
        var id = await CrearOkAsync(e, gerente, "Clientes", "{\"version\":1,\"roles\":[\"cliente\"]}");
        var todos = new List<Guid>();
        for (var pagina = 1; pagina <= 5; pagina++)
        {
            var r = await e.ObtenerAsync($"{Rutas}/{id}/terceros?pagina={pagina}&tamano=100", gerente.Token);
            Assert.Equal(450, r.Cuerpo.GetProperty("total").GetInt32());
            todos.AddRange(r.Cuerpo.GetProperty("datos").EnumerateArray().Select(x => x.GetProperty("terceroId").GetGuid()));
        }

        Assert.Equal(450, todos.Distinct().Count());
        var hoy = DateOnly.FromDateTime(e.Reloj.Ahora.UtcDateTime);
        Func<Guid, bool> comproHaceMucho = g => g.ToByteArray()[0] % 2 == 0;
        compras.Ultima = g => comproHaceMucho(g) ? new CompraDeTercero(Guid.NewGuid(), "F-1", hoy.AddDays(-90), 1m, "MXN") : new CompraDeTercero(Guid.NewGuid(), "F-2", hoy.AddDays(-1), 1m, "MXN");
        var esperados = todos.Where(comproHaceMucho).ToList();
        var obtenidos = new List<Guid>();
        for (var pagina = 1; pagina <= 5; pagina++)
        {
            var r = await e.ObtenerAsync($"{Rutas}/{id}/terceros?diasSinCompra=30&pagina={pagina}&tamano=100", gerente.Token);
            Assert.Equal(esperados.Count, r.Cuerpo.GetProperty("total").GetInt32());
            obtenidos.AddRange(r.Cuerpo.GetProperty("datos").EnumerateArray().Select(x => x.GetProperty("terceroId").GetGuid()));
        }

        Assert.Equal(esperados.Count, obtenidos.Count);
        Assert.Equal(esperados.Order(), obtenidos.Order());
        Assert.Equal(esperados.Count, obtenidos.Distinct().Count());
        Assert.NotEmpty(compras.Alcances);
        Assert.All(compras.Alcances, a => Assert.Equal(new AlcanceDeCompras(E1, S1), a));
    }

    [Fact(Timeout = 120_000)]
    public async Task CP_CRM_404_con_un_criterio_de_compras_y_sin_modulo_de_compras_es_422_y_no_inventa_resultado()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, EscenarioCrm.Ajustes, servicios: s => s.RemoveAll<IComprasDeTerceros>());
        var gerente = await e.UsuarioAsync("gerente", PermisosDeCrm.OportunidadAdministrar);
        var id = await CrearOkAsync(e, gerente, "Compraron", "{\"version\":1,\"compras\":{\"desde\":\"2026-01-01\",\"hasta\":\"2026-12-31\"}}");

        var r = await e.ObtenerAsync($"{Rutas}/{id}/terceros", gerente.Token);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, r.Estado);
    }

    [Fact(Timeout = 600_000)]
    public async Task CP_CRM_407_VOLUMEN_100000_terceros_la_pagina_directa_y_la_de_compras_se_miden()
    {
        if (Environment.GetEnvironmentVariable("PLATAFORMA_VOLUMEN_SEGMENTOS") != "1")
        {
            return;
        }

        var compras = new ComprasDeSegmentoFalsas();
        using var e = await EscenarioAsync(compras);
        var gerente = await e.UsuarioAsync("gerente", PermisosDeCrm.OportunidadAdministrar);
        var cuantos = int.TryParse(Environment.GetEnvironmentVariable("PLATAFORMA_VOLUMEN_SEGMENTOS_TERCEROS"), out var pedidos) ? pedidos : 100_000;
        await SembrarClientesAsync(e, cuantos);
        var hoy = DateOnly.FromDateTime(e.Reloj.Ahora.UtcDateTime);
        compras.Ultima = g => g.ToByteArray()[0] % 2 == 0 ? new CompraDeTercero(Guid.NewGuid(), "F-1", hoy.AddDays(-90), 1m, "MXN") : null;
        var id = await CrearOkAsync(e, gerente, "Clientes", "{\"version\":1,\"roles\":[\"cliente\"]}");
        _ = await e.ObtenerAsync($"{Rutas}/{id}/terceros", gerente.Token);

        var reloj = System.Diagnostics.Stopwatch.StartNew();
        var directa = await e.ObtenerAsync($"{Rutas}/{id}/terceros?pagina=500&tamano=50", gerente.Token);
        var msDirecta = reloj.ElapsedMilliseconds;
        reloj.Restart();
        Assert.Equal(HttpStatusCode.OK, directa.Estado);
        try
        {
            var conN = await e.ObtenerAsync($"{Rutas}/{id}/terceros?diasSinCompra=30&pagina=1&tamano=50", gerente.Token);
            Assert.Equal(HttpStatusCode.OK, conN.Estado);
            salida.WriteLine($"VOLUMEN segmentos ({cuantos} clientes): pagina directa {msDirecta} ms; con diasSinCompra (recorre todo, compras en memoria) {reloj.ElapsedMilliseconds} ms, total {conN.Cuerpo.GetProperty("total").GetInt32()}");
        }
        catch (TaskCanceledException)
        {
            salida.WriteLine($"VOLUMEN segmentos ({cuantos} clientes): pagina directa {msDirecta} ms; con diasSinCompra el cliente HTTP de prueba se rindio a los {reloj.ElapsedMilliseconds} ms");
        }
    }

    /// <summary>Siembra clientes ficticios por SQL en la empresa de la sesión (nombres «Cliente 000000»).</summary>
    private static async Task SembrarClientesAsync(EscenarioDeSesion e, int cuantos)
    {
        for (var desde = 0; desde < cuantos; desde += 1000)
        {
            var hasta = Math.Min(cuantos, desde + 1000);
            await e.EjecutarAsync(
                "INSERT INTO ter_tercero (id, empresa_id, tipo_persona, nombre, nombre_busqueda, creado_en) "
                + $"SELECT UUID_TO_BIN(UUID()), UUID_TO_BIN('{E1}'), 'fisica', CONCAT('Cliente ', LPAD(n, 6, '0')), LOWER(CONCAT('Cliente ', LPAD(n, 6, '0'))), UTC_TIMESTAMP(3) "
                + $"FROM (WITH RECURSIVE s(n) AS (SELECT {desde} UNION ALL SELECT n + 1 FROM s WHERE n + 1 < {hasta}) SELECT n FROM s) x");
        }

        await e.EjecutarAsync(
            "INSERT INTO ter_tercero_rol (id, empresa_id, tercero_id, rol, desde, creado_en) "
            + $"SELECT UUID_TO_BIN(UUID()), empresa_id, id, 'cliente', UTC_TIMESTAMP(3), UTC_TIMESTAMP(3) FROM ter_tercero WHERE empresa_id = UUID_TO_BIN('{E1}') AND es_publico_general = 0");
    }
}
