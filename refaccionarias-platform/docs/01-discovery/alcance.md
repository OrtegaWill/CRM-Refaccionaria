# Alcance

Fase 1 — 2026-11-29 — Estado: PROPUESTO. Depende de DP-01, DP-02 y de las decisiones del bloque B.

## 1. Alcance del producto completo

Todo lo listado en `requerimientos-existentes.md` (capacidades CAP-001 a CAP-172) más las brechas que el dueño del producto acepte de `analisis-brechas.md` y `analisis-taller.md`. Nada de la línea base queda fuera del producto; solo cambia la entrega en la que aparece.

## 2. Evaluación: ¿un MVP con los dos flujos o dos entregas?

D-15 §8 pide evaluar si el flujo de taller (18 pasos) y el flujo comercial (9 pasos) deben ir juntos.

| Criterio | Un solo MVP | Dos entregas |
|---|---|---|
| Dependencias | El taller necesita clientes, catálogo, inventario, ventas, caja y fiscal funcionando | Se construye en el orden natural de dependencias |
| Tiempo hasta el primer uso real | Largo: nada se usa hasta que todo esté | El mostrador opera antes |
| Compromiso con el cliente | Rompe la Fase 1 pactada | La respeta |
| Riesgo de rehacer | Bajo | Medio: se mitiga diseñando el modelo completo antes de la Entrega 1 |
| Validación de la separación OS / consumo / cobro | En una sola pasada | Requiere que la Entrega 1 ya soporte líneas de servicio y reservas por documento |

**Recomendación: dos entregas con un solo diseño.** La arquitectura, el modelo conceptual y las reglas de integración del taller se aprueban antes de construir la Entrega 1; la construcción del taller es la Entrega 2. Decisión en DP-02.

## 3. Entrega 1 — Flujo comercial de refaccionaria (PROPUESTO)

Objetivo: validar el flujo de 9 pasos de D-15 §8 y cumplir el criterio de salida de D-04.

| Módulo | Dentro | Fuera (pasa a una entrega posterior) |
|---|---|---|
| CORE | Empresa, sucursales, bodegas, cajas; usuarios, roles, permisos; autorizaciones; bitácora; parámetros; series de folios; archivos; registro de módulos | Licenciamiento; configuración versionada y publicada desde el central |
| SYN | Dispositivos con enrolamiento local; identificador global y outbox en todas las operaciones (envío apagado) | Sincronización activa, portal central, monitoreo, modo emergencia |
| TER | Clientes y proveedores como terceros, contactos, direcciones, datos fiscales, tipo de cliente, descuento por cliente | Segmentación avanzada |
| CAT | Productos y servicios, marcas, categorías, unidades, códigos de barras, listas de precios por tipo de cliente, impuestos, importación | Promociones, precios por sucursal |
| AUT | Catálogo OEM, taxonomía vehicular, compatibilidad, cruzadas, buscador, navegación guiada, ficha de parte, vehículos del cliente | Catálogo licenciado, decodificador de VIN y placa, partes usadas |
| INV | Movimientos, saldos, ubicaciones, mínimos y alertas, toma física, kardex, costo promedio, apartados, traspaso entre bodegas | Red de sucursales, pronóstico |
| COM | Compra directa, recepción total o parcial, devolución a proveedor, costos por proveedor (DP-14) | Solicitudes, cotizaciones de proveedor, órdenes con autorización, compra centralizada |
| VEN | Cotización con conversión a venta (DP-13), venta, descuentos, autorizaciones, cancelación, devolución | Pedidos, surtido parcial |
| POS | Turnos, cobro en efectivo, tarjeta, transferencia y mixto; ticket; movimientos de caja; corte | Integración con terminal bancaria |
| FIN | Venta a crédito con límite y saldo; abonos (DP-12) | Antigüedad de saldos, cobranza, cuentas por pagar, tesorería, conciliación |
| FIS | Factura individual, global, nota de crédito, cancelación, cola de timbrado | Complementos de pago, autofacturación por QR |
| CRM | Vista única del cliente, notas, seguimiento de cotizaciones (DP-09) | Prospectos, oportunidades, embudo |
| REP | Ventas, existencias y valuación, cortes, kardex, cartera básica | Tableros, analítica |

Respecto del MVP de D-02 (olas P0 a P2), esta propuesta **agrega** cotización, compra directa y crédito básico —los tres están en los flujos de D-15 §8 o en D-01 Fase 1— y **mantiene** todo lo demás. Si DP-12, DP-13 o DP-14 se resuelven en contra, la Entrega 1 coincide con el MVP de D-02.

## 4. Entrega 2 — Taller (PROPUESTO)

Objetivo: validar el flujo de 18 pasos de D-15 §8. Contenido en `analisis-taller.md` §8. Agrega a los módulos generales:

- INV: reserva y salida por orden de servicio, devolución de taller.
- VEN: documento comercial con origen en orden de servicio; anticipos.
- CRM: actividades y recordatorios; seguimiento de presupuestos y de trabajos recomendados. El recordatorio de próximo servicio es V1 (DEC-209, D22; SC-025).
- CORE: roles de taller.

## 5. Primera versión comercial (PROPUESTO)

Lo necesario para vender la plataforma a una segunda empresa: sincronización y consola central, operación de varias sucursales con traspasos y disponibilidad en red, compras completas, cuentas por pagar y tesorería, pedidos, CRM comercial, garantías con reclamación, agenda del taller con capacidad, indicadores, licenciamiento y habilitación de módulos desde el central. Desde el taller (DEC-209; SC-025): bandeja de avisos, tareas automáticas de CRM por eventos del taller, recordatorio de próximo servicio y, si el cliente lo pide, control de piezas del cliente e insumos.

## 6. Evolución futura

Contabilidad general, nómina y recursos humanos, tienda en línea y marketplaces, mensajería por WhatsApp y agentes de IA, app móvil nativa, partes usadas, catálogo licenciado, analítica avanzada, modo emergencia, segundo giro.

## 7. Fuera de alcance

| Elemento | Estado | Fuente |
|---|---|---|
| Venta a bordo y reparto | DESCARTADO | D-02 §6 |
| Copia de software o datos de terceros | DESCARTADO | D-01 §17 |
| Microservicios | No previsto | D-15 §4 |

## 8. Supuestos y restricciones

- Tecnología de referencia: Angular PWA, ASP.NET Core, base relacional local (motor en DP-04).
- País: México; moneda MXN; la localización fiscal es un módulo.
- Una sucursal en la Entrega 1; el modelo es multi-empresa y multi-sucursal desde el inicio (DEC-006).
- Los datos reales (catálogo, precios, existencias, datos fiscales de prueba) los aporta el cliente.
