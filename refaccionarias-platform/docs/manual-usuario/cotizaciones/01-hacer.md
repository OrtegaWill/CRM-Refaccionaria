# Hacer una cotización y entregarla al cliente

## Para qué sirve

Para guardar precios con folio y vigencia.

## Quién lo hace y qué permiso necesita

El vendedor, con **Crear, corregir y cerrar cotizaciones; calcular precios para cotizar**. <!-- permiso: ven.cotizacion.crear -->

## Antes de empezar

- El cliente debe estar elegido.

## Pasos

1. Abra **Venta** y agregue los productos, como en una venta.
2. Presione **F3** y elija al cliente. Si aplica, elija su unidad.

   ![Ticket listo para guardar como cotización](imagenes/02-cotizacion-nueva.png)

3. Seleccione **cotización** o presione **Alt+G**.
4. Aparece «Cotización guardada» con el folio. Seleccione **Descargar PDF** y entréguelo al cliente.

La cotización no aparta ni descuenta mercancía.

## Si algo sale mal

| Mensaje exacto | Qué significa | Qué hacer |
|---|---|---|
| «No se cotiza al público en general. Elija un cliente o cree un prospecto con su nombre.» <!-- error: ven.cotizacion.publico_general_no_permitido --> | Falta el cliente. | Elíjalo. |
| «No hay días de vigencia configurados para las cotizaciones. Avise al administrador: no se puede cotizar hasta que los defina.» <!-- error: ven.cotizacion.vigencia_no_configurada --> | Falta configurar. | Avise al administrador. |
| «La unidad no existe, está inactiva o no es del cliente.» <!-- error: ven.cotizacion.unidad_no_valida --> | Unidad no válida. | Elija otra. |
| «Esa cotización ya existe con otro contenido: lo que usted envió no quedó guardado. Revise desde Cotizaciones lo que quedó guardado.» <!-- error: ven.cotizacion.ya_creada --> | Se envió dos veces. | Revise la lista. |

## Relacionado

- [Convertir en venta](02-convertir.md)
