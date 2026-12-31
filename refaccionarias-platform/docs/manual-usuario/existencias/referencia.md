# Referencia: Existencias

Todas las pantallas se abren desde **Existencias**, en la pestaña con su nombre. Cada pestaña aparece solo si su rol tiene el permiso. Se requiere además que la PC tenga habilitado el módulo.

Lo que tienen en común las listas:

- El interruptor **Ver 50 filas** muestra más renglones por página.
- Abajo de la lista: **Primero**, **Anterior**, **Siguiente** y **Último**, con la página y el total.
- Si falla la consulta aparece el mensaje y **Reintentar**. Si ya había datos, se conservan con el aviso «Se muestra lo último que se cargó; puede estar desactualizado.»
- Una lista vacía ofrece **Actualizar**.
- Sin permiso aparece un aviso y **Volver al inicio**.
- Con la lista seleccionada, las flechas, **Inicio** y **Fin** mueven la fila; **Enter** o doble clic abren el detalle donde lo hay. **Esc** cierra los paneles.

## Existencias

### Ruta y cómo se llega

**Existencias**, pestaña **Existencias**: `/existencias/saldos`.

### Qué muestra

Arriba: **Con existencia**, **Por resurtir**, **Negativos pendientes** y, con permiso de costos, **Valor del inventario**. Abajo, la lista con **Código**, **Producto**, **Almacén**, **Existencia**, **Reservado**, **Disponible**, **En tránsito**, **Costo promedio** (con permiso de costos) y **Acciones**.

### Botones y opciones

| Botón u opción | Qué hace | Cuándo se usa | Permiso | Si falla |
|---|---|---|---|---|
| **Kardex** (o **Enter** en la fila) | Abre los movimientos del producto en ese almacén | Para saber por qué hay esa cantidad | Consultar existencias <!-- permiso: inv.existencia.consultar --> | Aviso con **Reintentar** |
| **Registrar movimiento** | Abre la captura de una entrada o salida manual | Merma o ajuste directo | Registrar movimientos <!-- permiso: inv.movimiento.registrar --> | «No hay existencia disponible suficiente y la sucursal no permite existencia negativa.» <!-- error: BR-INV-006 --> |
| **Desde (AAAA-MM-DD)**, **Hasta (AAAA-MM-DD)**, **Tipo**, **Aplicar** | Filtran el kardex | Para revisar un periodo o un tipo | Consultar existencias | «Escriba una fecha real como AAAA-MM-DD o elíjala en el calendario.» |
| **Más recientes primero** | Cambia el orden del kardex; se toma al aplicar | Para ver lo último arriba | Consultar existencias | — |
| **Cerrar** | Cierra el kardex | Al terminar | Ninguno | — |
| **Cancelar** (movimiento) | Cierra sin registrar | Si no va a capturar | Ninguno | — |
| **Reintentar** (movimiento) | Vuelve a enviar lo mismo | Si no llegó la respuesta | Registrar movimientos | No se duplica |

### Campos y filtros

- **Buscar producto**: código o nombre; busca al escribir y con **Enter**.
- **Almacén**: uno o **Todos los almacenes**.
- **Solo con existencia**: casilla.
- En el kardex: columnas **Fecha**, **Tipo**, **Entrada**, **Salida**, **Costo unitario** (con permiso de costos), **Existencia**, **Origen** y **Usuario**. **Tipo** ofrece Entrada por compra, Entrada por traspaso, Existencia inicial, Ajuste de entrada, Salida por traspaso, Merma, Ajuste de salida y Ajuste de conteo. Un movimiento que corrige a otro dice **Compensa otro movimiento**; el corregido, **Compensado**.
- «Este producto todavía no tiene movimientos en el almacén.» aparece si no hay historia.
- En el movimiento: **Tipo de movimiento**, **Cantidad**, **Costo unitario** (solo en entradas), **Motivo** (obligatorio) y **Observaciones**.

### Atajos de teclado

**Enter** en la búsqueda busca; **Enter** en la fila abre el kardex; **Esc** cierra el panel.

## Verificación de saldos

### Ruta y cómo se llega

**Existencias**, pestaña **Verificación de saldos**: `/existencias/verificacion`.

### Qué muestra

La **Última verificación** (fecha, saldos revisados y diferencias) o **Nunca verificada**. Si no hay diferencias, **Sin diferencias**. Cuando hay más diferencias de las que caben, lo avisa: recalcule las mostradas y verifique otra vez.

### Botones y opciones

| Botón u opción | Qué hace | Cuándo se usa | Permiso | Si falla |
|---|---|---|---|---|
| **Verificar ahora** | Compara todos los saldos | Ante una duda de existencia | Verificar y recalcular <!-- permiso: inv.saldo.recalcular --> | **Reintentar la verificación**; no se duplica |
| Casillas y **Recalcular marcadas** | Abre la confirmación | Para corregir las líneas con diferencia | Verificar y recalcular | «Marque al menos una línea.» |
| **Recalcular** (confirmación) | Cambia el saldo por el calculado | Con el motivo escrito | Verificar y recalcular | «Un producto está en un conteo sin terminar de ese almacén. Cancele el conteo y después recalcule. No se cambió ningún saldo.» <!-- error: inv.verificacion.producto_en_conteo --> |
| **Abrir el conteo** | Abre el conteo que impide recalcular | Cuando aparece ese aviso | Conteos o autorizar ajustes <!-- permiso: inv.conteo.ejecutar --> | — |
| **Cancelar** | Cierra la confirmación | Si no va a recalcular | Ninguno | — |

### Campos y filtros

**Motivo**: obligatorio, hasta 200 caracteres.

### Atajos de teclado

**Esc** cierra la confirmación.

## Reservas

### Ruta y cómo se llega

**Existencias**, pestaña **Reservas**: `/existencias/reservas`.

### Qué muestra

Las reservas, con su estado y el documento que las pidió.

### Botones y opciones

| Botón u opción | Qué hace | Cuándo se usa | Permiso | Si falla |
|---|---|---|---|---|
| **Activas**, **Consumidas**, **Liberadas**, **Todas** | Filtran por estado | Siempre | Consultar existencias <!-- permiso: inv.existencia.consultar --> | Aviso con **Reintentar** |
| **Solo vencidas** | Muestra las que pasaron su vigencia | Para depurar apartados | Consultar existencias | — |
| **Liberar** | Suelta lo pendiente, con motivo | Si el apartado ya no se necesita | Liberar una reserva a mano <!-- permiso: inv.reserva.liberar --> | «La reserva ya fue consumida o liberada.» <!-- error: inv.reserva.transicion_invalida --> |

### Campos y filtros

**Estado de la reserva**, **Almacén**, **Solo vencidas**.

### Atajos de teclado

**Esc** cierra el cuadro del motivo.

## Negativos pendientes

### Ruta y cómo se llega

**Existencias**, pestaña **Negativos pendientes**: `/existencias/negativos`.

### Qué muestra

Los saldos negativos y su regularización.

### Botones y opciones

| Botón u opción | Qué hace | Cuándo se usa | Permiso | Si falla |
|---|---|---|---|---|
| **Pendientes**, **Regularizados**, **Todos** | Filtran por estado | Para revisar | Consultar existencias <!-- permiso: inv.existencia.consultar --> | Aviso con **Reintentar** |

### Campos y filtros

**Estado del negativo** y **Almacén**.

### Atajos de teclado

Los de las listas.

## Valuación

### Ruta y cómo se llega

**Existencias**, pestaña **Valuación**: `/existencias/valuacion`.

### Qué muestra

El **Valor total** a la fecha y el detalle por producto y almacén.

### Botones y opciones

| Botón u opción | Qué hace | Cuándo se usa | Permiso | Si falla |
|---|---|---|---|---|
| **Consultar** | Calcula la valuación | Al cambiar fecha o almacén | Consultar costos <!-- permiso: cat.costo.consultar --> | «La fecha no puede ser futura.» |

### Campos y filtros

**Fecha (AAAA-MM-DD)** (con calendario) y **Almacén**.

### Atajos de teclado

**Enter** en la fecha consulta.

## Almacenes

### Ruta y cómo se llega

**Existencias**, pestaña **Almacenes**: `/existencias/almacenes`.

### Qué muestra

**Clave**, **Nombre**, **Tipo**, **Estado** (**Activo** o **Inactivo**) y **Acciones**.

### Botones y opciones

| Botón u opción | Qué hace | Cuándo se usa | Permiso | Si falla |
|---|---|---|---|---|
| **Nuevo almacén**, **Crear almacén** | Da de alta un almacén | Al abrir uno | Administrar empresas y sucursales <!-- permiso: core.sucursal.administrar --> | «Ya existe un almacén con esa clave en esta sucursal.» <!-- error: inv.almacen.clave_repetida --> |
| **Editar** (o **Enter** en la fila), **Guardar cambios** | Cambia nombre, tipo o **Activo** | Al corregir o dar de baja | Administrar empresas y sucursales | «No se puede desactivar: el almacén tiene existencia, reservas o mercancía en tránsito.» <!-- error: inv.almacen.con_existencia --> |
| **Ubicaciones** | Abre los lugares del almacén | Para acomodar mercancía | Consultar existencias <!-- permiso: inv.existencia.consultar --> | Aviso en el panel |
| **Agregar ubicación** | Crea un lugar | Al organizar el almacén | Administrar empresas y sucursales | «Ya existe una ubicación con esa clave dentro del mismo nivel superior.» <!-- error: inv.ubicacion.clave_repetida --> |
| **Activar** / **Desactivar** | Cambia el estado de la ubicación | Si deja de usarse | Administrar empresas y sucursales | Aviso en el panel |
| **Cancelar**, **Cerrar** | Cierran sin más cambios | Al terminar | Ninguno | — |

### Campos y filtros

Almacén: **Clave** (obligatoria, no se cambia), **Nombre** (obligatorio), **Tipo** y **Activo** (al editar). Ubicación: **Ubicación superior**, **Nivel**, **Clave de la ubicación** y **Nombre de la ubicación**.

### Atajos de teclado

**Enter** guarda el formulario; **Esc** cierra el panel.

## Existencia inicial

### Ruta y cómo se llega

**Existencias**, pestaña **Existencia inicial**: `/existencias/apertura`.

### Qué muestra

La plantilla, la carga por archivo, la captura a mano y el resultado.

### Botones y opciones

| Botón u opción | Qué hace | Cuándo se usa | Permiso | Si falla |
|---|---|---|---|---|
| **Descargar plantilla** | Baja el archivo por llenar | Antes de cargar | Movimientos y costos <!-- permiso: inv.movimiento.registrar --> <!-- permiso: cat.costo.consultar --> | Aviso en pantalla |
| **Agregar línea**, **Quitar** | Arman la lista a mano | Pocos productos | Movimientos y costos | — |
| **Simular líneas** | Simula la captura | Antes de aplicar | Movimientos y costos | «La cantidad debe ser mayor que cero.» |
| **Simular** | Revisa sin cambiar nada | Antes de aplicar | Movimientos y costos | «El archivo no es válido. Use la plantilla.» <!-- error: inv.apertura.archivo_no_valido --> |
| **Aplicar** | Carga la existencia | Tras simular sin errores | Movimientos y costos | «El archivo o los datos cambiaron desde la simulación. Simule de nuevo antes de aplicar.» <!-- error: inv.apertura.simulacion_obsoleta --> |
| **Reintentar** | Vuelve a enviar lo mismo | Si no hubo respuesta | Movimientos y costos | No se duplica |

### Campos y filtros

**Almacén de la existencia inicial**, **Archivo de la plantilla (.csv)**; por línea, código, cantidad y costo unitario (obligatorios). El resultado indica filas, correctas, con error, movimientos creados, quién y cuándo; los errores se listan por fila (o línea), columna y error.

### Atajos de teclado

**Enter** en un campo de la captura simula las líneas.

## Mínimos y máximos

### Ruta y cómo se llega

**Existencias**, pestaña **Mínimos y máximos**: `/existencias/minimos`.

### Qué muestra

**Producto**, **Almacén**, **Mínimo**, **Punto de reorden**, **Máximo** y **Acciones**. Lo no definido dice **Sin definir**.

### Botones y opciones

| Botón u opción | Qué hace | Cuándo se usa | Permiso | Si falla |
|---|---|---|---|---|
| **Definir umbrales** | Abre el formulario en blanco | Producto sin definir | Fijar mínimos y máximos <!-- permiso: inv.movimiento.registrar --> | «Para elegir un producto necesita el permiso de consultar el catálogo.» |
| **Editar** (o **Enter** en la fila) | Cambia los de ese producto | Al ajustar | Fijar mínimos y máximos | «Se exige mínimo, punto de reorden y máximo en ese orden.» <!-- error: inv.producto_almacen.rango_invalido --> |
| **Guardar**, **Cancelar** | Guardan o cierran | Al terminar | Fijar mínimos y máximos | Aviso en el panel |
| **Reintentar** | Vuelve a leer los valores actuales | Si no se pudieron leer | Fijar mínimos y máximos | «No se pudieron leer los umbrales vigentes.» |

### Campos y filtros

**Buscar producto**, **Almacén**; en el formulario, **Producto**, **Almacén**, **Mínimo**, **Punto de reorden** y **Máximo**.

### Atajos de teclado

**Enter** guarda; **Esc** cierra.

## Resurtido

### Ruta y cómo se llega

**Existencias**, pestaña **Resurtido**: `/existencias/resurtido`.

### Qué muestra

**Producto**, **Almacén**, **Existencia**, **Disponible**, **En tránsito**, **Mínimo**, **Punto de reorden**, **Máximo** y **Cantidad sugerida**.

### Botones y opciones

| Botón u opción | Qué hace | Cuándo se usa | Permiso | Si falla |
|---|---|---|---|---|
| **Almacén** | Limita la lista a un almacén | Al surtir uno | Consultar existencias <!-- permiso: inv.existencia.consultar --> | Aviso con **Reintentar** |

### Campos y filtros

**Almacén**.

### Atajos de teclado

Los de las listas.

## Sin movimiento

### Ruta y cómo se llega

**Existencias**, pestaña **Sin movimiento**: `/existencias/sin-movimiento`.

### Qué muestra

Los productos con existencia que llevan al menos los días indicados sin movimiento. Con permiso de costos, **Costo promedio** y **Valor**.

### Botones y opciones

| Botón u opción | Qué hace | Cuándo se usa | Permiso | Si falla |
|---|---|---|---|---|
| **Consultar** | Arma la lista | Con los días escritos | Consultar existencias <!-- permiso: inv.existencia.consultar --> | «Escriba un número de días mayor que cero.» |

### Campos y filtros

**Días sin movimiento** (obligatorio) y **Almacén**.

### Atajos de teclado

**Enter** en los días consulta.
