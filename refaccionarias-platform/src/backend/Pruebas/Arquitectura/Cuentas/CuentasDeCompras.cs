using Plataforma.Pruebas.Arquitectura.Reglas;

namespace Plataforma.Pruebas.Arquitectura.Cuentas;

/// <summary>Cuentas de Compras (com): lo que declara el módulo para las pruebas que cuentan (IT-037).</summary>
public sealed record CuentasDeCompras() : CuentasDelModulo(
    "com",
    Rutas: 43,
    Permisos: 8,
    Migraciones: [
        "0001_productos_compras_recepciones_devoluciones:755739ee1a37",
        "0002_parametros_de_referencia:527d18d8bc54",
        "0003_requisicion:7db3f6dae1bc",
        "0004_cotizacion_proveedor:bef4e2f990a8",
        "0005_orden_de_compra:62f0f25b8f7d",
        "0006_documento_proveedor:f8d0f684750e",
    ]);
