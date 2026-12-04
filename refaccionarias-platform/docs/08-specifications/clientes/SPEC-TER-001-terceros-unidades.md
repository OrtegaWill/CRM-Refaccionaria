# SPEC-TER-001 — Terceros y unidades del cliente

| | |
|---|---|
| Módulo | TER |
| Entrega | E1 (incluye el cambio de propietario, adelantado: DEC-194, SC-017) |
| Estado | **Aprobada** el 2026-12-01 por el dueño del producto (DEC-111) |
| Depende de | SPEC-CORE-001, SPEC-CORE-002 |
| Decisiones | ADR-008; DEC-052, DEC-054 |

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
| Criterios de aceptación | AC-TER-01, 02; CP-TER-50 a 53 |

## 4. Entidades y modelo de datos

`ter_tercero`, `ter_tercero_rol`, `ter_contacto`, `ter_direccion`, `ter_clasificacion`, `ter_condicion_cliente`, `ter_condicion_proveedor`, `ter_tipo_unidad`, `ter_unidad`, `ter_unidad_propietario`. Diccionario de datos §2 y §3. Responsabilidad de cada tabla en `05-data-model/catalogo-tablas.md`; convenciones en `05-data-model/modelo-fisico.md`.

## 5. Contratos de API

Convenciones en `04-architecture/catalogo-api.md` §1.

| Operación | Ruta | Permiso |
|---|---|---|
| Terceros | `GET /ter/terceros?q=&rol=`, `POST`, `PUT`; `POST /{id}/roles`, `/inactivar`, `/bloquear` | `ter.tercero.crear`, `ter.tercero.editar` |
| Duplicados | `POST /ter/terceros/buscar-duplicados` | `ter.tercero.crear` |
| Contactos y direcciones | `GET`, `POST`, `PUT`, `DELETE` lógico | `ter.tercero.editar` |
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
- **`POST /ter/terceros/{id}/roles`** (`ter.tercero.editar`): `{ rol, version }`; responde 200 con el tercero. Errores: 422 `ter.tercero.rol_repetido`, 422 `ter.tercero.rol_no_valido`. Quitar un rol no está previsto (duda 6).
- **`POST /ter/terceros/{id}/inactivar`** (`ter.tercero.editar`, duda 7): `{ motivo, version }`; responde 200. 422 `ter.tercero.publico_general_protegido` para el público en general. Reactivar no está previsto (duda 6). Un tercero inactivo no admite operaciones nuevas en los módulos que lo consultan por `ITerceros`.
- **`POST /ter/terceros/{id}/bloquear`** (`ter.tercero.editar`, duda 7): `{ bloqueadoVentas, bloqueadoCompras, motivo, version }`; los valores son los finales, de modo que `false` desbloquea. Responde 200. 422 `ter.tercero.publico_general_no_bloqueable` (§8) y 422 `ter.tercero.motivo_requerido`. VEN consulta el bloqueo por contrato y rechaza la venta con su propio código; TER no conoce las ventas.
- **Público en general (BR-TER-005):** lo crea la migración, uno por empresa. No se crea, no se bloquea, no se inactiva y no admite roles distintos de `cliente`.

**Duplicados (§6.1)**
- **`POST /ter/terceros/buscar-duplicados`** (`ter.tercero.crear`), cuerpo `{ nombre?, identificadorFiscal?, telefono?, excluirId? }`, con al menos un campo. Responde 200 `{ coincidencias: [ { tercero: { id, nombre, identificadorFiscal, roles, estado }, criterios: ["identificadorFiscal"|"telefono"|"nombre"] } ] }`.
- **Criterios:** identificador fiscal exacto (ignorando los genéricos) y teléfono exacto. El criterio de nombre parecido es el de la pregunta abierta 3 de §12 (sin acentos ni mayúsculas, con tolerancia de una diferencia) mientras el dueño del producto no lo cambie.
- **Fusión:** no existe en E1 (V1).

**Contactos y direcciones** (`ter.tercero.editar`; el tercero va en la ruta y debe ser de la empresa)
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
- **Proveedor:** `condicionesPago` es texto libre y `monedaId` apunta a `core_moneda`; los plazos reales son valor del negocio pendiente.

**Vista única (FR-TER-009, §6.3)**
- **`GET /ter/terceros/{id}/historial?modulo&desde&hasta&pagina&tamano`** (`ter.tercero.crear` más el permiso de cada sección). Responde 200 `{ tercero: { id, nombre }, secciones: [ { modulo, titulo, total, pagina, tamano, elementos: [ { tipo, id, folio, fecha, resumen, importe, estado } ] } ] }`, de lo más reciente a lo más antiguo dentro de cada sección.
- **Composición:** TER pide cada sección a los módulos habilitados por `ISeccionHistorialTercero`. Un módulo deshabilitado o ausente no aporta sección. Una sección cuyo permiso no tiene el usuario se omite, sin 403 ni pista de que existe. La forma de `elementos` es la común; cada módulo la llena y TER no la interpreta.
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

**Permisos de TER** (los declara el módulo, como en IT-018): `ter.tercero.crear`, `ter.tercero.editar`, `ter.tercero.condiciones`, `ter.unidad.administrar`. Todos con alcance de empresa.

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
16. **Dependencia TER a CAT:** las condiciones validan la lista de precios, pero el encabezado «Depende de» no declara a CAT y la regla dura 3 no menciona esa dependencia; hace falta un contrato en proceso de CAT (por ejemplo, `IListasPrecio.Existe`) o confirmar la dependencia.
17. **Forma común de `elementos` del historial:** falta fijar `ISeccionHistorialTercero` con los equipos de VEN, FIN, FIS, CRM y TAL.

## 6. Flujos

1. Alta: antes de guardar se buscan coincidencias por identificador fiscal exacto, teléfono exacto y nombre parecido; si hay, se muestran y el usuario elige usar la ficha existente (agregándole el rol) o confirmar que es otra.
2. Alta rápida de mostrador: nombre y teléfono bastan; la ficha queda marcada como incompleta.
3. Vista única: TER compone la respuesta pidiendo a cada módulo habilitado su sección por un contrato común (`ISeccionHistorialTercero`); un módulo ausente no aporta sección.
4. Cambio de propietario: se cierra la vigencia del propietario actual y se abre la del nuevo; las órdenes anteriores conservan su cliente original.

## 7. Validaciones

- Identificador fiscal único por empresa, salvo los genéricos.
- Un tercero con operaciones no se elimina.
- Un solo contacto principal.
- Vigencia del descuento coherente; porcentaje y tope dentro de rango.
- Identificador de unidad único por empresa y tipo.
- Un solo propietario vigente por unidad.

## 8. Excepciones y recuperación

- Dos altas simultáneas del mismo identificador fiscal: la segunda recibe conflicto y la ficha existente.
- Tercero bloqueado para ventas: las ventas a crédito y de contado a su nombre se rechazan con el motivo; el público en general no puede bloquearse.
- Unidad registrada a nombre de otro cliente: se ofrece el cambio de propietario.

## 9. Seguridad

Condiciones comerciales solo con `ter.tercero.condiciones`. Datos personales marcados en el diccionario. El consentimiento de comunicaciones se guarda por contacto.

## 10. Pruebas

Integración: tercero con dos roles; duplicado por identificador fiscal; alta rápida; vista única con y sin módulos; cambio de propietario. Aceptación: AC-TER-01, 02.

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
