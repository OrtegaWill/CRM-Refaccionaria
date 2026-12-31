namespace Plataforma.Core.Aplicacion;

/// <summary>Página pedida: <c>?pagina=1&amp;tamano=50</c>, con tamaño máximo 200 (catalogo-api §1).</summary>
public sealed record ParametrosDePagina(int Pagina, int Tamano)
{
    public const int TamanoPorOmision = 50;
    public const int TamanoMaximo = 200;

    public static ParametrosDePagina Normalizar(int? pagina, int? tamano) =>
        new(Math.Max(pagina ?? 1, 1), Math.Clamp(tamano ?? TamanoPorOmision, 1, TamanoMaximo));

    /// <summary>En 64 bits y con tope: la página la elige el cliente y la multiplicación en <c>int</c> daría la vuelta (PS-46).</summary>
    public int Saltar => (int)Math.Min((long)(Pagina - 1) * Tamano, int.MaxValue);
}

/// <summary>Respuesta de una lista: <c>datos</c>, <c>pagina</c>, <c>tamano</c> y <c>total</c> (catalogo-api §1).</summary>
public sealed record PaginaDeDatos<T>(IReadOnlyList<T> Datos, int Pagina, int Tamano, int Total)
{
    public PaginaDeDatos<TSalida> Convertir<TSalida>(Func<T, TSalida> convertir) =>
        new([.. Datos.Select(convertir)], Pagina, Tamano, Total);
}
