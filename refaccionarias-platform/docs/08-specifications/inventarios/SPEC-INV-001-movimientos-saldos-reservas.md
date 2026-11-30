# SPEC-INV-001 — Almacenes, movimientos, saldos, reservas y costo

| | |
|---|---|
| Módulo | INV |
| Entrega | E1 |
| Estado | Borrador — pendiente de aprobación del dueño del producto |
| Depende de | SPEC-CORE-001, SPEC-CORE-002, SPEC-CAT-001 |
| Decisiones | ADR-006, ADR-011; supuestos DEC-044, DEC-045 |

## 1. Objetivo

Ser la única fuente de existencia: todo cambio es un movimiento inmutable con documento de origen; el saldo se deriva; nada se duplica.

## 2. Alcance

Incluye: almacenes y ubicaciones; libro de movimientos; saldo; reservas por documento; costo promedio y valuación; kardex; verificación de saldos; existencias de apertura; existencia negativa controlada; el contrato que usan ventas, compras y taller.

No incluye: conteos, ajustes y traspasos (SPEC-INV-002); lotes y series (V2).

## 3. Requisitos, reglas e historias

| Tipo | Identificadores |
|---|---|
| Requisitos | FR-INV-001 a 007, 011, 012, 014, 017, 019 |
| Reglas | BR-INV-001 a 004, 006, 008 a 012 |
| Historias | US-INV-001 a 006, 011 |
| Casos de uso | UC-INV-01, 02, 03, 06 |
| Criterios de aceptación | AC-INV-01 a 06, 09; CP-INV-50 a 52, 54 |

## 4. Entidades

`inv_almacen`, `inv_ubicacion`, `inv_producto_almacen`, `inv_movimiento`, `inv_saldo`, `inv_reserva`, `inv_negativo_pendiente`, `inv_verificacion`. Diccionario de datos §5 a §7.

## 5. Contrato para otros módulos

Estas operaciones no son rutas HTTP. Las llaman VEN, COM y TAL dentro de su propia transacción.

| Operación | Entrada | Resultado | Reglas |
|---|---|---|---|
| Consultar disponible | Concepto, almacén | Existencia, reservado, disponible | BR-INV-004 |
| Registrar entrada | Tipo, origen (tipo, documento, línea), concepto, almacén, cantidad, costo unitario | Movimiento | BR-INV-003, 008, 009 |
| Registrar salida | Tipo, origen, concepto, almacén, cantidad; autorización de negativo opcional | Movimiento con el costo promedio vigente | BR-INV-006, 009 |
| Reservar | Origen, concepto, almacén, cantidad, vigencia opcional; ¿admite parcial? | Reserva con cantidad reservada y pendiente | BR-INV-004, 010 |
| Consumir reserva con salida | Origen de la reserva, origen del movimiento, cantidad, tipo | Movimiento; reserva consumida | BR-INV-009 |
| Liberar reserva | Origen; motivo | Reserva liberada | BR-INV-012 |
| Compensar movimiento | Movimiento original; origen del documento que compensa | Movimiento contrario referenciado | BR-INV-001 |

**Identificador de línea de origen**: es el de la unidad más pequeña que puede producir un movimiento. Para una venta, la línea de venta. Para una recepción, la línea de recepción. Para el taller, la **entrega** (no la línea de la orden), porque una línea puede surtirse en varias entregas (SPEC-TAL-003 §8). La reserva, en cambio, se identifica por la línea de la orden.

## 6. API

| Operación | Ruta | Permiso |
|---|---|---|
| Almacenes y ubicaciones | `GET`, `POST`, `PUT /inv/almacenes`, `/inv/ubicaciones` | `core.sucursal.administrar` |
| Saldos | `GET /inv/saldos?conceptoId=&almacenId=` | `inv.existencia.consultar` |
| Kardex | `GET /inv/movimientos?conceptoId=&almacenId=&desde=&hasta=` | `inv.existencia.consultar` |
| Movimiento manual | `POST /inv/movimientos` | `inv.movimiento.registrar` |
| Existencias de apertura | `POST /inv/aperturas` (archivo o líneas) | `inv.movimiento.registrar` |
| Reservas | `GET /inv/reservas?conceptoId=`; `POST /inv/reservas/{id}/liberar` | `inv.reserva.liberar` |
| Negativos pendientes | `GET /inv/negativos` | `inv.existencia.consultar` |
| Valuación | `GET /inv/valuacion?almacenId=&fecha=` | `cat.costo.consultar` |

## 7. Flujo de una salida

1. Bloquea la fila de saldo del concepto y almacén (varios conceptos: en orden de identificador).
2. Busca un movimiento con el mismo origen, línea y tipo. Si existe, lo devuelve y termina (BR-INV-009).
3. Calcula disponible. Si no alcanza: rechaza con `BR-INV-006`, o, con parámetro encendido y autorización válida, continúa y registra el negativo pendiente.
4. Inserta el movimiento con costo unitario igual al costo promedio vigente y con la existencia resultante.
5. Actualiza el saldo.
6. Publica `inv.movimiento.registrado` en la bandeja de salida.

Entrada: igual, y en el paso 4 recalcula el costo promedio: `(existencia × costo promedio + cantidad × costo de entrada) ÷ (existencia + cantidad)`. Si la existencia previa es cero o negativa, el costo promedio pasa a ser el de la entrada. Una entrada que cubre un negativo pendiente lo regulariza.

## 8. Validaciones

| Validación | Respuesta |
|---|---|
| El concepto maneja existencias | 422 `BR-CAT-005` |
| Almacén activo y de la sucursal de la sesión | 404 |
| Cantidad mayor que cero | 422 |
| Costo no negativo en entradas | 422 |
| Reserva no mayor que el disponible, salvo que admita parcial | 422 `BR-INV-004` |
| Movimiento manual con motivo del catálogo y documento propio | 422 `BR-INV-003` |

## 9. Excepciones y recuperación

| Situación | Tratamiento |
|---|---|
| Solicitud repetida | Devuelve el movimiento existente |
| Dos operaciones sobre el mismo saldo | La segunda espera el bloqueo; al obtenerlo recalcula el disponible |
| Saldo distinto de la suma de movimientos | La verificación diaria lo registra en `inv_verificacion` y avisa; un administrador ejecuta el recálculo del saldo desde los movimientos. Nunca se edita un movimiento |
| Reserva vencida | La tarea programada la libera y publica el evento |
| Restauración de respaldo | La verificación corre antes de reabrir la operación |

## 10. Seguridad

No existe operación para modificar o borrar movimientos; la cuenta de base de datos de la aplicación no tiene esos privilegios sobre `inv_movimiento`. El costo y la valuación exigen `cat.costo.consultar`. La autorización de negativo exige `inv.negativo.autorizar`.

## 11. Pruebas

| Nivel | Casos |
|---|---|
| Unitarias | Costo promedio (incluidos existencia cero y negativa); disponible; estados de la reserva |
| Integración | Idempotencia con 100 repeticiones concurrentes; última pieza con dos transacciones; reserva y consumo; liberación por vencimiento; negativo autorizado y regularización; compensación |
| Propiedad | Para cualquier secuencia aleatoria de operaciones, saldo = suma de movimientos y reservado = suma de reservas activas pendientes |
| Rendimiento | Consulta de existencia en 500 ms o menos con 2 millones de movimientos (NFR-REN-04) |
| Aceptación | AC-INV-01 a 06, 09 |

## 12. Plan técnico

Rutas relativas a `src/backend/Modulos/Inventarios/`.

| Elemento | A crear |
|---|---|
| Entidades | `Almacen`, `Ubicacion`, `ProductoAlmacen`, `Movimiento` (sin métodos de cambio), `Saldo`, `Reserva`, `NegativoPendiente`; tipo `TipoMovimiento` |
| Contratos | `Inventarios.Contratos`: `IExistencias`, `IMovimientosPorDocumento`, `IReservas`; tipo `OrigenDocumento` (tipo, documento, línea) |
| Casos de uso | `RegistrarEntrada`, `RegistrarSalida`, `Reservar`, `ConsumirReserva`, `LiberarReserva`, `CompensarMovimiento`, `CargarApertura`, `VerificarSaldos`, `LiberarReservasVencidas` |
| Acceso a datos | Repositorio de saldo con lectura bloqueante; repositorio de movimientos de solo inserción |
| Controladores | `AlmacenesController`, `SaldosController`, `MovimientosController`, `ReservasController`, `ValuacionController` |
| Tareas programadas | Verificación diaria de saldos; liberación de reservas vencidas |
| Eventos | `inv.movimiento.registrado`, `inv.reserva.creada`, `.consumida`, `.liberada`, `inv.saldo.bajo_minimo` |
| Migraciones | Las ocho tablas; llaves únicas del modelo físico §4; restricciones de verificación; permisos; parámetro de negativo |
| Interfaz | Consulta de existencia; kardex; carga de apertura; lista de reservas; lista de negativos; administración de almacenes |
| Pruebas | Las de la sección 11 |

Orden: 1) almacenes; 2) movimiento y saldo con bloqueo; 3) idempotencia; 4) costo; 5) contrato para otros módulos; 6) reservas; 7) apertura; 8) kardex y valuación; 9) verificación; 10) negativo.

## 13. Preguntas abiertas

1. Método de costeo: se especifica promedio ponderado (DEC-045); confirmar.
2. Venta en negativo: parámetro apagado (DEC-044); confirmar.
3. ¿Un almacén "no vendible" para dañados y devoluciones? La especificación lo prevé como tipo de almacén.

## 14. Aprobación

| Aprobador | Fecha | Decisión |
|---|---|---|
| Dueño del producto | Pendiente | Pendiente |
