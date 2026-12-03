using Plataforma.Compartido;
using Plataforma.Compartido.Rutas;

namespace Plataforma.Fiscal.Aplicacion;

public sealed record ResumenDeCatalogos(Guid VersionId, string NombreArchivo, DateOnly PublicadoEn, DateTimeOffset? CargadoEn, IReadOnlyList<ConteoDeCatalogo> Catalogos);

public sealed record ConteoDeCatalogo(string Catalogo, int Filas);

public sealed record PaginaDeCatalogo(IReadOnlyList<ValorDeCatalogo> Datos, int Pagina, int Tamano, long Total);

/// <summary>Consulta de los catálogos del SAT cargados (SPEC-FIS-001 §6.1 puntos 6 y 15): la fecha de la versión vigente y la búsqueda de claves por texto.</summary>
public sealed class ConsultarCatalogos(ApoyoFiscal apoyo, ConsultaDeCatalogos catalogos)
{
    public async Task<Resultado<ResumenDeCatalogos>> ResumenAsync(CancellationToken cancelacion)
    {
        if (await apoyo.ExigirAlgunoAsync(cancelacion) is { } sinPermiso)
        {
            return Resultado.Fallo<ResumenDeCatalogos>(sinPermiso);
        }

        var version = await apoyo.CatalogoVigenteAsync(cancelacion);
        if (!version.EsCorrecto)
        {
            return Resultado.Fallo<ResumenDeCatalogos>(version.Error!);
        }

        var conteo = await catalogos.ConteoAsync(version.Valor.Id, cancelacion);
        return Resultado.Correcto(new ResumenDeCatalogos(
            version.Valor.Id, version.Valor.NombreArchivo, version.Valor.PublicadoEn, version.Valor.CargadoEn, [.. CatalogosDelSat.Todos.Select(c => new ConteoDeCatalogo(c, conteo.GetValueOrDefault(c)))]));
    }

    public async Task<Resultado<PaginaDeCatalogo>> BuscarAsync(string catalogo, string? texto, DateOnly? vigenteEn, ParametrosDePagina pagina, CancellationToken cancelacion)
    {
        if (await apoyo.ExigirAlgunoAsync(cancelacion) is { } sinPermiso)
        {
            return Resultado.Fallo<PaginaDeCatalogo>(sinPermiso);
        }

        if (!CatalogosDelSat.Todos.Contains(catalogo, StringComparer.Ordinal))
        {
            return Resultado.Fallo<PaginaDeCatalogo>(ErroresFiscales.NoExiste("Catálogo"));
        }

        var version = await apoyo.CatalogoVigenteAsync(cancelacion);
        if (!version.EsCorrecto)
        {
            return Resultado.Fallo<PaginaDeCatalogo>(version.Error!);
        }

        var (datos, total) = await catalogos.BuscarAsync(version.Valor.Id, catalogo, texto, vigenteEn, pagina, cancelacion);
        return Resultado.Correcto(new PaginaDeCatalogo(datos, pagina.Pagina, pagina.Tamano, total));
    }
}
