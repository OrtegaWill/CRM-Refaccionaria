using System.Globalization;
using Plataforma.Compartido;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;
using Plataforma.Reportes.Contratos;
using Plataforma.Reportes.Dominio;

namespace Plataforma.Reportes.Aplicacion;

/// <summary>Un parámetro de la petición que no tiene la forma esperada (fecha, número o identificador ilegible): 400.</summary>
public sealed class PeticionDeReporteMalFormadaException : Exception
{
    public PeticionDeReporteMalFormadaException()
        : base("Fecha, número o identificador ilegible.")
    {
    }
}

/// <summary>Una petición de reporte ya validada: lo que hace falta para ejecutarla en línea, en una exportación o en segundo plano.</summary>
public sealed record ConsultaPreparada(
    IEjecutorDeReporte Ejecutor, ContextoDeEjecucion Contexto, bool AlcanceDeEmpresa, IReadOnlyList<Guid> Sucursales, (string Clave, bool Descendente)? OrdenPedido, int DiasDelPeriodo, bool ConCosto, Guid? SoloUsuarioId);

/// <summary>
/// El costo de un reporte que cubre varias sucursales (SPEC-REP-001 §6.1 punto 3): solo se muestra si la persona tiene <c>cat.costo.consultar</c> en <b>todas</b> las cubiertas; con una sola en la que
/// falte, el reporte completo va sin costo (restrictivo). La pantalla, la descarga y la generación en segundo plano lo preguntan aquí.
/// </summary>
internal static class CostoDeReporte
{
    public const string Permiso = "cat.costo.consultar";

    public static async Task<bool> EnTodasAsync(IAlcanceDeConsulta alcances, Guid usuarioId, Guid empresaId, IReadOnlyList<Guid> sucursales, CancellationToken cancelacion)
    {
        var conPermiso = await alcances.SucursalesConPermisoAsync(usuarioId, empresaId, Permiso, cancelacion);
        return sucursales.Count > 0 && sucursales.All(conPermiso.Contains);
    }
}

/// <summary>
/// Lista y consulta de reportes (SPEC-REP-001 §6.1). Solo lectura (BR-REP-001): la consulta corre completa en una transacción de solo lectura con vista consistente, de modo que filas y
/// totales salen del mismo instante, y se cancela a los 30 segundos. Ninguna ruta acepta empresa ni sucursal: salen de la sesión.
/// </summary>
public sealed class ConsultarReportes(
    IEnumerable<IEjecutorDeReporte> ejecutores,
    IEnumerable<IFuenteDeOpciones> fuentes,
    IPermisos permisos,
    IModulosHabilitados modulos,
    IParametros parametros,
    IPeriodosDeReporte periodos,
    IAlcanceDeConsulta alcances,
    IConfiguracionDeEmpresa empresa,
    EjecucionDeReportes ejecucionComun,
    IZonaDeLaSucursal zona,
    IReloj reloj)
{
    private const string CostoConsultar = CostoDeReporte.Permiso;
    /// <summary>La única lista de formatos: la definición de <c>GET /rep</c>, la validación y la exportación la usan (<see cref="ExportarReportes.EsFormato"/> deja fuera «json»).</summary>
    public static readonly IReadOnlyList<string> Formatos = ["json", "xlsx", "pdf"];
    private static readonly TimeSpan LimiteEnLinea = TimeSpan.FromSeconds(30);

    public async Task<Resultado<object>> ListarAsync(SesionActual sesion, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        var concedidos = await permisos.DeLaSesionAsync(cancelacion);
        var lista = new List<object>();
        foreach (var d in ejecutores.Select(e => e.Definicion).OrderBy(d => d.Grupo, StringComparer.Ordinal).ThenBy(d => d.Clave, StringComparer.Ordinal))
        {
            if (!PuedeAbrir(concedidos, d) || !await modulos.EstaHabilitadoAsync(d.Modulo, sesion, cancelacion))
            {
                continue;
            }

            lista.Add(new
            {
                reporte = d.Clave,
                titulo = d.Titulo,
                grupo = d.Grupo,
                tiempo = d.Tiempo == TiempoDeReporte.Periodo ? "periodo" : "momento",
                filtros = d.Filtros.Select(f => new { clave = f.Clave, titulo = f.Titulo, tipo = f.Tipo, obligatorio = f.Obligatorio, opciones = f.Opciones, conOpciones = fuentes.Any(x => x.Atiende(d, f.Clave)) }),
                agrupaciones = d.Agrupaciones.Count == 0 ? null : d.Agrupaciones,
                totales = d.TotalesPropios.Where(t => !t.EsCosto || concedidos.Tiene(CostoConsultar)).Select(t => new { clave = t.Clave, titulo = t.Titulo, tipo = t.Tipo }),
                formatos = Formatos,
                admiteEmpresa = DefinicionDeReporte.AdmiteEmpresa && concedidos.Tiene(d.PermisoGeneral),
            });
        }

        // La fecha local de la sucursal de la sesión: la pantalla calcula con ella «hoy» y los atajos de periodo, nunca con el reloj de la PC (SPEC-REP-001 §6.1).
        var hoy = await zona.FechaLocalAsync(reloj.Ahora, cancelacion);
        return Resultado.Correcto<object>(new { datos = lista, hoy = hoy.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) });
    }

    private static bool PuedeAbrir(ConjuntoDePermisos concedidos, DefinicionDeReporte d) =>
        concedidos.Tiene(d.PermisoGeneral) || (d.PermisoPropio is not null && concedidos.Tiene(d.PermisoPropio));

    /// <summary>
    /// Valida una petición de reporte (permiso, módulo, alcance, periodo, orden) y arma su ejecución. Para exportar, el periodo admite hasta <c>rep.periodo_maximo_exportacion_dias</c> y no hay página.
    /// Lanza <see cref="PeticionDeReporteMalFormadaException"/> si un parámetro no tiene la forma esperada.
    /// </summary>
    public async Task<Resultado<ConsultaPreparada>> PrepararAsync(SesionActual sesion, string clave, IReadOnlyDictionary<string, string> parametrosDePeticion, bool exportar, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(parametrosDePeticion);
        var ejecutor = ejecutores.FirstOrDefault(e => e.Definicion.Clave == clave);
        if (ejecutor is null)
        {
            return Resultado.Fallo<ConsultaPreparada>(ErroresReportes.NoExiste());
        }

        var d = ejecutor.Definicion;
        var concedidos = await permisos.DeLaSesionAsync(cancelacion);
        var general = concedidos.Tiene(d.PermisoGeneral);
        if (!PuedeAbrir(concedidos, d))
        {
            return Resultado.Fallo<ConsultaPreparada>(ErroresReportes.PermisoDenegado());
        }

        if (!await modulos.EstaHabilitadoAsync(d.Modulo, sesion, cancelacion))
        {
            return Resultado.Fallo<ConsultaPreparada>(ErroresReportes.ModuloDeshabilitado());
        }

        // Alcance propio: el filtro de persona es siempre el usuario de la sesión; pedir el de otra persona es 403.
        Guid? soloUsuario = general ? null : sesion.UsuarioId;
        if (soloUsuario is not null && parametrosDePeticion.TryGetValue("vendedorId", out var pedido) && !(Guid.TryParse(pedido, out var g) && g == sesion.UsuarioId))
        {
            return Resultado.Fallo<ConsultaPreparada>(ErroresReportes.PermisoDenegado());
        }

        var alcanceDeEmpresa = parametrosDePeticion.TryGetValue("alcance", out var alc) && alc == "empresa";
        IReadOnlyList<Guid> sucursales = [sesion.SucursalId];
        if (alcanceDeEmpresa)
        {
            sucursales = await alcances.SucursalesConPermisoAsync(sesion.UsuarioId, sesion.EmpresaId, general ? d.PermisoGeneral : d.PermisoPropio!, cancelacion);
            if (sucursales.Count == 0 || !general)
            {
                return Resultado.Fallo<ConsultaPreparada>(ErroresReportes.AlcanceNoPermitido());
            }
        }

        var agrupar = d.Agrupaciones.Count == 0 ? null : (parametrosDePeticion.TryGetValue("agrupar", out var a) && a.Length > 0 ? a : d.AgrupacionPorOmision);
        if (agrupar is not null && !d.Agrupaciones.Contains(agrupar, StringComparer.Ordinal))
        {
            return Resultado.Fallo<ConsultaPreparada>(ErroresReportes.DatosInvalidos("agrupar", "La agrupación no existe en este reporte."));
        }

        // De una sola sucursal, la de la sesión, valen los permisos de la sesión; de toda la empresa, el costo se evalúa en cada sucursal cubierta.
        var conCosto = alcanceDeEmpresa
            ? await CostoDeReporte.EnTodasAsync(alcances, sesion.UsuarioId, sesion.EmpresaId, sucursales, cancelacion)
            : concedidos.Tiene(CostoConsultar);
        var columnas = d.ColumnasDe(agrupar).Where(c => !c.EsCosto || conCosto).ToList();
        var ordenables = columnas.Where(c => c.Tipo != "persona" && c.Clave != "caja" && !c.SinOrden).Select(c => c.Clave).ToList();
        var orden = ReglasDeReporte.ValidarOrden(parametrosDePeticion.GetValueOrDefault("orden"), d.OrdenDe(agrupar), ordenables);
        if (!orden.EsCorrecto)
        {
            return Resultado.Fallo<ConsultaPreparada>(orden.Error!);
        }

        var pagina = Entero(parametrosDePeticion, "pagina", 1);
        var tamano = Entero(parametrosDePeticion, "tamano", ReglasDeReporte.TamanoPorOmision);
        if (pagina < 1 || tamano < 1)
        {
            throw new PeticionDeReporteMalFormadaException();
        }

        tamano = Math.Min(tamano, ReglasDeReporte.TamanoMaximo);

        PeriodoDeReporte? periodo = null;
        if (d.Tiempo == TiempoDeReporte.Periodo)
        {
            var maximo = await ParametroAsync(ParametrosDeReportes.PeriodoMaximoDias, 93, cancelacion);
            var maximoExportacion = await ParametroAsync(ParametrosDeReportes.PeriodoMaximoExportacionDias, 1100, cancelacion);
            var fechas = ReglasDeReporte.ValidarPeriodo(Fecha(parametrosDePeticion, "desde"), Fecha(parametrosDePeticion, "hasta"), exportar ? maximoExportacion : maximo, maximoExportacion);
            if (!fechas.EsCorrecto)
            {
                return Resultado.Fallo<ConsultaPreparada>(fechas.Error!);
            }

            periodo = await periodos.ResolverAsync(sesion.EmpresaId, sesion.SucursalId, fechas.Valor.Desde, fechas.Valor.Hasta, cancelacion);
        }

        var alcance = new AlcanceDeReporte(sesion.EmpresaId, sucursales, soloUsuario, conCosto);
        var paginaPedida = new PaginaDeReporte(new ParametrosDePagina(Math.Max(pagina, 1), tamano).Saltar, tamano, orden.Valor.Descendente ? "-" + orden.Valor.Clave : orden.Valor.Clave);
        var permisosDelContexto = concedidos.Concedidos.Select(x => x.Permiso).ToHashSet(StringComparer.Ordinal);
        if (!conCosto)
        {
            _ = permisosDelContexto.Remove(CostoConsultar);
        }

        var contexto = new ContextoDeEjecucion(d, sesion, alcance, periodo, agrupar, parametrosDePeticion, paginaPedida) { Permisos = permisosDelContexto };
        var dias = periodo is null ? 0 : (int)(periodo.Hasta.DayNumber - periodo.Desde.DayNumber) + 1;
        return Resultado.Correcto(new ConsultaPreparada(ejecutor, contexto, alcanceDeEmpresa, sucursales, string.IsNullOrEmpty(parametrosDePeticion.GetValueOrDefault("orden")) ? null : orden.Valor, dias, conCosto, soloUsuario));
    }

    /// <summary>Ejecuta un reporte. Lanza <see cref="PeticionDeReporteMalFormadaException"/> si un parámetro no tiene la forma esperada.</summary>
    public async Task<Resultado<object>> ConsultarAsync(SesionActual sesion, string clave, IReadOnlyDictionary<string, string> parametrosDePeticion, CancellationToken cancelacion)
    {
        var preparada = await PrepararAsync(sesion, clave, parametrosDePeticion, false, cancelacion);
        if (!preparada.EsCorrecto)
        {
            return Resultado.Fallo<object>(preparada.Error!);
        }

        var (ejecutor, contexto, alcanceDeEmpresa, sucursales, ordenPedido, _, conCosto, _) = preparada.Valor;
        var d = ejecutor.Definicion;
        var periodo = contexto.Periodo;
        var agrupar = contexto.Agrupar;
        var pagina = Entero(parametrosDePeticion, "pagina", 1); // La pedida: recalcularla desde Saltar no vale cuando está topado.
        var tamano = contexto.Pagina.Tomar;
        using var limite = CancellationTokenSource.CreateLinkedTokenSource(cancelacion);
        limite.CancelAfter(LimiteEnLinea);
        Resultado<ResultadoDeEjecucion> ejecucion;
        try
        {
            ejecucion = await ejecucionComun.EjecutarEnLineaAsync(ejecutor, contexto, alcanceDeEmpresa, sucursales, ordenPedido, limite.Token);
        }
        catch (OperationCanceledException) when (!cancelacion.IsCancellationRequested)
        {
            return Resultado.Fallo<object>(ErroresReportes.ConsultaDemasiadoAmplia());
        }

        if (!ejecucion.EsCorrecto)
        {
            return Resultado.Fallo<object>(ejecucion.Error!);
        }

        var r = conCosto ? ejecucion.Valor : EjecucionDeReportes.SinCosto(d, ejecucion.Valor);
        return Resultado.Correcto<object>(new Dictionary<string, object?>
        {
            ["reporte"] = d.Clave,
            ["periodo"] = periodo is null ? null : new { desde = periodo.Desde, hasta = periodo.Hasta, zona = periodo.Zona },
            ["alcance"] = alcanceDeEmpresa ? "empresa" : "sucursal",
            ["generadoEn"] = reloj.Ahora,
            ["moneda"] = await empresa.MonedaAsync(sesion.EmpresaId, cancelacion),
            ["agrupar"] = agrupar,
            ["columnas"] = r.Columnas.Select(c => new { clave = c.Clave, titulo = c.Titulo, tipo = c.Tipo }),
            ["datos"] = r.Datos,
            ["totales"] = r.Totales,
            ["avisos"] = r.Avisos,
            ["pagina"] = pagina,
            ["tamano"] = tamano,
            ["total"] = r.Total,
        });
    }

    private async Task<int> ParametroAsync(string codigo, int omision, CancellationToken cancelacion)
    {
        var r = await parametros.ObtenerAsync(codigo, cancelacion);
        return r.EsCorrecto ? r.Valor.Entero : omision;
    }

    public static Dictionary<string, object?> JuntarTotales(DefinicionDeReporte d, IEnumerable<IReadOnlyDictionary<string, object?>> porSucursal) => EjecucionDeReportes.JuntarTotales(d, porSucursal);

    public static int Entero(IReadOnlyDictionary<string, string> p, string clave, int omision) =>
        p.TryGetValue(clave, out var v) && v.Length > 0 ? (int.TryParse(v, NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? n : throw new PeticionDeReporteMalFormadaException()) : omision;

    public static DateOnly? Fecha(IReadOnlyDictionary<string, string> p, string clave) =>
        p.TryGetValue(clave, out var v) && v.Length > 0
            ? (DateOnly.TryParseExact(v, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var f) ? f : throw new PeticionDeReporteMalFormadaException())
            : null;
}
