using System.Net;
using Plataforma.Crm.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Terceros;
using Plataforma.Terceros.Contratos;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Crm;

/// <summary>Un usuario de prueba con su identificador y su sesión.</summary>
internal sealed record UsuarioCrm(Guid Id, string Token);

/// <summary>Escenario de SPEC-CRM-001 §6.1 punto 12: reloj controlado (2026-11-30 12:00 UTC, zona UTC), usuarios por rol y terceros ficticios. La tarea programada se llama a mano.</summary>
internal static class EscenarioCrm
{
    public static readonly IReadOnlyDictionary<string, string?> Ajustes = new Dictionary<string, string?>
    {
        ["Plataforma:Sesion:VidaAccesoMinutos"] = "100000",
        ["Plataforma:Sesion:VidaRenovacionMinutos"] = "200000",
        ["Plataforma:Crm:TareasProgramadas"] = "false",
    };

    public const string Registrar = PermisosDeCrm.ActividadRegistrar;
    public const string TodasLasTareas = PermisosDeCrm.ActividadConsultarTodas;

    public static async Task<UsuarioCrm> UsuarioAsync(this EscenarioDeSesion e, string nombre, params string[] permisos)
    {
        var (usuario, _) = await e.CrearUsuarioConRolAsync(nombre, [.. permisos, PermisosDeTerceros.TerceroConsultar, PermisosDeTerceros.TerceroCrear, PermisosDeTerceros.TerceroEditar]);
        return new UsuarioCrm(usuario.Id, await e.TokenDeAsync(nombre));
    }

    public static Task<UsuarioCrm> VendedorAsync(this EscenarioDeSesion e, string nombre) => e.UsuarioAsync(nombre, Registrar);

    public static Task<UsuarioCrm> GerenteAsync(this EscenarioDeSesion e, string nombre) => e.UsuarioAsync(nombre, Registrar, TodasLasTareas);

    public static async Task<string> NuevoTerceroAsync(this EscenarioDeSesion e, UsuarioCrm quien, string nombre) =>
        await e.TerceroOkAsync(quien.Token, nombre);

    public static string Dia(this EscenarioDeSesion e, int dias = 0) => DateOnly.FromDateTime(e.Reloj.Ahora.UtcDateTime).AddDays(dias).ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

    public static Task<RespuestaHttp> ConClaveAsync(this EscenarioDeSesion e, HttpMethod metodo, string ruta, string token, object cuerpo, string clave) =>
        e.EnviarAsync(metodo, ruta, token, cuerpo, EscenarioDeSesion.LaDeDesarrollo, ("Idempotency-Key", clave));

    public static async Task<RespuestaHttp> TareaAsync(this EscenarioDeSesion e, UsuarioCrm quien, string tercero, string asunto, int dias = 0, Guid? responsable = null) =>
        await e.PublicarAsync("/api/v1/crm/tareas", quien.Token, new { terceroId = tercero, asunto, fechaCompromiso = e.Dia(dias), responsableId = responsable });

    public static async Task<string> TareaOkAsync(this EscenarioDeSesion e, UsuarioCrm quien, string tercero, string asunto, int dias = 0, Guid? responsable = null)
    {
        var r = await e.TareaAsync(quien, tercero, asunto, dias, responsable);
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        return r.Propiedad("id")!;
    }

    public static Task<long> EventosAsync(this EscenarioDeSesion e, string tipo) => e.ContarAsync("syn_bandeja_salida", $"tipo = '{tipo}'");
}

/// <summary>Base de las pruebas de CRM: un escenario con los ajustes comunes.</summary>
public abstract class PruebaDeCrm(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private protected Task<EscenarioDeSesion> EscenarioAsync() => EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, EscenarioCrm.Ajustes);
}
