<!-- capitulo: despues -->

# Seguir el trabajo del taller

## Para qué sirve

Para ver de un vistazo en qué estado está cada orden, encontrar una orden por folio, cliente o placa, y consultar todo lo que se le ha hecho a una unidad.

## Quién lo hace y qué permiso necesita

- La lista de órdenes, con **Leer órdenes de servicio; sin consultar_todas, solo las asignadas**. <!-- permiso: tal.orden.consultar --> Sin el permiso siguiente, solo aparecen las órdenes que la persona tiene asignadas.
- El **Tablero** y el expediente de la unidad, con **Leer todas las órdenes de la sucursal, el tablero y el expediente de la unidad**. <!-- permiso: tal.orden.consultar_todas -->
- El total autorizado de cada orden en el expediente, con **Ver precios, descuentos, impuestos y totales de las órdenes**. <!-- permiso: tal.importe.consultar -->

## Antes de empezar

- No hace falta preparar nada: las pantallas muestran lo que ya está registrado.

## Pasos

### Ver el tablero

1. Seleccione **Taller > Tablero** (`/taller/tablero`). Arriba están los indicadores **Órdenes abiertas**, **Retrasadas**, **Esperando al cliente** y **Listas para entregar**.

   ![Tablero del taller con sus columnas por estado](imagenes/16-tablero.png)

2. Cada columna es un estado, con cuántas órdenes tiene. Cada tarjeta muestra el folio, la unidad, el cliente, el técnico, la bahía, la fecha prometida, los días en ese estado y sus alertas: **Retrasada**, **Trabajo adicional por autorizar**, **Sin aceptación**, **Presupuesto vencido**, **Falta refacción**, **Incidencia** o **Trabajo sin cerrar más de 12 horas**.
3. Para filtrar, elija **Técnico** o **Bahía**, o marque **Solo retrasadas**. Para quitar el filtro, elija **Todos** en **Técnico**, **Todas** en **Bahía** y desmarque la casilla, o seleccione **Quitar filtros** cuando nada coincide.
4. Seleccione el folio de una tarjeta para abrir la orden.
5. El tablero se vuelve a leer solo cada 30 segundos. En una pantalla angosta, elija la **Columna** que quiere ver.

### Buscar una orden

1. Seleccione **Taller > Órdenes** (`/taller/ordenes`).

   ![Lista de órdenes de servicio con la búsqueda y el filtro de estado](imagenes/17-ordenes.png)

2. En **Buscar orden** escriba el folio, el cliente, la placa o el número de serie. La búsqueda corre al dejar de escribir o al oprimir **Enter**.
3. En **Estado de la orden** elija **Abiertas** o un estado. Elija **Todos** para quitar el filtro.
4. Haga doble clic en la orden, o márquela y oprima **Enter**, para abrirla.

### Consultar el expediente de una unidad

1. En la orden, seleccione **Ver el expediente de la unidad**. Se abre el **Expediente de la unidad** (`/taller/unidades/:id`).

   ![Expediente de la unidad con garantías, recomendaciones e historial](imagenes/18-expediente.png)

2. Arriba se ven la unidad, su propietario actual y su última lectura.
3. **Garantías** lista las garantías activas; **Recomendaciones pendientes**, lo que se recomendó en otras órdenes y no se ha atendido.
4. **Historial de órdenes** lista cada orden de la unidad con su fecha, estado, cliente, motivo, lectura, trabajos y refacciones usadas, de 20 en 20. El folio abre la orden.
5. **Ver las órdenes** regresa a la lista.

Una orden de otra sucursal no se abre: se ve solo en el expediente de la unidad.

## Si algo sale mal

| Mensaje exacto | Qué significa | Qué hacer |
|---|---|---|
| «No tiene permiso para ver el tablero.» | Su rol no tiene el permiso. | Pida a quien administra la sucursal que lo revise. |
| «No tiene permiso para ver las órdenes.» | Su rol no tiene el permiso. | Pida a quien administra la sucursal que lo revise. |
| «No tiene permiso para ver el expediente.» | Su rol no tiene el permiso. | Pida a quien administra la sucursal que lo revise. |
| «No caben todas las órdenes en el tablero. Use los filtros para ver las demás.» | Hay más órdenes de las que muestra el tablero. | Filtre por técnico o bahía. |
| «Esta orden no está en su sucursal o no existe. Las órdenes de otra sucursal solo se ven en el expediente de la unidad.» | La orden es de otra sucursal. | Seleccione **Volver a las órdenes** o abra el expediente de la unidad. |
| «La unidad no existe en su empresa.» | La unidad no se encontró. | Revise la unidad desde Clientes. |

## Relacionado

- [Recibir una unidad](01-recibir-una-unidad.md)
- [Referencia: Tablero del taller](referencia.md#tablero-del-taller)
- [Referencia: Órdenes](referencia.md#órdenes)
