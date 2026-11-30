# SPEC-CAT-001 — Conceptos, clasificaciones y precios

| | |
|---|---|
| Módulo | CAT |
| Entrega | E1 |
| Estado | Borrador — pendiente de aprobación del dueño del producto |
| Depende de | SPEC-CORE-001, SPEC-CORE-002 |
| Decisiones | Supuesto DEC-052 |

## 1. Objetivo

Describir lo que se vende y se compra —productos, servicios y conceptos— y dar a ventas, compras y taller el precio vigente de cada uno.

## 2. Alcance

Incluye: Conceptos y sus tipos; códigos; categorías, marcas, unidades; impuestos; listas de precios con vigencia; margen mínimo; equivalencias generales; búsqueda general; importación; historial.

No incluye: Compatibilidad vehicular (SPEC-AUT-001); reglas de descuento (SPEC-VEN-001); promociones, atributos configurables y precios por sucursal (V1 y V2); claves fiscales (SPEC-FIS-001).

## 3. Requisitos, reglas e historias

| Tipo | Identificadores |
|---|---|
| Requisitos | FR-CAT-001 a 005, 007 a 009, 011, 013 a 017 |
| Reglas | BR-CAT-001, 002, 004 a 007 |
| Historias | US-CAT-001 a 006 |
| Casos de uso | UC-CAT-01, 02, 03 |
| Criterios de aceptación | AC-CAT-01, 02; CP-CAT-50 a 53 |

## 4. Entidades y modelo de datos

`cat_concepto`, `cat_producto_detalle`, `cat_servicio_detalle`, `cat_codigo`, `cat_categoria`, `cat_marca`, `cat_unidad_medida`, `cat_conversion_unidad`, `cat_impuesto`, `cat_concepto_impuesto`, `cat_lista_precio`, `cat_precio`, `cat_margen_minimo`, `cat_equivalencia`, `cat_importacion`. Diccionario de datos §4. Responsabilidad de cada tabla en `05-data-model/catalogo-tablas.md`; convenciones en `05-data-model/modelo-fisico.md`.

## 5. Contratos de API

Convenciones en `04-architecture/catalogo-api.md` §1.

| Operación | Ruta | Permiso |
|---|---|---|
| Conceptos | `GET /cat/conceptos?q=&tipo=`, `POST`, `PUT`; `POST /{id}/desactivar`; `GET /{id}/historial` | `cat.producto.administrar`, `cat.producto.consultar` |
| Clasificaciones | `GET`, `POST`, `PUT /cat/categorias`, `/marcas`, `/unidades` | `cat.producto.administrar` |
| Listas y precios | `GET`, `POST`, `PUT /cat/listas-precio`; `GET`, `POST /cat/precios`; `POST /cat/precios/cambio-masivo` | `cat.precio.administrar` |
| Importación | `POST /cat/importaciones` con `simular`; `GET /{id}` | `cat.producto.administrar` |

## 6. Flujos

1. Precio vigente: para un concepto y una lista, el registro cuya vigencia contiene la fecha; un cambio inserta un registro nuevo y cierra la vigencia del anterior; nunca se edita un precio pasado.
2. Importación: carga, validación completa, reporte por fila; si no hay errores y no es simulación, se aplica en una sola transacción.
3. Búsqueda: por código exacto, código de barras exacto y texto; la extensión automotriz agrega sus propias fuentes al mismo resultado mediante un contrato (`IFuenteBusqueda`).

## 7. Validaciones

- Código interno único por empresa; códigos de barras únicos por empresa.
- Un servicio o concepto comercial no maneja existencias.
- Concepto con operaciones: no se elimina.
- Precio no negativo; advertencia si queda por debajo del costo.
- Vigencias de un mismo concepto y lista sin traslape.

## 8. Excepciones y recuperación

- Importación con errores: no aplica nada.
- Cambio masivo de precios: crea versiones nuevas; se puede programar con vigencia futura.
- Concepto sustituido: la búsqueda muestra el sustituto.

## 9. Seguridad

El costo de referencia y el margen exigen `cat.costo.consultar`. Los cambios de precio quedan en bitácora con valor anterior y nuevo.

## 10. Pruebas

Unitarias: resolución de precio vigente; redondeo con impuesto incluido y desglosado. Integración: código repetido; cambio de precio sin efecto en documentos existentes; importación todo o nada; búsqueda en 1 segundo con 50 000 conceptos. Aceptación: AC-CAT-01, 02.

## 11. Plan técnico

| Elemento | Detalle |
|---|---|
| Entidades | `Concepto`, `ProductoDetalle`, `ServicioDetalle`, `Codigo`, `Categoria`, `Marca`, `UnidadMedida`, `Impuesto`, `ListaPrecio`, `Precio`, `MargenMinimo`, `Equivalencia`, `Importacion` |
| Contratos | `Catalogo.Contratos.IConceptos`, `IPrecios`, `IFuenteBusqueda` |
| Casos de uso | `CrearConcepto`, `EditarConcepto`, `DesactivarConcepto`, `DefinirPrecio`, `CambiarPreciosMasivo`, `ImportarConceptos`, `BuscarConceptos` |
| Controladores | `ConceptosController`, `ClasificacionesController`, `ListasPrecioController`, `PreciosController`, `ImportacionesController` |
| Eventos | `cat.concepto.creado`, `.actualizado`; `cat.precio.cambiado` |
| Migraciones | Las quince tablas; índice de texto completo; unidades e impuestos semilla |
| Interfaz | Catálogo con búsqueda; ficha del concepto; listas de precios; cambio masivo; asistente de importación con simulación |
| Orden | 1) clasificaciones; 2) conceptos y códigos; 3) búsqueda; 4) impuestos; 5) listas y precios; 6) margen; 7) importación; 8) historial |

## 12. Preguntas abiertas

1. ¿Precios con impuesto incluido o desglosado en el cliente?
2. Listas de precios y márgenes mínimos reales (DP-26).
3. Formato de las plantillas de captura existentes (X-08), que no están en el repositorio.

## 13. Aprobación

| Aprobador | Fecha | Decisión |
|---|---|---|
| Dueño del producto | Pendiente | Pendiente |
