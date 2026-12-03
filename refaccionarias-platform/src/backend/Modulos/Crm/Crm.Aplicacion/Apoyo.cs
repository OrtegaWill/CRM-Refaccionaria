using Plataforma.Compartido;
using Plataforma.Core.Contratos;
using Plataforma.Crm.Contratos;
using Plataforma.Crm.Dominio;
using Plataforma.Terceros.Contratos;

namespace Plataforma.Crm.Aplicacion;

/// <summary>Lo que comparten los casos de uso de CRM: permisos de la sesión, el día local de la sucursal, los parámetros y la validación del tercero y de quien atiende.</summary>
public sealed class ApoyoDeSeguimiento(IPermisos permisos, IParametros parametros, IZonaDeLaSucursal zona, IReloj reloj, ITerceros terceros, IUsuariosConPermiso responsables)
{
    public Task<bool> PuedeRegistrarAsync(CancellationToken cancelacion) => permisos.TieneAsync(PermisosDeCrm.ActividadRegistrar, cancelacion);

    public Task<bool> PuedeVerTodasAsync(CancellationToken cancelacion) => permisos.TieneAsync(PermisosDeCrm.ActividadConsultarTodas, cancelacion);

    /// <summary>Las rutas de «sesión» exigen uno de los dos permisos; sin ninguno, 403.</summary>
    public async Task<ErrorRegla?> ExigirAlgunoAsync(CancellationToken cancelacion) =>
        await PuedeRegistrarAsync(cancelacion) || await PuedeVerTodasAsync(cancelacion) ? null : ErroresCrm.PermisoDenegado();

    public Task<DateOnly> HoyAsync(CancellationToken cancelacion) => zona.FechaLocalAsync(reloj.Ahora, cancelacion);

    public async Task<int> DiasPorVencerAsync(CancellationToken cancelacion)
    {
        var p = await parametros.ObtenerAsync(ParametrosDeCrm.RecordatorioDias, cancelacion);
        return p.EsCorrecto ? p.Valor.Entero : 1;
    }

    /// <summary>El tercero es de la empresa y no es el «público en general» (no hay a quién dar seguimiento). Inactivo o bloqueado sí se admite.</summary>
    public async Task<ErrorRegla?> ValidarTerceroAsync(Guid empresaId, Guid terceroId, CancellationToken cancelacion)
    {
        var tercero = await terceros.ObtenerAsync(empresaId, terceroId, cancelacion);
        if (tercero is null)
        {
            return ErroresCrm.TerceroNoValido();
        }

        return tercero.EsPublicoGeneral ? ErroresCrm.TerceroPublicoGeneral() : null;
    }

    /// <summary>«Puede atender»: usuario activo con <c>crm.actividad.registrar</c> en la sucursal de la tarea.</summary>
    public async Task<bool> PuedeAtenderAsync(Guid empresaId, Guid sucursalId, Guid usuarioId, CancellationToken cancelacion) =>
        (await responsables.FiltrarAsync(empresaId, sucursalId, PermisosDeCrm.ActividadRegistrar, [usuarioId], cancelacion)).Contains(usuarioId);

    /// <summary>
    /// El documento relacionado debe ser de una fuente disponible para el usuario, visible para él y del mismo tercero. Hasta la parte 2 no hay fuentes: siempre se rechaza, sin decir cuál
    /// de las tres condiciones falló (BR-CRM-004).
    /// </summary>
#pragma warning disable CA1822 // Hasta la parte 2 no usa datos de la instancia; después consulta las fuentes registradas.
    public Task<Resultado<RelacionadoDto>> ResolverRelacionadoAsync(SesionActual sesion, string tipo, Guid id, Guid terceroId, CancellationToken cancelacion)
    {
        _ = (sesion, tipo, id, terceroId, cancelacion);
        return Task.FromResult(Resultado.Fallo<RelacionadoDto>(ErroresCrm.RelacionadoNoValido()));
    }
#pragma warning restore CA1822
}
