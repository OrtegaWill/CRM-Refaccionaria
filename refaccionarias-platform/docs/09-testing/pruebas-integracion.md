# Pruebas de integración entre módulos

Fase 5 — 2026-11-29 — Estado: PROPUESTO

Escenarios que cruzan módulos. Cada uno se ejecuta contra la API con base de datos real y verifica el estado final de **todos** los módulos que participan. Los escenarios `PI-COM-01` y `PI-TAL-01` son los dos flujos que el MVP debe validar [D-15 §8] y se ejecutan además por la interfaz.

## 1. Flujo comercial

### PI-COM-01 Venta de mostrador de extremo a extremo (E1)

Módulos: CORE, SYN, TER, CAT, AUT, INV, VEN, POS, FIN, FIS, CRM.

| # | Paso [D-15 §8, flujo comercial] | Verificación |
|---|---|---|
| 1 | Consultar productos por número de parte con guiones | El producto aparece (AC-AUT-01) |
| 2 | Consultar existencia | Existencia, reservado y disponible correctos |
| 3 | Cotizar a un cliente con descuento vigente | Folio, vigencia, precio con un solo descuento |
| 4 | Convertir la cotización en venta | Mismas líneas y precios (AC-VEN-06) |
| 5 | Cobrar con pago mixto | Cambio correcto; pagos en el turno |
| 6 | Confirmar | Folio consecutivo; una salida de inventario por línea; saldo actualizado; costo en la línea; evento en la bandeja de salida; bitácora |
| 7 | Facturar | Un comprobante en cola; timbrado con el adaptador simulado; segundo intento devuelve el mismo |
| 8 | Consultar la ficha del cliente | Cotización, venta y factura en su historial |
| 9 | Corte de caja | Efectivo esperado igual a lo cobrado en efectivo menos cambio |
| 10 | Verificación de saldos | Saldo = suma de movimientos |

### Otros escenarios comerciales

| ID | Escenario | Módulos | Verificación principal |
|---|---|---|---|
| PI-COM-02 | Venta a crédito, abono parcial y estado de cuenta | VEN, FIN, POS | Documento por cobrar; saldo tras el abono; crédito disponible |
| PI-COM-03 | Devolución parcial de una venta facturada | VEN, INV, POS, FIN, FIS | Entrada referida; reembolso o saldo a favor; nota de crédito relacionada; cantidad devuelta en la línea |
| PI-COM-04 | Cancelación de una venta | VEN, INV, POS | Movimientos compensatorios; pago devuelto en el turno actual; folio conservado |
| PI-COM-05 | Venta con excepción de precio autorizada por otro usuario | VEN, CORE | Línea con autorización; bitácora; rechazo de la autoautorización |
| PI-COM-06 | Dos terminales confirman la última pieza | VEN, INV | Una venta; la otra recibe faltante; existencia cero |
| PI-COM-07 | Falla inyectada en cada paso de la confirmación | VEN, INV, POS, FIN, CORE | Sin venta, pago, movimiento, folio consumido ni evento |
| PI-COM-08 | Reintento de la confirmación con la misma clave | VEN, CORE | Misma respuesta; un solo efecto |
| PI-COM-09 | Venta con inventarios deshabilitado | VEN, POS | Venta confirmada sin movimientos ni validación de existencia |
| PI-COM-10 | Venta sin internet con factura solicitada | VEN, FIS | Venta confirmada; comprobante en cola; timbrado único al volver |

## 2. Inventario y compras

| ID | Escenario | Módulos | Verificación principal |
|---|---|---|---|
| PI-INV-01 | Compra, recepción parcial, segunda recepción a otro costo, venta | COM, INV, VEN | Costo promedio correcto; costo de la venta igual al promedio vigente; pendiente de recibir en cero |
| PI-INV-02 | Conteo con movimientos durante el conteo | INV, VEN | Diferencia calculada descontando la venta intermedia; ajuste con folio |
| PI-INV-03 | Reserva, vencimiento y liberación | INV, CORE | Disponible antes, durante y después; evento de liberación |
| PI-INV-04 | Traspaso entre almacenes con recepción parcial | INV | En tránsito; cierre con diferencia |
| PI-INV-05 | Secuencia aleatoria de 1 000 operaciones concurrentes | INV, VEN, COM | Invariantes de saldo y de reserva |
| PI-INV-06 | Devolución a proveedor | COM, INV | Salida referida; límite por lo recibido |

## 3. Taller

### PI-TAL-01 Orden de servicio de extremo a extremo (E2)

Módulos: CORE, TER, AUT, CAT, INV, VEN, POS, FIN, FIS, CRM, TAL.

Datos iniciales: refacción R con existencia 5 y costo promedio 100.00; servicio S con precio 500.00.

| # | Paso [D-15 §8, flujo de taller] | Verificación |
|---|---|---|
| 1 | Registrar cliente | Tercero con rol de cliente |
| 2 | Registrar vehículo | Unidad con propietario vigente y datos de vehículo |
| 3 | Registrar cita y recibir la unidad | Cita cumplida; borrador de recepción con sus datos |
| 4 | Generar la orden | Folio; estado Recibida; ficha, lista de verificación, fotografías y aceptación guardadas |
| 5 | Registrar diagnóstico | Hallazgos; estado En diagnóstico |
| 6 | Elaborar presupuesto: 1 × S y 2 × R | Versión 1; totales con las reglas de precio de ventas; estado Presupuestada |
| 7 | Autorizar todo, por teléfono | Autorización con evidencia; **R: existencia 5, reservado 2, disponible 3** |
| 8 | Asignar mecánico y bahía | Asignación; fecha prometida |
| 9 | Solicitar y entregar 2 × R al mecánico | **Salida por consumo de 2; existencia 3, reservado 0**; consumido 2 |
| 10 | Devolver 1 × R | **Entrada de 1 referida a la salida; existencia 4**; consumido 1 |
| 11 | Registrar mano de obra: actividad iniciada y terminada | Tiempo real calculado; línea de mano de obra realizada |
| 12 | Finalizar el trabajo | Estado En control de calidad |
| 13 | Validar calidad por el jefe de taller | Resultado "pasa" |
| 14 | Cierre técnico: generar el documento comercial | Estado Lista para entrega; documento con 1 × S y **1 × R marcada como surtida por origen**; **existencia de R sigue en 4** |
| 15 | Cobrar en caja | Pago en el turno; **ningún movimiento de inventario nuevo**; evento de documento pagado |
| 16 | Entregar la unidad | Lectura de salida; aceptación; garantías; estado Entregada |
| 17 | Consultar historial del cliente y expediente de la unidad | La orden, sus trabajos, la refacción instalada y la garantía activa |
| 18 | Trazabilidad | Desde el movimiento de salida se llega a la entrega, a la línea, a la orden y a su autorización; desde el documento de venta, a la orden; la línea muestra presupuestado 2, autorizado 2, consumido 1, cobrado 1 |

Verificación final: saldo de R = suma de sus movimientos = 4; movimientos de R ligados a la orden: exactamente dos (salida de 2, entrada de 1); costo de la refacción consumida = 100.00; un solo documento de venta con origen en la orden.

### Otros escenarios de taller

| ID | Escenario | Módulos | Verificación principal |
|---|---|---|---|
| PI-TAL-02 | Autorización parcial y trabajo adicional | TAL, INV | Solo lo autorizado se reserva y se surte; el complementario no detiene la orden; lo rechazado queda como recomendación y genera seguimiento |
| PI-TAL-03 | Refacción sin existencia: espera y reanudación | TAL, INV, COM | Estado En espera de refacción; al recibir la compra, la pieza queda reservada para la orden y la orden vuelve a En proceso |
| PI-TAL-04 | Intentos de romper las reglas | TAL, INV, VEN | Surtir sin autorización, entregar de más, cerrar con reserva viva, cerrar sin calidad, entregar sin pago, generar el documento dos veces, entregar dos veces la misma pieza con la misma clave: todos rechazados o sin efecto |
| PI-TAL-05 | Rechazo total con y sin cargo por diagnóstico | TAL, VEN, POS | Sin reservas; documento solo con el cargo cuando el parámetro está encendido; sin documento cuando está apagado |
| PI-TAL-06 | Cancelación de una orden autorizada con anticipo | TAL, INV, VEN | Reservas liberadas; anticipo devuelto o disponible |
| PI-TAL-07 | Consumo no cobrado (cortesía) | TAL, VEN | Consumida ≠ cobrada, con clasificación y autorización; cierre permitido |
| PI-TAL-08 | Orden con anticipo aplicado y saldo a crédito | TAL, VEN, FIN, POS | Anticipo aplicado; documento por cobrar por el resto; entrega permitida |
| PI-TAL-09 | Taller con inventarios deshabilitado | TAL, VEN | La orden completa su ciclo sin reservas ni movimientos |
| PI-TAL-10 | Deshabilitar el taller con órdenes entregadas | CORE, TAL, TER | Sin órdenes nuevas; historia visible; documentos intactos (AC-CORE-08) |
| PI-TAL-11 | Cien entregas concurrentes sobre una línea autorizada por 10 | TAL, INV | Consumido nunca supera 10 |

## 4. Plataforma

| ID | Escenario | Verificación principal |
|---|---|---|
| PI-PLA-01 | Empresa sin extensión automotriz ni taller (ferretería) | Catálogo, inventario, compras, ventas, caja y crédito operan; ninguna pantalla ni ruta automotriz o de taller disponible |
| PI-PLA-02 | Empresa de servicios: sin inventarios | Venta de servicios y conceptos; sin validación de existencias |
| PI-PLA-03 | Solo terceros y CRM | Interacciones y tareas funcionan (AC-CRM-03) |
| PI-PLA-04 | Habilitar un módulo sin su dependencia | Rechazo con la lista de dependencias (AC-CORE-07) |
| PI-PLA-05 | Dos empresas en la misma instalación | Terceros, catálogo, precios y documentos aislados; el catálogo automotriz de plataforma, compartido |
| PI-PLA-06 | Restauración de respaldo | Tras restaurar: saldos = movimientos, folios sin duplicar, cola de timbrado coherente |
| PI-PLA-07 | Actualización de versión con migraciones | La versión anterior con datos migra y pasa la verificación |

`PI-PLA-01` a `PI-PLA-03` son la prueba de que el producto es una plataforma y no solo un sistema de refaccionarias.

## 5. Sincronización (V1)

| ID | Escenario | Verificación principal |
|---|---|---|
| PI-SYN-01 | 72 horas sin conexión y reconexión | Todos los eventos llegan una vez, en orden por sucursal |
| PI-SYN-02 | Reenvío del mismo lote | Sin duplicados en el central |
| PI-SYN-03 | Evento con dependencia que aún no llega | Reintento; después, cola de revisión |
| PI-SYN-04 | Distribución de catálogo interrumpida | La versión anterior sigue activa |
| PI-SYN-05 | Mismo cliente creado en dos sucursales | Ambos aceptados; marcado como posible duplicado |
| PI-SYN-06 | Sucursal con versión anterior del evento | Aceptada; con dos versiones de atraso, rechazada y señalada |
