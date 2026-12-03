using System.Globalization;
using Plataforma.Compartido;
using Plataforma.Core.Contratos;
using Plataforma.Reportes.Dominio;

namespace Plataforma.Reportes.Aplicacion;

public sealed record ArchivoGenerado(int Filas, string Nombre, string TipoDeContenido);

/// <summary>
/// Genera el archivo de un reporte (hoja de cálculo o PDF) con lo mismo que la pantalla: el mismo ejecutor, alcance, filtros, orden, columnas y totales (SPEC-REP-001 §6.1 punto 4). Lo corren la
/// petición en línea y la tarea en segundo plano, sin leer la sesión. Se escribe por partes de <see cref="FilasPorParte"/> filas.
/// </summary>
public sealed class GeneradorDeArchivoDeReporte(EjecucionDeReportes ejecucion, IUsuarios usuarios, ISucursales sucursales, IReloj reloj)
{
    public const int FilasPorParte = 2000;

    private static readonly HashSet<string> ParametrosDeControl = new(["desde", "hasta", "formato", "pagina", "tamano", "orden", "agrupar", "alcance", "empresaId", "sucursalId"], StringComparer.Ordinal);

    public async Task<Resultado<ArchivoGenerado>> GenerarAsync(ConsultaPreparada p, string formato, int filasMaximas, Guid solicitanteId, Stream destino, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(p);
        ArgumentNullException.ThrowIfNull(destino);
        var d = p.Ejecutor.Definicion;
        var sesion = p.Contexto.Sesion;
        var sucursal = await sucursales.ConsultarAsync(sesion.EmpresaId, sesion.SucursalId, cancelacion);
        var codigo = sucursal?.Codigo ?? "S";
        var periodo = p.Contexto.Periodo;
        var zona = periodo?.Zona ?? "UTC";
        var solicitante = (await usuarios.ObtenerAsync([solicitanteId], cancelacion)).GetValueOrDefault(solicitanteId)?.Nombre ?? string.Empty;
        var filtros = await FiltrosEnPalabrasAsync(p, cancelacion);
        var ahora = reloj.Ahora;

        await using IEscritorDeArchivo escritor = formato == "pdf" ? new EscritorDePdf(destino) : new EscritorDeHoja(destino);
        ErrorRegla? error = null;
        var filas = 0;
        List<TotalParaArchivo> totales = [];
        IReadOnlyList<AvisoDeReporte> avisos = [];
        var recorrido = await ejecucion.RecorrerAsync(
            p.Ejecutor, p.Contexto, p.AlcanceDeEmpresa, p.Sucursales, p.OrdenPedido, FilasPorParte,
            r =>
            {
                if (r.Total > filasMaximas)
                {
                    error = ErroresReportes.DemasiadasFilas(r.Total, filasMaximas);
                    return Task.FromResult(false);
                }

                filas = r.Total;
                avisos = r.Avisos;
                totales = [.. r.Totales.Select(t => TotalDe(d, p.Contexto.Agrupar, r.Columnas, t.Key, t.Value))];
                var encabezado = new EncabezadoDeArchivo(string.Empty, sucursal?.Nombre ?? string.Empty, d.Titulo, periodo is null ? "Al momento" : $"{periodo.Desde:yyyy-MM-dd} a {periodo.Hasta:yyyy-MM-dd}", filtros, solicitante, ahora, zona);
                escritor.Iniciar(encabezado, r.Columnas);
                return Task.FromResult(true);
            },
            partes =>
            {
                escritor.Filas(partes);
                return Task.CompletedTask;
            },
            cancelacion);
        if (!recorrido.EsCorrecto)
        {
            return Resultado.Fallo<ArchivoGenerado>(recorrido.Error!);
        }

        if (error is not null)
        {
            return Resultado.Fallo<ArchivoGenerado>(error);
        }

        escritor.Terminar(totales, avisos);
        var nombre = periodo is null
            ? $"{d.Clave}_{codigo}_{ahora.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}.{escritor.Extension}"
            : $"{d.Clave}_{codigo}_{periodo.Desde:yyyy-MM-dd}_{periodo.Hasta:yyyy-MM-dd}.{escritor.Extension}";
        return Resultado.Correcto(new ArchivoGenerado(filas, nombre, escritor.TipoDeContenido));
    }

    private static TotalParaArchivo TotalDe(DefinicionDeReporte d, string? agrupar, IReadOnlyList<ColumnaDeReporte> columnas, string clave, object? valor)
    {
        if (columnas.FirstOrDefault(c => c.Clave == clave) is { } c)
        {
            return new TotalParaArchivo(clave, c.Titulo, c.Tipo, valor);
        }

        var declarado = d.TotalesDeclarados.FirstOrDefault(t => t.Clave == clave);
        return new TotalParaArchivo(clave, declarado?.Titulo ?? clave, declarado?.Tipo ?? "texto", valor);
    }

    /// <summary>Los filtros del reporte con su título y, si son personas, su nombre.</summary>
    private async Task<IReadOnlyList<(string Nombre, string Valor)>> FiltrosEnPalabrasAsync(ConsultaPreparada p, CancellationToken cancelacion)
    {
        var d = p.Ejecutor.Definicion;
        var parametros = p.Contexto.Parametros;
        var ids = parametros.Where(x => !ParametrosDeControl.Contains(x.Key) && Guid.TryParse(x.Value, out _)).Select(x => Guid.Parse(x.Value)).ToList();
        var personas = ids.Count == 0 ? new Dictionary<Guid, UsuarioResumen>() : await usuarios.ObtenerAsync(ids, cancelacion);
        var lista = new List<(string, string)>();
        if (parametros.TryGetValue("agrupar", out var a) && a.Length > 0)
        {
            lista.Add(("Agrupar por", a));
        }

        if (p.AlcanceDeEmpresa)
        {
            lista.Add(("Alcance", "todas las sucursales"));
        }

        foreach (var (clave, valor) in parametros.Where(x => !ParametrosDeControl.Contains(x.Key) && x.Value.Length > 0).OrderBy(x => x.Key, StringComparer.Ordinal))
        {
            var titulo = d.Filtros.FirstOrDefault(f => f.Clave == clave)?.Titulo ?? clave;
            lista.Add((titulo, Guid.TryParse(valor, out var g) && personas.TryGetValue(g, out var u) ? u.Nombre : valor));
        }

        return lista;
    }
}
