using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Terceros.Contratos;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Terceros;

/// <summary>Una sección de la vista única que aporta un módulo ausente en el producto (lo haría VEN), para probar la composición.</summary>
internal sealed class SeccionDePrueba(string modulo, string permiso, bool falla = false) : ISeccionHistorialTercero
{
    public string Modulo => modulo;

    public string Titulo => "Sección " + modulo;

    public string PermisoRequerido => permiso;

    public Task<PaginaDeSeccion> ObtenerAsync(Guid empresaId, Guid terceroId, DateTimeOffset? desde, DateTimeOffset? hasta, int pagina, int tamano, CancellationToken cancelacion) =>
        falla
            ? throw new InvalidOperationException("El módulo no responde.")
            : Task.FromResult(new PaginaDeSeccion(1, [new ElementoDeHistorial("documento", Guid.NewGuid(), "F-1", DateTimeOffset.UtcNow, "Venta de prueba", 10m, "confirmado")]));
}

internal static class EscenarioTerceros
{
    public static readonly string[] Todos =
    [
        PermisosDeTerceros.TerceroConsultar, PermisosDeTerceros.TerceroCrear, PermisosDeTerceros.TerceroEditar, PermisosDeTerceros.TerceroCondiciones,
        PermisosDeTerceros.TerceroInactivar, PermisosDeTerceros.TerceroBloquear, PermisosDeTerceros.UnidadAdministrar,
    ];

    public static async Task<string> UsuarioAsync(this EscenarioDeSesion e, string nombre, params string[] permisos)
    {
        _ = await e.CrearUsuarioConRolAsync(nombre, permisos.Length == 0 ? Todos : permisos);
        return await e.TokenDeAsync(nombre);
    }

    public static async Task<RespuestaHttp> TerceroAsync(this EscenarioDeSesion e, string token, string nombre, string? identificador = null, string? telefono = null, string[]? roles = null, bool confirma = true) =>
        await e.PublicarAsync("/api/v1/ter/terceros", token, new { tipoPersona = "moral", nombre, identificadorFiscal = identificador, telefono, roles, confirmaDistinto = confirma });

    public static async Task<string> TerceroOkAsync(this EscenarioDeSesion e, string token, string nombre, string? identificador = null, string[]? roles = null)
    {
        var r = await e.TerceroAsync(token, nombre, identificador, roles: roles);
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        return r.Propiedad("id")!;
    }

    public static async Task<(string TipoId, string Unidad)> TipoYUnidadAsync(this EscenarioDeSesion e, string token, string propietario, string identificador = "ABC-123")
    {
        var tipo = await e.PublicarAsync("/api/v1/ter/tipos-unidad", token, new { clave = "T-" + identificador, nombre = "Tipo de prueba", medidaUso = "kilometros" });
        Assert.True(tipo.Estado == HttpStatusCode.Created, tipo.Texto);
        var unidad = await e.PublicarAsync("/api/v1/ter/unidades", token, new { tipoUnidadId = tipo.Propiedad("id"), identificador, descripcion = "Unidad de prueba", propietarioId = propietario });
        Assert.True(unidad.Estado == HttpStatusCode.Created, unidad.Texto);
        return (tipo.Propiedad("id")!, unidad.Propiedad("id")!);
    }
}

/// <summary>SPEC-TER-001 §5.1, §6, §7, §8 y §10 (IT-023): terceros con roles, duplicados, alta rápida, público en general, contactos, condiciones, bloqueos y vista única.</summary>
public sealed class TercerosPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static readonly IReadOnlyDictionary<string, string?> Ajustes = new Dictionary<string, string?> { ["Plataforma:Sesion:VidaAccesoMinutos"] = "600" };

    private Task<EscenarioDeSesion> EscenarioAsync(Action<IServiceCollection>? servicios = null) =>
        EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, Ajustes, null, servicios);

    [Fact(Timeout = 120_000)]
    public async Task AC_TER_01_un_tercero_con_dos_roles_es_una_sola_ficha()
    {
        using var e = await EscenarioAsync();
        var admin = await e.UsuarioAsync("admin");

        var id = await e.TerceroOkAsync(admin, "Transportes del Sur", "TSU010101AB1", ["cliente"]);
        var conRol = await e.PublicarAsync($"/api/v1/ter/terceros/{id}/roles", admin, new { rol = "proveedor", version = 1 });
        var repetido = await e.PublicarAsync($"/api/v1/ter/terceros/{id}/roles", admin, new { rol = "proveedor", version = 2 });
        var invalido = await e.PublicarAsync($"/api/v1/ter/terceros/{id}/roles", admin, new { rol = "dueño", version = 2 });

        Assert.Equal(HttpStatusCode.OK, conRol.Estado);
        Assert.Equal(["cliente", "proveedor"], conRol.Cuerpo.GetProperty("roles").EnumerateArray().Select(r => r.GetString()));
        Assert.Equal("ter.tercero.rol_repetido", repetido.Codigo);
        Assert.Equal("ter.tercero.rol_no_valido", invalido.Codigo);
        Assert.Equal(1, await e.ContarAsync("ter_tercero", "es_publico_general = 0"));
        var quitado = await e.EliminarAsync($"/api/v1/ter/terceros/{id}/roles/proveedor?version=2", admin);
        Assert.Equal(HttpStatusCode.OK, quitado.Estado);
        Assert.Equal(["cliente"], quitado.Cuerpo.GetProperty("roles").EnumerateArray().Select(r => r.GetString()));
        Assert.Equal(1, await e.ContarAsync("core_bitacora", "entidad = 'ter_tercero' AND accion = 'rol_baja'"));
    }

    [Fact(Timeout = 120_000)]
    public async Task BR_TER_001_el_identificador_fiscal_repetido_siempre_es_409_con_la_ficha_existente()
    {
        using var e = await EscenarioAsync();
        var admin = await e.UsuarioAsync("admin");
        var id = await e.TerceroOkAsync(admin, "Refacciones Uno", "ABC010101XX1", ["proveedor"]);

        var repetido = await e.TerceroAsync(admin, "Otro nombre distinto", "abc010101xx1", confirma: true);
        var buscar = await e.PublicarAsync("/api/v1/ter/terceros/buscar-duplicados", admin, new { identificadorFiscal = "ABC010101XX1" });

        Assert.Equal(HttpStatusCode.Conflict, repetido.Estado);
        Assert.Equal("ter.tercero.identificador_fiscal_repetido", repetido.Codigo);
        Assert.Equal(id, repetido.Cuerpo.GetProperty("existente").GetProperty("id").GetString());
        Assert.Equal("proveedor", repetido.Cuerpo.GetProperty("existente").GetProperty("roles")[0].GetString());
        Assert.Equal(["identificadorFiscal"], buscar.Cuerpo.GetProperty("coincidencias")[0].GetProperty("criterios").EnumerateArray().Select(c => c.GetString()));
    }

    [Fact(Timeout = 120_000)]
    public async Task CP_TER_concurrencia_dos_altas_simultaneas_del_mismo_identificador_la_segunda_recibe_conflicto()
    {
        using var e = await EscenarioAsync();
        var admin = await e.UsuarioAsync("admin");

        var respuestas = await Task.WhenAll(Enumerable.Range(1, 6).Select(i => e.TerceroAsync(admin, "Cliente concurrente " + i, "CON010101AA1")));

        Assert.Equal(1, respuestas.Count(r => r.Estado == HttpStatusCode.Created));
        Assert.All(respuestas.Where(r => r.Estado != HttpStatusCode.Created), r => Assert.Equal("ter.tercero.identificador_fiscal_repetido", r.Codigo));
        Assert.Equal(1, await e.ContarAsync("ter_tercero", "identificador_fiscal = 'CON010101AA1'"));
    }

    [Fact(Timeout = 120_000)]
    public async Task FR_TER_alta_rapida_nombre_y_telefono_deja_la_ficha_incompleta_y_el_tipo_de_persona_la_completa()
    {
        using var e = await EscenarioAsync();
        var admin = await e.UsuarioAsync("admin");

        var rapida = await e.PublicarAsync("/api/v1/ter/terceros", admin, new { nombre = "Juan Pérez", telefono = "9511234567" });
        var sinTelefono = await e.PublicarAsync("/api/v1/ter/terceros", admin, new { nombre = "Sin teléfono" });
        var id = rapida.Propiedad("id")!;
        var completada = await e.ReemplazarAsync($"/api/v1/ter/terceros/{id}", admin, new { tipoPersona = "fisica", identificadorFiscal = "PEPJ800101AA1", version = 1 });
        var incompletos = await e.ObtenerAsync("/api/v1/ter/terceros?incompleto=true", admin);

        Assert.Equal(HttpStatusCode.Created, rapida.Estado);
        Assert.True(rapida.Cuerpo.GetProperty("incompleto").GetBoolean());
        Assert.Equal("9511234567", rapida.Cuerpo.GetProperty("contactoPrincipal").GetProperty("telefono").GetString());
        Assert.Equal(["cliente"], rapida.Cuerpo.GetProperty("roles").EnumerateArray().Select(r => r.GetString()));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, sinTelefono.Estado);
        Assert.False(completada.Cuerpo.GetProperty("incompleto").GetBoolean());
        Assert.Equal(0, incompletos.Cuerpo.GetProperty("total").GetInt32());
    }

    [Fact(Timeout = 120_000)]
    public async Task SPEC_TER_001_6_1_el_alta_avisa_de_telefono_exacto_y_nombre_parecido_y_deja_confirmar_que_es_otra()
    {
        using var e = await EscenarioAsync();
        var admin = await e.UsuarioAsync("admin");
        _ = await e.PublicarAsync("/api/v1/ter/terceros", admin, new { nombre = "Autopartes Muñoz", telefono = "5551110000", confirmaDistinto = true });

        var porTelefono = await e.TerceroAsync(admin, "Otra razón", telefono: "5551110000", confirma: false);
        var porNombre = await e.TerceroAsync(admin, "autopartes munoz", confirma: false);
        var unaLetra = await e.TerceroAsync(admin, "Autopartes Muñoza", confirma: false);
        var dos = await e.TerceroAsync(admin, "Autopartes Muñozaa", confirma: false);
        var distinto = await e.TerceroAsync(admin, "Refaccionaria Lupita", confirma: false);
        var confirmado = await e.TerceroAsync(admin, "Autopartes Muñoz", confirma: true);

        Assert.Equal(HttpStatusCode.Conflict, porTelefono.Estado);
        Assert.Equal("ter.tercero.posible_duplicado", porTelefono.Codigo);
        Assert.Equal("telefono", porTelefono.Cuerpo.GetProperty("coincidencias")[0].GetProperty("criterios")[0].GetString());
        Assert.Equal("nombre", porNombre.Cuerpo.GetProperty("coincidencias")[0].GetProperty("criterios")[0].GetString());
        Assert.Equal("ter.tercero.posible_duplicado", unaLetra.Codigo);
        Assert.Equal(HttpStatusCode.Created, dos.Estado);
        Assert.Equal(HttpStatusCode.Created, distinto.Estado);
        Assert.Equal(HttpStatusCode.Created, confirmado.Estado);
    }

    [Fact(Timeout = 120_000)]
    public async Task BR_TER_005_el_publico_en_general_existe_por_empresa_y_no_se_edita_bloquea_inactiva_ni_toma_otro_rol()
    {
        using var e = await EscenarioAsync();
        var admin = await e.UsuarioAsync("admin");
        var lista = await e.ObtenerAsync("/api/v1/ter/terceros", admin);
        var publico = lista.Cuerpo.GetProperty("datos").EnumerateArray().Single(t => t.GetProperty("esPublicoGeneral").GetBoolean());
        var id = publico.GetProperty("id").GetString()!;
        var version = publico.GetProperty("version").GetInt32();

        var bloquear = await e.PublicarAsync($"/api/v1/ter/terceros/{id}/bloquear", admin, new { bloqueadoVentas = true, bloqueadoCompras = false, motivo = "x", version });
        var inactivar = await e.PublicarAsync($"/api/v1/ter/terceros/{id}/inactivar", admin, new { motivo = "x", version });
        var rol = await e.PublicarAsync($"/api/v1/ter/terceros/{id}/roles", admin, new { rol = "proveedor", version });
        var edita = await e.ReemplazarAsync($"/api/v1/ter/terceros/{id}", admin, new { identificadorFiscal = "XAXX010101000", version });
        var otraLista = await e.ObtenerAsync("/api/v1/ter/terceros", admin);

        Assert.Equal("ter.tercero.publico_general_no_bloqueable", bloquear.Codigo);
        Assert.Equal("ter.tercero.publico_general_protegido", inactivar.Codigo);
        Assert.Equal("ter.tercero.rol_no_valido", rol.Codigo);
        Assert.Equal("ter.tercero.publico_general_no_editable", edita.Codigo);
        Assert.Equal(1, otraLista.Cuerpo.GetProperty("datos").EnumerateArray().Count(t => t.GetProperty("esPublicoGeneral").GetBoolean()));
        await using var alcance = e.Servicios.CreateAsyncScope();
        var terceros = alcance.ServiceProvider.GetRequiredService<ITerceros>();
        Assert.Equal(Guid.Parse(id), (await terceros.PublicoEnGeneralAsync(EscenarioDeSesion.EmpresaId, default)).Id);
    }

    [Fact(Timeout = 120_000)]
    public async Task SPEC_TER_001_8_bloquear_e_inactivar_piden_motivo_permiso_propio_y_dejan_bitacora_y_evento()
    {
        using var e = await EscenarioAsync();
        var admin = await e.UsuarioAsync("admin");
        var editor = await e.UsuarioAsync("editor", PermisosDeTerceros.TerceroEditar, PermisosDeTerceros.TerceroConsultar);
        var id = await e.TerceroOkAsync(admin, "Cliente a bloquear");

        var sinMotivo = await e.PublicarAsync($"/api/v1/ter/terceros/{id}/bloquear", admin, new { bloqueadoVentas = true, bloqueadoCompras = false, version = 1 });
        var sinPermiso = await e.PublicarAsync($"/api/v1/ter/terceros/{id}/bloquear", editor, new { bloqueadoVentas = true, bloqueadoCompras = false, motivo = "Adeudo", version = 1 });
        var bloqueado = await e.PublicarAsync($"/api/v1/ter/terceros/{id}/bloquear", admin, new { bloqueadoVentas = true, bloqueadoCompras = false, motivo = "Adeudo vencido", version = 1 });
        var desbloqueado = await e.PublicarAsync($"/api/v1/ter/terceros/{id}/bloquear", admin, new { bloqueadoVentas = false, bloqueadoCompras = false, motivo = "Pagó", version = 2 });
        var inactivo = await e.PublicarAsync($"/api/v1/ter/terceros/{id}/inactivar", admin, new { motivo = "Cerró", version = 3 });
        var otraVez = await e.PublicarAsync($"/api/v1/ter/terceros/{id}/inactivar", admin, new { motivo = "Cerró", version = 4 });
        var reactivado = await e.PublicarAsync($"/api/v1/ter/terceros/{id}/reactivar", admin, new { version = 4 });
        await using var alcance = e.Servicios.CreateAsyncScope();
        var resumen = await alcance.ServiceProvider.GetRequiredService<ITerceros>().ObtenerAsync(EscenarioDeSesion.EmpresaId, Guid.Parse(id), default);

        Assert.Equal("ter.tercero.motivo_requerido", sinMotivo.Codigo);
        Assert.Equal(HttpStatusCode.Forbidden, sinPermiso.Estado);
        Assert.True(bloqueado.Cuerpo.GetProperty("bloqueadoVentas").GetBoolean());
        Assert.False(desbloqueado.Cuerpo.GetProperty("bloqueadoVentas").GetBoolean());
        Assert.Equal("inactivo", inactivo.Propiedad("estado"));
        Assert.Equal("ter.tercero.transicion_invalida", otraVez.Codigo);
        Assert.Equal("activo", reactivado.Propiedad("estado"));
        Assert.Equal("activo", resumen!.Estado);
        Assert.Equal(1, await e.ContarAsync("core_bitacora", "entidad = 'ter_tercero' AND accion = 'bloqueo' AND valores_nuevos LIKE '%Adeudo vencido%'"));
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'ter.tercero.creado'"));
        Assert.Equal(4, await e.ContarAsync("syn_bandeja_salida", "tipo = 'ter.tercero.actualizado'"));
    }

    [Fact(Timeout = 120_000)]
    public async Task DEC_116_16_al_marcar_un_contacto_principal_el_anterior_deja_de_serlo_y_el_borrado_es_logico()
    {
        using var e = await EscenarioAsync();
        var admin = await e.UsuarioAsync("admin");
        var id = await e.TerceroOkAsync(admin, "Cliente con contactos");
        var ruta = $"/api/v1/ter/terceros/{id}/contactos";

        var uno = await e.PublicarAsync(ruta, admin, new { nombre = "Ana", telefono = "111", esPrincipal = true, consentimientoComunicaciones = true });
        var dos = await e.PublicarAsync(ruta, admin, new { nombre = "Beto", correo = "beto@ejemplo.invalid", esPrincipal = true });
        var sinMedio = await e.PublicarAsync(ruta, admin, new { nombre = "Sin medio" });
        var lista = await e.ObtenerAsync(ruta, admin);
        var borrar = await e.EliminarAsync($"{ruta}/{dos.Propiedad("id")}?version=1", admin);
        var soloActivos = await e.ObtenerAsync(ruta + "?activo=true", admin);

        Assert.Equal(HttpStatusCode.Created, uno.Estado);
        Assert.NotNull(uno.Cuerpo.GetProperty("consentimientoEn").GetString());
        Assert.Equal(HttpStatusCode.Created, dos.Estado);
        Assert.Equal("ter.contacto.sin_medio", sinMedio.Codigo);
        Assert.Equal(1, lista.Cuerpo.GetProperty("datos").EnumerateArray().Count(c => c.GetProperty("esPrincipal").GetBoolean()));
        Assert.Equal(2, lista.Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(HttpStatusCode.NoContent, borrar.Estado);
        Assert.Equal(1, soloActivos.Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(2, await e.ContarAsync("ter_contacto"));
        Assert.DoesNotContain("beto@ejemplo.invalid", await e.VolcarAsync("core_bitacora"), StringComparison.Ordinal);
        var direccion = await e.PublicarAsync($"/api/v1/ter/terceros/{id}/direcciones", admin, new { tipo = "entrega", calle = "Calle 1" });
        var tipoMalo = await e.PublicarAsync($"/api/v1/ter/terceros/{id}/direcciones", admin, new { tipo = "casa" });
        Assert.Equal(HttpStatusCode.Created, direccion.Estado);
        Assert.Equal("ter.direccion.tipo_no_valido", tipoMalo.Codigo);
        Assert.Equal(HttpStatusCode.NoContent, (await e.EliminarAsync($"/api/v1/ter/terceros/{id}/direcciones/{direccion.Propiedad("id")}?version=1", admin)).Estado);
    }

    [Fact(Timeout = 120_000)]
    public async Task FR_TER_006_las_condiciones_validan_vigencia_rangos_y_roles_y_exigen_su_permiso_y_motivo()
    {
        using var e = await EscenarioAsync();
        var admin = await e.UsuarioAsync("admin");
        var editor = await e.UsuarioAsync("editor", PermisosDeTerceros.TerceroEditar, PermisosDeTerceros.TerceroConsultar);
        var id = await e.TerceroOkAsync(admin, "Flotilla Norte", roles: ["cliente"]);
        var ruta = $"/api/v1/ter/terceros/{id}/condiciones";

        var vacias = await e.ObtenerAsync(ruta, admin);
        Task<RespuestaHttp> Poner(object cliente, string? motivo = "Acuerdo comercial") => e.ReemplazarAsync(ruta, admin, new { cliente, motivo });
        var porcentaje = await Poner(new { descuentoPorcentaje = 120m, version = 0 });
        var tope = await Poner(new { descuentoPorcentaje = 10m, descuentoTope = 0m, version = 0 });
        var vigencia = await Poner(new { descuentoPorcentaje = 10m, descuentoDesde = "2026-12-10T00:00:00Z", descuentoHasta = "2026-12-01T00:00:00Z", version = 0 });
        var sinPorcentaje = await Poner(new { descuentoDesde = "2026-12-10T00:00:00Z", version = 0 });
        var lista = await Poner(new { listaPrecioId = Guid.NewGuid(), version = 0 });
        var vendedor = await Poner(new { vendedorId = Guid.NewGuid(), version = 0 });
        var proveedor = await e.ReemplazarAsync(ruta, admin, new { proveedor = new { condicionesPago = "30 días", version = 0 }, motivo = "x" });
        var sinMotivo = await Poner(new { descuentoPorcentaje = 5m, version = 0 }, null);
        var bien = await Poner(new { descuentoPorcentaje = 5m, descuentoTope = 15m, version = 0 });
        var vieja = await Poner(new { descuentoPorcentaje = 6m, version = 0 });

        Assert.Equal(0, vacias.Cuerpo.GetProperty("cliente").GetProperty("version").GetInt32());
        Assert.Equal(JsonValueKindNulo, vacias.Cuerpo.GetProperty("proveedor").ValueKind);
        Assert.Equal("ter.condicion.porcentaje_fuera_de_rango", porcentaje.Codigo);
        Assert.Equal("ter.condicion.tope_fuera_de_rango", tope.Codigo);
        Assert.Equal("ter.condicion.vigencia_incoherente", vigencia.Codigo);
        Assert.Equal("ter.condicion.vigencia_incoherente", sinPorcentaje.Codigo);
        Assert.Equal("ter.condicion.lista_no_existe", lista.Codigo);
        Assert.Equal("ter.condicion.vendedor_no_valido", vendedor.Codigo);
        Assert.Equal("ter.condicion.rol_no_asignado", proveedor.Codigo);
        Assert.Equal("ter.tercero.motivo_requerido", sinMotivo.Codigo);
        Assert.Equal(HttpStatusCode.OK, bien.Estado);
        Assert.Equal(15m, bien.Cuerpo.GetProperty("cliente").GetProperty("descuentoTope").GetDecimal());
        Assert.Equal("core.version_obsoleta", vieja.Codigo);
        Assert.Equal(HttpStatusCode.Forbidden, (await e.ObtenerAsync(ruta, editor)).Estado);
        Assert.Equal(HttpStatusCode.Forbidden, (await e.ReemplazarAsync(ruta, editor, new { cliente = new { descuentoPorcentaje = 1m, version = 1 }, motivo = "x" })).Estado);
        Assert.False((await e.ObtenerAsync($"/api/v1/ter/terceros/{id}", editor)).Cuerpo.TryGetProperty("condiciones", out _));
        await using var alcance = e.Servicios.CreateAsyncScope();
        var contrato = await alcance.ServiceProvider.GetRequiredService<ITerceros>().CondicionesDeClienteAsync(EscenarioDeSesion.EmpresaId, Guid.Parse(id), default);
        Assert.Equal(5m, contrato!.DescuentoPorcentaje);
        Assert.Equal(15m, contrato.DescuentoTope);
    }

    private const System.Text.Json.JsonValueKind JsonValueKindNulo = System.Text.Json.JsonValueKind.Null;

    [Fact(Timeout = 120_000)]
    public async Task SPEC_TER_001_6_3_la_vista_unica_compone_secciones_omite_las_sin_permiso_y_tolera_un_modulo_que_falla()
    {
        using var e = await EscenarioAsync(s =>
        {
            s.AddSingleton<ISeccionHistorialTercero>(new SeccionDePrueba("ven", PermisosDeTerceros.TerceroConsultar));
            s.AddSingleton<ISeccionHistorialTercero>(new SeccionDePrueba("fin", PermisosDeTerceros.TerceroBloquear));
            s.AddSingleton<ISeccionHistorialTercero>(new SeccionDePrueba("crm", PermisosDeTerceros.TerceroConsultar, falla: true));
        });
        var admin = await e.UsuarioAsync("admin");
        var lector = await e.UsuarioAsync("lector", PermisosDeTerceros.TerceroConsultar);
        var id = await e.TerceroOkAsync(admin, "Cliente con historia");

        var completa = await e.ObtenerAsync($"/api/v1/ter/terceros/{id}/historial", admin);
        var parcial = await e.ObtenerAsync($"/api/v1/ter/terceros/{id}/historial", lector);
        var unModulo = await e.ObtenerAsync($"/api/v1/ter/terceros/{id}/historial?modulo=ven", admin);
        var noExiste = await e.ObtenerAsync($"/api/v1/ter/terceros/{Guid.NewGuid()}/historial", admin);

        var secciones = completa.Cuerpo.GetProperty("secciones").EnumerateArray().ToList();
        Assert.Equal(["crm", "fin", "ven"], secciones.Select(s => s.GetProperty("modulo").GetString()).Order());
        Assert.Equal("no-disponible", secciones.Single(s => s.GetProperty("modulo").GetString() == "crm").GetProperty("error").GetString());
        Assert.Equal(1, secciones.Single(s => s.GetProperty("modulo").GetString() == "ven").GetProperty("total").GetInt32());
        Assert.DoesNotContain("\"fin\"", parcial.Texto, StringComparison.Ordinal);
        Assert.Single(unModulo.Cuerpo.GetProperty("secciones").EnumerateArray());
        Assert.Equal(HttpStatusCode.NotFound, noExiste.Estado);
        using var sin = await EscenarioAsync();
        var admin2 = await sin.UsuarioAsync("admin");
        var id2 = await sin.TerceroOkAsync(admin2, "Sin módulos");
        Assert.Equal(0, (await sin.ObtenerAsync($"/api/v1/ter/terceros/{id2}/historial", admin2)).Cuerpo.GetProperty("secciones").GetArrayLength());
    }

    [Fact(Timeout = 120_000)]
    public async Task BR_CORE_001_un_tercero_de_otra_empresa_responde_404_y_no_hay_DELETE()
    {
        using var e = await EscenarioAsync();
        var admin = await e.UsuarioAsync("admin");
        var propio = await e.TerceroOkAsync(admin, "Mío");
        var ajeno = Guid.NewGuid();
        await e.EjecutarAsync(
            "INSERT INTO ter_tercero (id, empresa_id, tipo_persona, nombre, estado, nombre_busqueda, creado_en) "
            + $"VALUES (UUID_TO_BIN('{ajeno}'), UUID_TO_BIN('{EscenarioDeSesion.OtraEmpresaId}'), 'moral', 'Ajeno', 'activo', 'ajeno', UTC_TIMESTAMP(3))");

        Assert.Equal(HttpStatusCode.NotFound, (await e.ObtenerAsync($"/api/v1/ter/terceros/{ajeno}", admin)).Estado);
        Assert.Equal(HttpStatusCode.NotFound, (await e.PublicarAsync($"/api/v1/ter/terceros/{ajeno}/roles", admin, new { rol = "cliente", version = 1 })).Estado);
        Assert.Equal(HttpStatusCode.NotFound, (await e.ObtenerAsync($"/api/v1/ter/terceros/{ajeno}/condiciones", admin)).Estado);
        Assert.Equal(HttpStatusCode.NotFound, (await e.ObtenerAsync($"/api/v1/ter/terceros/{ajeno}/contactos", admin)).Estado);
        Assert.Equal(0, (await e.ObtenerAsync("/api/v1/ter/terceros?q=ajeno", admin)).Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(HttpStatusCode.MethodNotAllowed, (await e.EliminarAsync($"/api/v1/ter/terceros/{propio}", admin)).Estado);
        Assert.Equal(HttpStatusCode.Forbidden, (await e.ObtenerAsync("/api/v1/ter/terceros", await e.UsuarioAsync("nada", PermisosDeTerceros.UnidadAdministrar))).Estado);
    }

    [Fact(Timeout = 120_000)]
    public async Task FR_TER_002_la_busqueda_ignora_acentos_y_mayusculas_y_busca_por_telefono()
    {
        using var e = await EscenarioAsync();
        var admin = await e.UsuarioAsync("admin");
        _ = await e.PublicarAsync("/api/v1/ter/terceros", admin, new { nombre = "Ramón Ñandú", telefono = "9515550001", nombreComercial = "Muelles Ñandú" });

        Assert.Equal(1, (await e.ObtenerAsync("/api/v1/ter/terceros?q=RAMON%20NANDU", admin)).Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(1, (await e.ObtenerAsync("/api/v1/ter/terceros?q=muelles", admin)).Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(1, (await e.ObtenerAsync("/api/v1/ter/terceros?q=5550001", admin)).Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(0, (await e.ObtenerAsync("/api/v1/ter/terceros?q=inexistente", admin)).Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(2, (await e.ObtenerAsync("/api/v1/ter/terceros?rol=cliente", admin)).Cuerpo.GetProperty("total").GetInt32());
    }

    [Fact(Timeout = 120_000)]
    public async Task DEC_115_3_el_modulo_TER_requiere_CAT_y_no_se_habilita_sin_el()
    {
        using var e = await EscenarioAsync();

        Assert.Equal("core,cat", await e.ConsultarEscalarAsync<string>("SELECT requiere FROM core_modulo WHERE codigo = 'ter'"));
    }
}
