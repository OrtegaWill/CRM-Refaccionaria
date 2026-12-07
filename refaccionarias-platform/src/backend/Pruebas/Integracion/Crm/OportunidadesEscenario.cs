using System.Net;
using Plataforma.Crm.Contratos;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Crm;

/// <summary>Los identificadores de las cuatro etapas ficticias de las pruebas de CR1 (los datos reales del negocio están pendientes: nada se siembra).</summary>
internal sealed record EtapasDePrueba(string Contacto, string Propuesta, string Ganada, string Perdida);

/// <summary>Apoyo de las pruebas de etapas y oportunidades (IT-417, SPEC-CRM-002). Rutas, códigos y estados con literales propios (L4). Datos ficticios.</summary>
internal static class EscenarioOportunidades
{
    public const string Administrar = PermisosDeCrm.OportunidadAdministrar;
    public const string AdministrarEtapas = PermisosDeCrm.EtapaAdministrar;
    public const string Todas = PermisosDeCrm.ActividadConsultarTodas;

    public static Task<UsuarioCrm> VendedorOpAsync(this EscenarioDeSesion e, string nombre) => e.UsuarioAsync(nombre, Administrar);

    public static Task<UsuarioCrm> GerenteOpAsync(this EscenarioDeSesion e, string nombre) => e.UsuarioAsync(nombre, Administrar, Todas);

    public static Task<UsuarioCrm> ConfiguradorAsync(this EscenarioDeSesion e, string nombre) => e.UsuarioAsync(nombre, AdministrarEtapas);

    public static async Task<string> EtapaAsync(this EscenarioDeSesion e, UsuarioCrm quien, string nombre, int orden, int probabilidad, string tipo)
    {
        var r = await e.PublicarAsync("/api/v1/crm/etapas", quien.Token, new { nombre, orden, probabilidadBase = probabilidad, tipo });
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        return r.Propiedad("id")!;
    }

    /// <summary>Contacto (abierta, 10), Propuesta (abierta, 50), Ganada y Perdida; en ese orden.</summary>
    public static async Task<EtapasDePrueba> EtapasAsync(this EscenarioDeSesion e, UsuarioCrm configurador) => new(
        await e.EtapaAsync(configurador, "Contacto", 1, 10, "abierta"), await e.EtapaAsync(configurador, "Propuesta", 2, 50, "abierta"),
        await e.EtapaAsync(configurador, "Ganada", 3, 100, "ganada"), await e.EtapaAsync(configurador, "Perdida", 4, 0, "perdida"));

    /// <summary>Un motivo ficticio del tipo dado, a mano (los motivos reales los captura el cliente).</summary>
    public static async Task<string> MotivoAsync(this EscenarioDeSesion e, string tipo = "crm.oportunidad.perdida", bool activo = true)
    {
        var id = Guid.NewGuid();
        await e.EjecutarAsync(
            "INSERT INTO core_motivo (id, empresa_id, clave, descripcion, tipo, activo, creado_en) VALUES "
            + $"(UUID_TO_BIN('{id}'), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), '{Guid.NewGuid().ToString("N")[..12]}', 'Motivo ficticio', '{tipo}', {(activo ? 1 : 0)}, UTC_TIMESTAMP(3))");
        return id.ToString();
    }

    public static Task<RespuestaHttp> OportunidadAsync(this EscenarioDeSesion e, UsuarioCrm quien, string tercero, string titulo = "Flotilla norte", decimal monto = 1000.00m) =>
        e.PublicarAsync("/api/v1/crm/oportunidades", quien.Token, new { terceroId = tercero, titulo, montoEstimado = monto, moneda = "MXN", fechaEsperada = e.Dia(30) });

    public static async Task<string> OportunidadOkAsync(this EscenarioDeSesion e, UsuarioCrm quien, string tercero, string titulo = "Flotilla norte")
    {
        var r = await e.OportunidadAsync(quien, tercero, titulo);
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        return r.Propiedad("id")!;
    }

    public static string Ruta(string id, string? accion = null) => $"/api/v1/crm/oportunidades/{id}" + (accion is null ? string.Empty : "/" + accion);

    /// <summary>Deja la oportunidad en otra sucursal y otra empresa a mano (la fila existe pero no es de esta sesión).</summary>
    public static Task MoverAAsync(this EscenarioDeSesion e, string id, Guid empresa, Guid sucursal) =>
        e.EjecutarAsync(
            $"SET foreign_key_checks = 0; UPDATE crm_oportunidad SET empresa_id = UUID_TO_BIN('{empresa}'), sucursal_id = UUID_TO_BIN('{sucursal}') WHERE id = UUID_TO_BIN('{id}'); SET foreign_key_checks = 1");
}
