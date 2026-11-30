# Mapa de procesos del negocio

Fase 1 — 2026-11-29

Este documento identifica los procesos principales y el grado en que las fuentes los describen. Es el mapa de primer nivel. Los documentos detallados por área (`procesos-ventas.md`, `procesos-taller.md`, etc.) se elaboran al inicio de la Fase 2, una vez resueltas las decisiones críticas, porque varios flujos dependen de ellas (DP-02, DP-05, DP-18, DP-19).

Definición: **Definido** = las fuentes describen pasos y reglas; **Parcial** = hay funciones sin secuencia ni reglas completas; **Ausente** = no hay nada.

## 1. Administración empresarial

| Proceso | Disparador → resultado | Actores | Estado en fuentes | Fuente |
|---|---|---|---|---|
| Alta y puesta en marcha de una sucursal | Nueva sucursal → sucursal lista para vender con bodegas, cajas, usuarios, folios y catálogo | Administrador | Definido | D-02 §7.1, §3.11 |
| Gestión de usuarios y permisos | Ingreso o cambio de personal → acceso correcto | Administrador | Parcial (sin matriz de permisos) | D-01 §6.3 |
| Enrolamiento y baja de terminales | Equipo nuevo, perdido o retirado → terminal autorizada o bloqueada | Administrador | Definido, con dependencia del portal central | D-02 §13 |
| Cambio de parámetros y precios | Decisión comercial → configuración vigente y auditada | Administrador, gerente | Parcial | D-01 §6.4, D-02 §7.5 |
| Autorización de excepciones | Acción fuera de política → autorización registrada o rechazo | Quien solicita, quien autoriza | Parcial (regla definida, mecanismo no) | RN-12, RN-28 |
| Respaldo y recuperación | Programado o tras una falla → datos restaurados | Administrador | Parcial (sin RPO ni RTO) | D-01 §11.5 |
| Habilitación de módulos | Contratación o cambio de plan → módulo disponible | Administrador | Parcial | D-01 §6.5 |

## 2. Operación comercial y ventas

| Proceso | Disparador → resultado | Actores | Estado en fuentes | Fuente |
|---|---|---|---|---|
| Identificación de la parte | Cliente pide una pieza → parte comercial identificada con existencia y precio | Vendedor | **Definido** | D-02 §3.3–3.5 |
| Cotización | Solicitud → cotización con folio y vigencia; convertida, vencida o perdida | Vendedor | Parcial | D-01 §7.8, RN-07, RN-08 |
| Venta de mostrador | Cliente compra → venta confirmada, pago, salida de inventario, ticket | Vendedor, cajero | **Definido** | D-01 §8.3, D-02 §3.6 |
| Resolución de faltante | No hay existencia suficiente → parcial, traspaso o anticipo | Vendedor | Parcial (falta el anticipo) | RN-11 |
| Apartado y pedido | Cliente reserva o encarga → mercancía reservada o pedida, entregada o liberada | Vendedor | Parcial | D-01 §7.8, §8.6 |
| Cancelación | Error o desistimiento → venta cancelada con autorización | Cajero, supervisor | Parcial | D-01 §8.5 |
| Devolución y cambio | Cliente devuelve → reingreso, reembolso o nota de crédito | Cajero, supervisor | Parcial (política pendiente) | D-01 §8.5, DEC-012 |
| Facturación | Venta → CFDI individual o inclusión en global | Cajero, administrativo | **Definido** | D-07 |
| Apertura, operación y corte de caja | Inicio y fin de turno → corte cuadrado con diferencias registradas | Cajero, supervisor | **Definido** | D-01 §8.1, §8.7 |

## 3. Inventarios

| Proceso | Disparador → resultado | Actores | Estado en fuentes | Fuente |
|---|---|---|---|---|
| Entrada de mercancía | Recepción de compra, traspaso o devolución → existencia actualizada | Almacenista | Definido | D-02 §3.7 |
| Salida de mercancía | Venta, traspaso o merma → existencia actualizada | Almacenista, sistema | Definido | D-02 §3.7 |
| Traspaso entre bodegas o sucursales | Solicitud → mercancía recibida y traspaso cerrado | Almacenistas, gerente | Definido, con tres versiones de estados | C-08 |
| Toma física | Programada → diferencias autorizadas y ajustadas | Almacenista, supervisor | Definido | D-02 §3.7, RN-15 |
| Ajuste y merma | Daño, pérdida o error → movimiento compensatorio autorizado | Almacenista, supervisor | Definido | RN-13 |
| Reabastecimiento | Existencia bajo mínimo → sugerencia de compra o traspaso | Almacenista, comprador | Parcial | D-02 §3.7 |
| Regularización de existencia negativa | Venta en negativo → saldo conciliado | Almacenista | **Ausente** | G-ERP-12 |

## 4. Compras

| Proceso | Disparador → resultado | Actores | Estado en fuentes | Fuente |
|---|---|---|---|---|
| Requisición y cotización a proveedores | Necesidad → proveedor elegido | Comprador | Parcial (solo lista de funciones) | D-01 §7.4 |
| Orden de compra y autorización | Proveedor elegido → orden autorizada | Comprador, gerente | Parcial | D-01 §7.4 |
| Recepción | Llega mercancía → entrada, diferencias y pendientes registrados | Almacenista | Parcial | D-01 §7.4, D-02 §3.7 |
| Devolución a proveedor | Mercancía incorrecta o dañada → salida y nota de crédito | Comprador, almacenista | Parcial | D-01 §7.4 |
| Compra centralizada y distribución | Necesidad de la cadena → compra en bodega central y traspasos | Comprador | Parcial | DEC-009 |
| Actualización de costos y listas de proveedor | Lista nueva → costos y precios sugeridos | Comprador | Parcial | D-01 §7.10 |

## 5. Administración financiera

| Proceso | Disparador → resultado | Actores | Estado en fuentes | Fuente |
|---|---|---|---|---|
| Otorgamiento y control de crédito | Solicitud de crédito → límite asignado; bloqueo por vencimiento | Gerente, administrativo | Parcial | D-02 §3.10 |
| Cobranza y abonos | Saldo pendiente → abono aplicado, estado de cuenta | Cajero, administrativo | Parcial | D-01 §7.9 |
| Cuentas por pagar | Documento de proveedor → pago programado y aplicado | Administrativo | Parcial | D-01 §7.9 |
| Tesorería y conciliación | Cortes y depósitos → efectivo y bancos conciliados | Administrativo | Parcial | D-01 §7.11 |
| Anticipos | Cliente adelanta dinero → anticipo aplicado o devuelto | Cajero | **Ausente** | G-ERP-05 |

## 6. Atención al cliente y CRM

| Proceso | Disparador → resultado | Actores | Estado en fuentes | Fuente |
|---|---|---|---|---|
| Alta y mantenimiento de clientes | Cliente nuevo → cliente registrado sin duplicados | Vendedor, administrativo | Parcial | D-02 §3.10 |
| Seguimiento comercial | Nota o compromiso → acción realizada | Vendedor | Parcial (una línea) | D-01 §7.7 |
| Gestión de prospectos y oportunidades | Contacto nuevo → cliente ganado o perdido | Vendedor | **Ausente** | G-CRM-01, G-CRM-06 |
| Seguimiento de cotizaciones | Cotización abierta → convertida o perdida con motivo | Vendedor | **Ausente** | G-CRM-07 |
| Recordatorio de servicio | Fecha o kilometraje → cliente contactado, cita | Asesor de servicio | Parcial (solo la alerta) | D-02 §5.2 |
| Atención de garantías y reclamaciones | Cliente reclama → resolución registrada | Supervisor | **Ausente** | G-ERP-08, G-TAL-07 |

## 7. Taller

Análisis completo en `01-discovery/analisis-taller.md`.

| Proceso | Disparador → resultado | Actores | Estado en fuentes |
|---|---|---|---|
| Cita | Cliente solicita servicio → cita agendada | Asesor de servicio | **Ausente** |
| Recepción de la unidad | Llega la unidad → orden abierta con ficha de ingreso firmada | Asesor de servicio | Definido |
| Diagnóstico | Orden abierta → hallazgos con evidencia | Mecánico, jefe de taller | Parcial |
| Presupuesto y autorización | Diagnóstico → presupuesto autorizado, parcial o rechazado | Asesor, cliente | Parcial |
| Programación y asignación | Presupuesto autorizado → técnico y bahía asignados | Jefe de taller | Parcial |
| Surtido de refacciones | Línea autorizada → pieza entregada al técnico | Almacenista, mecánico | **Contradictorio** (C-22) |
| Ejecución | Trabajo asignado → actividades registradas con tiempos | Mecánico | Parcial |
| Trabajo adicional | Hallazgo durante la reparación → presupuesto complementario autorizado | Mecánico, asesor, cliente | Parcial |
| Control de calidad | Trabajo terminado → liberación o retrabajo | Jefe de taller | **Ausente** |
| Cierre y cobro | Orden liberada → documento comercial, pago o saldo | Asesor, cajero | Parcial y ambiguo (C-23) |
| Entrega | Pago o crédito → unidad entregada con firma | Asesor | Parcial |
| Garantía y reingreso | Reclamación → orden de garantía ligada a la original | Asesor, jefe de taller | **Ausente** |
| Liquidación de comisiones | Periodo cerrado → comisiones calculadas | Administrativo | Parcial (sin reglas) |

## 8. Operación multisucursal

| Proceso | Disparador → resultado | Actores | Estado en fuentes | Fuente |
|---|---|---|---|---|
| Consulta de existencia en red | Faltante local → sucursal con existencia identificada | Vendedor | Definido (posterior) | D-02 §4.2 |
| Traspaso entre sucursales | Solicitud → mercancía recibida | Almacenistas | Definido | D-01 §7.6 |
| Sincronización | Operación local → operación consolidada sin duplicados | Sistema | Definido en principios | D-01 §10 |
| Distribución de configuración y catálogo | Cambio central → sucursal actualizada con versión completa | Administrador, sistema | Definido | D-02 §7.5 |
| Atención de conflictos de sincronización | Conflicto → resolución auditada | Administrador | Parcial | D-01 §10.4 |
| Contingencia por falla del servidor local | Falla → operación restaurada | Administrador | **Contradictorio** (C-05) | D-01 §5.3 |
| Consolidación y reportes de cadena | Datos sincronizados → reportes con antigüedad visible | Director | Parcial | D-02 §7.9 |

## 9. Lectura del mapa

- De 60 procesos identificados, 16 están definidos, 34 parciales, 8 ausentes y 2 contradictorios.
- Los procesos definidos se concentran en mostrador, catálogo, inventario y fiscal.
- Los ausentes se concentran en CRM, taller (cita, calidad, garantía) y en dos huecos del ERP (anticipos y regularización de negativos).
