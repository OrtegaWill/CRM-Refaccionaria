# Matriz de trazabilidad: línea base → requisitos

Fase 2 — 2026-11-29

Demuestra que ninguna capacidad definida en las fuentes se pierde [D-15 §11]. Se generó a partir de la columna Fuente de los catálogos de requisitos; cada capacidad de `01-discovery/requerimientos-existentes.md` debe tener al menos un requisito destino. La trazabilidad hacia adelante (requisito → historia → especificación → prueba) está en `09-testing/matriz-trazabilidad.md`.

| Capacidad | Descripción resumida | Requisitos destino | Entrega más temprana |
|---|---|---|---|
| CAP-001 | Alta y mantenimiento de empresa, sucursales, bodegas y cajas; activar, suspender y dar… | FR-CORE-002, FR-CORE-003, FR-INV-001, FR-POS-001 | E1 |
| CAP-002 | Usuarios: crear, editar, bloquear, desactivar; asignación a sucursales y cajas;… | FR-CORE-004, FR-CORE-005, FR-CORE-006 | E1 |
| CAP-003 | Roles globales o por sucursal; permisos por módulo y acción; permisos por acción… | FR-CORE-007, FR-CORE-008 | E1 |
| CAP-004 | Autorización registrada para acciones fuera de política, con autorizador y motivo | FR-CORE-009 | E1 |
| CAP-005 | Bitácora: quién hizo qué y cuándo, con valores anterior y nuevo | FR-CORE-010 | E1 |
| CAP-006 | Parámetros globales y excepciones por sucursal: moneda, zona horaria, impuestos, tipos… | FR-CORE-011, FR-CORE-012 | E1 |
| CAP-007 | Configuración versionada, publicada completa y auditada; una versión parcial nunca se… | FR-CORE-020, FR-SYN-010 | V1 |
| CAP-008 | Habilitación gradual de módulos por empresa o sucursal, sin activar lo que no tiene… | FR-CORE-014 | E1 |
| CAP-009 | Series de folios por sucursal, consecutivos y sin colisiones | FR-CORE-013 | E1 |
| CAP-010 | Dispositivos: registro, activación por código, par de claves por PC (ADR-016), suspensión, revocación y… | FR-SYN-001, FR-SYN-002, FR-SYN-003, FR-SYN-004 | E1 |
| CAP-011 | Aislamiento multi-empresa y multi-sucursal; sucursal tomada del token | FR-CORE-018 | E1 |
| CAP-012 | Bloqueo por inactividad; gestión de sesiones | FR-CORE-006 | E1 |
| CAP-020 | Catálogo OEM de aplicaciones: árbol marca, modelo, año, motor; categorías, grupos y… | FR-AUT-001, FR-AUT-002 | E1 |
| CAP-021 | Importación del catálogo por paquetes versionados, idempotente, sin versiones… | FR-AUT-003 | E1 |
| CAP-022 | Parte comercial: SKU único, código de barras, nombre, marca de parte, tipo, unidad,… | FR-CAT-001, FR-CAT-003, FR-CAT-005 | E1 |
| CAP-023 | Atributos ampliados del producto: códigos secundarios, descripción detallada,… | FR-CAT-002, FR-CAT-003 | E1 |
| CAP-024 | Números alternos, vínculo comercial ↔ OEM (muchos a muchos), varias opciones… | FR-AUT-004 | E1 |
| CAP-025 | Referencias cruzadas bidireccionales en búsqueda y sustitución direccional (RN-04) | FR-AUT-005 | E1 |
| CAP-026 | Compatibilidad solo por tabla de aplicaciones, con posición, lado, fuente y versión;… | FR-AUT-006 | E1 |
| CAP-027 | Buscador: número normalizado (RN-03), VIN, placa, texto libre con sinónimos del giro,… | FR-AUT-007, FR-AUT-008, FR-CAT-016 | E1 |
| CAP-028 | Navegación vehicular guiada en 8 pasos, motor obligatorio (RN-02), regiones | FR-AUT-009 | E1 |
| CAP-029 | Ficha de parte: aplicaciones, alternativas, posición y lado, sustituto vigente, bloque… | FR-AUT-010 | E1 |
| CAP-030 | Importación masiva de productos desde Excel o CSV con validación de duplicados | FR-CAT-013 | E1 |
| CAP-031 | Historial de cambios de producto, de costos y de precios | FR-CAT-014 | E1 |
| CAP-040 | Listas de precios por tipo de cliente (mostrador, taller, flotilla, mayoreo,… | FR-CAT-007, FR-TER-006 | E1 |
| CAP-041 | Precios en MXN con IVA incluido o desglosado según configuración | FR-CAT-008 | E1 |
| CAP-042 | Cambios de precio solo a ventas nuevas (RN-25); versión y vigencia | FR-CAT-009 | E1 |
| CAP-043 | Precios por sucursal dentro de la política de la empresa (RN-26) | FR-CAT-010 | V2 |
| CAP-044 | Márgenes mínimos; autorización de venta bajo margen | FR-CAT-011, FR-VEN-008 | E1 |
| CAP-045 | Descuentos por cliente (con vigencia y tope), producto, categoría, volumen, promoción… | FR-TER-006, FR-VEN-007, FR-VEN-019 | E1 |
| CAP-046 | Promociones con vigencia | FR-CAT-012 | V1 |
| CAP-047 | Historial de precios de compra por proveedor y margen sugerido por proveedor;… | FR-COM-010 | E1 |
| CAP-050 | Movimientos inmutables con compensación referenciada (RN-13); todo movimiento nace de… | FR-INV-002, FR-INV-010 | E1 |
| CAP-051 | Tipos de movimiento: entrada por compra, traspaso y devolución; salida por venta,… | FR-INV-003, FR-INV-010 | E1 |
| CAP-052 | Existencia como saldo por parte, sucursal y bodega (RN-14); disponible, reservado,… | FR-INV-004 | E1 |
| CAP-053 | Ubicaciones: bodega, zona, pasillo, anaquel, nivel, posición | FR-INV-001 | E1 |
| CAP-054 | Mínimos, máximos y punto de reorden por parte y sucursal; alertas; sugerencia de… | FR-INV-008 | E1 |
| CAP-055 | Toma física ciega por zona, completa o cíclica; diferencias con autorización y folio… | FR-INV-009 | E1 |
| CAP-056 | Kardex por parte, bodega y fecha | FR-INV-011 | E1 |
| CAP-057 | Costo promedio o último costo; valuación del inventario | FR-INV-012 | E1 |
| CAP-058 | Traspasos con folio y estados; salida en origen y entrada en destino ligadas;… | FR-INV-013 | E1 |
| CAP-059 | Apartados con vigencia y folio desde cotización o POS; liberación de vencidos | FR-CORE-022, FR-INV-006, FR-INV-007, FR-VEN-012 | E1 |
| CAP-060 | Productos sin movimiento y de baja rotación; pronóstico por demanda | FR-INV-015, FR-INV-020, FR-REP-002 | E1 |
| CAP-061 | Venta en negativo solo con permiso expreso y registro (RN-16) | FR-INV-014 | E1 |
| CAP-062 | Reservar o descargar refacciones e insumos de una orden de servicio | FR-INV-006, FR-INV-019, FR-TAL-031, FR-TAL-032 | E1 |
| CAP-063 | Disponibilidad en red: existencia por sucursal, sucursal más cercana, ofrecer traspaso… | FR-INV-016 | V1 |
| CAP-070 | Proveedores: datos fiscales y comerciales, contactos, direcciones, condiciones de… | FR-TER-001, FR-TER-003, FR-TER-004, FR-TER-007 | E1 |
| CAP-071 | Catálogo proveedor-producto: códigos y costos por proveedor, proveedor principal y… | FR-COM-001 | E1 |
| CAP-072 | Compra con folio, proveedor y líneas; al recibir genera entradas | FR-COM-002 | E1 |
| CAP-073 | Solicitudes de compra, cotizaciones a proveedores y su comparación | FR-COM-006, FR-COM-007 | V1 |
| CAP-074 | Órdenes de compra con autorización por monto o rol; recepción total o parcial;… | FR-COM-003, FR-COM-008 | E1 |
| CAP-075 | Devoluciones a proveedor, notas de crédito, costos adicionales y fletes | FR-COM-004, FR-COM-005 | E1 |
| CAP-076 | Sugerencias de resurtido por mínimos, máximos, rotación y tiempo de entrega | FR-COM-009 | E1 |
| CAP-077 | Compra centralizada y distribución a sucursales; bodega central | FR-COM-011 | V1 |
| CAP-078 | Evaluación de cumplimiento y tiempos de entrega de proveedores | FR-COM-012 | V2 |
| CAP-080 | Clientes de mostrador, talleres, flotillas y empresas; datos de contacto y fiscales | FR-TER-001, FR-TER-002 | E1 |
| CAP-081 | Historial de ventas, cotizaciones, devoluciones y facturas del cliente | FR-CRM-004, FR-TER-009 | E1 |
| CAP-082 | Vehículos del cliente: vehículo, VIN, placas | FR-AUT-011, FR-TER-012 | E1 |
| CAP-083 | Notas comerciales y seguimiento | FR-CRM-001, FR-CRM-004 | E1 |
| CAP-084 | Líneas de crédito: límite, saldo, bloqueo automático por vencimiento; crédito… | FR-CORE-022, FR-FIN-001, FR-FIN-002 | E1 |
| CAP-085 | Cuentas por cobrar: ventas a crédito, abonos, antigüedad de saldos, estado de cuenta,… | FR-FIN-003, FR-FIN-004, FR-FIN-005, FR-FIN-006 | E1 |
| CAP-086 | Flotillas: consumo por vehículo, facturación consolidada | FR-FIS-012, FR-VEN-017 | V2 |
| CAP-090 | Apertura de turno con fondo inicial; identificación de sucursal, terminal y usuario | FR-POS-001 | E1 |
| CAP-091 | Venta de mostrador: agregar por búsqueda o escáner, cantidades, asociar cliente,… | FR-POS-002 | E1 |
| CAP-092 | Validar existencia antes de cobrar; resolver faltante con venta parcial, traspaso o… | FR-VEN-006 | E1 |
| CAP-093 | Precio distinto al de lista con motivo y autorizador | FR-VEN-008 | E1 |
| CAP-094 | Cobro en efectivo con cambio, tarjeta, transferencia, mixto, parcial y a crédito;… | FR-POS-004, FR-VEN-016 | E1 |
| CAP-095 | Venta atómica: cabecera, partidas, pagos y movimientos en una transacción; snapshot de… | FR-VEN-004, FR-VEN-005 | E1 |
| CAP-096 | Ticket impreso o digital; reimpresión; consulta de tickets anteriores | FR-POS-005 | E1 |
| CAP-097 | Venta pendiente y recuperación | FR-POS-003 | E1 |
| CAP-098 | Cancelación con autorización y motivo | FR-VEN-009 | E1 |
| CAP-099 | Devolución total o parcial por folio, cambio de producto, reingreso a inventario | FR-VEN-010 | E1 |
| CAP-100 | Control de caja: entradas, salidas, retiros, arqueo, corte por usuario y turno,… | FR-POS-006, FR-POS-007, FR-POS-008 | E1 |
| CAP-101 | Tesorería: ingresos y egresos, depósitos, consolidación de cortes, conciliación de pagos | FR-FIN-009, FR-FIN-010 | V1 |
| CAP-102 | Teclas rápidas: buscar, cotizar, cobrar, facturar | FR-POS-009 | E1 |
| CAP-103 | Cotizaciones con folio, vehículo, vigencia y precio firme; conversión a pedido o venta… | FR-VEN-001, FR-VEN-002 | E1 |
| CAP-104 | Pedidos: fecha prometida, surtido parcial, piezas por conseguir, notificar disponibilidad | FR-VEN-011 | V1 |
| CAP-105 | Cobrar una orden de servicio cerrada sin recapturar líneas | FR-POS-011, FR-TAL-041 | E1 |
| CAP-106 | Periféricos: impresora de tickets, lector, cajón, terminal de pago | FR-POS-010 | E1 |
| CAP-110 | Datos fiscales del cliente y validación contra constancia | FR-FIS-001, FR-TER-005 | E1 |
| CAP-111 | Factura individual desde la venta vía PAC; PDF y XML; envío por correo; impresión | FR-FIS-003 | E1 |
| CAP-112 | Clave de producto o servicio y unidad SAT por tipo de parte | FR-FIS-002 | E1 |
| CAP-113 | Un folio, una factura (RN-18); factura global por periodo (RN-17) | FR-FIS-004, FR-FIS-005 | E1 |
| CAP-114 | Nota de crédito por devolución; cancelación con motivo y sustitución; bitácora fiscal | FR-FIS-006, FR-FIS-007 | E1 |
| CAP-115 | Cola de timbrado pendiente para ventas sin internet | FR-FIS-008 | E1 |
| CAP-116 | Ticket con QR de autofacturación; complementos de pago | FR-FIS-009, FR-FIS-010 | V1 |
| CAP-117 | Facturar una orden de servicio con mano de obra y piezas | FR-FIS-011 | E2 |
| CAP-120 | Orden de servicio con folio; datos de la unidad (vehículo, VIN, placa, kilometraje,… | FR-TAL-004, FR-TAL-005 | E2 |
| CAP-121 | Ficha de ingreso de vehículo, maquinaria o equipo; checklist dinámico por tipo de… | FR-TAL-005, FR-TAL-006, FR-TAL-007, FR-TAL-009 | E2 |
| CAP-122 | Asignar mecánico responsable y bahía | FR-TAL-025, FR-TAL-026, FR-TAL-027 | E2 |
| CAP-123 | Ocho estatus de la orden: recepción, diagnóstico, cotizado, en proceso, esperando… | FR-TAL-011, FR-TAL-035 | E2 |
| CAP-124 | Bitácora por orden; técnicos, insumos, actividades y tiempos; control de tiempos por… | FR-TAL-012, FR-TAL-037 | E2 |
| CAP-125 | Mano de obra de catálogo y libre; autorización bajo precio mínimo; líneas ilimitadas;… | FR-CAT-004, FR-TAL-029 | E1 |
| CAP-126 | Comisiones a mecánicos según mano de obra operada | FR-TAL-046 | V1 |
| CAP-127 | Estadísticas: servicios más solicitados, rentabilidad por taller | FR-REP-007, FR-TAL-050 | E2 |
| CAP-128 | Catálogo de servicios de muelles | FR-TAL-051 | E2 |
| CAP-129 | Cierre de la orden: cobro, facturación y guardado en historial | FR-TAL-041, FR-TAL-042 | E2 |
| CAP-130 | Expediente por unidad: búsqueda por placa, VIN, serie, cliente o folio; historial de… | FR-TAL-010 | E2 |
| CAP-131 | Garantías otorgadas y activas en refacciones y mano de obra | FR-TAL-043 | E2 |
| CAP-132 | Alerta de próximo servicio preventivo; recomendación de mantenimientos; mantenimiento… | FR-CRM-007, FR-TAL-049 | V1 |
| CAP-133 | Evidencia fotográfica en recepción, durante la reparación y al terminar; diagnóstico… | FR-TAL-008, FR-TAL-015 | E2 |
| CAP-134 | Presupuesto desglosado; aprobación remota del presupuesto y de complementarios | FR-TAL-018, FR-TAL-020, FR-TAL-021, FR-TAL-022 | E2 |
| CAP-135 | WhatsApp de taller: diagnóstico, galería, PDF, estatus, "listo para entrega", ticket o… | FR-TAL-047 | V1 |
| CAP-136 | Recepción móvil en tableta o teléfono | FR-TAL-048 | E2 |
| CAP-140 | Venta sin internet con LAN y servidor local; estado de conectividad visible | FR-SYN-005 | E1 |
| CAP-141 | Identificador global por operación; Outbox/Inbox; estados de sincronización;… | FR-CORE-021, FR-SYN-006, FR-SYN-007, FR-SYN-008 | E1 |
| CAP-142 | Reglas de autoridad del dato y resolución auditable de conflictos | FR-SYN-009 | V1 |
| CAP-143 | Folio provisional offline reconciliable (RN-23) | FR-SYN-013 | V2 |
| CAP-144 | Monitoreo de sucursales: última conexión, versiones, pendientes, errores; tres estados… | FR-SYN-012 | V1 |
| CAP-145 | Sincronización inicial al dar de alta una sucursal | FR-SYN-011 | V1 |
| CAP-146 | Modo emergencia contra servidor central | FR-SYN-014 | FUT |
| CAP-147 | Respaldos automáticos, copias externas cifradas, pruebas de restauración, estado de… | FR-CORE-023 | E1 |
| CAP-148 | Consolidación de ventas e inventario; reportes consolidados | FR-REP-009, FR-SYN-015 | V1 |
| CAP-150 | Reportes locales: ventas (día, periodo, caja, vendedor, producto, marca, categoría),… | FR-REP-001, FR-REP-002, FR-REP-003, FR-REP-004, FR-REP-012 | E1 |
| CAP-151 | Tableros de márgenes por marca y línea; reportes por área con exportación a Excel y PDF | FR-REP-005, FR-REP-006 | E1 |
| CAP-152 | Analítica avanzada: rotación, obsolescencia, pronóstico, rentabilidad por sucursal,… | FR-REP-010 | FUT |
| CAP-160 | Portal público y oferta comercial para captar refaccionarias cliente (M-01) | FR-FUT-001 | FUT |
| CAP-161 | Cotización asistida por WhatsApp (M-08) | FR-FUT-002 | FUT |
| CAP-162 | Partes usadas y reconstruidas: vitrina, grado A–D, vehículo donador, ejemplar único… | FR-AUT-014 | FUT |
| CAP-163 | Agente de IA en WhatsApp para el cliente final (M-13, RN-21, RN-22) | FR-FUT-003 | FUT |
| CAP-164 | Mercado Libre (M-14 no definido; RN-19, RN-20) | FR-FUT-004 | FUT |
| CAP-165 | Contabilidad general con pólizas automáticas (M-22) | FR-FUT-005 | FUT |
| CAP-166 | Tienda en línea propia con WooCommerce, paquetería (M-23) | FR-FUT-006 | FUT |
| CAP-167 | App móvil operativa Android e iOS (M-24) | FR-FUT-007 | FUT |
| CAP-168 | Asistente gerencial por WhatsApp (M-25) | FR-FUT-008 | FUT |
| CAP-169 | Nómina y recursos humanos: listas de raya, acumulados, dispersión, incidencias | FR-FUT-009 | FUT |
| CAP-170 | Catálogo enriquecido externo; decodificación de VIN y placas | FR-AUT-013 | FUT |
| CAP-171 | Reconocimiento visual de piezas e interpretación de voz, con revisión humana | FR-FUT-010 | FUT |
| CAP-172 | Hardware local "Mini Rack", modo kiosko | FR-POS-013 | FUT |

## Resultado

- Capacidades en la línea base: 129. Con requisito destino: 129. Sin destino: 0.
- Entrega más temprana en que cada capacidad empieza a cubrirse: E1: 81, E2: 14, V1: 15, V2: 4, FUT: 15.
- Una capacidad puede cubrirse por partes en varias entregas; la columna indica la primera.
- Los requisitos sin capacidad de origen son nuevos (estado PROPUESTO) y provienen de las brechas de la Fase 1 o de D-15.
