# SPEC-COM-001 — Compra directa, recepción y devolución a proveedor

| | |
|---|---|
| Módulo | COM |
| Entrega | E1 |
| Estado | Borrador — pendiente de aprobación del dueño del producto |
| Depende de | SPEC-TER-001, SPEC-CAT-001, SPEC-INV-001 |
| Decisiones | Supuesto DEC-048 |

## 1. Objetivo

Que entre al inventario lo que realmente llegó, a su costo, con referencia al proveedor y a su documento.

## 2. Alcance

Incluye: Productos por proveedor; compra directa; recepción total o parcial con diferencias; devolución a proveedor; historial de costo por proveedor.

No incluye: Requisiciones, cotizaciones de proveedor, órdenes con autorización, costos adicionales, compra centralizada y dirigida, cuentas por pagar (V1).

## 3. Requisitos, reglas e historias

| Tipo | Identificadores |
|---|---|
| Requisitos | FR-COM-001 a 004, 010 |
| Reglas | BR-COM-002, 003, 005; BR-INV-003, 008 |
| Historias | US-COM-001 a 003 |
| Casos de uso | UC-COM-01, 02 |
| Criterios de aceptación | AC-COM-01; AC-INV-09; CP-COM-50, 51 |

## 4. Entidades y modelo de datos

`com_producto_proveedor`, `com_costo_historial`, `com_compra`, `com_compra_linea`, `com_recepcion`, `com_recepcion_linea`, `com_devolucion`, `com_devolucion_linea`. Responsabilidad de cada tabla en `05-data-model/catalogo-tablas.md`; convenciones en `05-data-model/modelo-fisico.md`.

## 5. Contratos de API

Convenciones en `04-architecture/catalogo-api.md` §1.

| Operación | Ruta | Permiso |
|---|---|---|
| Productos por proveedor | `GET`, `POST`, `PUT /com/productos-proveedor` | `com.compra.registrar` |
| Compras | `POST`, `GET`, `PUT /com/compras`; `POST /{id}/cancelar` | `com.compra.registrar` |
| Recepciones | `POST`, `GET /com/compras/{id}/recepciones` | `com.recepcion.registrar` |
| Devoluciones | `POST`, `GET /com/devoluciones` | `com.devolucion.registrar` |

## 6. Flujos

1. Compra: proveedor, documento del proveedor, líneas con cantidad y costo; estado registrada.
2. Recepción: por línea, cantidad recibida y cantidad dañada; en una transacción: se guarda la recepción, INV registra una entrada por cada línea (origen: línea de recepción) al costo de la compra, se actualiza el historial de costo y el estado de la compra.
3. Lo dañado no entra al almacén vendible: va al almacén no vendible o queda solo como diferencia, según parámetro.
4. Devolución: referida a una recepción; INV registra la salida por devolución a proveedor; queda un saldo a favor informativo hasta que exista cuentas por pagar.

## 7. Validaciones

- Proveedor activo y no bloqueado para compras.
- Documento del proveedor único por proveedor.
- Recibido acumulado no mayor a lo comprado, salvo autorización (BR-COM-002).
- Devuelto acumulado no mayor a lo recibido ni a la existencia (BR-COM-003).
- Costo no negativo.

## 8. Excepciones y recuperación

- Recepción con error de captura: movimiento compensatorio referenciado y recepción correctiva; nunca edición.
- Producto que no está en el catálogo: alta desde la compra con permiso de catálogo.
- Compra cancelada: solo si no tiene recepciones.

## 9. Seguridad

Costos visibles con `cat.costo.consultar`. Recibir de más requiere autorización de otra persona.

## 10. Pruebas

Integración: recepción total; parcial con pendiente; de más con y sin autorización; dañados; costo promedio tras dos recepciones a distinto costo; devolución limitada; idempotencia de la recepción. Aceptación: AC-COM-01, AC-INV-09.

## 11. Plan técnico

| Elemento | Detalle |
|---|---|
| Entidades | `ProductoProveedor`, `Compra`, `CompraLinea`, `Recepcion`, `RecepcionLinea`, `DevolucionProveedor`, `CostoHistorial` |
| Casos de uso | `RegistrarCompra`, `RecibirCompra`, `DevolverAProveedor`, `CancelarCompra`, `ConsultarPendientesDeRecibir` |
| Contratos usados | `Inventarios.Contratos.IMovimientosPorDocumento`; `Terceros.Contratos.ITerceros`; `Core.Contratos.IFolios`, `IAutorizaciones` |
| Controladores | `ProductosProveedorController`, `ComprasController`, `RecepcionesController`, `DevolucionesProveedorController` |
| Eventos | `com.compra.registrada`, `com.recepcion.registrada`, `com.devolucion.registrada` |
| Migraciones | Las ocho tablas; series; permisos; parámetro de tolerancia |
| Interfaz | Captura de compra; recepción contra compra apta para tableta; devolución; pendientes de recibir |
| Orden | 1) productos por proveedor; 2) compra; 3) recepción con INV; 4) historial de costo; 5) devolución |

## 12. Preguntas abiertas

1. ¿El cliente de validación compra con orden previa o registra la compra al llegar la mercancía?
2. Tratamiento de dañados: almacén no vendible o solo diferencia.

## 13. Aprobación

| Aprobador | Fecha | Decisión |
|---|---|---|
| Dueño del producto | Pendiente | Pendiente |
