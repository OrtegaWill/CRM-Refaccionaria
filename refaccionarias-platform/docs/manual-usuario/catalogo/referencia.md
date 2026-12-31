# Referencia por pantalla del catálogo

[Volver al capítulo](README.md)

Las pestañas principales del catálogo son **Conceptos**, **Listas de precios** e **Importación**; las demás pantallas de este capítulo están en **Más opciones**. La pestaña abierta siempre se ve arriba. Solo aparecen las que su usuario tiene permiso de usar. Si no puede ver ninguna, aparece «No tienes subsecciones de Catálogo disponibles», con el botón **Volver al inicio**. Si entra a una pantalla sin permiso, el botón **Volver al inicio** lo regresa al inicio.

## Lo común a las pantallas con tabla

| Botón u opción | Qué hace | Cuándo se usa | Permiso | Si falla |
|---|---|---|---|---|
| **Ver 50 filas** | Muestra 50 renglones por página | Cuando quiere ver más de una vez | El de la pantalla | — |
| **Primero**, **Anterior**, **Siguiente**, **Último** | Cambia de página; abajo se lee la página, el total de páginas y cuántos registros hay | Cuando la lista no cabe | El de la pantalla | — |
| **Reintentar** | Vuelve a pedir los datos | Cuando aparece un aviso de error | El de la pantalla | El mismo aviso |
| **Cerrar** (X) y tecla **Esc** | Cierra el panel o el cuadro sin guardar | Para salir | — | — |

**Atajos en la tabla**, con el cursor sobre ella: flechas arriba y abajo para moverse, **Inicio** y **Fin**, **Re Pág** y **Av Pág**. En Conceptos, Clasificaciones, Impuestos, Margen mínimo y Listas de precios, **Intro** o doble clic sobre un renglón lo abre para editarlo, si tiene permiso.

## Conceptos

### Ruta y cómo se llega

**Catálogo**, pestaña **Conceptos**: `/catalogo/conceptos`.

### Qué muestra

Arriba, indicadores de **Productos** y **Servicios** (sin contar los inactivos), **Inactivos** (no aparecen al vender) y **Listas de precios** activas, según sus permisos. Abajo, la lista con **Código**, **Nombre**, **Tipo**, **Costo** (solo si puede ver costos), **Coincidencia**, **Estado** y **Acciones**. **Coincidencia** dice por qué apareció al buscar: **Código interno**, **Código de barras**, **Código secundario** o **Texto**. El **Estado** es **Activo**, **Descontinuado**, **Sustituido** (con el código del sustituto) o **Inactivo**. La marca **Por revisar** señala un producto que todavía no se revisa: no se edita ni se desactiva aquí.

![Lista de conceptos](imagenes/01-conceptos.png)

### Botones y opciones

| Botón u opción | Qué hace | Cuándo se usa | Permiso | Si falla |
|---|---|---|---|---|
| **Nuevo concepto** | Abre el formulario de alta | Para dar de alta | Administrar conceptos, clasificaciones e importaciones del catálogo <!-- permiso: cat.producto.administrar --> | Ver los mensajes del formulario |
| **Quitar filtros** | Borra la búsqueda y los filtros | Cuando aparece «Ningún concepto coincide» | Consultar el catálogo de conceptos y sus clasificaciones <!-- permiso: cat.producto.consultar --> | — |
| **Historial** | Muestra los últimos 50 cambios del concepto, del costo y de los precios, con fecha, persona, valor anterior y nuevo, lista y motivo. Si no hay, dice «Todavía no hay cambios registrados.» Los cambios de costo solo se ven con permiso de costo | Para saber quién cambió algo | Consultar el catálogo de conceptos y sus clasificaciones <!-- permiso: cat.producto.consultar --> | **Reintentar** |
| **Imágenes** | Muestra las fotos, con **Descargar** | Para ver o agregar fotos | Consultar el catálogo de conceptos y sus clasificaciones <!-- permiso: cat.producto.consultar --> | **Reintentar** |
| **Subir archivo** (dentro de Imágenes) | Carga la imagen elegida en **Imagen del producto**: JPG o PNG de hasta 10 MB | Para agregar una foto | Administrar conceptos, clasificaciones e importaciones del catálogo <!-- permiso: cat.producto.administrar --> | «Solo se permiten imágenes JPG o PNG.», «El archivo está vacío.» o «El archivo pesa más de 10 MB. Elija uno más pequeño.» |
| **Equivalencias** | Muestra los productos equivalentes | Para ver o definir sustitutos | Consultar el catálogo de conceptos y sus clasificaciones <!-- permiso: cat.producto.consultar --> | **Reintentar** |
| **Agregar equivalencia** | Busca el **Producto equivalente**, elige el **Sentido** (**En los dos sentidos** o **Solo este por aquel**) y una **Nota** | Para registrar que un producto puede usarse por otro | Administrar conceptos, clasificaciones e importaciones del catálogo <!-- permiso: cat.producto.administrar --> | «Elija el producto equivalente.» o «Esa equivalencia ya existe.» <!-- error: cat.equivalencia.repetida --> |
| **Editar** (equivalencia) | Cambia el sentido y la nota; termina con **Guardar cambios** o **Cancelar** | Para corregir | Administrar conceptos, clasificaciones e importaciones del catálogo <!-- permiso: cat.producto.administrar --> | El aviso dentro del panel |
| **Desactivar** / **Activar** (equivalencia) | Deja de usar o vuelve a usar la equivalencia; no se borra | Cuando ya no aplica | Administrar conceptos, clasificaciones e importaciones del catálogo <!-- permiso: cat.producto.administrar --> | El aviso dentro del panel |
| **Editar** | Abre el concepto | Para cambiar sus datos | Administrar conceptos, clasificaciones e importaciones del catálogo <!-- permiso: cat.producto.administrar --> | Ver los mensajes del formulario |
| **Desactivar** | Pide el **Motivo** y lo deja inactivo | Cuando ya no se va a vender | Administrar conceptos, clasificaciones e importaciones del catálogo <!-- permiso: cat.producto.administrar --> | «Esta acción no es válida en el estado actual del concepto.» <!-- error: cat.concepto.transicion_invalida --> |
| **Reactivar** | Pide confirmar («Queda en bitácora») y lo vuelve a usar | Para recuperar un inactivo | Administrar conceptos, clasificaciones e importaciones del catálogo <!-- permiso: cat.producto.administrar --> | «Esta acción no es válida en el estado actual del concepto.» <!-- error: cat.concepto.transicion_invalida --> |

Una equivalencia declarada desde el otro producto se ve con «La declaró otro producto: se cambia desde» y su código, que lo lleva a ese producto. Sin equivalencias dice «Este producto todavía no tiene equivalencias.»

### Campos y filtros

- **Buscar concepto:** código, código de barras o nombre. Busca al escribir y al presionar **Intro**; la X limpia la búsqueda.
- **Filtrar por tipo:** **Todos**, **Productos**, **Servicios**, **Conceptos**.
- **Estado:** **Activos** (todos menos los inactivos), **Inactivos**, **Todos**.

### Formulario del concepto

![Formulario de concepto nuevo](imagenes/02-concepto-nuevo.png)

| Campo | Obligatorio | Qué acepta |
|---|---|---|
| **Tipo** | Sí; no se cambia después | **Producto**, **Servicio**, **Concepto** |
| **Código interno** | Sí; no se cambia después | Texto |
| **Nombre** | Sí | Texto |
| **Descripción** | No | Texto |
| **Categoría**, **Marca** | No | Las activas; se puede buscar |
| **Unidad de medida** | Sí | Las activas. El enlace **crear una unidad de medida** cierra el formulario y abre Clasificaciones |
| **Maneja existencias** | Solo en productos | Marcado o sin marcar |
| **Costo de referencia** | No; solo con permiso de costo | Importe con hasta dos decimales |
| **Precio mínimo**, **Duración estimada (minutos)** | No; solo en servicios | Importe; número entero de minutos |
| **Impuestos** | No | Los impuestos activos; se marcan los que apliquen |
| **Códigos de barras y secundarios** | No | **Agregar código**, escribir y elegir **Código de barras** o **Código secundario**; **Quitar** elimina el renglón |
| **Estado** (solo al editar) | — | **Activo**, **Descontinuado**, **Sustituido** |
| **Sustituto** (si el estado es Sustituido) | Sí | Otro concepto |

Los botones son **Crear concepto** (o **Guardar cambios**) y **Cancelar**.

| Mensaje | Qué hacer |
|---|---|
| «Escriba el código interno.», «Escriba el nombre.», «Elija la unidad de medida.», «Elija el sustituto.» | Complete el campo |
| «Escriba un importe con hasta dos decimales.», «Escriba los minutos como un número entero.» | Corrija el número |
| «Ya existe un concepto con ese código.» <!-- error: cat.concepto.codigo_repetido --> | Use otro código |
| «Ese código de barras o secundario ya lo usa otro concepto.» <!-- error: cat.codigo.repetido --> | Revise el código |
| «La categoría, la marca, la unidad o el impuesto elegido no existe o está inactivo.» <!-- error: cat.concepto.referencia_no_valida --> | Elija otro |
| «Solo un producto puede manejar existencias.» <!-- error: cat.concepto.sin_existencias --> | Desmarque la casilla |
| «Un concepto sustituido necesita su sustituto.» <!-- error: cat.concepto.sustituto_requerido --> | Elija el sustituto |
| «El sustituto no es válido: no puede ser el mismo concepto, ni uno inactivo, ni formar un ciclo.» <!-- error: cat.concepto.sustituto_no_valido --> | Elija otro sustituto |
| «La unidad de medida no cambia si el producto ya tiene movimientos. Cree un producto nuevo o una equivalencia.» <!-- error: cat.concepto.cambio_unidad_con_operaciones --> | Cree otro producto |
| «Escriba el motivo.» <!-- error: cat.concepto.motivo_requerido --> | Escriba el motivo |

Al editar, si otra persona guardó antes, aparece también «Cierre y vuelva a abrir el concepto.»

### Atajos de teclado

- **Alt N:** nuevo concepto.
- **Alt B:** ir a **Buscar concepto**.

## Clasificaciones

### Ruta y cómo se llega

**Catálogo**, **Más opciones**, **Clasificaciones**: `/catalogo/clasificaciones`.

### Qué muestra

![Clasificaciones](imagenes/03-clasificaciones.png)

Según la opción elegida: **Clave**, **Nombre**, **Padre** (categorías) o **Conversiones** (unidades), **Estado** (**Activa** o **Inactiva**) y **Acciones**. Si está vacía, invita a crear la primera.

### Botones y opciones

| Botón u opción | Qué hace | Cuándo se usa | Permiso | Si falla |
|---|---|---|---|---|
| **Categorías**, **Marcas**, **Unidades de medida** | Cambia la lista que se ve | Para elegir qué administrar | Consultar el catálogo de conceptos y sus clasificaciones <!-- permiso: cat.producto.consultar --> | **Reintentar** |
| **Nueva categoría**, **Nueva marca**, **Nueva unidad de medida** | Abre el formulario de alta | Para crear | Administrar conceptos, clasificaciones e importaciones del catálogo <!-- permiso: cat.producto.administrar --> | Ver los mensajes de abajo |
| **Editar** | Cambia nombre, padre, conversiones o si está **Activo** | Para corregir o desactivar | Administrar conceptos, clasificaciones e importaciones del catálogo <!-- permiso: cat.producto.administrar --> | «No se puede desactivar: hay conceptos activos que la usan.» <!-- error: cat.clasificacion.en_uso --> |

### Campos y filtros

- **Clave** (obligatoria, no se cambia) y **Nombre** (obligatorio).
- **Categoría padre** (solo categorías): opcional.
- **Conversiones** (solo unidades): **Agregar conversión**, elegir la unidad en **Hacia la unidad** y escribir el **Factor**; **Quitar** elimina el renglón.
- **Activo** (al editar): desmárquelo para desactivar. Nada se borra.
- Botones: **Crear** con el nombre de lo que crea (o **Guardar cambios**) y **Cancelar**.

| Mensaje | Qué hacer |
|---|---|
| «Escriba la clave.», «Escriba el nombre.» | Complete el campo |
| «Cada conversión necesita otra unidad distinta y un factor positivo, sin repetir.» | Revise las conversiones |
| «Ya existe una categoría con esa clave.» <!-- error: cat.categoria.clave_repetida --> | Use otra clave |
| «Ya existe una marca con esa clave.» <!-- error: cat.marca.clave_repetida --> | Use otra clave |
| «Ya existe una unidad de medida con esa clave.» <!-- error: cat.unidad.clave_repetida --> | Use otra clave |
| «La categoría padre no puede ser una descendiente de ella misma.» <!-- error: cat.categoria.ciclo --> | Elija otro padre |
| «Una conversión necesita un factor positivo, otra unidad distinta y no puede repetirse.» <!-- error: cat.unidad.conversion_invalida --> | Revise las conversiones |

### Atajos de teclado

No tiene atajos propios.

## Impuestos

### Ruta y cómo se llega

**Catálogo**, **Más opciones**, **Impuestos**: `/catalogo/impuestos`.

### Qué muestra

![Impuestos](imagenes/04-impuestos.png)

**Clave**, **Nombre**, **Tasa**, **Estado** (**Activo** o **Inactivo**) y **Acciones**.

### Botones y opciones

| Botón u opción | Qué hace | Cuándo se usa | Permiso | Si falla |
|---|---|---|---|---|
| **Nuevo impuesto** | Abre el formulario | Para crear | Administrar conceptos, clasificaciones e importaciones del catálogo <!-- permiso: cat.producto.administrar --> | «Ya existe un impuesto con esa clave.» <!-- error: cat.impuesto.clave_repetida --> |
| **Editar** | Cambia nombre, tasa o si está **Activo** | Para corregir o desactivar | Administrar conceptos, clasificaciones e importaciones del catálogo <!-- permiso: cat.producto.administrar --> | El aviso dentro del panel |

### Campos y filtros

**Clave** (obligatoria, no se cambia), **Nombre** (obligatorio), **Tasa (%)** de 0 a 100 y **Activo** (al editar). Botones **Crear impuesto** o **Guardar cambios**, y **Cancelar**. Mensajes: «Escriba la clave.», «Escriba el nombre.», «La tasa es un porcentaje de 0 a 100.»

### Atajos de teclado

No tiene atajos propios.

## Margen mínimo

### Ruta y cómo se llega

**Catálogo**, **Más opciones**, **Margen mínimo**: `/catalogo/margenes`. Solo aparece si puede ver costos.

### Qué muestra

![Márgenes mínimos](imagenes/05-margen-minimo.png)

**De** (**Producto** o **Categoría**), **Nombre**, **Margen mínimo** y, si puede cambiarlos, **Acciones**. Si solo puede consultar, lo dice: «Solo consulta: cambiar un margen requiere además el permiso para administrar precios de toda la empresa.»

### Botones y opciones

| Botón u opción | Qué hace | Cuándo se usa | Permiso | Si falla |
|---|---|---|---|---|
| **Fijar un margen** | Crea el margen de una categoría o producto; si ya tenía, lo cambia | Para poner un margen | Consultar y escribir el costo de referencia y consultar el margen mínimo <!-- permiso: cat.costo.consultar --> y Administrar listas de precios y precios <!-- permiso: cat.precio.administrar --> | «El margen mínimo es de un producto o de una categoría, no de los dos ni de ninguno.» <!-- error: cat.margen.alcance_no_valido --> |
| **Cambiar** | Cambia el porcentaje | Para ajustar un margen | Los dos anteriores | El aviso dentro del panel |
| **Volver a cargar** | Pide la lista otra vez | Lista vacía, cuando solo consulta | Consultar y escribir el costo de referencia y consultar el margen mínimo <!-- permiso: cat.costo.consultar --> | **Reintentar** |

Un margen no se borra: se cambia.

### Campos y filtros

**Alcance del margen** (**De una categoría** o **De un producto**), **Categoría** o **Producto** (obligatorio) y **Margen mínimo (%)**, de 0 a menos de 100 con hasta cuatro decimales. Botones **Fijar margen** o **Guardar cambios**, y **Cancelar**. Mensajes: «Elija la categoría.», «Elija el producto.», «Escriba un porcentaje de 0 a menos de 100, con hasta cuatro decimales.»

### Atajos de teclado

No tiene atajos propios.

## Listas de precios

### Ruta y cómo se llega

**Catálogo**, pestaña **Listas de precios**: `/catalogo/listas`.

### Qué muestra

![Listas de precios](imagenes/06-listas.png)

**Clave**, **Nombre**, **Impuesto** (**Incluido** o **Aparte**), **Estado** (**Activa** o **Inactiva**) y **Acciones**.

### Botones y opciones

| Botón u opción | Qué hace | Cuándo se usa | Permiso | Si falla |
|---|---|---|---|---|
| **Nueva lista** | Abre el formulario | Para crear una lista | Administrar listas de precios y precios <!-- permiso: cat.precio.administrar --> | «Ya existe una lista de precios con esa clave.» <!-- error: cat.lista.clave_repetida --> |
| **Editar** | Cambia nombre, descripción, moneda, impuesto o si está activa | Para corregir o desactivar | Administrar listas de precios y precios <!-- permiso: cat.precio.administrar --> | «La lista ya tiene precios: no se puede cambiar si incluyen impuesto. Cree otra lista.» <!-- error: cat.lista.impuesto_no_modificable --> |

### Campos y filtros

- **Clave** (obligatoria, no se cambia), **Nombre** (obligatorio), **Descripción** y **Moneda** (obligatoria).
- **El precio incluye impuesto:** en una lista nueva se propone lo que la empresa eligió en su primera configuración. En una lista con precios no se puede cambiar: aunque la pantalla abra «Cambiar cómo se expresan los precios» y pida **Cambiar**, después aparece el mensaje de la tabla anterior.
- **Lista activa** (al editar).
- Botones **Crear lista** o **Guardar cambios**, y **Cancelar**.

Mensajes: «Escriba la clave.», «Escriba el nombre.», «Elija la moneda.» y «La moneda de la lista no es válida.» <!-- error: cat.lista.moneda_no_valida -->

### Atajos de teclado

No tiene atajos propios.

## Precios

### Ruta y cómo se llega

**Catálogo**, **Más opciones**, **Precios**: `/catalogo/precios`.

### Qué muestra

![Precios](imagenes/07-precios.png)

Primero pide «Elija una lista o un concepto». Después muestra **Código**, **Producto**, **Importe**, **Impuesto**, **Desde**, **Hasta**, **Estado** (**Vigente**, **Programado**, **Cerrado**, **Cancelado**), **Motivo**, **Capturó** y **Acciones**.

### Botones y opciones

| Botón u opción | Qué hace | Cuándo se usa | Permiso | Si falla |
|---|---|---|---|---|
| **Nuevo precio** | Captura un precio; el anterior se cierra al empezar el nuevo | Para cambiar un precio | Administrar listas de precios y precios <!-- permiso: cat.precio.administrar --> | Ver los mensajes de abajo |
| **Cambio masivo** | Ajusta muchos precios de una lista | Para subir o bajar varios | Administrar listas de precios y precios <!-- permiso: cat.precio.administrar --> | Ver los mensajes de abajo |
| **Cancelar** (en un precio programado) | Pide un motivo opcional y con **Cancelar precio** lo anula | Precio programado mal capturado | Administrar listas de precios y precios <!-- permiso: cat.precio.administrar --> | «Solo se puede cancelar un precio programado que aún no entra en vigor.» <!-- error: cat.precio.no_cancelable --> |
| **Simular** (cambio masivo) | Muestra cuántos precios cambiarían y cuáles se omiten, sin cambiar nada | Siempre antes de aplicar | Administrar listas de precios y precios <!-- permiso: cat.precio.administrar --> | «El alcance elegido no alcanza ningún concepto.» <!-- error: cat.precio.cambio_masivo_vacio --> |
| **Aplicar** (cambio masivo) | Cambia todos los precios simulados, o ninguno | Después de revisar la simulación | Administrar listas de precios y precios <!-- permiso: cat.precio.administrar --> | «Los datos cambiaron desde la simulación. Simule de nuevo antes de aplicar.» <!-- error: cat.precio.simulacion_obsoleta --> |
| **Autorizar**, **Esperar a otra persona**, **Cancelar** (autorización) | Aprueba aquí, deja la solicitud pendiente o desiste | Precio bajo el costo | Autorizar un precio por debajo del costo <!-- permiso: cat.precio.autorizar --> | «La solicitud quedó pendiente. Cuando otra persona la autorice, vuelve a guardar con los mismos datos y la operación termina.» |

### Campos y filtros

- **Filtros:** **Lista de precios** (con **Todas las listas**) y el buscador **Buscar concepto** con **Concepto** (con **Todos los conceptos**). Si no hay resultados en la búsqueda aparece «Sin resultados para» el texto buscado y «Pruebe con otro código o nombre.»
- **Nuevo precio:** **Lista de precios** (solo activas), **Concepto**, **Importe**, **Vigente desde** (formato AAAA-MM-DD o AAAA-MM-DD HH:mm, también con calendario) y **Motivo**. Botones **Guardar precio** y **Cancelar**.
- **Cambio masivo:** **Lista de precios**, **Categoría**, **Marca**, **Tipo** (al menos uno), **Tipo de ajuste** (**Porcentaje** o **Importe**), el valor, **Redondeo** (**Centavos**, **A .00**, **A .50**), **Vigente desde** y **Motivo** (obligatorio). Botones **Simular**, **Aplicar**, **Cancelar** y **Cerrar**.

Al guardar puede aparecer «Precio guardado» con un aviso: «El importe es menor que el costo de referencia.» o «El margen sobre el precio queda por debajo del margen mínimo.» En el cambio masivo los avisos son «El importe queda por debajo del costo de referencia.» y «El margen queda por debajo del margen mínimo.» Los avisos de costo y margen solo los ve quien puede ver costos.

Un concepto puede aparecer como omitido porque «no tiene precio abierto en esa lista», o con la nota `sin_cambio` cuando su precio no cambia con el ajuste.

| Mensaje | Qué hacer |
|---|---|
| «Elija la lista.», «Elija el concepto.», «Elija al menos un criterio: categoría, marca o tipo.» | Complete la selección |
| «Escriba un importe con hasta dos decimales.», «Escriba el valor del ajuste.», «Escriba el motivo.» | Complete el campo |
| «Use AAAA-MM-DD o AAAA-MM-DD HH:mm.» | Corrija la fecha |
| «El precio no puede ser negativo.» <!-- error: cat.precio.negativo --> | Corrija el importe |
| «La lista de precios está inactiva: no admite precios nuevos.» <!-- error: cat.lista.inactiva --> | Elija otra lista |
| «Ese concepto no existe, está inactivo o no admite precio.» <!-- error: cat.precio.concepto_no_valido --> | Revise el concepto |
| «La vigencia no puede ser anterior a este momento.» <!-- error: cat.precio.vigencia_en_el_pasado --> | Deje vacío o ponga fecha futura |
| «Ya hay un precio programado que se traslapa con esa fecha. Cancélelo antes o elija otra fecha.» <!-- error: cat.precio.vigencia_traslape --> | Cancele el programado |
| «El importe es igual al precio vigente: no hay nada que cambiar.» <!-- error: cat.precio.sin_cambio --> | No es necesario guardar |
| «Falta la simulación previa. Simule de nuevo antes de aplicar.» <!-- error: cat.precio.simulacion_requerida --> | Seleccione **Simular** |
| «Esta acción necesita la autorización de otra persona. La solicitud queda pendiente: cuando la autorice, vuelva a guardar con los mismos datos y la operación termina.» | Espere la autorización y guarde de nuevo |

En el cambio masivo, **Reintentar** envía exactamente lo mismo cuando no hubo respuesta. Si intenta cerrar, aparece «Cambio sin respuesta»; **Cerrar sin confirmar** sale sin saber si se aplicó: revise los precios antes de repetirlo.

### Atajos de teclado

No tiene atajos propios.

## Política por sucursal

### Ruta y cómo se llega

**Catálogo**, **Más opciones**, **Política por sucursal**: `/catalogo/politicas-sucursal`.

### Qué muestra

![Política por sucursal](imagenes/08-politica-sucursal.png)

**Lista**, **Categoría** (o **Toda la lista**), **Mínimo**, **Máximo**, **Desde**, **Estado** y **Acciones**. Vacía dice «No hay políticas» y que sin política ninguna sucursal puede poner su propio precio en esa lista.

### Botones y opciones

| Botón u opción | Qué hace | Cuándo se usa | Permiso | Si falla |
|---|---|---|---|---|
| **Nueva política** | Define el rango de una lista, con o sin categoría | Para permitir precios de sucursal | Administrar listas de precios y precios <!-- permiso: cat.precio.administrar --> | «La política de precio de sucursal solo la administra quien tiene el permiso con alcance de toda la empresa.» |
| **Editar** | Cambia el rango, la fecha o si está activa | Para ajustar la regla | Administrar listas de precios y precios <!-- permiso: cat.precio.administrar --> | El aviso dentro del panel |
| **Reintentar** (en el formulario) | Repite el mismo envío sin duplicarlo | Cuando no se supo si se guardó | Administrar listas de precios y precios <!-- permiso: cat.precio.administrar --> | Si cierra, aparece «Cerrar sin confirmar»: revise la lista antes de repetir |

### Campos y filtros

Filtro **Lista de precios** (con **Todas las listas**). En el formulario: **Lista de precios** y **Categoría (vacío: toda la lista)** (solo al crear), **Variación mínima (%)**, **Variación máxima (%)**, **Vigente desde** (vacío: desde ahora) y **Política activa**. Botones **Crear política** o **Guardar cambios**, y **Cancelar**.

| Mensaje | Qué hacer |
|---|---|
| «Elija la lista.» | Elija la lista |
| «Escriba un porcentaje con punto decimal y hasta cuatro decimales (puede ser negativo).» | Use punto, no coma |
| «La variación mínima no baja de -100 %.», «La variación mínima no puede pasar de la máxima.» | Corrija el rango |
| «Use AAAA-MM-DD o AAAA-MM-DD HH:mm.» | Corrija la fecha |
| «No hay cambios que guardar.» | Cambie algo o cancele |
| «Esa lista (y categoría) ya tiene política: cámbiela desde la lista.» | Use **Editar** |
| «Otra persona cambió esta política mientras usted la editaba: ahora va de …», con los valores vigentes | Revise sus valores y guarde de nuevo |
| «Otra persona cambió esta política y no se pudo volver a leer. Cierre y abra la lista.» | Cierre y vuelva a abrir |

### Atajos de teclado

No tiene atajos propios.

## Precios de sucursal

### Ruta y cómo se llega

**Catálogo**, **Más opciones**, **Precios de sucursal**: `/catalogo/precios-sucursal`.

### Qué muestra

![Precios de sucursal](imagenes/09-precios-sucursal.png)

Los precios de su sucursal. La vista **Historial** pide «Elija una lista o un concepto» y muestra **Código**, **Producto**, **Importe**, **Impuesto**, **Desde**, **Hasta**, **Estado**, **Motivo**, **Capturó** y **Acciones**. La vista **Fuera de política** muestra además **Lista**, **Precio de la empresa**, **Rango** y el motivo: «Sin política de la empresa para esta lista», «Sin precio de la empresa vigente» o «Fuera del rango de la política». Esos precios no se aplican: en la venta se usa el precio de la empresa.

### Botones y opciones

| Botón u opción | Qué hace | Cuándo se usa | Permiso | Si falla |
|---|---|---|---|---|
| **Historial** / **Fuera de política** (vista) | Cambia lo que se ve | Para revisar los precios que no se aplican | Poner o cancelar el precio de su sucursal dentro de la política de la empresa <!-- permiso: cat.precio_sucursal.administrar --> | **Reintentar** |
| **Nuevo precio de sucursal** | Captura el precio propio | Para cobrar distinto en su sucursal | Poner o cancelar el precio de su sucursal dentro de la política de la empresa <!-- permiso: cat.precio_sucursal.administrar --> | Ver los mensajes de abajo |
| **Cancelar** (precio programado) | Pide motivo opcional y con **Cancelar precio** lo anula | Antes de que entre en vigor | Poner o cancelar el precio de su sucursal dentro de la política de la empresa <!-- permiso: cat.precio_sucursal.administrar --> | El aviso de la pantalla |
| **Precio nuevo** (fuera de política) | Abre el alta con concepto y lista puestos | Para corregir un importe fuera del rango | Poner o cancelar el precio de su sucursal dentro de la política de la empresa <!-- permiso: cat.precio_sucursal.administrar --> | «El importe sale del rango que fija la política de la empresa para esta lista.» <!-- error: cat.precio_sucursal.fuera_de_politica --> |
| **Ver precios de la empresa** | Abre la pantalla de Precios | Sin permiso para poner precio propio | Consultar listas de precios y precios <!-- permiso: cat.precio.consultar --> | — |
| **Quitar filtros** | Borra lista y concepto | Sin resultados y sin permiso para capturar | Consultar listas de precios y precios <!-- permiso: cat.precio.consultar --> | — |
| **Volver a consultar** | Pide otra vez los precios fuera de política | Cuando la lista está vacía | Poner o cancelar el precio de su sucursal dentro de la política de la empresa <!-- permiso: cat.precio_sucursal.administrar --> | **Reintentar** |

Si falta la política o el precio de la empresa, los fija la empresa: un precio nuevo de sucursal no lo resuelve.

### Campos y filtros

Filtros: **Lista de precios** y **Concepto**. En el alta: **Lista de precios**, **Concepto**, **Importe**, **Vigente desde** (vacío: desde ahora) y **Motivo** (obligatorio). Botones **Guardar precio**, **Cancelar** y, al terminar, **Listo**. Al guardar se muestra el precio de la empresa y el rango de la política.

| Mensaje | Qué hacer |
|---|---|
| «Elija la lista.», «Elija el concepto.», «Escriba el motivo.» | Complete el campo |
| «Escriba un importe con punto decimal y hasta dos decimales.» | Use punto, no coma |
| «No hay política de precio de sucursal para esa lista (o no hay precio de la empresa en esa fecha): sin ella no se admite precio de sucursal.» <!-- error: cat.precio_sucursal.sin_politica --> | Pida que la empresa la defina |
| «El importe sale del rango que fija la política de la empresa para esta lista.» <!-- error: cat.precio_sucursal.fuera_de_politica --> | Use un importe del **Rango permitido** que se muestra |
| «Otra persona registró un precio de este concepto al mismo tiempo. Revise el historial antes de repetirlo.» | Revise el historial |

Si el precio queda bajo el costo se pide autorización, como en **Precios**. Si no hubo respuesta, **Reintentar** repite el mismo envío sin guardarlo dos veces; al cerrar aparece «Cerrar sin confirmar».

### Atajos de teclado

No tiene atajos propios.

## Importación

### Ruta y cómo se llega

**Catálogo**, pestaña **Importación**: `/catalogo/importacion`.

### Qué muestra

![Importación del catálogo](imagenes/10-importacion.png)

La plantilla y sus columnas, el selector del archivo, el resultado y las **Importaciones anteriores** (las 20 más recientes, con archivo, **Aplicada** o **Simulada**, fecha, persona y filas).

### Botones y opciones

| Botón u opción | Qué hace | Cuándo se usa | Permiso | Si falla |
|---|---|---|---|---|
| **Descargar plantilla** | Guarda `plantilla-catalogo.csv` con los encabezados | Antes de llenar los datos | Administrar conceptos, clasificaciones e importaciones del catálogo <!-- permiso: cat.producto.administrar --> | El aviso de la pantalla |
| **Simular** | Revisa todo el archivo sin cambiar nada | Siempre antes de aplicar | Administrar conceptos, clasificaciones e importaciones del catálogo <!-- permiso: cat.producto.administrar --> | «El archivo no es válido. Use la plantilla.» <!-- error: cat.importacion.archivo_no_valido --> |
| **Aplicar** | Carga las filas; se enciende solo si ese mismo archivo se simuló sin errores | Después de simular | Administrar conceptos, clasificaciones e importaciones del catálogo <!-- permiso: cat.producto.administrar --> | «El archivo o los datos cambiaron desde la simulación, o cambió el impuesto por omisión. Simule de nuevo antes de aplicar.» <!-- error: cat.importacion.simulacion_obsoleta --> |
| **Consultar avance** | Pregunta cómo va una importación grande | En segundo plano | Administrar conceptos, clasificaciones e importaciones del catálogo <!-- permiso: cat.producto.administrar --> | «No se pudo consultar el avance:» y el motivo |

Si el archivo trae precios se necesita además Administrar listas de precios y precios <!-- permiso: cat.precio.administrar -->; si trae costos, Consultar y escribir el costo de referencia y consultar el margen mínimo <!-- permiso: cat.costo.consultar -->.

### Campos y filtros

**Archivo de la plantilla (.csv):** solo acepta CSV. Columnas:

| Columna | Qué lleva |
|---|---|
| `codigo` | Código interno. Obligatorio y sin repetir en el archivo |
| `nombre` | Obligatorio en un concepto nuevo |
| `tipo` | «producto» o «servicio». Obligatorio en un concepto nuevo; no cambia después |
| `unidad` | Clave de la unidad de medida. Obligatoria en un concepto nuevo |
| `categoria`, `marca`, `descripcion` | Opcionales; categoría y marca por su clave |
| `costo_referencia` | Costo, con cuatro decimales como máximo |
| `codigo_barras` | Opcional |
| `lista`, `precio` | Van juntos: clave de la lista y precio con punto decimal, sin separador de miles y hasta dos decimales |
| `impuesto` | Claves de impuestos separadas por `\|`, sin tasas. Reemplazan los del concepto; `-` lo deja sin impuestos; vacía, el nuevo recibe el impuesto por omisión de la empresa y el existente no cambia |

El impuesto por omisión se configura en **Administración**, **Parámetros**. Si no hay impuesto por omisión y el archivo trae la columna, un concepto nuevo con la celda vacía marca error.

El resultado dice cuántas filas hay, cuántas son correctas y con error, y cuántos conceptos y precios se crearon o actualizaron. Debajo, los impuestos asignados y cuántos conceptos nuevos quedan sin impuestos. La tabla de errores muestra **Fila**, **Columna** y **Error** (se muestran los primeros).

| Mensaje | Qué hacer |
|---|---|
| «Solo se acepta un archivo .csv. En Excel: Archivo, Guardar como, «CSV UTF-8 (delimitado por comas)».» | Guarde como CSV |
| «Para aplicar, primero simule este archivo sin errores.» | Seleccione **Simular** |
| «El archivo tiene errores: no se aplicó nada.» <!-- error: cat.importacion.con_errores --> | Corrija las filas |
| «El archivo es demasiado grande.» <!-- error: cat.importacion.archivo_demasiado_grande --> | Divida el archivo |
| «La misma clave aparece dos veces en el archivo.» <!-- error: cat.importacion.fila_repetida --> | Deje una sola fila por código |
| «Falta la simulación previa. Simule de nuevo antes de aplicar.» <!-- error: cat.importacion.simulacion_requerida --> | Simule otra vez |
| «Falta la columna «codigo».» o «Columna desconocida» | Use la plantilla sin cambiar los encabezados |
| «El nombre es obligatorio en un concepto nuevo.», «La unidad es obligatoria en un concepto nuevo.», «El tipo debe ser «producto» o «servicio».», «El tipo de un concepto no cambia.» | Corrija la fila |
| «La unidad», «La categoría», «La marca» o «La lista», con su clave, «no existe o está inactiva.» | Créela o corrija la clave |
| «El precio y la lista van juntos.» | Llene las dos columnas o ninguna |
| «El precio no es un importe válido (punto decimal, sin separador de miles y no más de dos cifras después del punto, aunque sean ceros).» | Corrija el precio |
| «El precio queda por debajo del costo: se captura aparte, con autorización.» | Capture ese precio en **Precios** |
| «El concepto ya tiene en esa lista un precio programado con el que este se traslaparía.» | Cancele el programado |
| «El código de barras ya es de otro concepto.» | Revise el código |

Mientras se aplica aparece «Aplicando la importación»: no cierre la pantalla. En segundo plano aparece «Procesando en segundo plano» con el avance.

### Atajos de teclado

No tiene atajos propios.
