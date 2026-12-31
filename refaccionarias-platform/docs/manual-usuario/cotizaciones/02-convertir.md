# Convertir una cotización en venta

## Para qué sirve

Para vender lo cotizado, todo o una parte, con sus precios mientras esté vigente.

## Quién lo hace y qué permiso necesita

El vendedor, con **Calcular y confirmar ventas, aplicar saldo a favor y recuperar ventas en espera**. <!-- permiso: ven.venta.crear -->

## Antes de empezar

- El ticket de **Venta** debe estar vacío.
- La cotización debe estar **Abierta** y vigente.

## Pasos

1. Abra **Ventas**, pestaña **Cotizaciones** (`/ventas/cotizaciones`).

   ![Lista de cotizaciones](imagenes/01-cotizaciones-lista.png)

2. Seleccione **Ver** y luego **Convertir en venta**.

   ![Aviso antes de convertir la cotización](imagenes/03-cotizacion-convertir.png)

3. Revise el aviso. Puede decir **Cambiaron los precios** (se respetan los cotizados), **Sin existencia suficiente** (se decide al cobrar) o que la cotización está vigente. Seleccione **Convertir en venta**.
4. Para vender solo una parte, quite líneas o baje cantidades. Las líneas de la cotización conservan precio y descuento.
5. Termine la venta como en mostrador: cobrar, a crédito o dejar pendiente. Lo que no se vendió queda **Pendiente** en la cotización.

## Si algo sale mal

| Mensaje exacto | Qué significa | Qué hacer |
|---|---|---|
| «Hay una venta en captura. Termínela o cancélela antes de traer una cotización.» | El ticket no está vacío. | Termine o cancele la venta. |
| «La cantidad a convertir es mayor que lo que queda pendiente en la cotización.» <!-- error: ven.cotizacion.cantidad_excede --> | Pidió más de lo pendiente. | Baje la cantidad. |
| «La venta debe ser del mismo cliente de la cotización.» <!-- error: ven.cotizacion.cliente_distinto --> | Cambió el cliente. | Deje el de la cotización. |
| «Una línea que viene de la cotización conserva su precio y descuento: no se ajustan a mano.» <!-- error: ven.cotizacion.linea_con_precio_propio --> | Quiso ajustar. | Deje el precio cotizado. |
| «La cotización ya no está abierta (se convirtió, venció o se perdió). Se recargó.» <!-- error: ven.cotizacion.transicion_invalida --> | Cambió mientras la tenía. | Revise su estado. |

## Relacionado

- Capítulo de venta de mostrador: vender y enviar a caja.
