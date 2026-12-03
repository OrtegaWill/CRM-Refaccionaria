using Plataforma.Compartido;
using Plataforma.Core.Contratos;
using Plataforma.Crm.Contratos;
using Plataforma.Crm.Dominio;
using Plataforma.Terceros.Contratos;

namespace Plataforma.Crm.Aplicacion;

/// <summary>Lo que comparten los casos de uso de CRM: permisos de la sesión, el día local de la sucursal, los parámetros y la validación del tercero y de quien atiende.</summary>
/// <summary>Una fuente de documentos por seguir disponible para la sesión, con el alcance con que ella la ve.</summary>
public sealed record FuenteDisponible(IDocumentosPorSeguir Fuente, AlcanceDeSeguimiento Alcance);

public sealed class ApoyoDeSeguimiento(
    IPermisos permisos, IParametros parametros, IZonaDeLaSucursal zona, IReloj reloj, ITerceros terceros, IUsuariosConPermiso responsables, IEnumerable<IDocumentosPorSeguir> fuentes,
    IModulosHabilitados habilitados)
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

    public async Task<int> DiasVencidosAsync(CancellationToken cancelacion)
    {
        var p = await parametros.ObtenerAsync(ParametrosDeCrm.SeguimientoVencidasDias, cancelacion);
        return p.EsCorrecto ? p.Valor.Entero : 30;
    }

    /// <summary>
    /// Las fuentes que la sesión puede usar, por <c>Tipo</c>: su módulo está habilitado y el usuario tiene el <c>PermisoRequerido</c>. <c>SoloResponsableId</c> es el usuario, salvo que
    /// tenga a la vez <c>crm.actividad.consultar_todas</c> y el <c>PermisoVerTodos</c> de la fuente: nadie ve por CRM lo que su módulo le negaría (SPEC-CRM-001 §6.1 punto 2).
    /// </summary>
    public async Task<IReadOnlyList<FuenteDisponible>> FuentesAsync(SesionActual sesion, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        var disponibles = new List<FuenteDisponible>();
        var verTodasEnCrm = await PuedeVerTodasAsync(cancelacion);
        foreach (var fuente in fuentes.OrderBy(f => f.Tipo, StringComparer.Ordinal))
        {
            if (!await habilitados.EstaHabilitadoAsync(fuente.Modulo, sesion, cancelacion) || !await permisos.TieneAsync(fuente.PermisoRequerido, cancelacion))
            {
                continue;
            }

            var todas = verTodasEnCrm && await permisos.TieneAsync(fuente.PermisoVerTodos, cancelacion);
            disponibles.Add(new FuenteDisponible(fuente, new AlcanceDeSeguimiento(sesion.EmpresaId, sesion.SucursalId, todas ? null : sesion.UsuarioId)));
        }

        return disponibles;
    }

    /// <summary>Las fuentes de los indicadores: módulo habilitado y el <c>PermisoVerTodos</c> de la fuente (el agregado de todos solo lo ve quien podría ver todos los documentos).</summary>
    public async Task<IReadOnlyList<IDocumentosPorSeguir>> FuentesParaIndicadoresAsync(SesionActual sesion, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        var disponibles = new List<IDocumentosPorSeguir>();
        foreach (var fuente in fuentes.OrderBy(f => f.Tipo, StringComparer.Ordinal))
        {
            if (await habilitados.EstaHabilitadoAsync(fuente.Modulo, sesion, cancelacion) && await permisos.TieneAsync(fuente.PermisoVerTodos, cancelacion))
            {
                disponibles.Add(fuente);
            }
        }

        return disponibles;
    }

    /// <summary>
    /// El documento relacionado debe ser de una fuente disponible para el usuario, visible para él y del mismo tercero. Si cualquiera de las tres falla, el mismo 422, sin decir cuál
    /// (BR-CRM-004).
    /// </summary>
    public async Task<Resultado<RelacionadoDto>> ResolverRelacionadoAsync(SesionActual sesion, string tipo, Guid id, Guid terceroId, CancellationToken cancelacion)
    {
        var fuente = (await FuentesAsync(sesion, cancelacion)).FirstOrDefault(f => f.Fuente.Tipo == tipo);
        if (fuente is null)
        {
            return Resultado.Fallo<RelacionadoDto>(ErroresCrm.RelacionadoNoValido());
        }

        var documentos = await fuente.Fuente.ObtenerAsync(fuente.Alcance, [id], cancelacion);
        return documentos.TryGetValue(id, out var documento) && documento.TerceroId == terceroId
            ? Resultado.Correcto(new RelacionadoDto(tipo, id, documento.Folio))
            : Resultado.Fallo<RelacionadoDto>(ErroresCrm.RelacionadoNoValido());
    }
}
