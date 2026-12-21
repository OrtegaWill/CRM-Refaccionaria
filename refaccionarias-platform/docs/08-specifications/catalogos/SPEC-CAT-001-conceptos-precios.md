# SPEC-CAT-001 — Conceptos, clasificaciones y precios

| | |
|---|---|
| Módulo | CAT |
| Entrega | E1 |
| Estado | **Aprobada** el 2026-12-01 por el dueño del producto (DEC-111) |
| Depende de | SPEC-CORE-001, SPEC-CORE-002 |
| Decisiones | DEC-052 |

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

Rutas que además existen en el código (`Catalogo.Api/Rutas*.cs`) y faltaban en la tabla anterior (DEC-115; DEC-116), con el permiso que hoy exige el código; en las lecturas que ya figuraban arriba, rige el permiso de consulta de esta tabla:

| Operación | Ruta | Permiso |
|---|---|---|
| Reactivar concepto | `POST /cat/conceptos/{id}/reactivar` | `cat.producto.administrar` |
| Detalle de concepto | `GET /cat/conceptos/{id}` | `cat.producto.consultar` |
| Equivalencias | `GET`, `POST /cat/conceptos/{id}/equivalencias`; `PUT /{equivalenciaId}` | `cat.producto.consultar` (lectura), `cat.producto.administrar` |
| Clasificaciones, detalle e impuestos | `GET /cat/categorias/{id}`, `/marcas/{id}`, `/unidades/{id}`; `GET`, `POST /cat/impuestos`; `GET`, `PUT /cat/impuestos/{id}`; las lecturas de clasificaciones | `cat.producto.consultar` (lectura), `cat.producto.administrar` |
| Listas y precios, lectura y cancelación | `GET /cat/listas-precio`, `/listas-precio/{id}`, `/precios` | `cat.precio.consultar` |
| | `POST /cat/precios/{id}/cancelar` | `cat.precio.administrar` |
| Margen mínimo | `GET /cat/margenes-minimos` | `cat.costo.consultar` |
| | `PUT /cat/margenes-minimos` | `cat.costo.consultar` y además `cat.precio.administrar` con alcance de empresa (DEC-209) |
| Importaciones, plantilla y lista | `GET /cat/importaciones/plantilla`; `GET /cat/importaciones` | `cat.producto.administrar` |

### 5.1 Contrato detallado (coordinador, DEC-076 A; contrato primero)

Lo fija el coordinador para que la interfaz y el servidor se construyan en paralelo. No cambia el alcance ni las reglas de §6 a §9. Lo que el servidor descubra que no cuadra se reporta como precisión y no se inventa. El diccionario de datos solo detalla `cat_concepto`; el resto de los objetos se propone aquí a partir de FR-CAT-001 a 017 y se confirma al escribir el modelo físico.

**Convenciones comunes**
- **Listas:** `{ datos, pagina, tamano, total }`, con tamaño máximo 200.
- **`PUT`:** exige `version`. Una versión vieja responde 409 `core.version_obsoleta`. Las acciones (`/desactivar`) también envían `version`.
- **Idempotencia (regla dura 11):** toda escritura que crea o cambia un documento acepta el encabezado `Idempotency-Key` (1 a 64 caracteres), con las reglas de SPEC-CORE-002 §5.1: misma clave y mismo cuerpo, la respuesta guardada; misma clave con otro cuerpo, 422 `core.idempotencia.cuerpo_distinto`. Aplica a todas las escrituras de este contrato, incluidos el cambio masivo y la importación.
- **Fechas e importes:** fechas ISO 8601 con zona. Los precios son decimales con dos decimales como máximo (en el cambio masivo, redondeados según `ajuste.redondeo`) y el costo de referencia admite cuatro; la moneda es de la lista (en E1 solo MXN, DEC-116). Los enumerados viajan en camelCase.
- **Aislamiento (regla dura 4):** el catálogo, las listas y los precios son de la empresa (DEC-052). La empresa sale de la sesión; ninguna ruta ni cuerpo acepta `empresaId` ni `sucursalId`. No hay precio por sucursal en E1 (BR-CAT-003, V2). Un recurso de otra empresa responde 404 `core.no_existe`.
- **Bitácora (BR-CORE-003):** todo cambio de concepto, lista y precio queda en bitácora con valor anterior y nuevo, sin secretos (§9).
- **Eventos:** se publican en la misma transacción: `cat.concepto.creado`; `cat.concepto.actualizado` en toda edición, incluidas desactivar y sustituir; `cat.precio.cambiado` por cada precio nuevo.
- **Errores comunes:** 400 `core.peticion_mal_formada`; 401; 403 `core.permiso.denegado` y `core.modulo.deshabilitado`; 404 `core.no_existe`; 422 `core.datos_invalidos` con `detalle: [ { campo, mensaje } ]`.
- **428 (DEC-116 punto 3, BR-CORE-004):** un precio **bajo el costo de referencia** exige autorización con la acción `cat.precio.autorizar`, en `POST /cat/precios` y en el cambio masivo; se repite la petición con `autorizacionId` (SPEC-CORE-002). El 428 no revela el costo ni el margen. Un precio bajo el **margen mínimo** solo genera advertencia. Los descuentos y el margen de la venta se resuelven en VEN (BR-VEN-005 y 006).
- **Sin borrado:** no existe `DELETE` de concepto, lista ni precio (BR-CAT-004; los precios pasados no se editan). Un `DELETE` responde 405.
- **Núcleo sin giro (regla dura 2):** nada de este contrato es automotriz. La compatibilidad, las aplicaciones y las referencias cruzadas son de AUT; CAT solo ofrece el punto de extensión `IFuenteBusqueda`.
- **Costo y margen (§9):** `costoReferencia`, el margen mínimo y los avisos que revelan el costo solo se devuelven a quien tiene `cat.costo.consultar`. Sin ese permiso los campos se omiten del objeto (no vienen en `null`). Escribirlos exige el mismo permiso: sin él, 403 `core.permiso.denegado`. El margen mínimo vale para toda la empresa: cambiarlo exige además `cat.precio.administrar` con alcance de empresa (DEC-209).

**Conceptos** (`cat.producto.consultar` para leer; `cat.producto.administrar` para escribir)
- **Objeto:** `{ id, tipo: "producto"|"servicio"|"concepto", codigo, nombre, descripcion, categoriaId, marcaId, unidadMedidaId, manejaExistencias, costoReferencia, estado: "activo"|"descontinuado"|"sustituido"|"inactivo", sustitutoId, codigos: [ { id, codigo, tipo: "barras"|"secundario" } ], servicio: { precioMinimo, duracionEstimada }, impuestoIds: [id], version, creadoEn }`.
  - `servicio` solo existe cuando `tipo` es `servicio`; `duracionEstimada` va en minutos (DEC-116 punto 8). El tipo `concepto` (DEC-116 punto 9; OC-33, DEC-212) se da de alta como los demás: no maneja existencias (`manejaExistencias` es `false`; `true` responde 422 `cat.concepto.sin_existencias`), no lleva bloque `servicio` (422 `core.datos_invalidos`, campo `servicio`) y su tipo no cambia. Se vende y se cotiza sin almacén, reserva ni movimiento de inventario.
  - No se define el detalle ampliado del producto (presentación, peso, dimensiones): FR-CAT-002 lo entrega en V1 y solo las imágenes en E1, por `/core/archivos` (duda 3).
- **`GET /cat/conceptos?q&tipo&estado&categoriaId&marcaId&codigo&pagina&tamano`:** busca (FR-CAT-016, §6.3) en este orden de coincidencia: código interno exacto, código de barras o secundario exacto, y texto sobre nombre y descripción. Cada elemento agrega `coincidencia: "codigoInterno"|"codigoBarras"|"codigoSecundario"|"texto"` o el nombre de la fuente que aporte una extensión por `IFuenteBusqueda`; CAT no interpreta lo que esas fuentes devuelven. Un concepto en estado `sustituido` trae `sustituto: { id, codigo, nombre }` (§8). Por omisión no lista `inactivo`; `estado=inactivo` lo incluye. Meta de rendimiento: 1 segundo con 50 000 conceptos (§10).
- **`GET /cat/conceptos/{id}`:** el mismo objeto.
- **`POST /cat/conceptos`** responde 201 con `Location`:
  - Cuerpo: `{ tipo, codigo, nombre, descripcion?, categoriaId?, marcaId?, unidadMedidaId, manejaExistencias?, costoReferencia?, codigos?: [ { codigo, tipo } ], servicio?: { precioMinimo?, duracionEstimada? }, impuestoIds?: [id] }`.
  - `manejaExistencias` solo puede ser `true` en un producto; por omisión es `true` en producto y `false` en servicio y concepto. Un estado inicial es siempre `activo`.
  - 422 `cat.concepto.codigo_repetido`: el `codigo` interno ya existe en la empresa (BR-CAT-001); el `detalle` trae el `id` del existente.
  - 422 `cat.codigo.repetido`: un código de barras o secundario ya existe en la empresa (FR-CAT-003); el `detalle` indica cuál y en qué concepto.
  - 422 `cat.concepto.sin_existencias`: se pidió `manejaExistencias: true` en un servicio o concepto (BR-CAT-005).
  - 422 `cat.concepto.referencia_no_valida`: categoría, marca, unidad o impuesto inexistente o inactivo; el `detalle` nombra el campo.
- **`PUT /cat/conceptos/{id}`:** `{ nombre?, descripcion?, categoriaId?, marcaId?, unidadMedidaId?, manejaExistencias?, costoReferencia?, estado?: "activo"|"descontinuado"|"sustituido", sustitutoId?, codigos?, servicio?, impuestoIds?, version }`.
  - `codigos` e `impuestoIds`, si vienen, **reemplazan** el conjunto completo.
  - `tipo` y `codigo` no se editan en este contrato (duda 5).
  - El estado `inactivo` solo se alcanza con `/desactivar` y solo se sale de él con `POST /{id}/reactivar` (DEC-115 punto 4).
  - Errores, además de los del alta: 422 `cat.concepto.sustituto_requerido` (estado `sustituido` sin `sustitutoId`), 422 `cat.concepto.sustituto_no_valido` (él mismo, inexistente, inactivo o forma un ciclo), 422 `cat.concepto.cambio_unidad_con_operaciones`: el concepto ya tiene movimientos y su unidad de medida no cambia; se crea un concepto nuevo o una equivalencia (DEC-116 punto 7).
- **`POST /cat/conceptos/{id}/desactivar`:** `{ motivo, version }`; responde 200 con el concepto en `inactivo`. Es la baja en lugar del borrado (BR-CAT-004). Errores: 409 `cat.concepto.transicion_invalida` si ya está inactivo; 422 `cat.concepto.motivo_requerido`.
- **`GET /cat/conceptos/{id}/historial?desde&hasta&tipo&pagina&tamano`** (`cat.producto.consultar`): lista de `{ id, creadoEn, usuario: { id, nombre }, tipo: "concepto"|"costo"|"precio", campo, valorAnterior, valorNuevo, listaPrecioId, motivo }`, de lo más reciente a lo más antiguo, con los datos de bitácora de `cat_concepto` y `cat_precio` (FR-CAT-014). Los renglones `tipo: "costo"` y el `valorAnterior` y `valorNuevo` de `costoReferencia` solo se devuelven con `cat.costo.consultar`. Aquí el rango de fechas es opcional.

**Clasificaciones** (`cat.producto.administrar` para escribir; `cat.producto.consultar` para leer; mismo contrato de lista, `POST` 201 y `PUT` con `version`)
- **`/cat/categorias`:** `{ id, clave, nombre, padreId, activo, version }`; la jerarquía se arma con `padreId`. `GET ?padreId&activo&pagina&tamano`. 422 `cat.categoria.clave_repetida`, 422 `cat.categoria.ciclo` (un padre que es descendiente propio).
- **`/cat/marcas`:** `{ id, clave, nombre, activo, version }`. 422 `cat.marca.clave_repetida`.
- **`/cat/unidades`:** unidades de medida `{ id, clave, nombre, activo, conversiones: [ { haciaUnidadId, factor } ], version }`. `factor` es positivo; `conversiones` reemplaza el conjunto completo. 422 `cat.unidad.clave_repetida`, 422 `cat.unidad.conversion_invalida` (factor no positivo, hacia sí misma o repetida).
- **Desactivar:** `activo: false` en el `PUT`; nunca se borra. 422 `cat.clasificacion.en_uso` si la regla impide desactivar algo con conceptos activos (duda 9).
- **Valores:** las categorías, las marcas y las unidades de medida reales del negocio son **valor del negocio pendiente**; la migración solo siembra las unidades que el expediente declare (§11) y, mientras no se enumeren, la semilla queda vacía.

**Listas de precios** (`cat.precio.administrar`)
- **Objeto:** `{ id, clave, nombre, descripcion, monedaId, impuestoIncluido, activa, version }`. Cada lista indica si su precio incluye impuesto (DEC-116 punto 1); sin el dato en el alta, toma la preferencia de la empresa (DEC-125 punto 6) y, si no la hay, lo incluye. La única moneda en E1 es MXN, que se toma si no viene (DEC-116 punto 2).
- **Rutas:** `GET /cat/listas-precio?activa&pagina&tamano`, `GET /cat/listas-precio/{id}`, `POST` (201) y `PUT /cat/listas-precio/{id}`. Se desactiva con `activa: false`; no se borra.
- **Errores:** 422 `cat.lista.clave_repetida`; 422 `cat.lista.moneda_no_valida`; 422 `cat.lista.inactiva` al fijar un precio en una lista inactiva.
- **Valores:** qué listas existen (por tipo de cliente y especiales, FR-CAT-007) y su clave son **valor del negocio pendiente** (DP-26); no se siembran.

**Precios** (`cat.precio.consultar` para leer; `cat.precio.administrar` para escribir)
- **Objeto:** `{ id, conceptoId, listaPrecioId, importe, impuestoIncluido, vigenteDesde, vigenteHasta, estado, motivo, creadoPor: { id, nombre }, creadoEn, cancelado, concepto: { codigo, nombre } }`.
  - `vigenteHasta` es `null` mientras el precio no tenga cierre.
  - `impuestoIncluido` es el de la lista del precio (DEC-116 punto 1); no es un campo por precio.
  - El precio **no se edita**: no hay `PUT`. Uno programado que aún no entra en vigor se cancela con `POST /cat/precios/{id}/cancelar` `{ motivo? }`; queda en bitácora y se reabre la vigencia del anterior. En otro caso responde `cat.precio.no_cancelable` (DEC-116 punto 4).
- **`GET /cat/precios?conceptoId&listaPrecioId&vigenteEn&desde&hasta&pagina&tamano`:**
  - `conceptoId` o `listaPrecioId` son obligatorios.
  - `vigenteEn=<fecha>` devuelve, por concepto y lista, el registro cuya vigencia contiene esa fecha, o ninguno (§6.1).
  - Sin `vigenteEn`, devuelve el historial completo, del más reciente al más antiguo.
  - Para VEN y TAL la resolución es el contrato en proceso `IPrecios` con la misma regla; no pasan por HTTP.
- **`POST /cat/precios`** responde 201:
  - Cuerpo: `{ conceptoId, listaPrecioId, importe, vigenteDesde?, motivo?, autorizacionId? }`. Sin `vigenteDesde` rige desde ahora.
  - **Efecto (§6.1, BR-CAT-002):** inserta un registro nuevo y cierra la vigencia del registro anterior de ese concepto y lista en `vigenteDesde`. No toca ningún documento: las cotizaciones vigentes conservan su precio y las ventas existentes no cambian, porque cada línea guarda copia de lo vendido (BR-VEN-007). El precio nuevo solo lo ve quien consulta después de `vigenteDesde`.
  - **Respuesta:** `{ precio, anterior: { id, importe, vigenteHasta } | null, advertencias: [ { codigo, mensaje } ] }`.
  - **Bajo el costo:** si `importe` es menor que `costoReferencia`, responde 428 hasta que venga autorizado (DEC-116 punto 3).
  - **`advertencias`** (solo para quien tiene `cat.costo.consultar`, porque revelan el costo; DEC-115 punto 5): `cat.precio.bajo_el_costo`, cuando se guarda autorizado, y `cat.precio.bajo_el_margen_minimo`, que no impide guardar.
  - **Errores:**
    - 422 `cat.precio.negativo`;
    - 422 `cat.precio.vigencia_en_el_pasado`: `vigenteDesde` anterior al momento de la petición (los precios pasados no se escriben);
    - 422 `cat.precio.vigencia_traslape`: `vigenteDesde` no es posterior al inicio del precio abierto (incluye uno programado; no hay dos con la misma fecha, DEC-116 punto 5);
    - 422 `cat.precio.concepto_no_valido`: el concepto no existe, está inactivo o es de otro tipo que no admita precio;
    - 422 `cat.lista.inactiva`;
    - 422 `cat.precio.sin_cambio`: mismo importe que el vigente en ese momento.
- **`POST /cat/precios/cambio-masivo`** (§8):
  - Cuerpo: `{ listaPrecioId, alcance: { categoriaId?, marcaId?, conceptoIds?: [id], tipo?: "producto"|"servicio"|"concepto" }, ajuste: { tipo: "porcentaje"|"importe", valor, redondeo?: "centavo"|"0.00"|"0.50" }, vigenteDesde?, motivo, simular?, huella?, autorizacionId? }`. Al menos un criterio de `alcance`.
  - **Simulación previa obligatoria (DEC-116 punto 6):** con `simular: true` calcula sin escribir y devuelve `huella`; aplicar exige esa `huella` (422 `cat.precio.simulacion_requerida` si falta; `cat.precio.simulacion_obsoleta` si ya no corresponde).
  - **Bajo el costo:** si algún resultado queda bajo el costo, aplicar responde 428 hasta que venga autorizado; una sola autorización cubre el cambio simulado (DEC-116 punto 3).
  - **Semántica:** crea una versión nueva por concepto alcanzado, con las mismas reglas de vigencia que `POST /cat/precios`, en **una sola transacción**: o se aplican todos o ninguno. `vigenteDesde` futuro programa el cambio (§8); no puede ser pasado.
  - **Responde 200** `{ cambiados, omitidos: [ { conceptoId, codigo, motivo } ], advertencias: [ { conceptoId, codigo, mensaje } ], vigenteDesde, simulacion, huella, previsualizacion: [ { conceptoId, codigo, importeActual, importeNuevo } ], totales: { cambiados, omitidos, advertencias } }`. Se omiten los conceptos sin precio abierto en esa lista (`sin_precio`) y los que no cambian de importe (`sin_cambio`).
  - **Errores:** 422 `cat.precio.cambio_masivo_vacio` (el alcance no alcanza ningún concepto); 422 `cat.precio.negativo` (algún resultado quedaría negativo; no se aplica nada); 422 `cat.precio.vigencia_en_el_pasado`; 422 `cat.precio.vigencia_traslape`; 422 `cat.lista.inactiva`.
  - **Redondeo (DEC-116 punto 6):** al centavo si se omite o es `centavo`; `0.00` al entero más cercano y `0.50` al medio peso más cercano.
  - **Evento:** `cat.precio.cambiado` por precio creado.

**Importación (§6.2, FR-CAT-013)** (`cat.producto.administrar`; si el archivo trae precios, también `cat.precio.administrar`, duda 15)
- **`POST /cat/importaciones`,** multiparte: `archivo`, `simular` (`true` o `false`, obligatorio; no hay valor por omisión para que una carga no se aplique por error), `huella?` e `id?` (para consultar el avance). Una carga es una importación y se registra en `cat_importacion` aunque sea simulación.
  - **Formato (DEC-116 punto 10, DEC-125 punto 5):** plantilla propia en CSV (UTF-8 o Windows-1252), que se descarga en `GET /cat/importaciones/plantilla`, con las columnas `codigo`, `nombre`, `tipo`, `unidad`, `categoria`, `marca`, `descripcion`, `costo_referencia`, `codigo_barras`, `lista`, `precio`. Máximo 5 MB y 50,000 filas.
  - **Decimales (BR-CAT-006; precisión DEC-219 H-32 B, IT-373):** los importes llevan punto decimal y sin separador de miles. En la columna `precio`, escribir más de dos cifras después del punto es error de la fila (`core.datos_invalidos`), aunque sean ceros: `1.250` se rechaza y no se lee como 1.25. Vale igual para el archivo guardado desde una hoja de cálculo y para el escrito como texto, entre comillas o no. `costo_referencia` no cambia: admite hasta cuatro decimales.
  - **Impuestos (FR-CAT-008; enmienda DEC-296, 2026-12-21):** columna opcional `impuesto` (la 12 y última) con claves de impuestos activos de la empresa separadas por `|` (sin tasas): reemplaza el conjunto del concepto; `-` lo deja sin impuestos. Impuesto por omisión configurable por empresa (parámetro `cat.importacion.impuestos_por_omision`, solo para la importación): lo recibe el concepto **nuevo** sin celda o sin columna; si no hay valor por omisión, celda vacía en un nuevo es error de la fila y sin columna nace sin impuestos; el existente sin celda no cambia. Exige simulación si trae impuestos o aplica el valor por omisión (la huella incluye el parámetro). La respuesta agrega `impuestosAsignados`, `impuestosPorOmision` y `conceptosNuevosSinImpuesto`. Sin cambio de lo vendido ni de precios guardados. Detalle vinculante: `docs/iteraciones/IT-752.md` (raíz del repositorio).
  - **Simulación previa:** si el archivo trae precios o pasa de 5,000 filas, aplicar exige la `huella` de su simulación (`cat.importacion.simulacion_requerida`, `cat.importacion.simulacion_obsoleta`).
  - **Costo:** un archivo con costos exige además `cat.costo.consultar`. Un precio bajo el costo es error de la fila (`cat.precio.requiere_autorizacion`): se captura aparte, con autorización (DEC-116 punto 3).
  - **Proceso:** carga, validación completa y reporte por fila. Si no hay errores y `simular` es `false`, se aplica todo en una sola transacción; si no, no se aplica nada. Hasta 5,000 filas se aplica en la misma petición; con más, en segundo plano (202, estado `procesando`).
  - **Responde 201** `{ id, estado: "simulada"|"aplicada"|"procesando"|"fallida", nombreArchivo, simular, totalFilas, filasCorrectas, filasConError, conceptosCreados, conceptosActualizados, preciosCreados, errores: [ { fila, columna, codigo, mensaje } ], creadoPor: { id, nombre }, creadoEn, aplicadaEn, avance, totalErrores?, huella? }`. En `errores` va un máximo de 100; el resto se consulta con `GET /{id}`.
  - **Importación real con errores:** responde 422 `cat.importacion.con_errores`, no aplica nada y lleva `importacionId` y los primeros errores en `detalle: [ { campo: "fila N", mensaje } ]`.
  - **Otros errores:** 422 `cat.importacion.archivo_no_valido`; 422 `cat.importacion.archivo_demasiado_grande`.
  - **Códigos de error por fila** (los mismos de las altas): `cat.concepto.codigo_repetido`, `cat.codigo.repetido`, `cat.concepto.referencia_no_valida`, `cat.concepto.sin_existencias`, `cat.precio.negativo`, y `cat.importacion.fila_repetida` (la misma clave dos veces en el archivo).
- **`GET /cat/importaciones/{id}?pagina&tamano`:** el mismo objeto; `errores` se pagina (`pagina`, `tamano` aplican a esa lista). `GET /cat/importaciones?pagina&tamano` lista las importaciones sin `errores` (la ruta no está en §5, duda 17).
- **Sin duplicar:** la fila existente se identifica por el `codigo` interno y se actualiza (DEC-115 punto 6); su `tipo` no cambia.

**Permisos de CAT** (los declara el módulo, como en IT-018): `cat.producto.consultar`, `cat.producto.administrar`, `cat.precio.consultar`, `cat.precio.administrar`, `cat.costo.consultar`, `cat.precio.autorizar`. Administrar el catálogo y los precios y autorizar exigen alcance de empresa; por eso un permiso de sucursal no cambia el margen mínimo (DEC-209).

**Dudas para el coordinador**
1. **Estado de aprobación:** el encabezado dice «Aprobada» (DEC-111), pero la tabla de §13 sigue en «Pendiente». — **Resuelta:** DEC-115 (9).
2. **Permiso de lectura de precios y listas:** §5 solo da `cat.precio.administrar`. Un vendedor o el taller que vea el precio en la interfaz necesita leerlo por HTTP, pero VEN y TAL lo resuelven por `IPrecios`. ¿Se agrega `cat.precio.consultar`? — **Resuelta:** DEC-115 (1).
3. **Atributos ampliados:** `cat_producto_detalle` está entre las entidades, pero FR-CAT-002 dice «E1 imágenes; V1 resto». ¿Se omite en E1 el detalle del producto, como lo hace este contrato? — **Resuelta:** DEC-115 (7).
4. **Servicio:** unidad de `duracionEstimada` y si `precioMinimo` impide un precio menor en `cat_precio` (no hay regla; no se aplica). — **Resuelta en parte:** DEC-116 (8), solo la unidad de la duración. Sobre `precioMinimo` no se halló DEC.
5. **`tipo` y `codigo` del concepto:** ¿son inmutables? Cambiar `tipo` de producto a servicio contradice BR-CAT-005 si ya tiene existencias. — **Resuelta:** DEC-115 (4).
6. **Reactivar un concepto inactivo:** §5 solo tiene `/desactivar`; se usa `PUT` con `estado: "activo"`. ¿Se agrega `/reactivar` con bitácora propia? — **Resuelta:** DEC-115 (4).
7. **Cambio de unidad de medida con movimientos:** no hay regla; INV es dueño de los movimientos. Se necesita un contrato (por ejemplo, `IConceptos.TieneOperaciones`) o declarar que no se bloquea. — **Resuelta:** DEC-116 (7).
8. **Autorización (428):** ¿un precio bajo el costo o bajo el margen mínimo debe exigirla? §7 solo habla de advertencia; el margen mínimo se menciona en el alcance pero ningún flujo de §6 lo usa. — **Resuelta:** DEC-116 (3).
9. **Desactivar clasificaciones en uso:** no se dice si se impide. — **Sin DEC que la resuelva** (no se halló en el registro).
10. **Moneda de la lista de precios:** el modelo no la especifica; el contrato la deja en `monedaId` de CORE. Falta saber si hay una sola moneda por empresa. — **Resuelta:** DEC-116 (2).
11. **Precio programado equivocado:** al no haber edición ni borrado, un precio con vigencia futura mal capturado no se puede cancelar. `catalogo-api.md` §3 lista `PUT` para `/cat/precios`, que §5 no incluye y contradiría §6.1. ¿Se agrega `POST /cat/precios/{id}/cancelar` solo para precios aún no vigentes? — **Resuelta:** DEC-116 (4).
12. **Advertencia de precio bajo el costo:** revela el costo a quien no tiene `cat.costo.consultar`. El contrato la oculta; falta confirmar. — **Resuelta:** DEC-115 (5).
13. **Traslape y precios programados:** no se dice si un precio nuevo con vigencia anterior a otro ya programado reemplaza, recorta o se rechaza; el contrato lo rechaza. — **Resuelta:** DEC-116 (5).
14. **Cambio masivo:** tipos de ajuste, redondeo, tope de conceptos por operación y si debe tener simulación previa no están en §5; el contrato solo fija porcentaje e importe fijo, sin simulación. Tampoco se dice si es transaccional (se asumió que sí). — **Resuelta en parte:** DEC-116 (6); sobre el tope de conceptos por operación no se halló DEC.
15. **Permiso de importar precios:** ¿basta `cat.producto.administrar`, o se exige también `cat.precio.administrar`? — **Resuelta:** DEC-115 (6).
16. **Formato de importación (X-08):** columnas, formato (hoja de cálculo o texto) y tamaño máximo; con 50 000 conceptos, ¿es síncrona o en segundo plano? — **Resuelta en parte:** DEC-116 (10) y DEC-125 (5); sobre el tamaño máximo no se halló DEC.
17. **Rutas faltantes en §5:** impuestos (FR-CAT-008: listar y asignar; el contrato solo recibe `impuestoIds`), margen mínimo (FR-CAT-011, que exige `cat.costo.consultar`) y equivalencias generales (FR-CAT-015, de carácter PROPUESTO) están en el alcance y en las entidades, pero no tienen ruta. Tampoco hay `GET` de la lista de importaciones. — **Resuelta:** DEC-115 (2).
18. **Importación y duplicados:** clave de coincidencia y si actualiza. — **Resuelta:** DEC-115 (6).
19. **Precios con impuesto incluido o desglosado:** pregunta abierta 1 de §12; el valor y el código del parámetro de CORE están pendientes, y también los tratamientos de impuestos (claves, tasas), que son de FIS. — **Resuelta en parte:** DEC-116 (1) y DEC-125 (6), el precio con impuesto incluido; claves y tasas no las resuelve ninguna de las dos.
20. **Concepto «concepto» (FR-CAT-017):** el requisito es de E2 y PROPUESTO, aunque §3 lo incluye y el diccionario ya tiene el tipo. El contrato lo admite desde E1. — **Resuelta:** DEC-116 (9).

## 6. Flujos

1. Precio vigente: para un concepto y una lista, el registro cuya vigencia contiene la fecha; un cambio inserta un registro nuevo y cierra la vigencia del anterior; nunca se edita un precio pasado.
2. Importación: carga, validación completa, reporte por fila; si no hay errores y no es simulación, se aplica en una sola transacción.
3. Búsqueda: por código exacto, código de barras exacto y texto; la extensión automotriz agrega sus propias fuentes al mismo resultado mediante un contrato (`IFuenteBusqueda`).

## 7. Validaciones

- Código interno único por empresa; códigos de barras únicos por empresa.
- Un servicio o concepto comercial no maneja existencias.
- Concepto con operaciones: no se elimina.
- Precio no negativo; por debajo del costo exige autorización y por debajo del margen mínimo advierte (DEC-116 punto 3).
- Vigencias de un mismo concepto y lista sin traslape.

## 8. Excepciones y recuperación

- Importación con errores: no aplica nada.
- Cambio masivo de precios: crea versiones nuevas; se puede programar con vigencia futura.
- Concepto sustituido: la búsqueda muestra el sustituto.

## 9. Seguridad

El costo de referencia y el margen exigen `cat.costo.consultar`; cambiar el margen mínimo, además, `cat.precio.administrar` con alcance de empresa (DEC-209). Los cambios de precio quedan en bitácora con valor anterior y nuevo.

**Enmienda DEC-296 (2026-12-21, dueño).** Impuestos en la importación: columna `impuesto` e impuesto por omisión configurable (§5.1, bloque «Importación»; construcción IT-752).

**Enmienda DEC-212 (N-09, IT-248).** La bitácora anota el margen mínimo en el campo `margenMinimo` y lo declara reservado: `GET /core/bitacora` entrega `"[oculto]"` en su lugar a quien no tiene `cat.costo.consultar`, en valores anteriores y nuevos. En los registros de margen anteriores se oculta igual el campo `porcentaje`, solo en esa entidad. Deja sin efecto, solo para el margen, la precisión IT-158 de SPEC-CORE-002 §9.

## 10. Pruebas

Unitarias: resolución de precio vigente; redondeo con impuesto incluido y desglosado. Integración: código repetido; cambio de precio sin efecto en documentos existentes; importación todo o nada; búsqueda en 1 segundo con 50 000 conceptos. Aceptación: AC-CAT-01, 02.

## 11. Plan técnico

| Elemento | Detalle |
|---|---|
| Entidades | `Concepto`, `ProductoDetalle`, `ServicioDetalle`, `Codigo`, `Categoria`, `Marca`, `UnidadMedida`, `Impuesto`, `ListaPrecio`, `Precio`, `MargenMinimo`, `Equivalencia`, `Importacion` |
| Contratos | `Catalogo.Contratos.IConceptos`, `IPrecios`, `IFuenteBusqueda` |
| Casos de uso | `CrearConcepto`, `EditarConcepto`, `DesactivarConcepto`, `DefinirPrecio`, `CambiarPreciosMasivo`, `ImportarConceptos`, `BuscarConceptos` |
| Rutas (DEC-067) | grupo `Conceptos`, grupo `Clasificaciones`, grupo `ListasPrecio`, grupo `Precios`, grupo `Importaciones` |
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
| Dueño del producto | 2026-12-01 | Aprobada (DEC-111) |

**Dudas técnicas resueltas en DEC-115.** Las de negocio se le preguntaron a Ortega el 2026-12-01.

**Decisiones de negocio (DEC-116, Ortega, 2026-12-01):**
1. Cada lista de precios indica si su precio incluye impuesto. Por omisión, **la de mostrador lo incluye**.
2. En E1 solo hay moneda **MXN**, con el campo de moneda preparado para el futuro.
3. **Un precio bajo el costo exige autorización (428).** Uno bajo el margen mínimo solo genera una advertencia.
4. Un precio programado a futuro se **cancela** antes de entrar en vigor; no se edita. La cancelación queda en bitácora.
5. Dos precios programados con la misma fecha no se permiten. Rige el de fecha de inicio más reciente que ya esté vigente.
6. **Cambio masivo:** por porcentaje o por importe sobre un filtro (categoría, marca o lista), con redondeo configurable (a .00 o a .50), simulación previa obligatoria y aplicación de todo o nada.
7. **Si un producto ya tiene movimientos, su unidad de medida no cambia.** Se crea un producto nuevo o una equivalencia.
8. La duración de los servicios se expresa en **minutos**.
9. El tipo «concepto» (FR-CAT-017) entra en **E2**.
10. **Importación:** plantilla CSV o Excel propia. Se procesa de inmediato hasta 5,000 filas y en segundo plano por encima de esa cifra.

## 14. Estado de implementación (2026-12-05)

Esta sección no cambia alcance, contratos, reglas ni estados de aprobación. Describe lo que se verificó leyendo `origin/main` (`7327850a`): código, migraciones, nombres de pruebas, la matriz de trazabilidad y las auditorías de `docs/hallazgos/2026-12-05-*.md`. No se compiló, no se corrieron pruebas ni se consultó la CI. Los defectos de las auditorías se hallaron por lectura, sin reproducirlos.

**Construido**
- Rutas de `/api/v1/cat` (`src/backend/Modulos/Catalogo/Catalogo.Api/`): conceptos con desactivar, reactivar, historial y equivalencias (`RutasDeConceptos.cs`); categorías, marcas, unidades e impuestos (`RutasDeClasificaciones.cs`); listas, precios, cambio masivo, cancelación y márgenes mínimos (`RutasDePrecios.cs`); importaciones con plantilla (`RutasDeImportaciones.cs`, `ProcesadorDeImportaciones.cs`).
- Tablas: las quince `cat_*` de `database/migrations/cat/0001` y `0002` (importación en segundo plano).
- Contratos `IConceptos`, `IPrecios` e `IFuenteBusqueda` (`Catalogo.Contratos/Contratos.cs`). Eventos declarados en `DeclaracionCatalogo.cs`: `cat.concepto.creado`, `.actualizado` y `cat.precio.cambiado`.
- Los identificadores de tres partes `cat.*` citados en esta especificación aparecen como literal en el código (búsqueda de texto).
- La importación lee CSV; un `.xlsx` o `.xls` se rechaza pidiendo guardarlo como CSV (`Catalogo.Aplicacion/Importaciones.cs`, `MensajeDeExcel`; DEC-125 punto 5).
- Con el módulo apagado solo responden las lecturas históricas (`Pruebas/Integracion/Catalogo/LecturaHistoricaCatalogoPruebas.cs`).
- Pantallas en `src/frontend/aplicacion/src/app/catalogo/`, con rutas en `ter-cat/rutas.ts` bajo la bandera `terCat`, encendida en `app/entorno.ts`.

**Pruebas (según `09-testing/matriz-trazabilidad.md`, «Verificación de CAT, TER y VEN»)**
- `CP-CAT-01` (`Ventas/CambioDePrecioSobreLoEmitidoPruebas.cs`), `CP-CAT-02` (`Catalogo/ImportacionDeCienProductosPruebas.cs`), `CP-CAT-50` y `CP-CAT-51` (`Catalogo/ConceptosPruebas.cs`): cubiertos.
- `CP-CAT-52`: parcial en la corrida normal (10,000 conceptos); la de 50,000 solo corre con `PLATAFORMA_VOLUMEN_REN=1`.

**Defectos abiertos al redactar**
- `2026-12-05-catalogo.md`: H2 (importar un código de barras borra los demás), H3 (`12,50` se guarda como 1250), H7 (la simulación aprueba filas que al aplicar fallan) y H9 (el historial filtra después de paginar), asignados a IT-302; H8 (dos ediciones simultáneas pueden formar un ciclo de sustitutos), en la lista de IT-303. H4 (la búsqueda de mostrador por texto no usa la descripción) toca un contrato de CAT y está en IT-303. Ninguna de las dos iteraciones estaba integrada.
- `2026-12-05-pantallas-2.md`: B1 y B2 (`catalogo/selector-concepto.ts`), E1 y E2 (`catalogo/importacion.ts`). No se encontró ficha `IT-3xx` que nombre esos archivos.

**Pendiente o fuera de E1**
- Tipo «concepto» (FR-CAT-017, `CP-CAT-53`): E2. Precios por sucursal (BR-CAT-003): V2.
