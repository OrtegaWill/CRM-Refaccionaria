<!-- capitulo: despues -->

# Diagnosticar y presupuestar

## Para qué sirve

Para anotar lo que se encontró en la unidad, armar el presupuesto con refacciones, mano de obra y conceptos, presentarlo al cliente y registrar qué autorizó. También sirve para el trabajo adicional que aparece cuando la orden ya está en proceso.

## Quién lo hace y qué permiso necesita

- El técnico o el jefe de taller anota los hallazgos, con **Registrar hallazgos del diagnóstico**. <!-- permiso: tal.diagnostico.registrar -->
- El asesor de servicio arma y presenta el presupuesto, con **Elaborar y enviar presupuestos y sus líneas**. <!-- permiso: tal.presupuesto.elaborar -->
- El asesor registra la decisión del cliente, con **Registrar la autorización o el rechazo del cliente**. <!-- permiso: tal.presupuesto.registrar_autorizacion -->
- La pestaña **Presupuesto** solo aparece con **Ver precios, descuentos, impuestos y totales de las órdenes**. <!-- permiso: tal.importe.consultar -->
- Una mano de obra por debajo del precio mínimo del catálogo pide la autorización de una persona con **Autorizar mano de obra bajo el precio mínimo, hasta el límite del rol**. <!-- permiso: tal.mano_obra.precio_bajo_minimo.autorizar -->

## Antes de empezar

- La orden debe estar abierta: vea [Recibir una unidad](01-recibir-una-unidad.md).
- Las refacciones, la mano de obra y los conceptos se eligen del catálogo; la mano de obra libre solo se puede usar si el sistema la tiene configurada.
- El presupuesto y la autorización se capturan en la PC; en el teléfono solo se consultan.

## Pasos

### Anotar los hallazgos

1. Abra la orden desde **Taller > Órdenes** y seleccione la pestaña **Diagnóstico**.
2. Seleccione **Agregar hallazgo**. En **Qué se encontró** describa el hallazgo, elija la **Gravedad** (**Baja**, **Media** o **Alta**) y la **Clase** (**Necesario** o **Recomendación**) y seleccione **Guardar hallazgo**.

   ![Pestaña Diagnóstico con un hallazgo nuevo](imagenes/04-orden-diagnostico.png)

3. Para agregar fotografías, seleccione **Fotografías** en el hallazgo ya guardado y use **Agregar fotografías**. **Ver** abre una ya guardada.
4. Mientras el hallazgo esté abierto puede **Editar** o **Descartar**; para descartarlo escriba el **Motivo del descarte** y seleccione **Descartar hallazgo**.

### Armar el presupuesto

1. Seleccione la pestaña **Presupuesto** y luego **Crear presupuesto** (si ya hay versiones, **Nueva versión**).
2. Seleccione **Agregar línea** y elija el **Tipo de línea**: **Refacción**, **Mano de obra** o **Concepto**.
3. En **Buscar en el catálogo** escriba el nombre o el código, oprima **Enter** o **Buscar** y elija el resultado. Para una refacción, si la unidad tiene vehículo registrado, también puede usar **Buscar por vehículo** y **Buscar partes**; cada línea dice si es **Compatible con el vehículo**, **Verificar compatibilidad** o **Sin aplicación registrada para el vehículo**, sin impedir nada.
4. Capture la **Cantidad**. Según la línea, también:
   - **Mano de obra libre (sin concepto del catálogo)**, con su **Descripción** y **Precio por unidad**.
   - **Precio convenido (vacío: el de lista)** y **Tiempo estimado en minutos (opcional)**, en la mano de obra.
   - **Descuento a mano en % (opcional)**.
   - **Técnico (opcional)**, **Almacén** y **Hallazgo que atiende (opcional)**, cuando aparecen.
5. Seleccione **Agregar al presupuesto**. La línea muestra su importe, lo disponible en el almacén y, si no alcanza, cuántas piezas faltan.

   ![Presupuesto en borrador con sus líneas y totales](imagenes/05-orden-presupuesto.png)

6. Con **Editar** cambia una línea y **Retirar** la quita. Escriba las **Observaciones (opcional)** si hacen falta.
7. Seleccione **Presentar al cliente por** y el total. Si los precios cambiaron, aparece «Los precios cambiaron y el total ya no es el que vio. Revise y vuelva a presentar.» con lo de antes y lo de ahora: revise y vuelva a presentarlo.
8. Seleccione **Imprimir** para descargar el presupuesto en PDF y entregárselo al cliente.

### Registrar la decisión del cliente

1. Con el presupuesto presentado, seleccione **Autorización del cliente**.
2. En cada línea marque **Autoriza** o **No autoriza**. Abajo se ve el **Total autorizado**.

   ![Autorización del cliente con las líneas y el total autorizado](imagenes/06-autorizacion-del-cliente.png)

3. Escriba el **Nombre de quien autoriza** y elija el **Medio**: **Presencial**, **Teléfono** o **Mensaje**.
   - **Presencial**: en **Evidencia** elija **Firma en pantalla** (seleccione **Firmar en pantalla**) o **Archivo** (la hoja firmada, imagen o PDF).
   - **Teléfono**: escriba la **Nota de lo conversado**.
   - **Mensaje**: elija la **Captura del mensaje**, imagen o PDF.
4. Seleccione **Registrar la decisión del cliente**. Aparece «Autorización registrada. La orden quedó:» con el estado nuevo, el total autorizado y, por cada refacción, cuántas quedaron reservadas y cuántas faltan por surtir. Seleccione **Cerrar**.

Si el cliente no autoriza ninguna línea, la orden queda **Rechazada**.

Con la orden **Autorizada**, **En proceso** o **En espera de refacción**, **Corregir la autorización** corrige la última decisión registrada de la versión: marque de nuevo las líneas, escriba el **Motivo de la corrección** y seleccione **Registrar la decisión del cliente**.

### Trabajo adicional con la orden en proceso

1. Si aparece algo más durante el trabajo, el técnico lo anota en **Diagnóstico** (desde **Mis trabajos**, con **Reportar trabajo adicional**).
2. En **Presupuesto**, seleccione **Presupuesto complementario**, agregue las líneas y preséntelo. La orden muestra «Trabajo adicional por autorizar. Lo ya autorizado sigue operable.»
3. Registre la decisión del cliente como en la sección anterior.
4. Un presupuesto en borrador, o un complementario presentado y sin respuesta, se quita con **Descartar versión**: escriba el **Motivo del descarte** y seleccione **Descartar**.

### Atender recomendaciones de órdenes anteriores

Con permiso para ver todas las órdenes y para elaborar presupuestos, arriba de la orden aparece **Recomendaciones de órdenes anteriores**: lo recomendado en otras órdenes de la misma unidad. Seleccione **Atender en esta orden** y confirme con **Atender**: la recomendación queda ligada a esta orden y sale del expediente.

## Si algo sale mal

| Mensaje exacto | Qué significa | Qué hacer |
|---|---|---|
| «Describa lo que se encontró.» | Falta la descripción del hallazgo. | Escríbala. |
| «Elija si es necesario o una recomendación.» | Falta la clase del hallazgo. | Elíjala. |
| «Ese hallazgo ya está en un presupuesto presentado y no se cambia.» <!-- error: tal.hallazgo.ya_presupuestado --> | El hallazgo ya se presentó al cliente. | Anote uno nuevo si hace falta. |
| «Ya hay un borrador abierto en esta orden.» <!-- error: tal.presupuesto.borrador_abierto --> | Otra persona creó una versión. | Trabaje sobre el borrador que existe. |
| «Agregue al menos una línea antes de presentar.» <!-- error: tal.presupuesto.sin_lineas --> | El presupuesto está vacío. | Agregue líneas. |
| «Elija un concepto del catálogo.» | No se eligió el artículo de la línea. | Búsquelo y elíjalo. |
| «Escriba una cantidad mayor que cero.» | Falta la cantidad. | Escríbala. |
| «La mano de obra libre no está configurada. Elija un servicio del catálogo.» <!-- error: tal.linea.mano_obra_libre_no_configurada --> | No se puede usar mano de obra libre. | Elija una mano de obra del catálogo. |
| «Una refacción no admite precio convenido.» <!-- error: tal.linea.precio_no_admitido --> | Se puso precio a mano a una refacción. | Quite el precio. |
| «Falta configurar los días de vigencia del presupuesto. Pida a un administrador que los capture.» <!-- error: tal.presupuesto.vigencia_no_configurada --> | No hay vigencia configurada. | Avise a quien administra la sucursal. |
| «Los precios cambiaron. Revise el total nuevo y vuelva a presentarlo.» <!-- error: tal.presupuesto.desactualizado --> | El total cambió desde que lo vio. | Revise y presente de nuevo. |
| «El presupuesto venció. Cree una versión nueva.» <!-- error: tal.presupuesto.vencido --> | Pasó la fecha de vigencia. | Seleccione **Nueva versión**. |
| «Esa versión ya no es la vigente. Revise la actual y pida la autorización de nuevo.» <!-- error: tal.presupuesto.version_no_vigente --> | Hay una versión más nueva. | Abra la versión vigente. |
| «Escriba el nombre de quien autoriza (de 3 a 200 caracteres).» | Falta o es muy corto el nombre. | Escríbalo completo. |
| «Anote lo conversado por teléfono.» | Con medio **Teléfono**, falta la nota. | Escríbala. |
| «Esa línea ya tiene trabajo o entrega: su decisión no puede cambiar.» <!-- error: tal.autorizacion.linea_con_trabajo --> | La línea ya se trabajó. | Deje la decisión como está. |
| «No puede quedar la orden sin ninguna línea autorizada: cancele la orden.» <!-- error: tal.autorizacion.sin_lineas --> | La corrección dejaría todo sin autorizar. | Vea [Cancelar una orden](06-reingresos-garantias-y-cancelacion.md#cancelar-una-orden). |
| «Falta definir el almacén de surtido del taller.» <!-- error: tal.almacen.no_definido --> | No hay almacén para las refacciones del taller. | Avise a quien administra la sucursal. |

## Relacionado

- [Asignar y ejecutar el trabajo](03-asignar-y-ejecutar-el-trabajo.md)
- [Referencia: Orden de servicio](referencia.md#orden-de-servicio)
