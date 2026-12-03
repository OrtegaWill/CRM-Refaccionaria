using Plataforma.Pruebas.Arquitectura.Reglas;

namespace Plataforma.Pruebas.Arquitectura.Cuentas;

/// <summary>Cuentas de Compras (com): lo que declara el módulo para las pruebas que cuentan (IT-037).</summary>
public sealed record CuentasDeCompras() : CuentasDelModulo(
    "com",
    Rutas: 13,
    Permisos: 4,
    Migraciones: [
        "0001_productos_compras_recepciones_devoluciones:4e49c262d4e9",
    ]);
