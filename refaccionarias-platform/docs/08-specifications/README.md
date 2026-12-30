# Especificaciones

Fase 5 — 2026-11-29

> **Aviso de la auditoría del 2026-12-07:** este índice conserva el texto de la Fase 5. Al corte, las 36 especificaciones de las carpetas tienen la fila «Estado» en **Aprobada** (o «Aprobada como diseño», SPEC-FIS-002; «Implementada» en lo de su §14, SPEC-POS-001), y SPEC-TAL-005 (DEC-209) no aparece en la tabla. El estado vigente es la fila «Estado» de cada especificación; la sección «Qué impide aprobar hoy» es histórica.

21 especificaciones. Las tres de la Etapa 1 (SPEC-CORE-001, SPEC-CORE-002 y SPEC-SYN-001) están **Aprobadas** desde el 2026-11-30 (DEC-060); las otras dieciocho siguen en **Borrador — pendiente de aprobación**. Cubren las entregas E1 y E2. Las de V1 se escriben al acercarse esa etapa, con la plantilla de `10-sdd/plantillas.md` §1.

Carpetas: se conserva la estructura pedida y se agrega `catalogos` (catálogo comercial y extensión automotriz). `clientes` contiene terceros (clientes y proveedores son una sola entidad). `administracion` reúne dispositivos, finanzas, fiscal y reportes.

| Especificación | Funcionalidad | Módulo | Entrega | Historias | Puntos | Depende de |
|---|---|---|---|---|---|---|
| [SPEC-CORE-001](core/SPEC-CORE-001-organizacion-acceso.md) | Organización, usuarios, acceso y permisos | CORE | E1 | 4 | 21 | — |
| [SPEC-CORE-002](core/SPEC-CORE-002-autorizaciones-bitacora-configuracion.md) | Autorizaciones, bitácora, parámetros, folios, módulos y servicios transversales | CORE | E1 (avisos en E2) | 9 | 42 | SPEC-CORE-001 |
| [SPEC-SYN-001](administracion/SPEC-SYN-001-dispositivos.md) | Terminales autorizadas y bandeja de salida | SYN | E1 | 4 | 15 | SPEC-CORE-001 |
| [SPEC-TER-001](clientes/SPEC-TER-001-terceros-unidades.md) **(Aprobada, DEC-111)** | Terceros y unidades del cliente | TER | E1 (con el cambio de propietario, DEC-194) | 6 | 20 | SPEC-CORE-001, SPEC-CORE-002 |
| [SPEC-CAT-001](catalogos/SPEC-CAT-001-conceptos-precios.md) **(Aprobada, DEC-111)** | Conceptos, clasificaciones y precios | CAT | E1 | 6 | 28 | SPEC-CORE-001, SPEC-CORE-002 |
| [SPEC-AUT-001](catalogos/SPEC-AUT-001-compatibilidad-busqueda.md) | Catálogo automotriz, compatibilidad y búsqueda | AUT | E1 (unidades pesadas en E2) | 6 | 36 | SPEC-CAT-001, SPEC-TER-001 |
| [SPEC-INV-001](inventarios/SPEC-INV-001-movimientos-saldos-reservas.md) | Almacenes, movimientos, saldos, reservas y costo | INV | E1 | 7 | 32 | SPEC-CAT-001, SPEC-CORE-001, SPEC-CORE-002 |
| [SPEC-INV-002](inventarios/SPEC-INV-002-conteos-ajustes-traspasos.md) | Conteos, ajustes, traspasos y resurtido | INV | E1 (traspaso entre sucursales en V1) | 4 | 21 | SPEC-CORE-002, SPEC-INV-001 |
| [SPEC-COM-001](compras/SPEC-COM-001-compra-directa.md) | Compra directa, recepción y devolución a proveedor | COM | E1 | 3 | 16 | SPEC-CAT-001, SPEC-INV-001, SPEC-TER-001 |
| [SPEC-VEN-001](ventas/SPEC-VEN-001-venta-mostrador.md) | Precio, descuento y venta de mostrador | VEN (usa INV y FIN por contrato; POS la orquesta para el cobro) | E1 | 6 | 26 | SPEC-CAT-001, SPEC-CORE-002, SPEC-FIN-001, SPEC-INV-001, SPEC-POS-001, SPEC-TER-001 |
| [SPEC-POS-001](pos/SPEC-POS-001-turno-cobro-corte.md) | Cajas, turnos, cobro y corte | POS | E1 | 7 | 25 | SPEC-CORE-002, SPEC-SYN-001, SPEC-VEN-001 |
| [SPEC-FIN-001](administracion/SPEC-FIN-001-credito-abonos.md) | Crédito a clientes, documentos por cobrar, abonos y saldos a favor | FIN | E1 | 2 | 10 | SPEC-POS-001, SPEC-TER-001 |
| [SPEC-COM-002](compras/SPEC-COM-002-requisicion-orden-documento-proveedor.md) **(Aprobada, DEC-238)** | Requisición, cotización de proveedor, orden de compra con autorización y documento del proveedor | COM | V1 (ola V1-b) | 5 | 21 | SPEC-COM-001, SPEC-FIN-002, SPEC-TER-001, SPEC-CORE-002 |
| [SPEC-FIN-002](administracion/SPEC-FIN-002-por-pagar-pagos-proveedores.md) **(Aprobada, DEC-238)** | Documentos por pagar, pagos a proveedores, saldo a favor de proveedor y estado de cuenta | FIN | V1 (ola V1-b) | 4 | 14 | SPEC-TER-001, SPEC-CORE-002, SPEC-FIN-001 |
| [SPEC-VEN-002](ventas/SPEC-VEN-002-cotizaciones.md) | Cotizaciones | VEN | E1 | 2 | 8 | SPEC-VEN-001 |
| [SPEC-VEN-003](ventas/SPEC-VEN-003-cancelaciones-devoluciones-anticipos.md) | Cancelaciones, devoluciones, anticipos y documentos de otros orígenes | VEN | E1 (cancelación y devolución); E2 (anticipos y documentos de otro origen) | 4 | 23 | SPEC-FIN-001, SPEC-POS-001, SPEC-VEN-001 |
| [SPEC-FIS-001](administracion/SPEC-FIS-001-facturacion.md) | Facturación CFDI 4.0 | FIS | E1 (factura de orden de servicio en E2) | 6 | 31 | SPEC-CAT-001, SPEC-TER-001, SPEC-VEN-001, SPEC-VEN-003 |
| [SPEC-CRM-001](crm/SPEC-CRM-001-seguimiento.md) | Interacciones, tareas y seguimiento | CRM | E1 (seguimiento de presupuestos de taller en E2) | 4 | 11 | SPEC-TAL-002, SPEC-TER-001, SPEC-VEN-002 |
| [SPEC-CORE-003](core/SPEC-CORE-003-avisos.md) **(Aprobada, DEC-238)** | Avisos (bandeja dentro de la aplicación) | CORE | V1-c | 1 | 3 | SPEC-CORE-001, SPEC-CORE-002 |
| [SPEC-CRM-002](crm/SPEC-CRM-002-embudo-prospectos-segmentacion.md) **(Aprobada, DEC-238)** | Prospectos, oportunidades, embudo y segmentación | CRM | V1-c | 4 | 21 | SPEC-CORE-003, SPEC-CRM-001, SPEC-TER-001 |
| [SPEC-INV-003](inventarios/SPEC-INV-003-traspasos-existencia-red.md) **(Aprobada, DEC-239)** | Traspasos entre sucursales y existencia en red | INV | V1-d | 2 | 13 | SPEC-INV-001, SPEC-INV-002, SPEC-SYN-002, SPEC-CORE-002 |
| [SPEC-REP-002](administracion/SPEC-REP-002-reportes-v1.md) **(Aprobada, DEC-239)** | Reportes de V1: compras, por pagar, antigüedad, taller, CRM, traspasos y consolidado | REP | V1-d | 1 | 8 | SPEC-REP-001, SPEC-INV-003, SPEC-SYN-003 |
| [SPEC-CAT-002](catalogos/SPEC-CAT-002-precios-sucursal.md) **(Aprobada, DEC-243)** | Precios por sucursal dentro de la política de la empresa | CAT | V2 | 2 | 5 | SPEC-CAT-001, SPEC-CORE-002, SPEC-SYN-002 |
| [SPEC-VEN-004](ventas/SPEC-VEN-004-consumo-por-unidad-factura-consolidada.md) **(Aprobada, DEC-243)** | Consumo por unidad del cliente y factura consolidada (FIS solo contra el simulador) | VEN, TER, FIS | V2 | 2 | 8 | SPEC-TER-001, SPEC-VEN-001, SPEC-FIN-001, SPEC-FIS-001 |
| [SPEC-SYN-005](administracion/SPEC-SYN-005-modo-emergencia.md) **(Aprobada, DEC-243)** | Modo emergencia: vender contra el central cuando cae el servidor de la sucursal (ADR-015) | SYN (con VEN, POS, INV, CORE) | V2 | 4 | 18 | SPEC-SYN-001, SPEC-SYN-002, SPEC-SYN-003, SPEC-VEN-001, SPEC-POS-001, SPEC-INV-001 |
| [SPEC-REP-001](administracion/SPEC-REP-001-reportes-operativos.md) | Reportes operativos e indicadores básicos | REP | E1 (indicadores de taller en E2) | 5 | 21 | SPEC-FIN-001, SPEC-INV-001, SPEC-POS-001, SPEC-TAL-001, SPEC-TAL-004, SPEC-VEN-001 |
| [SPEC-TAL-001](taller/SPEC-TAL-001-recepcion-orden.md) | Citas, recepción, orden de servicio y expediente | TAL | E2 | 10 | 52 | SPEC-CORE-001, SPEC-CORE-002, SPEC-TER-001 |
| [SPEC-TAL-002](taller/SPEC-TAL-002-diagnostico-presupuesto-autorizacion.md) | Diagnóstico, presupuesto y autorización | TAL (usa VEN e INV por contrato) | E2 | 6 | 34 | SPEC-CAT-001, SPEC-INV-001, SPEC-TAL-001, SPEC-VEN-001 |
| [SPEC-TAL-003](taller/SPEC-TAL-003-refacciones-ejecucion.md) | Refacciones y ejecución del trabajo | TAL (usa INV por contrato) | E2 | 9 | 40 | SPEC-INV-001, SPEC-TAL-002 |
| [SPEC-TAL-004](taller/SPEC-TAL-004-calidad-cierre-entrega.md) | Control de calidad, cierre técnico, documento comercial, entrega y garantía | TAL (usa VEN por contrato; escucha a POS) | E2 | 8 | 35 | SPEC-POS-001, SPEC-TAL-003, SPEC-VEN-001, SPEC-VEN-003 |

El orden de la tabla es el orden recomendado de aprobación y de construcción: cada especificación aparece después de aquellas de las que depende de forma obligatoria. Las dependencias opcionales pueden apuntar hacia adelante: SPEC-VEN-001 usa SPEC-FIN-001 solo para la venta a crédito; SPEC-CRM-001 y SPEC-REP-001 usan las del taller solo en E2.

Historias asignadas a más de una especificación (se construyen en la primera y se completan en la segunda): US-POS-007, US-VEN-012.

## Qué impide aprobar hoy cada grupo

SPEC-CORE-001, SPEC-CORE-002 y SPEC-SYN-001 ya están aprobadas. Sus preguntas abiertas son valores de parámetros que no cambian el diseño; deben definirse antes de liberar.

| Especificaciones | Falta |
|---|---|
| Todas | Ya cumplido: SRS y modelo de datos aprobados como línea base (DEC-056), supuestos confirmados (DEC-058) y ADR aceptados (DEC-059). Falta la aprobación de cada una de las dieciocho restantes |
| SPEC-FIS-001 | PAC (DP-15) y validación del contador |
| SPEC-VEN-001, SPEC-CAT-001 | Límites por rol y márgenes (DP-26); el descuento por cliente es configuración (DEC-285) |
| SPEC-VEN-003 | Política de devoluciones (DP-20) |
| SPEC-POS-001 | Si vendedor y cajero están separados; formas de pago (DP-08, DP-24) |
| SPEC-AUT-001 | Validación de la taxonomía para vehículo pesado (DP-08) |
| SPEC-TAL-001 a 004 | Las diez preguntas al negocio de `01-discovery/analisis-taller.md` §9 |
| SPEC-CORE-002 (aprobada) | Metas de respaldo y recuperación (DP-23): no bloquean la construcción; se necesitan antes de liberar |

**V1-d, Aprobadas (DEC-239):** SPEC-INV-003 y SPEC-REP-002, con los datos del negocio «pendiente de dato» (SC-032). El apartado de compras y por pagar de SPEC-REP-002 espera a SPEC-COM-002 y SPEC-FIN-002 (V1-b, aún sin aprobar).

**V2, Aprobadas (DEC-243, SC-035):** SPEC-CAT-002, SPEC-VEN-004 y SPEC-SYN-005, con ADR-015 aceptado; los valores del negocio quedan «pendiente de dato» (§12 de cada una). Lotes y series (FR-INV-018) queda pospuesta (DV2-19 = B) y su borrador sigue en `docs/propuestas/v2/`.

**V1-c, Aprobadas (DEC-238):** SPEC-CORE-003 y SPEC-CRM-002, con los datos del negocio «pendiente de dato» (SC-031).

**SPEC-FIS-002** ([adaptador del proveedor de timbrado](administracion/SPEC-FIS-002-adaptador-de-timbrado.md)): **borrador** del 2026-12-04 (DEC-189, D-15 en DEC-204), pendiente de aprobación y de las respuestas del proveedor y del contador. No se programa.

**SPEC-FIS-003** ([complemento de pago, CFDI tipo `P`, de ventas nominativas a crédito](administracion/SPEC-FIS-003-complemento-de-pago.md)) y **SPEC-FIS-004** ([factura global por cobros de público en general a crédito y distribución de abonos](administracion/SPEC-FIS-004-global-por-cobros.md)): **borradores** del 2026-12-30 (DEC-353 punto 13 a, b y c). Requieren aprobación de Ortega y validación del contador antes del timbrado productivo. No se programan; sus fichas propuestas están marcadas «no lanzar».

**SPEC-FIS-005** ([pendientes fiscales y clasificación de la operación](administracion/SPEC-FIS-005-pendientes-fiscales-y-clasificacion.md)): **borrador** del 2026-12-30 (DEC-353 punto 13 d, DEC-356 punto 5). Requiere aprobación de Ortega y validación del contador antes del timbrado productivo. No se programa.

**SPEC-COM-002 y SPEC-FIN-002** (ola V1-b): aprobadas el 2026-12-06 con las recomendaciones DN-01 a DN-25 (DEC-238, SC-030). Los montos, límites, tolerancias, motivos y formas de pago siguen pendientes como datos del negocio; el plan técnico de cada iteración lo aprueba el coordinador.

**SPEC-INS-001** ([instalador del servidor de sucursal](administracion/SPEC-INS-001-instalador-sucursal.md)): aprobada el 2026-12-01 (DEC-111).

**V1, en Borrador** (DEC-138; solo diseño, no se programan): [SPEC-SYN-002](administracion/SPEC-SYN-002-sincronizacion-sucursal-central.md), sincronización entre sucursal y central; [SPEC-SYN-003](administracion/SPEC-SYN-003-portal-central.md), portal central; [SPEC-SYN-004](administracion/SPEC-SYN-004-licencias.md), licencias. **La §13 de SPEC-SYN-002 sí toca E1:** correcciones a la bandeja de salida y a los eventos antes de programar VEN, POS, FIN y COM.
