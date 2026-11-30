# SPEC-CRM-001 — Interacciones, tareas y seguimiento

| | |
|---|---|
| Módulo | CRM |
| Entrega | E1 (seguimiento de presupuestos de taller en E2) |
| Estado | Borrador — pendiente de aprobación del dueño del producto |
| Depende de | SPEC-TER-001; opcionales: SPEC-VEN-002, SPEC-TAL-002 |
| Decisiones | Supuesto DEC-043 |

## 1. Objetivo

Que ningún compromiso con un cliente dependa de la memoria de una persona.

## 2. Alcance

Incluye: Interacciones; tareas con responsable y fecha; recordatorios; sección de interacciones en la vista única; lista de seguimiento de cotizaciones y de presupuestos; tareas automáticas por eventos; dos indicadores.

No incluye: Prospectos, oportunidades, embudo, segmentación y comunicaciones por canales externos (V1 y V2).

## 3. Requisitos, reglas e historias

| Tipo | Identificadores |
|---|---|
| Requisitos | FR-CRM-001 a 006, 014 |
| Reglas | BR-CRM-002, 003, 004 |
| Historias | US-CRM-001 a 004 |
| Casos de uso | UC-CRM-01, 02 |
| Criterios de aceptación | AC-CRM-01, 02, 03; CP-CRM-50, 51 |

## 4. Entidades y modelo de datos

`crm_interaccion` (`tercero_id`, `contacto_id`, `tipo`, `momento`, `resumen`, `autor_id`, `relacionado_tipo`, `relacionado_id`), `crm_tarea` (`tercero_id`, `asunto`, `responsable_id`, `fecha_compromiso`, `estado`, `resultado`, `origen_evento`, `relacionado_tipo`, `relacionado_id`). Responsabilidad de cada tabla en `05-data-model/catalogo-tablas.md`; convenciones en `05-data-model/modelo-fisico.md`.

## 5. Contratos de API

Convenciones en `04-architecture/catalogo-api.md` §1.

| Operación | Ruta | Permiso |
|---|---|---|
| Interacciones | `POST /crm/interacciones`; `GET ?terceroId=` | `crm.actividad.registrar` |
| Tareas | `POST`, `GET ?responsable=&estado=`, `PUT /crm/tareas`; `POST /{id}/cerrar`, `/reasignar` | `crm.actividad.registrar`, `crm.actividad.consultar_todas` |
| Seguimiento | `GET /crm/seguimiento` | `crm.actividad.registrar` |
| Indicadores | `GET /crm/indicadores` | `crm.actividad.consultar_todas` |

## 6. Flujos

1. Registrar una interacción puede crear en el mismo acto una tarea de seguimiento.
2. Recordatorio: tarea diaria que marca vencidas y por vencer; en E1 se muestran al abrir la aplicación; en E2 además generan aviso.
3. Lista de seguimiento: CRM pide a VEN (cotizaciones abiertas del usuario) y a TAL (presupuestos sin autorizar y recomendaciones) por contratos opcionales; si el módulo no está, la sección no aparece.
4. Tareas automáticas: al escuchar `ven.cotizacion.creada`, `tal.orden.rechazada`, `tal.recomendacion.registrada` o `tal.orden.entregada`, crea una tarea si el parámetro de ese evento está encendido.

## 7. Validaciones

- Tarea con tercero, responsable y fecha compromiso.
- Cerrar una tarea exige resultado.
- Solo el responsable o quien tiene permiso de ver todas puede cerrar o reasignar.

## 8. Excepciones y recuperación

- Responsable dado de baja: sus tareas abiertas pasan a su gerente y se avisa.
- Evento recibido dos veces: la tarea automática no se duplica (se identifica por el evento de origen).

## 9. Seguridad

Cada usuario ve sus tareas; el gerente, las de su sucursal. El contenido de las interacciones es dato personal.

## 10. Pruebas

Integración: funcionamiento con solo TER y CRM habilitados; tarea automática por evento sin duplicar; vencimiento; reasignación. Aceptación: AC-CRM-01, 02, 03.

## 11. Plan técnico

| Elemento | Detalle |
|---|---|
| Entidades | `Interaccion`, `Tarea` |
| Contratos | `Crm.Contratos.ITareas` (crear por cuenta de otro módulo); implementa `ISeccionHistorialTercero`; usa `Ventas.Contratos.ICotizacionesAbiertas` y `Taller.Contratos.IPresupuestosPendientes` como opcionales |
| Casos de uso | `RegistrarInteraccion`, `CrearTarea`, `CerrarTarea`, `ReasignarTarea`, `ConsultarSeguimiento`, `MarcarTareasVencidas`, manejadores de eventos |
| Controladores | `InteraccionesController`, `TareasController`, `SeguimientoController` |
| Eventos | `crm.tarea.vencida` |
| Migraciones | Dos tablas; tipos de interacción; parámetros por evento |
| Interfaz | Panel "mis pendientes" en la pantalla de inicio; registro rápido de interacción desde la ficha del tercero; lista de seguimiento |
| Orden | 1) interacciones; 2) tareas; 3) recordatorios; 4) sección en la vista única; 5) seguimiento de cotizaciones; 6) tareas automáticas; 7) indicadores |

## 12. Preguntas abiertas

1. ¿Qué eventos deben generar tarea automática? Demasiadas tareas automáticas hacen que nadie las atienda; se propone iniciar solo con cotizaciones por vencer.
2. Tipos de interacción del negocio.

## 13. Aprobación

| Aprobador | Fecha | Decisión |
|---|---|---|
| Dueño del producto | Pendiente | Pendiente |
