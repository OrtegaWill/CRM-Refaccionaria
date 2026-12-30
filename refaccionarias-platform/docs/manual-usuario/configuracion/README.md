# Configuración de la sucursal

## Para qué sirve

Para que el administrador ajuste cómo trabaja la sucursal: parámetros, motivos y demás catálogos generales, series de folios, módulos, licencia y versiones de precios que esperan confirmación.

## Quién lo hace y qué permiso necesita

Lo hace el administrador. Cada tarea pide su propio permiso, que se asigna en Administración > Roles:

| Tarea                                                     | Permiso, con el nombre que se ve en Roles                                                                                   | Rol que lo trae de origen                      |
| --------------------------------------------------------- | --------------------------------------------------------------------------------------------------------------------------- | ---------------------------------------------- |
| Parámetros, catálogos generales y ver la licencia         | Editar parámetros y catálogos generales <!-- permiso: core.parametro.editar -->                                             | Administrador de empresa                       |
| Series de folios                                          | Administrar series de folios <!-- permiso: core.folio.administrar -->                                                       | Administrador de empresa                       |
| Encender o apagar módulos y cargar un archivo de licencia | Habilitar y deshabilitar módulos <!-- permiso: core.modulo.habilitar -->                                                    | Administrador de empresa                       |
| Confirmar o rechazar una versión de precios               | Confirmar o rechazar en la sucursal una versión del central que espera confirmación <!-- permiso: syn.version.confirmar --> | Administrador de empresa y Gerente de sucursal |

Los tres primeros permisos solo cuentan si se asignan con alcance de toda la empresa. Una sección para la que no tiene permiso no aparece en el menú.

## Antes de empezar

- Haya iniciado sesión en una PC autorizada de la sucursal.
- Si es la primera vez que configura la sucursal, siga la [configuración inicial de la sucursal](../../../../docs/guias/configuracion-inicial-de-la-sucursal.md). Este capítulo trata el uso diario.
- Entre por **Administración** en el menú principal. Las pestañas que no se ven a la vista están en **Más opciones**: ahí se encuentran **Parámetros**, **Catálogos**, **Series de folios**, **Módulos**, **Licencia** y **Versiones en espera**.

## Pasos

El detalle de cada pantalla (botones, campos, atajos y la lista completa de parámetros) está en la [referencia por pantalla](referencia.md).

Cuando falta algo para vender, arriba de Administración aparece el aviso **Falta para poder vender**, con un enlace para resolver cada punto: el almacén de venta, la lista de precios, una forma de pago activa o una caja activa.

### Cambiar un parámetro y qué afecta

1. Abra `/administracion/parametros`.

   ![Lista de parámetros con su valor efectivo y su nivel](imagenes/01-parametros.png)

2. Escriba en **Buscar por nombre o código** (atajo Alt+B) o elija el **Módulo**.
3. Seleccione **Editar** en el parámetro, o haga doble clic sobre su renglón.
4. En el apartado **Empresa** o **Sucursal** escriba o elija el valor.
5. Seleccione **Guardar en empresa** o **Guardar en sucursal**. Verá «Parámetro guardado».

El valor de la sucursal manda sobre el de la empresa; si no hay ninguno, rige el valor por omisión. Para quitar el valor propio de un nivel y volver a tomar el del nivel superior o el de omisión, seleccione **Quitar excepción** y confirme.

Qué hace cada parámetro está en la [lista de parámetros](referencia.md#parámetros-disponibles).

### Dar de alta motivos y otros catálogos

Los motivos se piden al ajustar inventario, mover efectivo en caja, cancelar o devolver, entre otras operaciones. Sin un motivo del tipo correcto no se puede terminar la operación que lo pide.

1. Abra `/administracion/catalogos`.

   ![Catálogos generales con el catálogo de motivos](imagenes/02-motivos.png)

2. En **Catálogo** elija **Motivos**.
3. Seleccione **Nuevo elemento**.
4. Escriba la **Clave** y la **Descripción** y elija el **Tipo de motivo**: para caja, **Movimiento de caja**; para inventario, **Ajuste de inventario**; para cancelar una venta, **Cancelación de venta**; para devoluciones, **Devolución de venta**, **Devolución a proveedor** o **Devolución de anticipo**.
5. Seleccione **Crear elemento**. Verá «Elemento creado».

Un elemento no se borra: se desactiva con **Desactivar** y se puede recuperar con **Reactivar**. En el mismo lugar se administran **Monedas**, **Formas de pago** y **Divisiones territoriales**.

### Series y folios

Cada documento recibe su folio de una serie: el prefijo y un número que avanza. En la primera configuración se crean las series de la sucursal; revíselas antes de operar.

1. Abra `/administracion/series`.

   ![Series de folios de la sucursal](imagenes/03-series.png)

2. Para corregir una serie seleccione **Editar**; para agregar una, **Nueva serie**.
3. Escriba el **Prefijo**, el **Siguiente folio** y la **Longitud**.
4. Seleccione **Guardar cambios** o **Crear serie**.

El siguiente folio solo puede avanzar. Cuando la serie ya entregó folios, su prefijo y su longitud ya no se cambian: cree otra serie o desactívela.

### Encender o apagar un módulo

1. Abra `/administracion/modulos`.

   ![Lista de módulos con su estado y dependencias](imagenes/04-modulos.png)

2. Busque el módulo y seleccione **Habilitar** o **Deshabilitar**.
3. Confirme en el cuadro que aparece.

El cambio vale para toda la empresa y no borra datos. No se puede deshabilitar un módulo obligatorio, uno del que dependan otros habilitados ni uno con trabajo abierto (turnos de caja, saldos por cobrar, por pagar o a favor, comprobantes pendientes, movimientos de inventario sin cerrar u órdenes de servicio abiertas).

### Consultar la licencia

1. Abra `/administracion/licencia`.

   ![Licencia instalada con sus derechos](imagenes/05-licencia.png)

2. Revise el **Estado** y la columna **Hasta** de cada derecho.

Cuando un derecho se acerca a su vencimiento (15 días de aviso de origen) aparece arriba el aviso **Licencia** con el enlace **Ver la licencia**, solo para quien puede editar parámetros. Cada derecho pasa por **Por vencer**, **En gracia** y **Vencido**. La licencia no limita la venta. Sí se puede rechazar el alta que rebase el tope contratado, y habilitar un módulo que no está contratado.

Para instalar una licencia nueva (pide el permiso de habilitar módulos):

1. Elija el archivo en **Archivo de licencia**.
2. Revise lo que se muestra: todavía no está instalada.
3. Seleccione **Confirmar e instalar**, o **Cancelar** (o la tecla Esc) para descartarla.

### Confirmar una versión de precios en espera

Cuando llega del central una versión que cambia más precios que el porcentaje fijado para la sucursal, queda en espera y se sigue vendiendo con la versión anterior. Esta pantalla trata de precios, no de actualizaciones del programa.

1. Abra `/administracion/versiones-en-espera`.

   ![Versiones de precios en espera](imagenes/06-versiones-en-espera.png)

2. Revise la proporción de precios que cambian.
3. Para aplicarla, seleccione **Confirmar** y vuelva a seleccionar **Confirmar** en el cuadro: los precios cambian de inmediato.
4. Para no aplicarla, seleccione **Rechazar**, escriba el **Motivo del rechazo** y seleccione **Rechazar versión**.

## Si algo sale mal

| Mensaje exacto                                                                                                                    | Qué significa                                                                                   | Qué hacer                                       |
| --------------------------------------------------------------------------------------------------------------------------------- | ----------------------------------------------------------------------------------------------- | ----------------------------------------------- |
| «No tienes permiso para realizar esta acción.»                                                                                    | Su rol no permite la operación.                                                                 | Pida el permiso al administrador de la empresa. |
| «Revisa los datos e inténtalo de nuevo.»                                                                                          | El servidor no entendió lo capturado.                                                           | Revise los campos y repita.                     |
| «No existe o no tiene acceso.»                                                                                                    | El registro ya no está o no es de su empresa o sucursal.                                        | Actualice la lista.                             |
| «Otra persona cambió este registro mientras usted lo editaba. Recargue para ver la versión vigente; sus cambios no se guardaron.» | Alguien guardó antes que usted.                                                                 | Seleccione **Recargar** y capture de nuevo.     |
| «No hay conexión con el servidor de la sucursal. Revisa la red e inténtalo de nuevo.»                                             | La PC no alcanza el servidor.                                                                   | Revise la red y repita.                         |
| «No se pudo completar la operación por un problema del servidor. Inténtalo de nuevo; si sigue, avisa al administrador.»           | Falla del servidor.                                                                             | Repita; si sigue, avise a soporte.              |
| «Tu sesión terminó. Inicie sesión de nuevo.»                                                                                      | La sesión venció.                                                                               | Vuelva a entrar.                                |
| «No se pudo completar la operación porque no cumple una regla.»                                                                   | El servidor rechazó el cambio sin un texto propio; en módulos puede ser que no esté contratado. | Revise la licencia o avise a soporte.           |

Los mensajes propios de cada pantalla están en la [referencia](referencia.md).

## Relacionado

- [Referencia por pantalla](referencia.md)
- [Configuración inicial de la sucursal](../../../../docs/guias/configuracion-inicial-de-la-sucursal.md)
