# SPEC-CORE-002 — Autorizaciones, bitácora, parámetros, folios, módulos y servicios transversales

| | |
|---|---|
| **Aprobación DEC-207 (2026-12-04)** | **Aprobada** la enmienda de D-20 (opción 1) y de D-12. Prevalece sobre las notas «pendiente de aprobación» de esas secciones |
| Módulo | CORE |
| Entrega | E1 (avisos en V1) |
| Estado | **Aprobada** el 2026-11-30 por el dueño del producto (DEC-060) |
| Depende de | SPEC-CORE-001 |
| Decisiones | ADR-005, ADR-011 |

## 1. Objetivo

Dar a todos los módulos los mecanismos comunes de control: excepciones autorizadas por otra persona, registro de todo lo sensible, configuración por niveles, folios sin duplicados e idempotencia.

## 2. Alcance

Incluye: Autorización de excepciones; bitácora; parámetros jerárquicos; catálogos generales; series de folios; habilitación de módulos con dependencias; archivos; avisos; tareas programadas; idempotencia; publicación de eventos; respaldo y su estado.

No incluye: Configuración publicada por versiones y licencias (V1); avisos por correo (V1).

## 3. Requisitos, reglas e historias

| Tipo | Identificadores |
|---|---|
| Requisitos | FR-CORE-009 a 017, 021 a 023 |
| Reglas | BR-CORE-003 a 009, 011 a 013 |
| Historias | US-CORE-005 a 013 |
| Casos de uso | UC-CORE-04 a 09 |
| Criterios de aceptación | AC-CORE-03 a 08; AC-INV-05; CP-CORE-54 a 59 |

## 4. Entidades y modelo de datos

`core_autorizacion`, `core_bitacora`, `core_parametro_definicion`, `core_parametro_valor`, `core_moneda`, `core_forma_pago`, `core_motivo`, `core_division_territorial`, `core_serie_folio`, `core_modulo`, `core_modulo_habilitado`, `core_archivo`, `core_archivo_vinculo`, `core_aviso`, `core_tarea_ejecucion`, `core_idempotencia`. `core_autorizacion.excluidos` (JSON, nulo) guarda a quién excluyó de aprobar el módulo que pidió la solicitud (core/0015); no se entrega por la API ni en eventos. Diccionario de datos §11 y §12. Responsabilidad de cada tabla en `05-data-model/catalogo-tablas.md`; convenciones en `05-data-model/modelo-fisico.md`.

## 5. Contratos de API

Convenciones en `04-architecture/catalogo-api.md` §1.

| Operación | Ruta | Permiso |
|---|---|---|
| Autorizaciones | `GET /core/autorizaciones?estado=pendiente`; `POST /{id}/aprobar`, `/rechazar` | El permiso de autorizar de la acción |
| Bitácora | `GET /core/bitacora` | `core.bitacora.consultar` |
| Parámetros y catálogos | `GET`, `PUT /core/parametros`; `GET`, `POST`, `PUT /core/catalogos/{nombre}` | `core.parametro.editar` |
| Series | `GET`, `POST`, `PUT /core/series` | `core.folio.administrar` |
| Módulos | `GET /core/modulos`; `POST /{codigo}/habilitar`, `/deshabilitar` | `core.modulo.habilitar` |
| Archivos | `POST /core/archivos`; `GET /core/archivos/{id}` | El de la entidad vinculada |
| Avisos | `GET /core/avisos`; `POST /{id}/leer` | Sesión |
| Salud y respaldo | `GET /core/salud`; `GET /core/respaldos/estado` | Sin sesión; administrador |

### 5.1 Contrato detallado (coordinador, 2026-12-01, DEC-076 A; contrato primero)

Lo fija el coordinador para que la interfaz y el servidor se construyan en paralelo. No cambia el alcance ni las reglas de §6 a §9. Lo que el servidor descubra que no cuadra se reporta como precisión y no se inventa.

**Convenciones comunes**
- **Listas:** `{ datos, pagina, tamano, total }`, con tamaño máximo 200, como en CORE.
- **`PUT`:** exige `version`. Una versión vieja responde 409 `core.version_obsoleta`.
- **Idempotencia (§6.3, regla dura 11):** toda escritura que crea o cambia un documento acepta el encabezado `Idempotency-Key`, un texto de 1 a 64 caracteres.
  - Misma clave y mismo cuerpo: se devuelve la respuesta guardada, con el mismo código y cuerpo.
  - Misma clave con otro cuerpo: 422 `core.idempotencia.cuerpo_distinto`.
  - La clave vale por usuario y ruta, durante 24 horas (valor de prueba).
  - **Sonda de la clave (DEC-214, IT-251 e IT-267):** repetir la misma ruta, con la misma clave y la misma persona, **sin cuerpo**, cierra la clave. 400 `core.peticion_mal_formada`: no estaba registrada y el envío original ya no puede confirmarse. 422 `core.idempotencia.cuerpo_distinto`: la clave ya tenía respuesta y se consulta otra vez. Cualquier otra respuesta es «desconocido», incluido un 500 si vence la espera mientras el original sigue retenido (no guarda nada bajo la clave). Sin el permiso de la ruta queda un 403 guardado. La clave dura 24 horas: pasado ese plazo no se sondea y manda la consulta. No se sondea mientras se espera una autorización (428). Otra ruta u otra persona darían un «no» falso.
- **Fechas:** ISO 8601 con zona. Los enumerados viajan en camelCase.
- **Aislamiento:** un recurso de otra empresa responde 404 `core.no_existe`.

**Autorizaciones (§6.1; 428 en `catalogo-api.md` §1)**
- **La operación que se sale de la política responde 428 `requiere-autorizacion`:** `{ tipo, solicitudId, accion, motivoRequerido, valorSolicitado, limiteUsuario }`. La solicitud queda `pendiente` con su vencimiento.
- **`GET /core/autorizaciones?estado=pendiente|aprobada|rechazada|vencida|usada&pagina&tamano`** lista solo las que el usuario puede resolver, porque tiene el permiso de la `accion` con un límite suficiente. Cada elemento lleva:
  - `{ id, accion, documentoTipo, documentoId, valorSolicitado, motivo, solicitante: { id, nombre }, estado, solicitadaEn, venceEn }`;
  - y, si ya se resolvió: `resueltaEn`, `autorizador: { id, nombre }` y `autoautorizada`.
- **`GET /core/autorizaciones/{id}`** devuelve el mismo objeto.
- **`POST /core/autorizaciones/{id}/aprobar` y `/rechazar`**, con el cuerpo `{ motivo?, credenciales?: { nombreAcceso, contrasena } }`:
  - **Sin `credenciales`,** autoriza el usuario de la sesión.
  - **Con `credenciales`,** autoriza esa persona **en la misma terminal**, sin cerrar la sesión del solicitante. Las credenciales se verifican como en el inicio de sesión, pero no abren sesión; un fallo cuenta para el bloqueo de la cuenta (DEC-085) y responde el 401 uniforme `core.sesion.credenciales_o_acceso_no_validos`.
  - **Responde 200** con la autorización resuelta.
  - **Errores:**
    - 403 `core.permiso.denegado`, si el autorizador no tiene el permiso;
    - 422 `core.autorizacion.limite_insuficiente`;
    - 422 `core.autorizacion.autoautorizacion_no_permitida`, si es el solicitante o una persona que el módulo excluyó al pedir, y el parámetro no lo permite; o si el módulo la excluyó sin admitir el parámetro (BR-CORE-011);
    - 409 `core.autorizacion.transicion_invalida`, si ya está resuelta, vencida o usada.
- **La operación original se reenvía con `autorizacionId`** en su cuerpo y con la misma `Idempotency-Key`. Si la autorización no sirve:
  - 422 `core.autorizacion.no_valida`, cuando está vencida, ya se usó, es de otro documento o de otra acción;
  - 428 nuevo, si venció y se puede volver a pedir.

**Bitácora**
- **`GET /core/bitacora?desde&hasta&usuarioId&entidad&entidadId&accion&pagina&tamano`:** el rango de fechas es obligatorio y de 31 días como máximo. Se ordena de lo más reciente a lo más antiguo.
- **Cada elemento:** `{ id, creadoEn, usuario: { id, nombre }, dispositivoId, entidad, entidadId, accion, valoresAnteriores, valoresNuevos, autorizacionId, correlacion }`. Los valores son objetos JSON solo con los campos que cambiaron, sin secretos.
- **Alcance entre sucursales (DEC-220; BR-CORE-001):** solo se devuelven y se cuentan en `total` los registros de las sucursales de la empresa de la sesión (también las dadas de baja) en las que el usuario tiene `core.bitacora.consultar`. Los registros sin sucursal siguen visibles para quien tenga el permiso en alguna sucursal. Con la regla vigente («Permisos nuevos de CORE»: alcance de empresa, DEC-099), quien tiene el permiso lo tiene en todas las sucursales de la empresa; DEC-220 no cambia esa regla.
- **Costos (DEC-195, DEC-220):** sin `cat.costo.consultar` **en la sucursal de cada registro**, los costos se entregan como `"[oculto]"` (§9, precisión IT-158). En un registro sin sucursal se evalúa con la sucursal de la sesión, como hasta ahora.
- **Solo lectura:** no hay ninguna ruta de cambio ni de borrado. Un `POST`, `PUT` o `DELETE` responde 405.

**Parámetros (CP-CORE-54)**
- **`GET /core/parametros?modulo&pagina&tamano`** devuelve definiciones con su valor efectivo para la sucursal de la sesión:
  - `{ codigo, modulo, descripcion, tipo: "entero"|"decimal"|"logico"|"texto"|"lista", opciones?, minimo?, maximo?, nivelesPermitidos: ["organizacion"|"empresa"|"sucursal"], valorPorOmision, valorEfectivo, nivelEfectivo, valores: [ { nivel, nivelId, valor, version } ] }`.
- **`PUT /core/parametros/{codigo}`,** con el cuerpo `{ nivel, valor, version? }`:
  - el nivel se aplica sobre la organización, la empresa o la sucursal **de la sesión**, nunca sobre un identificador que envíe el cliente;
  - `valor: null` quita la excepción de ese nivel;
  - cambiar o quitar el valor de nivel `organizacion` exige `core.parametro.editar` con alcance de organización; sin él, 403 `core.permiso.denegado` (DEC-204, DEC-207; ver la enmienda del final);
  - responde 200 con la definición actualizada.
- **Errores de parámetros:**
  - 422 `core.parametro.fuera_de_rango`;
  - 422 `core.parametro.nivel_no_permitido`;
  - 422 `core.parametro.tipo_invalido`;
  - 404 `core.no_existe`.

**Catálogos generales**
- **`nombre`** puede ser `monedas`, `formas-pago`, `motivos` o `divisiones-territoriales`. Otro nombre responde 404.
- **`GET /core/catalogos/{nombre}?activo&pagina&tamano`;** cada elemento lleva `{ id, clave, descripcion, activo, version }`, más campos propios del catálogo:
  - `motivos`: `tipo`;
  - `divisiones-territoriales`: `nivel` y `padreId`.
- **`POST /core/catalogos/{nombre}`:** responde 201.
- **`PUT /core/catalogos/{nombre}/{id}`:** con `version`; se desactiva con `activo: false` y nunca se borra.
- **Errores de catálogos:**
  - 422 `core.catalogo.clave_repetida`;
  - 422 `core.catalogo.en_uso`, al desactivar algo que se usa y la regla lo impide.

**Series de folios (§6.2)**
- **`GET /core/series?tipoDocumento&pagina&tamano`;** cada elemento lleva `{ id, sucursalId, tipoDocumento, prefijo, siguiente, longitud, activa, version }`.
- **`POST /core/series`:** `{ tipoDocumento, prefijo, siguiente, longitud }`, para la sucursal de la sesión. Responde 201.
- **`PUT /core/series/{id}`:** `{ prefijo?, longitud?, activa?, version }`. El campo `siguiente` **no se edita para atrás**.
- **Errores de series:**
  - 422 `core.serie.repetida`: ya hay una serie para esa sucursal y ese tipo de documento;
  - 422 `core.serie.retroceso_no_permitido`;
  - 409 `core.version_obsoleta`.
- **Folios:** los asigna el contrato en proceso `IFolios`, dentro de la transacción del documento. No hay ruta HTTP para pedir un folio.

**Módulos (§6.4)**
- **`GET /core/modulos`:** `[ { codigo, nombre, requiere: [codigo], habilitado, obligatorio } ]`. CORE y SYN son obligatorios.
- **`POST /core/modulos/{codigo}/habilitar` y `/deshabilitar`:** responden 200 con el módulo.
- **Errores de módulos:**
  - 422 `core.modulo.dependencia_faltante`, con `detalle` que lista los códigos;
  - 422 `core.modulo.requerido_por`, con `detalle`;
  - 422 `core.modulo.procesos_abiertos`;
  - 422 `core.modulo.obligatorio`.
- El canal responde 403 `core.modulo.deshabilitado` a las rutas de escritura de un módulo deshabilitado; sus rutas de lectura histórica permanecen (`04-architecture/arquitectura-modular.md` §6; D-12, DEC-204). Construido por la marca de lectura histórica (DEC-212); ver la enmienda D-12.

**Archivos**
- **`POST /core/archivos`,** en multiparte: `archivo`, `entidad`, `entidadId`. Responde 201 `{ id, nombre, tipo, tamano, creadoEn }`.
  - Tipos permitidos (valores de prueba): `image/jpeg`, `image/png` y `application/pdf`. Tamaño máximo: 10 MB.
- **Errores de carga:**
  - 422 `core.archivo.tipo_no_permitido`;
  - 422 `core.archivo.demasiado_grande`;
  - 422 `core.archivo.disco_lleno`, con el disco al 95 % o más (§8).
- **`GET /core/archivos/{id}`** devuelve el contenido con su `Content-Type`. `GET /core/archivos?entidad&entidadId` lista los metadatos.
- Un archivo pertenece a la entidad a la que se vincula (DEC-212, N-11). Si la entidad es de empresa, el archivo se ve y se descarga desde cualquier sucursal de la empresa; si es de sucursal, solo desde la suya. El alcance lo declara el módulo dueño de la entidad. Se conserva la sucursal que lo subió. El permiso sigue siendo el de la entidad vinculada y nunca se ve un archivo de otra empresa (BR-CORE-001). Construido en IT-287: `IEntidadConArchivos.Alcance`; `cat_concepto` y `ter_tercero` son de empresa (catálogo de tablas). Que el archivo llegue a las otras sucursales es de la sincronización (SPEC-SYN-002, V1).
- **Permiso:** el de la entidad vinculada. No hay sobrescritura (CP-CORE-55).

**Avisos (V1; DEC-209, D17)**
- **`GET /core/avisos?leido&pagina&tamano`;** cada elemento lleva `{ id, tipo, titulo, mensaje, creadoEn, leido }`.
- **`POST /core/avisos/{id}/leer`:** responde 204.

**Respaldo**
- **`GET /core/respaldos/estado`:** `{ ultimoRespaldoEn, resultado: "correcto"|"fallido"|"sin-respaldo", semaforo: "verde"|"rojo", discoUsoPorcentaje, certificado }`. El semáforo está en rojo si el respaldo falló o tiene más de 26 horas (§8, SC-012). `certificado` (DEC-212, N-04; DEC-214) es `null` si el servidor no usa certificado propio; si lo usa, `{ venceEn, diasRestantes, semaforo: "verde"|"amarillo"|"rojo" }`: rojo si ya venció, amarillo si faltan 30 días o menos, verde en otro caso. `diasRestantes` se redondea hacia arriba mientras el certificado vale y hacia abajo una vez vencido (negativo). Lo calcula el servidor; la interfaz no lo recalcula. No cambia el semáforo del respaldo.
- **Permiso:** `core.respaldo.consultar`, con alcance de empresa.

**Permisos nuevos de CORE** (se declaran por módulo, como en IT-018):
- `core.bitacora.consultar`;
- `core.parametro.editar`;
- `core.folio.administrar`;
- `core.modulo.habilitar`;
- `core.respaldo.consultar`.

Todos exigen alcance de empresa (DEC-099, 8) y entran en el rol semilla «Administrador de empresa». Los permisos de autorizar los declara cada módulo junto con su acción, por ejemplo `ven.descuento.autorizar`.

**Precisiones después de IT-020** (coordinador, 2026-12-01, DEC-076 A):

1. **Idempotencia y 428.**
   - Un 428 **no se guarda** bajo la `Idempotency-Key`.
   - El reenvío con `autorizacionId` y la misma clave se evalúa como una petición nueva.
   - Lo que se guarda bajo la clave es la primera respuesta definitiva: un 2xx, o un 4xx que no sea 428.
2. **Motivo.**
   - Cuando `motivoRequerido` es verdadero, el motivo se captura en el diálogo de la terminal y viaja en `aprobar` o `rechazar` como `motivo`.
   - El servidor lo guarda como motivo de la solicitud si estaba vacío. Si no, lo guarda como nota de quien resuelve.
3. **«Esperar a otra persona».**
   - No hay reanudación automática: la operación original termina con el 428.
   - Cuando la autorización está aprobada, la persona repite la operación con los mismos datos. El servidor usa esa autorización si coinciden la persona, la acción, el documento, el valor y la unidad, aunque no venga `autorizacionId` (DEC-125).
   - Si la solicitud sigue pendiente, el 428 devuelve el mismo `solicitudId`.
4. **Unidad del valor.**
   - El 428 y cada autorización llevan `unidad`, que puede ser `porcentaje`, `importe` o `cantidad`.
   - El diálogo la muestra junto a `valorSolicitado` y `limiteUsuario`.
5. **Cuerpos de los catálogos.**
   - El alta y la edición llevan `{ clave, descripcion, activo, version }`.
   - `motivos` agrega `tipo`.
   - `divisiones-territoriales` agrega `nivel` y `padreId`.
   - `tipo` y `nivel` son texto libre hasta que se enumeren con los datos del negocio.
6. **Edición de series.**
   - `PUT /core/series/{id}` acepta también `siguiente`, pero solo si es mayor que el actual. Si no, responde 422 `core.serie.retroceso_no_permitido`.
7. **`detalle` de los errores de módulos.**
   - `dependencia_faltante` y `requerido_por` llevan `detalle: [ { campo: <codigoModulo>, mensaje } ]`.
   - `procesos_abiertos` lleva `detalle: [ { campo: <codigoModulo>, mensaje: <descripción del proceso abierto> } ]`.
8. **Rango de la bitácora.**
   - `desde` y `hasta` son fechas con hora.
   - El rango incluye los dos extremos y no puede pasar de 31 días.
   - Los filtros por `usuarioId` y por `entidadId` son opcionales.
9. **`nivelEfectivo` de un parámetro:** vale `organizacion`, `empresa`, `sucursal` u `omision`.
10. **Respaldo:** el `semaforo` lo calcula el servidor, y la interfaz no lo recalcula.



## 6. Flujos

1. Autorización: diagrama de `04-architecture/arquitectura-core.md` §4. La aprobación puede hacerse en la misma terminal (el autorizador captura sus credenciales sin cerrar la sesión del solicitante) o desde la sesión del autorizador.
2. Folio: se obtiene bloqueando la fila de la serie dentro de la transacción del documento.
3. Idempotencia: al inicio de una escritura se busca la clave; si existe con el mismo resumen del cuerpo, se devuelve la respuesta guardada; si el cuerpo difiere, 422.
4. Habilitar módulo: se valida el grafo de dependencias. Deshabilitar: se valida que ningún módulo habilitado lo requiera y que no tenga procesos abiertos; cada módulo expone la consulta de sus procesos abiertos.

   **Nota (DEC-212, N-08, IT-247):** en INV son procesos abiertos los traspasos sin cerrar (uno `recibido` sin cerrar cuenta), los conteos sin autorizar ni cancelar, las reservas activas, los ajustes `solicitado` (incluido el de un traspaso cerrado con diferencia) y las existencias negativas pendientes de regularizar.

## 7. Validaciones

- El autorizador tiene el permiso y el límite suficiente, y no es el solicitante ni una persona que el módulo excluyó al pedir (salvo parámetro, cuando la exclusión lo admite; una exclusión sin parámetro no la salva nada). La lista de pendientes no muestra la solicitud al excluido que no podría aprobarla.
- Una autorización sirve una vez, para un documento, y vence.
- Valor de parámetro dentro de su rango y en un nivel que admite excepción.
- Archivo de tipo y tamaño permitidos.
- Serie única por sucursal y tipo de documento.

## 8. Excepciones y recuperación

- Autorización vencida: la operación original vuelve a pedirla.
- Tarea programada fallida: registro, reintento según su política y aviso al administrador. En E1 (IT-147, CP-CORE-56) el aviso se ve junto al indicador del respaldo, con el permiso `core.respaldo.consultar`: nombre, fecha y tipo de error de la última falla de cada tarea cuya ejecución más reciente falló; una ejecución correcta posterior lo quita y el registro se conserva. Sin reintentos nuevos (el siguiente turno de la tarea) ni bandeja de avisos (V1).
- Respaldo fallido o con más de 26 horas: aviso y estado en rojo (SC-012: las 2 horas de margen evitan una alerta falsa cuando el respaldo diario tarda más que el anterior).
- Disco sobre 85 %: aviso; al 95 % se rechaza la carga de archivos nuevos, no la operación.

## 9. Seguridad

La bitácora no tiene operaciones de cambio ni borrado. Los valores registrados excluyen contraseñas y secretos. La autoautorización, cuando el parámetro la permite, queda marcada y aparece en un reporte.

**Precisión IT-158 (DEC-195, pregunta 32).** `GET /core/bitacora` no entrega costos a quien no tiene `cat.costo.consultar` en la sucursal del registro (DEC-220; antes se evaluaba con la sucursal de la sesión). Cada módulo declara por contrato sus campos reservados y el permiso que los abre (CAT: `costoReferencia`); sin ese permiso el servidor entrega `"[oculto]"` en su lugar, en valores anteriores y nuevos y en cualquier nivel, aunque el valor fuera nulo. El registro y los demás campos se conservan, y la pantalla lo muestra como «Oculto (requiere permiso)». El nombre del campo se compara sin distinguir mayúsculas. CAT declara `costoReferencia` y, desde IT-248 (DEC-212, N-09), el margen mínimo (`margenMinimo`, y `porcentaje` en los registros anteriores, solo para la entidad `cat_margen_minimo`). Una declaración puede acotarse a una entidad. La protección es por nombre de campo: todo costo nuevo que se anote en la bitácora debe declararlo su módulo.

**CP-CORE-59.** Dado un concepto con costo dado de alta y con el costo cambiado: quien consulta la bitácora sin `cat.costo.consultar` recibe `"[oculto]"` y ninguno de los dos importes; con el permiso recibe ambos.

## 10. Pruebas

Integración: autorización por tercero, rechazo, autoautorización impedida, límite insuficiente; folios en concurrencia (50 documentos desde 5 conexiones); idempotencia con cuerpo igual y distinto; habilitación con y sin dependencias; deshabilitación con procesos abiertos; resolución de parámetros por nivel. Operación: respaldo y restauración completa con verificación de saldos.

## 11. Plan técnico

| Elemento | Detalle |
|---|---|
| Entidades | `Autorizacion`, `RegistroBitacora`, `ParametroDefinicion`, `ParametroValor`, `SerieFolio`, `Modulo`, `ModuloHabilitado`, `Archivo`, `Aviso`, `ClaveIdempotencia` |
| Contratos | `Core.Contratos.IAutorizaciones`, `IBitacora`, `IParametros`, `IFolios`, `IArchivos`, `IAvisos`, `IModulos`, `ITareasProgramadas`, `IEventos`; interfaz `IDeclaracionModulo` que cada módulo implementa |
| Casos de uso | `SolicitarAutorizacion`, `ResolverAutorizacion`, `ConsultarBitacora`, `EditarParametro`, `DefinirSerie`, `HabilitarModulo`, `DeshabilitarModulo`, `GuardarArchivo`, `PublicarAviso` |
| Infraestructura | Interceptor de bitácora automática en la capa de datos; filtro de idempotencia; ejecutor de tareas; guion de respaldo y verificación |
| Rutas (DEC-067) | grupo `Autorizaciones`, grupo `Bitacora`, grupo `Parametros`, grupo `Catalogos`, grupo `Series`, grupo `Modulos`, grupo `Archivos`, grupo `Avisos`, grupo `Salud` |
| Migraciones | Las tablas listadas; catálogos generales iniciales |
| Interfaz | Diálogo de autorización reutilizable por todos los módulos; consulta de bitácora; pantallas de parámetros, series y módulos; bandeja de avisos; indicador de respaldo |
| Orden | 1) idempotencia y eventos; 2) folios; 3) bitácora; 4) parámetros y catálogos; 5) autorizaciones; 6) módulos; 7) archivos; 8) tareas y respaldo; 9) avisos (V1) |

## 12. Preguntas abiertas

Ninguna cambia el diseño: son valores de parámetros o evaluaciones para una etapa posterior. No impidieron la aprobación (DEC-060). Los valores deben estar definidos antes de liberar; mientras tanto se construye con valores de prueba (`10-sdd/metodologia-sdd.md` §5, regla 4).

1. ¿Se permite la autoautorización en sucursales con un solo responsable? Parámetro apagado por defecto.
2. ~~Metas de respaldo (DP-23)~~ **Resuelta (DEC-121):** diario, conservado 2 semanas. El tiempo máximo de recuperación (NFR-RES-04, 4 horas) sigue como meta provisional.
3. Plazo de conservación de la bitácora.

## 13. Aprobación

| Aprobador | Fecha | Decisión |
|---|---|---|
| Dueño del producto | 2026-11-30 | Aprobada (DEC-060) |

## Enmienda redactada: parámetros de nivel organización y lectura de un módulo deshabilitado (DEC-204, SC-022)

**Estado:** aprobada (DEC-204, DEC-207). **D-20 construido en IT-202.** La lectura histórica de un módulo deshabilitado (D-12) se construyó por partes: la composición de la ficha del tercero en IT-200 y las rutas de lectura en las partes C2 (DEC-212).

### Parámetros de nivel organización (D-20)

- `PUT /core/parametros/{codigo}` con `nivel: "organizacion"`, también con `valor: null`, exige que quien lo hace tenga `core.parametro.editar` con **alcance de organización**. El alcance de empresa no basta: ese valor afecta a otras empresas sin valor propio.
- Sin ese alcance se rechaza y no cambia nada: 403 `core.permiso.denegado`.
- Los niveles `empresa` y `sucursal` y la consulta no cambian.
- Caso: CP-CORE-60.

**Quién lo cambia (DEC-207, opción 1 de la ficha B):** no se crea rol ni comando y no se cambia DEC-080 ni DEC-099. Mientras nadie tenga alcance de organización, ese nivel no se cambia desde la aplicación; los valores ya guardados siguen rigiendo, y la empresa y la sucursal configuran el suyo. Se revisa con el portal central.

### Lectura histórica de un módulo deshabilitado (D-12)

- Un módulo deshabilitado no expone rutas de escritura ni opciones de menú; sus datos y sus rutas de lectura histórica permanecen (BR-CORE-008; `04-architecture/arquitectura-modular.md` §6).
- En la ficha del tercero su sección se muestra en solo lectura (UC-TER-04, US-TER-004, CP-TER-52). La composición está corregida en SPEC-TER-001 (IT-176) y el caso de CRM, en SPEC-CRM-001 §11.
- Con el módulo deshabilitado, el canal deja pasar solo las rutas `GET` marcadas como lectura histórica; las demás responden 403 `core.modulo.deshabilitado`. La lista aprobada está en `docs/borradores/rutas-lectura-modulo-apagado.md` (DEC-212, N-13, con P1 a P9). Una ruta nueva nace sin marca. La marca solo salta la comprobación del módulo: dispositivo, sesión, tipo de PC, permiso, límite y aislamiento siguen igual. El servidor no arranca si la marca está en una ruta que no sea `GET`.
