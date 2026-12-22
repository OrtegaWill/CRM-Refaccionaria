using Plataforma.Pruebas.Arquitectura.Reglas;

namespace Plataforma.Pruebas.Arquitectura.Cuentas;

/// <summary>Cuentas de Catalogo (cat): lo que declara el módulo para las pruebas que cuentan (IT-037).</summary>
public sealed record CuentasDeCatalogo() : CuentasDelModulo(
    "cat",
    Rutas: 47,
    Permisos: 8,
    Migraciones: [
        "0001_conceptos_clasificaciones_precios:00e5b694836e",
        "0002_importacion_en_segundo_plano:11e90daba1ae",
        "0003_indice_de_orden_de_conceptos:150326b9eb0c",
        "0004_concepto_por_revisar:3c41ac3d993c",
        "0005_codigo_repetido_del_alta_urgente:075a4e807ef8",
        "0006_precios_de_sucursal:254d33a48561",
        "0007_impuestos_en_la_importacion:047ea6b201e5",
        "0008_llaves_foraneas:2827d389f450",
    ]);
