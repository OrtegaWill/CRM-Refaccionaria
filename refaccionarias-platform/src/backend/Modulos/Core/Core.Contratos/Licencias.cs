using Plataforma.Compartido;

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

/// <summary>Dónde se quiere agregar algo o habilitar un módulo (SPEC-SYN-004 §8). Organización, empresa y sucursal salen de la sesión, no del cliente.</summary>
public sealed record LugarDelAlta(Guid OrganizacionId, Guid? EmpresaId, Guid? SucursalId);

/// <summary>Los códigos de tope que se cuentan (SPEC-SYN-004 §5.3).</summary>
public static class CodigosDeTope
{
    public const string Pcs = "pcs";
    public const string Usuarios = "usuarios";
    public const string Sucursales = "sucursales";
}

/// <summary>
/// La licencia, para las altas y la habilitación de módulos (SPEC-SYN-004 §8; IT-685). Solo la llaman <c>RegistrarDispositivo</c>,
/// <c>ReactivarDispositivo</c>, la asignación de rol, el alta de sucursal y la habilitación de módulos; VEN, POS, INV, COM, FIN y FIS nunca (CP-SYN-110).
/// Corre en la transacción de quien llama, <b>antes</b> de escribir el alta. Sin licencia instalada nada se limita (§9.2, CP-SYN-111); una falla al leer o
/// verificar la licencia se registra y deja pasar (§10). Un error de la base no se traga: se propaga y la transacción se revierte.
/// </summary>
public interface ILicencias
{
    /// <summary>
    /// ¿Cabe uno más del código (<see cref="CodigosDeTope"/>) en el lugar? Si hay tope, toma la fila de la organización (<c>FOR UPDATE</c>) antes de
    /// contar, así dos altas a la vez se turnan (§10). Fallo: 422 <c>core.licencia.tope_alcanzado</c> con <c>codigo</c>, <c>tope</c>, <c>usado</c> y
    /// <c>contacto</c> en el detalle. <paramref name="repone"/>: lo que se agrega sustituye a una PC revocada del mismo lugar; con el derecho vencido
    /// es lo único que se permite, sin pasar la suma vencida (§4 principio 4, §7; IT-685, D1).
    /// </summary>
    Task<Resultado> PuedeAgregarAsync(string codigo, LugarDelAlta lugar, bool repone, CancellationToken cancelacion);

    /// <summary>¿El módulo está contratado en el lugar? Fallo: 422 <c>core.licencia.modulo_no_contratado</c>.</summary>
    Task<Resultado> ModuloContratadoAsync(string modulo, LugarDelAlta lugar, CancellationToken cancelacion);
}
