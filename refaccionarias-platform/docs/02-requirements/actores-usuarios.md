# Actores y usuarios

Fase 2 — 2026-11-29 — Estado: PROPUESTO

Las fuentes traen tres listas de roles distintas (C-10) y ninguna incluye al personal de taller. Aquí se unifican como **actores**; los roles concretos son configurables y se entregan como semilla (DEC-053, `permisos.md`).

## 1. Actores humanos internos

| ID | Actor | Qué hace | Módulos que usa | Alcance típico | Fuente | Estado |
|---|---|---|---|---|---|---|
| ACT-01 | Administrador de plataforma | Da de alta empresas y sucursales, habilita módulos, administra licencias y dispositivos | CORE, SYN | Organización | D-01 §6.3 ("superadministrador"), D-15 §2.4 | CONFIRMADO |
| ACT-02 | Administrador de empresa | Configura parámetros, usuarios, roles, precios y catálogos de su empresa | CORE, CAT, TER | Empresa | D-01 §6.3, D-15 §2.4 | CONFIRMADO |
| ACT-03 | Gerente de sucursal | Autoriza excepciones, consulta reportes, supervisa caja, inventario y taller | Todos, sobre todo consulta y autorización | Sucursal | D-01 §6.3 | CONFIRMADO |
| ACT-04 | Supervisor | Autoriza descuentos, cancelaciones, devoluciones y diferencias en su turno | VEN, POS, INV | Sucursal | D-01 §6.3, D-15 §2.4 | CONFIRMADO |
| ACT-05 | Vendedor de mostrador | Identifica la parte, cotiza y captura la venta | AUT, CAT, VEN, TER, CRM | Sucursal | D-01 §6.3, D-05 §8 | CONFIRMADO |
| ACT-06 | Cajero | Abre turno, cobra, hace cortes | POS | Caja | D-01 §6.3, D-05 §8 | CONFIRMADO |
| ACT-07 | Almacenista | Recibe, surte, traspasa, cuenta; entrega refacciones al taller | INV, COM (recepción) | Almacén | D-01 §6.3, D-05 §8 | CONFIRMADO |
| ACT-08 | Comprador | Compra, da seguimiento a proveedores y costos | COM, TER, INV (consulta) | Empresa o sucursal | D-01 §6.3 | CONFIRMADO |
| ACT-09 | Administrativo | Crédito, cobranza, cuentas por pagar, facturación, tesorería | FIN, FIS, TER | Empresa | D-01 §6.3 ("crédito y cobranza", "facturación") | CONFIRMADO |
| ACT-10 | Asesor de servicio | Agenda, recibe la unidad, presupuesta, obtiene la autorización, entrega | TAL, TER, CRM, VEN (consulta) | Sucursal | D-15 §2.4 | PROPUESTO |
| ACT-11 | Jefe de taller | Asigna técnicos y bahías, valida diagnóstico, libera calidad | TAL, INV (consulta) | Sucursal | D-15 §2.4 | PROPUESTO |
| ACT-12 | Mecánico o técnico | Diagnostica, solicita refacciones, registra actividades y tiempos | TAL (solo sus órdenes) | Órdenes asignadas | D-02 §5.1 ("mecánico"), D-15 §2.4 | CONFIRMADO |
| ACT-13 | Director o dueño | Consulta indicadores y reportes consolidados | REP | Empresa u organización | D-01 §6.3 | CONFIRMADO |
| ACT-17 | Implementador o soporte | Instala, enrola terminales, carga datos iniciales, restaura respaldos | CORE, SYN | Organización, temporal | D-02 §7.1 | PROPUESTO |

D-15 distingue "mecánico" y "técnico". Las fuentes no dan una diferencia operativa, así que se tratan como un solo actor con especialidades (FR-TAL-025).

## 2. Actores externos y automáticos

| ID | Actor | Participación | Estado |
|---|---|---|---|
| ACT-14 | Contador externo | Consulta y descarga de comprobantes fiscales; no opera | PROPUESTO |
| ACT-15 | Cliente | Autoriza presupuestos, firma recepción y entrega. No tiene usuario en E1 ni E2; su aceptación la registra el asesor o se capta en pantalla | CONFIRMADO [D-02 §5.3] |
| ACT-16 | Sistema | Procesos programados: vencimiento de reservas y cotizaciones, bloqueo de crédito, recordatorios, cola de timbrado, sincronización | CONFIRMADO |
| ACT-18 | PAC | Timbrado y cancelación de CFDI | CONFIRMADO; proveedor PENDIENTE (DP-15) |

## 3. Combinaciones frecuentes

En negocios pequeños una persona cubre varios actores. El diseño lo permite porque un usuario puede tener varios roles. Combinaciones que la semilla debe facilitar: vendedor que también cobra (ACT-05 + ACT-06), gerente que también administra (ACT-02 + ACT-03), jefe de taller que también es asesor (ACT-10 + ACT-11).

Restricción que no depende del tamaño del negocio: nadie autoriza su propia excepción (BR-CORE-011). En una sucursal con un solo usuario con facultades, la excepción queda registrada como autoautorizada y aparece en un reporte específico; este comportamiento es un parámetro de empresa.

## 4. Pendiente con el negocio

- Quién cobra en el cliente de validación: el vendedor en su mostrador o una caja separada (DP-08). Condiciona FR-POS-012.
- Si el mecánico usará la aplicación directamente (tableta en el taller) o el jefe de taller captura por él.
