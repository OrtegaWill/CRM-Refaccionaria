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
public sealed class GeneradorDeArchivoDeReporte(
    EjecucionDeReportes ejecucion, IUsuarios usuarios, ISucursales sucursales, IDatosDelComprobante comprobante, IEnumerable<IFuenteDeOpciones> fuentes, IPeriodosDeReporte periodos, IReloj reloj)
{
    /// <summary>Cada parte de un reporte que pagina en el módulo dueño salta filas y recalcula los totales: pocas partes grandes (IT-079, 200,000 filas: de 134 s a 18 s con +219 MB retenidos).</summary>
    public const int FilasPorParte = 20_000;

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
        var solicitante = (await usuarios.ObtenerAsync([solicitanteId], cancelacion)).GetValueOrDefault(solicitanteId)?.Nombre ?? string.Empty;
        var filtros = await FiltrosEnPalabrasAsync(p, cancelacion);
        var negocio = await comprobante.ObtenerAsync(sesion.EmpresaId, sesion.SucursalId, cancelacion);
        var ahora = reloj.Ahora;
        // Un reporte «al momento» no lleva periodo: la zona se resuelve con la empresa y la sucursal de la ejecución (también en segundo plano). La fecha solo sirve para pedirla.
        var dia = DateOnly.FromDateTime(ahora.UtcDateTime);
        var zona = (periodo ?? await periodos.ResolverAsync(sesion.EmpresaId, sesion.SucursalId, dia, dia, cancelacion)).Zona;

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
                var encabezado = new EncabezadoDeArchivo(negocio.Empresa?.Nombre ?? string.Empty, sucursal?.Nombre ?? string.Empty, d.Titulo, periodo is null ? "Al momento" : $"{periodo.Desde:yyyy-MM-dd} a {periodo.Hasta:yyyy-MM-dd}", filtros, solicitante, ahora, zona);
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
            ? $"{d.Clave}_{codigo}_{ValoresDeArchivo.Fecha(ahora, zona, false)!.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}.{escritor.Extension}"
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

    /// <summary>
    /// Los filtros del reporte con su título y su valor en palabras: una persona, por su nombre, y los demás por lo que ofrece la fuente de opciones del filtro. Nunca se escribe un identificador: si la fuente
    /// no lo resuelve (no hay fuente, o el valor no aparece en el periodo), se dice el filtro con «aplicado».
    /// </summary>
    private async Task<IReadOnlyList<(string Nombre, string Valor)>> FiltrosEnPalabrasAsync(ConsultaPreparada p, CancellationToken cancelacion)
    {
        var d = p.Ejecutor.Definicion;
        var parametros = p.Contexto.Parametros;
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
            lista.Add((titulo, await ValorEnPalabrasAsync(p, clave, valor, cancelacion)));
        }

        return lista;
    }

    private async Task<string> ValorEnPalabrasAsync(ConsultaPreparada p, string clave, string valor, CancellationToken cancelacion)
    {
        var d = p.Ejecutor.Definicion;
        var fuente = d.Filtros.Any(f => f.Clave == clave) ? fuentes.FirstOrDefault(f => f.Atiende(d, clave)) : null;
        if (fuente is not null)
        {
            var contexto = new ContextoDeOpciones(d, p.Contexto.Sesion, p.Contexto.Alcance with { ConCosto = false }, p.Contexto.Periodo, clave, null);
            var opciones = await fuente.BuscarAsync(contexto, cancelacion);
            if (opciones.FirstOrDefault(o => string.Equals(o.Id, valor, StringComparison.OrdinalIgnoreCase)) is { } o)
            {
                return o.Nombre;
            }
        }

        return Guid.TryParse(valor, out _) ? "aplicado" : valor;
    }
}
