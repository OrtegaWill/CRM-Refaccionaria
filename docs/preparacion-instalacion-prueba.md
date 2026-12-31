# Preparación de una instalación nueva para probar el POS

Lista de lo que hay que configurar, en orden, después de instalar el paquete de `main`. Complementa [guia-prueba-pos.md](guia-prueba-pos.md) (qué paquete usar y qué probar). Los valores ficticios paso a paso ya están en la sección 2 de [guia-de-prueba.md](guia-de-prueba.md); la instalación, en [guia-instalacion-windows.md](guia-instalacion-windows.md).

Leído del código y de las migraciones en el commit `8bb3b2ed`; **no probado en una instalación**. Verifique que el paquete que descargue corresponda a la versión que quiere probar.

**NI** = dato del negocio: no se inventa. En una prueba se usa un valor ficticio evidente; en operación lo entrega el negocio.

## Qué viene sembrado y qué no

| Viene | De dónde |
|---|---|
| Organización, empresa, sucursal, usuario administrador con copia del rol «Administrador de empresa» (alcance de empresa) y contraseña temporal de 48 h | comando `primera-configuracion`, con lo que usted escriba en el instalador |
| Series de folios de la sucursal | el mismo comando |
| Roles de origen: Administrador de empresa, Gerente de sucursal, Supervisor, Vendedor, Cajero, Almacenista, Comprador, Administrativo, Dirección (consulta) | migraciones `core/0003` y `core/0012`; sus permisos se registran al arrancar |
| Monedas MXN y USD; formas de pago `efectivo`, `tarjeta` y `transferencia` (las dos últimas piden folio), con su nombre llano («Efectivo», «Peso mexicano»…) | `core/0005`, `core/0010` y `core/0030` |
| Tipos de PC: caja, mostrador, almacen, administracion, taller | migraciones `syn` |
| Parámetros con valor por omisión (tabla del paso 8) | migraciones de cada módulo |

**No viene:** más usuarios ni copias de los demás roles, almacenes, cajas, motivos, unidades, impuestos, listas de precios, productos, precios, márgenes mínimos, reglas de descuento, clientes, proveedores, líneas de crédito, existencias ni saldos iniciales.

## Orden de configuración

El aviso «Falta para poder vender» en **Administración** solo revisa cuatro cosas (almacén de venta, lista por omisión, forma de pago activa y caja activa), y solo lo ve quien puede editar parámetros. Que desaparezca no significa que esta lista esté completa.

| # | Qué | Pantalla (menú) | NI | Si falta |
|---|---|---|---|---|
| 1 | Datos de empresa y sucursal: razón social, identificador fiscal, moneda, zona horaria, si el precio incluye impuesto, código y nombre de sucursal | parámetros del instalador; después **Administración → Sucursales y empresa** | Sí, todos | El instalador los pide. Una serie de folio ausente da `core.serie.no_disponible` (**Administración → Series de folios**; prefijos: NI) |
| 2 | PC (terminal): registrar, elegir tipo y activar con su código (vale 15 min) | **Administración → PCs** | Nombres | PC sin activar: `core.sesion.dispositivo_no_autorizado`. Tipo que no admite el módulo: `syn.dispositivo.modulo_no_admitido`. Caja y mostrador no abren todo; para probar con una sola PC use `administracion` |
| 3 | Roles: **copiar** cada rol de origen que se usará y revisar permisos y límites | **Administración → Roles** | Límites: sí | El rol de origen no se asigna ni edita (`core.rol.semilla_no_editable`). Sin permiso: `core.permiso.denegado` |
| 4 | Usuarios y asignación de rol con alcance. Mínimo: un cajero y **otra persona** que autorice | **Administración → Usuarios** | Personas reales: sí | Sin segunda persona no se completa lo que pide autorización: autoautorizarse da `core.autorizacion.autoautorizacion_no_permitida`. Permisos `core.*` asignados a una sola sucursal no valen (`core.asignacion.permiso_exige_alcance_de_empresa`) |
| 5 | Almacén vendible. Además uno no vendible si probará devoluciones no vendibles o dañadas | **Existencias → Almacenes** | Claves y nombres | Venta sin almacén: `ven.almacen.no_definido`. Recepción sin almacén resoluble: `com.almacen.no_definido` |
| 6 | Formas de pago: confirmar o crear; una sola de tipo efectivo activa | **Administración → Catálogos → Formas de pago** | Sí: cuáles y si piden folio | Forma inexistente o inactiva: `pos.pago.forma_no_valida`. Con dos de efectivo, el fondo se espera solo en la primera por clave (según la guía de prueba) |
| 7 | Catálogo y precios: unidad, impuesto, lista de precios, productos, precio por lista | **Catálogo → Clasificaciones, Impuestos, Listas de precios, Conceptos, Precios** (carga masiva: **Importación**) | Sí: tasas, precios, costos, códigos | Producto sin precio vigente, o cliente sin lista y sin lista por omisión: `ven.precio.sin_precio` |
| 8 | Parámetros (tabla de abajo) | **Administración → Parámetros** | Plazos y tolerancias: sí | Ver tabla |
| 9 | Caja de la sucursal; «PC asignada» opcional | **Caja → Cajas** | Claves | No se puede abrir turno; sin turno: `pos.turno.no_abierto`. Si se asigna PC, en otra: `pos.caja.no_corresponde_a_la_terminal` |
| 10 | Motivos, uno por cada tipo que se probará (tabla de abajo) | **Administración → Catálogos → Motivos** | Sí: la lista de motivos | La operación no se puede registrar |
| 11 | Margen mínimo y reglas de descuento (solo si se probarán) | **Catálogo → Margen mínimo**; **Ventas → Reglas de descuento** | Sí: políticas | No hay política que aplicar; no se inventan porcentajes |
| 12 | Clientes y proveedor de prueba | **Clientes → Terceros** | Sí: nunca datos reales en pruebas | Crédito y anticipos exigen cliente identificado (`ven.credito.cliente_no_identificado`, `ven.anticipo.cliente_no_identificado`). Compras necesita proveedor |
| 13 | Línea de crédito: límite y plazo | **Crédito → Crédito de clientes** | Sí | Venta a crédito: `fin.credito.sin_linea`; línea cancelada: `fin.credito.cancelada`. Excedido o con vencidos: pide autorización |
| 14 | Existencia inicial (.csv: simular y aplicar). Después de almacén y productos | **Existencias → Existencia inicial** | Sí: cantidades y costos | Vender sin disponible: `BR-INV-006` |
| 15 | Saldos iniciales de crédito (opcional; .csv, fecha de corte y totales de control). Después de clientes | **Crédito → Saldos iniciales** | Sí: adeudos | La cartera empieza en cero. Totales que no coinciden: `fin.saldo_inicial.totales_no_cuadran` |

## Paso 3: límites que vienen en cero

Al copiar estos roles, el permiso viene concedido con **límite 0**. Si la prueba necesita que operen sin autorización de otro, hay que capturar el límite (NI).

| Rol de origen | Permisos con límite 0 |
|---|---|
| Gerente de sucursal | `ven.descuento.manual`, `ven.precio.modificar`, `fin.credito.autorizar_excedente` |
| Supervisor | `ven.descuento.manual`, `ven.descuento.autorizar`, `ven.precio.modificar`, `ven.precio.autorizar`, `inv.ajuste.autorizar` |
| Vendedor y Cajero | `ven.descuento.manual` |
| Administrativo | `fin.credito.autorizar_excedente` |

Reparto de origen que suele sorprender: autorizar la reversa de un abono (`fin.abono.autorizar_reversa`), cargar saldos iniciales y autorizar su reversa, administrar precios y autorizar devoluciones fuera de plazo vienen solo en Administrador de empresa. Para probarlos con autorización hace falta una segunda persona con ese permiso.

## Paso 8: parámetros

| Parámetro | De origen | Nivel | Qué pasa si se deja así | NI |
|---|---|---|---|---|
| `ven.almacen_venta` | vacío | sucursal | **Obligatorio.** `ven.almacen.no_definido` | elección |
| `ven.lista_precio_por_omision` | vacío | empresa o sucursal | **Obligatorio** para clientes sin lista propia: `ven.precio.sin_precio` | elección |
| `ven.cotizacion_vigencia_dias` | vacío | empresa o sucursal | No se cotiza: `ven.cotizacion.vigencia_no_configurada` | Sí |
| `ven.almacen_no_vendible` | vacío | sucursal | Una devolución no vendible necesita que la línea indique almacén | elección |
| `ven.cotizacion_publico_general` | apagado | empresa | No se cotiza sin cliente | Sí |
| `ven.cancelacion_dias` | vacío | empresa o sucursal | Solo se cancela el mismo día | Sí |
| `ven.devolucion_dias` | vacío | empresa o sucursal | No se revisa el plazo | Sí |
| `pos.tolerancia_diferencia` | 0 | sucursal | Toda diferencia en el corte pide autorización | Sí |
| `inv.negativo_permitido` | apagado | sucursal | Sin existencia no hay salida | Sí |
| `fin.dias_gracia` | 0 | empresa | Un documento vencido bloquea el crédito al día siguiente | Sí |
| `core.autorizacion.autoautorizacion_permitida` | apagado | empresa | Autoriza otra persona | Sí |
| `core.autorizacion.vigencia_minutos` | 30 (de prueba) | organización, empresa o sucursal | La solicitud vence | Sí |
| `com.tolerancia_recepcion` | 0 | sucursal | Toda pieza de más pide autorización | Sí |
| `com.danados_destino` | `soloDiferencia` | sucursal | Lo dañado se anota sin mover existencia | Sí |
| `com.almacen_danados` | vacío | sucursal | Con `noVendible`, hay que resolver el almacén en la recepción | elección |

Los de CRM y reportes traen valor y no impiden probar la caja. Los fiscales no aplican: la facturación está apagada en producción.

## Paso 10: motivos por tipo

| Tipo de motivo en la pantalla | Se usa en | Código verificado si no se envía motivo |
|---|---|---|
| Movimiento de caja | entradas, salidas y retiros | `pos.movimiento.motivo_requerido` |
| Cancelación de venta | cancelar una venta | `ven.cancelacion.motivo_requerido` |
| Devolución de venta | devolver y reembolsar | `ven.devolucion.motivo_requerido` |
| Devolución de anticipo | devolver un anticipo | sin verificar; la pantalla avisa y no deja |
| Reversa de abono | revertir un abono | sin verificar; la pantalla avisa y no deja |
| Reversa de saldo inicial | revertir partida o carga | sin verificar |
| Pérdida de cotización | cerrar una cotización perdida | `ven.cotizacion.motivo_requerido` |
| Ajuste de inventario | ajustes y mermas | `inv.ajuste.motivo_requerido` |
| Devolución a proveedor; Corrección de recepción | compras | sin verificar |

La reapertura de turno, el corte ajeno y la aprobación de una autorización llevan texto libre; no salen de este catálogo.

## Comprobación final (con el usuario Cajero)

1. Ve **Venta** y **Caja**; abre turno con fondo en **Caja → Mi turno**.
2. Un producto con precio y existencia se cobra en efectivo y con una forma electrónica.
3. Venta a crédito a un cliente con línea.
4. Un movimiento de caja ofrece motivos.
5. La segunda persona ve la solicitud en **Administración → Autorizaciones** y la aprueba.

Si todo pasa, siga con los pasos de [guia-prueba-pos.md](guia-prueba-pos.md).

## Sin verificar

- Qué ocurre si no queda ninguna forma de pago de tipo efectivo activa.
- Si un producto sin impuesto marcado se rechaza o se vende sin impuesto.
- Impresora, lector y cajón: dependen del equipo.

## Nota de la auditoría de arranque (5 de diciembre)

Por lectura no se halló paso sin pantalla ni permiso que nadie tenga (`docs/hallazgos/2026-12-05-arranque.md`; no prueba que los 15 pasos se completen). La comprobación con Cajero necesita una PC de tipo `caja` o `administracion`, y solo el administrador sembrado crea cajas.
