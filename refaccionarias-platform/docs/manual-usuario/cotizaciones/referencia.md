# Referencia de cotizaciones

## Cotizaciones

### Ruta y cómo se llega

Menú **Ventas**, pestaña **Cotizaciones**: `/ventas/cotizaciones`.

### Qué muestra

**Folio**, **Cliente**, **Total**, **Estado** (**Abierta**, **Vencida**, **Convertida**, **Perdida**), **Vigente hasta**, **Creada por** y **Acciones**. El detalle muestra además la unidad, el contexto de la búsqueda, las líneas con **Cantidad**, **Pendiente** e **Importe**, **Subtotal**, **Impuestos**, **Total**, las ventas hechas con ella y el motivo si se perdió.

### Botones y opciones

| Botón u opción | Qué hace | Cuándo se usa | Permiso | Si falla |
|---|---|---|---|---|
| **Ver** | Abre la cotización. | Para revisarla. | Cotizar o ver todas <!-- permiso: ven.cotizacion.crear --> <!-- permiso: ven.cotizacion.consultar_todas --> | «La cotización no existe o es de otra sucursal.» <!-- error: core.no_existe --> |
| **Descargar PDF** | Baja el documento para el cliente. | Para entregarlo. | Cotizar <!-- permiso: ven.cotizacion.crear --> | El aviso de error del detalle. |
| **Editar** | Abre la cotización en **Venta** para corregirla; se recalcula a precios de hoy y se guarda con **Guardar cambios**. | Solo abiertas sin ventas. | Cotizar <!-- permiso: ven.cotizacion.crear --> | «La cotización ya tiene ventas: no se puede corregir. Duplíquela como nueva.» <!-- error: ven.cotizacion.con_conversiones --> |
| **Convertir en venta** | Trae la cotización a **Venta**. | Abiertas o vencidas. | Vender <!-- permiso: ven.venta.crear --> | «La cotización venció. Duplíquela como nueva con los precios de hoy.» <!-- error: ven.cotizacion.vencida --> |
| **Traer con precios de hoy** | Arma una venta nueva con su contenido. | Si venció. | Vender <!-- permiso: ven.venta.crear --> | — |
| **Marcar como perdida**, **No marcarla** | Cierra la cotización o regresa. | Si no compró. | Cotizar <!-- permiso: ven.cotizacion.crear --> | «Otra persona cambió este registro mientras usted trabajaba. Se volvió a leer; revise y confirme de nuevo.» <!-- error: core.version_obsoleta --> |
| **Registrar seguimiento** | Anota una interacción con el cliente. | Si usa seguimiento. | **Registrar interacciones y trabajar las tareas propias de seguimiento** <!-- permiso: crm.actividad.registrar --> | Vea el capítulo de seguimiento. |

«Cotizar» es **Crear, corregir y cerrar cotizaciones; calcular precios para cotizar**, «ver todas» es **Ver las cotizaciones de todos los vendedores de la sucursal** y «Vender» es **Calcular y confirmar ventas, aplicar saldo a favor y recuperar ventas en espera**.

### Campos y filtros

**Folio**, **Cliente** (**Todos los clientes**), **Estado** (**Todas**, **Abiertas**, **Vencidas**, **Convertidas**, **Perdidas**), **Desde (AAAA-MM-DD)**, **Hasta (AAAA-MM-DD)**, **Por vencer** y, si puede ver todas, **Solo las mías**. Ninguno es obligatorio.

### Atajos de teclado

En la venta, **Alt+G** guarda la cotización. En la tabla: flechas, **Inicio**, **Fin**, **RePág**, **AvPág** y **Enter**. **Esc** cierra el detalle.
