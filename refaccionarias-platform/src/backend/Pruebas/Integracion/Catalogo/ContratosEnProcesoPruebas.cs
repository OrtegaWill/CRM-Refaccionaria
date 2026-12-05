using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Catalogo.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Catalogo;

/// <summary>Contratos en proceso de servicios, impuestos y equivalencias (SPEC-TAL-001 §F: K4, K5 y K6). Datos ficticios.</summary>
public sealed class ContratosEnProcesoPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static readonly IReadOnlyDictionary<string, string?> Ajustes = new Dictionary<string, string?> { ["Plataforma:Sesion:VidaAccesoMinutos"] = "600" };

    private static readonly Guid Empresa = EscenarioDeSesion.EmpresaId;

    private static readonly Guid Otra = EscenarioDeSesion.OtraEmpresaId;

    private Task<EscenarioDeSesion> EscenarioAsync() => EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, Ajustes);

    [Fact(Timeout = 120_000)]
    public async Task H4_BuscarIdsPorTexto_usa_nombre_y_descripcion_de_la_empresa_y_BuscarIds_no_cambia()
    {
        using var e = await EscenarioAsync();
        var admin = await e.UsuarioAsync("admin");
        var unidad = await e.UnidadAsync(admin);
        var id = await AltaAsync(e, admin, unidad, "TX-1", "producto", new { descripcion = "Texto ficticio con zarzamora azul" });
        await using var alcance = e.Servicios.CreateAsyncScope();
        var conceptos = alcance.ServiceProvider.GetRequiredService<IConceptos>();

        Assert.Equal([id], await conceptos.BuscarIdsPorTextoAsync(Empresa, "azul zarzam", 10, default));
        Assert.Empty(await conceptos.BuscarIdsPorTextoAsync(Otra, "zarzamora", 10, default));
        Assert.Empty(await conceptos.BuscarIdsPorTextoAsync(Empresa, "zarzamora inexistente", 10, default));
        Assert.Empty(await conceptos.BuscarIdsPorTextoAsync(Empresa, " -- ", 10, default));
        Assert.Empty(await conceptos.BuscarIdsAsync(Empresa, "zarzamora", null, 10, default));
    }

    [Fact(Timeout = 120_000)]
    public async Task SPEC_TAL_002_K4_ObtenerVarios_trae_precio_minimo_y_duracion_solo_de_los_servicios_de_la_empresa()
    {
        using var e = await EscenarioAsync();
        var admin = await e.UsuarioAsync("admin");
        var unidad = await e.UnidadAsync(admin);
        var completo = await AltaAsync(e, admin, unidad, "S-1", "servicio", new { servicio = new { precioMinimo = 241.76m, duracionEstimada = 95 } });
        var sinDatos = await AltaAsync(e, admin, unidad, "S-2", "servicio", null);
        var producto = await AltaAsync(e, admin, unidad, "P-1", "producto", null);
        await using var alcance = e.Servicios.CreateAsyncScope();
        var servicios = alcance.ServiceProvider.GetRequiredService<IServicios>();

        var r = await servicios.ObtenerVariosAsync(Empresa, [completo, sinDatos, producto, completo, Guid.NewGuid()], default);

        Assert.Equal(2, r.Count);
        Assert.Equal(new ServicioConsultado(completo, 241.76m, 95), r[completo]);
        Assert.Equal(new ServicioConsultado(sinDatos, null, null), r[sinDatos]);
        Assert.Empty(await servicios.ObtenerVariosAsync(Otra, [completo, sinDatos], default));
        Assert.Empty(await servicios.ObtenerVariosAsync(Empresa, [], default));
    }

    [Fact(Timeout = 120_000)]
    public async Task SPEC_TAL_002_K5_Impuestos_trae_los_vigentes_de_un_concepto_sin_precio_de_lista()
    {
        using var e = await EscenarioAsync();
        var admin = await e.UsuarioAsync("admin");
        var unidad = await e.UnidadAsync(admin);
        var segundo = await ImpuestoAsync(e, admin, "ZB", 8.25m);
        var primero = await ImpuestoAsync(e, admin, "ZA", 3.5m);
        var apagado = await ImpuestoAsync(e, admin, "ZC", 1m);
        var con = await AltaAsync(e, admin, unidad, "I-1", "servicio", new { impuestoIds = new[] { segundo, primero, apagado } });
        var sin = await AltaAsync(e, admin, unidad, "I-2", "producto", null);
        var baja = await e.ReemplazarAsync($"/api/v1/cat/impuestos/{apagado}", admin, new { activo = false, version = 1 });
        Assert.True(baja.Estado == HttpStatusCode.OK, baja.Texto);
        await using var alcance = e.Servicios.CreateAsyncScope();
        var conceptos = alcance.ServiceProvider.GetRequiredService<IConceptos>();

        var r = await conceptos.ImpuestosAsync(Empresa, [con, sin, con, Guid.NewGuid()], default);

        Assert.Equal(2, r.Count);
        Assert.Equal([new ImpuestoDeConcepto(primero, "ZA", "Impuesto ZA", 3.5m), new ImpuestoDeConcepto(segundo, "ZB", "Impuesto ZB", 8.25m)], r[con]);
        Assert.Empty(r[sin]);
        Assert.Empty(await conceptos.ImpuestosAsync(Otra, [con, sin], default));
        Assert.Empty(await conceptos.ImpuestosAsync(Empresa, [], default));
    }

    [Fact(Timeout = 120_000)]
    public async Task SPEC_TAL_003_K6_BR_AUT_004_SonEquivalentes_respeta_la_direccion_y_la_baja()
    {
        using var e = await EscenarioAsync();
        var admin = await e.UsuarioAsync("admin");
        var unidad = await e.UnidadAsync(admin);
        var a = await AltaAsync(e, admin, unidad, "Q-A", "producto", null);
        var b = await AltaAsync(e, admin, unidad, "Q-B", "producto", null);
        var c = await AltaAsync(e, admin, unidad, "Q-C", "producto", null);
        var d = await AltaAsync(e, admin, unidad, "Q-D", "producto", null);
        _ = await EquivalenciaAsync(e, admin, a, b, "direccional");
        _ = await EquivalenciaAsync(e, admin, b, c, "bidireccional");
        var apagada = await EquivalenciaAsync(e, admin, a, d, "bidireccional");
        await using var alcance = e.Servicios.CreateAsyncScope();
        var equivalencias = alcance.ServiceProvider.GetRequiredService<IEquivalencias>();
        Task<bool> Son(Guid concepto, Guid equivalente, Guid? empresa = null) => equivalencias.SonEquivalentesAsync(empresa ?? Empresa, concepto, equivalente, default);

        Assert.True(await Son(a, b));
        Assert.False(await Son(b, a));
        Assert.True(await Son(b, c));
        Assert.True(await Son(c, b));
        Assert.False(await Son(a, c)); // sin transitividad
        Assert.False(await Son(a, a));
        Assert.False(await Son(a, b, Otra));
        Assert.False(await Son(b, c, Otra));
        Assert.True(await Son(a, d));
        var baja = await e.ReemplazarAsync($"/api/v1/cat/conceptos/{a}/equivalencias/{apagada}", admin, new { activa = false, version = 1 });
        Assert.True(baja.Estado == HttpStatusCode.OK, baja.Texto);
        Assert.False(await Son(a, d));
        Assert.False(await Son(d, a));
    }

    private static async Task<Guid> AltaAsync(EscenarioDeSesion e, string token, string unidad, string codigo, string tipo, object? extra)
    {
        var r = await e.ConceptoAsync(token, unidad, codigo, tipo, extra: extra);
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        return Guid.Parse(r.Propiedad("id")!);
    }

    private static async Task<Guid> ImpuestoAsync(EscenarioDeSesion e, string token, string clave, decimal tasa)
    {
        var r = await e.PublicarAsync("/api/v1/cat/impuestos", token, new { clave, nombre = "Impuesto " + clave, tasa });
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        return Guid.Parse(r.Propiedad("id")!);
    }

    private static async Task<string> EquivalenciaAsync(EscenarioDeSesion e, string token, Guid concepto, Guid equivalente, string direccion)
    {
        var r = await e.PublicarAsync($"/api/v1/cat/conceptos/{concepto}/equivalencias", token, new { equivalenteId = equivalente, direccion });
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        return r.Propiedad("id")!;
    }
}
