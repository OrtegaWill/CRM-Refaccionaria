# Elegir el cliente y su unidad

## Para qué sirve

Para aplicar el descuento del cliente, vender a crédito y registrar para qué unidad es la venta.

## Quién lo hace y qué permiso necesita

El vendedor. Para elegir la unidad necesita **Consultar terceros, contactos, direcciones y unidades**. <!-- permiso: ter.tercero.consultar -->

## Antes de empezar

- El cliente debe estar registrado y activo.

## Pasos

1. Presione **F3** o seleccione **Público en general** en el ticket.
2. En **Buscar cliente** escriba nombre, teléfono o identificador y seleccione **Elegir**. **Público en general** quita el cliente.
3. Si tiene unidades registradas, elija **Unidad del cliente**, o **Sin unidad**. **Buscar unidad** ayuda cuando hay muchas.
4. Si usted tiene permiso de crédito, el ticket muestra **Límite**, **Saldo** y **Disponible**.

## Si algo sale mal

| Mensaje exacto | Qué significa | Qué hacer |
|---|---|---|
| «No hay clientes con ese dato» | No hay coincidencias. | **Buscar de nuevo** con otro dato. |
| «El cliente está bloqueado para ventas.» <!-- error: ven.cliente.bloqueado --> | No se le puede vender. | Avise a administración. |
| «El cliente no existe, está inactivo o no es cliente.» <!-- error: ven.cliente.no_valido --> | No sirve como cliente. | Elija otro. |
| «Este cliente exige la unidad en cada venta: elija la unidad.» <!-- error: ven.unidad.requerida --> | Falta la unidad. | Elíjala. |
| «La unidad no es del cliente de la venta: elija otra.» <!-- error: ven.unidad.no_es_del_cliente --> | Unidad de otro cliente. | Elija otra. |
| «La unidad está dada de baja: elija otra.» <!-- error: ven.unidad.inactiva --> | Unidad inactiva. | Elija otra. |

## Relacionado

- [Vender en mostrador](01-vender.md)
