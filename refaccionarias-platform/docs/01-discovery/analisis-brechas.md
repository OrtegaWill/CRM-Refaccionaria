# Análisis de brechas

Fase 1 — 2026-11-29

Compara lo documentado contra cinco referencias: operación de una refaccionaria, operación de un taller, un ERP, un CRM y un núcleo empresarial reutilizable. El taller tiene su propio documento (`analisis-taller.md`); aquí solo se resume.

Todas las brechas están en estado **PROPUESTO**: son observaciones del análisis, no requisitos. Pasan a requisito únicamente si el dueño del producto las acepta. La columna "Acción" indica agregar, modificar o descartar.

Entrega sugerida: **E1** = primera entrega (flujo comercial), **E2** = segunda entrega (taller), **V1** = primera versión comercial, **Fut** = evolución futura.

## 1. Núcleo empresarial (CORE)

| ID | Brecha | Lo que hay | Acción | Entrega |
|---|---|---|---|---|
| G-CORE-01 | No existe la frontera núcleo / giro. Las reglas automotrices están mezcladas con las generales | CAP-001 a CAP-012 dispersas | Modificar: reorganizar sin cambiar reglas | E1 |
| G-CORE-02 | "Empresa" significa a la vez el cliente que compra el sistema y la razón social. Un grupo con dos razones sociales, o un licenciatario con varias empresas, no cabe | D-02 §12.1 | Modificar: definir si hay un nivel de inquilino o grupo sobre la empresa (DP-07) | E1 (decisión de modelo) |
| G-CORE-03 | Gestión de módulos: solo una lista de interruptores. Faltan registro de módulos, dependencias declaradas, y qué pasa con los datos al desactivar | CAP-008 | Agregar | E1 mínimo |
| G-CORE-04 | Licenciamiento: no hay nada. D-02 §4.1 habla de "planes y funciones" para captar clientes | CAP-160 | Agregar (DP-27) | V1 |
| G-CORE-05 | Notificaciones como servicio transversal (interno, correo, mensajería). Solo hay envíos puntuales por WhatsApp y correo de factura | CAP-111, CAP-135 | Agregar | E1 interno y correo; mensajería después |
| G-CORE-06 | Gestión de archivos y documentos: imágenes de producto, fotos de taller, XML y PDF fiscales, firmas. No hay servicio común ni política de almacenamiento local y sincronización de binarios | CAP-023, CAP-133 | Agregar | E1 |
| G-CORE-07 | Catálogos generales: monedas, países, estados, códigos postales, unidades de medida, formas de pago, tipos de documento. Solo se mencionan como parámetros | CAP-006 | Agregar | E1 |
| G-CORE-08 | Permisos: no hay matriz. Falta el alcance de dato (qué sucursales ve un usuario), permisos por tipo de terminal formalizados y delegación de autorizaciones | CAP-003, CAP-004 | Agregar | E1 |
| G-CORE-09 | Autorizaciones: se exige "autorización registrada" en muchos puntos, pero no hay un mecanismo único (solicitud, autorizador presente o remoto, vigencia, evidencia) | CAP-004 | Agregar como servicio transversal | E1 |
| G-CORE-10 | Numeración de documentos: folios por sucursal y serie definidos solo para ventas. Faltan para compras, traspasos, órdenes, cotizaciones, ajustes | CAP-009 | Modificar: servicio general de series | E1 |
| G-CORE-11 | Requisitos no funcionales sin métricas: "responder con rapidez" no es verificable. Faltan accesibilidad, observabilidad, instalación y actualización de sucursales | D-01 §11 | Modificar | Fase 2 |
| G-CORE-12 | Protección de datos personales: solo una mención. Falta aviso de privacidad, consentimiento, retención y derechos del titular (LFPDPPP) | D-01 §11.3 | Agregar | E1 mínimo |
| G-CORE-13 | Migración e importación inicial de datos (clientes, proveedores, existencias, saldos) como capacidad del producto, no solo del proyecto | CAP-030; D-02 §14.8 | Agregar | E1 |
| G-CORE-14 | Actualización de versiones en servidores locales de sucursal: se menciona "administración de versiones", sin mecanismo | D-01 §6.7 | Agregar | E1 (procedimiento), V1 (automatizado) |
| G-CORE-15 | Internacionalización: todo asume México, MXN e IVA. Para un núcleo reutilizable lo fiscal mexicano debe ser un módulo de localización | CAP-041, CAP-110–117 | Modificar: aislar en FIS | E1 (estructura) |

## 2. ERP — operación de la refaccionaria

| ID | Brecha | Lo que hay | Acción | Entrega |
|---|---|---|---|---|
| G-ERP-01 | Entidad común para clientes y proveedores. Hoy son dos maestros sin relación; un taller que compra y vende quedaría duplicado | CAP-070, CAP-080 | Agregar: tercero con roles (DP-22) | E1 |
| G-ERP-02 | Compras completas definidas en D-01 quedaron sin módulo en D-02 | CAP-073 a CAP-078 | Conservar; repartir por entregas (DP-14) | E1 compra directa y recepción; V1 el resto |
| G-ERP-03 | Cuentas por pagar y tesorería sin módulo | CAP-101; D-01 §7.9 | Conservar | V1 |
| G-ERP-04 | Cotizaciones y pedidos sin módulo propio | CAP-103, CAP-104 | Conservar (DP-13) | E1 cotización; V1 pedidos |
| G-ERP-05 | Anticipos: se usan ("faltante con anticipo", anticipos de taller) pero no existen como concepto: recepción, aplicación a un documento, devolución, tratamiento fiscal | CAP-092 | Agregar | E1 si entra RN-11 completa; si no, E2 |
| G-ERP-06 | Servicios como concepto de catálogo. D-02 tiene "catálogo de servicios de taller" dentro del panel administrativo; un núcleo general necesita producto, servicio y concepto comercial diferenciados | CAP-125 | Modificar | E1 (estructura) |
| G-ERP-07 | Unidades de medida y conversiones (pieza, juego, litro, caja). Los fluidos del taller se compran por tambo y se consumen por litro | CAP-022 | Agregar | E1 |
| G-ERP-08 | Garantías de producto vendido en mostrador: D-01 §16 la deja pendiente ("2 semanas"). Falta proceso de reclamación, devolución al proveedor y tratamiento de eléctricos | DEC-012 | Agregar (DP-20) | V1 |
| G-ERP-09 | Lotes y números de serie: ninguna fuente los pide. D-15 pide evaluarlos | — | No agregar por ahora; dejar el modelo extensible. Confirmar con el negocio (baterías, llantas, partes usadas) | Fut |
| G-ERP-10 | Cascos o núcleos (depósito por pieza reconstruible): solo aparecen en partes usadas | CAP-162 | Preguntar al negocio | Fut |
| G-ERP-11 | Kits y productos compuestos (juego de muelles, kit de bujes) | — | Preguntar al negocio | Fut |
| G-ERP-12 | Regularización de la venta en negativo: se permite por excepción, pero no se define cómo se concilia el saldo ni el costo de esa venta | CAP-061 | Agregar regla (DP-10) | E1 |
| G-ERP-13 | Costos: falta el tratamiento de fletes y costos adicionales en el costo promedio, y el costo de una devolución | CAP-057, CAP-075 | Agregar | E1 básico |
| G-ERP-14 | Impuestos: solo IVA general. Faltan tasa 0, exento, frontera, retenciones y objeto de impuesto por concepto | CAP-041 | Agregar al módulo fiscal | E1 mínimo |
| G-ERP-15 | Cancelación de venta ya cobrada o facturada: flujo, plazos y efecto en caja de otro turno | CAP-098 | Agregar | E1 |
| G-ERP-16 | Comisiones de vendedores: hay "rendimiento de vendedores" y comisiones de mecánicos, no de vendedores | CAP-126, CAP-150 | Preguntar al negocio | Fut |
| G-ERP-17 | Gastos de la sucursal más allá de la salida de caja | CAP-100 | Fut junto con contabilidad | Fut |
| G-ERP-18 | Definición de reportes: hay listas de nombres, sin fórmulas, filtros ni origen de datos | CAP-150, CAP-151 | Modificar | Fase 2 |
| G-ERP-19 | Punto de mostrador: D-01 menciona "3 puntos de mostrador" además de las cajas. No se define si el vendedor arma la venta y el cajero cobra | D-01 §2 | Preguntar al negocio (DP-08) | E1 |
| G-ERP-20 | Clientes: falta control de duplicados (por RFC, teléfono), varios contactos y direcciones por cliente, y cliente genérico "público en general" formalizado | CAP-080 | Agregar | E1 |

## 3. CRM

Estado de partida: el CRM documentado se reduce a "notas comerciales y seguimiento" (CAP-083) y a consultas de historial. **Todo lo siguiente es brecha.**

| ID | Brecha | Acción | Entrega |
|---|---|---|---|
| G-CRM-01 | Prospectos: registro, origen, calificación y conversión a cliente sin duplicar | Agregar | V1 |
| G-CRM-02 | Contactos: varias personas por cliente, con rol y medio preferido | Agregar (comparte con TER) | E1 en TER |
| G-CRM-03 | Segmentación: por tipo, giro, volumen, zona, etiquetas. Hoy solo hay "tipo de cliente" para precios | Agregar | V1 |
| G-CRM-04 | Historial de interacciones: llamadas, visitas, mensajes y notas con fecha, autor y resultado | Agregar | E2 básico (nota y actividad) |
| G-CRM-05 | Actividades, tareas y recordatorios con responsable y vencimiento | Agregar | E2 básico |
| G-CRM-06 | Oportunidades y embudos: etapas, monto, probabilidad, motivo de pérdida | Agregar | V1 |
| G-CRM-07 | Seguimiento de cotizaciones: cotizaciones abiertas por vencer, convertidas y perdidas | Agregar; es el punto de unión natural con ventas | E1 como consulta; V1 como proceso |
| G-CRM-08 | Recordatorios de servicio: "próximo servicio preventivo" existe como alerta de taller (CAP-132); falta convertirlo en actividad de seguimiento | Agregar integración TAL → CRM | E2 |
| G-CRM-09 | Consentimiento de comunicación por canal: solo se menciona para WhatsApp (D-01 §9.4) | Agregar | V1 |
| G-CRM-10 | Vista única del cliente: compras, cotizaciones, saldo, vehículos, órdenes de servicio, garantías e interacciones en un lugar | Agregar (consulta que compone datos de otros módulos) | E1 parcial; E2 con taller |
| G-CRM-11 | Indicadores: conversión de cotizaciones, clientes nuevos y recurrentes, clientes inactivos, valor por cliente | Agregar | V1 |
| G-CRM-12 | Campañas y comunicación masiva | No pedir por ahora | Fut |
| G-CRM-13 | Independencia de inventarios: D-15 exige que el CRM funcione sin inventarios. No hay conflicto porque el CRM aún no existe; es una restricción de diseño | Restricción | Fase 3 |

Observación: el repositorio se llama "CRM-Refaccionaria", pero las fuentes no contienen un CRM. Antes de la Fase 2 conviene que el dueño del producto fije la profundidad esperada (DP-09). La recomendación es un CRM operativo mínimo ligado a cotizaciones y taller en las primeras entregas, y el CRM comercial completo (prospectos, embudo) en la primera versión comercial.

## 4. Taller (resumen)

Detalle en `analisis-taller.md`. Las fuentes cubren bien la recepción, la mano de obra, la evidencia fotográfica y el expediente. Las brechas principales son:

| ID | Brecha |
|---|---|
| G-TAL-01 | No hay máquina de estados formal ni transiciones, restricciones o cancelación |
| G-TAL-02 | No se separan orden de servicio, consumo de inventario y documento comercial (C-22, C-23) |
| G-TAL-03 | Agenda, citas y capacidad no existen |
| G-TAL-04 | Control de calidad y pruebas no existen |
| G-TAL-05 | Autorización parcial, rechazo de conceptos e historial de versiones del presupuesto |
| G-TAL-06 | Ciclo de la refacción en taller: solicitud, surtido, entrega al técnico, devolución de sobrante, sustitución |
| G-TAL-07 | Garantías: solo consulta; faltan reclamación, reingreso y costo |
| G-TAL-08 | Servicios externos (trabajos enviados a terceros) |
| G-TAL-09 | Anticipos de taller |
| G-TAL-10 | Técnicos: especialidades, disponibilidad, varios técnicos por orden, tiempo estimado frente a real |
| G-TAL-11 | Cambio de propietario del vehículo conservando historial |
| G-TAL-12 | Roles de taller y tablero de control |
| G-TAL-13 | Indicadores sin fórmula |

## 5. Elementos a descartar o no incorporar

| Elemento | Fuente | Estado | Motivo |
|---|---|---|---|
| Venta a bordo y reparto | D-02 §6 | DESCARTADO | Decisión explícita en la fuente |
| Reparto anterior de agentes | D-04 | OBSOLETO | Reemplazado |
| Microservicios | D-15 §4 | No incorporar | Sin necesidad demostrada |
| Portal Laravel como segunda base de código | D-01 §4 | PENDIENTE (DP-03) | Duplicaría reglas de negocio |
| Modo emergencia en el MVP | D-02 §13.5 | PENDIENTE (DP-05) | No probado; riesgo de inconsistencia |
| Lotes y series, kits, cascos | D-15 §F | No incorporar hasta confirmar necesidad | Ninguna fuente de negocio los pide |

## 6. Conclusión

- El ERP comercial está definido en un 70–80 % a nivel de capacidades; la brecha es de **organización** (módulos sin dueño) más que de contenido.
- El núcleo requiere **diseño nuevo**, sobre todo en multi-empresa, módulos, autorizaciones y documentos.
- El CRM requiere **definición desde cero** y una decisión de profundidad.
- El taller requiere **profundización**: lo existente es una lista de funciones, no un proceso.
