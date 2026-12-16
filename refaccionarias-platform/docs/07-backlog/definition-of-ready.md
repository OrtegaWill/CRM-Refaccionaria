# Definition of Ready

Fase 4 — 2026-11-29 — Estado: PROPUESTO

Condiciones para que una historia pueda entrar a una iteración. Si falta una, la historia no se programa: regresa al análisis. Esta lista es la entrada formal que le faltaba a la estrategia de agentes [D-03]: el coordinador solo toma historias que la cumplen.

## 1. Lista de verificación

| # | Condición | Evidencia |
|---|---|---|
| 1 | La historia tiene identificador, épica, actor, objetivo y beneficio | Fila en el backlog |
| 2 | Está enlazada a uno o más requisitos FR | Columna FR |
| 3 | Sus requisitos están aprobados por el dueño del producto, o son supuestos de trabajo aceptados expresamente para construir | Registro de decisiones |
| 4 | Ningún requisito suyo está en estado PENDIENTE o CONTRADICTORIO | Catálogo de requisitos |
| 5 | Las reglas de negocio que aplica están identificadas y tienen valor concreto cuando lo necesitan (porcentajes, plazos, límites) | Columna Reglas; parámetros con valor |
| 6 | Tiene criterios de aceptación en Gherkin, verificables y con datos de ejemplo | Columna Criterios |
| 7 | Su caso de uso describe flujo principal, alternativos, excepciones y recuperación | `casos-uso.md` |
| 8 | Existe una especificación aprobada que la contiene | `08-specifications` |
| 9 | La especificación define entidades, contrato de API, validaciones y permisos | Especificación |
| 10 | Las historias de las que depende están terminadas o en la misma iteración, antes | Columna Dep. |
| 11 | Tiene tamaño estimado y no supera 8 puntos; si los supera, se divide | Columna T. |
| 12 | Los datos de prueba necesarios existen o están descritos | Plan de pruebas |
| 13 | Si toca una integración externa, existe el adaptador simulado o el ambiente de pruebas del proveedor | `integraciones.md` |
| 14 | Si cambia el modelo de datos, el cambio está en la especificación y es compatible con la estrategia de migraciones | Especificación |
| 15 | No contradice ningún ADR aceptado; si lo hace, hay un ADR nuevo aprobado | `adr/` |

## 2. Condiciones adicionales por tipo

| Tipo de historia | Además |
|---|---|
| Mueve inventario | Indica tipo de movimiento, documento de origen y llave de idempotencia |
| Mueve dinero | Indica efecto en turno, saldo por cobrar o saldo a favor |
| Fiscal | PAC elegido; datos validados por el contador; sin datos reales en pruebas |
| Cambia el estado de una orden de servicio | Indica la transición exacta y su condición (`procesos-taller.md` §2) |
| Requiere autorización | Indica el permiso de autorizar y el límite |
| De interfaz | Indica el dispositivo objetivo (escritorio, tableta, teléfono) |

## 3. Quién verifica

El coordinador verifica la lista al planear. El dueño del producto confirma las condiciones 3 a 5, que son de negocio.

## 4. Historias que hoy no están listas

| Historias | Qué falta |
|---|---|
| Todas | Aprobación del SRS y de las especificaciones (condiciones 3 y 8) |
| EP-FIS-01 | PAC (DP-15) |
| US-VEN-010 | Política de devoluciones (DP-20) |
| US-AUT-006 | Datos y taxonomía de unidades pesadas (DP-08) |
| US-VEN-001, US-VEN-004, US-CAT-005 | Límites por rol y margen mínimo (DP-26); el descuento por cliente se configura por cada cliente (DEC-285). Se pueden construir con valores de prueba; no se pueden aceptar sin los reales |
| US-POS-002 | Si vendedor y cajero están separados (DP-08). Se construye admitiendo ambas formas |
| US-TAL-003, US-TAL-006, US-TAL-009, US-TAL-023 | Respuestas del negocio sobre campos obligatorios, vigencia del presupuesto, cobro de diagnóstico y garantías |
| Historias de V1 y V2 | Detalle completo de criterios |
