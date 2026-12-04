# Importación de clientes y proveedores — contrato propuesto

| | |
|---|---|
| Estado | Trasladado a SPEC-TER-001 §14, **propuesta pendiente de aprobación**. No autoriza a programar (DEC-032). Preguntas respondidas en DEC-204 (D-11). Donde este borrador difiera de §14, vale §14 |
| Módulo | TER |
| Base | SPEC-TER-001 §11, paso 7 del orden (importación de terceros); `04-architecture/integraciones.md` (importación de hojas de cálculo, E1); `01-discovery/analisis-brechas.md` G-CORE-13; SPEC-CAT-001 §5.1 y DEC-115, DEC-116, DEC-125, DEC-128 |
| Fecha | 2026-12-04 |

Donde dice (P*n*) hay una pregunta de §13; sus recomendaciones fueron aceptadas (DEC-204) y P12 está resuelta.

## 1. Alcance

Incluye: carga inicial y recargas de terceros con rol cliente o proveedor desde una plantilla CSV propia; datos generales, un contacto principal, una dirección y condiciones comerciales básicas; simulación, reporte por fila y consulta de cargas.

No incluye: saldos iniciales de clientes o proveedores, líneas de crédito y saldos a favor (FIN); existencias iniciales (INV); datos fiscales para el comprobante (FIS); unidades del cliente y vehículos (TER unidades, AUT); documentos adjuntos; varios contactos o direcciones por fila; fusión de duplicados (V1); lectura directa de Excel (la importación de E1 es solo CSV, DEC-128). De G-CORE-13, este contrato cubre únicamente clientes y proveedores.

TER no lee tablas de otros módulos: la lista de precios se valida por el contrato de CAT (DEC-115, punto 3) y la moneda y los usuarios por los de CORE. El núcleo no conoce el giro ni lo fiscal mexicano.

## 2. Rutas

Prefijo `/api/v1/ter`. Convenciones de `catalogo-api.md` §1.

| Método | Ruta | Permiso | Idempotente |
|---|---|---|---|
| POST | `/importaciones` (multiparte: `archivo`, `simular`, `huella?`, `id?`) | `ter.tercero.importar` | Sí |
| GET | `/importaciones/plantilla` | `ter.tercero.importar` | No |
| GET | `/importaciones?pagina&tamano` | `ter.tercero.importar` | No |
| GET | `/importaciones/{id}?pagina&tamano` | `ter.tercero.importar` | No |

- `simular` es obligatorio, sin valor por omisión.
- `id` es opcional: lo elige la terminal para consultar el avance mientras la petición sigue abierta (como DEC-137, H7, en CAT).
- Empresa y sucursal salen de la sesión. Una importación de otra empresa responde 404 `core.no_existe`.
- No hay `PUT` ni `DELETE` de una importación, ni deshacer: un tercero no se borra (BR-TER-002); lo cargado por error se corrige con otra carga o se inactiva a mano.

**Objeto** (análogo al de CAT): `{ id, estado: "simulada"|"procesando"|"aplicada"|"fallida", nombreArchivo, simular, huella?, totalFilas, filasCorrectas, filasConError, filasConAdvertencia, tercerosCreados, tercerosActualizados, filasSinCambio, errores: [ { fila, columna, codigo, mensaje } ], advertencias: [ misma forma ], totalErrores?, avance, creadoPor: { id, nombre }, creadoEn, aplicadaEn }`. `POST` y la lista siguen a CAT: 201 en simulación o aplicación inmediata, 202 si queda en cola, hasta 100 errores en la respuesta, hasta 10,000 guardados; la lista no trae errores.

## 3. Permisos y roles

Permiso nuevo `ter.tercero.importar`, alcance de empresa, sembrado solo en «Administrador de empresa» (P1). Además, según el contenido del archivo:

| Si el archivo | Exige también |
|---|---|
| Siempre | `ter.tercero.crear` y `ter.tercero.editar` |
| Trae columnas de condiciones con algún valor | `ter.tercero.condiciones` |

Falta de permiso: 403 `core.permiso.denegado`, sin registrar la carga. El permiso se comprueba al recibir el archivo; la carga en segundo plano queda a nombre de quien la envió.

La importación **no** inactiva, reactiva, bloquea ni desbloquea terceros, y **no quita** roles: son acciones con permiso y motivo propios.

**Roles del tercero:** columna `roles`, uno o varios de `cliente` y `proveedor`, separados por `|`. En un tercero existente, los roles del archivo se **agregan**. `prospecto` no se admite en la importación (P2).

## 4. Formato y columnas

CSV con la misma lectura que CAT: UTF-8 con o sin BOM, o Windows-1252 si no es UTF-8 válido; separador coma o punto y coma según el encabezado; comillas según RFC 4180. La plantilla descargable trae solo encabezados, en UTF-8 con BOM. Un `.xlsx` o `.xls` se rechaza con el mensaje de guardarlo como CSV. Columna desconocida o falta de una columna obligatoria: se rechaza el archivo completo. Máximo 50,000 filas y 5 MB.

Una fila es un tercero.

| Columna | Obligatoria | Destino y regla |
|---|---|---|
| `clave_externa` | Columna sí; valor sí | Clave con la que el negocio identifica al tercero en su archivo; hasta 50; única en el archivo y por empresa. Requiere columna nueva (§7, P3) |
| `nombre` | En tercero nuevo | Hasta 200 |
| `tipo_persona` | No | `fisica` o `moral`. Vacío en un nuevo: la ficha nace `incompleto`, igual que el alta rápida (P4) |
| `nombre_comercial` | No | Hasta 200 |
| `identificador_fiscal` | No | Hasta 20; se recorta y pasa a mayúsculas. TER no valida su formato |
| `roles` | En tercero nuevo | `cliente`, `proveedor` o ambos (P2) |
| `clasificacion` | No | Clave de `ter_clasificacion` activa. La importación no crea clasificaciones |
| `contacto_nombre` | No | Vacío con algún dato de contacto: se usa `nombre` |
| `contacto_puesto` | No | Hasta 100 |
| `telefono`, `telefono_alterno` | No | Hasta 30 |
| `correo` | No | Hasta 200 |
| `direccion_tipo` | Si hay otro dato de dirección | `fiscal`, `entrega` o `cobranza` |
| `calle`, `numero_exterior`, `numero_interior`, `colonia`, `municipio`, `estado`, `codigo_postal`, `pais`, `referencias` | No | Largos de `ter_direccion`. `codigo_postal` es texto: conserva ceros a la izquierda |
| `lista_precio` | No | Clave de lista activa de CAT; solo con rol cliente |
| `descuento_porcentaje`, `descuento_tope` | No | Punto decimal, hasta cuatro decimales; descuento de 0 a 100; tope mayor que 0 y hasta 100 (DEC-116) |
| `descuento_desde`, `descuento_hasta` | No | `AAAA-MM-DD`; exigen porcentaje; `hasta` no anterior a `desde`. La zona horaria es la de la sucursal |
| `condiciones_pago` | No | Texto hasta 500; solo con rol proveedor |
| `plazo_entrega_dias` | No | Entero de 0 en adelante; solo con rol proveedor |
| `moneda` | No | Clave de moneda de CORE; solo con rol proveedor |

No hay columnas de vendedor asignado, consentimiento ni preferencia de contacto (P5, P6). El consentimiento de comunicaciones de un contacto importado queda en falso.

**Celdas vacías:** en un tercero existente significan «sin cambio». La importación no borra datos (P7).

## 5. Validación previa y simulación

1. **Del archivo** (rechazo total, sin registrar filas): vacío, tipo no admitido, sin encabezado, columna desconocida o faltante, más de 50,000 filas o de 5 MB.
2. **De cada fila:** forma, largos, caracteres de control, enumerados, referencias, coherencia entre roles y condiciones, identificación (§7). Se reportan **todos** los errores de todas las filas, no solo el primero. Las reglas son las mismas del alta y del cambio por pantalla; no se duplican con otro criterio.
3. **Simulación obligatoria** (P8): aplicar exige la `huella` (SHA-256 del archivo) devuelta por una simulación. Sin ella, 422 `ter.importacion.simulacion_requerida`; si el archivo difiere, 422 `ter.importacion.simulacion_obsoleta`.
4. Al aplicar se valida otra vez contra los datos del momento. **Todo o nada:** con un solo error no se escribe ningún tercero, contacto, dirección ni condición; el registro de la carga queda `fallida` y consultable.

La simulación no escribe datos de terceros, bitácora ni eventos de terceros; solo el registro de la carga.

## 6. Errores y advertencias

Errores del archivo o de la operación (422):

| Código | Cuándo |
|---|---|
| `ter.importacion.archivo_no_valido` | Vacío, formato, encabezado o columnas |
| `ter.importacion.archivo_demasiado_grande` | Filas o bytes por encima del máximo |
| `ter.importacion.simulacion_requerida` / `.simulacion_obsoleta` | §5.3 |
| `ter.importacion.con_errores` | Carga real con errores; lleva `importacionId` y los primeros en `detalle: [ { campo: "fila N", mensaje } ]` |

Errores por fila (bloquean la carga). `fila` es el número de renglón en la hoja, con el encabezado como 1.

| Código | Cuándo |
|---|---|
| `core.datos_invalidos` | Obligatorio ausente, largo, fecha, número o enumerado mal formado |
| `ter.importacion.fila_repetida` | `clave_externa` o identificador fiscal no genérico repetido en el archivo |
| `ter.importacion.coincidencia_ambigua` | Los datos de la fila apuntan a dos fichas distintas (§7) |
| `ter.tercero.identificador_fiscal_repetido` | El identificador es de otra ficha |
| `ter.tercero.clasificacion_no_valida`, `ter.tercero.rol_no_valido` | Referencia o rol no admitido |
| `ter.tercero.publico_general_no_editable` | La fila apunta al público en general (BR-TER-005): no se toca por importación |
| `ter.direccion.tipo_no_valido`, `ter.contacto.sin_medio` | Contacto o dirección incoherentes |
| `ter.condicion.rol_no_asignado`, `.porcentaje_fuera_de_rango`, `.tope_fuera_de_rango`, `.vigencia_incoherente`, `.lista_no_existe`, `.moneda_no_valida` | Los de condiciones por pantalla |

Advertencias (no bloquean; se listan en la simulación y quedan guardadas): `ter.importacion.posible_duplicado` (teléfono exacto o nombre parecido con otra ficha o con otra fila), `ter.importacion.ficha_incompleta` (sin tipo de persona), `ter.importacion.tercero_inactivo` (la fila actualiza una ficha inactiva, que sigue inactiva).

El mensaje de un error no repite teléfonos, correos ni identificadores: cita fila y columna.

## 7. Duplicados e identificación de la fila

A diferencia del concepto de CAT, el tercero **no tiene un código propio**: es la principal decisión (P3). Propuesta: columna nueva `clave_externa` en `ter_tercero`, opcional en el modelo, única por empresa, comparada sin distinguir mayúsculas; obligatoria en la importación. Implica migración de TER y cambio en el diccionario de datos.

Resolución de cada fila, en este orden:

1. `clave_externa` existe: **actualiza** esa ficha. Si el identificador fiscal de la fila (no genérico) es de otra, error `identificador_fiscal_repetido`.
2. No existe, pero el identificador fiscal no genérico es de una ficha **sin** `clave_externa`: actualiza esa ficha y le asigna la clave (P9). Si ya tiene otra clave: error `coincidencia_ambigua`.
3. Ninguna coincide: **crea**. Si además hay teléfono exacto o nombre parecido (criterio de §5.1 de SPEC-TER-001), se crea y se advierte; en la importación nunca se une por nombre ni por teléfono (BR-TER-001 solo trata como duplicado el identificador fiscal; P10). Aplicar con advertencias equivale al `confirmaDistinto` del alta.

Un mismo negocio que es cliente y proveedor va en **una** fila con los dos roles. Dos archivos separados funcionan si comparten `clave_externa` o identificador fiscal: la segunda carga agrega el rol.

**Contacto y dirección en una actualización** (P11): el contacto de la fila actualiza al principal activo; si no hay, se crea como principal. La dirección actualiza la única activa de ese tipo; si no hay, se crea; si hay varias, error `coincidencia_ambigua`.

**Identificadores genéricos:** los aporta FIS por `IIdentificadoresGenericos` (DEC-115, punto 8). La implementación se construyó en IT-143; la lista la confirma el contador antes de la carga real (P12). TER no la fija.

## 8. Idempotencia

- `Idempotency-Key` con las reglas de SPEC-CORE-002 §5.1: misma clave y cuerpo, la respuesta guardada; otro cuerpo, 422 `core.idempotencia.cuerpo_distinto`. La ruta declara su tope de 5 MB para que la clave no corte en 1 MB (IT-088).
- Repetir el mismo archivo con otra clave **no duplica**: las filas se resuelven por §7 y la que no cambia nada cuenta en `filasSinCambio`, sin subir `version`, sin bitácora y sin evento.
- Un `id` ya usado: 422 `core.datos_invalidos` en `id`.

## 9. Transacción, eventos y bitácora

Una sola transacción por carga. Cada tercero creado o cambiado deja bitácora con valores anteriores y nuevos (BR-CORE-003) y publica en la misma transacción `ter.tercero.creado` o `ter.tercero.actualizado` (regla dura 11), con la misma forma que por pantalla. La carga se registra en una tabla nueva `ter_importacion`, análoga a `cat_importacion`.

El archivo contiene datos personales: se guarda solo mientras está en cola y se borra al terminar, sea cual sea el resultado (P13). Nunca se escribe en los registros del servidor.

## 10. Segundo plano

Como CAT (DEC-116, punto 10): hasta 5,000 filas se aplica en la petición; por encima, responde 202 `procesando` y un proceso de TER la aplica, una a la vez y en orden.

- `avance` de 0 a 99 mientras corre y 100 al terminar, publicado en una operación aparte.
- Tras una detención del servidor, la carga en cola se retoma; una inmediata interrumpida pasa a `fallida` con el aviso de que no se aplicó nada. Tres fallos inesperados: `fallida`.
- La simulación es siempre síncrona, también con 50,000 filas. La búsqueda de nombre parecido del alta compara fila contra candidatos (hasta 20,000): para la importación debe resolverse por lotes, sin truncar en silencio, y medirse con volumen (P14).

## 11. Pantalla

Asistente igual al de catálogo: descargar plantilla, elegir archivo, simular, ver totales, errores y advertencias paginados, aplicar (habilitado solo tras simular el mismo archivo sin errores), avance y lista de cargas. Operable por teclado según el Design System.

## 12. Casos de prueba propuestos

Datos sintéticos en todas las pruebas. La importación toca varias tablas con permisos y concurrencia: iteración **compleja** (DEC-104).

| # | Caso | Resultado esperado |
|---|---|---|
| 1 | Plantilla descargada | Solo encabezados, con BOM, en el orden de §4 |
| 2 | 100 filas, 2 con `clave_externa` repetida | No se crea ninguno; el reporte señala las filas (análogo a AC-CAT-02) |
| 3 | Simular un archivo correcto | Totales y `huella`; cero cambios en terceros, bitácora y eventos |
| 4 | Aplicar sin `huella` o con otro archivo | 422 de simulación requerida u obsoleta |
| 5 | Aplicar un archivo correcto con cliente, proveedor y ambos | Fichas, roles, contacto principal, dirección, condiciones, bitácora y eventos |
| 6 | Repetir el mismo archivo con otra clave | Cero creados, cero actualizados, todas sin cambio; ningún evento |
| 7 | Misma `Idempotency-Key` y cuerpo / otro cuerpo | Respuesta guardada / 422 |
| 8 | Archivo mayor de 1 MB y menor de 5 MB con clave | Se acepta |
| 9 | Fila con identificador fiscal de una ficha sin clave; y de una con otra clave | Actualiza y asigna clave; error ambiguo |
| 10 | Teléfono o nombre parecido a una ficha existente | Se crea y queda la advertencia |
| 11 | Archivo de proveedores sobre clientes ya cargados | Se agrega el rol; no se quita el anterior |
| 12 | Celdas vacías en una actualización | No borran valores |
| 13 | Fila que apunta al público en general | Error; no cambia |
| 14 | Condiciones sin el rol que corresponde, porcentaje fuera de rango, vigencia invertida, lista inactiva | Un error por fila con su código |
| 15 | Sin permiso de importar; con condiciones y sin `ter.tercero.condiciones` | 403; nada escrito |
| 16 | Dos empresas con la misma `clave_externa`; consultar la carga de otra empresa | Conviven; 404 |
| 17 | Alta por pantalla del mismo identificador mientras la carga está en cola | La carga falla completa con el error en esa fila, sin duplicar |
| 18 | 5,001 filas | 202, avance consultable, aplicada completa; contenido borrado |
| 19 | Detener el servidor a media carga | Nada a medias; se retoma o queda `fallida` |
| 20 | 50,001 filas, `.xlsx`, columna desconocida, Windows-1252, punto y coma | Tres rechazos; dos lecturas correctas con acentos |
| 21 | Medición con 50,000 filas sobre una base ya poblada | Tiempo y memoria registrados contra el límite que se fije (P14) |

Mutaciones que deben morir (DEC-110): quitar la comprobación de permiso por columnas; quitar el filtro de empresa al resolver la clave; aplicar filas correctas cuando otra tiene error; omitir la comprobación de huella; tratar una celda vacía como borrado.

## 13. Preguntas para el dueño (respondidas)

D-11 se aceptó con las respuestas de su tabla (DEC-204): P1 a P11, P13 y P14, según la recomendación. P12: resuelta por DEC-115 (8) e IT-143; la confirmación de la lista queda con el contador (CO-34). P14: la cifra real la entrega el negocio fuera del repositorio (CL-13). P15: D-10 aceptada, enmienda aparte a SPEC-FIN-001 con la misma clave externa. P16: sí, D-11.

| # | Pregunta | Recomendación |
|---|---|---|
| P1 | ¿Quién puede importar? | Permiso propio `ter.tercero.importar`, solo para «Administrador de empresa»: una carga cambia miles de fichas |
| P2 | ¿Se importan prospectos? | No en E1; los prospectos son de CRM en V1 (FR-CRM-008) |
| P3 | ¿Cómo se reconoce a un tercero ya cargado? ¿El negocio tiene un número de cliente y de proveedor propio? | `clave_externa` obligatoria en el archivo. Si cliente y proveedor usan numeraciones distintas que chocan, anteponerles un prefijo en el archivo. Alternativa más pobre: solo identificador fiscal, que deja sin recarga segura a quien no lo tiene |
| P4 | ¿Se aceptan fichas sin tipo de persona? | Sí, marcadas `incompleto`, para no frenar la carga ni inventar el dato |
| P5 | ¿Se importa el vendedor asignado? | No en la primera versión; se asigna en pantalla |
| P6 | ¿Se importa el consentimiento de comunicaciones? | No: sin evidencia por contacto queda en falso |
| P7 | ¿Una celda vacía borra el dato? | No. Borrar se hace en pantalla |
| P8 | ¿Simulación previa obligatoria siempre? | Sí, también en archivos chicos: son datos personales y no hay deshacer |
| P9 | Si el identificador fiscal coincide con una ficha capturada a mano, ¿se actualiza? | Sí, y se le asigna la clave; el archivo pisa solo las celdas con valor |
| P10 | ¿Un nombre parecido o un teléfono igual bloquea la carga? | No: advertir. La fusión es de V1, así que conviene depurar el archivo antes de aplicar |
| P11 | ¿Basta un contacto y una dirección por tercero en la carga? | Sí; los demás se capturan en pantalla |
| P12 | ¿Qué identificadores fiscales son genéricos y quién los aporta? | Que FIS implemente el contrato antes de la carga real; la lista la confirma el contador. No fijarla en TER |
| P13 | ¿Se conserva el archivo cargado? | No: solo el nombre, la huella, los totales y los errores. El original lo guarda el negocio |
| P14 | ¿Cuántos clientes y proveedores hay y cuánto puede tardar la carga? | Mantener 5,000 y 50,000 como en catálogo y medir; ajustar con la cifra real, que no va al repositorio |
| P15 | ¿Hay saldos iniciales por cobrar o por pagar y líneas de crédito que cargar? | Tratarlos en una especificación aparte de FIN, después de esta carga y usando la misma `clave_externa` |
| P16 | ¿Entra en E1 antes de la apertura? | Sí: `integraciones.md` la marca E1 y el paso 7 de SPEC-TER-001 la incluye. Aprobarla como adición a SPEC-TER-001 antes de planear la iteración |

## 14. Lo que habría que actualizar si se aprueba

La adición ya está redactada en SPEC-TER-001 §14, y su §14.13 lista lo que falta en otros documentos.

SPEC-TER-001 (§4, §5, §7 y §10), diccionario de datos y modelo físico (`clave_externa`, `ter_importacion`), `catalogo-api.md` (rutas y códigos de error), `permisos.md`, requisitos y criterios de aceptación (hoy no hay un requisito FR-TER ni un criterio propio para esta importación) y el registro de decisiones.
