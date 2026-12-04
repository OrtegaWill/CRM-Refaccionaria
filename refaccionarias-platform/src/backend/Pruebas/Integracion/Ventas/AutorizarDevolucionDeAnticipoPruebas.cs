using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Inventarios;
using Plataforma.Ventas.Contratos;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Ventas;

/// <summary>
/// IT-171 (DEC-204, D-04): los roles de origen «Gerente de sucursal» y «Supervisor» autorizan la devolución de un anticipo pedida por otra persona (BR-CORE-011; SPEC-VEN-003 §5.1 y §9).
/// Cada usuario lleva una copia del rol de origen con alcance de la sucursal. Datos ficticios; rutas y códigos con literales propios (L4).
/// </summary>
public sealed class AutorizarDevolucionDeAnticipoPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private sealed record Mundo(MundoDeCorrecciones M, string Motivo, string Cliente);

    private async Task<Mundo> CrearAsync()
    {
        var m = await EscenarioCorrecciones.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        await m.E.SerieAsync(m.T.Admin, "ven.anticipo");
        var motivo = EscenarioVentas.NuevoId();
        await m.E.EjecutarAsync(
            $"INSERT INTO core_motivo (id, empresa_id, clave, descripcion, tipo, activo, creado_en) VALUES (UUID_TO_BIN('{motivo}'), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), 'DESISTE', 'Desiste', 'devolucionAnticipo', 1, UTC_TIMESTAMP(3))");
        var cliente = await m.E.ClienteAsync(m.T, "Cliente que desiste");
        return new Mundo(m, motivo, cliente);
    }

    private static async Task<string> ConRolDeOrigenAsync(EscenarioDeSesion e, string usuario, string rol)
    {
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

    private static async Task<string> AnticipoAsync(Mundo w, string solicitante, decimal importe)
    {
        var id = EscenarioVentas.NuevoId();
        var r = await w.M.E.EnProcesoAsync(
            solicitante, s => s.GetRequiredService<IAnticipos>().RecibirAsync(new RecibirAnticipoComando(Guid.Parse(id), Guid.Parse(w.Cliente), null, null, "Prueba", importe, null), CancellationToken.None));
        Assert.True(r.EsCorrecto, r.Error?.Codigo);
        return id;
    }

    private static async Task<RespuestaHttp> DevolverAsync(Mundo w, string solicitante, string anticipo, string devolucion, decimal importe, string? autorizacion = null)
    {
        var version = (await w.M.E.ObtenerAsync($"/api/v1/ven/anticipos/{anticipo}", solicitante)).Cuerpo.GetProperty("version").GetInt32();
        return await w.M.E.ConClaveAsync(
            HttpMethod.Post, $"/api/v1/ven/anticipos/{anticipo}/devolver", solicitante,
            new { devolucionId = devolucion, importe, motivoId = w.Motivo, observaciones = "Desiste", autorizacionId = autorizacion, version }, null);
    }

    private static Task<RespuestaHttp> AprobarAsync(Mundo w, string solicitud, string quien) =>
        w.M.E.PublicarAsync($"/api/v1/core/autorizaciones/{solicitud}/aprobar", quien, new { motivo = "Autorizado en la prueba" });

    [Theory(Timeout = 300_000)]
    [InlineData("Gerente de sucursal", "Supervisor")]
    [InlineData("Supervisor", "Gerente de sucursal")]
    public async Task BR_CORE_011_SPEC_VEN_003_D04_gerente_y_supervisor_autorizan_la_devolucion_que_pidio_otra_persona_y_nunca_la_propia(string rolQuePide, string rolQueAutoriza)
    {
        var w = await CrearAsync();
        using var marco = w.M.E;
        var pide = await ConRolDeOrigenAsync(w.M.E, "pide-it171", rolQuePide);
        var autoriza = await ConRolDeOrigenAsync(w.M.E, "autoriza-it171", rolQueAutoriza);
        var anticipo = await AnticipoAsync(w, pide, 417.63m);
        var devolucion = EscenarioVentas.NuevoId();

        var pedida = await DevolverAsync(w, pide, anticipo, devolucion, 417.63m);
        Assert.True(pedida.Estado == HttpStatusCode.PreconditionRequired, pedida.Texto);
        var solicitud = pedida.Propiedad("solicitudId")!;

        var propia = await AprobarAsync(w, solicitud, pide);
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "core.autorizacion.autoautorizacion_no_permitida"), (propia.Estado, propia.Codigo));
        Assert.Equal(0, await w.M.E.ContarAsync("ven_anticipo_aplicacion"));

        var ajena = await AprobarAsync(w, solicitud, autoriza);
        Assert.True(ajena.Estado == HttpStatusCode.OK, ajena.Texto);
        var devuelta = await DevolverAsync(w, pide, anticipo, devolucion, 417.63m, solicitud);
        Assert.True(devuelta.Estado == HttpStatusCode.OK, devuelta.Texto);
        Assert.Equal(417.63m, devuelta.Cuerpo.GetProperty("saldoFavorGenerado").GetDecimal());
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_CORE_004_SPEC_VEN_003_D04_el_cajero_pide_la_devolucion_y_ningun_cajero_la_autoriza_403()
    {
        var w = await CrearAsync();
        using var marco = w.M.E;
        var cajero = await ConRolDeOrigenAsync(w.M.E, "cajero-a-it171", "Cajero");
        var otroCajero = await ConRolDeOrigenAsync(w.M.E, "cajero-b-it171", "Cajero");
        var anticipo = await AnticipoAsync(w, cajero, 52.19m);

        var pedida = await DevolverAsync(w, cajero, anticipo, EscenarioVentas.NuevoId(), 52.19m);
        Assert.True(pedida.Estado == HttpStatusCode.PreconditionRequired, pedida.Texto);

        var negada = await AprobarAsync(w, pedida.Propiedad("solicitudId")!, otroCajero);
        Assert.Equal(HttpStatusCode.Forbidden, negada.Estado);
        Assert.Equal(1, await w.M.E.ContarAsync("core_autorizacion", "estado = 'pendiente'"));
        Assert.Equal(0, await w.M.E.ContarAsync("ven_anticipo_aplicacion"));
    }

    [Fact(Timeout = 240_000)]
    public async Task SPEC_VEN_003_D04_una_instalacion_existente_recibe_la_concesion_al_arrancar_en_los_roles_de_origen_y_no_en_sus_copias()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        const string Concesiones = "core_rol_permiso rp JOIN core_rol r ON r.id = rp.rol_id JOIN core_permiso p ON p.id = rp.permiso_id";
        const string DeOrigen = "r.es_semilla = 1 AND p.codigo = 'ven.anticipo.autorizar'";
        Assert.Equal(3, await e.ContarAsync(Concesiones, DeOrigen));

        // Instalación anterior a DEC-204: gerente y supervisor sin el permiso, y una copia del administrador hecha entonces.
        await e.EjecutarAsync(
            "DELETE rp FROM core_rol_permiso rp JOIN core_rol r ON r.id = rp.rol_id JOIN core_permiso p ON p.id = rp.permiso_id "
            + "WHERE r.es_semilla = 1 AND r.nombre IN ('Gerente de sucursal', 'Supervisor') AND p.codigo = 'ven.anticipo.autorizar'");
        var copia = Guid.CreateVersion7();
        await e.EjecutarAsync($"INSERT INTO core_rol (id, empresa_id, nombre, es_semilla, creado_en) VALUES (UUID_TO_BIN('{copia}'), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), 'Supervisor', 0, UTC_TIMESTAMP(3))");

        using (var fabrica = new FabricaAnfitrion().ConConfiguracion(new Dictionary<string, string?>
        {
            ["Plataforma:BaseDatos:CadenaConexion"] = e.Cadena,
            ["Plataforma:Migraciones:Ruta"] = RutaDeMigracionesDelProducto,
            ["Plataforma:Migraciones:EjecutarAlArrancar"] = "true",
        }))
        {
            using var cliente = fabrica.CreateClient();
            _ = await cliente.GetAsync("/api/v1/core/salud");
        }

        foreach (var rol in new[] { "Administrador de empresa", "Gerente de sucursal", "Supervisor" })
        {
            Assert.Equal(1, await e.ContarAsync(Concesiones, $"{DeOrigen} AND r.nombre = '{rol}' AND rp.limite IS NULL"));
        }

        Assert.Equal(3, await e.ContarAsync(Concesiones, DeOrigen));
        Assert.Equal(0, await e.ContarAsync("core_rol_permiso", $"rol_id = UUID_TO_BIN('{copia}')"));
    }
}
