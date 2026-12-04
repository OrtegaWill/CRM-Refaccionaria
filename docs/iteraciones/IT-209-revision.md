# IT-209 — Revisión (ciclo 1 de 2)

**Veredicto: PASA** (HEAD 5071420a; solo lectura, sin compilar).

- **Reserva:** los 24 archivos del diff contra la base común están en la sección 5 del borrador, más la ficha.
- **Marca de copia:** en `ventas/impresion.ts:122-148` los de la operación van sin marca y los demás bajo `*** COPIA ***`; sin el campo, la plantilla no cambia. Las reimpresiones sin `pagoId` (`anticipo-detalle.ts:303-309`, `documentos.ts` `reimprimir`) van con `copia=true`.
- **Sucursal y contrato:** `Comprobantes.cs:86-114` valida los ids contra pagos filtrados por empresa, sucursal, documento, tipo e importe negativo; 20 como máximo, sin repetidos, mismo turno y momento; se valida antes de la bitácora. Coincide con SPEC-POS-001 §5.1 y con la pantalla.
- **Nota de los `pagoId` del último envío** (`devolucion-panel.ts:431-439`, `cancelacion-panel.ts:232-240`): no se halló camino que marque como original dinero de otra operación. El envío queda congelado mientras no se resuelve; un envío sin caja no pisa `pagosEnviados` (si llegó tarde el de caja, son los suyos); lo recuperado usa los del diario; un id no registrado da 422 y no imprime.

**Menores (no bloquean)**
1. Respuesta perdida, consulta «no», nuevo envío distinto con el mismo `operacionId` y el primero llega tarde (`pos.pago.ya_registrado`): los `pagoId` enviados pueden diferir de los registrados. Si sobra uno, 422 en el comprobante (queda la reimpresión con copia); si faltan, los no pedidos salen como COPIA. Caso muy estrecho y falla del lado seguro.
2. Los tickets de cobro con `copia=false` y sin `reembolso` (`pendientes.ts:274`, `venta-mostrador.ts:1543`) imprimirían sin marca un reembolso anterior si el documento ya lo tuviera. No cambia con este diff; no se comprobó que ese estado sea alcanzable.

**No verificado:** compilación, pruebas, lint y mutaciones M1 a M7 (solo hay reporte del programador; sin push no hay CI); Windows; matriz de trazabilidad (coordinador). Hay pruebas CP-POS-57 de servidor para sucursal y empresa ajenas, mezcla de operaciones y turnos, límite de 20 y bitácora.

**Segunda revisión con Opus (DEC-170):** sigue pendiente.

Limpieza: sin procesos ni contenedores propios.
