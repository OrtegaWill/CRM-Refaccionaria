# Enmienda propuesta a SPEC-CAT-001: impuestos en la importación de productos y precios

> **APROBADA CON CAMBIO por DEC-296 (2026-12-21):** columna `impuesto` (singular) **más** impuesto por omisión configurable (opción C). Construcción: IT-752, que sustituye a IT-732. Texto anterior: SIN APROBAR.
> Cambia el formato de archivo y la respuesta de `POST /cat/importaciones` (SPEC-CAT-001 §5.1), aprobados el 2026-12-01 (DEC-111, DEC-116 punto 10). Queda fuera de la delegación de DEC-265. La construcción es IT-732 (`docs/iteraciones/IT-732.md`), bloqueada hasta que esto se apruebe.
> Redactada el 2026-12-18 a pedido del dueño («preparar la ficha de impuestos en la importación de productos»).

## 1. Problema
La importación de productos y precios (plantilla de 11 columnas, `docs/guias/plantillas-importacion/08-catalogo-conceptos-y-precios.xlsx`) **no asigna impuestos**: el concepto nuevo nace sin impuestos y el existente no cambia (`Importaciones.cs:646-650` y `:663-668`). Con miles de artículos, asignarlos uno por uno en la ficha del concepto no es viable. Un producto sin impuestos que se vende en una lista con impuesto incluido calcula impuesto 0 y toda la venta queda como base: es un riesgo de dinero y fiscal, no solo de comodidad.

## 2. Cómo está modelado hoy (no cambia)
- El impuesto va **en el concepto** (`cat_concepto_impuesto`, N:M), no en la categoría ni en la lista. La lista solo dice si su precio incluye impuesto (BR-CAT-007).
- `cat_impuesto` es neutro: clave, nombre y tasa en porcentaje (0 a 100). Las tasas y claves reales las captura la empresa con su contador; no se siembran.
- FIS asocia cada clave y tasa de CAT a su impuesto SAT, tipo de factor (`Tasa`, `Cuota`, `Exento`) y tasa o cuota. **Exento y tasa 0 se distinguen solo en FIS** (dos claves de CAT con tasa 0).
- Cada línea de venta y de cotización copia clave, nombre y tasa (BR-VEN-007). No hay retenciones (`impuestos >= 0`).

## 3. Opción recomendada
Columna opcional `impuestos`, la 12 y última, con **claves** del catálogo de impuestos de la empresa separadas por `|`. Sin tasas en el archivo. Se descartan por ahora el impuesto por omisión por empresa o categoría y la combinación de ambos: piden modelo y reglas de herencia nuevas y asignan impuestos implícitos (comparación completa en IT-732, «Diseño: opciones comparadas»).

## 4. Texto exacto propuesto para SPEC-CAT-001 §5.1, bloque «Importación (§6.2, FR-CAT-013)»

**4.1 Sustituir** el punto «Formato» por:

> - **Formato (DEC-116 punto 10, DEC-125 punto 5; enmienda DEC-xxx):** plantilla propia en CSV (UTF-8 o Windows-1252), que se descarga en `GET /cat/importaciones/plantilla`, con las columnas `codigo`, `nombre`, `tipo`, `unidad`, `categoria`, `marca`, `descripcion`, `costo_referencia`, `codigo_barras`, `lista`, `precio` e `impuestos`. Solo `codigo` es obligatoria en el encabezado; un archivo sin `impuestos` (el de 11 columnas) se procesa igual que antes de esta enmienda. Máximo 5 MB y 50,000 filas.

**4.2 Agregar**, después del punto «Decimales»:

> - **Impuestos (FR-CAT-008; enmienda DEC-xxx):** la columna `impuestos` lleva claves de impuestos activos de la empresa separadas por `|`, comparadas exactamente (mayúsculas distintas de minúsculas), con 500 caracteres como máximo. El archivo no lleva tasas: la tasa es la del catálogo de impuestos.
>   - Una celda con claves **reemplaza el conjunto completo** de impuestos del concepto, como `impuestoIds` en la edición.
>   - `-` (un guion solo) deja el concepto **sin impuestos**. No equivale a exento: exento es un impuesto del catálogo que FIS asocia al factor `Exento`.
>   - Celda vacía: en un concepto existente no cambia sus impuestos; en un concepto nuevo es error de la fila (`core.datos_invalidos`). Sin la columna en el encabezado, el concepto nuevo nace sin impuestos y el existente no cambia.
>   - Errores de la fila: clave inexistente, de otra empresa o inactiva, `cat.concepto.referencia_no_valida`; segmento vacío, clave repetida en la celda, `-` junto con otras claves o celda demasiado larga, `core.datos_invalidos`. CAT no valida combinaciones de impuestos.
>   - El precio bajo costo de la fila se juzga con la suma de tasas de los impuestos de la fila, si los trae; si no, con los vigentes del concepto.
>   - Si el conjunto de la fila es igual al vigente, no se escribe nada (sin versión, bitácora ni evento nuevos): reimportar el mismo archivo no cambia nada.
>   - Cambiar los impuestos de un concepto no recalcula sus precios ni toca documentos ya emitidos (BR-CAT-002, BR-VEN-007): solo lo ven las ventas y cotizaciones nuevas.

**4.3 Sustituir** el punto «Simulación previa» por:

> - **Simulación previa:** si el archivo trae precios, trae al menos una celda de `impuestos` no vacía o pasa de 5,000 filas, aplicar exige la `huella` de su simulación (`cat.importacion.simulacion_requerida`, `cat.importacion.simulacion_obsoleta`).

**4.4 Sustituir** en el punto «Responde 201» la lista de campos por:

> `{ id, estado: "simulada"|"aplicada"|"procesando"|"fallida", nombreArchivo, simular, totalFilas, filasCorrectas, filasConError, conceptosCreados, conceptosActualizados, preciosCreados, impuestosAsignados, conceptosNuevosSinImpuesto, errores: [ { fila, columna, codigo, mensaje } ], creadoPor: { id, nombre }, creadoEn, aplicadaEn, avance, totalErrores?, huella? }`. `impuestosAsignados` cuenta las filas cuyo conjunto de impuestos se escribe (nuevo con claves, o existente cuyo conjunto cambia); `conceptosNuevosSinImpuesto`, los conceptos nuevos que quedan sin impuestos.

(El resto del punto no cambia.)

**4.5 §4 Entidades:** sin tablas nuevas. `cat_importacion` agrega `impuestos_asignados` y `conceptos_nuevos_sin_impuesto` (enteros, 0 por omisión; migración `cat/0007`).

**4.6 §10 Pruebas, agregar:** «Integración: importación con impuestos (asignación, reemplazo, `-`, celda vacía, claves inválidas, reimportación sin cambios, precio bajo costo con los impuestos de la fila, copia de impuestos en lo vendido)».

**4.7 §13, agregar** al final de las decisiones: «**Enmienda DEC-xxx (fecha, dueño):** impuestos en la importación (columna `impuestos`), con las decisiones D-1 a D-9 de `docs/propuestas/enmienda-spec-cat-importacion-impuestos.md`».

## 5. `catalogo-api.md`
**No cambia.** No hay ruta, permiso ni código de error nuevo (se usan `cat.concepto.referencia_no_valida`, `core.datos_invalidos` y los de simulación ya listados). Las columnas y la forma de la respuesta no están en `catalogo-api.md`, que remite a SPEC-CAT-001.

## 6. Decisiones del dueño (con recomendación)
| # | Pregunta | Opciones | Recomendación |
|---|---|---|---|
| D-1 | ¿Cómo se asignan los impuestos en la importación? | A columna `impuestos` · B impuesto por omisión por empresa o categoría · C ambas | **A.** Explícita, sin modelo nuevo y compatible con el archivo de 11 columnas. B puede venir después con su propia especificación. |
| D-2 | Columna presente y celda vacía en un concepto **nuevo** | (a) error de la fila · (b) nace sin impuestos · (c) un impuesto por omisión | **(a) error.** Quien agrega la columna dice qué lleva cada producto nuevo; para «sin impuestos» existe `-`. Evita vender sin impuesto por olvido. |
| D-3 | ¿Cómo se escribe «sin impuestos»? | `-` · palabra reservada (`NINGUNO`) · celda vacía | **`-`.** Una palabra podría chocar con una clave real de la empresa; la celda vacía ya significa «no cambia». |
| D-4 | Archivo **sin** la columna (11 columnas) con conceptos nuevos | (a) igual que hoy, sin impuestos · (b) rechazar conceptos nuevos sin impuestos | **(a).** Compatibilidad con lo ya entregado; la simulación muestra `conceptosNuevosSinImpuesto` para que se vea el riesgo. |
| D-5 | Cambiar los impuestos de un concepto existente por importación | (a) permitido, reemplaza el conjunto, sin recalcular precios · (b) solo conceptos nuevos | **(a)**, con simulación obligatoria. El precio guardado no cambia: en lista con impuesto incluido el cliente paga lo mismo y cambia la base; en lista sin impuesto cambia el total de las ventas nuevas. Lo ya vendido o cotizado no cambia. |
| D-6 | ¿CAT valida combinaciones (dos IVA, exento con tasa)? | (a) no, como en el alta manual · (b) sí | **(a).** CAT no sabe qué clave es IVA o IEPS (regla dura 2: lo fiscal mexicano está en FIS). Si se quiere, va después en FIS como reporte de conceptos con impuestos incoherentes. |
| D-7 | Tasa reducida por ubicación de la sucursal (región fronteriza) | (a) fuera de esta enmienda · (b) incluirla | **(a).** Hoy el impuesto es por concepto y empresa, no por sucursal; necesita su propia especificación. Que el contador diga si alguna sucursal del cliente la aplica. La tasa la da el contador, no este equipo. |
| D-8 | Retenciones e IEPS por cuota fija | (a) fuera de alcance · (b) incluir | **(a).** CAT solo maneja tasas en porcentaje y VEN no admite impuestos negativos. Un IEPS por tasa que dé el contador se cita como cualquier otra clave. |
| D-9 | Permiso para asignar impuestos por importación | (a) el mismo que a mano (`cat.producto.administrar`) · (b) uno más | **(a).** Es lo mismo que la ficha del concepto. La simulación obligatoria agrega el control de revisar antes de aplicar. |

## 7. Plantilla de importación 08 (tercer entregable del encargo)
**No se tocó.** Agregar hoy la columna `impuestos` a la hoja «Datos» rompería el importador actual: el servidor rechaza todo el archivo por «Columna desconocida: «impuestos»» (`Importaciones.cs:217-222`), y `generar-plantillas.py` falla por diseño al verificar el encabezado contra `LectorDePlantilla.Columnas` del código. La plantilla, su generador, el aviso de la plantilla 02 y la guía se actualizan dentro de IT-732 (tarea 6), una vez que el servidor ya lee la columna.

## 8. Al aprobar
1. Registrar la DEC en `refaccionarias-platform/docs/00-governance/registro-decisiones.md`, con las decisiones D-1 a D-9 como queden.
2. Aplicar §4 a SPEC-CAT-001 (sustituyendo `DEC-xxx`).
3. Cambiar IT-732 a «lista para lanzar» en la ficha, en `docs/estado.md` y en `docs/cola-de-trabajo.md`.
