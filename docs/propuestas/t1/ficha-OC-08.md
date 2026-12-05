# IT-nnn (OC-08) — Técnicos, bahías, asignaciones y alcance del mecánico (borrador)

- Estado: **Borrador.** Se lanza cuando OC-07 esté integrada en `main` (misma reserva de módulo).
- Programador: uno, carril P1 (servidor TAL). Modelo: Sonnet.
- Rama / worktree: `iter/IT-nnn-tal-asignacion` / `/root/wt/IT-nnn`
- Clasificación: **compleja** (alcance por asignación = seguridad; concurrencia en llaves de vigencia). Integración .NET obligatoria.

## Entrada
- Especificación: SPEC-TAL-003 §6.1 puntos 1 (reglas comunes: alcance del mecánico, aislamiento, identificadores de la terminal), 2 (fila 2 del modelo común B), 3 (`tal_tecnico`, `tal_bahia`, `tal_asignacion`), 4 («Catálogos» y «Asignar») y 9 (eventos de catálogos y asignaciones); SPEC-TAL-001 modelo común B y E y §6.1 punto 9, prueba 8.
- Historias: US-TAL-027 (técnicos y bahías); la parte de asignación que pide US-TAL-005 para pasar a diagnóstico.
- Decisiones: DEC-209 (D4: sin firma ni motivo no se avanza). BR-TAL-016 es de V1: aquí solo advertencias.
- Contratos usados: `IUsuarios.ExisteActivoEnEmpresaAsync` y `IUsuarios.ObtenerAsync` (existen en `Core.Contratos`), `IPermisos`, `IContextoOperacion`.
- Datos del negocio: ninguno. No se siembran técnicos ni bahías (pregunta 1 del cuestionario: se capturan después).

## Objetivo
El jefe de taller da de alta técnicos y bahías, asigna el diagnóstico (la orden pasa a `en_diagnostico`) y el responsable, y un mecánico solo ve las órdenes donde tiene asignación vigente.

## Alcance
- **Sí:** migración `tal/000N` con las tres tablas (número al integrar); `GET`, `POST`, `PUT` de `/tal/tecnicos` y `/tal/bahias`; `POST` y `GET /tal/ordenes/{id}/asignaciones`; `POST …/asignaciones/{asignacionId}/retirar` (solo `apoyo`); fila 2 por `CambiarEstado` con la condición de aceptación o motivo; `AlcanceDelTecnico` en un solo lugar, aplicado a **todas** las rutas de TAL que ya existan (las de OC-07); eventos `tal.tecnico.registrado|actualizado`, `tal.bahia.registrada|actualizada`, `tal.asignacion.registrada|cerrada`; bitácora general «asignada»; `acciones` `asignar`.
- **No:** actividades, tramos e incidencias (OC-15): el traslado de actividades `pendiente` al nuevo técnico y el 409 `tal.asignacion.actividad_abierta` se agregan allí; la exigencia de responsable con bahía para iniciar trabajo (OC-15); pantallas de técnicos, bahías y asignación (OC-25); tablero y expediente (OC-20).

## Archivos reservados
`src/backend/Modulos/Taller/**`, `Pruebas/Integracion/Taller/**`, `Pruebas/Unitarias/Taller/**`, `database/migrations/tal/000N_*` (una) y esta ficha. Nada de otro módulo; si una prueba de arquitectura pide tocar un compartido (por ejemplo, la declaración de tablas), se detiene y avisa.

## Criterios comprobables
1. Técnicos: usuario inexistente o inactivo → 422 `tal.tecnico.usuario_no_valido`; el mismo usuario dos veces en la sucursal → 409 `tal.tecnico.ya_registrado`; desactivar con asignación vigente → 422 `tal.tecnico.con_trabajo_abierto` con los folios; un técnico inactivo no se puede asignar (422 `tal.tecnico.inactivo`) y no aparece con `?activo=true` (CP-TAL-53).
2. Bahías: código repetido en la sucursal → 409 `tal.bahia.codigo_repetido`; desactivar una ocupada → 422 `tal.bahia.ocupada`; `ocupadaPor` lista las órdenes con asignación vigente en ella; bahía inactiva → 422 `tal.bahia.inactiva` al asignar.
3. Asignar `diagnostico` a una orden `recibida` con firma o con motivo de falta → 201 y la orden pasa a `en_diagnostico` (dos renglones en `tal_orden_evento` si cambia el estado); sin firma ni motivo → 422 `tal.recepcion.sin_aceptacion` y la orden sigue `recibida`.
4. Reasignar el mismo papel: sin `motivoCambio` → 422 `tal.asignacion.motivo_requerido`; con él, la anterior queda con `hasta` y la nueva vigente; reasignar el diagnóstico no cambia el estado.
5. Concurrencia: dos asignaciones simultáneas del papel `responsable` a la misma orden sin `motivoCambio` → queda una sola vigente; la segunda, serializada por el bloqueo de la orden, ve la primera y recibe 422 `tal.asignacion.motivo_requerido` (nunca un 500 ni dos vigentes).
6. Bahía ocupada o de otro tipo de unidad → 201 con `advertencias` `tal.bahia.ocupada` o `tal.bahia.tipo_unidad`; no detiene.
7. Estados: asignar en `entregada` o `cancelada` → 409 `tal.orden.estado_no_admitido` con `estado` (por escenario que lleve la orden a ese estado sin escribir en la base por fuera; si en T1 no hay ruta que lo haga, el caso se marca para T2 y se anota en el reporte, no se simula).
8. `retirar` cierra una asignación `apoyo`; sobre `responsable` o `diagnostico` se rechaza sin cambiar nada (la especificación no fija el código: T-g de pendientes).
9. **Alcance del mecánico** (SPEC-TAL-001 §6.1, prueba 8): sin `tal.orden.consultar_todas`, una orden donde no tiene asignación vigente → 404 en detalle, bitácora, recepción, comprobante y fotografía; asignado, la ve sin precios ni totales; al cerrar su asignación, vuelve a 404.
10. Aislamiento: técnico, bahía u orden de otra sucursal → 404 `core.no_existe`.
11. Idempotencia: el mismo `asignacionId` con otra clave → 409 con el registro guardado, sin segunda fila.
12. Eventos y bitácora en la misma transacción; ninguno en una repetición.

## Mutaciones que deben morir (DEC-110: seguridad y concurrencia)
Quitar la regla de alcance del técnico; permitir la fila 2 sin aceptación ni motivo; quitar la llave única de vigencia; no filtrar por sucursal en `ocupadaPor`.

## Pendiente antes de lanzar (ver `pendientes-antes-de-t1.md`)
T-c: `tal_asignacion.actividad_id` tiene llave foránea a `tal_actividad`, que nace en OC-15. T-g: código del rechazo de `retirar` sobre un papel que no es `apoyo`.

## Aprobación del plan
| Responsable técnico | Fecha | Decisión |
|---|---|---|
| | | |
