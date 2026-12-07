# SPEC-CRM-002 — CRM comercial: prospectos, oportunidades, embudo y segmentación

| | |
|---|---|
| Módulo | CRM |
| Entrega | V1-c |
| Estado | **Aprobada** (DEC-238, con las recomendaciones de la hoja de dudas V1-c; SC-031; visibilidad del asesor y notas técnicas T-05 a T-10 por SC-035, DEC-243). Los datos del negocio quedan «pendiente de dato» (§12) |
| Depende de | SPEC-TER-001, SPEC-CRM-001, SPEC-CORE-003 (avisos); opcionales: SPEC-VEN-002, SPEC-TAL-005 |
| Decisiones | DEC-043, DEC-209 (D17, D19), DEC-204, DEC-238, DEC-243 |

## 1. Objetivo

Que la empresa sepa a quién le puede vender, en qué punto va cada posible venta y a quién le toca llamar, sin salir de CRM ni depender de la memoria de una persona.

## 2. Alcance

Incluye (todo V1-c):

| Bloque | Requisito |
|---|---|
| Prospectos: registro con origen e interés; conversión a cliente sin otra ficha | FR-CRM-008, FR-CRM-009 |
| Oportunidades: monto estimado, etapa, probabilidad, fecha esperada; ganar o perder con motivo | FR-CRM-010 |
| Embudo: etapas por empresa y vista por etapa | FR-CRM-011 |
| Segmentación: criterios guardados y lista de terceros resultante | FR-CRM-012 |
| Indicadores restantes de FR-CRM-014: oportunidades por etapa; clientes sin compra en un periodo | FR-CRM-014, FR-REP-008 |
| Recordatorios por bandeja (segunda mitad de FR-CRM-003) | FR-CRM-003, SPEC-CORE-003 |
| Tareas automáticas por eventos del taller y recordatorio de próximo servicio | FR-CRM-007, DEC-209 D19 |

No incluye: envío de mensajes y su historial por canales externos (FR-CRM-013, V2); campañas masivas (G-CRM-12, no se pide); consentimiento por canal (G-CRM-09; en V1 solo el aviso de privacidad vigente de la empresa, §9); presupuestos de taller en lista (SPEC-TAL-005); cualquier cambio a cotizaciones o ventas (BR-CRM-004).

## 3. Requisitos, reglas e historias

| Tipo | Identificadores |
|---|---|
| Requisitos | FR-CRM-003 (bandeja), 007, 008 a 012, 014 (resto) |
| Reglas | BR-CRM-001, BR-CRM-003, BR-CRM-004; BR-TER-001; BR-CORE-001, 002 |
| Historias | US-CRM-010 a 013 (`07-backlog/historias-usuario.md`) |
| Casos de uso | UC-CRM-03, UC-CRM-01 (recordatorio) |
| Criterios de aceptación | AC-CRM-04 a 08 (`02-requirements/criterios-aceptacion.md` §5) |

## 4. Entidades y modelo de datos

Tablas del catálogo (`05-data-model/catalogo-tablas.md`): `crm_etapa`, `crm_oportunidad`, `crm_segmento`. Convenciones de `modelo-fisico.md`; sin disparadores ni borrado en cascada; todas con `empresa_id`, y `sucursal_id` donde se indica.

**Prospecto.** No hay tabla nueva: es un tercero con rol `prospecto` (BR-CRM-001, `ter_tercero_rol`). Origen e interés van en una tabla propia de CRM, no en TER, que solo guarda el rol:

| Tabla | Columnas clave | Nota |
|---|---|---|
| `crm_prospecto_dato` | `tercero_id` (PK, FK `ter_tercero`), `origen`, `interes`, `calificacion`, `convertido_en` | Una fila por tercero prospecto. `origen`: lista configurable por empresa, sin valores sembrados; la define el cliente (pendiente de dato) |
| `crm_etapa` | `id`, `empresa_id`, `nombre`, `orden`, `probabilidad_base`, `tipo` (`abierta`, `ganada`, `perdida`), `activa` | De empresa. Etapas configurables por empresa; semilla mínima pendiente de dato; solo las edita el Administrador de empresa. `probabilidad_base` es la de la etapa y cada oportunidad la puede editar |
| `crm_oportunidad` | `id`, `empresa_id`, `sucursal_id`, `tercero_id`, `titulo`, `monto_estimado`, `moneda`, `etapa_id`, `probabilidad`, `fecha_esperada`, `responsable_id`, `estado`, `motivo_cierre_id`, `cerrada_en`, `version`, comunes | `estado`: `abierta`, `ganada`, `perdida` |
| `crm_oportunidad_historial` | `oportunidad_id`, `etapa_anterior_id`, `etapa_nueva_id`, `momento`, `usuario_id` | Solo inserta; el avance no se edita |
| `crm_segmento` | `id`, `empresa_id`, `nombre`, `criterios` (JSON con esquema versionado), `creado_por`, comunes | Guarda criterios, no resultados |

- CHECK: `estado = 'perdida'` exige `motivo_cierre_id` (BR-CRM-003); `probabilidad` entre 0 y 100; `monto_estimado >= 0`.
- Motivos de pérdida: catálogo `core_motivo` (ya existe en CORE) con tipo `crm.oportunidad.perdida`; CRM no crea otra tabla de motivos. El tipo se declara desde CRM con `IDeclaraTiposDeMotivo` (como lo hace INV), sin migración de CORE; los motivos los captura el cliente (SC-035, T-10).
- La conversión de prospecto agrega el rol `cliente` por el contrato de TER (`IRolesDeTercero`, nuevo: ver §5) y no crea otro tercero.
- Privilegios de la cuenta de operar: `crm_oportunidad_historial` solo `Leer | Insertar`; las demás sin `Borrar`.

## 5. Contratos

Base `/api/v1/crm`; convenciones de `catalogo-api.md` §1. Toda escritura con idempotencia; ninguna ruta acepta `empresaId` ni `sucursalId`.

| Operación | Ruta | Permiso |
|---|---|---|
| Alta y consulta de prospectos | `POST/GET /prospectos`; `GET/PUT /prospectos/{id}` | `crm.oportunidad.administrar` (alta, corrección); consulta: Sesión + `crm.actividad.registrar` |
| Convertir prospecto | `POST /prospectos/{id}/convertir` | `crm.oportunidad.administrar` |
| Oportunidades | `POST`, `GET`, `GET/PUT /oportunidades/{id}` | `crm.oportunidad.administrar` |
| Avanzar etapa | `POST /oportunidades/{id}/avanzar` | Igual |
| Ganar y perder | `POST /oportunidades/{id}/ganar`, `/perder` (motivo obligatorio) | Igual |
| Embudo | `GET /embudo` (oportunidades por etapa); `GET/POST/PUT /etapas` | Consulta: `crm.oportunidad.administrar` o `consultar_todas`; etapas: `crm.etapa.administrar` (solo Administrador de empresa; SC-035, T-07) |
| Segmentos | `POST/GET/PUT /segmentos`; `GET /segmentos/{id}/terceros` | `crm.oportunidad.administrar` |
| Indicadores | `GET /indicadores` (se amplía con `oportunidadesPorEtapa` y `clientesSinCompra`) | `crm.actividad.consultar_todas` |

**Errores** (nuevos): 422 `crm.oportunidad.motivo_requerido`; 409 `crm.oportunidad.transicion_invalida`; 409 `core.version_obsoleta`; 422 `crm.prospecto.ya_es_cliente`; 422 `crm.etapa.en_uso` (desactivar una con oportunidades abiertas); 422 `crm.segmento.criterio_no_valido`.

**Contratos internos que usa (todos nuevos; el plan técnico de la iteración los confirma)**
- `Terceros.Contratos.IRolesDeTercero`: agregar el rol `prospecto` o `cliente` a un tercero y consultar roles. Lo implementa TER. Así CRM no toca tablas de TER (regla 3 y BR-CRM-001). Forma (SC-035, T-05): `RegistrarProspectoAsync(empresa, datosMinimos)` → `Registrado(id)` o `Duplicado(id)` (la detección de duplicado BR-TER-001 es de TER); `AgregarRolAsync(empresa, tercero, rol)`, idempotente; `RolesAsync`. Corre en la transacción del que llama; la bitácora del alta es de TER.
- `Terceros.Contratos.ICriteriosDeSegmento`: lista de terceros por criterios propios de TER (clasificación, zona, roles, unidades), con paginación. Lo implementa TER.
- Criterios que dependen de compras (volumen, última compra, clientes sin compra) llegan por el puerto hermano `Terceros.Contratos.IComprasDeTerceros` (SC-035, T-06), **no** por una referencia de CRM a VEN: el puerto vive en TER y lo implementa VEN. «Compra» = documento de venta confirmado y no cancelado, por su fecha de confirmación en el día local de la sucursal; una devolución no la borra.
- `Core.Contratos.IAvisos` (SPEC-CORE-003) para publicar avisos; `IUsuariosConPermiso`, `IParametros`, `IBitacora`, `IEventos`, `ITareasProgramadas`, que ya existen.

## 6. Flujos

1. **Prospecto.** Se registra con datos mínimos (nombre y un medio de contacto, teléfono o correo; el resto es opcional). Si ya existe un tercero con el mismo identificador fiscal no genérico o el mismo teléfono, se ofrece usarlo (BR-TER-001); no se duplica.
2. **Conversión.** `convertir` agrega el rol `cliente`, conserva `prospecto` en historia y marca `convertido_en`; las oportunidades abiertas siguen enlazadas al mismo tercero. Una sola transacción; evento `crm.prospecto.convertido`.
3. **Oportunidad.** Se crea en la primera etapa abierta. `avanzar` mueve a otra etapa abierta (también hacia una etapa anterior, siempre con historial) e inserta historial. `ganar` pasa a la etapa ganada; `perder` exige motivo (BR-CRM-003). Cerrada nunca se reabre: se crea otra.
4. **Ganar no crea una venta ni una cotización** (BR-CRM-004). Puede enlazar un folio de cotización existente como referencia opaca, con el mismo patrón `relacionado_*` de SPEC-CRM-001.
5. **Embudo.** Suma de `monto_estimado` por etapa y por moneda y conteo, sin convertir monedas: los totales van por moneda y no se inventa tipo de cambio. Se muestran el monto estimado y, aparte, el ponderado por `probabilidad`, rotulado como estimación.
6. **Segmento.** Guarda criterios; la lista se calcula al consultar, con el volumen por página. Criterios admitidos: clasificación, zona, roles, unidades y compras en un periodo; sin etiquetas libres. «Cliente sin compra» es un tercero con rol `cliente` sin venta confirmada en N días, y N lo captura el usuario al consultar (sin valor fijo). Un segmento no envía nada (V2).
7. **Recordatorios por bandeja.** La tarea programada `crm.tareas.revisar` de SPEC-CRM-001 publica además un aviso (`IAvisos`) al responsable al vencer o estar por vencer una tarea u oportunidad con fecha esperada, por tarea y fecha (reutiliza `vencida_avisada_para`): un aviso una vez al estar por vencer (según `crm.recordatorio_dias`, SPEC-CRM-001) y otro una vez al vencer.
8. **Eventos del taller (V1, DEC-209 D19).** Con la entrega de eventos a módulos de la misma sucursal (SPEC-SYN-002 T4) disponible, CRM crea una tarea automática al escuchar `tal.orden.rechazada`, `tal.recomendacion.registrada` o `tal.orden.entregada`, si el parámetro de ese evento está encendido; reglas de idempotencia (`origen_clave` = id del evento), orden y no resucitar, las de SPEC-CRM-001 §7. Sin esa entrega, esta parte no se programa hasta que exista el mecanismo (cursor por módulo). Queda fuera de la ola V1-c (iteración CR6); los eventos de taller los declara la especificación de taller; el coordinador decide cuándo se programa la entrega (SC-035, T-08).
9. **Próximo servicio (FR-CRM-007).** Al escuchar `tal.servicio.proximo_vencer` (evento que define la especificación de taller V1 para FR-TAL-049; CRM solo escucha) crea tarea de seguimiento y aviso al asesor. CRM no consulta unidades ni órdenes: recibe en el evento el tercero, la unidad (texto copiado) y la fecha.

## 7. Validaciones

| Validación | Regla | Respuesta |
|---|---|---|
| Perder sin motivo | BR-CRM-003 | 422 `crm.oportunidad.motivo_requerido` |
| Convertir quien ya es cliente | BR-CRM-001 | 422 `crm.prospecto.ya_es_cliente` |
| Prospecto duplicado | BR-TER-001 | 409 con el tercero existente |
| Oportunidad cerrada que se avanza o edita | Cerrada definitiva | 409 `crm.oportunidad.transicion_invalida` |
| Monto negativo, probabilidad fuera de 0 a 100, fecha esperada anterior a hoy al crear | Datos | 422 `core.datos_invalidos` |
| Tercero «público en general» | Como SPEC-CRM-001 | 422 `crm.tercero.publico_general` |
| Desactivar etapa con oportunidades abiertas | Integridad | 422 `crm.etapa.en_uso` |

## 8. Excepciones y recuperación

- Repetición de la petición: misma clave de idempotencia devuelve el mismo resultado sin publicar de nuevo.
- Concurrencia: `SELECT ... FOR UPDATE` de la oportunidad y `version`; dos personas que avanzan a la vez, la segunda recibe 409 `core.version_obsoleta`.
- Falla a mitad de conversión: la transacción es una; no queda el rol a medias.
- Módulo VEN o TAL deshabilitado: las referencias enlazadas se siguen leyendo con su copia de folio (DEC-204); no se crean tareas desde sus eventos.
- Una etapa o motivo desactivado no borra las oportunidades que lo usaron.

## 9. Seguridad

- Permisos de `permisos.md` §3.4: `crm.oportunidad.administrar` (Gerente, Supervisor; parcial Vendedor y Asesor de servicio) y `crm.actividad.consultar_todas` para indicadores y vista del equipo. Las etapas se administran con `crm.etapa.administrar`, que solo trae el Administrador de empresa (SC-035, T-07: el servidor autoriza por permiso, no por rol).
- Un vendedor ve las oportunidades y prospectos que tiene a cargo; supervisor y gerente, los de la sucursal; el asesor de servicio, lo que tiene a cargo, como el vendedor; «lo que nace del taller» se le agrega al llegar CR6, con una columna de origen opaca (SC-035, DEC-243 punto 6). Ajena: 404.
- «A cargo» (SC-035, T-09): oportunidad con `responsable_id` = usuario de la sesión, salvo quien tenga `crm.actividad.consultar_todas` (ve la sucursal); prospecto con una oportunidad o tarea a cargo del usuario, o que él registró.
- Aislamiento: empresa y sucursal de la sesión (BR-CORE-001, 002); las etapas y segmentos son de empresa, las oportunidades de sucursal.
- Bitácora (BR-CORE-003): conversión, ganar, perder, alta y cambio de etapas, cambio de criterios de un segmento.
- Datos personales de prospectos: sin datos reales en pruebas ni repositorio; en V1 solo el aviso de privacidad vigente de la empresa; el consentimiento por canal se registra cuando exista canal externo (V2).

## 10. Pruebas

| Nivel | Casos |
|---|---|
| Integración (obligatoria; módulo complejo) | Perder sin motivo se rechaza; convertir no crea otra ficha; duplicado detectado; avance con historial; concurrencia; idempotencia; aislamiento por empresa y sucursal; CRM funciona sin VEN, INV y TAL (como AC-CRM-03) |
| Contrato | Rutas, errores y objetos con literales propios (L4) |
| Aceptación | AC-CRM-04 prospecto convertido conserva historia; AC-CRM-05 perder exige motivo; AC-CRM-06 embudo suma por etapa; AC-CRM-07 segmento devuelve los terceros esperados; AC-CRM-08 aviso por bandeja al vencer una tarea |
| Mutaciones | En BR-CRM-003, conversión sin duplicar, aislamiento y cerrada definitiva |
| Volumen | Segmentos sobre terceros con volumen realista |

## 11. Plan técnico

- **Entidades:** `Prospecto`, `Etapa`, `Oportunidad`, `Segmento`. **Módulo:** `Crm.Contratos`, `Crm.Aplicacion`, `Crm.Api`; sin referencia a ningún módulo de negocio salvo TER.
- **Migraciones:** `database/migrations/crm/0002_embudo_y_segmentos.sql` (número libre al programar). Sin migración de CORE para motivos: el tipo se declara con `IDeclaraTiposDeMotivo` (SC-035, T-10).
- **Eventos publicados:** `crm.prospecto.registrado`, `crm.prospecto.convertido`, `crm.oportunidad.creada`, `.avanzada`, `.ganada`, `.perdida`, `crm.segmento.guardado`.
- **Ampliaciones a otros módulos** (iteraciones con reserva propia): TER (`IRolesDeTercero`, `ICriteriosDeSegmento`, `IComprasDeTerceros`, este último implementado por VEN); CORE (SPEC-CORE-003); `syn` (tipo de PC) como en CRM-001.
- **Interfaz:** lista y ficha de prospecto, tablero de embudo, ficha de oportunidad, editor de segmentos, campana de avisos (SPEC-CORE-003). Según `diseno-interfaz.md`, con teclado completo.
- **Orden:** 1) etapas y motivos; 2) prospectos y conversión; 3) oportunidades; 4) embudo e indicadores; 5) segmentos; 6) avisos de recordatorio; 7) tareas por eventos del taller (si existe la entrega de eventos).
- **Clasificación:** compleja (reglas, transacciones, concurrencia, contratos entre módulos).

## 12. Datos pendientes del negocio

No cambian el diseño; se capturan como configuración y se piden al cliente antes de liberar. No se inventan valores.

| Dato | Estado |
|---|---|
| Lista de orígenes del prospecto | pendiente de dato (configurable por empresa, sin semilla) |
| Etapas del embudo y su `probabilidad_base` | pendiente de dato (semilla mínima por confirmar con el cliente) |
| Motivos de pérdida de oportunidad | pendiente de dato (catálogo `core_motivo`) |
| Valor de `crm.recordatorio_dias` para oportunidades | el de SPEC-CRM-001; no se fija otro |
| Plazo de conservación de datos de prospectos | pendiente de dato |
| Evento de próximo servicio (FR-TAL-049) | lo define la especificación de taller V1 |

## 13. Aprobación

| Aprobador | Fecha | Decisión |
|---|---|---|
| Dueño del producto | 2026-12-06 | Aprobada, DEC-238 (recomendaciones de la hoja de dudas V1-c) |
