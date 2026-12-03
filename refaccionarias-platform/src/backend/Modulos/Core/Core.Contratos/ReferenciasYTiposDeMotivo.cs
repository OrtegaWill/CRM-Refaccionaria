namespace Plataforma.Core.Contratos;

/// <summary>Una opción que ofrece el módulo dueño de un registro al que apunta un parámetro: el identificador y el nombre que ve la persona.</summary>
public sealed record OpcionDeReferencia(Guid Id, string Nombre);

/// <summary>
/// El módulo dueño de un registro al que apunta un parámetro (IT-062). La definición del parámetro lleva solo una clave opaca
/// (<c>inv.almacen</c>, <c>cat.lista_precio</c>); CORE la guarda y la devuelve sin interpretarla y pregunta al módulo que declara esa clave si el
/// registro existe. Un módulo implementa esta interfaz en su proyecto Api; CORE la descubre entre los módulos habilitados.
/// </summary>
public interface IReferenciaDeParametro
{
    /// <summary>La clave opaca que declara la definición del parámetro.</summary>
    string Clave { get; }

    /// <summary>Verdadero si el registro existe, está activo y es de la empresa (y, si es de sucursal, de la sucursal) pedidas.</summary>
    Task<bool> ExisteActivoAsync(Guid empresaId, Guid sucursalId, Guid id, CancellationToken cancelacion);

    /// <summary>Los registros activos de la empresa (y sucursal) que la pantalla puede ofrecer, ordenados por nombre.</summary>
    Task<IReadOnlyList<OpcionDeReferencia>> ListarAsync(Guid empresaId, Guid sucursalId, CancellationToken cancelacion);
}

/// <summary>Un tipo de motivo que declara un módulo: la clave que guarda el motivo y el nombre que ve la persona.</summary>
public sealed record TipoDeMotivoDeclarado(string Clave, string Nombre);

/// <summary>Los tipos de motivo que usa un módulo (IT-062). CORE los reúne, los ofrece y rechaza un tipo que nadie declara.</summary>
public interface IDeclaraTiposDeMotivo
{
    IReadOnlyList<TipoDeMotivoDeclarado> Tipos { get; }
}
