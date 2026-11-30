using Plataforma.Compartido.Modulos;

namespace Plataforma.Core.Contratos;

/// <summary>Declaración del módulo CORE: sin dependencias, sin permisos propios todavía.</summary>
public static class DeclaracionCore
{
    public const string Codigo = "core";

    public static ModuloDeclaracion Declaracion { get; } = new(
        Codigo,
        Dependencias: [],
        Permisos: []);
}
