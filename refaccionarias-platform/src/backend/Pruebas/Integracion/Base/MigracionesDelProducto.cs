namespace Plataforma.Pruebas.Integracion.Base;

/// <summary>
/// Lo que dicen las migraciones reales del producto (<c>database/migrations</c>): las pruebas de esquema derivan de aquí las listas de migraciones aplicadas, para que
/// agregar una migración no obligue a editar cada prueba. Las pruebas de contenido (columnas, CHECK, semillas) siguen con sus literales.
/// </summary>
internal static class MigracionesDelProducto
{
    private static readonly string Raiz = Path.Combine(RaizDelRepositorio.Raiz(), "database", "migrations");

    /// <summary>El número de una migración a partir de su archivo (<c>0005_nombre.sql</c> es 5).</summary>
    public static int Numero(string guion) =>
        int.Parse(Path.GetFileName(guion)[..4], System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>Los códigos que informa el ejecutor (<c>core:0005</c>) de un módulo, en orden, entre <paramref name="desde"/> y <paramref name="hasta"/> inclusive.</summary>
    public static string[] Codigos(string modulo, int desde = 1, int hasta = int.MaxValue) =>
        [
            .. Directory.EnumerateFiles(Path.Combine(Raiz, modulo), "*.sql")
                .Where(g => Numero(g) >= desde && Numero(g) <= hasta)
                .Select(g => modulo + ":" + Path.GetFileName(g)[..4])
                .Order(StringComparer.Ordinal),
        ];

    /// <summary>Los módulos que instala el producto, como los declara el anfitrión de la sucursal.</summary>
    public static IReadOnlyList<Plataforma.Compartido.Modulos.ModuloDeclaracion> DeclaracionesDelProducto { get; } =
        [.. Plataforma.Anfitrion.Sucursal.ModulosDeSucursal.DelProducto.Select(m => m.Declaracion)];

    /// <summary>Los <c>orden</c> que deja <c>core_migracion</c> cuando se aplicaron todas las migraciones de CORE: <c>"1"</c> a <c>"N"</c>.</summary>
    public static string[] OrdenesDeCore() =>
        [.. Enumerable.Range(1, Codigos("core").Length).Select(n => n.ToString(System.Globalization.CultureInfo.InvariantCulture))];
}
