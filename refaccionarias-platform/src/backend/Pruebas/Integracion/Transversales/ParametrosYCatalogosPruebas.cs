using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Core.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Transversales;

/// <summary>
/// SPEC-CORE-002 §5.1 y §10 (IT-021, paso 4): parámetros por nivel (BR-CORE-013, CP-CORE-54) y catálogos generales con sus datos
/// iniciales. Monedas y formas de pago iniciales son valores de prueba, no datos del negocio.
/// </summary>
public sealed class ParametrosYCatalogosPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Vigencia = "core.autorizacion.vigencia_minutos";
    private const string Auto = "core.autorizacion.autoautorizacion_permitida";

    private async Task<(EscenarioDeSesion Escenario, string Token)> EscenarioAsync()
    {
        var e = await EscenarioTransversal.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var (_, _, token) = await e.AdminCore002Async();
        return (e, token);
    }

    private static JsonElement Parametro(RespuestaHttp lista, string codigo) =>
        lista.Cuerpo.GetProperty("datos").EnumerateArray().Single(p => p.GetProperty("codigo").GetString() == codigo);

    private static Task<RespuestaHttp> Poner(EscenarioDeSesion e, string token, string codigo, object cuerpo) =>
        e.ReemplazarAsync($"/api/v1/core/parametros/{codigo}", token, cuerpo);

    [Fact(Timeout = 120_000)]
    public async Task AC_IT021_3_un_parametro_resuelve_sucursal_sobre_empresa_sobre_organizacion_sobre_omision_y_quitar_la_excepcion_regresa_al_nivel_de_arriba()
    {
        using var e = await EscenarioTransversal.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var (usuario, _, token) = await e.AdminCore002Async();
        // D-20: el nivel organización exige alcance de organización.
        await AlcanceDeOrganizacionDePrueba.SembrarAsync(e, usuario.Id);
        var inicial = Parametro(await e.ObtenerAsync("/api/v1/core/parametros?modulo=core", token), Vigencia);
        Assert.Equal(30, inicial.GetProperty("valorEfectivo").GetInt32());
        Assert.Equal("omision", inicial.GetProperty("nivelEfectivo").GetString());
        Assert.Equal("entero", inicial.GetProperty("tipo").GetString());
        Assert.Equal(1, inicial.GetProperty("minimo").GetDecimal());
        Assert.Equal(["organizacion", "empresa", "sucursal"], inicial.GetProperty("nivelesPermitidos").EnumerateArray().Select(x => x.GetString()));
        Assert.Equal(0, inicial.GetProperty("valores").GetArrayLength());

        var empresa = await Poner(e, token, Vigencia, new { nivel = "empresa", valor = 20 });
        Assert.Equal(HttpStatusCode.OK, empresa.Estado);
        Assert.Equal(20, empresa.Cuerpo.GetProperty("valorEfectivo").GetInt32());
        Assert.Equal("empresa", empresa.Propiedad("nivelEfectivo"));
        var organizacion = await Poner(e, token, Vigencia, new { nivel = "organizacion", valor = 99 });
        Assert.Equal(20, organizacion.Cuerpo.GetProperty("valorEfectivo").GetInt32());
        var sucursal = await Poner(e, token, Vigencia, new { nivel = "sucursal", valor = 5 });
        Assert.Equal(5, sucursal.Cuerpo.GetProperty("valorEfectivo").GetInt32());
        Assert.Equal("sucursal", sucursal.Propiedad("nivelEfectivo"));
        Assert.Equal(3, sucursal.Cuerpo.GetProperty("valores").GetArrayLength());

        // Los niveles salen de la sesión: el valor de la sucursal no cuenta en otra sucursal de la misma empresa.
        var otra = await e.EnOperacionAsync(s => s.GetRequiredService<IParametros>().ObtenerAsync(Vigencia, EscenarioDeSesion.OtraSucursalId, CancellationToken.None));
        Assert.Equal(("20", "empresa"), (otra.Valor.Valor, otra.Valor.Nivel));
        var propia = await e.EnOperacionAsync(s => s.GetRequiredService<IParametros>().ObtenerAsync(Vigencia, EscenarioDeSesion.SucursalId, CancellationToken.None));
        Assert.Equal(("5", "sucursal"), (propia.Valor.Valor, propia.Valor.Nivel));

        // Quitar la excepción: valor nulo con la versión vigente.
        var quita = await Poner(e, token, Vigencia, new { nivel = "sucursal", valor = (int?)null, version = sucursal.Cuerpo.GetProperty("valores").EnumerateArray().Single(v => v.GetProperty("nivel").GetString() == "sucursal").GetProperty("version").GetInt32() });
        Assert.Equal(HttpStatusCode.OK, quita.Estado);
        Assert.Equal(20, quita.Cuerpo.GetProperty("valorEfectivo").GetInt32());
        Assert.Equal(1, await e.ContarAsync("core_bitacora", "entidad = 'parametro' AND accion = 'quitar'"));
        Assert.Equal(3, await e.ContarAsync("core_bitacora", "entidad = 'parametro' AND accion = 'alta'"));

        // El nivel se aplica a la organización, empresa y sucursal de la sesión, nunca a lo que envíe el cliente.
        var intento = await Poner(e, token, Vigencia, new { nivel = "empresa", nivelId = Guid.NewGuid(), valor = 25, version = 1 });
        Assert.Equal(HttpStatusCode.OK, intento.Estado);
        Assert.Equal(1, await e.ContarAsync("core_parametro_valor", $"nivel = 'empresa' AND nivel_id = UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}') AND valor = '25'"));
        Assert.Equal(0, await e.ContarAsync("core_parametro_valor", "nivel_id NOT IN (UUID_TO_BIN('" + EscenarioDeSesion.OrganizacionId + "'), UUID_TO_BIN('" + EscenarioDeSesion.EmpresaId + "'), UUID_TO_BIN('" + EscenarioDeSesion.SucursalId + "'))"));
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_IT021_3_un_parametro_solo_admite_excepcion_en_los_niveles_que_declara_y_valida_tipo_y_rango()
    {
        var (e, token) = await EscenarioAsync();
        using var _e = e;

        var nivel = await Poner(e, token, Auto, new { nivel = "sucursal", valor = true });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, nivel.Estado);
        Assert.Equal("core.parametro.nivel_no_permitido", nivel.Codigo);
        Assert.Equal("core.parametro.nivel_no_permitido", (await Poner(e, token, Auto, new { nivel = "organizacion", valor = true })).Codigo);

        var tipo = await Poner(e, token, Vigencia, new { nivel = "empresa", valor = "veinte" });
        Assert.Equal("core.parametro.tipo_invalido", tipo.Codigo);
        Assert.Equal("core.parametro.tipo_invalido", (await Poner(e, token, Vigencia, new { nivel = "empresa", valor = 2.5 })).Codigo);
        Assert.Equal("core.parametro.tipo_invalido", (await Poner(e, token, Auto, new { nivel = "empresa", valor = "si" })).Codigo);

        var rango = await Poner(e, token, Vigencia, new { nivel = "empresa", valor = 0 });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, rango.Estado);
        Assert.Equal("core.parametro.fuera_de_rango", rango.Codigo);
        Assert.Equal("core.parametro.fuera_de_rango", (await Poner(e, token, Vigencia, new { nivel = "empresa", valor = 1441 })).Codigo);

        Assert.Equal(HttpStatusCode.NotFound, (await Poner(e, token, "core.no.existe", new { nivel = "empresa", valor = 1 })).Estado);
        Assert.Equal("core.no_existe", (await Poner(e, token, "core.no.existe", new { nivel = "empresa", valor = 1 })).Codigo);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await Poner(e, token, Vigencia, new { nivel = "planeta", valor = 1 })).Estado);
        Assert.Equal(0, await e.ContarAsync("core_parametro_valor"));
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_IT021_3_cambiar_un_valor_existente_exige_la_version_vigente_y_se_registra_en_la_bitacora()
    {
        var (e, token) = await EscenarioAsync();
        using var _e = e;
        _ = await Poner(e, token, Vigencia, new { nivel = "empresa", valor = 20 });

        var sinVersion = await Poner(e, token, Vigencia, new { nivel = "empresa", valor = 21 });
        Assert.Equal(HttpStatusCode.Conflict, sinVersion.Estado);
        Assert.Equal("core.version_obsoleta", sinVersion.Codigo);
        var buena = await Poner(e, token, Vigencia, new { nivel = "empresa", valor = 21, version = 1 });
        Assert.Equal(HttpStatusCode.OK, buena.Estado);
        Assert.Equal(2, buena.Cuerpo.GetProperty("valores")[0].GetProperty("version").GetInt32());
        Assert.Equal((HttpStatusCode.Conflict, "core.version_obsoleta"), ((await Poner(e, token, Vigencia, new { nivel = "empresa", valor = 22, version = 1 })).Estado, "core.version_obsoleta"));
        Assert.Equal(1, await e.ContarAsync("core_bitacora", "entidad = 'parametro' AND accion = 'cambio'"));

        var (_, sinPermiso) = await e.UsuarioSinPermisosConSesionAsync();
        Assert.Equal(HttpStatusCode.Forbidden, (await Poner(e, sinPermiso, Vigencia, new { nivel = "empresa", valor = 5 })).Estado);
        Assert.Equal(HttpStatusCode.Forbidden, (await e.ObtenerAsync("/api/v1/core/parametros", sinPermiso)).Estado);
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_IT021_4_los_catalogos_traen_sus_datos_iniciales_y_se_crean_editan_y_desactivan_sin_borrarse()
    {
        var (e, token) = await EscenarioAsync();
        using var _e = e;

        var monedas = await e.ObtenerAsync("/api/v1/core/catalogos/monedas", token);
        Assert.Equal(["MXN", "USD"], monedas.Cuerpo.GetProperty("datos").EnumerateArray().Select(x => x.GetProperty("clave").GetString()));
        Assert.Equal(3, (await e.ObtenerAsync("/api/v1/core/catalogos/formas-pago", token)).Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(HttpStatusCode.NotFound, (await e.ObtenerAsync("/api/v1/core/catalogos/inventados", token)).Estado);

        var alta = await e.PublicarAsync("/api/v1/core/catalogos/motivos", token, new { clave = "DEV", descripcion = "Devolución", tipo = "cancelacionVenta" });
        Assert.Equal(HttpStatusCode.Created, alta.Estado);
        Assert.Equal("cancelacionVenta", alta.Propiedad("tipo"));
        var id = alta.Propiedad("id")!;
        var sinTipo = await e.PublicarAsync("/api/v1/core/catalogos/motivos", token, new { clave = "X", descripcion = "Sin tipo" });
        Assert.Equal("core.datos_invalidos", sinTipo.Codigo);

        var edita = await e.ReemplazarAsync($"/api/v1/core/catalogos/motivos/{id}", token, new { clave = "DEV", descripcion = "Devolución de mercancía", tipo = "cancelacionVenta", activo = true, version = 1 });
        Assert.Equal(HttpStatusCode.OK, edita.Estado);
        Assert.Equal(2, edita.Cuerpo.GetProperty("version").GetInt32());
        var vieja = await e.ReemplazarAsync($"/api/v1/core/catalogos/motivos/{id}", token, new { clave = "DEV", descripcion = "Otra", tipo = "cancelacionVenta", activo = true, version = 1 });
        Assert.Equal((HttpStatusCode.Conflict, "core.version_obsoleta"), (vieja.Estado, vieja.Codigo));

        var apaga = await e.ReemplazarAsync($"/api/v1/core/catalogos/motivos/{id}", token, new { clave = "DEV", descripcion = "Devolución de mercancía", tipo = "cancelacionVenta", activo = false, version = 2 });
        Assert.False(apaga.Cuerpo.GetProperty("activo").GetBoolean());
        Assert.Equal(1, await e.ContarAsync("core_motivo"));
        Assert.Equal(0, (await e.ObtenerAsync("/api/v1/core/catalogos/motivos?activo=true", token)).Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(1, (await e.ObtenerAsync("/api/v1/core/catalogos/motivos?activo=false", token)).Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(["alta", "cambio", "desactivar"], await Acciones(e, "motivo"));

        var division = await e.PublicarAsync("/api/v1/core/catalogos/divisiones-territoriales", token, new { clave = "OAX", descripcion = "Oaxaca", nivel = "estado" });
        var hija = await e.PublicarAsync("/api/v1/core/catalogos/divisiones-territoriales", token, new { clave = "OAX-01", descripcion = "Centro", nivel = "municipio", padreId = division.Propiedad("id") });
        Assert.Equal(HttpStatusCode.Created, hija.Estado);
        Assert.Equal(division.Propiedad("id"), hija.Propiedad("padreId"));
        Assert.Equal("core.datos_invalidos", (await e.PublicarAsync("/api/v1/core/catalogos/divisiones-territoriales", token, new { clave = "Z", descripcion = "Z", nivel = "estado", padreId = Guid.NewGuid() })).Codigo);
    }

    private static async Task<IReadOnlyList<string>> Acciones(EscenarioDeSesion e, string entidad)
    {
        await using var conexion = new MySqlConnector.MySqlConnection(e.Cadena);
        await conexion.OpenAsync();
        await using var lector = await new MySqlConnector.MySqlCommand($"SELECT accion FROM core_bitacora WHERE entidad = '{entidad}' ORDER BY creado_en, id", conexion).ExecuteReaderAsync();
        var acciones = new List<string>();
        while (await lector.ReadAsync())
        {
            acciones.Add(lector.GetString(0));
        }

        return acciones;
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_IT021_4_una_clave_repetida_incluida_la_de_un_dato_de_la_plataforma_y_lo_que_esta_en_uso_se_rechazan()
    {
        var (e, token) = await EscenarioAsync();
        using var _e = e;

        var repetida = await e.PublicarAsync("/api/v1/core/catalogos/monedas", token, new { clave = "MXN", descripcion = "Otro peso" });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, repetida.Estado);
        Assert.Equal("core.catalogo.clave_repetida", repetida.Codigo);

        var propia = await e.PublicarAsync("/api/v1/core/catalogos/monedas", token, new { clave = "XTS", descripcion = "Moneda de prueba" });
        Assert.Equal(HttpStatusCode.Created, propia.Estado);
        var id = propia.Propiedad("id")!;
        var choca = await e.ReemplazarAsync($"/api/v1/core/catalogos/monedas/{id}", token, new { clave = "USD", descripcion = "Moneda de prueba", activo = true, version = 1 });
        Assert.Equal("core.catalogo.clave_repetida", choca.Codigo);

        // Una moneda que una empresa usa no se desactiva (core_empresa.moneda).
        await e.EjecutarAsync($"UPDATE core_empresa SET moneda = 'XTS' WHERE id = UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}')");
        var enUso = await e.ReemplazarAsync($"/api/v1/core/catalogos/monedas/{id}", token, new { clave = "XTS", descripcion = "Moneda de prueba", activo = false, version = 1 });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, enUso.Estado);
        Assert.Equal("core.catalogo.en_uso", enUso.Codigo);

        // Los datos de la plataforma los ve toda empresa y esta API no los edita.
        var mxn = (await e.ObtenerAsync("/api/v1/core/catalogos/monedas", token)).Cuerpo.GetProperty("datos").EnumerateArray().First(x => x.GetProperty("clave").GetString() == "MXN").GetProperty("id").GetString();
        Assert.Equal(HttpStatusCode.NotFound, (await e.ReemplazarAsync($"/api/v1/core/catalogos/monedas/{mxn}", token, new { clave = "MXN", descripcion = "Cambiado", activo = false, version = 1 })).Estado);
    }

    [Fact(Timeout = 120_000)]
    public async Task BR_CORE_001_la_moneda_que_usa_otra_empresa_con_la_misma_clave_propia_no_impide_desactivar_la_mia()
    {
        var (e, token) = await EscenarioAsync();
        using var _e = e;
        var propia = await e.PublicarAsync("/api/v1/core/catalogos/monedas", token, new { clave = "XTS", descripcion = "Moneda de prueba" });
        Assert.Equal(HttpStatusCode.Created, propia.Estado);
        var id = propia.Propiedad("id")!;

        // Otra empresa del servidor tiene su propia moneda con la misma clave y la usa como la suya.
        await e.EjecutarAsync(
            "INSERT INTO core_moneda (id, empresa_id, clave, descripcion, creado_en) VALUES "
            + $"(UUID_TO_BIN(UUID()), UUID_TO_BIN('{EscenarioDeSesion.OtraEmpresaId}'), 'XTS', 'Moneda ajena de prueba', UTC_TIMESTAMP(3))");
        await e.EjecutarAsync($"UPDATE core_empresa SET moneda = 'XTS' WHERE id = UUID_TO_BIN('{EscenarioDeSesion.OtraEmpresaId}')");

        var baja = await e.ReemplazarAsync($"/api/v1/core/catalogos/monedas/{id}", token, new { clave = "XTS", descripcion = "Moneda de prueba", activo = false, version = 1 });

        Assert.Equal(HttpStatusCode.OK, baja.Estado);
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_IT021_10_la_lista_de_usuarios_busca_por_nombre_o_por_nombre_de_acceso()
    {
        var (e, token) = await EscenarioAsync();
        using var _e = e;
        foreach (var (acceso, nombre) in new[] { ("mlopez", "María López"), ("jperez", "José Pérez"), ("ana.lopez", "Ana Ruiz") })
        {
            Assert.Equal(HttpStatusCode.Created, (await e.PublicarAsync("/api/v1/core/usuarios", token, new { nombreAcceso = acceso, nombre })).Estado);
        }

        static IEnumerable<string> Accesos(RespuestaHttp r) => r.Cuerpo.GetProperty("datos").EnumerateArray().Select(x => x.GetProperty("nombreAcceso").GetString()!);

        Assert.Equal(["ana.lopez", "mlopez"], Accesos(await e.ObtenerAsync("/api/v1/core/usuarios?q=lopez", token)));
        Assert.Equal(["jperez"], Accesos(await e.ObtenerAsync("/api/v1/core/usuarios?q=JOSÉ", token)));
        Assert.Equal(["ana.lopez"], Accesos(await e.ObtenerAsync("/api/v1/core/usuarios?q=ruiz", token)));
        Assert.Empty(Accesos(await e.ObtenerAsync("/api/v1/core/usuarios?q=nadie", token)));
        Assert.Equal(0, (await e.ObtenerAsync("/api/v1/core/usuarios?q=nadie", token)).Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(4, (await e.ObtenerAsync("/api/v1/core/usuarios?q=%20", token)).Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(["mlopez"], Accesos(await e.ObtenerAsync("/api/v1/core/usuarios?q=lopez&estado=activo&tamano=1&pagina=2", token)));
        Assert.Equal(HttpStatusCode.BadRequest, (await e.ObtenerAsync("/api/v1/core/usuarios?q=" + new string('x', 101), token)).Estado);
        // Una comodín no es un comodín: se busca el texto literal.
        Assert.Empty(Accesos(await e.ObtenerAsync("/api/v1/core/usuarios?q=%25", token)));
    }
}
