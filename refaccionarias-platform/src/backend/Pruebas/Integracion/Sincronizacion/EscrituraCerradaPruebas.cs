using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Core.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Sincronizacion;

/// <summary>
/// Escritura cerrada cuando el central administra el dato (SPEC-SYN-002 §5 y §8.6 paso 2; IT-511, D-503-2). Con un enlace vigente de la
/// empresa, las rutas de CORE, CAT y VEN (reglas de descuento, IT-527) que modifican un dato del central responden 409 <c>syn.dato.lo_administra_el_central</c> sin escribir
/// nada; la lectura no cambia y lo que es de la sucursal sigue abierto. Rutas y código con literales propios (L4). Datos ficticios.
/// </summary>
public sealed partial class EscrituraCerradaPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string CodigoCerrada = "syn.dato.lo_administra_el_central";

    /// <summary>§5: las escrituras de CORE y CAT que tocan un dato del central. Ni una más, ni una menos.</summary>
    private static readonly string[] Cerradas =
    [
        "DELETE /api/v1/core/usuarios/{id:guid}/asignaciones/{asignacionId:guid}",
        "POST /api/v1/cat/categorias",
        "POST /api/v1/cat/conceptos",
        "POST /api/v1/cat/conceptos/{id:guid}/desactivar",
        "POST /api/v1/cat/conceptos/{id:guid}/equivalencias",
        "POST /api/v1/cat/conceptos/{id:guid}/reactivar",
        "POST /api/v1/cat/importaciones",
        "POST /api/v1/cat/impuestos",
        "POST /api/v1/cat/listas-precio",
        "POST /api/v1/cat/marcas",
        "POST /api/v1/cat/precios",
        "POST /api/v1/cat/precios/{id:guid}/cancelar",
        "POST /api/v1/cat/precios/cambio-masivo",
        "POST /api/v1/cat/unidades",
        "POST /api/v1/core/catalogos/{nombre}",
        "POST /api/v1/core/empresas",
        "POST /api/v1/core/roles",
        "POST /api/v1/core/roles/{id:guid}/copiar",
        "POST /api/v1/core/sucursales",
        "POST /api/v1/core/sucursales/{id:guid}/baja",
        "POST /api/v1/core/sucursales/{id:guid}/reactivar",
        "POST /api/v1/core/sucursales/{id:guid}/suspender",
        "POST /api/v1/core/usuarios",
        "POST /api/v1/core/usuarios/{id:guid}/asignaciones",
        "POST /api/v1/core/usuarios/{id:guid}/bloquear",
        "POST /api/v1/core/usuarios/{id:guid}/desactivar",
        "POST /api/v1/core/usuarios/{id:guid}/reactivar",
        "POST /api/v1/ven/reglas-descuento",
        "PUT /api/v1/cat/categorias/{id:guid}",
        "PUT /api/v1/cat/conceptos/{id:guid}",
        "PUT /api/v1/cat/conceptos/{id:guid}/equivalencias/{equivalenciaId:guid}",
        "PUT /api/v1/cat/impuestos/{id:guid}",
        "PUT /api/v1/cat/listas-precio/{id:guid}",
        "PUT /api/v1/cat/margenes-minimos",
        "PUT /api/v1/cat/politicas-precio-sucursal",
        "PUT /api/v1/cat/marcas/{id:guid}",
        "PUT /api/v1/cat/unidades/{id:guid}",
        "PUT /api/v1/core/catalogos/{nombre}/{id:guid}",
        "PUT /api/v1/core/empresas/{id:guid}",
        "PUT /api/v1/core/roles/{id:guid}",
        "PUT /api/v1/core/sucursales/{id:guid}",
        "PUT /api/v1/core/usuarios/{id:guid}",
        "PUT /api/v1/ven/reglas-descuento/{id:guid}",
    ];

    /// <summary>SPEC-CAT-003 CP-12: escrituras de CAT abiertas a propósito aun con el central (crean, no editan lo del central).</summary>
    private static readonly string[] Abiertas = ["POST /api/v1/cat/conceptos/alta-urgente"];

    private static string[] Permisos =>
    [
        .. EscenarioCatalogo.TodosLosPermisos, PermisosDeCore.SucursalAdministrar, PermisosDeCore.UsuarioAdministrar, PermisosDeCore.RolAdministrar,
        PermisosDeCore.ParametroEditar, PermisosDeCore.FolioAdministrar,
    ];

    private static Task EnlazarAsync(EscenarioDeSesion e, Guid empresa, Guid sucursal, string modo = "adoptar", string estado = "enlazado") =>
        e.EjecutarAsync(
            "INSERT INTO syn_enlace (id, url_central, organizacion_id, empresa_id, sucursal_id, modo, huella_clave, epoca, estado, creado_en, actualizado_en) "
            + $"VALUES (UUID_TO_BIN(UUID()), 'https://central.prueba.invalid', UUID_TO_BIN('{EscenarioDeSesion.OrganizacionId}'), UUID_TO_BIN('{empresa}'), "
            + $"UUID_TO_BIN('{sucursal}'), '{modo}', UNHEX(SHA2('prueba-511', 256)), 1, '{estado}', UTC_TIMESTAMP(3), UTC_TIMESTAMP(3))");

    private static async Task<RespuestaHttp> CategoriaAsync(EscenarioDeSesion e, string token, string clave) =>
        await e.PublicarAsync("/api/v1/cat/categorias", token, new { clave, nombre = "Categoría " + clave });

    private static void ExigirCerrada(RespuestaHttp r, string que) =>
        Assert.True(r.Estado == HttpStatusCode.Conflict && r.Codigo == CodigoCerrada, $"{que}: {r.Numero} {r.Texto}");

    [Fact(Timeout = 120_000)]
    public async Task SYN_002_5_las_rutas_marcadas_como_del_central_son_exactamente_las_de_la_lista()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);

        var marcadas = e.Servicios.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .Where(r => r.Metadata.GetMetadata<MetadatoEscrituraDelCentral>() is not null)
            .SelectMany(r => r.Metadata.GetMetadata<IHttpMethodMetadata>()!.HttpMethods.Select(m => m + " /" + r.RoutePattern.RawText!.TrimStart('/')))
            .Order(StringComparer.Ordinal);

        Assert.Equal(Cerradas.Order(StringComparer.Ordinal), marcadas);
        // CP-12: las 22 de CAT siguen cerradas (la política de precio de sucursal, IT-596 D3) y el alta urgente existe, declarada abierta.
        Assert.Equal(22, Cerradas.Count(r => r.Contains(" /api/v1/cat/", StringComparison.Ordinal)));
        var todas = e.Servicios.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .SelectMany(r => r.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods.Select(m => m + " /" + r.RoutePattern.RawText!.TrimStart('/')) ?? []).ToList();
        Assert.All(Abiertas, a => Assert.Contains(a, todas));
        Assert.Empty(Abiertas.Intersect(Cerradas));
    }

    [Fact(Timeout = 300_000)]
    public async Task SYN_002_5_con_enlace_vigente_cada_escritura_del_central_responde_409_sin_escribir_y_la_lectura_sigue()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, new Dictionary<string, string?> { ["Plataforma:Sesion:VidaAccesoMinutos"] = "600" });
        var admin = await e.UsuarioAsync("admin-511", Permisos);
        var (_, sinPermisos) = await e.UsuarioSinPermisosConSesionAsync();
        Assert.Equal(HttpStatusCode.Created, (await CategoriaAsync(e, admin, "ANTES")).Estado);

        await EnlazarAsync(e, EscenarioDeSesion.EmpresaId, EscenarioDeSesion.SucursalId);
        var bitacora = await e.ContarAsync("core_bitacora");
        var categorias = await e.ContarAsync("cat_categoria");

        foreach (var ruta in Cerradas)
        {
            var (metodo, patron) = (ruta[..ruta.IndexOf(' ', StringComparison.Ordinal)], ruta[(ruta.IndexOf(' ', StringComparison.Ordinal) + 1)..]);
            var concreta = Parametro().Replace(patron, "00000000-0000-7000-8000-000000000511");
            ExigirCerrada(await e.EnviarAsync(new HttpMethod(metodo), concreta, admin, new { }), ruta);
        }

        // Una escritura válida también se rechaza (no es la validación la que la detiene), y sin permiso sigue siendo 403.
        ExigirCerrada(await CategoriaAsync(e, admin, "DESPUES"), "categoría válida");
        var sinPermiso = await CategoriaAsync(e, sinPermisos, "SINPERMISO");
        Assert.True(sinPermiso.Estado == HttpStatusCode.Forbidden && sinPermiso.Codigo == "core.permiso.denegado", sinPermiso.Texto);

        Assert.Equal(bitacora, await e.ContarAsync("core_bitacora"));
        Assert.Equal(categorias, await e.ContarAsync("cat_categoria"));

        // La lectura no cambia.
        var lista = await e.ObtenerAsync("/api/v1/cat/categorias", admin);
        Assert.True(lista.Estado == HttpStatusCode.OK && lista.Texto.Contains("ANTES", StringComparison.Ordinal), lista.Texto);
        Assert.Equal(HttpStatusCode.OK, (await e.ObtenerAsync("/api/v1/core/roles", admin)).Estado);
    }

    [Fact(Timeout = 300_000)]
    public async Task SYN_002_5_lo_de_la_sucursal_sigue_abierto_parametro_de_sucursal_si_de_empresa_no()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var admin = await e.UsuarioAsync("admin-511p", Permisos);
        var deEmpresa = await e.ContarAsync("core_parametro_valor", "nivel <> 'sucursal'");
        await EnlazarAsync(e, EscenarioDeSesion.EmpresaId, EscenarioDeSesion.SucursalId, modo: "nueva");

        var deSucursal = await e.ReemplazarAsync("/api/v1/core/parametros/core.autorizacion.vigencia_minutos", admin, new { nivel = "sucursal", valor = 45 });
        Assert.True(deSucursal.Estado == HttpStatusCode.OK, deSucursal.Texto);
        ExigirCerrada(await e.ReemplazarAsync("/api/v1/core/parametros/core.autorizacion.vigencia_minutos", admin, new { nivel = "empresa", valor = 45 }), "parámetro de empresa");
        ExigirCerrada(await e.ReemplazarAsync("/api/v1/core/parametros/core.autorizacion.vigencia_minutos", admin, new { nivel = " organizacion ", valor = 45 }), "parámetro de organización");
        Assert.Equal(deEmpresa, await e.ContarAsync("core_parametro_valor", "nivel <> 'sucursal'"));
    }

    [Fact(Timeout = 300_000)]
    public async Task SYN_002_5_desbloquear_levanta_el_bloqueo_por_intentos_pero_no_el_que_puso_un_administrador()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var admin = await e.UsuarioAsync("admin-511u", Permisos);
        var porAdministrador = (await e.CrearUsuarioAsync("bloqueado-admin")).Id;
        var porIntentos = (await e.CrearUsuarioAsync("bloqueado-intentos")).Id;
        Assert.Equal(HttpStatusCode.OK, (await e.PublicarAsync($"/api/v1/core/usuarios/{porAdministrador}/bloquear", admin)).Estado);
        await e.EjecutarAsync($"UPDATE core_usuario SET estado = 'bloqueado', bloqueado_por_intentos = 1, intentos_fallidos = 5 WHERE id = UUID_TO_BIN('{porIntentos}')");
        await EnlazarAsync(e, EscenarioDeSesion.EmpresaId, EscenarioDeSesion.SucursalId);

        ExigirCerrada(await e.PublicarAsync($"/api/v1/core/usuarios/{porAdministrador}/desbloquear", admin), "bloqueo de administrador");
        Assert.Equal(1, await e.ContarAsync("core_usuario", $"id = UUID_TO_BIN('{porAdministrador}') AND estado = 'bloqueado'"));

        var liberado = await e.PublicarAsync($"/api/v1/core/usuarios/{porIntentos}/desbloquear", admin);
        Assert.True(liberado.Estado == HttpStatusCode.OK, liberado.Texto);
        Assert.Equal(1, await e.ContarAsync("core_usuario", $"id = UUID_TO_BIN('{porIntentos}') AND estado = 'activo' AND intentos_fallidos = 0"));
        Assert.Equal(HttpStatusCode.OK, (await e.PublicarAsync($"/api/v1/core/usuarios/{porIntentos}/restablecer-contrasena", admin)).Estado);
    }

    [Fact(Timeout = 300_000)]
    public async Task SYN_002_5_sin_enlace_con_el_de_otra_empresa_o_revocado_la_escritura_sigue_abierta_y_suspendido_o_con_propiedad_cierra()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var admin = await e.UsuarioAsync("admin-511e", Permisos);
        Assert.Equal(HttpStatusCode.Created, (await CategoriaAsync(e, admin, "SIN")).Estado);

        await EnlazarAsync(e, EscenarioDeSesion.OtraEmpresaId, EscenarioDeSesion.SucursalDeOtraEmpresaId);
        Assert.Equal(HttpStatusCode.Created, (await CategoriaAsync(e, admin, "OTRA")).Estado);

        await e.EjecutarAsync("UPDATE syn_enlace SET estado = 'revocado'");
        await EnlazarAsync(e, EscenarioDeSesion.EmpresaId, EscenarioDeSesion.SucursalId, estado: "revocado");
        Assert.Equal(HttpStatusCode.Created, (await CategoriaAsync(e, admin, "REVOCADO")).Estado);

        await EnlazarAsync(e, EscenarioDeSesion.EmpresaId, EscenarioDeSesion.SucursalId, estado: "suspendido");
        ExigirCerrada(await CategoriaAsync(e, admin, "SUSPENDIDO"), "enlace suspendido");

        await e.EjecutarAsync("UPDATE syn_enlace SET estado = 'enlazado', propiedad_central_en = UTC_TIMESTAMP(3) WHERE vigente = 1");
        ExigirCerrada(await CategoriaAsync(e, admin, "PROPIEDAD"), "propiedad del central");
    }

    [GeneratedRegex(@"\{[^}]+\}")]
    private static partial Regex Parametro();
}
