using System.Text.Json;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Reportes.Dominio;

namespace Plataforma.Reportes.Aplicacion;

/// <summary>
/// Mis exportaciones, su estado y la descarga (SPEC-REP-001 §6.1 punto 4). Solo las ve quien las pidió y en su empresa: cualquier otra persona, también una administradora, recibe 404. Al descargar se
/// comprueba <b>de nuevo</b> el permiso del reporte y, si el archivo lleva costo, <c>cat.costo.consultar</c>: quien lo perdió recibe 403. El archivo no se publica por <c>GET /core/archivos/{id}</c>.
/// </summary>
public sealed class ConsultarExportaciones(
    IEnumerable<IEjecutorDeReporte> ejecutores, RepositorioDeExportaciones repositorio, IPermisos permisos, IAlcanceDeConsulta alcances, IModulosHabilitados modulos, IArchivosGenerados archivos, IConexionOperacion operacion, RegistroDeExportaciones registro, IReloj reloj)
{
    public async Task<Resultado<object>> ListarAsync(SesionActual sesion, int pagina, int tamano, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        var filas = await repositorio.DelSolicitanteAsync(sesion.EmpresaId, sesion.UsuarioId, (pagina - 1) * tamano, tamano, cancelacion);
        var total = await repositorio.ContarDelSolicitanteAsync(sesion.EmpresaId, sesion.UsuarioId, cancelacion);
        return Resultado.Correcto<object>(new { datos = filas.Select(Estado).ToList(), pagina, tamano, total });
    }

    public async Task<Resultado<object>> ObtenerAsync(SesionActual sesion, Guid id, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        var e = await repositorio.PorIdDelSolicitanteAsync(sesion.EmpresaId, sesion.UsuarioId, id, cancelacion);
        if (e is null)
        {
            return Resultado.Fallo<object>(ErroresReportes.NoExiste());
        }

        var denegado = await ModuloAsync(sesion, e, cancelacion);
        return denegado is not null ? Resultado.Fallo<object>(denegado) : Resultado.Correcto<object>(Estado(e));
    }

    public async Task<Resultado<ArchivoParaDescargar>> DescargarAsync(SesionActual sesion, Guid id, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        var e = await repositorio.PorIdDelSolicitanteAsync(sesion.EmpresaId, sesion.UsuarioId, id, cancelacion);
        if (e is null)
        {
            return Resultado.Fallo<ArchivoParaDescargar>(ErroresReportes.NoExiste());
        }

        // El permiso, el alcance y el módulo vigentes al descargar, no los de cuando se pidió.
        var error = await ModuloAsync(sesion, e, cancelacion) ?? await AutorizarAsync(sesion, e, cancelacion);
        if (error is not null)
        {
            return Resultado.Fallo<ArchivoParaDescargar>(error);
        }

        if (e.Estado == Exportacion.Caducada || (e.Estado == Exportacion.Lista && e.VenceEn <= reloj.Ahora))
        {
            return Resultado.Fallo<ArchivoParaDescargar>(ErroresReportes.ExportacionCaducada());
        }

        if (e.Estado != Exportacion.Lista || e.ArchivoId is null)
        {
            return Resultado.Fallo<ArchivoParaDescargar>(ErroresReportes.ExportacionNoLista());
        }

        var flujo = await archivos.AbrirAsync(sesion.EmpresaId, e.ArchivoId.Value, cancelacion);
        if (flujo is null)
        {
            return Resultado.Fallo<ArchivoParaDescargar>(ErroresReportes.ExportacionCaducada());
        }

        _ = await operacion.EjecutarAsync(
            async ct =>
            {
                await registro.BitacoraAsync(e.Id, "descargar", e.Reporte, e.Filtros, e.Formato, e.Filas, ct);
                return Resultado.Correcto();
            },
            cancelacion);
        return Resultado.Correcto(new ArchivoParaDescargar(flujo, e.Nombre ?? $"{e.Reporte}.{e.Formato}", e.Formato == "pdf" ? "application/pdf" : "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet"));
    }

    private async Task<ErrorRegla?> ModuloAsync(SesionActual sesion, Exportacion e, CancellationToken cancelacion)
    {
        var d = ejecutores.FirstOrDefault(x => x.Definicion.Clave == e.Reporte)?.Definicion;
        return d is not null && !await modulos.EstaHabilitadoAsync(d.Modulo, sesion, cancelacion) ? ErroresReportes.ModuloDeshabilitado() : null;
    }

    /// <summary>
    /// Un archivo general exige el permiso general vigente; uno propio, el general o el propio y que sea de la misma persona. De toda la empresa exige además el alcance de empresa vigente, y de una
    /// sucursal, el permiso sobre esa sucursal. Si el archivo lleva costo, <c>cat.costo.consultar</c> en todas las sucursales que contiene.
    /// </summary>
    private async Task<ErrorRegla?> AutorizarAsync(SesionActual sesion, Exportacion e, CancellationToken cancelacion)
    {
        var d = ejecutores.FirstOrDefault(x => x.Definicion.Clave == e.Reporte)?.Definicion;
        if (d is null)
        {
            return ErroresReportes.PermisoDenegado();
        }

        var concedidos = await permisos.DeLaSesionAsync(cancelacion);
        var general = concedidos.Tiene(d.PermisoGeneral);
        var propio = d.PermisoPropio is not null && concedidos.Tiene(d.PermisoPropio);
        var puede = e.SoloUsuarioId is null ? general : (general || propio) && e.SoloUsuarioId == sesion.UsuarioId;
        if (!puede)
        {
            return ErroresReportes.PermisoDenegado();
        }

        var sucursales = await alcances.SucursalesConPermisoAsync(sesion.UsuarioId, sesion.EmpresaId, general ? d.PermisoGeneral : d.PermisoPropio!, cancelacion);
        if (e.Alcance == "empresa")
        {
            // Debe conservar el permiso general en todas las sucursales con las que se generó; las que tenga de más no estorban. Sin lista guardada, se niega.
            var generadas = e.Sucursales is null ? [] : JsonSerializer.Deserialize<List<Guid>>(e.Sucursales) ?? [];
            return !general || generadas.Count == 0 || !generadas.All(sucursales.Contains) ? ErroresReportes.AlcanceNoPermitido() : await CostoAsync(sesion, e, generadas, cancelacion);
        }

        return sucursales.Contains(e.SucursalId) ? await CostoAsync(sesion, e, [e.SucursalId], cancelacion) : ErroresReportes.PermisoDenegado();
    }

    /// <summary>Un archivo con costo exige <c>cat.costo.consultar</c> hoy en las sucursales que contiene, no en la de la sesión desde la que se descarga.</summary>
    private async Task<ErrorRegla?> CostoAsync(SesionActual sesion, Exportacion e, IReadOnlyList<Guid> contenidas, CancellationToken cancelacion) =>
        !e.ConCosto || await CostoDeReporte.EnTodasAsync(alcances, sesion.UsuarioId, sesion.EmpresaId, contenidas, cancelacion) ? null : ErroresReportes.PermisoDenegado();

    private object Estado(Exportacion e)
    {
        var d = ejecutores.FirstOrDefault(x => x.Definicion.Clave == e.Reporte)?.Definicion;
        var filtros = JsonSerializer.Deserialize<Dictionary<string, string>>(e.Filtros) ?? [];
        var estado = e.Estado == Exportacion.Lista && e.VenceEn <= reloj.Ahora ? Exportacion.Caducada : e.Estado;
        return new
        {
            id = e.Id,
            reporte = e.Reporte,
            titulo = d?.Titulo ?? e.Reporte,
            filtros,
            formato = e.Formato,
            estado,
            filas = e.Filas,
            solicitadoEn = e.SolicitadoEn,
            terminadoEn = e.TerminadoEn,
            venceEn = e.VenceEn,
            error = e.ErrorCodigo is null ? null : new { codigo = e.ErrorCodigo, mensaje = MensajeDe(e.ErrorCodigo) },
        };
    }

    private static string MensajeDe(string codigo) => codigo switch
    {
        ErroresReportes.CodigoDemasiadasFilas => "El reporte tiene más filas de las que admite una exportación.",
        ErroresReportes.CodigoUsuarioInactivo => "La persona que pidió la exportación ya no está activa.",
        ErroresReportes.CodigoModuloDeshabilitado => "El módulo de este reporte no está habilitado.",
        ErroresReportes.CodigoPermisoPerdido => "La persona perdió el permiso o la sucursal del reporte antes de generarlo.",
        ErroresReportes.CodigoIntentosAgotados => "No se pudo generar el archivo después de varios intentos.",
        _ => "No se pudo generar el archivo.",
    };
}
