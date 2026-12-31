using System.Net;
using Plataforma.Caja.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Caja;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Transversales;

/// <summary>
/// Roles semilla de origen (IT-053; permisos.md §2 y §3; DEC-053, DEC-099, DEC-148, DEC-149, DEC-153): una instalación nueva trae a los ocho roles de la
/// primera entrega con lo que la matriz les da; el original no se edita; arrancar de nuevo no toca un rol que el administrador creó con el mismo nombre.
/// Datos ficticios; los literales son propios (L4).
/// </summary>
public sealed class RolesDeOrigenPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static readonly string[] Roles =
        ["Administrativo", "Administrador de empresa", "Almacenista", "Asesor de servicio", "Cajero", "Comprador", "Dirección (consulta)", "Gerente de sucursal", "Jefe de taller", "Mecánico", "Supervisor", "Vendedor"];

    private Task<EscenarioDeSesion> EscenarioAsync() => EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, EscenarioCaja.Ajustes);

    /// <summary>Crea un usuario y le asigna un rol semilla por su nombre, con alcance de la sucursal (como lo hace el administrador).</summary>
    private static async Task<string> ConRolDeOrigenAsync(EscenarioDeSesion e, string usuario, string rol)
    {
        // Un rol de origen no se asigna: se copia a la empresa (DEC-080; la copia por la API la prueba InstalacionDesdeCero) y se asigna la copia, con alcance de la sucursal.
        var copia = Guid.CreateVersion7();
        await e.EjecutarAsync(
            $"INSERT INTO core_rol (id, empresa_id, nombre, es_semilla, creado_en) SELECT UUID_TO_BIN('{copia}'), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), '{rol} de {usuario}', 0, UTC_TIMESTAMP(3) FROM core_rol WHERE es_semilla = 1 AND nombre = '{rol}'");
        await e.EjecutarAsync(
            $"INSERT INTO core_rol_permiso (id, rol_id, permiso_id, limite, creado_en) SELECT UUID_TO_BIN(UUID()), UUID_TO_BIN('{copia}'), rp.permiso_id, rp.limite, UTC_TIMESTAMP(3) FROM core_rol_permiso rp JOIN core_rol r ON r.id = rp.rol_id WHERE r.es_semilla = 1 AND r.nombre = '{rol}'");
        var alta = await e.CrearUsuarioAsync(usuario);
        await e.EjecutarAsync(
            "INSERT INTO core_asignacion_rol (id, usuario_id, rol_id, tipo_alcance, alcance_id, creado_en) VALUES "
            + $"(UUID_TO_BIN(UUID()), UUID_TO_BIN('{alta.Id}'), UUID_TO_BIN('{copia}'), 'sucursal', UUID_TO_BIN('{EscenarioDeSesion.SucursalId}'), UTC_TIMESTAMP(3))");
        await e.LiberarDelCambioDeContrasenaAsync(alta.Id);
        return await e.TokenDeAsync(usuario);
    }

    private static async Task<string> LimiteAsync(EscenarioDeSesion e, string rol, string permiso) =>
        await e.ConsultarEscalarAsync<string>(
            "SELECT COALESCE(CAST(rp.limite AS CHAR), 'sin-limite') FROM core_rol_permiso rp JOIN core_rol r ON r.id = rp.rol_id JOIN core_permiso p ON p.id = rp.permiso_id "
            + $"WHERE r.es_semilla = 1 AND r.nombre = '{rol}' AND p.codigo = '{permiso}'");

    [Fact(Timeout = 240_000)]
    public async Task AC_IT053_1_una_instalacion_nueva_trae_los_roles_de_origen_sin_empresa_y_uno_solo_de_cada_uno()
    {
        using var e = await EscenarioAsync();

        Assert.Equal(Roles.Length, await e.ContarAsync("core_rol", "es_semilla = 1 AND empresa_id IS NULL"));
        foreach (var rol in Roles)
        {
            Assert.Equal(1, await e.ContarAsync("core_rol", $"es_semilla = 1 AND nombre = '{rol}'"));
        }
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_IT388_6_los_roles_de_taller_traen_exactamente_lo_que_dice_la_matriz_y_los_limites_sin_cifra_nacen_en_cero()
    {
        using var e = await EscenarioAsync();
        // Literales de permisos.md §3.3 y §3.4 (columnas AS, JT y ME); «=0» es «L» sin cifra (DEC-159). Escritos a mano (L4).
        var esperado = new Dictionary<string, string[]>
        {
            ["Asesor de servicio"] =
            [
                "cat.producto.alta_urgente", "cat.producto.consultar", "crm.actividad.registrar", "crm.oportunidad.administrar", "fis.comprobante.consultar", "fis.factura.emitir", "inv.existencia.consultar", "rep.taller.consultar", "tal.cita.administrar", "tal.garantia.registrar",
                "tal.importe.consultar", "tal.orden.abrir", "tal.orden.cancelar=0", "tal.orden.cerrar", "tal.orden.consultar", "tal.orden.consultar_todas", "tal.orden.entregar", "tal.presupuesto.elaborar",
                "tal.presupuesto.registrar_autorizacion", "tal.refaccion.solicitar", "ter.tercero.consultar", "ter.tercero.crear", "ter.tercero.editar_contacto", "ter.unidad.administrar",
                "ven.cotizacion.crear", "ven.descuento.manual=0",
            ],
            ["Jefe de taller"] =
            [
                "cat.producto.alta_urgente", "cat.producto.consultar", "crm.actividad.consultar_todas", "crm.actividad.registrar", "inv.existencia.consultar", "rep.crm.consultar", "rep.taller.consultar", "tal.actividad.registrar", "tal.asignacion.administrar", "tal.calidad.liberar",
                "tal.cita.administrar", "tal.diagnostico.registrar", "tal.garantia.registrar", "tal.importe.consultar", "tal.mano_obra.precio_bajo_minimo.autorizar=0", "tal.orden.abrir",
                "tal.orden.cancelacion.autorizar", "tal.orden.cancelar", "tal.orden.cerrar", "tal.orden.consultar", "tal.orden.consultar_todas", "tal.orden.entregar", "tal.presupuesto.elaborar",
                "tal.presupuesto.registrar_autorizacion", "tal.refaccion.devolver", "tal.refaccion.solicitar", "ter.tercero.consultar", "ter.unidad.administrar",
            ],
            ["Mecánico"] = ["cat.producto.alta_urgente", "cat.producto.consultar", "inv.existencia.consultar", "tal.actividad.registrar", "tal.diagnostico.registrar", "tal.orden.consultar", "tal.refaccion.solicitar"],
        };

        foreach (var (rol, permisos) in esperado)
        {
            Assert.Equal(1, await e.ContarAsync("core_rol", $"es_semilla = 1 AND empresa_id IS NULL AND nombre = '{rol}'"));
            var reales = new List<string>();
            foreach (var codigo in permisos.Select(p => p.Split('=')[0]))
            {
                var limite = await LimiteAsync(e, rol, codigo);
                Assert.True(limite is not null, $"{rol} debe traer {codigo}.");
                reales.Add(codigo + (limite is "0.0000" ? "=0" : string.Empty));
            }

            Assert.Equal(permisos.Order(StringComparer.Ordinal), reales.Order(StringComparer.Ordinal));
            // Y nada más: la cuenta de permisos del rol es la de la lista.
            Assert.Equal(permisos.Length, await e.ContarAsync(
                "core_rol_permiso rp JOIN core_rol r ON r.id = rp.rol_id", $"r.es_semilla = 1 AND r.nombre = '{rol}'"));
        }

        // El mecánico no ve todas las órdenes ni importes (mutación: dárselo).
        Assert.Equal(0, await e.ContarAsync(
            "core_rol_permiso rp JOIN core_rol r ON r.id = rp.rol_id JOIN core_permiso p ON p.id = rp.permiso_id",
            "r.es_semilla = 1 AND r.nombre = 'Mecánico' AND p.codigo IN ('tal.orden.consultar_todas', 'tal.importe.consultar')"));
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_IT053_2_el_supervisor_de_origen_corta_el_turno_de_otro_y_ve_lo_que_autoriza_el_cajero_de_origen_no()
    {
        using var e = await EscenarioAsync();
        var admin = await e.ConPermisosAsync("admin", EscenarioCaja.PermisosDeAdministrador);
        await e.FormasAsync(admin);
        var caja = await e.CajaAsync(admin);
        var cajero = await ConRolDeOrigenAsync(e, "cajero-a", "Cajero");
        var otro = await ConRolDeOrigenAsync(e, "cajero-b", "Cajero");
        var supervisor = await ConRolDeOrigenAsync(e, "supervisor-a", "Supervisor");

        var turno = await e.TurnoAsync(cajero, caja, 100m);
        var corte = (object)new { corteId = Guid.CreateVersion7(), declarado = new[] { new { formaPagoId = "efectivo", importe = 100m } }, version = 1, motivo = "Se fue sin cortar" };

        // El cajero de origen no ve ni corta el turno de otro; no ve lo esperado; no tiene el permiso de autorizar la diferencia.
        Assert.Equal(HttpStatusCode.NotFound, (await e.ObtenerAsync($"/api/v1/pos/turnos/{turno}", otro)).Estado);
        Assert.Equal(HttpStatusCode.NotFound, (await e.PublicarAsync($"/api/v1/pos/turnos/{turno}/corte", otro, corte)).Estado);
        var permisosDelCajero = (await e.ObtenerAsync("/api/v1/core/sesiones/permisos", otro)).Texto;
        Assert.DoesNotContain(PermisosDeCaja.CorteAutorizarDiferencia, permisosDelCajero, StringComparison.Ordinal);

        // El supervisor de origen ve el turno ajeno, tiene el permiso de autorizar y corta el turno de otro con motivo.
        Assert.Equal(HttpStatusCode.OK, (await e.ObtenerAsync($"/api/v1/pos/turnos/{turno}", supervisor)).Estado);
        Assert.Contains(PermisosDeCaja.CorteAutorizarDiferencia, (await e.ObtenerAsync("/api/v1/core/sesiones/permisos", supervisor)).Texto, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.Created, (await e.PublicarAsync($"/api/v1/pos/turnos/{turno}/corte", supervisor, corte)).Estado);
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_IT053_3_los_limites_de_origen_son_cero_donde_la_matriz_da_L_y_sin_tope_donde_da_A_y_nadie_de_mostrador_trae_costos()
    {
        using var e = await EscenarioAsync();

        Assert.Equal("0.0000", await LimiteAsync(e, "Cajero", "ven.descuento.manual"));
        Assert.Equal("0.0000", await LimiteAsync(e, "Supervisor", "ven.descuento.autorizar"));
        Assert.Equal("0.0000", await LimiteAsync(e, "Supervisor", "inv.ajuste.autorizar"));
        Assert.Equal("sin-limite", await LimiteAsync(e, "Gerente de sucursal", "ven.descuento.autorizar"));
        Assert.Equal("sin-limite", await LimiteAsync(e, "Gerente de sucursal", "ven.margen.autorizar"));
        foreach (var rol in new[] { "Vendedor", "Cajero", "Almacenista" })
        {
            Assert.Equal(0, await e.ContarAsync(
                "core_rol_permiso rp JOIN core_rol r ON r.id = rp.rol_id JOIN core_permiso p ON p.id = rp.permiso_id",
                $"r.es_semilla = 1 AND r.nombre = '{rol}' AND p.codigo = 'cat.costo.consultar'"));
        }
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_IT053_4_los_permisos_de_administracion_los_trae_solo_el_administrador()
    {
        using var e = await EscenarioAsync();

        // SPEC-SYN-005: syn.emergencia.activar va a Gerente de sucursal y syn.emergencia.operar a Cajero.
        Assert.Equal(0, await e.ContarAsync(
            "core_rol_permiso rp JOIN core_rol r ON r.id = rp.rol_id JOIN core_permiso p ON p.id = rp.permiso_id",
            "r.es_semilla = 1 AND r.nombre <> 'Administrador de empresa' AND (p.codigo LIKE 'core.%' OR p.codigo LIKE 'syn.%')"
            + " AND NOT ((r.nombre = 'Gerente de sucursal' AND p.codigo = 'syn.emergencia.activar')"
            + " OR (r.nombre = 'Cajero' AND p.codigo = 'syn.emergencia.operar')"
            + " OR (r.nombre = 'Gerente de sucursal' AND p.codigo = 'syn.version.confirmar')" // IT-704, DEC-286
            + " OR (r.nombre IN ('Gerente de sucursal', 'Supervisor') AND p.codigo = 'syn.salto_folios.solicitar')"
            + " OR (r.nombre = 'Gerente de sucursal' AND p.codigo = 'syn.salto_folios.firmar'))")); // IT-1324, DEC-346
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_IT053_6_arrancar_de_nuevo_no_duplica_ni_toca_un_rol_de_la_empresa_que_se_llama_igual_ni_devuelve_lo_quitado()
    {
        using var e = await EscenarioAsync();
        // Un rol de la empresa llamado «Cajero» que el administrador dejó con un solo permiso.
        await e.EjecutarAsync(
            "INSERT INTO core_rol (id, empresa_id, nombre, es_semilla, creado_en) VALUES "
            + $"(UUID_TO_BIN('00000000-0000-7000-8000-0000000a0001'), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), 'Cajero', 0, UTC_TIMESTAMP(3))");
        await e.EjecutarAsync(
            "INSERT INTO core_rol_permiso (id, rol_id, permiso_id, limite, creado_en) VALUES "
            + "(UUID_TO_BIN('00000000-0000-7000-8000-0000000a0002'), UUID_TO_BIN('00000000-0000-7000-8000-0000000a0001'), (SELECT id FROM core_permiso WHERE codigo = 'pos.turno.abrir'), NULL, UTC_TIMESTAMP(3))");
        var antes = await e.VolcarAsync("core_rol") + await e.VolcarAsync("core_rol_permiso");

        for (var i = 0; i < 2; i++)
        {
            using var fabrica = new FabricaAnfitrion().ConConfiguracion(new Dictionary<string, string?>
            {
                ["Plataforma:BaseDatos:CadenaConexion"] = e.Cadena,
                ["Plataforma:Migraciones:Ruta"] = RutaDeMigracionesDelProducto,
                ["Plataforma:Migraciones:EjecutarAlArrancar"] = "true",
            });
            using var cliente = fabrica.CreateClient();
            _ = await cliente.GetAsync("/api/v1/core/salud");
        }

        Assert.Equal(antes, await e.VolcarAsync("core_rol") + await e.VolcarAsync("core_rol_permiso"));
        Assert.Equal(1, await e.ContarAsync("core_rol_permiso", "rol_id = UUID_TO_BIN('00000000-0000-7000-8000-0000000a0001')"));
        Assert.Equal(Roles.Length + 1, await e.ContarAsync("core_rol"));
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_IT053_7_un_rol_de_origen_no_se_edita_se_copia()
    {
        using var e = await EscenarioAsync();
        var (_, _, token) = await e.AdministradorConSesionAsync();
        var cajero = await e.ConsultarEscalarAsync<string>("SELECT BIN_TO_UUID(id) FROM core_rol WHERE es_semilla = 1 AND nombre = 'Cajero'");

        var editar = await e.ReemplazarAsync($"/api/v1/core/roles/{cajero}", token, new { version = 1, nombre = "Cajero", permisos = Array.Empty<object>() });

        Assert.Equal(HttpStatusCode.Conflict, editar.Estado);
        Assert.Equal("core.rol.semilla_no_editable", editar.Codigo);
    }
}
