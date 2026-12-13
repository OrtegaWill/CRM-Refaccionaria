using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Core.Aplicacion;
using Plataforma.Pruebas.Integracion.Base;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Core;

/// <summary>
/// IT-492 (BR-CORE-001, BR-CORE-002): <c>GET /core/sesiones/contexto</c>. Literales propios (L4): datos ficticios del escenario
/// (empresa «Empresa Ficticia Uno» con S1 y S2; «Empresa Ficticia Dos» con S3).
/// </summary>
public sealed class ContextoDeSesionPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Ruta = "/api/v1/core/sesiones/contexto";

    private Task<EscenarioDeSesion> EscenarioAsync(Guid? terminalEnSucursal = null) =>
        EscenarioDeSesion.CrearAsync(
            MySql,
            RutaDeMigracionesDelProducto,
            terminalEnSucursal is { } sucursal ? new Dictionary<string, string?> { ["Plataforma:Dispositivo:Desarrollo:SucursalId"] = sucursal.ToString() } : null);

    /// <summary>Un usuario sin permisos con sesión abierta en la sucursal donde está la terminal del escenario (la sesión toma de ahí su empresa y su sucursal).</summary>
    private static async Task<string> TokenAsync(EscenarioDeSesion e, string nombre, Guid sucursal, Guid? empresa = null)
    {
        var u = empresa is { } otra
            ? await e.CrearUsuarioAsync(nombre, alcanceId: sucursal, empresaDelRol: otra)
            : await e.CrearUsuarioAsync(nombre, alcanceId: sucursal);
        await e.LiberarDelCambioDeContrasenaAsync(u.Id);
        return await e.TokenDeAsync(nombre);
    }

    private async Task<(string Empresa, string Sucursal, string Texto)> VerAsync(Guid sucursal, Guid? empresa = null)
    {
        using var e = await EscenarioAsync(sucursal);
        var r = await e.ObtenerAsync(Ruta, await TokenAsync(e, "usuario", sucursal, empresa));
        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
        return (r.Cuerpo.GetProperty("empresa").GetProperty("nombre").GetString()!, r.Cuerpo.GetProperty("sucursal").GetProperty("nombre").GetString()!, r.Texto);
    }

    [Fact(Timeout = 180_000)]
    public async Task AC_492_01_y_03_un_usuario_sin_permisos_recibe_exactamente_la_empresa_y_la_sucursal_del_contrato()
    {
        using var e = await EscenarioAsync();
        var token = await TokenAsync(e, "sin-permiso", EscenarioDeSesion.SucursalId);

        var r = await e.ObtenerAsync(Ruta, token);

        Assert.Equal(HttpStatusCode.OK, r.Estado);
        Assert.Equal(["empresa", "sucursal"], r.Cuerpo.EnumerateObject().Select(p => p.Name).Order().ToArray());
        Assert.Equal(["id", "nombre"], r.Cuerpo.GetProperty("empresa").EnumerateObject().Select(p => p.Name).Order().ToArray());
        Assert.Equal(["codigo", "id", "nombre", "zonaHoraria"], r.Cuerpo.GetProperty("sucursal").EnumerateObject().Select(p => p.Name).Order().ToArray());
        Assert.Equal(EscenarioDeSesion.EmpresaId.ToString(), r.Cuerpo.GetProperty("empresa").GetProperty("id").GetString());
        Assert.Equal("Empresa Ficticia Uno", r.Cuerpo.GetProperty("empresa").GetProperty("nombre").GetString());
        Assert.Equal(EscenarioDeSesion.SucursalId.ToString(), r.Cuerpo.GetProperty("sucursal").GetProperty("id").GetString());
        Assert.Equal("S1", r.Cuerpo.GetProperty("sucursal").GetProperty("codigo").GetString());
        Assert.Equal("Sucursal Uno", r.Cuerpo.GetProperty("sucursal").GetProperty("nombre").GetString());
    }

    [Fact(Timeout = 280_000)]
    public async Task AC_492_02_y_06_cada_sesion_ve_solo_su_empresa_y_su_sucursal()
    {
        var uno = await VerAsync(EscenarioDeSesion.SucursalId);
        var dos = await VerAsync(EscenarioDeSesion.OtraSucursalId);
        var tres = await VerAsync(EscenarioDeSesion.SucursalDeOtraEmpresaId, EscenarioDeSesion.OtraEmpresaId);

        Assert.Equal(("Empresa Ficticia Uno", "Sucursal Uno"), (uno.Empresa, uno.Sucursal));
        Assert.Equal(("Empresa Ficticia Uno", "Sucursal Dos"), (dos.Empresa, dos.Sucursal));
        Assert.Equal(("Empresa Ficticia Dos", "Sucursal Tres"), (tres.Empresa, tres.Sucursal));
        Assert.DoesNotContain("Dos", uno.Texto, StringComparison.Ordinal);
        Assert.DoesNotContain("Uno", tres.Texto, StringComparison.Ordinal);
    }

    [Fact(Timeout = 180_000)]
    public async Task IT_562_la_zona_es_la_de_la_sucursal_y_si_no_tiene_la_de_su_empresa()
    {
        using var e = await EscenarioAsync();
        var token = await TokenAsync(e, "zonas", EscenarioDeSesion.SucursalId);
        await e.EjecutarAsync("UPDATE core_empresa SET zona_horaria = 'America/Mexico_City'");
        await e.EjecutarAsync("UPDATE core_sucursal SET zona_horaria = NULL");

        var heredada = await e.ObtenerAsync(Ruta, token);
        await e.EjecutarAsync("UPDATE core_sucursal SET zona_horaria = 'America/Tijuana' WHERE codigo = 'S1'");
        var propia = await e.ObtenerAsync(Ruta, token);

        Assert.Equal("America/Mexico_City", heredada.Cuerpo.GetProperty("sucursal").GetProperty("zonaHoraria").GetString());
        Assert.Equal("America/Tijuana", propia.Cuerpo.GetProperty("sucursal").GetProperty("zonaHoraria").GetString());
    }

    [Fact(Timeout = 180_000)]
    public async Task AC_492_04_sin_sesion_es_401_y_con_cambio_de_contrasena_pendiente_es_200()
    {
        using var e = await EscenarioAsync();
        var u = await e.CrearUsuarioAsync("pendiente", alcanceId: EscenarioDeSesion.SucursalId);
        var token = await e.TokenDeAsync("pendiente");

        var sin = await e.ObtenerAsync(Ruta, null);
        var con = await e.ObtenerAsync(Ruta, token);

        Assert.Equal(HttpStatusCode.Unauthorized, sin.Estado);
        Assert.Equal(HttpStatusCode.OK, con.Estado);
        Assert.Equal("Empresa Ficticia Uno", con.Cuerpo.GetProperty("empresa").GetProperty("nombre").GetString());
        Assert.NotEqual(Guid.Empty, u.Id);
    }

    [Fact(Timeout = 180_000)]
    public async Task AC_492_05_lo_que_el_cliente_mande_no_cambia_la_respuesta()
    {
        using var e = await EscenarioAsync();
        var token = await TokenAsync(e, "curioso", EscenarioDeSesion.SucursalId);
        var normal = await e.ObtenerAsync(Ruta, token);

        var forzada = await e.ObtenerAsync(
            $"{Ruta}?empresaId={EscenarioDeSesion.OtraEmpresaId}&sucursalId={EscenarioDeSesion.SucursalDeOtraEmpresaId}", token);

        Assert.Equal(HttpStatusCode.OK, forzada.Estado);
        Assert.Equal(normal.Texto, forzada.Texto);
        Assert.Equal("Empresa Ficticia Uno", forzada.Cuerpo.GetProperty("empresa").GetProperty("nombre").GetString());
    }

    [Fact(Timeout = 180_000)]
    public async Task BR_CORE_002_si_la_empresa_o_la_sucursal_de_la_sesion_no_existen_juntas_el_caso_de_uso_devuelve_sesion_sin_contexto_sin_datos_de_otros()
    {
        using var e = await EscenarioAsync();

        // La sucursal uno existe, pero no en la empresa dos: la consulta exige las dos claves de la sesión.
        var cruzada = await e.EnOperacionAsync(s => s.GetRequiredService<ConsultarContextoDeSesion>()
            .EjecutarAsync(EscenarioDeSesion.OtraEmpresaId, EscenarioDeSesion.SucursalId, CancellationToken.None));
        var inexistente = await e.EnOperacionAsync(s => s.GetRequiredService<ConsultarContextoDeSesion>()
            .EjecutarAsync(EscenarioDeSesion.EmpresaId, Guid.CreateVersion7(), CancellationToken.None));

        Assert.False(cruzada.EsCorrecto);
        Assert.Equal("core.sesion.sin_contexto", cruzada.Error!.Codigo);
        Assert.Equal("core.sesion.sin_contexto", inexistente.Error!.Codigo);
        Assert.DoesNotContain("Ficticia", cruzada.Error.Mensaje, StringComparison.Ordinal);
    }
}
