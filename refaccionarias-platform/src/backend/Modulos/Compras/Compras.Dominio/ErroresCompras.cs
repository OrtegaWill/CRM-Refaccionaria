using Plataforma.Compartido;

namespace Plataforma.Compras.Dominio;

/// <summary>Todos los códigos de error de COM, en un solo archivo. Aquí van los que fijan los contratos de SPEC-COM-001; las iteraciones de COM agregan los suyos.</summary>
public static class ErroresCompras
{
    public const string InventariosModuloNoDisponible = "com.inventarios.modulo_no_disponible";
    public const string RecepcionCorreccionSinExistencia = "com.recepcion.correccion_sin_existencia";
    public const string DevolucionSinExistencia = "com.devolucion.sin_existencia";

    /// <summary>Recepción o devolución con INV deshabilitado o ausente: COM solo compra servicios y gastos y no hay recepción de existencias (arquitectura-modular §4).</summary>
    public static ErrorRegla InventariosNoDisponible() =>
        new(InventariosModuloNoDisponible, "No se puede recibir ni devolver mercancía: el módulo de inventarios no está habilitado.");
}
