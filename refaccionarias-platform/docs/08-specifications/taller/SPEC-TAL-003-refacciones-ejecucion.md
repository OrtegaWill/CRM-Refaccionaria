# SPEC-TAL-003 — Refacciones y ejecución del trabajo

| | |
|---|---|
| Módulo | TAL (usa INV por contrato) |
| Entrega | E2 |
| Estado | Borrador — pendiente de aprobación del dueño del producto |
| Depende de | SPEC-TAL-002, SPEC-INV-001 |
| Decisiones | DEC-050 (reserva al autorizar, salida al entregar, sin movimiento al cobrar) |

## 1. Objetivo

Que cada refacción usada en una orden salga del inventario una sola vez, en el momento en que el almacén la entrega al técnico, con referencia a la línea que la autorizó; y que cada trabajo tenga responsable y tiempos registrados.

## 2. Alcance

Incluye: asignación de técnicos y bahía; solicitud de surtido; entrega al técnico; devolución de sobrante; sustitución; espera de refacción; actividades con inicio, pausa y fin; incidencias.

No incluye: compra dirigida y trabajos con terceros (V1); productividad y carga de trabajo (V1); refacciones aportadas por el cliente e insumos generales (FR-TAL-036, pendiente).

## 3. Requisitos, reglas e historias

| Tipo | Identificadores |
|---|---|
| Requisitos | FR-TAL-025 a 027, 030 a 035, 037, 038; FR-INV-006, 019 |
| Reglas | BR-TAL-003, 005, 007, 008, 009, 016, 019; BR-INV-001, 003, 004, 009 |
| Historias | US-TAL-010 a 016, 028, 029 |
| Casos de uso | UC-TAL-05, UC-TAL-06, UC-TAL-07 |
| Criterios de aceptación | AC-TAL-06 a 09, AC-TAL-13; CP-TAL-61 a 68 |

## 4. Entidades y modelo de datos

Propias: `tal_tecnico`, `tal_bahia`, `tal_asignacion`, `tal_actividad`, `tal_entrega_refaccion`. Modifica: `tal_orden_linea.cantidad_consumida`, `tal_orden.estado`. De INV, por contrato: `inv_reserva`, `inv_movimiento`, `inv_saldo`. Columnas en `05-data-model/diccionario-datos.md` §15 y §17.

Columnas de las tablas no detalladas en el diccionario:

| Tabla | Columnas propias |
|---|---|
| `tal_tecnico` | `usuario_id`, `especialidades` (texto), `activo` |
| `tal_bahia` | `codigo`, `nombre`, `tipos_unidad` (lista), `activa` |
| `tal_asignacion` | `orden_id`, `actividad_id` (opcional), `tecnico_id`, `bahia_id` (opcional), `papel`, `desde`, `hasta`, `motivo_cambio` |
| `tal_actividad` | `orden_id`, `orden_linea_id` (opcional), `descripcion`, `tecnico_id`, `estado`, `inicio`, `fin`, `minutos_reales`, `observaciones`, `es_incidencia` |

## 5. Contratos

### 5.1 API (detalle en `04-architecture/catalogo-api.md` §6)

| Operación | Ruta | Permiso |
|---|---|---|
| Asignar técnico y bahía | `POST /tal/ordenes/{id}/asignaciones` | `tal.asignacion.administrar` |
| Solicitar surtido | `POST /tal/ordenes/{id}/solicitudes-surtido` | `tal.refaccion.solicitar` |
| Pendientes de surtir (almacén) | `GET /tal/surtido-pendiente` | `tal.refaccion.entregar` |
| Entregar al técnico | `POST /tal/ordenes/{id}/lineas/{lineaId}/entregas` | `tal.refaccion.entregar` |
| Devolver sobrante | `POST /tal/ordenes/{id}/lineas/{lineaId}/devoluciones` | `tal.refaccion.devolver` |
| Sustituir | `POST /tal/ordenes/{id}/lineas/{lineaId}/sustituir` | `tal.presupuesto.elaborar` |
| Actividades | `POST /tal/ordenes/{id}/actividades`; `POST …/{actId}/iniciar`, `/pausar`, `/terminar` | `tal.actividad.registrar` |

`GET /tal/surtido-pendiente` y `POST …/solicitudes-surtido` se agregan al catálogo de API con esta especificación.

### 5.2 Contrato interno que TAL usa de INV

| Operación de INV | Entrada | Efecto |
|---|---|---|
| Consumir reserva con salida | origen (`tal.orden_linea`, orden, línea), almacén, cantidad, tipo `salida_consumo_orden`, clave | Movimiento de salida; reserva consumida; saldo actualizado |
| Entrada por devolución | origen, movimiento que se compensa, cantidad, tipo `entrada_devolucion_taller`, clave | Movimiento de entrada; saldo actualizado |
| Reservar | origen, concepto, almacén, cantidad | Reserva activa, total o parcial según disponible |
| Liberar reserva | origen | Reserva liberada |

Si INV no está habilitado, TAL usa una implementación nula: no hay reservas ni movimientos y las cantidades consumidas se registran solo en la orden.

## 6. Flujos

### 6.1 Entrega al técnico

```mermaid
sequenceDiagram
    participant A as Almacenista
    participant T as TAL
    participant I as INV
    A->>T: Entregar cantidad de la línea al técnico (con clave de idempotencia)
    T->>T: Valida estado de la orden y de la línea, y que no supere lo autorizado
    T->>I: Consumir reserva con salida (origen: línea de la orden)
    I->>I: Bloquea saldo, registra movimiento, consume reserva
    I-->>T: Identificador del movimiento
    T->>T: Registra la entrega con el movimiento y suma a cantidad consumida
    T-->>A: Entrega registrada
    Note over T,I: Todo en una sola transacción
```

### 6.2 Devolución, sustitución y espera

- **Devolución**: valida que no supere lo entregado neto; INV registra la entrada referida a la salida; TAL resta de la cantidad consumida.
- **Sustitución**: si ya hubo entrega, primero devolución; la línea original pasa a cancelada con motivo "sustituida"; se crea una línea nueva. Si el concepto nuevo es equivalente registrado en `cat_equivalencia` y su precio es igual o menor, hereda la autorización; en otro caso queda como propuesta dentro de un presupuesto complementario (SPEC-TAL-002).
- **Espera**: si al autorizar o al entregar no hay disponible, la orden pasa a En espera de refacción. Al publicarse un movimiento de entrada del concepto, TAL intenta completar la reserva; si lo logra y no quedan líneas sin surtir, regresa la orden a En proceso y avisa al asesor.

### 6.3 Actividades

Estados: pendiente → en curso ⇄ pausada → terminada; o cancelada con motivo. `minutos_reales` suma los tramos en curso. La primera actividad iniciada pasa la orden de Autorizada a En proceso.

## 7. Validaciones

| Validación | Regla | Respuesta |
|---|---|---|
| La orden está Autorizada, En proceso o En espera de refacción | BR-TAL-002 | 409 |
| La línea es de tipo refacción y está autorizada | BR-TAL-003 | 422 `BR-TAL-003` |
| entregado − devuelto + cantidad ≤ autorizado | BR-TAL-008 | 422 `BR-TAL-008` |
| Hay existencia en el almacén | BR-INV-006 | 422 `BR-INV-006` |
| Devolución ≤ entregado neto | BR-TAL-009 | 422 `BR-TAL-009` |
| El técnico está activo | — | 422 |
| El técnico que registra una actividad está asignado a la orden | Permiso "solo lo propio" | 404 |
| Bahía ocupada por otra orden en proceso | BR-TAL-016 | Advertencia en E2; no bloquea |

## 8. Excepciones y recuperación

| Situación | Tratamiento |
|---|---|
| La misma entrega llega dos veces | Misma clave: se devuelve la entrega registrada. Además, la llave única del movimiento por origen, línea y tipo lo impide en la base |
| Varias entregas parciales de una misma línea | Cada entrega es una línea de origen distinta para INV: el identificador de origen de línea es el de la **entrega**, no el de la línea de la orden; la línea de la orden viaja como dato adicional. Así la llave única no impide entregas parciales legítimas |
| Falla después de registrar el movimiento y antes de registrar la entrega | No puede ocurrir: es una sola transacción |
| Entrega capturada por error | Devolución referida; nunca edición |
| El técnico deja la empresa con actividades abiertas | El jefe de taller reasigna; queda registrado |

La segunda fila precisa el uso del ADR-006 y debe reflejarse en la especificación SPEC-INV-001 §5.

## 9. Seguridad

- El mecánico solo ve y registra en órdenes donde tiene asignación vigente, y no ve precios.
- El almacenista entrega; no modifica líneas ni precios.
- Entregas y devoluciones quedan en la bitácora de la orden y en la bitácora general con usuario y terminal.

## 10. Pruebas

| Nivel | Casos |
|---|---|
| Unitarias | Cálculo de cantidad consumida; reglas de sustitución; estados de la actividad; minutos reales |
| Integración | Entrega con reserva; entrega parcial; devolución; exceso rechazado; repetición con la misma clave; cien entregas concurrentes de la misma línea respetan lo autorizado; espera y salida de espera; operación con INV deshabilitado |
| Aceptación | AC-TAL-06, 07, 08, 09, 13 |
| Seguridad | Mecánico no asignado; almacenista de otra sucursal |

## 11. Plan técnico

Rutas relativas a `src/backend/Modulos/Taller/` y `src/frontend/bibliotecas/taller/`. Es una guía para el plan de la iteración; los nombres definitivos los fija el coordinador.

| Elemento | A crear |
|---|---|
| Entidades | `Tecnico`, `Bahia`, `Asignacion`, `Actividad`, `EntregaRefaccion`; métodos en `OrdenLinea`: `RegistrarEntrega`, `RegistrarDevolucion`, `Sustituir` |
| Contratos de entrada y salida | `AsignarTecnicoPeticion`, `EntregarRefaccionPeticion`, `EntregaRefaccionRespuesta`, `DevolverRefaccionPeticion`, `SustituirLineaPeticion`, `ActividadPeticion`, `SurtidoPendienteElemento` |
| Casos de uso | `AsignarTecnico`, `SolicitarSurtido`, `EntregarRefaccion`, `DevolverRefaccion`, `SustituirLinea`, `IniciarActividad`, `PausarActividad`, `TerminarActividad`, `ReanudarOrdenAlLlegarRefaccion` (manejador de evento) |
| Acceso a datos | Repositorios de orden (agregado con líneas), técnicos, bahías, actividades |
| Contrato usado | `Inventarios.Contratos.IMovimientosPorDocumento`, `IReservas`; implementación nula en TAL para cuando INV no está |
| Controladores | `AsignacionesController`, `RefaccionesOrdenController`, `ActividadesController` |
| Migraciones | `tal_tecnico`, `tal_bahia`, `tal_asignacion`, `tal_actividad`, `tal_entrega_refaccion`; índices del modelo físico §5 |
| Permisos | Los de la sección 5.1, como migración de datos |
| Interfaz | Pantalla de surtido para el almacén; panel de refacciones de la orden con las cuatro cantidades; lista de actividades del mecánico apta para tableta; diálogo de asignación |
| Pruebas | Las de la sección 10 |

Modifica: `Inventarios.Contratos` (operaciones por documento, si SPEC-INV-001 no las incluyó); menú y rutas del taller.

Orden de implementación: 1) catálogos de técnico y bahía; 2) asignación; 3) contrato con INV e implementación nula; 4) entrega; 5) devolución; 6) espera y reanudación; 7) sustitución; 8) actividades; 9) interfaz; 10) pruebas de concurrencia.

## 12. Preguntas abiertas

1. ¿El taller surte del almacén de venta o de uno propio? (Parámetro previsto; pregunta 3 al negocio.)
2. ¿Se permite entregar antes de la autorización en algún caso? La especificación lo impide.
3. Tratamiento de insumos generales y piezas del cliente (FR-TAL-036).

## 13. Aprobación

| Aprobador | Fecha | Decisión |
|---|---|---|
| Dueño del producto | Pendiente | Pendiente |
