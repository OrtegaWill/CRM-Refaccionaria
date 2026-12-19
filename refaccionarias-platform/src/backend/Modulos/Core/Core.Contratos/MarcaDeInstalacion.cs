using Plataforma.Compartido;

namespace Plataforma.Core.Contratos;

/// <summary>La marca de la instalación (DEC-257, DEC-258): si la base es de demostración o productiva y en qué estado están los catálogos de datos que viajan con la versión.</summary>
/// <param name="Tipo"><c>productiva</c> o <c>demo</c>.</param>
/// <param name="Catalogos"><c>no_solicitados</c>, <c>cargados</c> o <c>pendientes</c>.</param>
public sealed record MarcaDeInstalacion(string Tipo, string Catalogos);

/// <summary>Valores permitidos de la marca (los mismos que el CHECK de <c>core_instalacion_marca</c>).</summary>
public static class ValoresDeMarca
{
    public const string ClaveTipo = "tipo";
    public const string ClaveCatalogos = "catalogos";

    /// <summary>La sucursal de esta base (IT-727a, DEC-293). La lee y la fija <see cref="IIdentidadDelServidor"/>; no se edita por <see cref="IMarcaDeInstalacion"/>.</summary>
    public const string ClaveSucursalLocal = "sucursal_local";
    public const string Productiva = "productiva";
    public const string Demo = "demo";
    public const string NoSolicitados = "no_solicitados";
    public const string Cargados = "cargados";
    public const string Pendientes = "pendientes";
}

/// <summary>Lee y fija la marca de la instalación. Solo la fija el instalador, por el comando del servidor <c>marca-instalacion</c>; no hay ruta para escribirla.</summary>
public interface IMarcaDeInstalacion
{
    /// <summary>Sin filas rige <c>productiva</c> y <c>no_solicitados</c>.</summary>
    Task<MarcaDeInstalacion> LeerAsync(CancellationToken cancelacion);

    /// <summary>Fija lo dado (un valor nulo no se toca). Devuelve si algo cambió; repetir lo mismo no cambia nada. Un valor fuera del conjunto se rechaza sin escribir.</summary>
    Task<Resultado<bool>> FijarAsync(string? tipo, string? catalogos, CancellationToken cancelacion);

    /// <summary>Si los catálogos de datos que viajan con la versión estaban «pendientes», los pasa a «cargados» (lo llama quien acaba de cargarlos bien). Con cualquier otro valor no hace nada.</summary>
    Task<bool> CatalogosCargadosAsync(CancellationToken cancelacion);
}
