# Guía de usuario por rol

Qué hace cada puesto y en qué pantalla. Revisada el 2026-12-04 contra `main` en `43e71d32` (hasta el pull request 125): rutas, pantallas y entorno de producción (`entorno.ts`). Lo que todavía no está en `main` va aparte, en «Pendiente de integrar». Cubre el punto 9.2 de la lista de liberación; los ejercicios paso a paso, con datos de prueba, están en la [guía de prueba](guia-de-prueba.md) y la [guía de caja](guia-prueba-pos.md). El alcance de la versión está en las [notas de la versión](notas-de-version-E1.md).

## Para todos

- Cada usuario ve solo lo que sus permisos permiten, y la PC solo abre los módulos que su tipo admite.
- Los permisos descritos aquí son los de los roles de origen **propuestos** (`02-requirements/permisos.md`). Lo que vale en la tienda se consulta en **Administración → Roles**.
- Lo que sale de política pide la autorización de otra persona, en la misma terminal («Autorizar aquí») o en **Administración → Autorizaciones**.
- **Ctrl+K** abre la paleta de comandos; **Esc** cierra paneles y ventanas. Los importes llevan punto decimal.
- Si el navegador no tiene espacio de almacenamiento, no se envían los cobros ni las operaciones que mueven dinero: la pantalla dice «No se envió nada…». Libere espacio como indique el aviso.
- Si una operación se queda sin respuesta del servidor, no la capture de nuevo: use «Reintentar con los mismos datos» o «Consultar si ya se registró».
- En caja, crédito y anticipos, al salir la sesión o entrar otra persona se limpia lo que estaba capturado. Una respuesta que llega tarde no se le muestra a quien viene después y nada se reenvía solo: lo que quedó sin confirmar se consulta antes de volver a capturarlo.

## Mostrador (rol Vendedor)

| Qué hace | Pantalla |
|---|---|
| Armar el ticket, elegir cliente (F3), buscar producto (F2), consultar precio (F4) | **Venta** |
| Dejar una venta en espera (F8) y recuperarla | **Venta**; **Ventas → En espera** |
| Dejar el documento para que lo cobre la caja | **Venta → Dejar pendiente de cobro** |
| Guardar una cotización y convertirla en venta | **Venta → Guardar como cotización** (Alt+G, con permiso de cotizar); **Ventas → Cotizaciones** |
| Anotar en la cotización la unidad del cliente (opcional; pide también consultar terceros) | **Venta**, con cliente elegido, **Unidad del cliente (opcional)**; se ve en el detalle de la cotización |
| Pedir un descuento (si excede su límite, autoriza otra persona) | **Venta**, botón «Descuento o precio» del renglón |
| Buscar partes por número, texto o vehículo (Alt+V) | **Catálogo → Buscar partes**; **Catálogo → Partes por vehículo** |
| Consultar existencias | **Existencias → Existencias** |
| Clientes y sus unidades | **Clientes → Terceros**; **Clientes → Unidades** |
| Historial de un cliente (cada sección sale según el permiso y los módulos habilitados) | **Clientes → Terceros**, abrir al cliente, **Historial**: «Ventas y devoluciones», «Cotizaciones», «Anticipos», «Seguimiento» y «Facturas» |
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
| Abonos que quedaron sin confirmar: «Cobrar abono» sigue bloqueado hasta saber si quedaron registrados; se consultan todos | **Crédito → Abonos**, panel del abono |
| Consultar cuentas por cobrar y estado de cuenta | **Crédito → Por cobrar**; **Crédito → Estado de cuenta** |
| Saldos a favor | **Crédito → Saldos a favor** |
| Cancelar (el mismo día) o devolver, con autorización | **Ventas → Documentos** |
| Imprimir el comprobante de un reembolso, también tras cerrar el panel o tras consultar | Detalle de la venta, **Ver comprobante de reembolso** o **Ver el reembolso anterior** |
| Recibir, consultar y devolver anticipos de clientes (con turno abierto para mover dinero) | **Ventas → Anticipos**, **Recibir anticipo**; **Ver** |
| Aplicar un anticipo al vender o al cobrar un pendiente | **Venta → Cobrar con anticipo**; **Caja → Pendientes de cobro** |
| Arqueo a ciegas y corte | **Caja → Mi turno** |
| Consultar turnos | **Caja → Turnos** |

Reabrir un turno (**Caja → Turnos**) y dar de alta cajas (**Caja → Cajas**) requieren otros permisos.

## Almacén (rol Almacenista)

| Qué hace | Pantalla |
|---|---|
| Consultar saldos, reservas y negativos pendientes | **Existencias → Existencias**, **Reservas**, **Negativos pendientes** |
| Recibir mercancía de una compra (sin ver costos) | **Compras → Compras**, abrir la compra, **Recibir** |
| Contar inventario; las diferencias las autoriza otra persona | **Existencias → Conteos** |
| Solicitar ajustes y mermas. Sin respuesta: **Reintentar con los mismos datos** o **Consultar si ya se registró**; no se duplica | **Existencias → Ajustes y mermas** |
| Solicitar y recibir traspasos (una solicitud sin respuesta se resuelve igual que en ajustes) | **Existencias → Traspasos** |
| Consultar almacenes; mínimos y máximos | **Existencias → Almacenes**, **Mínimos y máximos** |
| Qué resurtir y qué no se mueve | **Existencias → Resurtido**, **Sin movimiento** |

Los movimientos de inventario no se editan ni se borran: se compensan. No se abre otro conteo de un producto que tenga uno pendiente de autorizar, y una corrección a la baja de una recepción no puede dejar la existencia por debajo de lo reservado: primero se liberan las reservas (DEC-195). **Existencia inicial** exige además ver costos, que el Almacenista de origen no tiene; **Valuación** también.

## Compras (rol Comprador)

| Qué hace | Pantalla |
|---|---|
| Registrar compras directas, recibir y devolver al proveedor | **Compras → Compras** (la devolución, dentro de la compra) |
| Relacionar productos con proveedores y revisar costos | **Compras → Productos por proveedor**, **Historial de costos** |
| Ver qué conviene comprar: lo sugerido de resurtido menos lo pendiente de recibir (solo lista; no crea compras; permiso de registrar compras) | **Compras → Sugerencia de compra** |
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
| Autorizar ajustes, conteos y traspasos; quien contó o solicitó no puede aprobar | **Existencias** |
| Autorizar la devolución de un anticipo (Administrador de empresa, Gerente y Supervisor de origen; no la propia solicitud) | **Ventas → Anticipos** o **Administración → Autorizaciones** |
| Reabrir turnos, cajas | **Caja → Turnos**, **Cajas** |
| Seguimiento del equipo e indicadores | **Seguimiento → Equipo**, **Indicadores** |
| Reportes y exportación | **Reportes** |
| Costos en un reporte de **toda la empresa**: piden `cat.costo.consultar` en todas las sucursales que cubre; si falta en una, no salen costos | **Reportes** |
| Exportación con costos: el permiso se vuelve a mirar al generarla y al descargarla. Si se perdió antes de generar, el archivo sale sin costos o, si estaba ordenado por costo, la exportación queda como «Falló»; un archivo ya generado con costos no se descarga sin el permiso | **Reportes**, panel de exportaciones |

El Administrativo de origen no tiene el permiso de cobrar en caja, así que no registra abonos.

Sin el permiso de consultar costos, la bitácora oculta los costos. Junto al indicador del respaldo puede salir «1 tarea con falla» o «N tareas con falla».

### Paso obligatorio al actualizar: permiso de anticipos en copias de roles

Los roles de origen no se asignan: se asignan copias. **Las copias que ya existan no reciben `ven.anticipo.autorizar` solas.** Antes de usar anticipos, en **Administración → Roles**, agregue ese permiso a las copias de Administrador, Gerente y Supervisor (o copie de nuevo el rol y reasígnelo). Revise también que las copias de quien recibe anticipos tengan `ven.anticipo.recibir`. Sin nadie que pueda autorizar, la devolución se queda sin completar. La autorización de origen no tiene tope de importe.

Permisos: `ven.anticipo.recibir` para ver, recibir, aplicar y solicitar la devolución (de origen: Administrador de empresa, Gerente, Supervisor y Cajero); recibir, devolver en dinero e imprimir piden además `pos.cobro.registrar`.

## Comprobación de datos (quien administra el servidor)

Tras actualizar o restaurar, el comando `verificar-datos` revisa saldos, folios y referencias huérfanas; solo lee y termina con «Resultado: PASA» o con falla. En Windows, como administrador: `<carpeta>\comando.ps1 verificar-datos`; en Linux: `sudo <carpeta>/comando.sh verificar-datos`. No es una pantalla.

## Facturación (construida, apagada en producción)

Solo se ve con la bandera `fis` encendida; hoy se prueba contra el simulador con la [guía de facturación](guia-prueba-facturacion.md).

| Qué hace | Pantalla y botón | Permiso |
|---|---|---|
| Facturar una venta, con vista previa | Cobro o **Ventas → Documentos**, **Facturar**; luego **Ver factura** | `fis.factura.emitir` |
| Venta a «público en general»: facturar a quien la pide (**Buscar a quien pide la factura**, **Elegir**, **Cambiar receptor**). Si nadie la pide, **Irá a la global** | Diálogo **Facturar** | `fis.factura.emitir` y `ter.tercero.consultar` |
| Al corregir y sustituir esa factura: cambiar el receptor o **Conservar el receptor del original** | **Corregir y sustituir** | `fis.factura.cancelar` y `ter.tercero.consultar` para cambiarlo |
| Consultar, descargar XML y PDF | **Ventas → Facturas** | `fis.comprobante.consultar` |
| Cancelar o corregir un comprobante timbrado | Detalle del comprobante, **Cancelar comprobante** o **Corregir y sustituir** | `fis.factura.cancelar` |
| Volver a emitir una nota de crédito rechazada, descartada o cancelada (pide motivo; nunca se repite sola) | **Ventas → Facturas** (casilla **Notas por rehacer**); en el detalle, **Volver a emitir la nota de crédito** | `fis.factura.emitir` |
| Facturar desde el cobro o el detalle de la venta con teclado | **Alt+U**, solo mientras el botón **Facturar** está a la vista | `fis.factura.emitir` |
| Datos fiscales del cliente | **Clientes → Terceros**, ficha, **Datos fiscales** | Permiso de facturación; se oculta con `fis` apagada |
| Sacar de la cola un comprobante sin enviar | Detalle, **Descartar de la cola** | `fis.factura.emitir` |
| Preguntar al proveedor por un envío sin confirmar | Detalle, **Verificar con el proveedor**; si además pide atención, **Resolver a mano** | `fis.factura.cancelar` |
| Cola, avisos y ventas sin comprobante (con **Facturar**) | **Administración → Cola y pendientes** | `fis.comprobante.consultar`; las ventas, `fis.global.emitir` |
| Reanudar la cola detenida | **Cola y pendientes**, **Reanudar** | `fis.emisor.administrar` |
| Factura global | **Administración → Factura global** | `fis.global.emitir` |
| Emisor, certificados, claves y correspondencias | **Administración → Configuración fiscal** | `fis.emisor.administrar` o `fis.clave.administrar` |

**No capture datos fiscales en la ficha del «público en general».** Hoy el sistema lo permite (hallazgo de IT-183; la corrección es IT-214, no integrada). Sin permiso de consultar terceros, la pantalla no reconoce que la venta es al público.

## Lo que no está disponible

| Función | Estado en producción |
|---|---|
| Facturación (tabla anterior) | Bandera `fis` **apagada**: sus pantallas y botones no aparecen. La sección «Facturas» del historial del cliente la arma el servidor, no la bandera |
| Taller | Sin pantallas; si la sección aparece, dice que llega en una entrega posterior |

Las demás banderas (`core002`, `terCat`, `inv`, `aut`, `venPos`, `cotizaciones`, `devoluciones`, `com`, `fin`, `crm`, `rep`, `anticipos`) vienen encendidas.

## Pendiente de integrar (no está en `main` en `43e71d32`)

| Iteración | Quién lo notará | Qué cambiará |
|---|---|---|
| IT-200 e IT-203 | Administración, compras | Importar clientes y proveedores; ficha del tercero en solo lectura con módulo apagado |
| IT-201 e IT-208 | Mostrador | El vehículo de la búsqueda llega a la cotización |
| IT-202 e IT-213 | Administración, almacén | Parámetros de nivel organización, exclusiones de la bandeja de autorizaciones y correcciones a la apertura de inventario |
| IT-209 | Caja | Marca de copia en los reembolsos anteriores |
| IT-210 | Quien administra el servidor | Instalar sobre una base con datos |
| IT-211 e IT-212 | Administración | Bitácora de finanzas y aviso de vencidos; última actividad de la PC |
| IT-214 | Facturación (apagada) | Sin datos fiscales en el «público en general» |
| IT-215 | Administración | Cambiar el margen mínimo pedirá además `cat.precio.administrar` con alcance de empresa |
| IT-216 | Quien consulta al cliente | La sección de seguimiento del historial se limitará a la sucursal de la sesión |

No capacite con esto hasta que se integre.

Si el servidor no responde, ver el [procedimiento de caída del servidor](procedimiento-caida-del-servidor.md) (borrador).
