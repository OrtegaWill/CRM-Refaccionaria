using System.Net;
using Plataforma.Core.Aplicacion;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Transversales;

/// <summary>DEC-113 (IT-021): la ruta de desbloqueo también levanta el bloqueo temporal por intentos, sin esperar los 15 minutos.</summary>
public sealed class DesbloqueoTemporalPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    [Fact(Timeout = 120_000)]
    public async Task AC_IT021_5_el_desbloqueo_levanta_el_bloqueo_temporal_reinicia_los_contadores_y_queda_en_la_bitacora()
    {
        using var e = await EscenarioTransversal.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var (_, _, admin) = await e.AdminCore002Async();
        var ana = await e.CrearUsuarioAsync("ana");
        await e.LiberarDelCambioDeContrasenaAsync(ana.Id);
        for (var i = 0; i < 5; i++)
        {
            _ = await e.IniciarAsync("ana", "mala");
        }

        Assert.NotEqual(RechazoDeInicio.Ninguno, (await e.IniciarAsync("ana")).Valor.Rechazo);
        Assert.Equal(1, await e.ContarAsync("core_usuario", $"id = UUID_TO_BIN('{ana.Id}') AND bloqueado_hasta IS NOT NULL AND estado = 'activo'"));

        var respuesta = await e.PublicarAsync($"/api/v1/core/usuarios/{ana.Id}/desbloquear", admin);

        Assert.Equal(HttpStatusCode.OK, respuesta.Estado);
        Assert.Equal("activo", respuesta.Propiedad("estado"));
        Assert.Equal(1, await e.ContarAsync("core_usuario", $"id = UUID_TO_BIN('{ana.Id}') AND bloqueado_hasta IS NULL AND intentos_fallidos = 0 AND bloqueos_del_dia = 0 AND bloqueado_por_intentos = 0"));
        Assert.Equal(RechazoDeInicio.Ninguno, (await e.IniciarAsync("ana")).Valor.Rechazo);
        Assert.Equal(1, await e.ContarAsync("core_bitacora", $"entidad = 'usuario' AND accion = 'desbloquear' AND entidad_id = UUID_TO_BIN('{ana.Id}')"));

        // Un usuario activo sin bloqueo temporal no tiene nada que desbloquear.
        var otraVez = await e.PublicarAsync($"/api/v1/core/usuarios/{ana.Id}/desbloquear", admin);
        Assert.Equal(HttpStatusCode.Conflict, otraVez.Estado);
        Assert.Equal("core.usuario.transicion_invalida", otraVez.Codigo);
    }
}
