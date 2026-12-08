using System.Net;
using Plataforma.Crm.Contratos;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Crm;

/// <summary>Apoyo de las pruebas de prospectos (IT-425, SPEC-CRM-002 §6.1 y §6.2). Rutas, códigos y estados con literales propios (L4). Datos ficticios.</summary>
internal static class EscenarioProspectos
{
    public const string Administrar = PermisosDeCrm.OportunidadAdministrar;
    public const string Todas = PermisosDeCrm.ActividadConsultarTodas;
    public const string Rutas = "/api/v1/crm/prospectos";

    public static Task<UsuarioCrm> VendedorPrAsync(this EscenarioDeSesion e, string nombre) => e.UsuarioAsync(nombre, Administrar, PermisosDeCrm.ActividadRegistrar);

    public static Task<UsuarioCrm> GerentePrAsync(this EscenarioDeSesion e, string nombre) => e.UsuarioAsync(nombre, Administrar, Todas);

    public static Task<RespuestaHttp> ProspectoAsync(this EscenarioDeSesion e, UsuarioCrm quien, string nombre, string telefono) =>
        e.PublicarAsync(Rutas, quien.Token, new { nombre, telefono, origen = "Mostrador", interes = "Balatas" });

    public static async Task<string> ProspectoOkAsync(this EscenarioDeSesion e, UsuarioCrm quien, string nombre, string telefono)
    {
        var r = await e.ProspectoAsync(quien, nombre, telefono);
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        return r.Cuerpo.GetProperty("tercero").GetProperty("id").GetString()!;
    }

    public static string Ruta(string id, string? accion = null) => $"{Rutas}/{id}" + (accion is null ? string.Empty : "/" + accion);

    /// <summary>Deja el prospecto en otra sucursal y otra empresa a mano (la fila existe pero no es de esta sesión).</summary>
    public static Task MoverProspectoAAsync(this EscenarioDeSesion e, string id, Guid empresa, Guid sucursal) =>
        e.EjecutarAsync(
            $"SET foreign_key_checks = 0; UPDATE crm_prospecto_dato SET empresa_id = UUID_TO_BIN('{empresa}'), sucursal_id = UUID_TO_BIN('{sucursal}') WHERE tercero_id = UUID_TO_BIN('{id}'); SET foreign_key_checks = 1");

    public static Task<long> RolesAsync(this EscenarioDeSesion e, string tercero, string rol) => e.ContarAsync("ter_tercero_rol", $"tercero_id = UUID_TO_BIN('{tercero}') AND rol = '{rol}'");
}
