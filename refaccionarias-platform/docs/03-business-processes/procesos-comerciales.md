# Procesos comerciales, administrativos y financieros

Fase 2 — 2026-11-29

Reúne los procesos que sostienen la operación comercial sin ser la venta misma: catálogo y precios, clientes y crédito, facturación, finanzas operativas y administración. La venta está en `procesos-ventas.md`.

## 1. Catálogo y precios

```mermaid
flowchart LR
    A[Alta o importación de productos] --> B[Clasificación y códigos]
    B --> C[Vínculo con el catálogo automotriz y aplicaciones]
    C --> D[Costo de referencia o primera compra]
    D --> E[Precio por lista]
    E --> F[Producto vendible]
```

- El catálogo automotriz de referencia se carga por versión completa (BR-AUT-005). Las aplicaciones sin revisión humana se muestran con la marca "verificar".
- Un cambio de precio crea una versión con vigencia y solo afecta documentos nuevos (BR-CAT-002).
- Estado: CONFIRMADO [D-02 §3.1–3.2, §3.9; D-06].
- Riesgo operativo: el catálogo es lo que más puede retrasar la apertura [D-02 §14.8]. El cliente de validación tiene 389 productos sin precios [D-06 §6]; cargar precios es tarea del cliente y condición para iniciar E1.

## 2. Clientes y crédito

1. Alta del cliente con datos mínimos en mostrador o completa en administración, con verificación de duplicados.
2. Asignación de lista de precios y descuento por un usuario con permiso.
3. Solicitud de crédito: el administrativo asigna límite y plazo.
4. Cada venta a crédito valida el disponible en toda la empresa.
5. El sistema bloquea por saldo vencido; el desbloqueo es por pago o por autorización.

Estado: CONFIRMADO [D-01 §7.7, §7.9; D-02 §3.10]. La entidad común cliente–proveedor es PROPUESTA (BR-TER-001).

## 3. Facturación (México)

```mermaid
flowchart TD
    A[Venta confirmada] --> B{¿El cliente pide factura y tiene datos válidos?}
    B -- Sí --> C[Factura individual]
    B -- No --> D[Venta pendiente de factura global]
    C --> E{¿Hay conexión con el PAC?}
    E -- Sí --> F[Timbrado: PDF y XML]
    E -- No --> G[Cola de timbrado]
    G --> F
    D --> H[Factura global del periodo]
    F --> I{¿Devolución posterior?}
    I -- Sí --> J[Nota de crédito relacionada]
```

Reglas: BR-FIS-001 a BR-FIS-005. Estado: CONFIRMADO [D-07]. Pendiente: PAC (DP-15) y validación del contador.

## 4. Finanzas operativas

| Proceso | Disparador → resultado | Entrega | Estado |
|---|---|---|---|
| Cobranza | Documento por cobrar → abonos aplicados → saldo en cero | E1 abonos; V1 gestión | CONFIRMADO |
| Saldos a favor | Devolución → saldo aplicable a compras futuras | E1 | CONFIRMADO |
| Anticipos | Dinero recibido antes de la venta → aplicado o devuelto | E2 | PROPUESTO |
| Cuentas por pagar | Compra recibida → documento por pagar → pago | V1 | CONFIRMADO [D-01 §7.9] |
| Tesorería | Cortes y depósitos → efectivo y bancos registrados | V1 | CONFIRMADO [D-01 §7.11] |
| Conciliación | Pagos electrónicos y depósitos contra lo registrado | V1 | CONFIRMADO |

El sistema no lleva contabilidad. Los saldos de clientes y proveedores se derivan de sus movimientos (BR-FIN-004), lo que deja lista la información para un módulo contable futuro.

## 5. Administración

| Proceso | Pasos | Estado |
|---|---|---|
| Puesta en marcha de una sucursal | Alta de sucursal, almacenes, cajas, series de folios, usuarios y terminales; carga de catálogo, precios y existencias iniciales; prueba de respaldo | CONFIRMADO [D-02 §7.1] |
| Existencias iniciales | Conteo inicial capturado como entrada de apertura con documento propio | PROPUESTO; las fuentes no lo describen |
| Alta y baja de personal | Usuario, roles con alcance, terminales permitidas; al salir, bloqueo inmediato | CONFIRMADO |
| Autorización de excepciones | Solicitud, autorizador distinto, registro | CONFIRMADO; la separación de personas es PROPUESTA |
| Respaldo y restauración | Programado; verificación; prueba periódica | CONFIRMADO; cifras PENDIENTES (DP-23) |
| Actualización de versión | Respaldo, actualización, migraciones, verificación | PROPUESTO |

## 6. Carga inicial de datos

Las fuentes mencionan plantillas de captura que no están en el repositorio (X-08). Datos que el cliente debe entregar antes de E1: productos con precios, clientes con condiciones, proveedores, existencias por almacén, saldos de clientes a crédito, usuarios y roles, datos del emisor fiscal. Antes de E2: servicios con precio y precio mínimo, técnicos, bahías, listas de verificación y unidades de clientes recurrentes.
