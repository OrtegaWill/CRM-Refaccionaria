using Plataforma.Compartido;

namespace Plataforma.Reportes.Dominio;

/// <summary>Todos los códigos de error de REP en un solo archivo (SPEC-REP-001 §6.1 punto 1).</summary>
public static class ErroresReportes
{
    public const string CodigoDatosInvalidos = "core.datos_invalidos";
    public const string CodigoNoExiste = "core.no_existe";
    public const string CodigoPermisoDenegado = "core.permiso.denegado";
    public const string CodigoModuloDeshabilitado = "core.modulo.deshabilitado";
    public const string CodigoAlcanceNoPermitido = "rep.alcance.no_permitido";
    public const string CodigoPeriodoRequerido = "rep.periodo.requerido";
    public const string CodigoPeriodoInvertido = "rep.periodo.invertido";
    public const string CodigoPeriodoExcedeMaximo = "rep.periodo.excede_maximo";
    public const string CodigoConsultaDemasiadoAmplia = "rep.consulta.demasiado_amplia";
    public const string CodigoMonedaMezclada = "rep.moneda.mezclada";
    public const string CodigoAntiguedadSinRangos = "rep.antiguedad.sin_rangos";

    public const string CodigoAlcanceDemasiadasFilas = "rep.alcance.demasiadas_filas";
    public const string CodigoDemasiadasFilas = "rep.exportacion.demasiadas_filas";
    public const string CodigoDemasiadasEnCurso = "rep.exportacion.demasiadas_en_curso";
    public const string CodigoExportacionNoLista = "rep.exportacion.no_lista";
    public const string CodigoExportacionCaducada = "rep.exportacion.caducada";
    public const string CodigoUsuarioInactivo = "rep.exportacion.usuario_inactivo";
    public const string CodigoIntentosAgotados = "rep.exportacion.intentos_agotados";
    public const string CodigoPermisoPerdido = "rep.exportacion.permiso_perdido";
    public const string CodigoErrorInterno = "rep.exportacion.error_interno";

    public static ErrorRegla DemasiadasFilas(int filas, int maximo) =>
        new(CodigoDemasiadasFilas, $"El reporte tiene {filas} filas y el máximo de una exportación es {maximo}. Acote el filtro.", null) { Datos = new Dictionary<string, object?> { ["filas"] = filas, ["maximo"] = maximo } };

    /// <summary>Con <c>alcance=empresa</c> las sucursales se juntan en memoria para ordenarlas entre sí: más de <paramref name="maximo"/> filas en total no se juntan.</summary>
    public static ErrorRegla AlcanceDemasiadasFilas(long filas, int maximo) =>
        new(CodigoAlcanceDemasiadasFilas, $"Con todas las sucursales el reporte tiene {filas} filas y el máximo es {maximo}. Acote el periodo o el filtro, o consulte una sucursal.", null) { Datos = new Dictionary<string, object?> { ["filas"] = filas, ["maximo"] = maximo } };

    public static ErrorRegla DemasiadasEnCurso(int maximo) => new(CodigoDemasiadasEnCurso, $"Ya tiene {maximo} exportaciones en curso. Espere a que termine alguna.");

    public static ErrorRegla ExportacionNoLista() => new(CodigoExportacionNoLista, "La exportación todavía no está lista.");

    public static ErrorRegla ExportacionCaducada() => new(CodigoExportacionCaducada, "La exportación caducó. Vuelva a pedirla.");

    public static ErrorRegla PermisoDenegado() => new(CodigoPermisoDenegado, "No tiene permiso para este reporte.");

    public static ErrorRegla NoExiste() => new(CodigoNoExiste, "El reporte o un dato del filtro no existe.");

    public static ErrorRegla ModuloDeshabilitado() => new(CodigoModuloDeshabilitado, "El módulo de este reporte no está habilitado.");

    public static ErrorRegla AlcanceNoPermitido() => new(CodigoAlcanceNoPermitido, "No tiene asignación de empresa para consultar varias sucursales.");

    public static ErrorRegla PeriodoRequerido(string campo) => new(CodigoPeriodoRequerido, $"Falta la fecha «{campo}» del periodo.");

    public static ErrorRegla PeriodoInvertido() => new(CodigoPeriodoInvertido, "La fecha final es anterior a la inicial.");

    public static ErrorRegla PeriodoExcedeMaximo(int maximoDias, bool exportable) =>
        new(CodigoPeriodoExcedeMaximo, $"El periodo pasa de {maximoDias} días. Acórtelo{(exportable ? " o expórtelo" : string.Empty)}.", null) { Datos = new Dictionary<string, object?> { ["maximoDias"] = maximoDias, ["exportable"] = exportable } };

    public static ErrorRegla ConsultaDemasiadoAmplia() => new(CodigoConsultaDemasiadoAmplia, "La consulta tardó demasiado. Acote el periodo o exporte el reporte.");

    public static ErrorRegla AntiguedadSinRangos() => new(CodigoAntiguedadSinRangos, "No hay rangos de antigüedad configurados (o no son válidos). Pida al administrador que los defina.");

    public static ErrorRegla MonedaMezclada() => new(CodigoMonedaMezclada, "El filtro contiene más de una moneda y no se suman monedas.");

    public static ErrorRegla DatosInvalidos(string campo, string detalle) => new(CodigoDatosInvalidos, "Un filtro, la agrupación o el orden no son válidos para este reporte.", [new DetalleError(campo, detalle)]);
}
