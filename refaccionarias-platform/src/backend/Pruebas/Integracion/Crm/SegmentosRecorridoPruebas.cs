using System.Diagnostics;
using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Plataforma.Crm.Aplicacion;
using Plataforma.Crm.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Terceros.Contratos;
using Xunit;
using Xunit.Abstractions;

namespace Plataforma.Pruebas.Integracion.Crm;

/// <summary>
/// SPEC-CRM-002 §6 punto 6 (IT-441, CR4b): los recorridos completos de CRM leen TER por llave, conservan el orden por nombre e id y tienen un tope de tamaño (422 <c>crm.segmento.demasiado_grande</c>).
/// Rutas, códigos y totales con literales propios (L4). Datos ficticios; hoy de las pruebas: 2026-11-30.
/// </summary>
[Collection(ColeccionEstadoGlobal.Nombre)]
public sealed class SegmentosRecorridoPruebas(MySqlDesechable mysql, ITestOutputHelper salida) : PruebaDeCrm(mysql)
{
    private const string Rutas = "/api/v1/crm/segmentos";
    private const string Indicadores = "/api/v1/crm/indicadores?desde=2026-11-01&hasta=2026-11-30&diasSinCompra=30";
    private static readonly Guid E1 = EscenarioDeSesion.EmpresaId;
    private static readonly Guid S1 = EscenarioDeSesion.SucursalId;

    private Task<EscenarioDeSesion> EscenarioAsync(ComprasDeSegmentoFalsas compras, int? tope = null) =>
        EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, EscenarioCrm.Ajustes, servicios: s =>
        {
            s.RemoveAll<IComprasDeTerceros>();
            s.AddSingleton<IComprasDeTerceros>(compras);
            if (tope is { } maximo)
            {
                s.RemoveAll<LimitesDeRecorrido>();
                s.AddSingleton(new LimitesDeRecorrido(maximo));
            }
        });

    private static async Task<string> SegmentoDeClientesAsync(EscenarioDeSesion e, UsuarioCrm quien, string criterios = "{\"version\":1,\"roles\":[\"cliente\"]}")
    {
        var r = await e.ConClaveAsync(HttpMethod.Post, Rutas, quien.Token, new { nombre = $"Clientes {Guid.NewGuid()}", criterios = JsonDocument.Parse(criterios).RootElement.Clone() }, Guid.NewGuid().ToString());
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        return r.Propiedad("id")!;
    }

    private static async Task<List<(Guid Id, string Nombre)>> TodoAsync(EscenarioDeSesion e, UsuarioCrm quien, string id, string consulta)
    {
        var salidaDeTodo = new List<(Guid, string)>();
        for (var pagina = 1; ; pagina++)
        {
            var r = await e.ObtenerAsync($"{Rutas}/{id}/terceros?{consulta}&pagina={pagina}&tamano=200", quien.Token);
            Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
            var datos = r.Cuerpo.GetProperty("datos").EnumerateArray().Select(x => (x.GetProperty("terceroId").GetGuid(), x.GetProperty("nombre").GetString()!)).ToList();
            salidaDeTodo.AddRange(datos);
            if (salidaDeTodo.Count >= r.Cuerpo.GetProperty("total").GetInt32() || datos.Count == 0)
            {
                return salidaDeTodo;
            }
        }
    }

    /// <summary>Siembra clientes ficticios «Cliente 000000» en la empresa dada, con ids sin relación con el nombre (hash; UUID() sale en orden de tiempo y taparía una mutación de orden), del número <paramref name="desde"/> al <paramref name="hasta"/> (sin incluirlo).</summary>
    private static async Task SembrarAsync(EscenarioDeSesion e, Guid empresa, int desde, int hasta, string prefijo = "Cliente ")
    {
        for (var paso = desde; paso < hasta; paso += 1000)
        {
            var fin = Math.Min(hasta, paso + 1000);
            await e.EjecutarAsync(
                "INSERT INTO ter_tercero (id, empresa_id, tipo_persona, nombre, nombre_busqueda, creado_en) "
                + $"SELECT UNHEX(MD5(CONCAT('{empresa}{prefijo}', n))), UUID_TO_BIN('{empresa}'), 'fisica', CONCAT('{prefijo}', LPAD(n, 6, '0')), LOWER(CONCAT('{prefijo}', LPAD(n, 6, '0'))), UTC_TIMESTAMP(3) "
                + $"FROM (WITH RECURSIVE s(n) AS (SELECT {paso} UNION ALL SELECT n + 1 FROM s WHERE n + 1 < {fin}) SELECT n FROM s) x");
        }

        await e.EjecutarAsync(
            "INSERT INTO ter_tercero_rol (id, empresa_id, tercero_id, rol, desde, creado_en) "
            + $"SELECT UUID_TO_BIN(UUID()), empresa_id, id, 'cliente', UTC_TIMESTAMP(3), UTC_TIMESTAMP(3) FROM ter_tercero t WHERE t.empresa_id = UUID_TO_BIN('{empresa}') AND t.es_publico_general = 0 "
            + "AND NOT EXISTS (SELECT 1 FROM ter_tercero_rol r WHERE r.tercero_id = t.id AND r.rol = 'cliente')");
    }

    private static CompraDeTercero Vieja(DateOnly hoy) => new(Guid.NewGuid(), "F-441", hoy.AddDays(-90), 1m, "MXN");

    [Fact(Timeout = 300_000)]
    public async Task CP_CRM_441_1_y_2_el_recorrido_por_llave_no_salta_ni_repite_y_conserva_el_orden_por_nombre()
    {
        var compras = new ComprasDeSegmentoFalsas();
        using var e = await EscenarioAsync(compras);
        var gerente = await e.UsuarioAsync("gerente", PermisosDeCrm.OportunidadAdministrar);
        await SembrarAsync(e, E1, 0, 650);
        var directo = await SegmentoDeClientesAsync(e, gerente);
        var todos = await TodoAsync(e, gerente, directo, "x=1");
        Assert.Equal(650, todos.Count);
        var hoy = DateOnly.FromDateTime(e.Reloj.Ahora.UtcDateTime);
        compras.Ultima = g => g.ToByteArray()[0] % 3 == 0 ? Vieja(hoy) : new CompraDeTercero(Guid.NewGuid(), "F-r", hoy.AddDays(-1), 1m, "MXN");
        compras.EnPeriodo = g => g.ToByteArray()[1] % 2 == 0;
        var conPeriodo = await SegmentoDeClientesAsync(e, gerente, "{\"version\":1,\"roles\":[\"cliente\"],\"compras\":{\"desde\":\"2026-01-01\",\"hasta\":\"2026-12-31\"}}");

        var porPeriodo = await TodoAsync(e, gerente, conPeriodo, "x=1");
        var sinCompra = await TodoAsync(e, gerente, directo, "diasSinCompra=30");

        var esperadosPeriodo = todos.Where(t => compras.EnPeriodo(t.Id)).Select(t => t.Id).Order().ToList();
        Assert.Equal(esperadosPeriodo, porPeriodo.Select(t => t.Id).Order().ToList());
        Assert.Equal(esperadosPeriodo.Count, porPeriodo.Select(t => t.Id).Distinct().Count());
        var esperadosSin = todos.Where(t => t.Id.ToByteArray()[0] % 3 == 0).Select(t => t.Id).Order().ToList();
        Assert.Equal(esperadosSin, sinCompra.Select(t => t.Id).Order().ToList());
        Assert.Equal(esperadosSin.Count, sinCompra.Select(t => t.Id).Distinct().Count());
        Assert.Equal(porPeriodo.Select(t => t.Nombre).Order(StringComparer.Ordinal), porPeriodo.Select(t => t.Nombre));
        Assert.Equal(sinCompra.Select(t => t.Nombre).Order(StringComparer.Ordinal), sinCompra.Select(t => t.Nombre));
    }

    [Fact(Timeout = 300_000)]
    public async Task CP_CRM_441_3_VOLUMEN_20000_clientes_con_N_se_recorren_por_llave_dentro_de_un_tope_generoso()
    {
        var compras = new ComprasDeSegmentoFalsas();
        using var e = await EscenarioAsync(compras);
        var gerente = await e.UsuarioAsync("gerente", PermisosDeCrm.OportunidadAdministrar);
        await SembrarAsync(e, E1, 0, 20_000);
        var hoy = DateOnly.FromDateTime(e.Reloj.Ahora.UtcDateTime);
        compras.Ultima = g => g.ToByteArray()[0] % 2 == 0 ? Vieja(hoy) : new CompraDeTercero(Guid.NewGuid(), "F-r", hoy.AddDays(-1), 1m, "MXN");
        var id = await SegmentoDeClientesAsync(e, gerente);
        _ = await e.ObtenerAsync($"{Rutas}/{id}/terceros", gerente.Token);

        var reloj = Stopwatch.StartNew();
        var r = await e.ObtenerAsync($"{Rutas}/{id}/terceros?diasSinCompra=30&pagina=1&tamano=50", gerente.Token);
        reloj.Stop();

        Assert.Equal(HttpStatusCode.OK, r.Estado);
        Assert.InRange(r.Cuerpo.GetProperty("total").GetInt32(), 9_000, 11_000);
        salida.WriteLine($"VOLUMEN CR4b: 20000 clientes con diasSinCompra por llave: {reloj.ElapsedMilliseconds} ms");
        Assert.True(reloj.ElapsedMilliseconds < 30_000, $"tardó {reloj.ElapsedMilliseconds} ms");
    }

    [Fact(Timeout = 300_000)]
    public async Task CP_CRM_441_6_el_tope_cuenta_los_terceros_leidos_y_no_los_que_cumplen_y_la_pagina_directa_no_se_topa()
    {
        var compras = new ComprasDeSegmentoFalsas();
        using var e = await EscenarioAsync(compras, tope: 300);
        var gerente = await e.UsuarioAsync("gerente", PermisosDeCrm.OportunidadAdministrar, PermisosDeCrm.ActividadConsultarTodas);
        await SembrarAsync(e, E1, 0, 450);
        var hoy = DateOnly.FromDateTime(e.Reloj.Ahora.UtcDateTime);
        compras.Ultima = _ => new CompraDeTercero(Guid.NewGuid(), "F-reciente", hoy.AddDays(-1), 1m, "MXN");
        var id = await SegmentoDeClientesAsync(e, gerente);

        var recorrido = await e.ObtenerAsync($"{Rutas}/{id}/terceros?diasSinCompra=30", gerente.Token);
        var directa = await e.ObtenerAsync($"{Rutas}/{id}/terceros", gerente.Token);
        var indicadores = await e.ObtenerAsync(Indicadores, gerente.Token);

        Assert.Equal((HttpStatusCode.UnprocessableEntity, "crm.segmento.demasiado_grande"), (recorrido.Estado, recorrido.Codigo));
        Assert.Equal(HttpStatusCode.OK, directa.Estado);
        Assert.Equal(450, directa.Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "crm.segmento.demasiado_grande"), (indicadores.Estado, indicadores.Codigo));
    }

    [Fact(Timeout = 300_000)]
    public async Task CP_CRM_441_4_y_7_en_el_tope_exacto_responde_y_un_tercero_mas_es_422_y_lo_de_otra_empresa_no_cuenta()
    {
        var compras = new ComprasDeSegmentoFalsas();
        using var e = await EscenarioAsync(compras, tope: 450);
        var gerente = await e.UsuarioAsync("gerente", PermisosDeCrm.OportunidadAdministrar);
        await SembrarAsync(e, E1, 0, 450);
        await SembrarAsync(e, EscenarioDeSesion.OtraEmpresaId, 1000, 1100, "Ajeno ");
        var hoy = DateOnly.FromDateTime(e.Reloj.Ahora.UtcDateTime);
        compras.Ultima = _ => Vieja(hoy);
        var id = await SegmentoDeClientesAsync(e, gerente);

        var enElTope = await TodoAsync(e, gerente, id, "diasSinCompra=30");
        await SembrarAsync(e, E1, 450, 451);
        var pasado = await e.ObtenerAsync($"{Rutas}/{id}/terceros?diasSinCompra=30", gerente.Token);

        Assert.Equal(450, enElTope.Count);
        Assert.DoesNotContain(enElTope, t => t.Nombre.StartsWith("Ajeno", StringComparison.Ordinal));
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "crm.segmento.demasiado_grande"), (pasado.Estado, pasado.Codigo));
        Assert.Equal(450, pasado.Cuerpo.GetProperty("maximo").GetInt32());
        Assert.NotEmpty(compras.Alcances);
        Assert.All(compras.Alcances, a => Assert.Equal(new AlcanceDeCompras(E1, S1), a));
    }

    [Fact(Timeout = 180_000)]
    public async Task CP_CRM_441_8_un_N_negativo_es_400_y_no_llama_a_compras()
    {
        var compras = new ComprasDeSegmentoFalsas();
        using var e = await EscenarioAsync(compras);
        var gerente = await e.UsuarioAsync("gerente", PermisosDeCrm.OportunidadAdministrar);
        var id = await SegmentoDeClientesAsync(e, gerente);

        var negativo = await e.ObtenerAsync($"{Rutas}/{id}/terceros?diasSinCompra=-5", gerente.Token);

        Assert.Equal(HttpStatusCode.BadRequest, negativo.Estado);
        Assert.Empty(compras.Alcances);
    }
}
