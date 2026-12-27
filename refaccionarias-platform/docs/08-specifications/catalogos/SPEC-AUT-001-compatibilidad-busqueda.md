# SPEC-AUT-001 — Catálogo automotriz, compatibilidad y búsqueda

| | |
|---|---|
| **Aprobación DEC-207 (2026-12-04)** | **Aprobada** la sección final, vehículo en la cotización (V3 pendiente). Prevalece sobre las notas «pendiente de aprobación» de esas secciones |
| Módulo | AUT |
| Entrega | E1 (unidades pesadas en E2) |
| Estado | **Aprobada** el 2026-12-02 por el dueño del producto (DEC-127) |
| Depende de | SPEC-CAT-001, SPEC-TER-001 |
| Decisiones | ADR-008; DEC-049 |
| Enmienda | Al final, el vehículo de la búsqueda en la cotización: **Propuesta, pendiente de aprobación** (D-13, DEC-204). No autoriza a programar (DEC-032) |

## 1. Objetivo

Que el vendedor encuentre la parte correcta para un vehículo concreto, por número o por vehículo, sin depender de su memoria.

## 2. Alcance

Incluye: Taxonomía vehicular; partes de referencia; aplicaciones; vínculo con conceptos; números alternos y normalización; referencias cruzadas; buscador; navegación por vehículo; ficha de parte; datos de vehículo de la unidad; importación por versiones.

No incluye: Catálogo licenciado, decodificación de número de serie y placa, partes usadas (futuro).

## 3. Requisitos, reglas e historias

| Tipo | Identificadores |
|---|---|
| Requisitos | FR-AUT-001 a 012 |
| Reglas | BR-AUT-001 a 008 |
| Historias | US-AUT-001 a 006 |
| Casos de uso | UC-AUT-01, 02 |
| Criterios de aceptación | AC-AUT-01 a 04; CP-AUT-50 a 53 |

## 4. Entidades y modelo de datos

`aut_marca_vehiculo`, `aut_modelo_vehiculo`, `aut_configuracion`, `aut_tipo_parte`, `aut_parte_referencia`, `aut_aplicacion`, `aut_vinculo_concepto`, `aut_numero_alterno`, `aut_referencia_cruzada`, `aut_regla_normalizacion`, `aut_sinonimo`, `aut_version_catalogo`, `aut_unidad_vehiculo`. Responsabilidad de cada tabla en `05-data-model/catalogo-tablas.md`; convenciones en `05-data-model/modelo-fisico.md`.

## 5. Contratos de API

Convenciones en `04-architecture/catalogo-api.md` §1.

| Operación | Ruta | Permiso |
|---|---|---|
| Navegación | `GET /aut/vehiculos/marcas`, `/modelos?marcaId=`, `/configuraciones?modeloId=&anio=` | `cat.producto.consultar` |
| Búsqueda | `GET /aut/busqueda?q=&configuracionId=` | `cat.producto.consultar` |
| Partes por vehículo | `GET /aut/configuraciones/{id}/partes?tipoParteId=` | `cat.producto.consultar` |
| Ficha | `GET /aut/partes/{conceptoId}/ficha` | `cat.producto.consultar` |
| Aplicaciones y referencias | `GET`, `POST`, `PUT /aut/aplicaciones`, `/referencias-cruzadas`; `POST /aut/aplicaciones/{id}/revisar` | `aut.compatibilidad.revisar` |
| Versiones | `POST /aut/versiones` (paquete); `POST /{id}/activar`; `GET` | `aut.catalogo.importar` |
| Vehículo de la unidad | `GET`, `PUT /aut/unidades/{unidadId}/vehiculo` | `ter.unidad.administrar` |

### 5.1 Contrato detallado (coordinador, DEC-076 A; contrato primero)

Lo fija el coordinador para que la interfaz y el servidor se construyan en paralelo. No cambia el alcance ni las reglas de §6 a §9. Lo que el servidor descubra que no cuadra se reporta como precisión y no se inventa. El diccionario de datos no detalla ninguna tabla `aut_`; los objetos de este contrato se proponen a partir de FR-AUT-001 a 012, `modelo-logico.md` §4 y `catalogo-tablas.md` y se confirman al escribir el modelo físico. No se inventan marcas, modelos, motores, aplicaciones ni fuentes de catálogo: todo valor del negocio que falta está marcado como pendiente y las semillas quedan vacías.

**Convenciones comunes**
- **Listas:** `{ datos, pagina, tamano, total }`, con tamaño máximo 200.
- **`PUT`:** exige `version`. Una versión vieja responde 409 `core.version_obsoleta`. Las acciones (`/revisar`, `/activar`, `/descartar`) también envían `version`.
- **Idempotencia (regla dura 11):** toda escritura que crea o cambia un documento acepta el encabezado `Idempotency-Key` (1 a 64 caracteres), con las reglas de SPEC-CORE-002 §5.1: misma clave y mismo cuerpo, la respuesta guardada; misma clave con otro cuerpo, 422 `core.idempotencia.cuerpo_distinto`. Aplica a todas las escrituras de este contrato, incluida la carga de una versión (el «cuerpo» de una carga es el número de versión más el hash del archivo).
- **Fechas y enumerados:** fechas ISO 8601 con zona; los enumerados viajan en camelCase.
- **Aislamiento (regla dura 4):** la empresa sale de la sesión; ninguna ruta ni cuerpo acepta `empresaId` ni `sucursalId`. Los objetos del catálogo llevan `origen: "plataforma"|"empresa"` (duda 1). Un recurso de otra empresa responde 404 `core.no_existe`. Un objeto con `origen: "plataforma"` no se edita desde una empresa (§9): 422 `aut.catalogo.de_plataforma`.
- **Bitácora (BR-CORE-003):** todo alta, cambio, revisión, retiro, activación y descarte queda en bitácora con valor anterior y nuevo, sin secretos. La revisión de una aplicación guarda además quién y cuándo (§9).
- **Eventos (misma transacción):** `aut.aplicacion.registrada|actualizada|revisada`, `aut.referencia_cruzada.registrada|actualizada`, `aut.vinculo.registrado|actualizado`, `aut.numero_alterno.registrado|actualizado`, `aut.version.activada`, `aut.unidad_vehiculo.actualizado`. Los eventos de AUT no están aún en la lista de `catalogo-api.md` (duda 12). Cargar una versión no publica un evento por fila: publica uno por versión.
- **Errores comunes:** 400 `core.peticion_mal_formada`; 401; 403 `core.permiso.denegado` y `core.modulo.deshabilitado`; 404 `core.no_existe`; 422 `core.datos_invalidos` con `detalle: [ { campo, mensaje } ]`. Los códigos propios usan el prefijo `aut.` y llevan en `detalle` la regla BR cuando aplica.
- **428:** ninguna ruta de AUT exige autorización de excepción.
- **Sin borrado:** no existe `DELETE` de aplicación, referencia, vínculo, versión ni vehículo de unidad (una aplicación errónea se retira con `estado: "retirada"`). Un `DELETE` responde 405.
- **Núcleo sin giro (regla dura 2) y dirección de dependencias:** AUT extiende a CAT y a TER; CAT y TER no conocen a AUT. Nada de este contrato vive en CAT, que solo ofrece el punto de extensión `IFuenteBusqueda`. Precio, existencia y descuento no se calculan aquí: se leen de `IPrecios` (CAT) e `IExistencias` (INV, opcional) y no se promete lo que esos módulos no confirman.
- **Campos que dependen de otro permiso:** el precio de un resultado o de la ficha solo viaja con `cat.precio.consultar` (DEC-115); la existencia, con `inv.existencia.consultar`. Sin el permiso el campo se omite (no viene en `null`). El costo nunca sale de AUT.
- **Región:** `region` por omisión es `MX` (DEC-049, §12.3). Es un supuesto, no una lista de valores.

**Navegación por vehículo** (`cat.producto.consultar`; FR-AUT-009)
- **`GET /aut/vehiculos/marcas?q&pagina&tamano`:** `{ id, clave, nombre, origen }`. **`GET /aut/vehiculos/modelos?marcaId&q&pagina&tamano`** (`marcaId` obligatorio): `{ id, marcaId, nombre, origen }`.
- **`GET /aut/vehiculos/configuraciones?modeloId&anio&region`** (`modeloId` obligatorio): `{ id, modeloId, anio, motor, region, origen }`. El año de una configuración es uno solo (`modelo-logico.md` §4): un rango de años del origen se expande en filas al importar (duda 6). Solo se ofrecen configuraciones que existen; no se inventa un motor para un modelo y año.
- **`GET /aut/tipos-parte?padreId&configuracionId&pagina&tamano`** (ruta que §5 no lista; duda 8): categoría, grupo y tipo de parte, `{ id, clave, nombre, nivel: "categoria"|"grupo"|"tipo", padreId, dependeDeMotor }`. Con `configuracionId` solo devuelve los que tienen alguna parte aplicable a esa configuración. `dependeDeMotor` no está en el modelo lógico: es una precisión pendiente (duda 9) y qué tipos dependen del motor es un valor del negocio pendiente.
- **`GET /aut/partes-referencia?q&tipoParteId&pagina&tamano`** (ruta que §5 no lista; solo lectura): `{ id, numero, numeroNormalizado, descripcion, tipoParteId, marcaParte, origen }`. Las partes de referencia solo se crean al cargar una versión.

**Partes por vehículo** (`cat.producto.consultar`; BR-AUT-001, BR-AUT-002)
- **`GET /aut/configuraciones/{id}/partes?tipoParteId&marcaId&listaPrecioId&pagina&tamano`:** conceptos que tienen una aplicación efectiva (§5.1, versión activa o captura manual no retirada) a esa configuración, vía su vínculo con la parte de referencia. No hay otra forma de ser compatible: ni por nombre ni por descripción.
  - **Elemento:** `{ conceptoId, codigo, nombre, marca, tipoOpcion: "original"|"equivalente"|"generica", compatibilidad: "aplica"|"verificar", aplicaciones: [ { id, posicion, lado, nota, fuente, revisada } ], estado, sustituto?, existencia?, precio? }`.
  - **`compatibilidad`:** `aplica` si alguna aplicación está revisada; `verificar` si todas están sin revisar (BR-AUT-007). Una parte sin aplicación a la configuración no aparece en esta lista.
  - **Motor (BR-AUT-002):** si el tipo de parte depende del motor y la configuración no trae motor, 422 `aut.configuracion.motor_requerido`; el cuerpo agrega `motores: [ { configuracionId, motor } ]` con las configuraciones del mismo modelo y año para que la interfaz lo pida. Sin `tipoParteId` se listan solo los tipos que no dependen del motor y `avisos` trae `{ codigo: "aut.motor_requerido", tipoParteIds }`.
  - **Otros errores:** 404 `core.no_existe` (configuración); 422 `aut.tipo_parte.no_valido`.
  - **Orden:** el de §5.1 «Orden de resultados» sin el nivel de coincidencia.

**Búsqueda de mostrador** (`cat.producto.consultar`; FR-AUT-008, BR-AUT-003, BR-AUT-004)
- **`GET /aut/busqueda?q&configuracionId&tipoParteId&marcaId&listaPrecioId&amplia&pagina&tamano`.** Se exige `q` o `configuracionId`; sin ninguno, 422 `aut.busqueda.sin_criterio`. Solo con `configuracionId` equivale a «partes por vehículo». Con ambos, `q` filtra dentro del vehículo y las partes sin aplicación a él siguen apareciendo, marcadas (§6.2).
- **Normalización de `q` (§6.1, BR-AUT-003):** mayúsculas; sin espacios, guiones ni signos; ceros decorativos solo según la regla de la marca. Como la entrada no trae marca, se busca la forma base y las variantes que producen las reglas de marca que cambian el resultado. La comparación es binaria sobre el valor normalizado; el original se conserva y se muestra. `DDNC-9911`, `ddnc 9911` y `DDNC9911` son la misma búsqueda (AC-AUT-01).
- **Tres formas de buscar, una sola ruta:**
  1. **Por número:** coincidencia exacta del número normalizado en códigos del concepto, números alternos y partes de referencia vinculadas; se amplía con las referencias cruzadas en ambos sentidos (CP-AUT-51).
  2. **Por vehículo:** `configuracionId` (con o sin `q`); es la lista de «Partes por vehículo» con el contexto de la búsqueda.
  3. **Por texto:** nombre y descripción del concepto (índice de texto completo de CAT), ampliado con los sinónimos de `aut_sinonimo`. Un sinónimo no crea partes ni duplica resultados.
- **Fuentes y nivel de coincidencia** (el orden de CAT, con las fuentes de AUT intercaladas): 1 `codigoInterno`; 2 `codigoBarras`; 3 `codigoSecundario`; 4 `numeroAlterno`; 5 `parteReferencia`; 6 `referenciaCruzada`; 7 `texto` (incluye sinónimos). Un concepto aparece una vez, con su mejor coincidencia.
- **Referencia cruzada:** la búsqueda parte de un número encontrado en el nivel 4 o 5 y recorre las referencias en ambos sentidos. Cada resultado trae `via: { numero, relacion: "equivalente"|"sustituyeA"|"sustituidoPor" }`.
- **Sustitución direccional:** si A es sustituida por B, buscar A ofrece B como `sustituto`; buscar B encuentra A como referencia pero **no** la ofrece como sustituto (BR-AUT-004).
- **Orden de resultados** (total y estable, para que la paginación no repita ni pierda renglones). Con vehículo en contexto, por este orden de comparación:
  1. `compatibilidad`: `aplica`, luego `verificar`, luego `sinAplicacion`. Sin vehículo todos son `sinVehiculo` y este criterio no cuenta.
  2. Nivel de coincidencia (1 a 7).
  3. Tipo de opción: `original`, `equivalente`, `generica`.
  4. Código interno ascendente, y por último `id`.
  - El orden por existencia (qué va antes, lo que hay o la mejor calidad) es decisión del negocio pendiente (duda de negocio 3); mientras no se resuelva, la existencia no ordena.
- **Elemento:** `{ conceptoId, codigo, nombre, marca, estado, tipoOpcion, coincidencia, via?, compatibilidad: "aplica"|"verificar"|"sinAplicacion"|"sinVehiculo", aplicacion?: { id, posicion, lado, revisada }, sustituto?: { conceptoId, codigo, nombre, relacion }, existencia?, precio? }`.
  - `verificar` es solo una aplicación sin revisar (BR-AUT-007). Una parte sin aplicación a la configuración es `sinAplicacion`: se muestra, no se presenta como compatible y deriva a cotización. La skill `catalogo-partes` llama «verificar» a ambas; manda el expediente.
  - `existencia` se calcula en lote para la página devuelta, solo con `inv.existencia.consultar` y con INV habilitado.
  - `precio` solo con `cat.precio.consultar` y con `listaPrecioId`; sin lista no se adivina una (duda 10). Se omite cuando no hay existencia (BR-AUT-006).
- **Respuesta:** `{ datos, pagina, tamano, total, avisos, desambiguar?, sugerencias }`.
  - `desambiguar: { motivo: "variasMarcas", marcas: [ { id, nombre, coincidencias } ] }` cuando un mismo número normalizado corresponde a partes de más de una marca (FA2 de UC-AUT-01); `marcaId` filtra.
  - `avisos`: `aut.motor_requerido` como en «Partes por vehículo».
  - Sin resultados responde 200 con `datos: []` y `sugerencias: [ { tipo: "navegarPorVehiculo" }, { tipo: "busquedaAmplia" } ]` (§8). `amplia=true` repite la búsqueda por prefijo del número normalizado; el largo mínimo del prefijo es la duda 7.
- **Rendimiento:** 1 segundo en el percentil 95 con el entorno de referencia (NFR-REN-01); el volumen de prueba de aplicaciones y referencias es la duda 4.

**Ficha de parte** (`cat.producto.consultar`; FR-AUT-010, BR-AUT-006)
- **`GET /aut/partes/{conceptoId}/ficha?configuracionId&listaPrecioId&aplicacionesPagina&aplicacionesTamano`:**
  - `{ concepto: { id, codigo, nombre, estado, marca }, partes: [ { parteReferenciaId, numero, descripcion, tipoParte, tipoOpcion } ], numerosAlternos: [ { numero } ], aplicaciones: { datos: [ { id, configuracion: { marca, modelo, anio, motor, region }, posicion, lado, nota, fuente, revisada } ], pagina, tamano, total }, compatibilidad?, alternativas, sustitutoVigente?, disponibilidad?, precio?, accion }`.
  - `compatibilidad` (solo con `configuracionId`): `aplica`, `verificar` o `sinAplicacion`, con la aplicación que corresponda.
  - `alternativas: [ { conceptoId, codigo, nombre, relacion: "equivalente"|"sustituye"|"mismaParte", tipoOpcion, existencia?, precio? } ]`: equivalentes en ambos sentidos y sustitutos solo en el sentido permitido (BR-AUT-004), con el mismo orden de resultados.
  - `sustitutoVigente`: el `sustitutoId` del concepto si está `sustituido` (CAT), o el destino de una sustitución direccional que parte de sus números.
  - `disponibilidad` (con `inv.existencia.consultar` y INV habilitado): `{ estado: "disponible"|"agotado"|"noManejaExistencias", existencia? }`. Con INV deshabilitado no viaja (columna «Si falta» de la matriz de arquitectura-modular.md).
  - `accion`: `"vender"` con existencia; `"cotizar"` sin existencia o sin datos de existencia. Sin existencia en la sucursal **no se devuelve `precio`** (BR-AUT-006); el precio y la entrega los fija la cotización de VEN. Lo de otras sucursales es V1 (FR-INV-016) y no está en este contrato.
  - **Errores:** 404 `core.no_existe` (concepto o configuración). Un concepto sin vínculo devuelve la ficha con `partes: []` y `aplicaciones.total: 0`: sin aplicaciones no hay compatibilidad.

**Aplicaciones** (`aut.compatibilidad.revisar`; FR-AUT-006)
- **Objeto:** `{ id, parteReferenciaId, parte: { numero, descripcion }, configuracionId, configuracion: { marca, modelo, anio, motor, region }, posicion, lado, nota, fuente, estado: "vigente"|"retirada", revisada, revisadaPor: { id, nombre }, revisadaEn, versionCatalogoId, origen, version, creadoEn }`.
  - `posicion` y `lado` son valores de catálogo. Los de arranque que fija el expediente son `posicion` delantera, trasera o no aplica, y `lado` izquierdo, derecho, ambos o no aplica; la lista definitiva del negocio es pendiente (puede crecer con los ejes de vehículo pesado, DP-08).
  - `fuente`: texto breve del origen (por ejemplo el catálogo de donde salió); los valores reales son pendientes y no se siembran.
- **`GET /aut/aplicaciones?parteReferenciaId&configuracionId&conceptoId&revisada&estado&versionId&origen&pagina&tamano`:** por omisión, las efectivas. Al menos uno de `parteReferenciaId`, `configuracionId` o `conceptoId`.
- **`GET /aut/aplicaciones/{id}`:** el objeto, para el `Location` del alta. 404 si es de otra empresa.
- **`POST /aut/aplicaciones`** (201, `Location`; 422 `aut.configuracion.motor_requerido` con `motores` si el tipo de parte depende del motor y la configuración no lo trae): `{ parteReferenciaId, configuracionId, posicion, lado, nota?, fuente }`. Una captura manual nace sin revisar, es de la empresa y no pertenece a ninguna versión (duda 2).
  - 422 `aut.aplicacion.repetida` (misma parte, configuración, posición y lado; el `detalle` trae el `id` existente); 422 `aut.aplicacion.referencia_no_valida` (parte o configuración inexistente); 422 `aut.aplicacion.posicion_o_lado_no_valido`.
- **`PUT /aut/aplicaciones/{id}`:** `{ posicion?, lado?, nota?, fuente?, estado?: "vigente"|"retirada", version }`. La parte y la configuración no se editan: se retira y se crea otra. **Cualquier cambio de posición o lado devuelve la aplicación a «sin revisar»** (duda 13). Mismos errores del alta más 422 `aut.catalogo.de_plataforma`.
- **`POST /aut/aplicaciones/{id}/revisar`:** `{ nota?, version }`; responde 200 con la aplicación revisada, con quién y cuándo. 409 `aut.aplicacion.transicion_invalida` si ya está revisada o retirada. Se publica `aut.aplicacion.revisada`.

**Referencias cruzadas** (`aut.compatibilidad.revisar`; FR-AUT-005, BR-AUT-004)
- **Objeto:** `{ id, numeroOrigen, numeroOrigenNormalizado, numeroDestino, numeroDestinoNormalizado, tipo: "equivalente"|"sustitucion", direccion: "bidireccional"|"origenADestino", nota, fuente, estado: "vigente"|"retirada", versionCatalogoId, origen, version }`.
  - `equivalente` es siempre bidireccional. En `sustitucion`, `origenADestino` significa que **el destino sustituye al origen** y el origen no sustituye al destino. Para buscar, ambos sentidos valen (BR-AUT-004).
  - Un número puede ser el de una parte de referencia o un número alterno; el servidor lo vincula si existe y, si no, lo guarda solo normalizado.
- **`GET /aut/referencias-cruzadas?numero&tipo&estado&versionId&pagina&tamano`:** `numero` se normaliza y busca en los dos extremos. **`POST`** (201): `{ numeroOrigen, numeroDestino, tipo, nota?, fuente }`. **`PUT /{id}`:** `{ nota?, fuente?, estado?, version }`; los extremos y el tipo no se editan.
- **Errores:** 422 `aut.numero.vacio` (el normalizado queda vacío, §7); 422 `aut.referencia.repetida` (el mismo par y tipo; en `equivalente` el par (A, B) es el mismo que (B, A)); 422 `aut.referencia.consigo_misma`; 422 `aut.referencia.ciclo_de_sustitucion` (A sustituida por B y B por A, directa o por una cadena).

**Vínculos con conceptos y números alternos** (`aut.compatibilidad.revisar`; FR-AUT-004; rutas que §5 no lista, duda 8)
- **`/aut/vinculos`:** `GET ?conceptoId&parteReferenciaId&pagina&tamano`, `POST` (201), `PUT /{id}`. Objeto `{ id, conceptoId, parteReferenciaId, tipoOpcion: "original"|"equivalente"|"generica", activo, version }`. 422 `aut.vinculo.repetido` (concepto y parte); 422 `aut.vinculo.concepto_no_valido` (no existe, está inactivo o no es un producto); 422 `aut.vinculo.parte_no_valida`. Se desactiva con `activo: false`.
- **`/aut/numeros-alternos`:** `GET ?conceptoId&numero&pagina&tamano`, `POST` (201), `PUT /{id}`. Objeto `{ id, conceptoId, numero, numeroNormalizado, activo, version }`; `numeroNormalizado` lo calcula el servidor y no se envía. 422 `aut.numero.vacio`, 422 `aut.numero.repetido` (mismo concepto y mismo normalizado).

**Versiones del catálogo (§6.4; FR-AUT-003, BR-AUT-005, BR-CORE-009)** (`aut.catalogo.importar`)
- **Objeto:** `{ id, numero, estado, nombreArchivo, hash, totalFilas, filasProcesadas, filasConError, resumen, errores, creadoPor: { id, nombre }, creadoEn, validadaEn, activadaEn, origen, version }`.
  - `numero`: entero positivo que identifica la versión (AC-AUT-04 habla de «versión 3» y «versión 4»); lo envía quien carga. `hash`: SHA-256 del archivo, lo calcula el servidor.
  - `estado`: `cargando` (en segundo plano), `incompleta` (interrumpida), `conErrores`, `validada`, `activa`, `reemplazada`, `descartada`.
  - `resumen`: por sección, `{ creados, actualizados, sinCambio, retirados }`.
- **`POST /aut/versiones`,** multiparte: `archivo`, `numero`. No hay `simular`: cargar una versión ya es la simulación, porque no cambia nada visible hasta que se activa. El alcance (plataforma o empresa) no se envía: una carga hecha desde una empresa es de esa empresa (duda 1).
  - **Contenido del paquete:** un solo archivo con estas secciones: `marcas`, `modelos`, `configuraciones`, `tiposParte`, `partes`, `aplicaciones`, `referenciasCruzadas`, `sinonimos`, `reglasNormalizacion`, y las de empresa `vinculos` y `numerosAlternos` (el concepto se identifica por su código interno de CAT). **Formato (DEC-156): ZIP con un CSV por sección, en UTF-8 y con encabezado.** Una sola versión pendiente por alcance: la segunda, 409 `aut.version.pendiente`. Los límites de tamaño son parámetros. El catálogo del cliente de validación no está en el repositorio (duda 11). El contrato fija las secciones y las llaves naturales, no las columnas.
  - **Proceso:** carga por lotes (cada lote en su transacción) → validación completa → reporte por fila. A diferencia de CAT, la carga no es una sola transacción: la seguridad la da el estado de la versión, porque lo cargado es invisible mientras la versión no esté activa y la versión activa no se toca.
  - **Respuesta:** 201 si el archivo tiene hasta 5,000 filas (se procesa de inmediato) y 202 por encima, con `estado: "cargando"` y avance en `GET /{id}`; el mismo umbral que CAT (DEC-116) (duda 11). Con errores el estado es `conErrores` y la respuesta es 201 o 202; los errores van en `errores: [ { seccion, fila, columna, codigo, mensaje } ]` (máximo 100; el resto, por `GET /{id}`).
  - **Códigos por fila:** `aut.paquete.fila_repetida` (la misma llave natural dos veces); `aut.paquete.referencia_no_valida` (aplicación a una parte o configuración que no existe ni en el paquete ni en el catálogo); `aut.paquete.valor_no_valido`; `aut.paquete.columna_faltante`; `aut.numero.vacio`; `aut.paquete.concepto_no_existe` (vínculo a un código que CAT no tiene).
  - **Errores de la carga:** 422 `aut.version.archivo_no_valido`; 422 `aut.version.archivo_demasiado_grande`; 422 `aut.version.numero_no_valido` (menor o igual a la mayor versión ya activada o reemplazada); 422 `aut.version.numero_con_otro_contenido` (el `numero` existe, no está descartado y el hash es distinto).
- **Sin duplicar (BR-AUT-005) y reanudar:** cada registro se identifica por su llave natural y la carga es un «crear o actualizar» sobre ella.
  - **Llaves naturales:** marca de vehículo, nombre normalizado; modelo, marca y nombre; configuración, modelo, año, motor y región; tipo de parte, clave; parte de referencia, número normalizado y marca de la parte; aplicación, parte, configuración, posición y lado; referencia cruzada, par normalizado y tipo (en `equivalente` el par no tiene orden); número alterno, concepto y número normalizado; vínculo, concepto y parte; sinónimo, término y destino.
  - **Reimportar la misma versión** (mismo `numero` y mismo hash) no crea nada: si estaba `incompleta` continúa donde quedó (reanudar), y si estaba `validada`, `activa` o `reemplazada` responde 200 con la versión existente y `resumen` en cero creados.
  - **Interrupción:** la versión queda `incompleta` e inactiva; la anterior sigue activa y completa (AC-AUT-04). Se reanuda reenviando el archivo o se descarta.
- **`GET /aut/versiones?estado&pagina&tamano`;** **`GET /aut/versiones/{id}?pagina&tamano`** con `errores` paginados.
- **`POST /aut/versiones/{id}/activar`:** `{ version }`. Solo una versión `validada`. En **una sola transacción** la versión pasa a `activa` y la que estaba activa en su alcance pasa a `reemplazada`: no hay un instante con dos activas ni con ninguna (§7). Responde 200. Publica `aut.version.activada`.
  - 422 `aut.version.con_errores` (§7); 422 `aut.version.incompleta`; 409 `aut.version.en_proceso` (`cargando`); 409 `aut.version.transicion_invalida` (ya `activa`, `reemplazada` o `descartada`).
  - Volver a una versión anterior no es una operación de este contrato: se carga un paquete con número mayor (duda 14).
- **`POST /aut/versiones/{id}/descartar`** (ruta que §5 no lista; §8 la exige): `{ motivo, version }`. Solo si no está `activa`; pasa a `descartada` y lo cargado queda inactivo e ignorado, sin borrado físico. 422 `aut.version.motivo_requerido`; 409 `aut.version.transicion_invalida`.
- **Efectividad:** una aplicación o referencia cruzada es efectiva si pertenece a la versión activa de su alcance o si es de captura manual y no está retirada. Una versión nueva retira lo que su paquete ya no trae, pero no toca vínculos, números alternos ni capturas manuales.
- **Lo no versionado se aplica al activar (DEC-213, C-01; precisa DEC-123 punto 1):** vínculos, números alternos y sinónimos del paquete, y los cambios de nombre de marca y modelo, de nombre, nivel, padre y «depende del motor» del tipo de parte y de descripción de la parte, se guardan al cargar y se aplican en la transacción de `activar`. Al activar, un vínculo, alterno o sinónimo que ya existe por su llave natural se reactiva (y el vínculo toma la opción del paquete); si no existe, se crea. Descartar no deja rastro de ellos. Un campo vacío del paquete no borra ni cambia el valor guardado (descripción, padre, «depende del motor»). **Pendiente de decisión del dueño:** si las filas nuevas de marca, modelo, configuración, tipo y parte pueden verse antes de activar. DEC-213 no lo decide. Hoy se crean al cargar, porque las aplicaciones de la versión las referencian, se ven antes de activar y descartar no las retira; las frases de este apartado «no cambia nada visible» y «lo cargado es invisible» no las cubren mientras no se decida.

**Vehículo de la unidad** (`ter.unidad.administrar`; FR-AUT-011, DEC-054)
- **Objeto:** `{ unidadId, configuracionId, configuracion: { marca, modelo, anio, motor, region }, numeroSerie, placa, version }`. La unidad es la de TER; AUT solo agrega estos datos con la misma llave.
- **`GET /aut/unidades/{unidadId}/vehiculo`:** 200 con los campos en `null` y `version: 0` si la unidad existe y aún no tiene datos de vehículo; 404 `core.no_existe` si la unidad no existe o es de otra empresa.
- **`PUT /aut/unidades/{unidadId}/vehiculo`:** `{ configuracionId?, numeroSerie?, placa?, version? }`. Sin `version` (o con 0) crea y responde 201; con `version` actualiza y responde 200. Todos los campos son opcionales: una unidad sin placa ni serie se admite (E2, FR-AUT-012). `numeroSerie` y `placa` se guardan en mayúsculas y sin espacios.
  - 422 `aut.unidad.configuracion_no_valida`; 422 `aut.unidad.numero_serie_repetido` (único por empresa, `modelo-logico.md` §4; el `detalle` trae la unidad que ya lo tiene); 404 `core.no_existe` (unidad); 422 `aut.unidad.unidad_en_baja` si la unidad de TER está en baja.
  - **Número de serie:** no se decodifica (§2, FR-AUT-013). Si tiene el formato de 17 caracteres sin I, O ni Q solo se anota; si no lo tiene se guarda igual y la respuesta agrega `advertencias: [ { codigo: "aut.unidad.serie_no_estandar" } ]` (duda 3).

**Permisos de AUT** (los declara el módulo, como en IT-018): `aut.catalogo.importar` y `aut.compatibilidad.revisar`, con alcance de empresa. Las lecturas de navegación, búsqueda y ficha usan `cat.producto.consultar` (CAT); el vehículo de la unidad usa `ter.unidad.administrar` (TER). Sin permiso propio de lectura de aplicaciones: un vendedor las ve en la ficha, no en `GET /aut/aplicaciones`.

**Contratos en proceso** (no son HTTP; regla dura 3: AUT → CAT y AUT → TER; AUT → INV es opcional)
- **`Automotriz.Contratos.ICompatibilidad`** (lo publica AUT; lo usa TAL de forma opcional; la matriz no tiene VEN → AUT, duda 5). Todo con la empresa y la sucursal de `IContextoOperacion`:
  - `Evaluar(conceptoId, configuracionId)` y su versión por lote `Evaluar(conceptoIds, configuracionId)`: `{ estado: Aplica | Verificar | SinAplicacion, aplicaciones: [ { id, posicion, lado, revisada } ] }`. Solo por la tabla de aplicaciones efectivas; un concepto sin vínculo es `SinAplicacion`.
  - `PartesCompatibles(configuracionId, tipoParteId?, pagina)`: identificadores de concepto con su estado de compatibilidad. Exige motor cuando el tipo lo pide (BR-AUT-002) y lo informa con un resultado de error tipado, no con una excepción de infraestructura.
  - `ConfiguracionDeUnidad(unidadId)`: `{ configuracionId, marca, modelo, anio, motor, region, numeroSerie?, placa? }` o nulo.
  - `DescribirConfiguracion(configuracionId)`: el texto «marca modelo año motor» para que un documento guarde su copia (BR-VEN-007 y su equivalente en el taller).
  - `Alternativas(conceptoId)`: conceptos equivalentes y sustitutos permitidos por la dirección, sin precio ni existencia.
  - Con AUT deshabilitado el contrato no se registra y el consumidor sigue la columna «Si falta» de la matriz: la unidad se describe con datos generales.
- **`Catalogo.Contratos.IFuenteBusqueda`** (lo define CAT; AUT lo implementa): recibe el texto tal como lo escribió el usuario, normaliza dentro de AUT (CAT no sabe de números de parte) y devuelve `[ { conceptoId, fuente, coincidencia } ]` acotado. AUT aporta `numeroAlterno`, `parteReferencia`, `referenciaCruzada` y `sinonimo`. Así `GET /cat/conceptos?q=` también encuentra por número alterno y el nombre de la fuente aparece en su `coincidencia`, sin que CAT interprete nada. `/aut/busqueda` usa las mismas fuentes y agrega vehículo y orden.
- **Sección de vehículo de la unidad** para `Terceros.Contratos`: TER-001 §11 no define el contrato de extensión de la unidad (duda 5).

**Volumen y orden de magnitud (duda 4).** Cliente de validación: 389 productos, 386 aplicaciones y 450 referencias cruzadas. Entorno de referencia: 50,000 productos (NFR). Para aplicaciones y referencias no hay cifra en el expediente; esta propuesta usa, solo como volumen de prueba, **50,000 conceptos, 1 millón de aplicaciones, 500,000 referencias cruzadas y 200,000 números alternos**, a confirmar.

**Dudas para el coordinador (técnicas)**
1. **Alcance plataforma o empresa.** `catalogo-tablas.md` marca la taxonomía, las partes y las reglas como nivel P, y §9 dice que no se editan desde una empresa; pero la carga del catálogo del cliente (DEC-049) las crea y `aut.catalogo.importar` es de la empresa. Tampoco se define «alcance» en §7 (una versión activa por alcance). Recomendación: tablas «P o E» con `empresa_id` nulo para plataforma; una carga desde la empresa es de alcance empresa; lo de plataforma solo entra por semilla del instalador o de la central. Afecta `catalogo-tablas.md`.
2. **Qué se versiona.** Recomendación: solo aplicaciones y referencias cruzadas; taxonomía y partes son acumulativas (el identificador se conserva porque lo referencian vínculos y unidades). Una fila por llave natural con `version_desde` y `version_hasta` (números), de modo que activar sea cambiar un apuntador y no reescribir millones de filas; las capturas manuales no tienen versión. Contradice la forma de una versión por fila de `modelo-logico.md` §4 (un solo atributo «versión de catálogo»).
3. **Número de serie y placa.** Recomendación: no exigir el formato de 17 caracteres (unidades viejas o pesadas, FR-AUT-012) y avisar. `ter_unidad.identificador` también puede ser la placa o la serie: se duplica el dato; recomendación: AUT guarda el suyo y no se sincroniza.
4. **Volumen e índices (aplicaciones y referencias son las tablas caras).** Recomendación: `uq` de cada llave natural con el alcance en una columna generada (`IFNULL(empresa_id, 0)`), porque en MySQL un `NULL` no choca y la plataforma duplicaría filas; números normalizados con comparación binaria; `aut_aplicacion (configuracion_id, tipo_parte_id, version_desde)` y `(parte_referencia_id, configuracion_id)`; `aut_numero_alterno (empresa_id, numero_normalizado)`; `aut_parte_referencia (numero_normalizado, marca_parte_id)`; `aut_referencia_cruzada` con un índice por extremo (`numero_origen_normalizado`, `numero_destino_normalizado`) y una consulta con `UNION`, sin duplicar las filas para fingir la bidireccionalidad; texto completo solo en CAT, con los sinónimos expandidos antes. Prueba de rendimiento con el volumen de arriba.
5. **Contratos faltantes.** (a) BR-AUT-008 y VEN-002 §7 piden registrar el vehículo en la cotización, pero la matriz de `arquitectura-modular.md` no tiene VEN → AUT; recomendación: VEN guarda un `configuracionId` opaco y el texto de `DescribirConfiguracion` que le entrega la interfaz, sin llamar a AUT. (b) El «contrato de sección de vehículo» para TER no existe en SPEC-TER-001 §11; recomendación: TER define una colección opcional `ISeccionUnidad` que AUT implementa. (c) `IFuenteBusqueda` no tiene firma en CAT-001; propuesta arriba.
6. **Año único o rango.** Recomendación: año único por configuración (el modelo lógico y la navegación `anio=`), y el importador expande los rangos. Multiplica las aplicaciones.
7. **Búsqueda amplia:** largo mínimo del prefijo; recomendación: 4 caracteres normalizados.
8. **Rutas que §5 no lista y que la historia necesita:** tipos de parte, partes de referencia (lectura), vínculos, números alternos, `descartar` y la lista de versiones por estado. Sinónimos y reglas de normalización solo por semilla y por paquete en E1, sin ruta.
9. **Atributo `dependeDeMotor`** en `aut_tipo_parte` y `tipo_parte_id` copiado en `aut_aplicacion` (el índice de `modelo-fisico.md` §5 lo usa y el modelo lógico no lo tiene). Recomendación: ambos; el segundo no cambia nunca porque una parte tiene un solo tipo. Valor por omisión de `dependeDeMotor` mientras el negocio no responda: verdadero, la opción conservadora.
10. **Lista de precios en búsqueda y ficha.** Sin `listaPrecioId` no hay precio. Recomendación: la interfaz la manda (cliente en contexto, o la lista de mostrador por parámetro de empresa cuando exista).
11. **Carga:** formato (hoja de cálculo o CSV comprimido con una sección por archivo), tamaño máximo y segundo plano por `ITareasProgramadas`, como en DEC-116.
12. **Eventos de AUT** en la lista de eventos de `catalogo-api.md`.
13. **Revisión de lo de plataforma.** Una empresa no puede revisar aplicaciones de plataforma (solo lectura), así que un «verificar» de plataforma nunca se quitaría. Recomendación: en E1 no hay aplicaciones de plataforma (todo es de la empresa, duda 1); se decide al crear el catálogo de plataforma. Editar una aplicación la devuelve a «sin revisar».
14. **Volver a una versión anterior** y borrar lo que una versión trajo por error: recomendación, solo hacia adelante, con un paquete de número mayor.

**Dudas de negocio para el dueño del producto** (se le preguntan a Ortega; recomendación del coordinador entre paréntesis)
1. Las aplicaciones del catálogo del cliente (386 hoy), ¿se consideran revisadas al cargarlas o salen todas «verificar» hasta que alguien las revise? (Todas «verificar»: la fuente no está confirmada; BR-AUT-007.)
2. Al llegar un catálogo nuevo, ¿lo que ya se revisó y no cambió conserva su revisión? (Sí, para no revisar todo otra vez; BR-AUT-005, BR-AUT-007.)
3. En la búsqueda, ¿va primero lo que hay en existencia o la mejor calidad (original, equivalente, genérica)? (Primero lo que hay y, dentro de eso, original, equivalente, genérica; el mostrador vende lo que tiene, DEC-044.)
4. Una pieza reemplazada por otra, con existencia de la vieja, ¿se vende la vieja o se ofrece primero la nueva? (Se muestran las dos, la vieja primero mientras haya existencia, con el aviso «reemplazada por»; BR-AUT-004.)
5. ¿Cómo se identifica el vehículo de un muelle o de un tractocamión: marca, modelo, año y motor, o hacen falta ejes, tipo de suspensión u otros datos? ¿Qué piezas cambian según el motor? (E1 con marca, modelo, año y motor; que el representante del cliente dé diez ejemplos reales; DP-08, §12.1.)
6. ¿Qué marcas de parte llevan ceros que no cuentan en el número? (Ninguna al arranque, hasta que el representante del cliente las dicte: quitar ceros sin saber puede juntar dos piezas distintas; §12.2, BR-AUT-003.)
7. ¿Cómo les dicen en el mostrador a las piezas (muelle, hoja, ballesta, resorte…)? (el representante del cliente dicta los términos que más usan; la semilla queda vacía; FR-AUT-008.)
8. Al registrar la unidad de un cliente, ¿la placa o el número de serie son obligatorios? (Ninguno: el mostrador atiende a quien no trae el dato; FR-AUT-011, FR-AUT-012.)

## 6. Flujos

1. Normalización: mayúsculas; se quitan espacios, guiones y signos; se quitan los ceros decorativos según la regla de la marca. El valor normalizado se guarda junto al original y es el que se compara.
2. Búsqueda por texto: se normaliza la entrada; se busca en códigos, números alternos y partes de referencia; se amplía con referencias cruzadas (en ambos sentidos) y sinónimos; si hay vehículo en contexto, las partes con aplicación a él van primero.
3. Navegación: marca, modelo, año; si el tipo de parte depende del motor, el motor es obligatorio; se listan solo las partes con aplicación a la configuración.
4. Importación: el paquete se carga en tablas de la versión nueva sin tocar la activa; se valida; al activar, la versión cambia en un solo paso.
5. Compatibilidad: una parte es compatible con un vehículo solo si existe una aplicación; nunca por texto.

## 7. Validaciones

- Aplicación única por parte, configuración, posición y lado.
- Número normalizado no vacío.
- Solo una versión activa por alcance.
- Una versión con errores de validación no puede activarse.

## 8. Excepciones y recuperación

- Importación interrumpida: la versión queda incompleta e inactiva; puede reanudarse o descartarse.
- Reimportar una versión: no duplica; se identifican los registros por su llave natural.
- Sin resultados: se sugiere la navegación por vehículo y una búsqueda más amplia.
- Aplicación sin revisión: marca "verificar".

## 9. Seguridad

La revisión de aplicaciones queda en bitácora con el usuario que la marcó como revisada. El catálogo de referencia de plataforma no se edita desde una empresa.

## 10. Pruebas

Unitarias: normalización con tabla de casos por marca; ampliación por referencias cruzadas; sustitución direccional. Integración: importación completa, interrumpida y repetida; navegación con motor obligatorio; compatibilidad sin aplicación. Rendimiento: búsqueda en 1 segundo. Aceptación: AC-AUT-01 a 04. Datos: el catálogo real del cliente de validación (389 productos, 386 aplicaciones, 450 referencias cruzadas) como conjunto de prueba, sin precios.

## 11. Plan técnico

| Elemento | Detalle |
|---|---|
| Entidades | `MarcaVehiculo`, `ModeloVehiculo`, `ConfiguracionVehicular`, `TipoParte`, `ParteReferencia`, `Aplicacion`, `VinculoConcepto`, `NumeroAlterno`, `ReferenciaCruzada`, `VersionCatalogo`, `VehiculoUnidad`; servicio de dominio `NormalizadorNumeroParte` |
| Contratos | Implementa `Catalogo.Contratos.IFuenteBusqueda` y la sección de vehículo para `Terceros.Contratos`; publica `Automotriz.Contratos.ICompatibilidad` |
| Casos de uso | `ImportarVersion`, `ActivarVersion`, `BuscarPartes`, `NavegarPorVehiculo`, `ConsultarFicha`, `RegistrarAplicacion`, `RevisarAplicacion`, `RegistrarReferenciaCruzada`, `AsignarVehiculoAUnidad` |
| Rutas (DEC-067) | grupo `Vehiculos`, grupo `Busqueda`, grupo `Partes`, grupo `Aplicaciones`, grupo `Versiones`, grupo `VehiculoUnidad` |
| Migraciones | Las trece tablas; índices sobre números normalizados; reglas de normalización y sinónimos semilla |
| Interfaz | Barra de búsqueda única; selector de vehículo en cascada con vehículo en contexto; ficha de parte; pantalla de revisión de aplicaciones; asistente de importación |
| Orden | 1) normalizador y sus pruebas; 2) taxonomía; 3) partes y aplicaciones; 4) vínculos y números alternos; 5) importación por versiones; 6) búsqueda; 7) navegación; 8) ficha; 9) vehículo de la unidad |

## 12. Preguntas abiertas

1. La taxonomía marca, modelo, año y motor ¿sirve para tractocamión, remolque y muelles? El cliente de validación vende suspensión para vehículo pesado (DP-08). Puede requerir otros ejes (número de ejes, tipo de suspensión) antes de cerrar el modelo.
2. Reglas de ceros decorativos por marca: las fuentes dicen que existen y no las listan.
3. Región: se supone MX.

## 13. Aprobación

| Aprobador | Fecha | Decisión |
|---|---|---|
| Dueño del producto | 2026-12-02 | Aprobada (DEC-127) |

## Dudas para la aprobación (2026-12-01)

**Técnicas:** resueltas por el coordinador en DEC-123 y SC-014.

**De negocio, para Ortega,** con la recomendación del coordinador:
1. Las 386 aplicaciones del cliente entran como «verificar», no como revisadas, porque su fuente no está confirmada (BR-AUT-007, DEC-049).
2. Con un catálogo nuevo, lo ya revisado y sin cambios conserva su revisión.
3. En la búsqueda va primero lo que hay en existencia; después, original, equivalente y genérica.
4. De una pieza reemplazada de la que queda existencia se muestran las dos; la vieja primero, con aviso.
5. La placa y el número de serie no son obligatorios al registrar una unidad.
6. Datos del representante del cliente, que no se inventan: 10 ejemplos reales de vehículos pesados y qué piezas cambian por motor; marcas cuyos ceros no cuentan; nombres de mostrador de las piezas.

**Resueltas (DEC-127, Ortega, 2026-12-02):** las recomendaciones de las reglas de negocio quedan aceptadas. Los datos que debe dar el cliente siguen pendientes y se programan como parámetros, sin valores inventados.

## Precisiones del contrato (DEC-130, 2026-12-02)

Salen de construir las pantallas (IT-032). **Prevalecen sobre §5.1** donde difieran.

1. **`existencia`** es un número: lo **disponible** en la sucursal (existencia menos reservado), sumado en los almacenes vendibles. **`precio`** es un número con 2 decimales.
2. **La respuesta que lleva precios** agrega `lista: { id, nombre, moneda, impuestoIncluido }`, para que la pantalla diga si el precio incluye impuesto.
3. **Configuraciones y tipos de parte** son listas paginadas estándar. Los años salen de las configuraciones del modelo.
4. **`posicion`:** `delantera`, `trasera`, `noAplica`. **`lado`:** `izquierdo`, `derecho`, `ambos`, `noAplica`. Son los de arranque y pueden crecer.
5. **`GET /aut/vinculos`** trae `concepto: { codigo, nombre }` y `parte: { numero, descripcion }`, en la misma consulta.
6. **422 `aut.configuracion.motor_requerido`** trae `motores: [ { configuracionId, motor } ]` al nivel del error.
7. **Carga en segundo plano:** 202, y el avance se consulta en `GET /aut/versiones/{id}`, con `avance` de 0 a 100.
8. **`listaPrecioId`:** solo con permiso de precios. La navegación por vehículo no lleva precio.
9. **Orden de los resultados** (DEC-127, 7 y 8): primero lo que tiene existencia; después original, equivalente y genérica. Una pieza reemplazada con existencia va antes que su sustituto. Sin permiso de existencia o con INV deshabilitado, la existencia no ordena.

## Propuesta, pendiente de aprobación: el vehículo de la búsqueda llega a la cotización (D-13)

**Estado:** Propuesta, pendiente de aprobación. No autoriza a programar (DEC-032, DEC-204). La aprobación de §13 no la cubre. El contrato de la cotización, los datos y la migración están en SPEC-VEN-002 §14.

**Base:** BR-AUT-008; FR-AUT-009, FR-AUT-010; UC-AUT-01 (paso 5 y FA1); UC-VEN-02; CP-VEN-54; D-13 (DEC-204, SC-022); SC-014.

### Reglas

1. El vínculo va solo por la interfaz de la aplicación. AUT no llama a VEN en el servidor y VEN no conoce a AUT. AUT no agrega rutas, tablas, migraciones, permisos ni eventos.
2. Esto precisa la recomendación 5(a) de §5.1: VEN no guarda un `configuracionId` con ese nombre sino un contexto genérico `{ tipo, id, texto }`, con `tipo = "aut.configuracion"` e `id = configuracionId`.
3. `texto` = «Vehículo: marca modelo año · motor X», o «· sin motor registrado», con los datos de la configuración que el servidor entregó al elegirla; es el formato que ya usan las pantallas. Se recorta a 200 caracteres. No lleva placa, número de serie ni datos del cliente.
4. La interfaz lo compone y no usa `ICompatibilidad.DescribirConfiguracion`: no tiene ruta HTTP y hoy está declarada en `Automotriz.Contratos` sin implementación encontrada. Esta propuesta no la implementa.
5. Hay contexto cuando la parte se pasa desde una consulta hecha con `configuracionId`: búsqueda de mostrador con vehículo, partes por vehículo, y la ficha o una alternativa abierta desde ellas. Sin vehículo, la parte pasa sin contexto.
6. La búsqueda dentro de la pantalla de venta no tiene vehículo y no cambia.

### Interfaz

- Con `venPos` y `cotizaciones` encendidas y el permiso `ven.cotizacion.crear`, los resultados, las alternativas y la ficha ofrecen «Agregar a la cotización», operable con teclado. Sin eso, las pantallas quedan como hoy.
- Las partes se juntan en la entrada de ticket (SPEC-VEN-002 §14.5), con un contador y la acción «Ir a cotizar», que abre `/venta`. Se reúnen **antes** de ir: salir de una venta en captura la descarta, como hoy.
- Una sola configuración por entrada. Si se agrega una parte con otro vehículo, se pregunta: cambiar el vehículo (las partes ya juntadas se quedan) o no agregar. Nunca se reemplaza en silencio.
- Una parte «sin aplicación» al vehículo se puede agregar con confirmación que lo dice; «verificar» muestra su marca (BR-AUT-007).
- No se mandan precio ni existencia: los calcula la venta. Una parte sin existencia se puede cotizar (BR-AUT-006).

### Criterios de aceptación (pasa o falla)

| Nº | Criterio |
|---|---|
| 1 | Con vehículo en contexto, desde la búsqueda y desde partes por vehículo, la cotización guardada lleva `tipo`, `id` y `texto` de ese vehículo (parte de interfaz de CP-VEN-54) |
| 2 | Al pasar desde la ficha o desde una alternativa abierta con vehículo, ocurre lo mismo |
| 3 | Sin vehículo, la cotización se guarda sin contexto |
| 4 | Un segundo vehículo distinto no entra sin la respuesta de la persona |
| 5 | Sin el permiso o con alguna bandera apagada no hay acción ni cambio visible |
| 6 | Ninguna petición de AUT cambia y las bibliotecas de ventas siguen sin palabras del giro |

### Casos de prueba

Los criterios 1 a 5 con teclado; texto con y sin motor y recortado a 200; cambio de motor ofrecido por el servidor (viaja la configuración elegida, no la anterior); respuesta vieja que llega tarde (no cambia el vehículo de lo agregado: cada parte toma el de la consulta que la mostró); entrada borrada al cambiar de persona; parte sin aplicación con y sin confirmación. Datos ficticios.

### Mutaciones que deben morir

1. Se manda el `configuracionId` anterior al cambiar de vehículo o de motor.
2. Se adjunta el vehículo actual de la pantalla a un resultado de una consulta anterior.
3. Una parte sin vehículo recibe contexto.
4. El segundo vehículo reemplaza al primero sin preguntar.
5. La ficha abierta con vehículo agrega la parte sin contexto.

### Archivos a reservar para programarlo

En `src/frontend/aplicacion/src/app/automotriz/`: `busqueda-mostrador.ts`, `navegacion-por-vehiculo.ts`, `resultados-de-partes.ts`, `ficha-parte.ts`, `comun-aut.ts`, `pase-a-cotizacion.ts` y `pase-a-cotizacion.spec.ts` (nuevos), y las pruebas existentes `busqueda-mostrador.spec.ts`, `navegacion-por-vehiculo.spec.ts` y `ficha-parte.spec.ts`. Se programa en la misma iteración que la parte de interfaz de SPEC-VEN-002 §14.9, después del servidor.

### Preguntas para el dueño del producto

| Nº | Pregunta | Recomendación |
|---|---|---|
| A1 | ¿Se permite juntar para cotizar una parte sin aplicación al vehículo? | Sí, con confirmación; hoy la ficha deriva a cotización |
| A2 | ¿Basta juntar las partes antes de ir a la venta, o hace falta buscar por vehículo sin salir de un ticket ya armado? | Juntar antes; el panel de búsqueda por vehículo dentro de la venta, en otra enmienda si el mostrador lo pide |

## Estado de implementación (2026-12-05)

Esta sección no cambia alcance, contratos, reglas ni estados de aprobación. Describe lo que se verificó leyendo `origin/main` (`7327850a`): código, migraciones, nombres de pruebas, la matriz de trazabilidad y las auditorías de `docs/hallazgos/2026-12-05-*.md`. No se compiló, no se corrieron pruebas ni se consultó la CI. Los defectos de las auditorías se hallaron por lectura, sin reproducirlos.

**Construido**
- Rutas de `/api/v1/aut` (`src/backend/Modulos/Automotriz/Automotriz.Api/`): navegación (`RutasDeNavegacion.cs`), aplicaciones (`RutasDeAplicaciones.cs`), referencias cruzadas, vínculos y números alternos (`RutasDeReferenciasYVinculos.cs`), búsqueda, partes por configuración y ficha (`RutasDeBusqueda.cs`), versiones con activar y descartar (`RutasDeVersiones.cs`, `ProcesadorDeVersiones.cs`) y vehículo de la unidad (`RutasDeVehiculoDeUnidad.cs`).
- Tablas `aut_*` en `database/migrations/aut/0001` a `0003`.
- Contrato `ICompatibilidad` (`Automotriz.Contratos/Compatibilidad.cs`); fuentes de búsqueda en `Automotriz.Aplicacion/FuentesDeBusqueda.cs`. Eventos declarados en `DeclaracionAutomotriz.cs`, entre ellos `aut.version.activada`.
- Los identificadores de tres partes `aut.*` citados en esta especificación aparecen como literal en el código (búsqueda de texto).
- Pantallas en `src/frontend/aplicacion/src/app/automotriz/`, bajo la bandera `aut`, encendida en `app/entorno.ts`.
- Vehículo de la búsqueda en la cotización (sección anterior, DEC-207): `Ventas/CotizacionContextoPruebas.cs` (`CP_VEN_54_…`) y `automotriz/pase-a-cotizacion.spec.ts` («CP-VEN-54»); IT-201 e IT-208.

**Pruebas**
- Con identificador en el nombre: `AC-AUT-01` (`Automotriz/BusquedaPruebas.cs`), `AC-AUT-02` (`ReferenciasYVinculosPruebas.cs`), `AC-AUT-04` (`CargaEnSegundoPlanoPruebas.cs`, entre otras). `AC-AUT-03`: cubierto por la prueba `BR_AUT_002_…` según la matriz; H1 (abajo) es un caso que esa cobertura no impide.
- `CP-AUT-50` a `CP-AUT-52`: cubiertas por nombre: ver `COBERTURA-CP-2026-12-26.md`. Hay pruebas de temas afines (`BR_AUT_007_…` en `AplicacionesPruebas.cs`, `BR_AUT_004_…` en `BusquedaPruebas.cs`), no auditadas contra el texto de esos casos.
- El volumen (`VolumenDeBusquedaPruebas.cs`) solo corre con `PLATAFORMA_VOLUMEN_AUT=1`.

**Defectos abiertos al redactar** (`2026-12-05-catalogo.md`; asignados a IT-303, sin integrar)
- H1, grave: un paquete puede dejar una aplicación sin motor en una parte que depende del motor (BR-AUT-002).
- H4: la búsqueda por texto no usa la descripción ni el índice de texto completo. H5: con texto y vehículo sin motor no se avisa que falta. H6: se ofrece como sustituto un concepto inactivo. H10: con regla de ceros por marca, la ficha omite referencias.

**Pendiente o no verificado**
- La sección `reglasNormalizacion` del paquete no se admite; `desambiguar` no se devuelve (`Modulos/Automotriz/LEEME.md`).
- Marcas, motores, reglas de ceros y sinónimos no vienen sembrados: son datos del cliente. No se verificó ninguna carga de su catálogo real.
- La pregunta V3 del vehículo en la cotización sigue pendiente (encabezado). FR-AUT-012 (`CP-AUT-53`): E2.
