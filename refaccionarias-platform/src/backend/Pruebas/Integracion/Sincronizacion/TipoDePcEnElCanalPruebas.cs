using System.Net;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Anfitrion.Sucursal.Arranque;
using Plataforma.Catalogo.Contratos;
using Plataforma.Compartido.Modulos;
using Plataforma.Core.Contratos;
using Plataforma.Inventarios.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Terceros.Contratos;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Sincronizacion;

/// <summary>
/// El canal comprueba que el tipo de la PC admita el módulo de la ruta (BR-SYN-003, SC-011, DEC-095, DEC-112 punto 6; IT-026, criterios 1 a 3).
/// Los módulos que cada tipo admite están en <see cref="Admitidos"/>, con los literales de DEC-095 y DEC-124 (syn/0001, syn/0003 y syn/0010): si cambia
/// qué tipos admiten clientes (TER) y catálogo (CAT), se cambia esa tabla y una migración nueva. Datos ficticios.
/// </summary>
public sealed class TipoDePcEnElCanalPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string CodigoNoAdmitido = "syn.dispositivo.modulo_no_admitido";

    /// <summary>Módulos de negocio que admite cada tipo (DEC-095 y DEC-124; <c>*</c> = todos). CORE y SYN se admiten siempre y no van aquí.</summary>
    private static readonly Dictionary<string, string[]> Admitidos = new()
    {
        ["caja"] = ["ven", "pos", "ter", "cat", "tal"],
        ["mostrador"] = ["ven", "cat", "inv", "ter"],
        ["almacen"] = ["inv", "com", "cat", "ter", "tal"],
        ["administracion"] = ["*"],
        ["taller"] = ["tal", "ter", "cat", "aut"],
    };

    /// <summary>Una ruta de lectura de cada módulo existente: CORE, SYN, TER y CAT.</summary>
    private static readonly (string Modulo, string Ruta)[] Rutas =
    [
        ("core", "/api/v1/core/sesiones/permisos"),
        ("syn", "/api/v1/syn/estado"),
        ("ter", "/api/v1/ter/unidades"),
        ("cat", "/api/v1/cat/conceptos"),
        ("inv", "/api/v1/inv/almacenes"),
    ];

    private static readonly string[] PermisosDelUsuario = [PermisosDeTerceros.TerceroConsultar, PermisosDeCatalogo.ProductoConsultar, PermisosDeCatalogo.ProductoAdministrar, PermisosDeInventarios.ExistenciaConsultar, PermisosDeCore.SucursalAdministrar];

    private static bool Admite(string tipo, string modulo) =>
        modulo is "core" or "syn" || Admitidos[tipo].Contains("*") || Admitidos[tipo].Contains(modulo);

    private Task<EscenarioDeSesion> EscenarioAsync() => EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);

    /// <summary>Una PC activa del tipo dado y un usuario con los permisos de TER y CAT, con la sesión abierta desde esa PC.</summary>
    private static async Task<(PcDePrueba Pc, string Acceso)> PcConSesionAsync(EscenarioDeSesion e, string tipo, string nombre)
    {
        var registrador = await e.AdministradorAsync("registrador-" + nombre);
        var pc = await e.NuevaPcActivaAsync(registrador, "PC " + nombre, tipo);
        await e.CrearUsuarioConRolAsync("usuario-" + nombre, PermisosDelUsuario);
        var (acceso, _) = await e.SesionConPcAsync("usuario-" + nombre, pc);
        return (pc, acceso);
    }

    [Theory(Timeout = 180_000)]
    [InlineData("caja")]
    [InlineData("mostrador")]
    [InlineData("almacen")]
    [InlineData("administracion")]
    [InlineData("taller")]
    public async Task AC_IT026_1_BR_SYN_003_cada_tipo_de_PC_solo_entra_a_los_modulos_que_admite_con_el_403_del_canal(string tipo)
    {
        using var e = await EscenarioAsync();
        var (pc, acceso) = await PcConSesionAsync(e, tipo, tipo);

        foreach (var (modulo, ruta) in Rutas)
        {
            var r = await e.ConPcAsync(HttpMethod.Get, ruta, acceso, pc);
            if (Admite(tipo, modulo))
            {
                Assert.True(r.Estado == HttpStatusCode.OK, $"{tipo} debía entrar a {modulo}: {r.Estado} {r.Codigo}");
            }
            else
            {
                Assert.True(r.Estado == HttpStatusCode.Forbidden, $"{tipo} no debía entrar a {modulo}: {r.Estado}");
                Assert.Equal(CodigoNoAdmitido, r.Codigo);
                Assert.Equal("acceso-denegado", r.Tipo);
            }
        }
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_IT026_1_el_rechazo_por_tipo_va_antes_de_ejecutar_y_no_consume_la_clave_de_idempotencia()
    {
        using var e = await EscenarioAsync();
        var (taller, accesoTaller) = await PcConSesionAsync(e, "taller", "taller");
        var (admin, accesoAdmin) = await PcConSesionAsync(e, "administracion", "admin");
        var cuerpo = new { clave = "ALM", nombre = "Almacén", tipo = "vendible" };
        var antes = await e.ContarAsync("core_idempotencia");

        var rechazada = await e.EnviarAsync(HttpMethod.Post, "/api/v1/inv/almacenes", accesoTaller, cuerpo, taller.Id.ToString(), ("Idempotency-Key", "clave-1"));

        Assert.Equal(HttpStatusCode.Forbidden, rechazada.Estado);
        Assert.Equal(CodigoNoAdmitido, rechazada.Codigo);
        Assert.Equal(0, await e.ContarAsync("inv_almacen"));
        Assert.Equal(antes, await e.ContarAsync("core_idempotencia"));

        // La misma clave y el mismo cuerpo desde una PC que sí admite el módulo se ejecutan: la clave no se había consumido.
        var aceptada = await e.EnviarAsync(HttpMethod.Post, "/api/v1/inv/almacenes", accesoAdmin, cuerpo, admin.Id.ToString(), ("Idempotency-Key", "clave-1"));
        Assert.Equal(HttpStatusCode.Created, aceptada.Estado);
        Assert.Equal(1, await e.ContarAsync("inv_almacen"));
        Assert.Equal(antes + 1, await e.ContarAsync("core_idempotencia"));
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_IT026_1_el_tipo_se_suma_al_permiso_y_no_lo_sustituye()
    {
        using var e = await EscenarioAsync();
        var registrador = await e.AdministradorAsync();
        var admin = await e.NuevaPcActivaAsync(registrador, "PC admin", "administracion");
        var caja = await e.NuevaPcActivaAsync(registrador, "PC taller", "taller");
        await e.CrearUsuarioConRolAsync("sin-permiso", [PermisosDeCatalogo.PrecioConsultar]);
        await e.CrearUsuarioConRolAsync("con-permiso", PermisosDelUsuario);
        var (sinPermisoEnAdmin, _) = await e.SesionConPcAsync("sin-permiso", admin);
        var (conPermisoEnCaja, _) = await e.SesionConPcAsync("con-permiso", caja);

        // Tipo que sí admite el módulo, pero sin el permiso del usuario: lo niega el permiso.
        var porPermiso = await e.ConPcAsync(HttpMethod.Get, "/api/v1/inv/almacenes", sinPermisoEnAdmin, admin);
        // Permiso del usuario, pero tipo que no admite el módulo: lo niega el tipo.
        var porTipo = await e.ConPcAsync(HttpMethod.Get, "/api/v1/inv/almacenes", conPermisoEnCaja, caja);

        Assert.Equal(HttpStatusCode.Forbidden, porPermiso.Estado);
        Assert.Equal("core.permiso.denegado", porPermiso.Codigo);
        Assert.Equal(HttpStatusCode.Forbidden, porTipo.Estado);
        Assert.Equal(CodigoNoAdmitido, porTipo.Codigo);
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_IT026_3_una_PC_suspendida_o_revocada_sigue_respondiendo_dispositivo_no_autorizado_con_su_motivo_aunque_su_tipo_no_admita_el_modulo()
    {
        using var e = await EscenarioAsync();
        var registrador = await e.AdministradorAsync();
        var (suspendible, accesoS) = await PcConSesionAsync(e, "caja", "suspendible");
        var (revocable, accesoR) = await PcConSesionAsync(e, "caja", "revocable");
        Assert.Equal(HttpStatusCode.OK, (await e.PublicarAsync($"{EscenarioSincronizacion.RutaDe(suspendible.Id.ToString())}/suspender", registrador, new { })).Estado);
        Assert.Equal(HttpStatusCode.OK, (await e.PublicarAsync($"{EscenarioSincronizacion.RutaDe(revocable.Id.ToString())}/revocar", registrador, new { })).Estado);

        foreach (var (pc, acceso, motivo) in new[] { (suspendible, accesoS, "suspendida"), (revocable, accesoR, "revocada") })
        {
            foreach (var (_, ruta) in Rutas)
            {
                var r = await e.ConPcAsync(HttpMethod.Get, ruta, acceso, pc);
                Assert.Equal(HttpStatusCode.Forbidden, r.Estado);
                Assert.Equal("core.sesion.dispositivo_no_autorizado", r.Codigo);
                Assert.Equal(motivo, r.Propiedad("motivo"));
            }
        }
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_IT026_2_toda_ruta_registrada_declara_su_modulo_y_es_el_de_su_grupo()
    {
        using var e = await EscenarioAsync();
        var rutas = e.Servicios.GetRequiredService<FuenteDeRutas>().Endpoints.OfType<RouteEndpoint>().ToList();

        Assert.NotEmpty(rutas);
        var sinModulo = rutas.Where(r => r.Metadata.GetMetadata<MetadatoDeModulo>() is null).Select(r => r.RoutePattern.RawText).ToList();
        Assert.True(sinModulo.Count == 0, "Rutas sin módulo declarado: " + string.Join(", ", sinModulo));
        // Los cuatro módulos de negocio existentes están representados.
        Assert.Superset(new HashSet<string> { "core", "syn", "ter", "cat" }, rutas.Select(r => r.Metadata.GetMetadata<MetadatoDeModulo>()!.Codigo).ToHashSet());
        Assert.All(rutas, r => Assert.StartsWith($"/api/v1/{r.Metadata.GetMetadata<MetadatoDeModulo>()!.Codigo}/", r.RoutePattern.RawText, StringComparison.Ordinal));
    }
}
