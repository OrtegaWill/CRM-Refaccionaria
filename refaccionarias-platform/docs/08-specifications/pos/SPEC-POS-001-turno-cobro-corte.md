# SPEC-POS-001 — Cajas, turnos, cobro y corte

| | |
|---|---|
| Módulo | POS |
| Entrega | E1 |
| Estado | Borrador — pendiente de aprobación del dueño del producto |
| Depende de | SPEC-CORE-002, SPEC-SYN-001, SPEC-VEN-001 |
| Decisiones | ADR-011; supuesto DEC-053 |

## 1. Objetivo

Cobrar rápido cualquier documento y cuadrar el dinero de cada turno.

## 2. Alcance

Incluye: Cajas; turnos con fondo; cobro con varias formas de pago; comprobante e impresión; movimientos de efectivo; arqueo; corte con diferencias; reapertura; pendientes de cobro; atajos.

No incluye: Integración con terminal bancaria (se captura la referencia); tesorería y conciliación (V1).

## 3. Requisitos, reglas e historias

| Tipo | Identificadores |
|---|---|
| Requisitos | FR-POS-001, 004 a 012 |
| Reglas | BR-POS-001 a 005 |
| Historias | US-POS-001 a 007 |
| Casos de uso | UC-POS-01, 02, 03 |
| Criterios de aceptación | AC-POS-01, 02, 03; AC-TAL-10; CP-POS-50 a 55 |

## 4. Entidades y modelo de datos

`pos_caja`, `pos_turno`, `pos_pago`, `pos_movimiento_caja`, `pos_corte`. Diccionario de datos §10. Responsabilidad de cada tabla en `05-data-model/catalogo-tablas.md`; convenciones en `05-data-model/modelo-fisico.md`.

## 5. Contratos de API

Convenciones en `04-architecture/catalogo-api.md` §1.

| Operación | Ruta | Permiso |
|---|---|---|
| Cajas | `GET`, `POST`, `PUT /pos/cajas` | `core.sucursal.administrar` |
| Turnos | `POST /pos/turnos`; `GET /pos/turnos/actual`; `POST /{id}/movimientos`, `/arqueo`, `/corte`, `/reabrir` | `pos.turno.abrir`, `pos.movimiento.registrar`, `pos.corte.realizar`, `pos.turno.reabrir` |
| Pendientes de cobro | `GET /pos/pendientes-cobro` | `pos.cobro.registrar` |
| Venta de mostrador con cobro | `POST /pos/ventas` (líneas, cliente y pagos) | `ven.venta.crear` y `pos.cobro.registrar` |
| Cobros de documentos ya confirmados | `POST /pos/cobros` (documento y pagos) | `pos.cobro.registrar` |
| Reembolsos por cancelación o devolución | `POST /pos/reembolsos` (orquesta a VEN; SPEC-VEN-003) | `pos.cobro.registrar` más autorización |
| Comprobante | `GET /pos/comprobantes/{documentoId}?copia=` | `pos.cobro.registrar` |

## 6. Flujos

1. Apertura: caja, fondo inicial; un turno abierto por caja.
2. Venta de mostrador con cobro: POS orquesta. En una sola transacción valida el turno, pide a VEN confirmar el documento (`Ventas.Contratos.IConfirmacionVentas`), registra los pagos y le informa a VEN el importe pagado (`IPagosDeDocumento`). POS depende de VEN; VEN no conoce a POS (diagrama en SPEC-VEN-001 §7).
3. Cobro de documentos ya confirmados (órdenes de servicio, abonos, anticipos, ventas pendientes de cobro): registra los pagos en el turno e informa al módulo dueño del documento por su contrato.
4. Efectivo esperado = fondo + cobros en efectivo − cambio − devoluciones en efectivo + entradas − retiros.
5. Corte: el cajero declara por forma de pago; el sistema compara; sobre la tolerancia requiere autorización; el turno queda cerrado.
6. Comprobante: se genera del documento confirmado con sus copias de datos; la reimpresión lleva la marca de copia.

## 7. Validaciones

- Sin turno abierto no se cobra.
- Pago electrónico con referencia.
- Importe de cada pago mayor que cero; suma no mayor al saldo del documento, salvo efectivo con cambio.
- Retiro no mayor al efectivo esperado.
- Corte con documentos pendientes de cobro capturados por el mismo cajero: advertencia.

## 8. Excepciones y recuperación

- Turno abierto de un día anterior: se avisa y se exige corte antes de cobrar.
- Reapertura: autorización; el corte anterior queda anulado con registro y se hace uno nuevo.
- Falla de impresión: no afecta al cobro.

## 9. Seguridad

El cajero ve y opera solo su turno. Diferencias y reaperturas en bitácora. No se guardan datos de tarjetas.

## 10. Pruebas

Unitarias: efectivo esperado; cambio. Integración: un turno por caja en concurrencia; pago mixto; cobro de documento de otro origen sin inventario; corte con diferencia dentro y fuera de tolerancia; reapertura. Interfaz: venta y cobro solo con teclado. Aceptación: AC-POS-01, 02, 03.

## 11. Plan técnico

| Elemento | Detalle |
|---|---|
| Entidades | `Caja`, `Turno`, `Pago`, `MovimientoCaja`, `Corte` |
| Contratos | Ofrece `Pos.Contratos.ITurnos` (consulta). Usa `Ventas.Contratos.IConfirmacionVentas`, `IPagosDeDocumento`; `Finanzas.Contratos` para abonos (opcional) |
| Casos de uso | `AbrirTurno`, `ConfirmarVentaConCobro`, `RegistrarCobro`, `RegistrarMovimientoCaja`, `HacerArqueo`, `CerrarTurno`, `ReabrirTurno`, `ConsultarPendientesDeCobro`, `GenerarComprobante` |
| Controladores | `CajasController`, `TurnosController`, `CobrosController`, `ComprobantesController` |
| Eventos | `pos.turno.abierto`, `.cerrado`; `pos.pago.registrado`, `.devuelto` |
| Migraciones | Cinco tablas; llave de un turno abierto por caja; formas de pago; parámetro de tolerancia |
| Interfaz | Apertura; diálogo de cobro con atajos; lista de pendientes; movimientos; corte; plantilla de comprobante de 58 y 80 milímetros |
| Orden | 1) cajas y turno; 2) venta de mostrador con cobro sobre los contratos de VEN; 3) comprobante e impresión con el equipo real; 4) movimientos; 5) arqueo y corte; 6) reapertura; 7) pendientes de cobro |

## 12. Preguntas abiertas

1. ¿Vendedor y cajero separados? (DP-08).
2. Formas de pago y tolerancia de diferencias (DP-24).
3. Modelo de impresora y cajón del cliente: probar pronto.

## 13. Aprobación

| Aprobador | Fecha | Decisión |
|---|---|---|
| Dueño del producto | Pendiente | Pendiente |
