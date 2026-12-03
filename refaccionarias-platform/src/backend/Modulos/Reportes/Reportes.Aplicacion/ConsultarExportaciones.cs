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
    IEnumerable<IEjecutorDeReporte> ejecutores, RepositorioDeExportaciones repositorio, IPermisos permisos, IArchivosGenerados archivos, IConexionOperacion operacion, RegistroDeExportaciones registro, IReloj reloj)
{
    private const string CostoConsultar = "cat.costo.consultar";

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
        return e is null ? Resultado.Fallo<object>(ErroresReportes.NoExiste()) : Resultado.Correcto<object>(Estado(e));
    }

    public async Task<Resultado<ArchivoParaDescargar>> DescargarAsync(SesionActual sesion, Guid id, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        var e = await repositorio.PorIdDelSolicitanteAsync(sesion.EmpresaId, sesion.UsuarioId, id, cancelacion);
        if (e is null)
        {
            return Resultado.Fallo<ArchivoParaDescargar>(ErroresReportes.NoExiste());
        }

        if (e.Estado == Exportacion.Caducada || (e.Estado == Exportacion.Lista && e.VenceEn <= reloj.Ahora))
        {
            return Resultado.Fallo<ArchivoParaDescargar>(ErroresReportes.ExportacionCaducada());
        }

        if (e.Estado != Exportacion.Lista || e.ArchivoId is null)
        {
            return Resultado.Fallo<ArchivoParaDescargar>(ErroresReportes.ExportacionNoLista());
        }

        // El permiso vigente al descargar, no el de cuando se pidió.
        var concedidos = await permisos.DeLaSesionAsync(cancelacion);
        var definicion = ejecutores.FirstOrDefault(x => x.Definicion.Clave == e.Reporte)?.Definicion;
        var puede = definicion is not null && (concedidos.Tiene(definicion.PermisoGeneral) || (definicion.PermisoPropio is not null && concedidos.Tiene(definicion.PermisoPropio)));
        if (!puede || (e.ConCosto && !concedidos.Tiene(CostoConsultar)))
        {
            return Resultado.Fallo<ArchivoParaDescargar>(ErroresReportes.PermisoDenegado());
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
        ErroresReportes.CodigoIntentosAgotados => "No se pudo generar el archivo después de varios intentos.",
        _ => "No se pudo generar el archivo.",
    };
}
