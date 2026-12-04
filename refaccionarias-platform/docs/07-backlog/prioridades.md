# Priorización

Fase 4 — 2026-11-29 — Estado: PROPUESTO. La prioridad es una decisión del dueño del producto; lo que sigue es la recomendación del análisis.

## 1. Dos niveles de priorización

1. **Entrega** (E1, E2, V1, V2, FUT): cuándo entra una capacidad. Está en la columna Entrega de cada requisito.
2. **MoSCoW dentro de la entrega**: qué tan negociable es dentro de ella.

| Clave | Significado dentro de una entrega |
|---|---|
| M — Debe | Sin esto la entrega no valida su flujo o rompe una regla confirmada |
| S — Debería | Aporta mucho y tiene alternativa temporal manual |
| C — Podría | Conveniente; se hace si hay holgura |
| W — No esta vez | Decidido para una entrega posterior |

## 2. Criterios

1. ¿Es un paso del flujo que la entrega debe validar [D-15 §8]?
2. ¿Sostiene una regla confirmada de integridad (inventario, folios, dinero, fiscal)?
3. ¿Otra historia M depende de ella?
4. ¿Evita una migración costosa después?
5. ¿Hay alternativa manual aceptable por unas semanas?

## 3. Entrega 1 — flujo comercial

Flujo a validar: consultar productos → consultar existencias → cotizar → reservar cuando corresponda → vender → cobrar → actualizar inventario → registrar movimientos financieros → actualizar el historial del cliente.

| Prioridad | Historias | Puntos |
|---|---|---|
| M | 53 | 272 |
| S | 21 | 73 |
| C | 1 | 5 |
| **Total** | **75** | **350** |

**Debe (M):** toda EP-CORE-01 y EP-CORE-02; identidad global, idempotencia y respaldo; terminales autorizadas y bandeja de salida; alta de terceros con condiciones; catálogo, importación, búsqueda y precios; catálogo automotriz, compatibilidad, búsqueda y ficha; movimientos, saldos, existencias de apertura, reservas, kardex, costo; conteo y ajustes; compra con recepción; precio y descuento, captura, confirmación atómica y excepciones; cancelación y devolución; turno, cobro, comprobante, movimientos y corte; toda la facturación; reportes de ventas e inventario.

**Debería (S):** adjuntos; indicador de conexión; vista única del cliente; registro de la unidad; margen mínimo; traspasos entre almacenes; mínimos, máximos y resurtido; costos por proveedor; devolución a proveedor; venta en espera; venta a crédito, crédito y abonos; cotización y conversión; atajos; seguimiento CRM; reportes de caja, cartera y márgenes.

**Podría (C):** existencia negativa controlada.

Observaciones:

- La **cotización** queda como S aunque es un paso del flujo de D-15: la venta puede validarse sin ella y la propuesta comercial vigente la ubicaba en una fase posterior [D-03 §7]. Si el dueño del producto la considera indispensable para aceptar E1, pasa a M sin afectar el diseño.
- "Reservar mercancía cuando corresponda": la capacidad de reserva es M (la necesita el modelo y después el taller); su uso desde el mostrador (apartados) es V1.
- El **crédito** queda como S por la contradicción entre fuentes sobre si pertenece a la primera fase comercial (C-13, DEC-046).
- La **facturación** es M pero está bloqueada por el PAC. Si el PAC no se define a tiempo, E1 puede aceptarse en dos partes: operación, y después fiscal.

## 4. Entrega 2 — taller

Flujo a validar: los dieciocho pasos de D-15 §8, del registro del cliente a la trazabilidad completa.

| Prioridad | Historias | Puntos |
|---|---|---|
| M | 31 | 153 |
| S | 9 | 33 |
| **Total** | **40** | **186** |

**Debe (M):** registrar unidad, expediente, recepción, orden; catálogos del taller; diagnóstico; presupuesto, presentación, autorización total, parcial y rechazo; trabajo adicional; asignación y programación; solicitud, entrega, consumo y devolución de refacciones; espera de refacción; actividades; pruebas y control de calidad; cierre con documento comercial; entrega; garantía; cancelación; historial; tablero; anticipos; documento de venta de otro origen; cobro de la orden; unidades pesadas.

**Debería (S):** citas; uso en tableta; anticipo de la orden; sustitución; cambio de propietario; conceptos comerciales; factura de la orden; seguimiento de presupuestos; indicadores básicos.

Observaciones:

- Las **citas** son S: el flujo de D-15 dice "registrar una cita **o** recepción", y un taller puede validar el flujo recibiendo sin cita. La pregunta 9 al negocio sigue abierta.
- **Unidades pesadas** es M por el perfil del cliente de validación, pero su contenido está pendiente (DP-08).

## 5. Primera versión comercial y posteriores

| Entrega | Historias | Puntos | Contenido |
|---|---|---|---|
| V1 | 36 | 213 | Sincronización y consola central; traspasos y existencia entre sucursales; compras completas; cuentas por pagar y tesorería; pedidos y apartados; descuentos completos; CRM comercial; agenda con capacidad; aprobación remota; reclamaciones de garantía; comisiones; servicio preventivo; bandeja de avisos; indicadores completos; consolidado |
| V2 | 6 | 42 | Precios por sucursal; flotillas; lotes y series; operación sin servidor de sucursal; evaluación de proveedores; catálogo de fallas |
| FUT | — | — | Contabilidad, nómina, canales en línea, mensajería y asistentes, aplicación nativa, catálogo licenciado, partes usadas, analítica avanzada |

Orden recomendado dentro de V1: (1) sincronización y consola, porque habilita lo demás; (2) compras completas y cuentas por pagar; (3) taller: garantías, agenda y aprobación remota; (4) CRM comercial; (5) consolidado.

## 6. Lo que decide el dueño del producto

| Decisión | Efecto |
|---|---|
| Cotización: ¿M o S en E1? | 8 puntos pasan a obligatorios |
| Crédito: ¿dentro de E1? | 13 puntos |
| ¿E1 puede aceptarse sin lo fiscal si el PAC se retrasa? | Desbloquea la aceptación de 322 puntos |
| Citas: ¿M en E2? | 5 puntos |
| Orden de V1 | Según qué pida primero el mercado: más sucursales o más taller |
