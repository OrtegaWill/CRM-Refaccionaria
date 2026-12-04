# Guía de usuario por rol

Qué hace cada puesto y en qué pantalla. Verificada el 2026-12-04 contra las rutas del frontend (`app.routes.ts` y las rutas de cada módulo) y el entorno de producción (`entorno.ts`). Cubre el punto 9.2 de la lista de liberación; los ejercicios paso a paso, con datos de prueba, están en la [guía de prueba](guia-de-prueba.md) y la [guía de caja](guia-prueba-pos.md).

## Para todos

- Cada usuario ve solo lo que sus permisos permiten, y la PC solo abre los módulos que su tipo admite.
- Los permisos descritos aquí son los de los roles de origen **propuestos** (`02-requirements/permisos.md`). Lo que vale en la tienda se consulta en **Administración → Roles**.
- Lo que sale de política pide la autorización de otra persona, en la misma terminal («Autorizar aquí») o en **Administración → Autorizaciones**.
- **Ctrl+K** abre la paleta de comandos; **Esc** cierra paneles y ventanas. Los importes llevan punto decimal.

## Mostrador (rol Vendedor)

| Qué hace | Pantalla |
|---|---|
| Armar el ticket, elegir cliente (F3), buscar producto (F2) | **Venta** |
| Dejar una venta en espera (F8) y recuperarla | **Venta**; **Ventas → En espera** |
| Dejar el documento para que lo cobre la caja | **Venta → Dejar pendiente de cobro** |
| Guardar una cotización y convertirla en venta | **Venta → Guardar como cotización**; **Ventas → Cotizaciones** |
| Pedir un descuento (si excede su límite, autoriza otra persona) | **Venta**, botón «Descuento o precio» del renglón |
| Buscar partes por número, texto o vehículo (Alt+V) | **Catálogo → Buscar partes**; **Catálogo → Partes por vehículo** |
| Consultar existencias | **Existencias → Existencias** |
| Clientes y sus unidades | **Clientes → Terceros**; **Clientes → Unidades** |
| Seguimiento de clientes: sus tareas y cotizaciones | **Seguimiento → Mis tareas**; **Seguimiento → Cotizaciones**; «Mis pendientes» en **Inicio** |

El Vendedor de origen no cobra: la venta la cobra la caja.

## Caja (rol Cajero)

| Qué hace | Pantalla |
|---|---|
| Abrir turno, registrar entradas, salidas y retiros | **Caja → Mi turno** |
| Vender y cobrar (F9), incluso con varias formas de pago | **Venta** |
| Vender a crédito (Alt+C) a un cliente con crédito asignado | **Venta** |
| Cobrar lo que dejó el mostrador | **Caja → Pendientes de cobro** |
| Registrar abonos y reimprimir su comprobante | **Crédito → Abonos** (hace falta turno abierto para mover dinero) |
| Consultar cuentas por cobrar y estado de cuenta | **Crédito → Por cobrar**; **Crédito → Estado de cuenta** |
| Saldos a favor | **Crédito → Saldos a favor** |
| Cancelar (el mismo día) o devolver, con autorización | **Ventas → Documentos** |
| Arqueo a ciegas y corte | **Caja → Mi turno** |
| Consultar turnos | **Caja → Turnos** |

Reabrir un turno (**Caja → Turnos**) y dar de alta cajas (**Caja → Cajas**) requieren otros permisos.

## Almacén (rol Almacenista)

| Qué hace | Pantalla |
|---|---|
| Consultar saldos, reservas y negativos pendientes | **Existencias → Existencias**, **Reservas**, **Negativos pendientes** |
| Recibir mercancía de una compra (sin ver costos) | **Compras → Compras**, abrir la compra, **Recibir** |
| Contar inventario; las diferencias las autoriza otra persona | **Existencias → Conteos** |
| Solicitar ajustes y mermas | **Existencias → Ajustes y mermas** |
| Solicitar y recibir traspasos | **Existencias → Traspasos** |
| Consultar almacenes; mínimos y máximos | **Existencias → Almacenes**, **Mínimos y máximos** |
| Qué resurtir y qué no se mueve | **Existencias → Resurtido**, **Sin movimiento** |

Los movimientos de inventario no se editan ni se borran: se compensan. **Existencia inicial** exige además ver costos, que el Almacenista de origen no tiene; **Valuación** también.

## Compras (rol Comprador)

| Qué hace | Pantalla |
|---|---|
| Registrar compras directas, recibir y devolver al proveedor | **Compras → Compras** (la devolución, dentro de la compra) |
| Relacionar productos con proveedores y revisar costos | **Compras → Productos por proveedor**, **Historial de costos** |
| Proveedores | **Clientes → Terceros** |
| Productos, sus clasificaciones e importación | **Catálogo → Conceptos**, **Clasificaciones**, **Importación** |
| Revisar compatibilidades | **Catálogo → Aplicaciones**, **Referencias cruzadas**, **Vínculos y números alternos** |
| Consultar existencias y resurtido | **Existencias** |

## Administración (Administrador de empresa, Gerente, Supervisor, Administrativo)

Cada acción depende del permiso; no todos estos puestos tienen todas.

| Qué hace | Pantalla |
|---|---|
| Usuarios, roles, sucursales y empresa, PCs | **Administración → Usuarios**, **Roles**, **Sucursales y empresa**, **PCs** |
| Autorizar excepciones y revisar la bitácora | **Administración → Autorizaciones**, **Bitácora** |
| Parámetros, catálogos, series de folios, módulos | **Administración → Parámetros**, **Catálogos**, **Series de folios**, **Módulos** |
| Precios, listas, impuestos, margen mínimo | **Catálogo → Precios**, **Listas de precios**, **Impuestos**, **Margen mínimo** |
| Versiones del catálogo automotriz | **Catálogo → Versiones del catálogo** |
| Reglas de descuento | **Ventas → Reglas de descuento** |
| Línea de crédito de clientes | **Crédito → Crédito de clientes** |
| Clasificaciones de clientes y tipos de unidad | **Clientes → Clasificaciones** |
| Autorizar ajustes, conteos y traspasos | **Existencias** |
| Reabrir turnos, cajas | **Caja → Turnos**, **Cajas** |
| Seguimiento del equipo e indicadores | **Seguimiento → Equipo**, **Indicadores** |
| Reportes y exportación | **Reportes** |

El Administrativo de origen no tiene el permiso de cobrar en caja, así que no registra abonos.

## Lo que no está disponible

| Función | Estado en producción |
|---|---|
| Facturación: **Ventas → Facturas**; **Administración → Configuración fiscal**, **Factura global**, **Cola y pendientes** | Bandera `fis` **apagada**: no aparecen |
| Anticipos: **Ventas → Anticipos** y cobro con anticipo | Bandera `anticipos` **apagada** |
| Taller | Sin pantallas; si la sección aparece, dice que llega en una entrega posterior |

Las demás banderas (`core002`, `terCat`, `inv`, `aut`, `venPos`, `cotizaciones`, `devoluciones`, `com`, `fin`, `crm`, `rep`) vienen encendidas.

Si el servidor no responde, ver el [procedimiento de caída del servidor](procedimiento-caida-del-servidor.md) (borrador).
