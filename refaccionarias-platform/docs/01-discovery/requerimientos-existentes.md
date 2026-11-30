# Requerimientos existentes — línea base a preservar

Fase 1 — 2026-11-29

Este documento lista las capacidades funcionales **ya definidas en las fuentes**. Es la línea base contra la que se verificará, en la Fase 2, que ninguna funcionalidad del sistema de refaccionarias se pierda al pasar a la plataforma. Cada capacidad se convertirá en uno o más requisitos FR con referencia a su CAP.

- "Marca en fuente" es la prioridad que le da D-02 (MVP, Posterior) o la fase de D-01.
- "Módulo destino" es PROPUESTO; ver `propuesta-modularizacion.md`.
- Nivel de detalle: una fila por grupo coherente de opciones. El desglose línea por línea se hace en la Fase 2.

## 1. Administración, seguridad y configuración

| ID | Capacidad | Fuente | Marca en fuente | Módulo destino |
|---|---|---|---|---|
| CAP-001 | Alta y mantenimiento de empresa, sucursales, bodegas y cajas; activar, suspender y dar de baja sucursales; historial de cambios | D-01 §6.1, D-02 §3.9, §7.1–7.2 | MVP (P0) | CORE |
| CAP-002 | Usuarios: crear, editar, bloquear, desactivar; asignación a sucursales y cajas; políticas de contraseña; historial de accesos y sesiones | D-01 §6.3, D-02 §3.10, §7.2 | MVP (P0) | CORE |
| CAP-003 | Roles globales o por sucursal; permisos por módulo y acción; permisos por acción sensible (descuento, precio, cancelación, ajuste) | D-01 §6.3, D-02 §3.10 | MVP (P0) | CORE |
| CAP-004 | Autorización registrada para acciones fuera de política, con autorizador y motivo | D-02 §3.6, §3.10, RN-12, RN-28 | MVP | CORE |
| CAP-005 | Bitácora: quién hizo qué y cuándo, con valores anterior y nuevo | D-01 §6.7, D-02 §3.10, D-05 §8 | MVP | CORE |
| CAP-006 | Parámetros globales y excepciones por sucursal: moneda, zona horaria, impuestos, tipos de pago, políticas de descuento, devolución, stock, tickets | D-01 §6.4, D-02 §7.4 | MVP parcial | CORE |
| CAP-007 | Configuración versionada, publicada completa y auditada; una versión parcial nunca se aplica | D-01 §6.4, D-02 §7.5 | Posterior (P5) | CORE + SYN |
| CAP-008 | Habilitación gradual de módulos por empresa o sucursal, sin activar lo que no tiene dependencias instaladas | D-01 §6.5, D-02 §7.6 | Posterior (P5) | CORE |
| CAP-009 | Series de folios por sucursal, consecutivos y sin colisiones | D-02 §3.9, §12.3 | MVP (P0) | CORE |
| CAP-010 | Dispositivos: registro, enrolamiento por código, token por terminal, bloqueo y revocación, permiso por tipo de terminal, registro de dispositivo en cada operación | D-01 §6.2, D-02 §7.3, §13 | MVP (P0) | SYN / CORE |
| CAP-011 | Aislamiento multi-empresa y multi-sucursal; sucursal tomada del token | D-02 §12 | MVP (P0) | CORE |
| CAP-012 | Bloqueo por inactividad; gestión de sesiones | D-01 §8.1, §11.3 | Fase 1 de D-01 | CORE |

## 2. Catálogo de autopartes (extensión automotriz)

| ID | Capacidad | Fuente | Marca en fuente | Módulo destino |
|---|---|---|---|---|
| CAP-020 | Catálogo OEM de aplicaciones: árbol marca, modelo, año, motor; categorías, grupos y tipos de parte; partes OEM por combinación exacta | D-02 §3.1 | MVP (P1) | AUT |
| CAP-021 | Importación del catálogo por paquetes versionados, idempotente, sin versiones parciales activas (RN-24) | D-02 §3.1, D-06 §7 | MVP (P1) | AUT |
| CAP-022 | Parte comercial: SKU único, código de barras, nombre, marca de parte, tipo, unidad, costo de referencia, activar y desactivar | D-02 §3.2, D-01 §7.1 | MVP (P1) | CAT |
| CAP-023 | Atributos ampliados del producto: códigos secundarios, descripción detallada, subcategoría, presentación, imágenes, documentos, peso, dimensiones, estado (activo, descontinuado, sustituido) | D-01 §7.1 | Fase 1 de D-01 | CAT |
| CAP-024 | Números alternos, vínculo comercial ↔ OEM (muchos a muchos), varias opciones comerciales por OEM (original, OEM, genérica) | D-02 §3.2 | MVP (P1) | AUT |
| CAP-025 | Referencias cruzadas bidireccionales en búsqueda y sustitución direccional (RN-04) | D-06 §5 | MVP (P1) | AUT |
| CAP-026 | Compatibilidad solo por tabla de aplicaciones, con posición, lado, fuente y versión; revisión humana; marca "verificar" (RN-01) | D-01 §7.2, D-06 §2 | MVP (P1) | AUT |
| CAP-027 | Buscador: número normalizado (RN-03), VIN, placa, texto libre con sinónimos del giro, código de barras, sugerencias, desambiguación, prioridad por vehículo en contexto, manejo de cero resultados | D-02 §3.3, D-06 §4 | MVP (P1) | AUT (sobre búsqueda general de CAT) |
| CAP-028 | Navegación vehicular guiada en 8 pasos, motor obligatorio (RN-02), regiones | D-02 §3.4 | MVP (P1) | AUT |
| CAP-029 | Ficha de parte: aplicaciones, alternativas, posición y lado, sustituto vigente, bloque de disponibilidad, derivar a cotización | D-02 §3.5 | MVP (P1) | AUT |
| CAP-030 | Importación masiva de productos desde Excel o CSV con validación de duplicados | D-01 §7.1 | Fase 1 de D-01 | CAT |
| CAP-031 | Historial de cambios de producto, de costos y de precios | D-01 §7.1, §7.10 | Fase 1–2 de D-01 | CAT |

## 3. Precios y promociones

| ID | Capacidad | Fuente | Marca en fuente | Módulo destino |
|---|---|---|---|---|
| CAP-040 | Listas de precios por tipo de cliente (mostrador, taller, flotilla, mayoreo, distribuidor) y listas especiales por perfil | D-01 §7.10, D-02 §3.9 | MVP (P0) | CAT |
| CAP-041 | Precios en MXN con IVA incluido o desglosado según configuración | D-02 §3.9 | MVP | CAT + FIS |
| CAP-042 | Cambios de precio solo a ventas nuevas (RN-25); versión y vigencia | D-02 §3.9 | MVP | CAT |
| CAP-043 | Precios por sucursal dentro de la política de la empresa (RN-26) | D-02 §4.7 | Posterior (P6) | CAT |
| CAP-044 | Márgenes mínimos; autorización de venta bajo margen | D-01 §7.10, D-02 §3.6 | MVP | CAT + VEN |
| CAP-045 | Descuentos por cliente (con vigencia y tope), producto, categoría, volumen, promoción y manual; no acumulables, se aplica el mayor | D-02 §3.6, §3.10, D-05 §4 | MVP | VEN |
| CAP-046 | Promociones con vigencia | D-01 §7.10 | Fase 2 de D-01 | CAT |
| CAP-047 | Historial de precios de compra por proveedor y margen sugerido por proveedor; importación de listas de proveedores | D-02 §3.2, D-01 §7.10 | MVP (P1) | COM |

## 4. Inventario

| ID | Capacidad | Fuente | Marca en fuente | Módulo destino |
|---|---|---|---|---|
| CAP-050 | Movimientos inmutables con compensación referenciada (RN-13); todo movimiento nace de un documento | D-01 §7.5, D-02 §3.7, D-05 §6 | MVP (P2) | INV |
| CAP-051 | Tipos de movimiento: entrada por compra, traspaso y devolución; salida por venta, traspaso y merma; ajuste por toma física; apartado y liberación | D-02 §3.7 | MVP | INV |
| CAP-052 | Existencia como saldo por parte, sucursal y bodega (RN-14); disponible, reservado, comprometido y en tránsito | D-01 §7.5, D-05 §6 | MVP | INV |
| CAP-053 | Ubicaciones: bodega, zona, pasillo, anaquel, nivel, posición | D-02 §3.7 | MVP | INV |
| CAP-054 | Mínimos, máximos y punto de reorden por parte y sucursal; alertas; sugerencia de compra o traspaso | D-01 §7.5, D-02 §3.7 | MVP | INV |
| CAP-055 | Toma física ciega por zona, completa o cíclica; diferencias con autorización y folio (RN-15) | D-01 §7.5, D-02 §3.7 | MVP | INV |
| CAP-056 | Kardex por parte, bodega y fecha | D-02 §3.7 | MVP | INV |
| CAP-057 | Costo promedio o último costo; valuación del inventario | D-01 §7.5, D-02 §3.7 | MVP | INV |
| CAP-058 | Traspasos con folio y estados; salida en origen y entrada en destino ligadas; faltantes y daños; en tránsito no disponible | D-01 §7.6, D-02 §3.7, D-05 §6 | MVP básico; red completa posterior | INV |
| CAP-059 | Apartados con vigencia y folio desde cotización o POS; liberación de vencidos | D-01 §7.8, D-02 §4.2 | Posterior (P3) | INV + VEN |
| CAP-060 | Productos sin movimiento y de baja rotación; pronóstico por demanda | D-01 §7.5, D-02 §3.7 | MVP listado; pronóstico posterior | INV / REP |
| CAP-061 | Venta en negativo solo con permiso expreso y registro (RN-16) | D-02 §3.6 | MVP | INV + VEN |
| CAP-062 | Reservar o descargar refacciones e insumos de una orden de servicio | D-02 §3.7, §5.1 | Listado en MVP; taller posterior | INV + TAL |
| CAP-063 | Disponibilidad en red: existencia por sucursal, sucursal más cercana, ofrecer traspaso con tiempo estimado | D-02 §4.2 | Posterior (P3) | INV + SYN |

## 5. Compras y proveedores

| ID | Capacidad | Fuente | Marca en fuente | Módulo destino |
|---|---|---|---|---|
| CAP-070 | Proveedores: datos fiscales y comerciales, contactos, direcciones, condiciones de pago, plazos de entrega | D-01 §7.3, D-02 §3.7 | MVP básico | TER |
| CAP-071 | Catálogo proveedor-producto: códigos y costos por proveedor, proveedor principal y alternativos | D-01 §7.1, §7.3 | Fase 1 de D-01 | COM |
| CAP-072 | Compra con folio, proveedor y líneas; al recibir genera entradas | D-02 §3.7 | MVP | COM |
| CAP-073 | Solicitudes de compra, cotizaciones a proveedores y su comparación | D-01 §7.4 | Fase 1 de D-01; **sin módulo en D-02** | COM |
| CAP-074 | Órdenes de compra con autorización por monto o rol; recepción total o parcial; diferencias; pendiente de entrega | D-01 §7.4 | Fase 1 de D-01; **sin módulo en D-02** | COM |
| CAP-075 | Devoluciones a proveedor, notas de crédito, costos adicionales y fletes | D-01 §7.4 | **Sin módulo en D-02** | COM |
| CAP-076 | Sugerencias de resurtido por mínimos, máximos, rotación y tiempo de entrega | D-01 §7.4, D-02 §3.7 | MVP | COM |
| CAP-077 | Compra centralizada y distribución a sucursales; bodega central | D-01 §7.4, D-05 §6 | Posterior | COM + INV |
| CAP-078 | Evaluación de cumplimiento y tiempos de entrega de proveedores | D-01 §7.3 | **Sin módulo en D-02** | COM |

## 6. Clientes, crédito y cobranza

| ID | Capacidad | Fuente | Marca en fuente | Módulo destino |
|---|---|---|---|---|
| CAP-080 | Clientes de mostrador, talleres, flotillas y empresas; datos de contacto y fiscales | D-01 §7.7, D-02 §3.10 | MVP (P0) | TER |
| CAP-081 | Historial de ventas, cotizaciones, devoluciones y facturas del cliente | D-01 §7.7, D-02 §3.10 | MVP | TER (consulta) |
| CAP-082 | Vehículos del cliente: vehículo, VIN, placas | D-01 §7.7, D-02 §3.10 | MVP | AUT |
| CAP-083 | Notas comerciales y seguimiento | D-01 §7.7 | Fase 1 de D-01 | CRM |
| CAP-084 | Líneas de crédito: límite, saldo, bloqueo automático por vencimiento; crédito compartido por empresa | D-01 §7.7, §16, D-02 §3.10 | MVP en D-02; excluido en D-03 | FIN |
| CAP-085 | Cuentas por cobrar: ventas a crédito, abonos, antigüedad de saldos, estado de cuenta, seguimiento de cobranza | D-01 §7.9 | Fase 2 de D-01 | FIN |
| CAP-086 | Flotillas: consumo por vehículo, facturación consolidada | D-02 §4.7 | Posterior (P6) | VEN + FIS |

## 7. Ventas, POS y caja

| ID | Capacidad | Fuente | Marca en fuente | Módulo destino |
|---|---|---|---|---|
| CAP-090 | Apertura de turno con fondo inicial; identificación de sucursal, terminal y usuario | D-01 §8.1 | MVP | POS |
| CAP-091 | Venta de mostrador: agregar por búsqueda o escáner, cantidades, asociar cliente, quitar partidas, confirmar | D-01 §8.3, D-02 §3.6 | MVP | POS + VEN |
| CAP-092 | Validar existencia antes de cobrar; resolver faltante con venta parcial, traspaso o anticipo (RN-11) | D-02 §3.6 | MVP | VEN |
| CAP-093 | Precio distinto al de lista con motivo y autorizador | D-02 §3.6 | MVP | VEN |
| CAP-094 | Cobro en efectivo con cambio, tarjeta, transferencia, mixto, parcial y a crédito; estados del pago; el pago electrónico requiere confirmación | D-01 §8.4, D-02 §3.6 | MVP | POS + FIN |
| CAP-095 | Venta atómica: cabecera, partidas, pagos y movimientos en una transacción; snapshot de descripción, precio e impuestos | D-01 §3, §11.4 | MVP | VEN |
| CAP-096 | Ticket impreso o digital; reimpresión; consulta de tickets anteriores | D-01 §8.5, D-02 §3.6 | MVP | POS |
| CAP-097 | Venta pendiente y recuperación | D-01 §8.3 | Fase 1 de D-01 | POS |
| CAP-098 | Cancelación con autorización y motivo | D-01 §8.5 | MVP | VEN |
| CAP-099 | Devolución total o parcial por folio, cambio de producto, reingreso a inventario | D-01 §8.5, D-02 §3.6 | MVP | VEN |
| CAP-100 | Control de caja: entradas, salidas, retiros, arqueo, corte por usuario y turno, diferencias con autorización, reapertura auditada | D-01 §8.7, D-02 §3.6 | MVP | POS |
| CAP-101 | Tesorería: ingresos y egresos, depósitos, consolidación de cortes, conciliación de pagos | D-01 §7.11 | Fase 1–2 de D-01; **sin módulo en D-02** | FIN |
| CAP-102 | Teclas rápidas: buscar, cotizar, cobrar, facturar | D-02 §3.6 | MVP | POS |
| CAP-103 | Cotizaciones con folio, vehículo, vigencia y precio firme; conversión a pedido o venta sin recapturar (RN-07, RN-08) | D-01 §7.8, D-02 §4.3 | Posterior (P3) en D-02 | VEN |
| CAP-104 | Pedidos: fecha prometida, surtido parcial, piezas por conseguir, notificar disponibilidad | D-01 §7.8, §8.6 | Fase 2 de D-01; **sin módulo en D-02** | VEN |
| CAP-105 | Cobrar una orden de servicio cerrada sin recapturar líneas | D-02 §3.6 | Listado en MVP | POS + TAL |
| CAP-106 | Periféricos: impresora de tickets, lector, cajón, terminal de pago | D-01 §4.1, D-02 §4.4 | MVP parcial | POS |

## 8. Fiscal (México)

| ID | Capacidad | Fuente | Marca en fuente | Módulo destino |
|---|---|---|---|---|
| CAP-110 | Datos fiscales del cliente y validación contra constancia | D-02 §3.8 | MVP | FIS + TER |
| CAP-111 | Factura individual desde la venta vía PAC; PDF y XML; envío por correo; impresión | D-02 §3.8 | MVP | FIS |
| CAP-112 | Clave de producto o servicio y unidad SAT por tipo de parte | D-02 §3.8 | MVP | FIS |
| CAP-113 | Un folio, una factura (RN-18); factura global por periodo (RN-17) | D-07 | MVP | FIS |
| CAP-114 | Nota de crédito por devolución; cancelación con motivo y sustitución; bitácora fiscal | D-07 §7 | MVP | FIS |
| CAP-115 | Cola de timbrado pendiente para ventas sin internet | D-02 §3.8, D-07 §8 | MVP | FIS |
| CAP-116 | Ticket con QR de autofacturación; complementos de pago | D-02 §3.8 | Listado en MVP | FIS |
| CAP-117 | Facturar una orden de servicio con mano de obra y piezas | D-02 §3.8 | Listado en MVP | FIS + TAL |

## 9. Taller

| ID | Capacidad | Fuente | Marca en fuente | Módulo destino |
|---|---|---|---|---|
| CAP-120 | Orden de servicio con folio; datos de la unidad (vehículo, VIN, placa, kilometraje, horas de uso); gasolina; condiciones; fallas reportadas | D-02 §5.1 | Posterior (P4) | TAL |
| CAP-121 | Ficha de ingreso de vehículo, maquinaria o equipo; checklist dinámico por tipo de equipo; inventario de pertenencias; firma digital; comprobante de recepción | D-02 §5.1 | Posterior (P4) | TAL |
| CAP-122 | Asignar mecánico responsable y bahía | D-02 §5.1 | Posterior (P4) | TAL |
| CAP-123 | Ocho estatus de la orden: recepción, diagnóstico, cotizado, en proceso, esperando refacción, concluido, listo para entrega, entregado | D-02 §5.1 | Posterior (P4) | TAL |
| CAP-124 | Bitácora por orden; técnicos, insumos, actividades y tiempos; control de tiempos por mecánico | D-02 §5.1 | Posterior (P4) | TAL |
| CAP-125 | Mano de obra de catálogo y libre; autorización bajo precio mínimo; líneas ilimitadas; líneas separadas si se repite | D-02 §5.1, §3.9 | Posterior (P4); catálogo de servicios listado en MVP (M-17) | TAL + CAT |
| CAP-126 | Comisiones a mecánicos según mano de obra operada | D-02 §5.1 | Posterior (P4) | TAL |
| CAP-127 | Estadísticas: servicios más solicitados, rentabilidad por taller | D-02 §5.1 | Posterior (P4) | REP |
| CAP-128 | Catálogo de servicios de muelles | D-02 §5.1 | Posterior (P4) | Datos semilla de Juquilita |
| CAP-129 | Cierre de la orden: cobro, facturación y guardado en historial | D-02 §5.1 | Posterior (P4) | TAL + VEN |
| CAP-130 | Expediente por unidad: búsqueda por placa, VIN, serie, cliente o folio; historial de servicios, refacciones, costos, observaciones | D-02 §5.2 | Posterior (P4) | TAL |
| CAP-131 | Garantías otorgadas y activas en refacciones y mano de obra | D-02 §5.2, §3.10 | Posterior (P4) | TAL |
| CAP-132 | Alerta de próximo servicio preventivo; recomendación de mantenimientos; mantenimiento programado por unidad de flotilla | D-02 §5.2, §4.7 | Posterior | TAL + CRM |
| CAP-133 | Evidencia fotográfica en recepción, durante la reparación y al terminar; diagnóstico con fotos por hallazgo | D-02 §5.3 | Posterior (P4) | TAL |
| CAP-134 | Presupuesto desglosado; aprobación remota del presupuesto y de complementarios | D-02 §5.3 | Posterior (P4) | TAL |
| CAP-135 | WhatsApp de taller: diagnóstico, galería, PDF, estatus, "listo para entrega", ticket o factura | D-02 §5.3 | Posterior (P4) | TAL + mensajería |
| CAP-136 | Recepción móvil en tableta o teléfono | D-02 §6.3 | Posterior (P5) | TAL |

## 10. Sincronización, operación y portal

| ID | Capacidad | Fuente | Marca en fuente | Módulo destino |
|---|---|---|---|---|
| CAP-140 | Venta sin internet con LAN y servidor local; estado de conectividad visible | D-01 §8.8 | Principio obligatorio en D-01; "posterior" en D-02 | SYN / arquitectura |
| CAP-141 | Identificador global por operación; Outbox/Inbox; estados de sincronización; reintentos sin duplicar; cola de revisión | D-01 §10, D-02 §7.8 | Posterior (P5) | SYN |
| CAP-142 | Reglas de autoridad del dato y resolución auditable de conflictos | D-01 §10.4 | Posterior (P5) | SYN |
| CAP-143 | Folio provisional offline reconciliable (RN-23) | D-02 §4.4 | Posterior (P3) | SYN |
| CAP-144 | Monitoreo de sucursales: última conexión, versiones, pendientes, errores; tres estados diferenciados; frescura del dato | D-01 §6.6, D-02 §7.7 | Posterior (P5) | SYN |
| CAP-145 | Sincronización inicial al dar de alta una sucursal | D-02 §7.1 | Posterior (P5) | SYN |
| CAP-146 | Modo emergencia contra servidor central | D-02 §13.5 | Posterior | SYN |
| CAP-147 | Respaldos automáticos, copias externas cifradas, pruebas de restauración, estado de respaldos | D-01 §11.5 | Fase 1 de D-01 | Operación |
| CAP-148 | Consolidación de ventas e inventario; reportes consolidados | D-02 §7.9 | Posterior (P5) | REP + SYN |

## 11. Reportes

| ID | Capacidad | Fuente | Marca en fuente | Módulo destino |
|---|---|---|---|---|
| CAP-150 | Reportes locales: ventas (día, periodo, caja, vendedor, producto, marca, categoría), margen, más vendidos, sin rotación, existencias y valuación, por agotarse, compras, pendientes, cartera, descuentos, devoluciones, diferencias de caja, rendimiento de vendedores | D-01 §7.13 | Fase 2 de D-01 | REP |
| CAP-151 | Tableros de márgenes por marca y línea; reportes por área con exportación a Excel y PDF | D-02 §3.9 | MVP parcial | REP |
| CAP-152 | Analítica avanzada: rotación, obsolescencia, pronóstico, rentabilidad por sucursal, anomalías | D-01 §9.7 | Posterior | REP |

## 12. Capacidades posteriores que deben seguir en el mapa del producto

| ID | Capacidad | Fuente | Módulo destino |
|---|---|---|---|
| CAP-160 | Portal público y oferta comercial para captar refaccionarias cliente (M-01) | D-02 §4.1 | Sitio comercial de la plataforma |
| CAP-161 | Cotización asistida por WhatsApp (M-08) | D-02 §4.3 | Mensajería + VEN |
| CAP-162 | Partes usadas y reconstruidas: vitrina, grado A–D, vehículo donador, ejemplar único (M-09, RN-09, RN-10) | D-02 §4.5 | Extensión AUT |
| CAP-163 | Agente de IA en WhatsApp para el cliente final (M-13, RN-21, RN-22) | D-02 §4.8 | Mensajería |
| CAP-164 | Mercado Libre (M-14 no definido; RN-19, RN-20) | D-05 §3 | Canales |
| CAP-165 | Contabilidad general con pólizas automáticas (M-22) | D-02 §6.1 | Contabilidad |
| CAP-166 | Tienda en línea propia con WooCommerce, paquetería (M-23) | D-02 §6.2 | Canales |
| CAP-167 | App móvil operativa Android e iOS (M-24) | D-02 §6.3 | Canal móvil |
| CAP-168 | Asistente gerencial por WhatsApp (M-25) | D-02 §6.4 | Mensajería + REP |
| CAP-169 | Nómina y recursos humanos: listas de raya, acumulados, dispersión, incidencias | D-02 §9 | Nómina |
| CAP-170 | Catálogo enriquecido externo; decodificación de VIN y placas | D-01 §9.1–9.2 | Extensión AUT |
| CAP-171 | Reconocimiento visual de piezas e interpretación de voz, con revisión humana | D-01 §9.5 | Mensajería / IA |
| CAP-172 | Hardware local "Mini Rack", modo kiosko | D-02 §4.4 | Operación |

Total: 129 capacidades.
