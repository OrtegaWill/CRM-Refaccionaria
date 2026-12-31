using System.Globalization;
using System.Text.Json;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;
using Plataforma.Reportes.Contratos;
using Plataforma.Reportes.Dominio;

namespace Plataforma.Reportes.Aplicacion;

/// <summary>
/// Lo que pide la lista del administrador (IT-892), ya leído de la petición: fechas de calendario, quién la pidió, la sucursal, el estado y el reporte. Todos son opcionales; empresa y sucursales
/// permitidas nunca vienen aquí (BR-CORE-001, BR-CORE-002).
/// </summary>
public sealed record ConsultaDeExportaciones(DateOnly? Desde, DateOnly? Hasta, Guid? SolicitoId, Guid? SucursalId, string? Estado, string? Reporte)
{
    /// <summary>Un periodo de más días que este es ilegible: la pantalla pide 31 por omisión y nunca más de un año.</summary>
    public const int DiasMaximos = 366;

    public static readonly IReadOnlySet<string> Estados = new HashSet<string>(StringComparer.Ordinal)
    {
        Exportacion.Pendiente, Exportacion.Procesando, Exportacion.Lista, Exportacion.Fallida, Exportacion.Caducada,
    };

    /// <summary>
    /// Lee los parámetros permitidos. Uno vacío cuenta como ausente («Todos»). Una fecha que no es <c>yyyy-MM-dd</c>, un identificador ilegible, un estado o un reporte desconocidos, una sola fecha
    /// del par, «desde» posterior a «hasta» o más de <see cref="DiasMaximos"/> días hacen la petición ilegible (400).
    /// </summary>
    public static bool TryLeer(IReadOnlyDictionary<string, string> parametros, out ConsultaDeExportaciones consulta)
    {
        ArgumentNullException.ThrowIfNull(parametros);
        consulta = new ConsultaDeExportaciones(null, null, null, null, null, null);
        string? Valor(string clave) => parametros.TryGetValue(clave, out var v) && v.Length > 0 ? v : null;

        DateOnly? desde = null;
        DateOnly? hasta = null;
        if (Valor("desde") is { } d)
        {
            if (!DateOnly.TryParseExact(d, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var f))
            {
                return false;
            }

            desde = f;
        }

        if (Valor("hasta") is { } h)
        {
            if (!DateOnly.TryParseExact(h, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var f))
            {
                return false;
            }

            hasta = f;
        }

        if (desde.HasValue != hasta.HasValue || (desde is { } i && hasta is { } j && (i > j || j.DayNumber - i.DayNumber + 1 > DiasMaximos)))
        {
            return false;
        }

        Guid? usuario = null;
        if (Valor("usuario") is { } u)
        {
            if (!Guid.TryParse(u, out var g))
            {
                return false;
            }

            usuario = g;
        }

        Guid? sucursal = null;
        if (Valor("sucursal") is { } s)
        {
            if (!Guid.TryParse(s, out var g))
            {
                return false;
            }

            sucursal = g;
        }

        var estado = Valor("estado");
        if (estado is not null && !Estados.Contains(estado))
        {
            return false;
        }

        var reporte = Valor("reporte");
        if (reporte is not null && (reporte.Length > 60 || !reporte.All(c => c is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '-')))
        {
            return false;
        }

        consulta = new ConsultaDeExportaciones(desde, hasta, usuario, sucursal, estado, reporte);
        return true;
    }

    /// <summary>Lo que queda en la bitácora: solo los filtros que se usaron.</summary>
    public string ParaBitacora(int pagina, int tamano)
    {
        var d = new Dictionary<string, string>(StringComparer.Ordinal);
        if (Desde is { } desde && Hasta is { } hasta)
        {
            d["desde"] = desde.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            d["hasta"] = hasta.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        }

        if (SolicitoId is { } u)
        {
            d["usuario"] = u.ToString();
        }

        if (SucursalId is { } s)
        {
            d["sucursal"] = s.ToString();
        }

        if (Estado is not null)
        {
            d["estado"] = Estado;
        }

        if (Reporte is not null)
        {
            d["reporte"] = Reporte;
        }

        d["pagina"] = pagina.ToString(CultureInfo.InvariantCulture);
        d["tamano"] = tamano.ToString(CultureInfo.InvariantCulture);
        return RepositorioDeExportaciones.Json(d);
    }
}

/// <summary>
/// Mis exportaciones, su estado y la descarga (SPEC-REP-001 §6.1 punto 4). Solo las ve quien las pidió y en su empresa: cualquier otra persona, también una administradora, recibe 404. Al descargar se
/// comprueba <b>de nuevo</b> el permiso del reporte y, si el archivo lleva costo, <c>cat.costo.consultar</c>: quien lo perdió recibe 403. El archivo no se publica por <c>GET /core/archivos/{id}</c>.
/// Aparte, <see cref="ListarDeLaEmpresaAsync"/> es la lista del administrador (IT-892): solo metadatos, sin filtros guardados ni archivo.
/// </summary>
public sealed class ConsultarExportaciones(
    IEnumerable<IEjecutorDeReporte> ejecutores, RepositorioDeExportaciones repositorio, IPermisos permisos, IAlcanceDeConsulta alcances, IModulosHabilitados modulos, IArchivosGenerados archivos, IConexionOperacion operacion, RegistroDeExportaciones registro, IReloj reloj,
    IPeriodosDeReporte periodos, IGeneradorIdentificador identificadores)
{
    public async Task<Resultado<object>> ListarAsync(SesionActual sesion, int pagina, int tamano, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        var filas = await repositorio.DelSolicitanteAsync(sesion.EmpresaId, sesion.UsuarioId, new ParametrosDePagina(Math.Max(pagina, 1), tamano).Saltar, tamano, cancelacion);
        var total = await repositorio.ContarDelSolicitanteAsync(sesion.EmpresaId, sesion.UsuarioId, cancelacion);
        return Resultado.Correcto<object>(new { datos = filas.Select(Estado).ToList(), pagina, tamano, total });
    }

    /// <summary>
    /// Administración > Exportaciones (IT-892; SPEC-REP-001 §6.1 punto 4): las de toda la empresa de la sesión, solo en las sucursales donde quien consulta tiene
    /// <c>rep.exportaciones.administrar</c>. Sin el permiso en ninguna, 403; una sucursal pedida fuera de esas, 403 <c>rep.alcance.no_permitido</c>. Las fechas son días de calendario en la zona de
    /// la sucursal de la sesión. Solo se ve: no hay descarga ni se devuelven los filtros guardados. Cada consulta queda en la bitácora con sus filtros, sin filas.
    /// </summary>
    public async Task<Resultado<object>> ListarDeLaEmpresaAsync(SesionActual sesion, ConsultaDeExportaciones consulta, int pagina, int tamano, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(consulta);
        var permitidas = await alcances.SucursalesConPermisoAsync(sesion.UsuarioId, sesion.EmpresaId, PermisosDeReportes.ExportacionesAdministrar, cancelacion);
        if (permitidas.Count == 0)
        {
            return Resultado.Fallo<object>(ErroresReportes.PermisoDenegado());
        }

        if (consulta.SucursalId is { } pedida && !permitidas.Contains(pedida))
        {
            return Resultado.Fallo<object>(ErroresReportes.AlcanceNoPermitido());
        }

        DateTimeOffset? inicio = null;
        DateTimeOffset? fin = null;
        if (consulta.Desde is { } desde && consulta.Hasta is { } hasta)
        {
            var periodo = await periodos.ResolverAsync(sesion.EmpresaId, sesion.SucursalId, desde, hasta, cancelacion);
            inicio = periodo.Inicio;
            fin = periodo.FinExcluido;
        }

        var filtros = new FiltrosDeExportaciones(inicio, fin, consulta.SolicitoId, consulta.SucursalId, consulta.Estado, consulta.Reporte);
        var ahora = reloj.Ahora;
        var filas = await repositorio.DeLaEmpresaAsync(sesion.EmpresaId, permitidas, filtros, ahora, new ParametrosDePagina(Math.Max(pagina, 1), tamano).Saltar, tamano, cancelacion);
        var total = await repositorio.ContarDeLaEmpresaAsync(sesion.EmpresaId, permitidas, filtros, ahora, cancelacion);
        // Sin registro no hay lista: si la bitácora falla (lanza o la operación devuelve un fallo), la consulta falla y no se entrega ninguna fila (BR-CORE-003).
        var registrada = await operacion.EjecutarAsync(
            async ct =>
            {
                await registro.ConsultaAsync(identificadores.Nuevo(), consulta.ParaBitacora(pagina, tamano), total, ct);
                return Resultado.Correcto();
            },
            cancelacion);
        if (!registrada.EsCorrecto)
        {
            return Resultado.Fallo<object>(registrada.Error!);
        }

        return Resultado.Correcto<object>(new { datos = filas.Select(FilaDeAdministracion).ToList(), pagina, tamano, total });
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

    /// <summary>Una lista vencida ya es caducada, aunque el procesador todavía no la haya pasado.</summary>
    private string EstadoVigente(Exportacion e) => e.Estado == Exportacion.Lista && e.VenceEn <= reloj.Ahora ? Exportacion.Caducada : e.Estado;

    /// <summary>Una fila de la lista del administrador: solo metadatos. Sin filtros, sin archivo y sin error detallado; los nombres de persona y sucursal los pone la pantalla.</summary>
    private object FilaDeAdministracion(Exportacion e)
    {
        var d = ejecutores.FirstOrDefault(x => x.Definicion.Clave == e.Reporte)?.Definicion;
        return new
        {
            id = e.Id,
            reporte = e.Reporte,
            titulo = d?.Titulo ?? e.Reporte,
            formato = e.Formato,
            estado = EstadoVigente(e),
            filas = e.Filas,
            solicitadoEn = e.SolicitadoEn,
            terminadoEn = e.TerminadoEn,
            venceEn = e.VenceEn,
            solicitoId = e.SolicitoId,
            sucursalId = e.SucursalId,
            alcance = e.Alcance,
        };
    }

    private object Estado(Exportacion e)
    {
        var d = ejecutores.FirstOrDefault(x => x.Definicion.Clave == e.Reporte)?.Definicion;
        var filtros = JsonSerializer.Deserialize<Dictionary<string, string>>(e.Filtros) ?? [];
        var estado = EstadoVigente(e);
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
