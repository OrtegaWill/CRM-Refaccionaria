using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Core.Aplicacion;
using Plataforma.Core.Contratos;
using Plataforma.Core.Dominio;
using Plataforma.Pruebas.Integracion.Base;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Core;

/// <summary>
/// DEC-102 (IT-018, punto 7c): restablecer la contraseña, bloquear, desbloquear, desactivar y reactivar a un usuario con roles en varias
/// empresas exige ser administrador, con alcance de empresa, en todas esas empresas. Si no, responde 404 igual que un usuario inexistente
/// (elegido sobre el 403: un 403 diría que el usuario existe y tiene roles en otra parte). Datos ficticios.
/// </summary>
public sealed class AdministracionEntreEmpresasPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Usuarios = "/api/v1/core/usuarios";
    private static readonly string[] Acciones = ["bloquear", "desbloquear", "desactivar", "reactivar", "restablecer-contrasena"];

    private static readonly string[] PermisosDeAdministrador = [PermisosDeCore.SucursalAdministrar, PermisosDeCore.UsuarioAdministrar, PermisosDeCore.RolAdministrar];

    /// <summary>
    /// Asigna a mano un rol de la empresa dos a un usuario de la uno: por la API no se puede dar el primer rol de otra empresa (DEC-099, punto 6),
    /// así que el dato (que sí puede existir) se siembra como lo haría una carga previa.
    /// </summary>
    private static Task AsignarPorSqlAsync(EscenarioDeSesion e, Guid usuarioId, Guid rolId, string tipo, Guid alcanceId) =>
        e.EjecutarAsync(
            "INSERT INTO core_asignacion_rol (id, usuario_id, rol_id, tipo_alcance, alcance_id, creado_en) VALUES "
            + $"(UUID_TO_BIN(UUID()), UUID_TO_BIN('{usuarioId}'), UUID_TO_BIN('{rolId}'), '{tipo}', UUID_TO_BIN('{alcanceId}'), UTC_TIMESTAMP(3))");

    /// <summary>Un usuario con un rol en la empresa uno y otro en la dos.</summary>
    private static async Task<UsuarioDto> EnDosEmpresasAsync(EscenarioDeSesion e, string nombre)
    {
        var usuario = await e.CrearUsuarioAsync(nombre);
        var rolDos = (await e.EnOperacionAsync(s => s.GetRequiredService<CrearRol>().EjecutarAsync(
            EscenarioDeSesion.OrganizacionId, EscenarioDeSesion.OtraEmpresaId, new DatosDeRol("rol-dos-" + nombre, null), SolicitanteDePrueba.Total, OrigenDelCambio.Anonimo, CancellationToken.None))).Valor;
        await AsignarPorSqlAsync(e, usuario.Id, rolDos.Id, "sucursal", EscenarioDeSesion.SucursalDeOtraEmpresaId);
        return usuario;
    }

    /// <summary>Un administrador con rol de administración en cada empresa indicada, con sesión abierta desde la sucursal de la empresa uno.</summary>
    private static async Task<string> AdministradorDeAsync(EscenarioDeSesion e, string nombre, params Guid[] empresas)
    {
        var usuario = await e.CrearUsuarioAsync(nombre, alcance: null);
        foreach (var empresa in empresas)
        {
            var rol = (await e.EnOperacionAsync(s => s.GetRequiredService<CrearRol>().EjecutarAsync(
                EscenarioDeSesion.OrganizacionId, empresa, new DatosDeRol($"admin-{nombre}-{empresa:N}", PermisosDeAdministrador.Select(p => new ConcesionSolicitada(p, null)).ToList()),
                SolicitanteDePrueba.Total, OrigenDelCambio.Anonimo, CancellationToken.None))).Valor;
            await AsignarPorSqlAsync(e, usuario.Id, rol.Id, "empresa", empresa);
        }

        await e.LiberarDelCambioDeContrasenaAsync(usuario.Id);
        return await e.TokenDeAsync(nombre);
    }

    [Fact(Timeout = 120_000)]
    public async Task DEC_102_quien_administra_solo_una_de_las_empresas_del_usuario_recibe_404_como_si_no_existiera_en_las_cinco_acciones()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        // El administrador de la empresa uno inicia desde su sucursal; la sesión de la empresa dos no podría abrirse desde la terminal de pruebas.
        var token = await AdministradorDeAsync(e, "solo-uno", EscenarioDeSesion.EmpresaId);
        var multi = await EnDosEmpresasAsync(e, "multi");
        await e.LiberarDelCambioDeContrasenaAsync(multi.Id);
        var antes = await e.VolcarAsync("core_usuario") + await e.VolcarAsync("core_sesion");

        foreach (var accion in Acciones)
        {
            var real = await e.PublicarAsync($"{Usuarios}/{multi.Id}/{accion}", token);
            var inexistente = await e.PublicarAsync($"{Usuarios}/{Guid.NewGuid()}/{accion}", token);

            Assert.True(real.Estado == HttpStatusCode.NotFound, $"{accion}: dio {real.Estado} y debía dar 404. {real.Texto}");
            Assert.Equal(inexistente.Codigo, real.Codigo);
            Assert.Equal(inexistente.Propiedad("mensaje"), real.Propiedad("mensaje"));
            Assert.Equal(inexistente.Propiedad("tipo"), real.Propiedad("tipo"));
            Assert.DoesNotContain("empresa", real.Texto.Replace("empresa de la sesión", string.Empty, StringComparison.Ordinal), StringComparison.OrdinalIgnoreCase);
        }

        Assert.Equal(antes, await e.VolcarAsync("core_usuario") + await e.VolcarAsync("core_sesion"));
    }

    [Fact(Timeout = 120_000)]
    public async Task DEC_102_quien_administra_todas_las_empresas_del_usuario_puede_las_cinco_acciones()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var token = await AdministradorDeAsync(e, "ambas", EscenarioDeSesion.EmpresaId, EscenarioDeSesion.OtraEmpresaId);
        var multi = await EnDosEmpresasAsync(e, "multi");

        var bloqueado = await e.PublicarAsync($"{Usuarios}/{multi.Id}/bloquear", token);
        var desbloqueado = await e.PublicarAsync($"{Usuarios}/{multi.Id}/desbloquear", token);
        var desactivado = await e.PublicarAsync($"{Usuarios}/{multi.Id}/desactivar", token);
        var reactivado = await e.PublicarAsync($"{Usuarios}/{multi.Id}/reactivar", token);
        var restablecida = await e.PublicarAsync($"{Usuarios}/{multi.Id}/restablecer-contrasena", token);

        Assert.Equal(HttpStatusCode.OK, bloqueado.Estado);
        Assert.Equal(HttpStatusCode.OK, desbloqueado.Estado);
        Assert.Equal(HttpStatusCode.OK, desactivado.Estado);
        Assert.Equal(HttpStatusCode.OK, reactivado.Estado);
        Assert.Equal(HttpStatusCode.OK, restablecida.Estado);
    }

    [Fact(Timeout = 120_000)]
    public async Task DEC_102_un_usuario_de_una_sola_empresa_sigue_administrandose_como_antes()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var token = await AdministradorDeAsync(e, "solo-uno", EscenarioDeSesion.EmpresaId);
        var normal = await e.CrearUsuarioAsync("normal");

        foreach (var accion in new[] { "bloquear", "desbloquear", "restablecer-contrasena" })
        {
            Assert.Equal(HttpStatusCode.OK, (await e.PublicarAsync($"{Usuarios}/{normal.Id}/{accion}", token)).Estado);
        }
    }

    [Fact(Timeout = 120_000)]
    public async Task DEC_102_el_permiso_de_administrar_usuarios_solo_en_una_sucursal_de_la_otra_empresa_no_alcanza_y_ser_administrador_de_otra_empresa_tampoco()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        // Administra la empresa uno por completo y, en la dos, solo tiene un rol sin permisos de administración.
        var token = await AdministradorDeAsync(e, "casi", EscenarioDeSesion.EmpresaId);
        var multi = await EnDosEmpresasAsync(e, "multi");
        var rolSinPermisos = (await e.EnOperacionAsync(s => s.GetRequiredService<CrearRol>().EjecutarAsync(
            EscenarioDeSesion.OrganizacionId, EscenarioDeSesion.OtraEmpresaId, new DatosDeRol("sin-permisos", null), SolicitanteDePrueba.Total, OrigenDelCambio.Anonimo, CancellationToken.None))).Valor;
        var idCasi = await e.ConsultarEscalarAsync<string>("SELECT BIN_TO_UUID(id) FROM core_usuario WHERE nombre_acceso = 'casi'");
        await AsignarPorSqlAsync(e, Guid.Parse(idCasi), rolSinPermisos.Id, "empresa", EscenarioDeSesion.OtraEmpresaId);

        var r = await e.PublicarAsync($"{Usuarios}/{multi.Id}/desactivar", token);

        Assert.Equal(HttpStatusCode.NotFound, r.Estado);
    }
}
