namespace Plataforma.Core.Contratos;

/// <summary>
/// Cuenta las PCs que ocupan lugar en la licencia (SPEC-SYN-004 §5.3, IT-599): las <c>activa</c> y <c>pendiente</c>; las suspendidas y revocadas no
/// cuentan. Lo implementa SYN, dueño de los dispositivos; CORE le da las sucursales del alcance del derecho (ya filtradas por la organización), así SYN
/// no lee tablas de CORE. Sin SYN cargado, el uso de PCs no se informa.
/// </summary>
public interface IConteoDePcs
{
    /// <summary>PCs <c>activa</c> o <c>pendiente</c> de las sucursales dadas. Lista vacía: 0.</summary>
    Task<int> ContarAsync(IReadOnlyCollection<Guid> sucursales, CancellationToken cancelacion);
}
