# Dar crédito a un cliente

## Para qué sirve

Fija cuánto puede deber un cliente (límite) y en cuántos días vence cada venta a crédito (plazo). Cada cliente tiene un solo crédito, que vale para toda la empresa.

## Quién lo hace y qué permiso necesita

Quien administra el crédito: Administrar líneas de crédito, ver documentos por cobrar y estados de cuenta. <!-- permiso: fin.credito.administrar -->

## Antes de empezar

- El cliente debe estar activo. El público en general no puede tener crédito.
- Tenga decididos el límite y el plazo. El sistema no propone ninguno.

## Pasos

1. En el menú, elija **Crédito** y después la pestaña **Crédito de clientes** (`/credito/clientes`).
2. En **Cliente**, escriba el nombre, el teléfono o el identificador y elija al cliente.
3. Si todavía no tiene crédito, verá «Este cliente no tiene crédito asignado. Sin un límite asignado por una persona no hay crédito: no se inventa ninguno.» Oprima **Asignar crédito**.
4. Escriba el **Límite de crédito (pesos, con punto decimal)** y el **Plazo en días naturales**.
5. Oprima **Asignar crédito**. Aparece el aviso «Crédito guardado».

   ![Crédito de un cliente con límite, plazo, saldo y disponible](imagenes/02-credito-del-cliente.png)

Para cambiarlo después, elija al cliente y oprima **Cambiar el crédito**. Corrija el límite, el plazo o el **Estado del crédito** (**Activa** o **Cancelada**) y oprima **Guardar cambios**. Si cambia el estado, escriba el **Motivo del cambio de estado**; para cancelar es obligatorio. El botón se llama **Reactivar o cambiar el crédito** cuando está cancelado.

- Puede bajar el límite por debajo de lo que el cliente ya debe: no se cobra ni se cancela nada. La ficha mostrará **Saldo mayor que el límite**.
- Con el crédito cancelado, el cliente no puede comprar a crédito, pero sí puede abonar a lo que debe.
- Los cambios de límite o de estado quedan registrados en la bitácora con el valor anterior y el nuevo.

## Si algo sale mal

| Mensaje exacto | Qué significa | Qué hacer |
|---|---|---|
| «Escriba el límite en pesos, de cero en adelante, con punto decimal.» | El límite está vacío o mal escrito | Escriba solo la cantidad, con punto decimal |
| «Escriba el plazo en días naturales, un número entero.» | El plazo está vacío o no es un número entero | Escriba los días |
| «Escriba el motivo.» | Va a cancelar el crédito sin motivo | Escriba por qué lo cancela |
| «Solo un cliente activo puede tener crédito, y no el público en general.» <!-- error: fin.credito.cliente_no_valido --> | El cliente no admite crédito | Revise la ficha del cliente |
| «Para cancelar el crédito escriba el motivo.» <!-- error: fin.credito.motivo_requerido --> | Falta el motivo | Escríbalo y guarde otra vez |
| «Otra persona cambió el crédito de este cliente mientras usted trabajaba. Cierre este panel y ábralo de nuevo para ver lo vigente.» | Alguien lo modificó antes | Cierre el panel y ábralo otra vez |
| «No sabemos si se guardó. Reintente: se vuelve a enviar exactamente lo mismo.» | No llegó la respuesta del servidor | Oprima **Reintentar**; no lo capture de nuevo |

Si cierra el panel mientras el cambio sigue sin respuesta, el sistema pregunta antes (**Cerrar sin confirmar**). Revise la ficha del cliente antes de darlo por hecho.

## Relacionado

- [Vender a crédito](02-vender-a-credito.md)
- [Referencia: Crédito de clientes](referencia.md#crédito-de-clientes)
