# Épicas

Fase 4 — 2026-11-29 — Estado: PROPUESTO

31 épicas, una o más por módulo. Las historias están en `historias-usuario.md` y `historias-taller.md`. Los puntos son relativos (2, 3, 5, 8) y sirven para comparar tamaños, no para fijar fechas.

Las fuentes citan un backlog previo con épicas E0 a E7 (X-02) que no está en el repositorio; no pudo usarse ni contrastarse (DEC-039).

| Épica | Módulo | Objetivo | Requisitos principales | Historias (puntos) E1 | E2 | V1 | V2 |
|---|---|---|---|---|---|---|---|
| EP-CORE-01 Organización, usuarios y acceso | CORE | Que cada persona entre solo a lo suyo, en su sucursal | FR-CORE-001 a 008, 018 | 4 (21) | | | |
| EP-CORE-02 Autorizaciones, bitácora y configuración | CORE | Excepciones controladas, todo auditable, sistema configurable | FR-CORE-009 a 015 | 5 (23) | | | |
| EP-CORE-03 Servicios transversales | CORE | Archivos, avisos, tareas, idempotencia y respaldo para todos los módulos | FR-CORE-016, 017, 021 a 023 | 3 (16) | | 1 (3) | |
| EP-SYN-01 Terminales autorizadas | SYN | Operar solo desde equipos autorizados y dejar listos los eventos | FR-SYN-001 a 006 | 4 (15) | | | |
| EP-SYN-02 Sincronización y consola central | SYN | Consolidar varias sucursales sin perder ni duplicar | FR-SYN-007 a 013, 015; FR-CORE-019, 020 | | | 5 (34) | 1 (13) |
| EP-TER-01 Clientes y proveedores | TER | Una sola ficha por tercero, con sus condiciones y su historia | FR-TER-001 a 011, 013 | 5 (18) | | 1 (5) | |
| EP-TER-02 Unidades del cliente | TER | Conocer los bienes que se atienden y su historial | FR-TER-012 | | 1 (2) | | |
| EP-CAT-01 Productos y servicios | CAT | Catálogo ordenado y fácil de buscar | FR-CAT-001 a 006, 013, 016, 017 | 3 (15) | 1 (2) | 1 (5) | |
| EP-CAT-02 Precios | CAT | Precio correcto para cada cliente, con historia | FR-CAT-007 a 012, 014 | 2 (11) | | | 1 (5) |
| EP-AUT-01 Catálogo automotriz y búsqueda | AUT | Encontrar la parte correcta para el vehículo | FR-AUT-001 a 012 | 5 (31) | 1 (5) | | |
| EP-INV-01 Existencias y movimientos | INV | Existencia confiable, derivada de movimientos | FR-INV-001 a 007, 011, 012, 016 a 018 | 6 (27) | | 1 (5) | 1 (8) |
| EP-INV-02 Control de inventario | INV | Contar, ajustar, traspasar y resurtir con control | FR-INV-008 a 010, 013 a 015 | 5 (26) | | 1 (8) | |
| EP-COM-01 Compra directa | COM | Que entre a inventario lo que realmente llegó, a su costo | FR-COM-001 a 004, 009, 010 | 3 (16) | | | |
| EP-COM-02 Ciclo completo de compras | COM | Requisición, cotización, orden, costos y distribución | FR-COM-005 a 008, 011 a 013 | | | 5 (23) | 1 (3) |
| EP-VEN-01 Venta de mostrador | VEN | Vender con precio, descuento y existencia bajo control | FR-VEN-004 a 008, 016, 017, 019 | 6 (26) | | 1 (5) | 1 (8) |
| EP-VEN-02 Cotizaciones | VEN | Precio firme y conversión sin recaptura | FR-VEN-001 a 003 | 2 (8) | | | |
| EP-VEN-03 Cancelaciones y devoluciones | VEN | Corregir sin borrar | FR-VEN-009, 010 | 2 (13) | | | |
| EP-VEN-04 Anticipos, pedidos y documentos de otros orígenes | VEN | Cobrar lo que nace en otro módulo y manejar dinero adelantado | FR-VEN-011 a 015 | | 2 (10) | 2 (13) | |
| EP-POS-01 Caja | POS | Cobrar rápido y cuadrar cada turno | FR-POS-001 a 012 | 6 (22) | 1 (3) | | |
| EP-FIN-01 Crédito y cobranza | FIN | Vender a crédito con límite y cobrar | FR-FIN-001 a 006, 012 | 2 (10) | | 1 (5) | |
| EP-FIN-02 Cuentas por pagar y tesorería | FIN | Controlar lo que se debe y el dinero | FR-FIN-007 a 010 | | | 2 (16) | |
| EP-FIS-01 Facturación | FIS | Facturar sin detener la venta | FR-FIS-001 a 013 | 5 (28) | 1 (3) | 2 (10) | |
| EP-CRM-01 Seguimiento | CRM | Que ningún compromiso dependa de la memoria | FR-CRM-001 a 006 | 3 (8) | 1 (3) | | |
| EP-CRM-02 CRM comercial | CRM | Prospectos, oportunidades, segmentos, indicadores | FR-CRM-007 a 014 | | | 4 (21) | |
| EP-REP-01 Reportes operativos | REP | Información para la operación diaria | FR-REP-001 a 007, 012 | 4 (16) | 1 (5) | | |
| EP-REP-02 Consolidado y tablero ejecutivo | REP | Ver toda la empresa | FR-REP-008, 009, 011 | | | 1 (8) | |
| EP-TAL-01 Recepción y expediente | TAL | Recibir la unidad con evidencia y conocer su historia | FR-TAL-001, 003 a 010, 025, 026, 048 | | 7 (39) | | |
| EP-TAL-02 Diagnóstico, presupuesto y autorización | TAL | Que nada se haga sin autorización registrada | FR-TAL-015 a 024, 029 | | 7 (37) | 1 (8) | 1 (5) |
| EP-TAL-03 Ejecución y refacciones | TAL | Trabajo con dueño y consumo trazable, una sola vez | FR-TAL-027, 030 a 038 | | 9 (40) | 1 (5) | |
| EP-TAL-04 Calidad, cierre y entrega | TAL | Entregar bien, cobrar lo correcto y sin duplicar | FR-TAL-014, 039 a 044 | | 6 (29) | 1 (8) | |
| EP-TAL-05 Control del taller | TAL | Dirigir el taller con información | FR-TAL-002, 028, 045 a 050 | | 2 (8) | 5 (31) | |
| **Total** | | | | **75 (350)** | **40 (186)** | **36 (213)** | **6 (42)** |

Módulos futuros sin épica en este backlog: contabilidad, nómina, canales en línea, mensajería y asistentes, aplicación móvil nativa (`FR-FUT-001` a `FR-FUT-010`).

## Lectura

- 157 historias. Las 115 de E1 y E2 tienen criterios de aceptación; las 42 posteriores están enunciadas y se detallarán antes de planearse.
- El núcleo y los dispositivos suman 75 de los 350 puntos de E1: aproximadamente una quinta parte. Es la inversión en plataforma de la primera entrega; el resto es refaccionaria.
- El taller concentra 153 de los 186 puntos de E2. Los otros 33 son lo que el taller necesita de los módulos generales.
- EP-FIS-01 no puede iniciar su construcción sin PAC (DP-15).
