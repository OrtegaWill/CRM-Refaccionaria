# SPEC-TER-001 — Terceros y unidades del cliente

| | |
|---|---|
| **Aprobación DEC-207 (2026-12-04)** | **Aprobada** §14. Prevalece sobre las notas «pendiente de aprobación» de esas secciones |
| Módulo | TER |
| Entrega | E1 (incluye el cambio de propietario, adelantado: DEC-194, SC-017) |
| Estado | **Aprobada** el 2026-12-01 por el dueño del producto (DEC-111) |
| Depende de | SPEC-CORE-001, SPEC-CORE-002; SPEC-CAT-001 solo por contrato, para validar la lista de precios (DEC-115, punto 3) |
| Decisiones | ADR-008; DEC-052, DEC-054, DEC-115, DEC-204 |
| Adición | §14, importación de clientes y proveedores: **Aprobada** (DEC-207). Servidor IT-200, pantalla IT-203 |

## 1. Objetivo

Tener una sola ficha por persona o empresa, usada por ventas, compras, finanzas, CRM y taller, y conocer las unidades que se le atienden.

## 2. Alcance

Incluye: Tercero con roles; contactos; direcciones; identificación fiscal básica; clasificación; condiciones de cliente y de proveedor; advertencia de duplicados; inactivar y bloquear; documentos; cliente público en general; unidades y su historial de propietarios; vista única.

No incluye: Fusión de duplicados (V1); crédito (SPEC-FIN-001); datos fiscales para CFDI (SPEC-FIS-001); datos de vehículo (SPEC-AUT-001).

## 3. Requisitos, reglas e historias

| Tipo | Identificadores |
|---|---|
| Requisitos | FR-TER-001 a 013 |
| Reglas | BR-TER-001 a 005 |
| Historias | US-TER-001 a 006 |
| Casos de uso | UC-TER-01, 02, 04, 05 |
| Criterios de aceptación | AC-TER-01, 02; CP-TER-50 a 53; importación: IMP-1 a IMP-7 (§14.11, numeración local) |

## 4. Entidades y modelo de datos

`ter_tercero`, `ter_tercero_rol`, `ter_contacto`, `ter_direccion`, `ter_clasificacion`, `ter_condicion_cliente`, `ter_condicion_proveedor`, `ter_tipo_unidad`, `ter_unidad`, `ter_unidad_propietario`. Importación (§14; `database/migrations/ter/0002`): tabla `ter_importacion` y columna `ter_tercero.clave_externa`, opcional, única por empresa sin distinguir mayúsculas. Diccionario de datos §2 y §3. Responsabilidad de cada tabla en `05-data-model/catalogo-tablas.md`; convenciones en `05-data-model/modelo-fisico.md`.

## 5. Contratos de API

Convenciones en `04-architecture/catalogo-api.md` §1.

| Operación | Ruta | Permiso |
|---|---|---|
| Terceros | `GET /ter/terceros?q=&rol=`, `POST`, `PUT`; `POST /{id}/roles`, `/inactivar`, `/bloquear` | `ter.tercero.crear`, `ter.tercero.editar` (el de `/{id}/roles` depende del rol: §5.1) |
| Duplicados | `POST /ter/terceros/buscar-duplicados` | `ter.tercero.crear` |
| Contactos y direcciones | `GET`, `POST`, `PUT`, `DELETE` lógico | `ter.tercero.consultar` (lectura); escritura `ter.tercero.editar_contacto` o `ter.tercero.editar` (§5.2) |
| Condiciones | `GET`, `PUT /ter/terceros/{id}/condiciones` | `ter.tercero.condiciones` |
| Vista única | `GET /ter/terceros/{id}/historial` | `ter.tercero.crear` más el permiso de cada sección |
| Unidades | `GET /ter/unidades?identificador=&clienteId=`, `POST`, `PUT`; `POST /{id}/cambiar-propietario` | `ter.unidad.administrar` |

Rutas que además existen en el código (`Terceros.Api/Rutas*.cs`) y faltaban en la tabla anterior, con el permiso que hoy exige el código; donde difiera de la columna de arriba, es el de DEC-115 (1):

| Operación | Ruta | Permiso |
|---|---|---|
| Lecturas | `GET /ter/terceros`, `/terceros/{id}`, `/terceros/{id}/contactos`, `/terceros/{id}/direcciones`, `/terceros/{id}/historial`, `/unidades`, `/unidades/{id}` | `ter.tercero.consultar` (el historial exige además el permiso de cada sección) |
| Quitar rol | `DELETE /ter/terceros/{id}/roles/{rol}` | `ter.tercero.editar` |
| Inactivar y reactivar | `POST /ter/terceros/{id}/inactivar`, `/reactivar` | `ter.tercero.inactivar` |
| Bloquear | `POST /ter/terceros/{id}/bloquear` | `ter.tercero.bloquear` |
| Duplicados de una ficha | `GET /ter/terceros/{id}/duplicados` | `ter.tercero.crear` |
| Clasificaciones | `GET /ter/clasificaciones`; `POST`, `PUT /{id}` | `ter.tercero.consultar` (lectura), `ter.tercero.editar` |
| Propietarios de una unidad | `GET /ter/unidades/{id}/propietarios` | `ter.tercero.consultar` |
| Tipos de unidad | `GET /ter/tipos-unidad`; `POST`, `PUT /{id}` | `ter.tercero.consultar` (lectura), `ter.unidad.administrar` |

Importación de clientes y proveedores (contrato completo en §14.2; permisos en §14.3):

| Operación | Ruta | Permiso |
|---|---|---|
| Simular o aplicar | `POST /ter/importaciones` (multiparte) | `ter.tercero.importar`, `.crear`, `.editar`; `.condiciones` si hay columnas de condiciones |
| Plantilla y consulta | `GET /ter/importaciones/plantilla`, `/ter/importaciones`, `/ter/importaciones/{id}` | `ter.tercero.importar` |

El objeto Tercero agrega `claveExterna` (nulo si no tiene), de solo lectura.

### 5.1 Contrato detallado (coordinador, DEC-076 A; contrato primero)

Lo fija el coordinador para que la interfaz y el servidor se construyan en paralelo. No cambia el alcance ni las reglas de §6 a §9. Lo que el servidor descubra que no cuadra se reporta como precisión y no se inventa. Las columnas que el diccionario de datos no detalla (contactos, direcciones, condiciones) se proponen aquí a partir de FR-TER-003, 004, 006 y 007 y se confirman al escribir el modelo físico.

**Convenciones comunes**
- **Listas:** `{ datos, pagina, tamano, total }`, con tamaño máximo 200.
- **`PUT`:** exige `version`. Una versión vieja responde 409 `core.version_obsoleta`. Las acciones (`/roles`, `/inactivar`, `/bloquear`, `/cambiar-propietario`) y el `DELETE` lógico también envían `version` (en el cuerpo; en el `DELETE`, como parámetro `?version=`).
- **Idempotencia (regla dura 11):** toda escritura que crea o cambia un documento acepta el encabezado `Idempotency-Key` (1 a 64 caracteres), con las reglas de SPEC-CORE-002 §5.1: misma clave y mismo cuerpo, la respuesta guardada; misma clave con otro cuerpo, 422 `core.idempotencia.cuerpo_distinto`. Aplica a todas las escrituras de este contrato. `buscar-duplicados` es una consulta con `POST` y no la exige.
- **Fechas y enumerados:** ISO 8601 con zona; enumerados en camelCase.
- **Aislamiento (regla dura 4):** terceros, condiciones y unidades son de la empresa (BR-TER-003, DEC-052). La empresa sale de la sesión; ninguna ruta ni cuerpo acepta `empresaId` ni `sucursalId`. Un recurso de otra empresa responde 404 `core.no_existe`.
- **Bitácora (BR-CORE-003):** todo cambio queda en bitácora con valores anteriores y nuevos, sin secretos. Bloquear, inactivar, cambiar condiciones y cambiar propietario guardan además el `motivo`.
- **Eventos:** se publican en la misma transacción (`ter.tercero.creado`; `ter.tercero.actualizado` en todo cambio del tercero, incluidos roles, condiciones, inactivar y bloquear; `ter.unidad.propietario_cambiado`).
- **Errores comunes:** 400 `core.peticion_mal_formada`; 401; 403 `core.permiso.denegado` y `core.modulo.deshabilitado`; 404 `core.no_existe`; 422 `core.datos_invalidos` con `detalle: [ { campo, mensaje } ]`.
- **428:** ninguna ruta de TER exige autorización de excepción; no hay política de TER que se pueda exceder (duda 8).
- **Sin borrado:** no existe `DELETE` de tercero ni de unidad (BR-TER-002). Un `DELETE` sobre ellos responde 405.
- **Lectura:** a falta de un permiso de consulta (duda 1), las lecturas de terceros, contactos, direcciones y unidades exigen `ter.tercero.crear`, `ter.tercero.editar` o `ter.unidad.administrar`, según el recurso.

**Tercero**
- **Objeto:** `{ id, tipoPersona: "fisica"|"moral", nombre, nombreComercial, identificadorFiscal, clasificacionId, estado: "activo"|"inactivo", bloqueadoVentas, bloqueadoCompras, esPublicoGeneral, incompleto, roles: ["cliente"|"proveedor"|"prospecto"], contactoPrincipal: { id, nombre, telefono }, version, creadoEn }`. `incompleto` lo calcula el servidor (duda 4).
- **`GET /ter/terceros?q&rol&estado&clasificacionId&incompleto&bloqueado&pagina&tamano`:** `q` busca por nombre, nombre comercial, identificador fiscal y teléfono de contactos, sin acentos ni mayúsculas. Orden por defecto: nombre.
- **`GET /ter/terceros/{id}`:** el mismo objeto.
- **`POST /ter/terceros`** (`ter.tercero.crear`), responde 201 con `Location`:
  - Cuerpo completo: `{ tipoPersona, nombre, nombreComercial?, identificadorFiscal?, clasificacionId?, roles?: [rol], confirmaDistinto?: boolean }`.
  - **Alta rápida (§6.2):** basta `{ nombre, telefono }`; el servidor crea el contacto principal con ese teléfono, asigna `tipoPersona` por omisión como valor del negocio pendiente (duda 4) y deja `incompleto: true`. Los datos que falten se completan con `PUT`.
  - **Coincidencias (§6.1):** si hay coincidencia por teléfono exacto o nombre parecido y no viene `confirmaDistinto: true`, responde 409 `ter.tercero.posible_duplicado` con `coincidencias` (misma forma que `buscar-duplicados`); el cliente puede usar la ficha existente (`POST /{id}/roles`) o reenviar con `confirmaDistinto: true`.
  - **Identificador fiscal repetido:** responde siempre 409 `ter.tercero.identificador_fiscal_repetido`, con `existente: { id, nombre, roles }`; `confirmaDistinto` no lo evita (BR-TER-001). Si dos altas simultáneas chocan, la segunda recibe esta respuesta (§8).
  - **Otros errores:** 422 `ter.tercero.clasificacion_no_valida`, 422 `ter.tercero.rol_no_valido`.
  - **El servidor no valida el formato del identificador fiscal ni sus valores genéricos:** ambos los aporta la localización (FIS); la lista de valores genéricos es valor del negocio pendiente (duda 5).
- **`PUT /ter/terceros/{id}`** (`ter.tercero.editar`): `{ tipoPersona?, nombre?, nombreComercial?, identificadorFiscal?, clasificacionId?, version }`. No cambia `roles`, `estado`, bloqueos ni `esPublicoGeneral`. Errores: los de identificador fiscal y clasificación del alta, y 422 `ter.tercero.publico_general_no_editable` para cambiar `identificadorFiscal` o `tipoPersona` del público en general.
- **`POST /ter/terceros/{id}/roles`** (permiso según el rol, DEC-219 H-28 A): agregar `cliente` pide `ter.tercero.crear`; cualquier otro valor de `rol` (o su ausencia) pide `ter.tercero.editar`. Un permiso no sustituye al otro. Sin el que corresponde, 403 `core.permiso.denegado`, antes de leer la ficha. `{ rol, version }`; responde 200 con el tercero. Errores: 422 `ter.tercero.rol_repetido`, 422 `ter.tercero.rol_no_valido`. `DELETE /{id}/roles/{rol}` pide siempre `ter.tercero.editar`. La pantalla ofrece «Agregar rol» solo a quien tiene el permiso de ese rol. Quitar un rol no está previsto (duda 6).
- **`POST /ter/terceros/{id}/inactivar`** (`ter.tercero.editar`, duda 7): `{ motivo, version }`; responde 200. 422 `ter.tercero.publico_general_protegido` para el público en general. Reactivar no está previsto (duda 6). Un tercero inactivo no admite operaciones nuevas en los módulos que lo consultan por `ITerceros`.
- **`POST /ter/terceros/{id}/bloquear`** (`ter.tercero.editar`, duda 7): `{ bloqueadoVentas, bloqueadoCompras, motivo, version }`; los valores son los finales, de modo que `false` desbloquea. Responde 200. 422 `ter.tercero.publico_general_no_bloqueable` (§8) y 422 `ter.tercero.motivo_requerido`. VEN consulta el bloqueo por contrato y rechaza la venta con su propio código; TER no conoce las ventas.
- **Público en general (BR-TER-005):** lo crea la migración, uno por empresa. No se crea, no se bloquea, no se inactiva y no admite roles distintos de `cliente`.

**Duplicados (§6.1)**
- **`POST /ter/terceros/buscar-duplicados`** (`ter.tercero.crear`), cuerpo `{ nombre?, identificadorFiscal?, telefono?, excluirId? }`, con al menos un campo. Responde 200 `{ coincidencias: [ { tercero: { id, nombre, identificadorFiscal, roles, estado }, criterios: ["identificadorFiscal"|"telefono"|"nombre"] } ] }`.
- **Criterios:** identificador fiscal exacto (ignorando los genéricos) y teléfono exacto. El criterio de nombre parecido es el de la pregunta abierta 3 de §12 (sin acentos ni mayúsculas, con tolerancia de una diferencia) mientras el dueño del producto no lo cambie.
- **Fusión:** no existe en E1 (V1).

**Contactos y direcciones** (escritura con `ter.tercero.editar_contacto` o `ter.tercero.editar`, §5.2; el tercero va en la ruta y debe ser de la empresa)
- **Rutas:** `GET`, `POST /ter/terceros/{id}/contactos`; `PUT`, `DELETE /ter/terceros/{id}/contactos/{contactoId}`; ídem para `/direcciones/{direccionId}`. `GET` admite `?activo`. El `DELETE` es lógico: responde 204 y el elemento queda `activo: false`.
- **Contacto:** `{ id, nombre, puesto, telefono, telefonoAlterno, correo, preferenciaContacto, esPrincipal, consentimientoComunicaciones, consentimientoEn, activo, version }`.
  - Son datos personales (§9).
  - `consentimientoEn` lo fija el servidor cuando `consentimientoComunicaciones` cambia.
  - `preferenciaContacto` es texto libre hasta que el negocio enumere los medios (valor del negocio pendiente).
  - Errores: 422 `ter.contacto.principal_repetido` (ya hay otro principal activo; no se reasigna solo, duda 9) y 422 `ter.contacto.sin_medio` si no trae ni teléfono ni correo.
- **Dirección:** `{ id, tipo: "fiscal"|"entrega"|"cobranza", calle, numeroExterior, numeroInterior, colonia, municipio, estado, codigoPostal, pais, referencias, activo, version }`. Son campos de texto: la dirección fiscal para el comprobante la valida FIS, no TER. El tipo es obligatorio; se admiten varias por tipo. Error: 422 `ter.direccion.tipo_no_valido`.

**Condiciones comerciales** (`ter.tercero.condiciones`, §9; sin ese permiso la ruta responde 403 y el objeto `tercero` no las incluye)
- **`GET /ter/terceros/{id}/condiciones`:** `{ cliente: { listaPrecioId, descuentoPorcentaje, descuentoDesde, descuentoHasta, descuentoTope, vendedorId, version } | null, proveedor: { condicionesPago, plazoEntregaDias, monedaId, version } | null }`. Cada bloque es `null` si el tercero no tiene ese rol.
- **`PUT /ter/terceros/{id}/condiciones`:** `{ cliente?: {…, version}, proveedor?: {…, version} }`; reemplaza el bloque enviado y responde 200 con el objeto completo. `descuentoDesde` y `descuentoHasta` son opcionales; `descuentoPorcentaje: null` quita el descuento.
- **Reglas y errores:**
  - 422 `ter.condicion.rol_no_asignado`: el bloque no corresponde a un rol del tercero.
  - 422 `ter.condicion.vigencia_incoherente`: `descuentoHasta` anterior a `descuentoDesde`, o vigencia sin porcentaje.
  - 422 `ter.condicion.porcentaje_fuera_de_rango`: fuera de 0 a 100.
  - 422 `ter.condicion.tope_fuera_de_rango`: el tope no es positivo (su unidad es la duda 3).
  - 422 `ter.condicion.lista_no_existe`: la lista de precios no existe o está inactiva.
  - 422 `ter.condicion.vendedor_no_valido`: el usuario no existe en la empresa.
- **Alcance de esta regla:** el descuento del cliente es un dato de condiciones. Que gane el mayor de los descuentos de una línea y que no se sumen lo decide VEN (regla dura 7), no TER. Los valores de listas, descuentos y topes son del negocio y no se siembran.
- **Proveedor:** `condicionesPago` es texto libre y `monedaId` apunta a `core_moneda`; debe ser una moneda activa, general o de la empresa, comprobada por contrato con CORE (422 `ter.condicion.moneda_no_valida`; IT-200). Los plazos reales son valor del negocio pendiente.

**Vista única (FR-TER-009, §6.3)**
- **`GET /ter/terceros/{id}/historial?modulo&desde&hasta&pagina&tamano`** (`ter.tercero.crear` más el permiso de cada sección). Responde 200 `{ tercero: { id, nombre }, secciones: [ { modulo, titulo, total, pagina, tamano, elementos: [ { tipo, id, folio, fecha, resumen, importe, estado } ] } ] }`, de lo más reciente a lo más antiguo dentro de cada sección.
- **Composición (corregida por D-12, aceptada en DEC-204):** TER pide cada sección por `ISeccionHistorialTercero` a los módulos que la aportan. La forma de `elementos` es la común; cada módulo la llena y TER no la interpreta. Una sección cuyo permiso no tiene el usuario se omite, sin 403 ni pista de que existe.
  - **Módulo deshabilitado** en la empresa y sucursal de la sesión: **la lectura histórica permanece** (`04-architecture/arquitectura-modular.md` §6). Su sección se entrega con los mismos datos, filtros, paginación y permiso, queda de solo lectura y no ofrece operaciones nuevas.
  - **Módulo ausente** (sin implementación registrada): no aporta sección.
  - **Precisión propuesta, por confirmar en el plan técnico:** cada sección lleva `soloLectura` (`true` si su módulo está deshabilitado) para que la pantalla lo diga; una sección deshabilitada sin elementos se entrega con `total: 0`.
  - **Construido (IT-200):** cada sección lleva `soloLectura` y la de un módulo deshabilitado se entrega (CP-TER-52).
- **Errores:** 404 `core.no_existe` si el tercero no es de la empresa; si un módulo falla, su sección llega con `error: "no-disponible"` y las demás se entregan.

**Unidades** (`ter.unidad.administrar`; DEC-054: nada del vehículo vive aquí, lo agrega AUT con la misma llave)
- **Objeto:** `{ id, tipoUnidadId, tipoUnidad: { id, nombre }, identificador, descripcion, medidaUso: "kilometros"|"horas", lecturaUso, estado: "activa"|"baja", propietarioActual: { terceroId, nombre, desde }, version }`.
- **`GET /ter/unidades?identificador&clienteId&tipoUnidadId&estado&q&pagina&tamano`:**
  - `identificador` es coincidencia exacta, sin distinguir mayúsculas.
  - `clienteId` devuelve solo las unidades cuyo propietario **vigente** es ese cliente: el propietario anterior deja de verlas en su lista activa (BR-TER-004).
  - Por omisión, `estado=activa`.
- **`GET /ter/unidades/{id}`:** el mismo objeto.
- **`POST /ter/unidades`:** `{ tipoUnidadId, identificador, descripcion, medidaUso?, lecturaUso?, propietarioId }`; responde 201. El propietario abre su primera vigencia. `medidaUso` por omisión sale del tipo de unidad (duda 10).
  - 422 `ter.unidad.identificador_repetido`: ya existe esa combinación de empresa, tipo e identificador. El `detalle` lleva `existente: { id, propietarioActual: { terceroId, nombre } }` y `ofreceCambioPropietario: true` cuando el propietario es otro (§8).
  - 422 `ter.unidad.tipo_no_valido`.
  - 422 `ter.unidad.propietario_no_valido`: el tercero no existe, está inactivo o no tiene el rol `cliente` (duda 11).
- **`PUT /ter/unidades/{id}`:** `{ tipoUnidadId?, identificador?, descripcion?, medidaUso?, lecturaUso?, estado?: "activa"|"baja", version }`. No cambia el propietario. Un cambio de `lecturaUso` queda en bitácora. Mismos errores de identificador y tipo; 409 `ter.unidad.transicion_invalida` para volver a `activa` una unidad en `baja` si la regla no lo permite (duda 12).
- **`POST /ter/unidades/{id}/cambiar-propietario` (§6.4):** `{ nuevoPropietarioId, motivo?, version }`; responde 200 `{ unidad, propietarioAnterior: { terceroId, desde, hasta }, propietarioNuevo: { terceroId, desde } }`.
  - En una sola transacción cierra la vigencia del propietario actual y abre la del nuevo, de modo que siempre hay exactamente un propietario vigente. Las órdenes anteriores conservan su cliente original.
  - Publica `ter.unidad.propietario_cambiado`.
  - Errores: 422 `ter.unidad.mismo_propietario`, 422 `ter.unidad.propietario_no_valido`, 422 `ter.unidad.en_baja`.
  - La entrega es E2 (encabezado de la especificación); la ruta queda definida para no cambiar el contrato después (duda 13).
- **`GET /ter/unidades/{id}/propietarios`:** historial de vigencias `[ { terceroId, nombre, desde, hasta } ]`, de lo más reciente a lo más antiguo. Es una ruta que §5 no lista y que la línea de tiempo necesita (duda 14).

**Documentos del tercero (FR-TER-010).** Usan `/core/archivos` de SPEC-CORE-002 con `entidad` y `entidadId` del tercero y el permiso `ter.tercero.editar`; TER no define rutas propias (duda 15).

**Permisos de TER** (los declara el módulo, como en IT-018): `ter.tercero.crear`, `ter.tercero.editar`, `ter.tercero.editar_contacto`, `ter.tercero.condiciones`, `ter.unidad.administrar`. Todos con alcance de empresa.

**Clasificaciones, tipos de unidad y valores del negocio.** No hay datos sembrados que dependan del negocio: la lista de clasificaciones de cliente (pregunta abierta 1) y los tipos de unidad del cliente de validación (DP-08, pregunta abierta 2) son **valor del negocio pendiente**. Las semillas de la migración solo traen las que el expediente fija para todo giro (FR-TER-002 enumera mostrador, taller, flotilla, mayoreo y distribuidor como ejemplo de lista configurable; no se toman como definitivas).

**Dudas para el coordinador**
1. **Permiso de lectura:** §5 no define permiso de consulta de terceros y unidades; este contrato usa los de crear, editar o administrar. ¿Se agrega `ter.tercero.consultar`?
2. **Estado de aprobación:** el encabezado dice «Aprobada» (DEC-111), pero la tabla de §13 sigue en «Pendiente».
3. **Tope de descuento (FR-TER-006):** no se dice si es porcentaje o importe, ni por documento o por periodo.
4. **Alta rápida:** `ter_tercero` no tiene columna para «incompleta» ni valor por omisión de `tipoPersona`; hay que decidir ambos (¿`incompleto` derivado de campos faltantes?).
5. **Identificador fiscal:** los valores genéricos y el formato válido los debería aportar FIS. TER sin FIS no puede decidir qué es genérico; falta el contrato (¿parámetro de CORE o contrato de FIS?).
6. **Quitar un rol y reactivar un tercero inactivo** no están en §5. ¿Se agregan `DELETE /{id}/roles/{rol}` y `/reactivar`?
7. **Permiso de inactivar y bloquear:** §5 no lo dice; se supuso `ter.tercero.editar`. ¿Merece uno propio (por ejemplo, `ter.tercero.bloquear`) por ser acción sensible?
8. **Autorización (428):** no hay política definida en TER. ¿Un descuento de condiciones fuera de un límite debe exigirla?
9. **Contacto principal:** el contrato rechaza un segundo principal. ¿Debe más bien reasignarse solo?
10. **Medida de uso de la unidad:** el diccionario la pide obligatoria y el tipo de unidad también define cómo se mide; hay que decidir cuál manda.
11. **Propietario de una unidad:** ¿puede ser el público en general? ¿Se exige el rol `cliente`?
12. **Baja de unidad:** ¿se puede reactivar?
13. **Entrega del cambio de propietario:** el encabezado dice E2, pero §6.4 y §10 lo prueban como parte de la especificación. ¿Entra en E1?
14. **Rutas faltantes en §5:** historial de propietarios de la unidad, lista de clasificaciones y lista de tipos de unidad (hacen falta para los selectores de la interfaz); `catalogo-api.md` §3 lista además `GET /{id}/duplicados`, que §5 no contiene.
15. **Documentos del tercero:** valor de `entidad` en `/core/archivos` y tipos de archivo permitidos para constancias y contratos (SPEC-CORE-002 solo admite JPEG, PNG y PDF).
16. **Dependencia TER a CAT:** las condiciones validan la lista de precios, pero el encabezado «Depende de» no declara a CAT y la regla dura 3 no menciona esa dependencia; hace falta un contrato en proceso de CAT (por ejemplo, `IListasPrecio.Existe`) o confirmar la dependencia. — **Resuelta:** DEC-115 (3). TER exige CAT, solo por contrato; CAT nunca consulta a TER.
17. **Forma común de `elementos` del historial:** falta fijar `ISeccionHistorialTercero` con los equipos de VEN, FIN, FIS, CRM y TAL.

### 5.2 Permiso limitado de editar contactos y direcciones (DEC-219 H-29 A; IT-383) — PROVISIONAL

Decisión: la matriz de `permisos.md` da «L» en editar tercero a vendedor, comprador y asesor de servicio (corregir un teléfono sin tocar lo comercial). Se precisa así, hasta que el negocio confirme los campos:

- **Permiso nuevo `ter.tercero.editar_contacto`** (alcance de la asignación, no exige empresa). El límite no es un valor numérico: se declara **por el propio permiso**, que cubre únicamente estas seis operaciones y todos los campos de sus cuerpos: `POST`, `PUT` y `DELETE` lógico de `/ter/terceros/{id}/contactos[/{contactoId}]` y de `/direcciones[/{direccionId}]`.
- **Fuera del permiso (siguen con su permiso de siempre):** los datos del tercero (nombre, identificador fiscal, clasificación; `ter.tercero.editar`), roles, estado, bloqueo, condiciones y crédito (`ter.tercero.condiciones`), unidades, clasificaciones, documentos del tercero y la importación. Ningún dato fiscal entra: son del tercero, no de contacto ni dirección.
- **Quién lo trae de origen (semilla):** Administrador de empresa, Gerente de sucursal, Supervisor, Administrativo, Vendedor y Comprador. Asesor de servicio no existe como rol semilla en TER: lo siembra TAL al declarar su rol (no se inventa aquí).
- **Quien ya tiene `ter.tercero.editar`** conserva la escritura de contactos y direcciones sin necesitar el nuevo, de modo que las copias de rol hechas antes no pierden nada. Lo inverso no vale: `editar_contacto` no abre nada más. Esto es lo más restrictivo compatible con lo ya en uso.
- **Copias de rol ya hechas:** el código solo siembra roles semilla; una copia o un rol creado por el negocio **no recibe el permiso nuevo por sí solo**. Un administrador lo agrega al rol que lo necesite (en particular a los que hoy dependen de un supervisor).
- **Evaluación:** el permiso se comprueba en la operación, antes de leer el tercero (sin él, 403 `core.permiso.denegado` y ningún rastro de existencia). Cada escritura conserva idempotencia, bitácora con valor anterior y nuevo, y el evento `ter.tercero.actualizado`.
- **Pantalla:** la ficha muestra «Agregar», «Editar» y «Quitar» de contactos y direcciones a quien tenga cualquiera de los dos permisos; los demás controles de la ficha siguen con `ter.tercero.editar`.
- **Pruebas:** `PermisoLimitadoDeTercerosPruebas` (H29_…), por HTTP, con permiso limitado, sin permiso, otra empresa, idempotencia, bitácora y evento.

## 6. Flujos

1. Alta: antes de guardar se buscan coincidencias por identificador fiscal exacto, teléfono exacto y nombre parecido; si hay, se muestran y el usuario elige usar la ficha existente (agregándole el rol) o confirmar que es otra. Al usar la existente solo se envían los roles marcados que su permiso admite (§5.1); la pantalla avisa de los que no se agregarán. Un rechazo del servidor se muestra en el formulario.
2. Alta rápida de mostrador: nombre y teléfono bastan; la ficha queda marcada como incompleta.
3. Vista única: TER compone la respuesta pidiendo a cada módulo su sección por un contrato común (`ISeccionHistorialTercero`). Un módulo deshabilitado conserva su sección en solo lectura; un módulo ausente no aporta sección (D-12, DEC-204).
4. Cambio de propietario: se cierra la vigencia del propietario actual y se abre la del nuevo; las órdenes anteriores conservan su cliente original.

## 7. Validaciones

- Identificador fiscal único por empresa, salvo los genéricos.
- Un tercero con operaciones no se elimina.
- Un solo contacto principal.
- Vigencia del descuento coherente; porcentaje y tope dentro de rango.
- Identificador de unidad único por empresa y tipo.
- Un solo propietario vigente por unidad.
- Clave externa única por empresa; las validaciones de la importación son las de §14.5 a §14.7.

## 8. Excepciones y recuperación

- Dos altas simultáneas del mismo identificador fiscal: la segunda recibe conflicto y la ficha existente.
- Tercero bloqueado para ventas: las ventas a crédito y de contado a su nombre se rechazan con el motivo; el público en general no puede bloquearse.
- Unidad registrada a nombre de otro cliente: se ofrece el cambio de propietario.

## 9. Seguridad

Condiciones comerciales solo con `ter.tercero.condiciones`. Datos personales marcados en el diccionario. El consentimiento de comunicaciones se guarda por contacto.

## 10. Pruebas

Integración: tercero con dos roles; duplicado por identificador fiscal; alta rápida; vista única con módulos habilitados, deshabilitados (sección en solo lectura) y ausentes (sin sección); cambio de propietario. Aceptación: AC-TER-01, 02.

Importación: casos de §14.12 en `Pruebas/Integracion/Terceros/ImportacionDeTerceros*.cs`; el 19 (medición con 50,000 filas) se midió en IT-253 con `Pruebas/Integracion/Terceros/VolumenDeImportacionDeTercerosPruebas.cs` (solo con `PLATAFORMA_VOLUMEN_IMPORTACION=1`; no corre en la CI): pasa 1 de 1 en 4 min 44 s, con 40,000 creados y 10,000 actualizados; aplicación 273 s; memoria pico 704 MB. Se midió con el servidor cargado (carga 10.1 al iniciar y 6.1 al terminar). §14.9 no fija límite de tiempo: no se declara cumplido ninguno. Cobertura por caso en `09-testing/matriz-trazabilidad.md`.

## 11. Plan técnico

| Elemento | Detalle |
|---|---|
| Entidades | `Tercero`, `RolTercero`, `Contacto`, `Direccion`, `CondicionCliente`, `CondicionProveedor`, `TipoUnidad`, `Unidad`, `PropietarioUnidad` |
| Contratos | `Terceros.Contratos.ITerceros`, `IUnidades`, `ISeccionHistorialTercero` (la implementan VEN, FIN, FIS, CRM, TAL) |
| Casos de uso | `RegistrarTercero`, `BuscarDuplicados`, `AgregarRol`, `EditarCondiciones`, `InactivarTercero`, `RegistrarUnidad`, `CambiarPropietario`, `ConsultarHistorial` |
| Rutas (DEC-067) | grupo `Terceros`, grupo `Contactos`, grupo `Direcciones`, grupo `Condiciones`, grupo `Unidades` |
| Eventos | `ter.tercero.creado`, `.actualizado`; `ter.unidad.propietario_cambiado` |
| Migraciones | Las diez tablas; clasificaciones y tipos de unidad semilla; público en general por empresa |
| Interfaz | Buscador y ficha del tercero con pestañas; alta rápida desde venta y recepción; aviso de duplicados; ficha de unidad; línea de tiempo |
| Orden | 1) tercero y roles; 2) duplicados; 3) contactos y direcciones; 4) condiciones; 5) unidades; 6) vista única; 7) importación de terceros |

## 12. Preguntas abiertas

1. Clasificaciones de cliente del negocio.
2. Tipos de unidad que atiende el cliente de validación (DP-08).
3. Criterio de nombre parecido: se propone comparación sin acentos ni mayúsculas con tolerancia a una diferencia.

## 13. Aprobación

| Aprobador | Fecha | Decisión |
|---|---|---|
| Dueño del producto | 2026-12-01 | Aprobada (DEC-111) |

**Dudas técnicas resueltas en DEC-115.** Las de negocio se le preguntaron a Ortega el 2026-12-01.

**Decisiones de negocio (DEC-116, Ortega, 2026-12-01):**
11. El tope de descuento del cliente se expresa en **porcentaje**.
12. El propietario de una unidad puede ser **cualquier tercero con rol de cliente**.
13. **Una unidad dada de baja se puede reactivar,** con permiso y registro en bitácora.
14. El **cambio de propietario** de una unidad entra en **E2**. **Reemplazado por DEC-194 (SC-017):** se acepta su adelanto a E1.
15. Se puede **quitar un rol** a un tercero y **reactivar** un tercero, con permiso y registro en bitácora.
16. Al marcar un contacto como principal, **el anterior deja de serlo** automáticamente.

## 14. Adición: importación de clientes y proveedores

**Estado:** Aprobada (DEC-207). La aprobación de §13 no cubre esta sección. Servidor en IT-200 y pantalla en IT-203.

**Base:** paso 7 de §11; `04-architecture/integraciones.md` (importación de terceros, E1); D-11 con IMP-P1 a P11, P13 y P14 (DEC-204); CSV con plantilla (DEC-128); SPEC-CAT-001 §5.1; DEC-115, DEC-116. Origen: `docs/borradores/importacion-de-terceros.md` en la raíz del repositorio.

### 14.1 Alcance

Incluye: carga inicial y recargas de terceros con rol cliente o proveedor desde plantilla CSV propia: datos generales, un contacto, una dirección y condiciones comerciales básicas; simulación, reporte por fila y consulta de cargas.

No incluye: prospectos; saldos iniciales, líneas de crédito y saldos a favor (enmienda posterior a SPEC-FIN-001, D-10, con la misma `claveExterna`); existencias (INV); datos fiscales del comprobante (FIS); unidades y vehículos; documentos; vendedor asignado; consentimiento y preferencia de contacto; varios contactos o direcciones por fila; fusión de duplicados (V1); lectura de Excel.

TER no lee tablas de otros módulos y no conoce el giro ni lo fiscal mexicano.

### 14.2 Contrato de API

Prefijo `/api/v1/ter`; convenciones de `catalogo-api.md` §1 y comunes de §5.1.

| Método | Ruta | Permiso | `Idempotency-Key` |
|---|---|---|---|
| `POST` | `/importaciones` (multiparte: `archivo`, `simular`, `huella?`, `id?`) | `ter.tercero.importar` y los de §14.3 | Sí |
| `GET` | `/importaciones/plantilla` | `ter.tercero.importar` | No |
| `GET` | `/importaciones?pagina&tamano` | `ter.tercero.importar` | No |
| `GET` | `/importaciones/{id}?pagina&tamano` | `ter.tercero.importar` | No |

- `simular` es obligatorio (`true` o `false`), sin valor por omisión. `id` es opcional: lo elige la terminal para consultar el avance mientras la petición sigue abierta.
- **Objeto:** `{ id, estado: "simulada"|"procesando"|"aplicada"|"fallida", nombreArchivo, simular, huella?, totalFilas, filasCorrectas, filasConError, filasConAdvertencia, tercerosCreados, tercerosActualizados, filasSinCambio, errores: [ { fila, columna, codigo, mensaje } ], advertencias: [ misma forma ], totalErrores?, avance, creadoPor: { id, nombre }, creadoEn, aplicadaEn }`.
- `POST` responde 201 en simulación o aplicación inmediata y 202 si queda en cola. La respuesta trae hasta 100 errores y se guardan hasta 10,000. En `GET /{id}`, `pagina` y `tamano` aplican a las listas de errores y advertencias. La lista de cargas no las trae.
- Empresa y sucursal salen de la sesión; una carga de otra empresa responde 404 `core.no_existe`.
- No hay `PUT`, `DELETE` ni deshacer (BR-TER-002). Lo cargado por error se corrige con otra carga o se inactiva en pantalla.
- **Cambio en el objeto Tercero:** agrega `claveExterna` (nulo si no tiene), de solo lectura: `POST` y `PUT /ter/terceros` no la reciben.

### 14.3 Permisos

Permiso nuevo `ter.tercero.importar`, alcance de empresa, sembrado solo en «Administrador de empresa» (IMP-P1). Además se exigen:

| Cuándo | Permiso adicional |
|---|---|
| Siempre | `ter.tercero.crear` y `ter.tercero.editar` |
| Alguna columna de condiciones (de `lista_precio` a `moneda` en §14.4) trae valor | `ter.tercero.condiciones` |

Sin alguno: 403 `core.permiso.denegado`, sin registrar la carga. Se comprueban al recibir el archivo; la carga en cola queda a nombre de quien la envió. La importación no inactiva, reactiva, bloquea ni desbloquea, y no quita roles.

### 14.4 Formato y columnas

CSV: UTF-8 con o sin BOM, o Windows-1252 si no es UTF-8 válido; separador coma o punto y coma según el encabezado; comillas según RFC 4180. La plantilla trae solo encabezados, en UTF-8 con BOM, en el orden de la tabla. Máximo 50,000 filas de datos y 5 MB. Una fila es un tercero. «Obligatoria» se refiere al valor; falta de las columnas `clave_externa`, `nombre` o `roles`, o una columna desconocida, rechaza el archivo.

| Columna | Obligatoria | Destino y regla |
|---|---|---|
| `clave_externa` | Siempre (IMP-P3) | Clave del negocio; hasta 50; única en el archivo y por empresa. Si las numeraciones de clientes y proveedores chocan, el archivo antepone un prefijo |
| `nombre` | En tercero nuevo | Hasta 200 |
| `tipo_persona` | No | `fisica` o `moral`. Vacío en un nuevo: ficha `incompleto` (IMP-P4) |
| `nombre_comercial` | No | Hasta 200 |
| `identificador_fiscal` | No | Hasta 20; se recorta y pasa a mayúsculas; TER no valida su formato |
| `roles` | En tercero nuevo | `cliente`, `proveedor` o ambos separados por `\|`. En uno existente se agregan. `prospecto` no se admite (IMP-P2) |
| `clasificacion` | No | Clave de `ter_clasificacion` activa; no se crean |
| `contacto_nombre` | No | Hasta 200. En un contacto nuevo, vacío: se usa el nombre del tercero |
| `contacto_puesto` | No | Hasta 100 |
| `telefono`, `telefono_alterno` | No | Hasta 30 |
| `correo` | No | Hasta 200 |
| `direccion_tipo` | Si hay otro dato de dirección | `fiscal`, `entrega` o `cobranza` |
| `calle`, `numero_exterior`, `numero_interior`, `colonia`, `municipio`, `estado`, `codigo_postal`, `pais`, `referencias` | No | Largos de `ter_direccion`; `codigo_postal` es texto |
| `lista_precio` | No | Clave de una lista activa de CAT; exige rol cliente |
| `descuento_porcentaje`, `descuento_tope` | No | Punto decimal, hasta cuatro decimales; porcentaje de 0 a 100; tope mayor que 0 y hasta 100 (DEC-116); exigen rol cliente |
| `descuento_desde`, `descuento_hasta` | No | `AAAA-MM-DD`, en la zona horaria de la sucursal; exigen porcentaje; `hasta` no anterior a `desde`; exigen rol cliente |
| `condiciones_pago` | No | Hasta 500; exige rol proveedor |
| `plazo_entrega_dias` | No | Entero de 0 en adelante; exige rol proveedor |
| `moneda` | No | Clave de moneda de CORE; exige rol proveedor |

**Contratos entre módulos** (creados en IT-200): CAT resuelve una lista activa por su clave (`IListasPrecioPorClave`) y CORE una moneda por su clave (`IMonedasPorClave`). TER depende de CORE y de CAT, solo por contrato (DEC-115, punto 3).

### 14.5 Identificación de la fila y reglas de actualización

La clave se guarda en una columna nueva `ter_tercero.clave_externa`, opcional en el modelo, única por empresa y comparada sin distinguir mayúsculas. Cada fila se resuelve así:

1. La clave existe: actualiza esa ficha. Si el identificador fiscal no genérico de la fila es de otra: `ter.tercero.identificador_fiscal_repetido`.
2. La clave no existe y el identificador fiscal no genérico es de una ficha sin clave: actualiza esa ficha y le asigna la clave (IMP-P9). Si esa ficha tiene otra clave: `ter.importacion.coincidencia_ambigua`.
3. En otro caso, crea. Teléfono exacto o nombre parecido (criterio de §5.1) solo advierten; nunca se une por ellos (IMP-P10). Aplicar con advertencias equivale a `confirmaDistinto`.

- Un negocio que es cliente y proveedor va en una fila con ambos roles. En dos archivos, la segunda carga agrega el rol si comparte clave o identificador fiscal con la misma regla.
- Dos filas que resuelven a la misma ficha, o repiten clave o identificador fiscal no genérico: `ter.importacion.fila_repetida`.
- **Celda vacía:** sin cambio; la importación no borra datos (IMP-P7).
- **Contacto** (IMP-P11): si la fila trae algún dato de contacto, actualiza al principal activo; si no hay, crea uno como principal. Un contacto resultante sin teléfono ni correo: `ter.contacto.sin_medio`. El consentimiento de un contacto nuevo queda en falso y el de uno existente no cambia (IMP-P6).
- **Dirección:** actualiza la única activa del tipo; si no hay, la crea; si hay varias: `ter.importacion.coincidencia_ambigua`.
- **Condiciones:** las celdas con valor se combinan con el bloque vigente y el resultado cumple las reglas de §5.1; los roles se evalúan después de agregar los de la fila. El vendedor asignado no cambia (IMP-P5).
- **Genéricos:** los aporta FIS por `IIdentificadoresGenericos` (DEC-115, punto 8; IT-143). No sirven para resolver ni cuentan como repetidos. La lista la confirma el contador antes de la carga real; TER no la fija.
- **Público en general (BR-TER-005):** ninguna carga lo cambia.

### 14.6 Validación, simulación y aplicación

1. **Del archivo** (rechazo total, sin registrar filas): vacío, tipo no admitido, sin encabezado, columnas desconocidas o faltantes, o por encima de los máximos. Un `.xlsx` o `.xls` se rechaza indicando guardarlo como CSV.
2. **De cada fila:** forma, largos, caracteres de control, enumerados, referencias, coherencia e identificación. Se reportan todos los errores de todas las filas, con las mismas reglas del alta y cambio en pantalla.
3. **Simulación obligatoria siempre** (IMP-P8): aplicar exige la `huella` (SHA-256 del archivo) de una simulación de la misma empresa. La simulación solo registra la carga: no escribe terceros, bitácora ni eventos.
4. Al aplicar se valida otra vez contra los datos del momento. **Todo o nada:** con un error no se escribe ningún tercero, contacto, dirección ni condición, y la carga queda `fallida` y consultable.

### 14.7 Errores y advertencias

`fila` es el renglón de la hoja; el encabezado es el 1. Los mensajes citan fila y columna, sin repetir teléfonos, correos ni identificadores. Se mantienen los errores comunes de §5.1.

Errores del archivo o de la operación (422):

| Código | Cuándo |
|---|---|
| `ter.importacion.archivo_no_valido` | Vacío, formato, encabezado o columnas |
| `ter.importacion.archivo_demasiado_grande` | Más filas o bytes que el máximo |
| `ter.importacion.simulacion_requerida` | Aplicar sin `huella` de una simulación |
| `ter.importacion.simulacion_obsoleta` | El archivo difiere de la `huella` |
| `ter.importacion.con_errores` | Carga real con errores; lleva `importacionId` y los primeros en `detalle: [ { campo: "fila N", mensaje } ]` |

Errores por fila (bloquean la carga):

| Código | Cuándo |
|---|---|
| `core.datos_invalidos` | Obligatorio ausente; largo, fecha, número o enumerado mal formado |
| `ter.importacion.fila_repetida` | §14.5 |
| `ter.importacion.coincidencia_ambigua` | Ficha con otra clave, o varias direcciones activas del tipo |
| `ter.tercero.identificador_fiscal_repetido` | El identificador es de otra ficha |
| `ter.tercero.clasificacion_no_valida`, `ter.tercero.rol_no_valido` | Referencia o rol no admitido |
| `ter.tercero.publico_general_no_editable` | La fila resolvería al público en general |
| `ter.direccion.tipo_no_valido`, `ter.contacto.sin_medio` | Dirección o contacto incoherentes |
| `ter.condicion.rol_no_asignado`, `.porcentaje_fuera_de_rango`, `.tope_fuera_de_rango`, `.vigencia_incoherente`, `.lista_no_existe`, `.moneda_no_valida` | Reglas de condiciones |

Advertencias (no bloquean; se muestran en la simulación y se guardan): `ter.importacion.posible_duplicado` (teléfono exacto o nombre parecido con otra ficha u otra fila), `ter.importacion.ficha_incompleta`, `ter.importacion.tercero_inactivo` (actualiza una ficha que sigue inactiva).

### 14.8 Idempotencia, transacción, eventos y bitácora

- `Idempotency-Key` según SPEC-CORE-002 §5.1: misma clave y cuerpo, la respuesta guardada; otro cuerpo, 422 `core.idempotencia.cuerpo_distinto`. La ruta admite la clave hasta el tope de 5 MB.
- Repetir el mismo archivo con otra clave no duplica. La fila que no cambia nada cuenta en `filasSinCambio`: no sube `version`, no deja bitácora ni evento.
- Un `id` de carga ya usado: 422 `core.datos_invalidos` en `id`.
- Una sola transacción por carga. Cada tercero creado o cambiado deja bitácora con valores anteriores y nuevos (BR-CORE-003) y publica en la misma transacción `ter.tercero.creado` o `ter.tercero.actualizado`, con la forma de las operaciones en pantalla.
- Tabla nueva `ter_importacion`, análoga a `cat_importacion`, con empresa y sucursal de la sesión.

### 14.9 Segundo plano, volumen y datos personales

- Hasta 5,000 filas se aplica en la petición; con más, 202 `procesando`, una carga a la vez y en orden (IMP-P14). La simulación es siempre síncrona.
- `avance` va de 0 a 99 mientras corre y llega a 100 al terminar; se publica en una operación aparte.
- Tras detenerse el servidor, la carga en cola se retoma; una inmediata interrumpida pasa a `fallida` indicando que no se aplicó nada. Tras tres fallos inesperados: `fallida`.
- La búsqueda de nombre parecido se hace por lotes y no trunca candidatos en silencio. Se mide con 50,000 filas sobre una base poblada. No hay límite de tiempo fijado; la cifra real del negocio no va al repositorio.
- El archivo se guarda solo mientras está en cola y se borra al terminar, con cualquier resultado (IMP-P13). Quedan nombre, huella, totales, errores y advertencias. Su contenido no se escribe en los registros del servidor.

### 14.10 Pantalla

Asistente como el de catálogo: descargar plantilla, elegir archivo, simular, revisar totales, errores y advertencias paginados, aplicar (habilitado solo tras simular el mismo archivo sin errores), ver avance y lista de cargas. La entrada solo aparece con el permiso. Operable por teclado (`04-architecture/diseno-interfaz.md`).

### 14.11 Criterios de aceptación

Numeración local; los identificadores oficiales se asignan en requisitos y criterios.

| # | Criterio |
|---|---|
| IMP-1 | Dado un archivo con al menos una fila errónea, cuando se aplica, entonces no se escribe ningún tercero y el reporte señala todas las filas y columnas con error |
| IMP-2 | Dado un archivo correcto ya simulado, cuando se aplica, entonces se crean o actualizan fichas, roles, contacto, dirección y condiciones, con bitácora y eventos |
| IMP-3 | Dado un archivo ya aplicado, cuando se simula y aplica de nuevo, entonces hay cero creados, cero actualizados y ningún evento |
| IMP-4 | Dada una simulación, entonces no cambia ningún tercero; y sin ella no se puede aplicar |
| IMP-5 | Dado un usuario sin los permisos de §14.3, entonces recibe 403 y no se registra ni escribe nada |
| IMP-6 | Dada una carga de más de 5,000 filas, entonces corre en segundo plano, informa avance, termina completa o sin aplicar nada y su archivo se borra |
| IMP-7 | Dadas dos empresas, entonces la misma clave externa convive y ninguna ve ni cambia datos o cargas de la otra |

### 14.12 Casos de prueba

Solo datos sintéticos. Iteración **compleja** (DEC-104), con integración.

| # | Caso | Resultado esperado | Criterio |
|---|---|---|---|
| 1 | Plantilla descargada | Solo encabezados, con BOM, en el orden de §14.4 | IMP-2 |
| 2 | 100 filas, 2 con `clave_externa` repetida | Ninguno creado; filas señaladas | IMP-1 |
| 3 | Simular un archivo correcto | Totales y `huella`; cero cambios en terceros, bitácora y eventos | IMP-4 |
| 4 | Aplicar sin `huella` o con otro archivo | 422 requerida u obsoleta | IMP-4 |
| 5 | Aplicar cliente, proveedor y ambos | Fichas completas, bitácora y eventos; consentimiento en falso | IMP-2 |
| 6 | Repetir el archivo con otra clave de idempotencia | Todas sin cambio; ningún evento | IMP-3 |
| 7 | Misma `Idempotency-Key` con igual y con otro cuerpo; archivo entre 1 y 5 MB | Respuesta guardada; 422; se acepta | IMP-3 |
| 8 | Identificador fiscal de una ficha sin clave; de una con otra clave; genérico en dos filas con FIS | Actualiza y asigna; ambigua; no es repetido | IMP-1, IMP-2 |
| 9 | Teléfono o nombre parecido a una ficha | Se crea y queda la advertencia | IMP-2 |
| 10 | Proveedores sobre clientes ya cargados, con celdas vacías | Agrega rol; no borra ni quita | IMP-2 |
| 11 | Condiciones sin el rol, fuera de rango, vigencia invertida, lista inactiva, moneda inexistente | Error por fila con su código; nada escrito | IMP-1 |
| 12 | Fila con el nombre del público en general | La ficha genérica no cambia | IMP-2 |
| 13 | Sin `ter.tercero.importar`; con condiciones y sin `ter.tercero.condiciones` | 403; nada escrito | IMP-5 |
| 14 | Dos empresas con la misma clave; consultar carga ajena | Conviven; 404 | IMP-7 |
| 15 | Alta en pantalla del mismo identificador fiscal a media aplicación (se confirma después de que la carga planificó), inmediata y en cola | La carga falla completa en esa fila, sin duplicar. Un alta confirmada antes de aplicar, con ese identificador y sin clave, no la hace fallar: se resuelve por la regla 2 de §14.5 | IMP-1, IMP-6 |
| 16 | 5,001 filas | 202, avance, aplicada completa; contenido borrado | IMP-6 |
| 17 | Detener el servidor a media carga | Nada a medias; se retoma o queda `fallida` | IMP-6 |
| 18 | 50,001 filas, `.xlsx`, columna desconocida; Windows-1252 y punto y coma | Tres rechazos; lecturas correctas con acentos | IMP-1, IMP-2 |
| 19 | Medición con 50,000 filas sobre base poblada | Termina completa; tiempo y memoria registrados | IMP-6 |

**Mutaciones que deben morir** (DEC-110): quitar el permiso por columnas; quitar el filtro de empresa al resolver la clave; aplicar las filas correctas cuando otra tiene error; omitir la huella; tratar la celda vacía como borrado.

### 14.13 Al aprobarse

Actualizar §3, §4, §5, §7 y §10 de esta especificación; diccionario de datos, modelo físico y catálogo de tablas (`clave_externa`, `ter_importacion`); migración de TER; `catalogo-api.md`; `permisos.md`; requisitos, historias, criterios, casos de prueba y trazabilidad.

Estado (IT-229, 2026-12-04): aplicados §3, §4, §5, §7 y §10, la migración (IT-200), `catalogo-api.md`, `permisos.md`, casos de prueba y trazabilidad de pruebas. Pendientes: diccionario de datos, modelo físico, catálogo de tablas, requisitos, historias y criterios.

## 15. Estado de implementación (2026-12-05)

Esta sección no cambia alcance, contratos, reglas ni estados de aprobación. Describe lo que se verificó leyendo `origin/main` (`7327850a`): código, migraciones, nombres de pruebas, la matriz de trazabilidad y las auditorías de `docs/hallazgos/2026-12-05-*.md`. No se compiló, no se corrieron pruebas ni se consultó la CI. Los defectos de las auditorías se hallaron por lectura, sin reproducirlos.

**Construido**
- Rutas de `/api/v1/ter` (`src/backend/Modulos/Terceros/Terceros.Api/`): terceros, roles, inactivar, reactivar, bloquear, duplicados, condiciones, historial, contactos, direcciones y clasificaciones (`RutasDeTerceros.cs`); unidades, propietarios, cambio de propietario y tipos de unidad (`RutasDeUnidades.cs`); importación de §14 (`RutasDeImportaciones.cs`, `ProcesadorDeImportacionesDeTerceros.cs`).
- Tablas en `database/migrations/ter/0001` y `0002` (`clave_externa`, `ter_importacion`).
- Contratos `ITerceros`, `IUnidades` e `ISeccionHistorialTercero` (`Terceros.Contratos/Contratos.cs`). La sección del historial la implementan además clases de Ventas, Caja, Finanzas y CRM.
- Eventos: `ter.tercero.creado`, `.actualizado`, `ter.unidad.creada`, `.actualizada` y `.propietario_cambiado`.
- Pantallas en `src/frontend/aplicacion/src/app/terceros/` (incluye `importacion-terceros.ts`), rutas en `ter-cat/rutas.ts`, bandera `terCat` encendida en `app/entorno.ts`.

**Diferencias entre §5.1 y el código** (búsqueda de texto)
- `ter.contacto.principal_repetido` no existe: por DEC-116 punto 16 (§13), marcar un principal quita la marca al anterior (`TercerosPruebas.cs`, `DEC_116_16_…`). Las líneas de §5.1 y §12 que lo piden quedaron atrás.
- `ter.unidad.transicion_invalida` no existe: por DEC-116 punto 13, una unidad en baja se puede reactivar (`Terceros.Aplicacion/Unidades.cs`, acción `reactivar`).

**Pruebas (según la matriz, «Verificación de CAT, TER y VEN»)**
- `CP-TER-01`, `CP-TER-50`, `CP-TER-51` y `CP-TER-53`: cubiertos. `CP-TER-02`: parcial (faltan las órdenes de servicio, E2). `CP-TER-52`: parcial en esa tabla; el módulo apagado tiene además `Terceros/HistorialConModuloApagadoPruebas.cs`.
- Importación: `ImportacionDeTercerosPruebas.cs` y `ImportacionDeTercerosFallasPruebas.cs`; el volumen, en §10.
- `2026-12-05-e1-sin-prueba.md`, P6: el ejemplo literal de `AC-TER-01` (alta de cliente sobre un proveedor) está desde IT-366, con el rol «Vendedor» de origen (DEC-219 H-28 A): `CriteriosLiteralesE1TercerosPruebas.cs` y `RolClienteDeTerceroPruebas.cs`.

**Defectos abiertos al redactar**
- `2026-12-05-pantallas-2.md`, F1 (baja): un error de carga o de versión en la pestaña de condiciones no tiene salida (`terceros/ficha-condiciones.ts`). No se encontró ficha `IT-3xx` que nombre el archivo.
- `2026-12-05-aislamiento.md` no demostró defecto en TER.

**Pendiente o no verificado**
- §14.13: el diccionario de datos y los demás documentos de datos de `05-data-model/` no mencionan `ter_importacion` (búsqueda de texto).
- Importación con archivos reales del cliente de validación: no verificada.

**Enmienda DEC-305 (2026-12-23, Ortega):** (1) Un RFC duplicado se acepta con marca de revisión; no bloquea las operaciones comerciales normales ni fusiona solo; el administrador central recibe una notificación y decide. (2) Al fusionar dos clientes se conserva el límite de crédito del tercero vigente (no se suman ni se toma el mayor); un incremento exige autorización explícita de un usuario facultado y queda en la auditoría; los adeudos, abonos y movimientos históricos de ambos terceros se conservan. Criterios de aceptación antes de implementar IT-668 (alcance de fusión).

**Enmienda DEC-307 (2026-12-23, Ortega):** la fusión de terceros la hace solo una persona con permiso en el central, no se deshace (se corrige con otra fusión registrada) y la sucursal no fusiona en V1. Las unidades pasan al vigente solo si se confirma en la fusión; los proveedores quedan fuera de V1. Misma versión con distinto contenido va a `syn_revision`. Diseño: `docs/propuestas/diseno-restauracion-y-fusion-de-terceros-2026-12-23.md`.


**Enmienda DEC-310 (2026-12-23, Ortega):** la fusión de terceros no modifica datos fiscales ni documentos fiscales (CFDI) de ninguno de los dos terceros; esos datos se conservan tal cual hasta que exista una especificación fiscal aprobada con validación del contador.
