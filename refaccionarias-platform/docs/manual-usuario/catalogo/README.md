# Catálogo de productos y precios

## Para qué sirve

Aquí se dan de alta los productos y servicios, se clasifican, se les asignan impuestos y precios, y se cargan desde un archivo. Lo que se capture aquí es lo que se busca y se cobra al vender.

El detalle de cada botón, campo y mensaje está en la [referencia por pantalla](referencia.md).

## Quién lo hace y qué permiso necesita

Los productos y sus clasificaciones los capturan normalmente el Administrador de empresa y el Comprador; las listas y los precios de la empresa, el Administrador de empresa. Los demás puestos consultan según sus permisos. Los nombres son los que se ven en **Administración**, apartado de roles.

| Para                                                             | Permiso                                                                                                                         |
| ---------------------------------------------------------------- | ------------------------------------------------------------------------------------------------------------------------------- |
| Ver productos, clasificaciones e impuestos                       | Consultar el catálogo de conceptos y sus clasificaciones <!-- permiso: cat.producto.consultar -->                               |
| Crear y cambiar productos, clasificaciones, impuestos e importar | Administrar conceptos, clasificaciones e importaciones del catálogo <!-- permiso: cat.producto.administrar -->                  |
| Ver listas de precios y precios                                  | Consultar listas de precios y precios <!-- permiso: cat.precio.consultar -->                                                    |
| Crear listas, cambiar precios y fijar la política por sucursal   | Administrar listas de precios y precios <!-- permiso: cat.precio.administrar -->                                                |
| Ver y capturar el costo, y ver el margen mínimo                  | Consultar y escribir el costo de referencia y consultar el margen mínimo <!-- permiso: cat.costo.consultar -->                  |
| Autorizar un precio menor que el costo                           | Autorizar un precio por debajo del costo <!-- permiso: cat.precio.autorizar -->                                                 |
| Poner el precio propio de la sucursal                            | Poner o cancelar el precio de su sucursal dentro de la política de la empresa <!-- permiso: cat.precio_sucursal.administrar --> |
| Autorizar una venta por debajo del margen mínimo                 | Autorizar una venta bajo el margen mínimo <!-- permiso: ven.margen.autorizar -->                                                |

Los permisos para administrar el catálogo y los precios, y para autorizar un precio bajo el costo, valen para toda la empresa.

## Antes de empezar

- Tenga creada al menos una **unidad de medida**: sin ella no se guarda un producto.
- Cree las categorías y marcas que vaya a usar.
- Cree los impuestos que correspondan, con las claves y tasas que le indique su contador.
- Cree al menos una **lista de precios** antes de capturar precios.

Para abrir el catálogo, elija **Catálogo** en el menú. Arriba aparecen las pestañas principales; las demás están en **Más opciones**.

## Pasos

### Crear clasificaciones e impuestos

1. En **Catálogo**, abra **Más opciones** y elija **Clasificaciones**.
2. Elija **Categorías**, **Marcas** o **Unidades de medida**.
3. Seleccione **Nueva categoría**, **Nueva marca** o **Nueva unidad de medida**.
4. Escriba la **Clave** y el **Nombre**, y seleccione **Crear categoría**, **Crear marca** o **Crear unidad de medida**. La clave ya no se podrá cambiar.

   ![Pantalla de clasificaciones con la lista de categorías](imagenes/03-clasificaciones.png)

5. Para los impuestos, abra **Más opciones**, elija **Impuestos** y seleccione **Nuevo impuesto**.
6. Escriba la **Clave**, el **Nombre** y la **Tasa (%)**, y seleccione **Crear impuesto**.

   ![Pantalla de impuestos con clave, nombre y tasa](imagenes/04-impuestos.png)

### Dar de alta un producto

1. En **Catálogo**, abra **Conceptos**. En el catálogo, un concepto es un producto, un servicio u otro concepto que se vende o se compra.

   ![Lista de conceptos con su buscador y sus filtros](imagenes/01-conceptos.png)

2. Antes de crear uno nuevo, búsquelo por código, código de barras o nombre en **Buscar concepto** (tecla **Alt B**). Así evita repetirlo.
3. Seleccione **Nuevo concepto** (tecla **Alt N**).
4. Elija el **Tipo**: **Producto**, **Servicio** o **Concepto**. El tipo ya no se podrá cambiar.
5. Escriba el **Código interno** y el **Nombre**. El código tampoco se podrá cambiar.
6. Si quiere, agregue **Descripción**, **Categoría** y **Marca**.
7. Elija la **Unidad de medida**.
8. Si es un producto que lleva control de existencias, deje marcada **Maneja existencias**.
9. Si tiene permiso para ver costos, escriba el **Costo de referencia**.
10. Si es un servicio, puede escribir el **Precio mínimo** y la **Duración estimada (minutos)**.
11. En **Impuestos**, marque los que le correspondan.
12. Para que se pueda leer con el escáner, seleccione **Agregar código**, escriba el código y elija **Código de barras**.
13. Seleccione **Crear concepto**.

    ![Formulario de un concepto nuevo](imagenes/02-concepto-nuevo.png)

14. Capture su precio como se explica en «Cambiar un precio».

Para agregar fotos, seleccione **Imágenes** en el renglón del producto, elija el archivo y seleccione **Subir archivo**. Para indicar qué otro producto puede sustituirlo, seleccione **Equivalencias**.

### Dejar de usar un producto

1. En **Conceptos**, seleccione **Desactivar** en su renglón.
2. Escriba el **Motivo** y seleccione **Desactivar**. No se borra: conserva su historial y ya no se vende.
3. Para volver a usarlo, elija **Inactivos** en **Estado** y seleccione **Reactivar**.

Si el producto se cambió por otro, seleccione **Editar**, elija el **Estado** **Sustituido**, busque el **Sustituto** y guarde. Si solo ya no se va a surtir, elija **Descontinuado**. Los productos descontinuados y sustituidos todavía se pueden vender.

### Cambiar un precio

El precio nuevo solo afecta las ventas nuevas. Las ventas ya hechas conservan el precio con que se cobraron, y las cotizaciones vigentes conservan su precio. Los precios anteriores no se borran ni se editan.

1. Abra **Más opciones** y elija **Precios**.
2. Elija la **Lista de precios** o busque el concepto para ver sus precios.

   ![Pantalla de precios con el filtro de lista y concepto](imagenes/07-precios.png)

3. Seleccione **Nuevo precio**.
4. Elija la **Lista de precios** y busque el **Concepto**.
5. Escriba el **Importe**, con punto decimal y hasta dos decimales.
6. En **Vigente desde**, deje el campo vacío para que rija desde ahora, o escriba una fecha y hora futuras para programarlo. Si elige en el calendario el día de hoy sin hora, se toma desde las cero horas y el sistema lo rechaza por estar en el pasado.
7. Escriba el **Motivo** y seleccione **Guardar precio**.
8. Si aparece un aviso, léalo y seleccione **Listo**.

Si el precio queda por debajo del costo, el sistema pide la autorización de una persona con permiso. Puede capturarla en ese momento con **Autorizar**, o dejarla pendiente con **Esperar a otra persona** y volver a guardar con los mismos datos cuando la autoricen.

Para cancelar un precio programado que todavía no rige, selecciónelo en la tabla con **Cancelar**, escriba el motivo si quiere y seleccione **Cancelar precio**.

#### Cambiar muchos precios a la vez

1. En **Precios**, seleccione **Cambio masivo**.
2. Elija la **Lista de precios**.
3. En **Qué conceptos alcanza**, elija al menos una **Categoría**, **Marca** o **Tipo**.
4. Elija **Porcentaje** o **Importe** y escriba el valor. Un número negativo baja el precio.
5. Elija el **Redondeo**: **Centavos**, **A .00** o **A .50**.
6. Escriba el **Motivo** y, si quiere programarlo, **Vigente desde**.
7. Seleccione **Simular** y revise los precios actuales y los nuevos. Todavía no cambia nada.
8. Si está de acuerdo, seleccione **Aplicar**. Si cambia cualquier dato, tiene que simular otra vez.

Si aparece **Sin respuesta**, seleccione **Reintentar**: envía lo mismo y no aplica el ajuste dos veces. No capture un cambio nuevo sin revisar antes los precios.

### Listas de precios y política de la sucursal

#### Crear una lista de precios

1. En **Catálogo**, abra **Listas de precios** y seleccione **Nueva lista**.

   ![Pantalla de listas de precios](imagenes/06-listas.png)

2. Escriba la **Clave**, el **Nombre** y, si quiere, la **Descripción**. Elija la **Moneda**.
3. Marque **El precio incluye impuesto** si los importes de esa lista ya lo traen. Cuando la lista ya tiene precios, esto no se puede cambiar.
4. Seleccione **Crear lista**.

Una lista no se borra: para dejar de usarla, edítela y desmarque **Lista activa**.

#### Permitir un precio propio por sucursal

La empresa decide cuánto puede alejarse una sucursal de su precio.

1. Abra **Más opciones** y elija **Política por sucursal**.

   ![Pantalla de la política de precio de sucursal](imagenes/08-politica-sucursal.png)

2. Seleccione **Nueva política**.
3. Elija la **Lista de precios** y, si la regla es solo para una categoría, la **Categoría**.
4. Escriba la **Variación mínima (%)** y la **Variación máxima (%)** sobre el precio de la empresa. La mínima puede ser negativa.
5. Deje marcada **Política activa** y seleccione **Crear política**.

Sin una política, ninguna sucursal puede poner su propio precio en esa lista.

#### Poner el precio de la sucursal

1. Abra **Más opciones** y elija **Precios de sucursal**.

   ![Pantalla de precios de sucursal](imagenes/09-precios-sucursal.png)

2. Seleccione **Nuevo precio de sucursal**.
3. Elija la lista y el concepto, escriba el **Importe** y el **Motivo**.
4. Seleccione **Guardar precio**. El sistema muestra el precio de la empresa y el rango permitido.

El precio de sucursal se usa al vender mientras esté dentro de la política. Si queda fuera, en la venta se usa el precio de la empresa; lo puede ver en la vista **Fuera de política**.

### Margen mínimo: qué pasa al vender por debajo

El margen se mide sobre el precio: precio menos costo, dividido entre el precio. Se puede fijar para una categoría o para un producto; el del producto manda sobre el de su categoría.

1. Abra **Más opciones** y elija **Margen mínimo**.

   ![Pantalla de márgenes mínimos](imagenes/05-margen-minimo.png)

2. Seleccione **Fijar un margen**.
3. Elija **De una categoría** o **De un producto** y escójalo.
4. Escriba el **Margen mínimo (%)** y seleccione **Fijar margen**.

Lo que ocurre depende del momento:

- **Al guardar un precio** por debajo del margen, el precio se guarda y, si usted puede ver costos, aparece un aviso.
- **Al vender** por debajo del margen (después de descuentos y sin impuesto, comparado con el costo promedio de las existencias), el sistema pide autorización con el título de acción «Venta por debajo del margen mínimo». La puede dar una persona con el permiso Autorizar una venta bajo el margen mínimo. <!-- permiso: ven.margen.autorizar --> La pantalla de autorización no muestra el costo ni el margen.
- Si el producto no tiene margen fijado o todavía no tiene costo promedio, la venta no pide esta autorización.

### Importar productos desde archivo

1. En **Catálogo**, abra **Importación**.

   ![Pantalla de importación del catálogo](imagenes/10-importacion.png)

2. Seleccione **Descargar plantilla**. Se guarda el archivo `plantilla-catalogo.csv`.
3. Ábralo en Excel y llene una fila por concepto. La columna `codigo` es obligatoria. Para un concepto nuevo también son obligatorios `nombre`, `tipo` y `unidad`.
4. Si el `codigo` ya existe, la fila actualiza ese concepto: las celdas vacías no cambian lo que tenía.
5. Guarde con **Archivo**, **Guardar como**, «CSV UTF-8 (delimitado por comas)». No lo guarde como libro de Excel.
6. En **Archivo de la plantilla (.csv)**, elija el archivo.
7. Seleccione **Simular**. Revise cuántas filas son correctas y, si hay errores, corrija las filas indicadas en el archivo.
8. Elija otra vez el archivo corregido y simule de nuevo.
9. Sin errores, seleccione **Aplicar**. La importación se aplica completa o no se aplica.

Con más de 5000 filas se procesa en segundo plano y la pantalla muestra el avance. El archivo puede tener hasta 50,000 filas y pesar hasta 5 MB.

## Si algo sale mal

| Mensaje exacto                                                                                                                                | Qué significa                                    | Qué hacer                                          |
| --------------------------------------------------------------------------------------------------------------------------------------------- | ------------------------------------------------ | -------------------------------------------------- |
| «Ya existe un concepto con ese código.» <!-- error: cat.concepto.codigo_repetido -->                                                          | El código interno ya está usado                  | Búsquelo en la lista o use otro código             |
| «Ese código de barras o secundario ya lo usa otro concepto.» <!-- error: cat.codigo.repetido -->                                              | El código pertenece a otro producto              | Revise el código capturado                         |
| «La categoría, la marca, la unidad o el impuesto elegido no existe o está inactivo.» <!-- error: cat.concepto.referencia_no_valida -->        | Lo elegido ya no se puede usar                   | Cierre, vuelva a abrir y elija otro                |
| «El importe es igual al precio vigente: no hay nada que cambiar.» <!-- error: cat.precio.sin_cambio -->                                       | El precio es el mismo                            | No capture nada o cambie el importe                |
| «La vigencia no puede ser anterior a este momento.» <!-- error: cat.precio.vigencia_en_el_pasado -->                                          | La fecha ya pasó                                 | Deje el campo vacío o ponga una fecha futura       |
| «Ya hay un precio programado que se traslapa con esa fecha. Cancélelo antes o elija otra fecha.» <!-- error: cat.precio.vigencia_traslape --> | Hay otro precio programado                       | Cancele el programado o elija una fecha posterior  |
| «El archivo tiene errores: no se aplicó nada.» <!-- error: cat.importacion.con_errores -->                                                    | Alguna fila no es válida                         | Corrija las filas y simule de nuevo                |
| «El importe sale del rango que fija la política de la empresa para esta lista.» <!-- error: cat.precio_sucursal.fuera_de_politica -->         | El precio de sucursal está fuera de lo permitido | Capture un importe dentro del rango que se muestra |
| «No tienes permiso para realizar esta acción.»                                                                                                | Su usuario no tiene el permiso                   | Pida el permiso al administrador                   |
| «Otra persona cambió este registro mientras usted lo editaba. Recargue para ver la versión vigente; sus cambios no se guardaron.»             | Alguien guardó antes que usted                   | Cierre, vuelva a abrir y repita el cambio          |
| «No hay conexión con el servidor de la sucursal. Revisa la red e inténtalo de nuevo.»                                                         | La computadora no alcanza al servidor            | Revise la red                                      |

Los demás mensajes están en la [referencia por pantalla](referencia.md).

## Relacionado

- [Referencia por pantalla del catálogo](referencia.md)
- [Hoja de trabajo para reunir conceptos y precios antes de importar](../../../../docs/guias/plantillas-importacion/08-catalogo-conceptos-y-precios.xlsx). La importación usa la plantilla que descarga la pantalla.
- Los capítulos de venta de mostrador, existencias y búsqueda por vehículo y compatibilidad.
