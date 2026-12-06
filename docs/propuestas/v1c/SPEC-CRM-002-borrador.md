# SPEC-CRM-002 — CRM comercial: prospectos, oportunidades, embudo y segmentación

| | |
|---|---|
| Módulo | CRM |
| Entrega | V1-c |
| Estado | **Borrador** (DEC-237; para aprobación de Ortega el 9 u 11 de diciembre). No es contrato para programar |
| Depende de | SPEC-TER-001, SPEC-CRM-001, SPEC-CORE-003 (avisos, borrador); opcionales: SPEC-VEN-002, SPEC-TAL-005 |
| Decisiones | DEC-043, DEC-209 (D17, D19), DEC-204; supuestos sin confirmar en `dudas-negocio.md` |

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

No incluye: envío de mensajes y su historial por canales externos (FR-CRM-013, V2); campañas masivas (G-CRM-12, no se pide); consentimiento por canal (G-CRM-09, queda en duda N9); presupuestos de taller en lista (SPEC-TAL-005); cualquier cambio a cotizaciones o ventas (BR-CRM-004).

## 3. Requisitos, reglas e historias

| Tipo | Identificadores |
|---|---|
| Requisitos | FR-CRM-003 (bandeja), 007, 008 a 012, 014 (resto) |
| Reglas | BR-CRM-001, BR-CRM-003, BR-CRM-004; BR-TER-001; BR-CORE-001, 002 |
| Historias | Por escribir al aprobar (US-CRM-005 en adelante, propuesta); UC-CRM-03 |
| Casos de uso | UC-CRM-03, UC-CRM-01 (recordatorio) |
| Criterios de aceptación | Por escribir: AC-CRM-04 a 08 (propuesta, ver §10) |

## 4. Entidades y modelo de datos

Tablas del catálogo (`05-data-model/catalogo-tablas.md`): `crm_etapa`, `crm_oportunidad`, `crm_segmento`. Convenciones de `modelo-fisico.md`; sin disparadores ni borrado en cascada; todas con `empresa_id`, y `sucursal_id` donde se indica.

**Prospecto.** No hay tabla nueva: es un tercero con rol `prospecto` (BR-CRM-001, `ter_tercero_rol`). Origen e interés van en una tabla propia de CRM (propuesta):

| Tabla | Columnas clave | Nota |
|---|---|---|
| `crm_prospecto_dato` | `tercero_id` (PK, FK `ter_tercero`), `origen`, `interes`, `calificacion`, `convertido_en` | Una fila por tercero prospecto. `origen`: lista de la empresa (N2) |
| `crm_etapa` | `id`, `empresa_id`, `nombre`, `orden`, `probabilidad_base`, `tipo` (`abierta`, `ganada`, `perdida`), `activa` | De empresa (N3, N4) |
| `crm_oportunidad` | `id`, `empresa_id`, `sucursal_id`, `tercero_id`, `titulo`, `monto_estimado`, `moneda`, `etapa_id`, `probabilidad`, `fecha_esperada`, `responsable_id`, `estado`, `motivo_cierre_id`, `cerrada_en`, `version`, comunes | `estado`: `abierta`, `ganada`, `perdida` |
| `crm_oportunidad_historial` | `oportunidad_id`, `etapa_anterior_id`, `etapa_nueva_id`, `momento`, `usuario_id` | Solo inserta; el avance no se edita |
| `crm_segmento` | `id`, `empresa_id`, `nombre`, `criterios` (JSON con esquema versionado), `creado_por`, comunes | Guarda criterios, no resultados |

- CHECK: `estado = 'perdida'` exige `motivo_cierre_id` (BR-CRM-003); `probabilidad` entre 0 y 100; `monto_estimado >= 0`.
- Motivos de pérdida: catálogo `core_motivo` (ya existe en CORE) con tipo `crm.oportunidad.perdida`; CRM no crea otra tabla de motivos.
- La conversión de prospecto agrega el rol `cliente` por el contrato de TER (`ITerceros`, ampliado: ver §5) y no crea otro tercero.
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
| Embudo | `GET /embudo` (oportunidades por etapa); `GET/POST/PUT /etapas` | Consulta: `crm.oportunidad.administrar` o `consultar_todas`; etapas: administrador (N3) |
| Segmentos | `POST/GET/PUT /segmentos`; `GET /segmentos/{id}/terceros` | `crm.oportunidad.administrar` |
| Indicadores | `GET /indicadores` (se amplía con `oportunidadesPorEtapa` y `clientesSinCompra`) | `crm.actividad.consultar_todas` |

**Errores** (nuevos): 422 `crm.oportunidad.motivo_requerido`; 409 `crm.oportunidad.transicion_invalida`; 409 `core.version_obsoleta`; 422 `crm.prospecto.ya_es_cliente`; 422 `crm.etapa.en_uso` (desactivar una con oportunidades abiertas); 422 `crm.segmento.criterio_no_valido`.

**Contratos internos que usa (todos nuevos, a confirmar en el plan técnico)**
- `Terceros.Contratos.IRolesDeTercero`: agregar el rol `prospecto` o `cliente` a un tercero y consultar roles. Lo implementa TER. Así CRM no toca tablas de TER (regla 3 y BR-CRM-001).
- `Terceros.Contratos.ICriteriosDeSegmento`: lista de terceros por criterios propios de TER (clasificación, zona, roles, unidades), con paginación. Lo implementa TER.
- Criterios que dependen de compras (volumen, última compra, clientes sin compra) llegan por el puerto `IDocumentosPorSeguir` ampliado o por uno hermano de TER, **no** por una referencia de CRM a VEN (T1).
- `Core.Contratos.IAvisos` (SPEC-CORE-003) para publicar avisos; `IUsuariosConPermiso`, `IParametros`, `IBitacora`, `IEventos`, `ITareasProgramadas`, que ya existen.

## 6. Flujos

1. **Prospecto.** Se registra con datos mínimos (nombre y teléfono o correo; N1). Si ya existe un tercero con el mismo identificador fiscal no genérico o el mismo teléfono, se ofrece usarlo (BR-TER-001); no se duplica.
2. **Conversión.** `convertir` agrega el rol `cliente`, conserva `prospecto` en historia y marca `convertido_en`; las oportunidades abiertas siguen enlazadas al mismo tercero. Una sola transacción; evento `crm.prospecto.convertido`.
3. **Oportunidad.** Se crea en la primera etapa abierta. `avanzar` mueve a otra etapa abierta (hacia atrás, según N5) e inserta historial. `ganar` pasa a la etapa ganada; `perder` exige motivo (BR-CRM-003). Cerrada es definitiva: se crea otra.
4. **Ganar no crea una venta ni una cotización** (BR-CRM-004). Puede enlazar un folio de cotización existente como referencia opaca, con el mismo patrón `relacionado_*` de SPEC-CRM-001.
5. **Embudo.** Suma de `monto_estimado` por etapa y por moneda (sin convertir monedas, N7) y conteo; ponderado por `probabilidad` solo si se aprueba N6.
6. **Segmento.** Guarda criterios; la lista se calcula al consultar, con el volumen por página. Un segmento no envía nada (V2).
7. **Recordatorios por bandeja.** La tarea programada `crm.tareas.revisar` de SPEC-CRM-001 publica además un aviso (`IAvisos`) al responsable al vencer o estar por vencer una tarea u oportunidad con fecha esperada, una vez por tarea y fecha (reutiliza `vencida_avisada_para`). Texto y frecuencia: N8.
8. **Eventos del taller (V1, DEC-209 D19).** Con la entrega de eventos a módulos de la misma sucursal (SPEC-SYN-002 T4) disponible, CRM crea una tarea automática al escuchar `tal.orden.rechazada`, `tal.recomendacion.registrada` o `tal.orden.entregada`, si el parámetro de ese evento está encendido; reglas de idempotencia (`origen_clave` = id del evento), orden y no resucitar, las de SPEC-CRM-001 §7. Sin esa entrega, esta parte no se programa (T2).
9. **Próximo servicio (FR-CRM-007).** Al escuchar `tal.servicio.proximo_vencer` (evento por definir en la SPEC de FR-TAL-049; T3) crea tarea de seguimiento y aviso al asesor. CRM no consulta unidades ni órdenes: recibe en el evento el tercero, la unidad (texto copiado) y la fecha.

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

- Permisos de `permisos.md` §3.4: `crm.oportunidad.administrar` (Gerente, Supervisor; parcial Vendedor y Asesor de servicio, N10) y `crm.actividad.consultar_todas` para indicadores y vista del equipo. No se declaran permisos nuevos salvo que N3 pida uno para administrar etapas.
- Un vendedor ve las oportunidades y prospectos que tiene a cargo; supervisor y gerente, los de la sucursal (N10). Ajena: 404.
- Aislamiento: empresa y sucursal de la sesión (BR-CORE-001, 002); las etapas y segmentos son de empresa, las oportunidades de sucursal.
- Bitácora (BR-CORE-003): conversión, ganar, perder, alta y cambio de etapas, cambio de criterios de un segmento.
- Datos personales de prospectos: sin datos reales en pruebas ni repositorio; aviso de privacidad y retención, en N9.

## 10. Pruebas

| Nivel | Casos propuestos |
|---|---|
| Integración (obligatoria; módulo complejo) | Perder sin motivo se rechaza; convertir no crea otra ficha; duplicado detectado; avance con historial; concurrencia; idempotencia; aislamiento por empresa y sucursal; CRM funciona sin VEN, INV y TAL (como AC-CRM-03) |
| Contrato | Rutas, errores y objetos con literales propios (L4) |
| Aceptación | AC-CRM-04 prospecto convertido conserva historia; AC-CRM-05 perder exige motivo; AC-CRM-06 embudo suma por etapa; AC-CRM-07 segmento devuelve los terceros esperados; AC-CRM-08 aviso por bandeja al vencer una tarea |
| Mutaciones | En BR-CRM-003, conversión sin duplicar, aislamiento y cerrada definitiva |
| Volumen | Segmentos sobre terceros con volumen realista |

## 11. Plan técnico

- **Entidades:** `Prospecto`, `Etapa`, `Oportunidad`, `Segmento`. **Módulo:** `Crm.Contratos`, `Crm.Aplicacion`, `Crm.Api`; sin referencia a ningún módulo de negocio salvo TER.
- **Migraciones:** `database/migrations/crm/0002_embudo_y_segmentos.sql` (número libre al programar) y la de `core_motivo` semilla. Compartida con CORE: coordinar la reserva (regla de exclusividad 6).
- **Eventos publicados:** `crm.prospecto.registrado`, `crm.prospecto.convertido`, `crm.oportunidad.creada`, `.avanzada`, `.ganada`, `.perdida`, `crm.segmento.guardado`.
- **Ampliaciones a otros módulos** (iteraciones con reserva propia): TER (`IRolesDeTercero`, `ICriteriosDeSegmento`); CORE (SPEC-CORE-003); `syn` (tipo de PC) como en CRM-001.
- **Interfaz:** lista y ficha de prospecto, tablero de embudo, ficha de oportunidad, editor de segmentos, campana de avisos (SPEC-CORE-003). Según `diseno-interfaz.md`, con teclado completo.
- **Orden:** 1) etapas y motivos; 2) prospectos y conversión; 3) oportunidades; 4) embudo e indicadores; 5) segmentos; 6) avisos de recordatorio; 7) tareas por eventos del taller (si T2).
- **Clasificación:** compleja (reglas, transacciones, concurrencia, contratos entre módulos).

## 12. Preguntas abiertas

Todas con recomendación y fuente en `dudas-negocio.md`: N1 a N12 (negocio) y T1 a T4 (técnicas). Esta especificación no puede aprobarse para programar sin respuesta a N1 a N6, N8 y N10.

## 13. Aprobación

| Aprobador | Fecha | Decisión |
|---|---|---|
| Dueño del producto | — | Pendiente (borrador) |
