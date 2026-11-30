# SPEC-VEN-003 — Cancelaciones, devoluciones, anticipos y documentos de otros orígenes

| | |
|---|---|
| Módulo | VEN |
| Entrega | E1 (cancelación y devolución); E2 (anticipos y documentos de otro origen) |
| Estado | Borrador — pendiente de aprobación del dueño del producto |
| Depende de | SPEC-VEN-001, SPEC-POS-001, SPEC-FIN-001 |
| Decisiones | ADR-007; supuestos DEC-050, DEC-051 |

## 1. Objetivo

Corregir ventas sin borrar nada, manejar dinero adelantado sin llamarlo venta, y permitir que otro módulo genere un documento de venta sin duplicar inventario.

## 2. Alcance

Incluye: Cancelación con reversa; devolución total o parcial y cambio; saldo a favor; anticipos (recibir, aplicar, devolver); creación de documentos por cuenta de otro módulo con líneas surtidas por origen; evento de documento pagado.

No incluye: Pedidos y apartados (V1); nota de crédito fiscal (SPEC-FIS-001).

## 3. Requisitos, reglas e historias

| Tipo | Identificadores |
|---|---|
| Requisitos | FR-VEN-009, 010, 013, 014, 015; FR-FIN-011, 012 |
| Reglas | BR-VEN-009 a 013; BR-CORE-005; BR-TAL-012 |
| Historias | US-VEN-009 a 012 |
| Casos de uso | UC-VEN-04, 05, 07 |
| Criterios de aceptación | AC-VEN-08, 09, 10; CP-VEN-52, 53 |

## 4. Entidades y modelo de datos

`ven_cancelacion`, `ven_devolucion`, `ven_devolucion_linea`, `ven_anticipo`, `ven_anticipo_aplicacion`; agrega a `ven_documento`: `origen_tipo`, `origen_id`, `clase`; a la línea: `surtida_por_origen`, `origen_linea_id`, `cantidad_devuelta`. Responsabilidad de cada tabla en `05-data-model/catalogo-tablas.md`; convenciones en `05-data-model/modelo-fisico.md`.

## 5. Contratos de API

Convenciones en `04-architecture/catalogo-api.md` §1.

| Operación | Ruta | Permiso |
|---|---|---|
| Cancelar sin reembolso (documento sin pagos o a crédito) | `POST /ven/documentos/{id}/cancelar` | `ven.venta.cancelar` más autorización |
| Cancelar o devolver con reembolso en caja | `POST /pos/reembolsos` (documento, motivo, líneas si es devolución) | `pos.cobro.registrar` más la autorización de la cancelación o devolución |
| Devoluciones | `POST`, `GET /ven/devoluciones` | `ven.devolucion.registrar` más autorización |
| Anticipos | `POST`, `GET /ven/anticipos`; `POST /{id}/devolver` | `ven.anticipo.recibir` |

## 6. Flujos

1. Cancelación: autorización; VEN pide a INV compensar cada salida (salvo líneas surtidas por origen) y a FIN cancelar el documento por cobrar; el documento queda cancelado con su folio. Si hay dinero que devolver, la operación entra por la caja: POS abre la transacción, llama a VEN para cancelar y registra la devolución de los pagos en el turno actual. VEN nunca llama a POS.
2. Devolución: por folio; valida plazo y cantidades; autorización; por línea se indica si la mercancía reingresa y a qué almacén; resolución: saldo a favor en FIN, o reembolso; el reembolso lo registra POS como pago negativo en el turno, orquestando la devolución igual que en la cancelación.
3. Anticipo: se recibe en caja como pago ligado a un cliente y a un origen (tipo e identificador); al crear o cobrar un documento del mismo origen o cliente, se aplica; el saldo no aplicado puede devolverse con autorización.
4. Documento por cuenta de otro módulo: contrato `IDocumentosPorOrigen` descrito en SPEC-TAL-004 §5.2; el documento nace confirmado y pendiente de cobro; aparece en los pendientes de la caja.
5. Documento pagado: cuando el saldo por pagar llega a cero, o se cubre con crédito, se publica `ven.documento.pagado`.

## 7. Validaciones

- Documento confirmado para cancelar o devolver.
- Devuelto acumulado no mayor a lo vendido (BR-VEN-013).
- Plazo de devolución según parámetro; fuera de plazo, autorización de nivel superior.
- Aplicación de anticipo no mayor a su saldo ni al saldo del documento.
- Un solo documento principal vigente por origen (BR-TAL-012).
- Venta facturada: la cancelación exige resolver antes lo fiscal.

## 8. Excepciones y recuperación

- Turno original cerrado: el reembolso se registra en el turno actual de quien atiende.
- Devolución de una línea surtida por origen: no reingresa inventario desde ventas; el reingreso físico, si existe, lo registra el módulo de origen.
- Creación repetida del documento de un origen: se devuelve el existente.

## 9. Seguridad

Cancelación, devolución y devolución de anticipo exigen autorización de otra persona. Todo queda en bitácora con motivo.

## 10. Pruebas

Integración: cancelación con reversa completa; devolución parcial con reingreso y sin reingreso; saldo a favor aplicado; anticipo aplicado parcial y devuelto; documento por origen sin movimientos de inventario; documento por origen repetido. Aceptación: AC-VEN-08, 09, 10.

## 11. Plan técnico

| Elemento | Detalle |
|---|---|
| Entidades | `Cancelacion`, `Devolucion`, `DevolucionLinea`, `Anticipo`, `AplicacionAnticipo`; cambios en `DocumentoVenta` y `LineaVenta` |
| Contratos | `Ventas.Contratos.IDocumentosPorOrigen`, `IAnticipos` |
| Casos de uso | `CancelarVenta`, `RegistrarDevolucion`, `RecibirAnticipo`, `AplicarAnticipo`, `DevolverAnticipo`, `CrearDocumentoPorOrigen`, `MarcarDocumentoPagado` |
| Controladores | Acción `cancelar` en `DocumentosVentaController`; `DevolucionesController`; `AnticiposController` |
| Eventos | `ven.documento.cancelado`, `ven.documento.pagado`, `ven.devolucion.registrada`, `ven.anticipo.recibido`, `.aplicado`, `.devuelto` |
| Migraciones | Cinco tablas y las columnas indicadas; llave única por origen y clase; parámetro de plazo; motivos |
| Interfaz | Búsqueda de venta por folio; diálogo de devolución por línea; recepción de anticipo; indicador de anticipos disponibles al cobrar |
| Orden | 1) cancelación; 2) devolución con reembolso; 3) saldo a favor; 4) columnas de origen (desde E1); 5) anticipos; 6) documento por origen; 7) evento de pago |

## 12. Preguntas abiertas

1. Política de devoluciones: plazo exacto, condición del producto, eléctricos, forma de reembolso (DP-20).
2. ¿Qué pasa con el anticipo si el cliente desiste? Devolución total, parcial o retención.

## 13. Aprobación

| Aprobador | Fecha | Decisión |
|---|---|---|
| Dueño del producto | Pendiente | Pendiente |
