<!-- capitulo: despues -->

# Recibir una unidad

## Para qué sirve

Para abrir la orden de servicio cuando el cliente deja su unidad: se anotan el motivo, el estado en que llega, la lista de verificación, las pertenencias y daños, las fotografías y la aceptación del cliente.

## Quién lo hace y qué permiso necesita

El asesor de servicio o el jefe de taller, con **Abrir órdenes de servicio, capturar la recepción, la aceptación y las fotografías de ingreso**. <!-- permiso: tal.orden.abrir -->

## Antes de empezar

- Tenga a la mano el nombre o el teléfono del cliente.
- Si el cliente o la unidad no existen, se dan de alta desde el asistente; los datos que pide son los de [Clientes, proveedores y unidades](../clientes/README.md#dar-de-alta-un-cliente-sin-datos-fiscales).
- Si la unidad es de otro cliente, primero se registra el cambio de propietario en Clientes: vea [Cambiar el propietario de una unidad](../clientes/README.md#cambiar-el-propietario-de-una-unidad).
- La lista de verificación y los campos obligatorios los deja listos quien administra el taller: vea [Preparar el taller](08-preparar-el-taller.md).

## Pasos

1. Seleccione **Taller > Recibir unidad** (`/taller/recepcion`), o en **Taller > Órdenes** seleccione **Recibir unidad**. Arriba aparecen los pasos del asistente: **Cliente y unidad**, **Motivo y síntomas**, **Ficha de la unidad**, **Lista de verificación** (solo si hay una lista vigente para el tipo de unidad), **Pertenencias y daños**, **Revisar y abrir**, **Fotografías** y **Firma o motivo**.

   ![Asistente para recibir una unidad, en el paso Cliente y unidad](imagenes/01-recibir-unidad-cliente.png)

2. Si quedó una recepción sin terminar, aparece «Hay una recepción sin terminar» con su nombre. Seleccione **Retomar** para seguirla o **Descartar** para borrarla.
3. En **Buscar cliente** escriba el nombre o el teléfono. En la lista, seleccione **Elegir** junto al cliente. Si nadie coincide, seleccione **Registrar cliente nuevo**: se abre el panel **Nuevo cliente** y, al guardarlo, queda elegido.
4. En **Unidad** elija la unidad del cliente. Si no tiene, seleccione **Registrar unidad nueva**: se abre el panel **Nueva unidad** y, si da de alta solo una, queda elegida.
5. Con permiso para ver todas las órdenes, las garantías vigentes de la unidad se ven en **Garantías activas** y **Ver el expediente de la unidad** lo abre ahí mismo, sin perder lo capturado; **Ocultar el expediente de la unidad** o la tecla **Esc** lo cierran. Seleccione **Siguiente**.
6. En **Motivo de ingreso** escriba por qué llega la unidad; es obligatorio. En **Síntomas** describa lo que el cliente reporta. Seleccione **Siguiente**.
7. En **Ficha de la unidad** capture **Lectura de uso** (con punto decimal y sin comas), **Nivel de combustible** (**Sin indicar**, **Vacío**, **1/4**, **1/2**, **3/4** o **Lleno**), **Fecha prometida** (escrita como AAAA-MM-DD o elegida en el calendario), **Condiciones de la unidad** y **Observaciones**. Seleccione **Siguiente**.
8. En **Lista de verificación** conteste cada punto: según el punto, **Sí** o **No**; **Bien**, **Regular** o **Mal**; o un texto. Los marcados **(obligatorio)** deben contestarse. Seleccione **Siguiente**.

   ![Paso Lista de verificación con puntos obligatorios](imagenes/02-recibir-unidad-lista.png)

9. En **Pertenencias y daños** elija el **Tipo** (**Pertenencia** o **Daño**), escriba la **Descripción** y seleccione **Agregar**. **Quitar** borra un renglón. Si la unidad llegó sin nada, continúe. Seleccione **Siguiente**.
10. En **Revisar y abrir** confirme cliente, unidad, motivo, lectura y cuántas pertenencias y daños anotó. Seleccione **Abrir orden**.
    - Si la lectura es menor que la última registrada, escriba la nota que lo explica y seleccione **Abrir con la nota**.
    - Si la unidad ya tiene una orden abierta, aparece su folio; si de verdad hace falta otra, seleccione **Abrir otra orden**.
11. Ya abierta la orden, en **Fotografías de ingreso** use **Agregar fotografías** para tomar o elegir las fotos. Cada una muestra **Preparando**, **Subiendo**, **Subida** o **Pendiente de subir**; **Reintentar** o **Subir pendientes** vuelven a subirlas. Son opcionales. Seleccione **Continuar a la firma**.
12. En **Aceptación del cliente**, elija la **Forma de aceptación**:
    - **Firma en pantalla**: escriba el **Nombre de quien firma**, seleccione **Firmar en pantalla**, pida al cliente que firme con el dedo y seleccione **Usar esta firma** (**Borrar** limpia el trazo, **Cancelar** o **Esc** cierran sin firma).
    - **Hoja firmada (archivo)**: escriba el nombre y elija el archivo de la hoja firmada, imagen o PDF.
    - **No firma: motivo**: escriba el **Motivo por el que no firma**. La orden queda **Sin aceptación**.

    ![Aceptación del cliente con la firma en pantalla](imagenes/03-recibir-unidad-firma.png)

13. Seleccione **Registrar aceptación** (o **Continuar sin firma**). Aparece el **Comprobante de recepción** con el folio, el cliente, la unidad, el motivo y la aceptación.
14. Seleccione **Terminar y ver la orden**. Se abre la orden en **Taller > Órdenes**. Desde su pestaña **Recepción** puede **Descargar comprobante de recepción**.

Lo capturado se guarda como borrador en el servidor al cambiar de paso y cada 20 segundos. Si sale antes de abrir la orden, el sistema pregunta: «La recepción no se ha abierto. Lo capturado queda como borrador y puede retomarse.» Si ya abrió y quedan fotografías sin subir, avisa «Hay fotografías sin subir. Si sale, se pierden.»

Si el cliente no firmó al recibir, la orden muestra **Sin aceptación** y el botón **Registrar la aceptación** para hacerlo después, desde la pestaña **Recepción**.

## Si algo sale mal

| Mensaje exacto | Qué significa | Qué hacer |
|---|---|---|
| «No tiene permiso para recibir unidades.» | Su rol no tiene el permiso de recibir. | Pida a quien administra la sucursal que lo revise. |
| «Escriba el motivo del ingreso.» | Falta el motivo. | Escríbalo. |
| «Escriba la lectura con punto decimal, sin comas.» | La lectura está mal escrita. | Corríjala. |
| «Escriba la fecha como AAAA-MM-DD.» | La fecha prometida está mal escrita. | Corríjala o elíjala en el calendario. |
| «Faltan datos obligatorios de la recepción. Revise los campos marcados.» <!-- error: BR-TAL-020 --> | Falta un dato que el taller pide como obligatorio para ese tipo de unidad. | El asistente regresa al paso del dato marcado: complételo. |
| «Ese cliente no puede recibir servicio: no existe, está inactivo o es público en general.» <!-- error: tal.cliente.no_valido --> | El cliente elegido no sirve para una orden. | Elija o registre otro cliente. |
| «El cliente está bloqueado para ventas.» <!-- error: tal.cliente.bloqueado --> | El cliente está bloqueado. | Avise a quien administra los clientes. |
| «La unidad no existe o está de baja.» <!-- error: tal.unidad.no_valida --> | La unidad elegida ya no está activa. | Elija otra unidad. |
| «La unidad pertenece a {cliente}, no a este cliente. El cambio de propietario se registra en Clientes.» | La unidad es de otro cliente. | Seleccione **Ir a Clientes** y registre el cambio de propietario. |
| «La lectura es menor que la última registrada.» <!-- error: tal.recepcion.lectura_menor --> | La lectura de uso es menor que la anterior. | Revise la lectura o escriba la nota y seleccione **Abrir con la nota**. |
| «La lista de verificación ya no es la vigente. Vuelva a elegirla.» <!-- error: tal.lista.no_vigente --> | La lista cambió mientras capturaba. | Regrese al paso de la lista y contéstela otra vez. |
| «La recepción cambió mientras el cliente firmaba. Revísela y pida que firme de nuevo.» <!-- error: tal.recepcion.cambio --> | Otra persona cambió la recepción. | Revise y pida al cliente que firme otra vez. |
| «Falta la firma del cliente o el motivo de por qué no firma.» <!-- error: tal.recepcion.sin_aceptacion --> | No se capturó la aceptación. | Capture la firma, el archivo o el motivo. |
| «La recepción ya fue aceptada y no puede cambiarse.» <!-- error: tal.recepcion.ya_aceptada --> | La aceptación ya estaba registrada. | No hace falta repetirla. |
| «El archivo no es una imagen o PDF válido para esta orden.» <!-- error: tal.archivo.no_valido --> | El archivo de la hoja firmada no sirve. | Elija una imagen JPEG o PNG, o un PDF. |
| «Escriba el nombre de quien firma.» | Falta el nombre de quien firma. | Escríbalo. |
| «Escriba el motivo para continuar sin firma.» | Falta el motivo. | Escríbalo. |
| «No se pudo preparar la imagen. Elija otra.» | La fotografía no se pudo procesar. | Tome o elija otra. |

## Relacionado

- [Diagnosticar y presupuestar](02-diagnosticar-y-presupuestar.md)
- [Referencia: Recibir unidad](referencia.md#recibir-unidad)
- [Referencia: Orden de servicio](referencia.md#orden-de-servicio)
