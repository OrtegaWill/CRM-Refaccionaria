using Microsoft.Extensions.DependencyInjection;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Terceros.Contratos;
using Xunit;
using Xunit.Abstractions;

namespace Plataforma.Pruebas.Integracion.Terceros;

/// <summary>IT-412 (TR1 de V1-c): <see cref="ICriteriosDeSegmento"/> (SPEC-CRM-002 §6.6; AC-CRM-07 lado TER; BR-CORE-001, BR-TER-005). Datos ficticios.</summary>
public sealed class CriteriosDeSegmentoPruebas(MySqlDesechable mysql, ITestOutputHelper salida) : PruebaDeIntegracion(mysql)
{
    private static readonly IReadOnlyDictionary<string, string?> Ajustes = new Dictionary<string, string?> { ["Plataforma:Sesion:VidaAccesoMinutos"] = "600" };

    private static readonly Guid E1 = EscenarioDeSesion.EmpresaId;
    private static readonly Guid E2 = EscenarioDeSesion.OtraEmpresaId;

    private Task<EscenarioDeSesion> EscenarioAsync() => EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, Ajustes);

    [Fact(Timeout = 120_000)]
    public async Task AC_CRM_07_roles_y_clasificacion_devuelven_exactamente_los_terceros_esperados_sin_publico_en_general_ni_inactivos_ni_ajenos()
    {
        using var e = await EscenarioAsync();
        var admin = await e.UsuarioAsync("admin");
        var c1 = Guid.Parse((await e.PublicarAsync("/api/v1/ter/clasificaciones", admin, new { clave = "C1", nombre = "Mayoreo" })).Propiedad("id")!);
        var c2 = Guid.Parse((await e.PublicarAsync("/api/v1/ter/clasificaciones", admin, new { clave = "C2", nombre = "Menudeo" })).Propiedad("id")!);
        var a = await NuevoAsync(e, admin, "Alfa", c1, ["cliente"]);
        var b = await NuevoAsync(e, admin, "Beta", c1, ["cliente", "proveedor"]);
        var g = await NuevoAsync(e, admin, "Gamma", c2, ["cliente"]);
        _ = await NuevoAsync(e, admin, "Delta", c1, ["proveedor"]);
        _ = await NuevoAsync(e, admin, "Epsilon", c1, ["prospecto"]);
        var inactivo = await NuevoAsync(e, admin, "Zeta", c1, ["cliente"]);
        await e.EjecutarAsync($"UPDATE ter_tercero SET estado = 'inactivo' WHERE id = UUID_TO_BIN('{inactivo}')");
        await e.EjecutarAsync(
            "INSERT INTO ter_tercero (id, empresa_id, tipo_persona, nombre, clasificacion_id, nombre_busqueda, creado_en) "
            + $"VALUES (UUID_TO_BIN(UUID()), UUID_TO_BIN('{E2}'), 'fisica', 'Ajeno', NULL, 'ajeno', UTC_TIMESTAMP(3))");
        _ = await e.EnOperacionAsync(s => s.GetRequiredService<ITerceros>().PublicoEnGeneralAsync(E1, default));

        var clientes = await ListarAsync(e, new CriteriosDeTer(null, ["cliente"], null));
        var clientesDeC1 = await ListarAsync(e, new CriteriosDeTer([c1], ["cliente"], null));
        var sinCriterios = await ListarAsync(e, new CriteriosDeTer(null, null, null));
        var dosClasificaciones = await ListarAsync(e, new CriteriosDeTer([c1, c2], ["cliente"], null));

        Assert.Equal([a, b, g], clientes.Elementos.Select(x => x.TerceroId));
        Assert.Equal([a, b], clientesDeC1.Elementos.Select(x => x.TerceroId));
        Assert.Equal(3, dosClasificaciones.Total);
        Assert.Equal(["Alfa", "Beta", "Delta", "Epsilon", "Gamma"], sinCriterios.Elementos.Select(x => x.Nombre));
        Assert.DoesNotContain(sinCriterios.Elementos, x => x.Nombre is "Público en general" or "Ajeno" or "Zeta");
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_CRM_07_con_unidades_solo_cuenta_el_propietario_vigente_de_una_unidad_activa()
    {
        using var e = await EscenarioAsync();
        var admin = await e.UsuarioAsync("admin");
        var conUnidad = await NuevoAsync(e, admin, "Con Unidad", null, ["cliente"]);
        var sinUnidad = await NuevoAsync(e, admin, "Sin Unidad", null, ["cliente"]);
        var exPropietario = await NuevoAsync(e, admin, "Ex Propietario", null, ["cliente"]);
        var (_, unidad) = await e.TipoYUnidadAsync(admin, conUnidad.ToString());
        var cambio = await e.PublicarAsync($"/api/v1/ter/unidades/{unidad}/cambiar-propietario", admin, new { nuevoPropietarioId = exPropietario, version = 1 });
        Assert.True(cambio.Estado == System.Net.HttpStatusCode.OK, cambio.Texto);

        var con = await ListarAsync(e, new CriteriosDeTer(null, null, true));
        var sin = await ListarAsync(e, new CriteriosDeTer(null, null, false));

        Assert.Equal([exPropietario], con.Elementos.Select(x => x.TerceroId));
        Assert.Equal([conUnidad, sinUnidad], sin.Elementos.Select(x => x.TerceroId).Order());
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_CRM_07_la_pagina_de_50_sobre_120_trae_50_con_total_120_en_orden_estable_por_nombre_e_id()
    {
        using var e = await EscenarioAsync();
        _ = await e.UsuarioAsync("admin");
        await SembrarAsync(e, 120, repetidos: true);

        var primera = await ListarAsync(e, new CriteriosDeTer(null, ["cliente"], null), 0, 50);
        var segunda = await ListarAsync(e, new CriteriosDeTer(null, ["cliente"], null), 50, 50);
        var tercera = await ListarAsync(e, new CriteriosDeTer(null, ["cliente"], null), 100, 50);

        Assert.Equal([120, 120, 120], [primera.Total, segunda.Total, tercera.Total]);
        Assert.Equal([50, 50, 20], [primera.Elementos.Count, segunda.Elementos.Count, tercera.Elementos.Count]);
        var todos = primera.Elementos.Concat(segunda.Elementos).Concat(tercera.Elementos).ToList();
        Assert.Equal(120, todos.Select(x => x.TerceroId).Distinct().Count());
        Assert.Equal(todos.OrderBy(x => x.Nombre, StringComparer.OrdinalIgnoreCase).ThenBy(x => x.TerceroId).Select(x => x.TerceroId), todos.Select(x => x.TerceroId));
    }

    [Theory(Timeout = 120_000)]
    [InlineData(-1, 10, null)]
    [InlineData(0, 0, null)]
    [InlineData(0, 201, null)]
    [InlineData(0, 10, "dueño")]
    public async Task BR_CORE_003_una_pagina_o_un_rol_fuera_de_rango_es_dato_invalido(int saltar, int tomar, string? rol)
    {
        using var e = await EscenarioAsync();
        _ = await e.UsuarioAsync("admin");

        var r = await e.EnOperacionAsync(s => s.GetRequiredService<ICriteriosDeSegmento>().ListarAsync(E1, new CriteriosDeTer(null, rol is null ? null : [rol], null), saltar, tomar, default));

        Assert.Equal("core.datos_invalidos", r.Error!.Codigo);
    }

    [Fact(Timeout = 120_000)]
    public async Task VOLUMEN_100000_terceros_la_pagina_de_criterios_se_mide_y_se_explica()
    {
        if (Environment.GetEnvironmentVariable("PLATAFORMA_VOLUMEN_SEGMENTOS") != "1")
        {
            return;
        }

        using var e = await EscenarioAsync();
        _ = await e.UsuarioAsync("admin");
        await SembrarAsync(e, 100_000, repetidos: false);
        var reloj = System.Diagnostics.Stopwatch.StartNew();
        var pagina = await ListarAsync(e, new CriteriosDeTer(null, ["cliente"], true), 0, 50);
        var conUnidades = reloj.ElapsedMilliseconds;
        reloj.Restart();
        var otra = await ListarAsync(e, new CriteriosDeTer(null, ["cliente"], null), 50_000, 50);
        Assert.Equal(50, otra.Elementos.Count);
        salida.WriteLine($"VOLUMEN segmentos: ConUnidades(total {pagina.Total}) {conUnidades} ms; pagina 1000 de clientes {reloj.ElapsedMilliseconds} ms");
    }

    // ---- IT-440 (TR2): recorrido por llave ----

    [Fact(Timeout = 120_000)]
    public async Task CP_440_1_el_recorrido_por_llave_en_lotes_de_50_sobre_120_no_repite_ni_salta_y_va_en_orden_de_id()
    {
        using var e = await EscenarioAsync();
        _ = await e.UsuarioAsync("admin");
        await SembrarAsync(e, 120, repetidos: true);
        // Los nombres no deben seguir el orden de los ids: si el recorrido ordenara por nombre, se vería.
        await e.EjecutarAsync($"UPDATE ter_tercero SET nombre = MD5(CONCAT('x', BIN_TO_UUID(id))) WHERE empresa_id = UUID_TO_BIN('{E1}') AND es_publico_general = 0");

        var vistos = await RecorrerAsync(e, new CriteriosDeTer(null, ["cliente"], null), 50);
        var referencia = await ListarAsync(e, new CriteriosDeTer(null, ["cliente"], null), 0, 200);

        Assert.Equal([50, 50, 20], vistos.Lotes);
        Assert.Equal(120, vistos.Ids.Distinct().Count());
        Assert.Equal(referencia.Elementos.Select(x => x.TerceroId).Order(), vistos.Ids.Order());
        Assert.Equal(vistos.Ids.OrderBy(x => x.ToString("D"), StringComparer.Ordinal), vistos.Ids);
    }

    [Fact(Timeout = 120_000)]
    public async Task CP_440_2_un_lote_exacto_o_el_ultimo_no_anuncia_un_siguiente_y_uno_incompleto_si()
    {
        using var e = await EscenarioAsync();
        _ = await e.UsuarioAsync("admin");
        await SembrarAsync(e, 120, repetidos: false);
        var criterios = new CriteriosDeTer(null, ["cliente"], null);

        var diecinueve = await LoteAsync(e, criterios, null, 119);
        var justo = await LoteAsync(e, criterios, null, 120);
        var resto = await LoteAsync(e, criterios, diecinueve.SiguienteDespuesDeId, 119);

        Assert.Equal(119, diecinueve.Elementos.Count);
        Assert.NotNull(diecinueve.SiguienteDespuesDeId);
        Assert.Equal(diecinueve.Elementos[^1].TerceroId, diecinueve.SiguienteDespuesDeId);
        Assert.Equal(120, justo.Elementos.Count);
        Assert.Null(justo.SiguienteDespuesDeId);
        Assert.Single(resto.Elementos);
        Assert.Null(resto.SiguienteDespuesDeId);
    }

    [Fact(Timeout = 120_000)]
    public async Task CP_440_3_los_filtros_del_recorrido_son_los_de_la_pagina_y_no_trae_inactivos_publico_ni_ajenos()
    {
        using var e = await EscenarioAsync();
        var admin = await e.UsuarioAsync("admin");
        var c1 = Guid.Parse((await e.PublicarAsync("/api/v1/ter/clasificaciones", admin, new { clave = "C1", nombre = "Mayoreo" })).Propiedad("id")!);
        var a = await NuevoAsync(e, admin, "Alfa", c1, ["cliente"]);
        var b = await NuevoAsync(e, admin, "Beta", c1, ["cliente", "proveedor"]);
        _ = await NuevoAsync(e, admin, "Delta", null, ["proveedor"]);
        var inactivo = await NuevoAsync(e, admin, "Zeta", c1, ["cliente"]);
        await e.EjecutarAsync($"UPDATE ter_tercero SET estado = 'inactivo' WHERE id = UUID_TO_BIN('{inactivo}')");
        var ajeno = Guid.NewGuid();
        await e.EjecutarAsync(
            "INSERT INTO ter_tercero (id, empresa_id, tipo_persona, nombre, clasificacion_id, nombre_busqueda, creado_en) "
            + $"VALUES (UUID_TO_BIN('{ajeno}'), UUID_TO_BIN('{E2}'), 'fisica', 'Ajeno', NULL, 'ajeno', UTC_TIMESTAMP(3))");
        await e.EjecutarAsync(
            "INSERT INTO ter_tercero_rol (id, empresa_id, tercero_id, rol, desde, creado_en) "
            + $"VALUES (UUID_TO_BIN(UUID()), UUID_TO_BIN('{E2}'), UUID_TO_BIN('{ajeno}'), 'cliente', UTC_TIMESTAMP(3), UTC_TIMESTAMP(3))");
        _ = await e.EnOperacionAsync(s => s.GetRequiredService<ITerceros>().PublicoEnGeneralAsync(E1, default));

        var clientesDeC1 = await RecorrerAsync(e, new CriteriosDeTer([c1], ["cliente"], null), 1);
        var sinCriterios = await RecorrerAsync(e, new CriteriosDeTer(null, null, null), 2);
        var deLaOtra = await e.EnOperacionAsync(async s => (await s.GetRequiredService<ICriteriosDeSegmento>().ListarDespuesDeAsync(E2, new CriteriosDeTer(null, ["cliente"], null), null, 10, default)).Valor!);

        Assert.Equal([a, b], clientesDeC1.Ids.Order());
        Assert.Equal(3, sinCriterios.Ids.Count);
        Assert.DoesNotContain(inactivo, sinCriterios.Ids);
        Assert.DoesNotContain(ajeno, sinCriterios.Ids);
        Assert.Equal([ajeno], deLaOtra.Elementos.Select(x => x.TerceroId));
    }

    [Theory(Timeout = 120_000)]
    [InlineData(0, null)]
    [InlineData(201, null)]
    [InlineData(10, "dueño")]
    public async Task CP_440_4_un_lote_sin_tope_o_un_rol_fuera_de_rango_es_dato_invalido(int tomar, string? rol)
    {
        using var e = await EscenarioAsync();
        _ = await e.UsuarioAsync("admin");

        var r = await e.EnOperacionAsync(s => s.GetRequiredService<ICriteriosDeSegmento>().ListarDespuesDeAsync(E1, new CriteriosDeTer(null, rol is null ? null : [rol], null), null, tomar, default));

        Assert.Equal("core.datos_invalidos", r.Error!.Codigo);
    }

    [Fact(Timeout = 285_000)]
    public async Task CP_440_5_VOLUMEN_50000_terceros_el_recorrido_por_llave_es_lineal_frente_al_de_paginas_con_saltar()
    {
        if (Environment.GetEnvironmentVariable("PLATAFORMA_VOLUMEN_SEGMENTOS") != "1")
        {
            return;
        }

        using var e = await EscenarioAsync();
        _ = await e.UsuarioAsync("admin");
        await SembrarAsync(e, 50_000, repetidos: false);
        var criterios = new CriteriosDeTer(null, ["cliente"], null);
        var reloj = System.Diagnostics.Stopwatch.StartNew();
        var porLlave = await RecorrerAsync(e, criterios, 200);
        var msLlave = reloj.ElapsedMilliseconds;
        Assert.Equal(50_000, porLlave.Ids.Distinct().Count());

        reloj.Restart();
        var cuantos = 0;
        for (var saltar = 0; saltar < 50_000; saltar += 200)
        {
            cuantos += (await ListarAsync(e, criterios, saltar, 200)).Elementos.Count;
        }

        salida.WriteLine($"VOLUMEN 50000: por llave {msLlave} ms ({porLlave.Lotes.Count} lotes); por saltar {reloj.ElapsedMilliseconds} ms ({cuantos} terceros)");
        Assert.Equal(50_000, cuantos);
    }

    private static Task<LoteDeTercerosDeSegmento> LoteAsync(EscenarioDeSesion e, CriteriosDeTer criterios, Guid? despuesDe, int tomar) =>
        e.EnOperacionAsync(async s =>
        {
            var r = await s.GetRequiredService<ICriteriosDeSegmento>().ListarDespuesDeAsync(E1, criterios, despuesDe, tomar, default);
            Assert.True(r.EsCorrecto, r.Error?.Mensaje);
            return r.Valor!;
        });

    private static async Task<(List<Guid> Ids, List<int> Lotes)> RecorrerAsync(EscenarioDeSesion e, CriteriosDeTer criterios, int tomar)
    {
        var ids = new List<Guid>();
        var lotes = new List<int>();
        Guid? llave = null;
        do
        {
            var lote = await LoteAsync(e, criterios, llave, tomar);
            ids.AddRange(lote.Elementos.Select(x => x.TerceroId));
            lotes.Add(lote.Elementos.Count);
            llave = lote.SiguienteDespuesDeId;
        }
        while (llave is not null && lotes.Count < 10_000);
        return (ids, lotes);
    }

    private static async Task<Guid> NuevoAsync(EscenarioDeSesion e, string token, string nombre, Guid? clasificacion, string[] roles)
    {
        var r = await e.PublicarAsync("/api/v1/ter/terceros", token, new { tipoPersona = "moral", nombre, clasificacionId = clasificacion, roles, confirmaDistinto = true });
        Assert.True(r.Estado == System.Net.HttpStatusCode.Created, r.Texto);
        return Guid.Parse(r.Propiedad("id")!);
    }

    private static Task<PaginaDeTercerosDeSegmento> ListarAsync(EscenarioDeSesion e, CriteriosDeTer criterios, int saltar = 0, int tomar = 50) =>
        e.EnOperacionAsync(async s =>
        {
            var r = await s.GetRequiredService<ICriteriosDeSegmento>().ListarAsync(E1, criterios, saltar, tomar, default);
            Assert.True(r.EsCorrecto, r.Error?.Mensaje);
            return r.Valor!;
        });

    /// <summary>Siembra <paramref name="cuantos"/> clientes ficticios por SQL; con <paramref name="repetidos"/> cada nombre se repite tres veces para probar el desempate por id.</summary>
    private static async Task SembrarAsync(EscenarioDeSesion e, int cuantos, bool repetidos)
    {
        for (var desde = 0; desde < cuantos; desde += 1000)
        {
            var hasta = Math.Min(cuantos, desde + 1000);
            var nombre = repetidos ? "CONCAT('Cliente ', LPAD(n DIV 3, 4, '0'))" : "CONCAT('Cliente ', LPAD(n, 6, '0'))";
            await e.EjecutarAsync(
                "INSERT INTO ter_tercero (id, empresa_id, tipo_persona, nombre, nombre_busqueda, creado_en) "
                + $"SELECT UUID_TO_BIN(UUID()), UUID_TO_BIN('{E1}'), 'fisica', {nombre}, LOWER({nombre}), UTC_TIMESTAMP(3) "
                + $"FROM (WITH RECURSIVE s(n) AS (SELECT {desde} UNION ALL SELECT n + 1 FROM s WHERE n + 1 < {hasta}) SELECT n FROM s) x");
        }

        await e.EjecutarAsync(
            "INSERT INTO ter_tercero_rol (id, empresa_id, tercero_id, rol, desde, creado_en) "
            + $"SELECT UUID_TO_BIN(UUID()), empresa_id, id, 'cliente', UTC_TIMESTAMP(3), UTC_TIMESTAMP(3) FROM ter_tercero WHERE empresa_id = UUID_TO_BIN('{E1}') AND es_publico_general = 0");
    }
}
