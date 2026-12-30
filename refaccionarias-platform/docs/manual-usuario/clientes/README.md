# Clientes, proveedores y unidades

## Para qué sirve

Aquí se guardan las fichas de sus clientes, proveedores y prospectos, con sus contactos y direcciones, y las unidades de sus clientes. Antes de crear una ficha, el sistema busca si ya existe una parecida, para no tener dos veces a la misma persona.

El detalle de cada botón está en la [referencia por pantalla](referencia.md).

## Quién lo hace y qué permiso necesita

Lo hacen el mostrador, el personal administrativo, compras y el encargado de la sucursal. Cada permiso aparece con este nombre en Administración, en la parte de Roles:

| Para | Permiso |
|---|---|
| Ver la lista, las fichas y las clasificaciones | Consultar terceros, contactos, direcciones y unidades <!-- permiso: ter.tercero.consultar --> |
| Crear fichas, buscar duplicados y agregar el rol de cliente | Dar de alta terceros y buscar duplicados <!-- permiso: ter.tercero.crear --> |
| Cambiar datos, roles distintos de cliente y documentos | Editar terceros, roles, contactos y direcciones <!-- permiso: ter.tercero.editar --> |
| Cambiar solo contactos y direcciones | Editar solo los contactos y direcciones de un tercero <!-- permiso: ter.tercero.editar_contacto --> |
| Inactivar y reactivar | Inactivar y reactivar terceros |
| Bloquear y desbloquear | Bloquear y desbloquear terceros |
| Registrar y cambiar unidades y tipos de unidad | Administrar las unidades de los clientes <!-- permiso: ter.unidad.administrar --> |
| Cargar fichas desde un archivo | Importar clientes y proveedores <!-- permiso: ter.tercero.importar --> |
| Consultar consumos por unidad | Consultar los reportes de ventas de la sucursal <!-- permiso: rep.ventas.consultar --> |

## Antes de empezar

- Tenga a la mano el nombre y el teléfono de la persona o empresa. Con eso basta para darla de alta.
- Para registrar una unidad debe existir al menos un **tipo de unidad** y el propietario debe ser un cliente activo.
- Si quiere agrupar a sus clientes, cree primero las clasificaciones en `/clientes/clasificaciones`.

## Pasos

Entre a **Clientes** en el menú. Se abre `/clientes/terceros`.

![Lista de terceros con los indicadores, la búsqueda y los filtros por rol](imagenes/01-terceros.png)

### Dar de alta un cliente sin datos fiscales

1. En la lista, escriba en el buscador el nombre o el teléfono para confirmar que no exista.
2. Seleccione **Nuevo tercero** (o las teclas **Alt** y **N**).
3. Deje **Alta rápida** y escriba el **Nombre** y el **Teléfono**.

   ![Cuadro de alta de un tercero](imagenes/02-tercero-nuevo.png)

4. Seleccione **Crear tercero**. El sistema avisa «Tercero creado» y abre la ficha.

La ficha del alta rápida nace con el rol de cliente y con la marca **Incompleto**. La marca se quita cuando se guarda un cambio en **Tipo de persona** desde **Editar datos**.

![Ficha de un tercero con sus pestañas](imagenes/03-ficha-del-tercero.png)

### Dar de alta un cliente o proveedor con datos fiscales

1. Seleccione **Nuevo tercero** y después **Alta completa**.
2. Escriba el **Nombre** y, si los tiene, el **Teléfono**, el **Nombre comercial** y el **Identificador fiscal**.
3. Elija el **Tipo de persona** (**Persona física** o **Persona moral**) y, si aplica, la **Clasificación**.
4. Marque los **Roles**: **Cliente**, **Proveedor** o **Prospecto**. Si no marca ninguno, la ficha queda como cliente.
5. Seleccione **Crear tercero**.

Los datos para facturar a un cliente se capturan después, desde su ficha, con el botón **Datos fiscales**. El botón aparece solo si la sucursal tiene activada la facturación, su PC admite ese módulo y usted tiene el permiso Facturar una venta y capturar los datos fiscales del receptor. <!-- permiso: fis.factura.emitir -->

1. En la ficha del cliente, seleccione **Datos fiscales**.
2. Copie de la constancia de situación fiscal el **RFC**, el **Nombre o razón social**, el **Régimen fiscal** y el **Código postal fiscal**. El **Uso del CFDI habitual** y el **Correo** son opcionales.
3. Seleccione **Guardar datos fiscales**.

Sin datos fiscales válidos la venta no se detiene: entra en la factura global.

### Cuando aparece el aviso de posible duplicado

Antes de guardar, el sistema busca fichas con el mismo identificador fiscal, el mismo teléfono o un nombre parecido. Si las encuentra, muestra «Ya hay fichas parecidas».

![Aviso de fichas parecidas dentro del alta](imagenes/04-posible-duplicado.png)

1. Lea cada coincidencia: nombre, identificador fiscal y motivo (**mismo identificador fiscal**, **mismo teléfono** o **nombre parecido**).
2. Si es la misma persona, seleccione **Usar esta ficha**. Se abre la ficha que ya existe y no se crea otra. En el alta completa, además se le agregan los roles que marcó y que su permiso permita.
3. Si de verdad es otra, seleccione **Es otro: crear de todos modos**. Este botón no aparece cuando el identificador fiscal es el mismo: en ese caso use la ficha que existe.

Si marcó roles que su permiso no deja agregar, verá antes de elegir la frase «Al usar una ficha existente no se agregará el rol…» o su forma en plural.

En una ficha ya creada, la pestaña **Duplicados** muestra otras fichas parecidas y cada nombre abre la suya.

### Registrar una unidad

1. Entre a **Clientes** y seleccione **Unidades** (`/clientes/unidades`).

   ![Lista de unidades con su propietario y sus acciones](imagenes/05-unidades.png)

2. Seleccione **Nueva unidad** (o **Alt** y **N**).
3. Elija el **Tipo de unidad**. Si todavía no hay ninguno, seleccione **Crear tipos de unidad**.
4. Escriba el **Identificador** (lo que distingue a la unidad) y la **Descripción**.
5. Si quiere, elija la **Medida de uso** (**Kilómetros** u **Horas**) y escriba la **Lectura de uso**.
6. En **Buscar al propietario**, escriba el nombre, identificador fiscal o teléfono del cliente y elíjalo en **Propietario**.
7. Seleccione **Crear unidad**. El sistema avisa «Unidad creada».

### Cambiar el propietario de una unidad

El propietario no se cambia desde **Editar**. Solo se puede cambiar en unidades activas.

1. En la lista de unidades, en la fila de la unidad, seleccione **Más acciones** y **Cambiar propietario**.
2. Revise el **Propietario actual**, busque en **Buscar al cliente nuevo** y elíjalo en **Cliente nuevo**.
3. Si quiere, escriba el **Motivo (opcional)**.

   ![Cuadro para cambiar el propietario de una unidad](imagenes/06-cambio-de-propietario.png)

4. Seleccione **Cambiar propietario** y, en la pregunta, **Confirmar cambio**.

Se cierra el periodo del propietario anterior y empieza el del nuevo. Los documentos ya hechos no cambian. Con **Propietarios** se ve quién la ha tenido y desde cuándo.

### Preparar clasificaciones y tipos de unidad

1. En **Clientes**, seleccione **Más opciones** y **Clasificaciones** (`/clientes/clasificaciones`).
2. Elija **Clasificaciones de clientes** o **Tipos de unidad**.

   ![Pantalla de clasificaciones y tipos de unidad](imagenes/07-clasificaciones.png)

3. Seleccione **Nueva clasificación** o **Nuevo tipo de unidad**.
4. Escriba la **Clave** y el **Nombre**. En un tipo de unidad, elija además la **Medida de uso**.
5. Seleccione **Crear clasificación** o **Crear tipo de unidad**.

Nada se borra: para dejar de usar una, ábrala con **Editar**, quite la marca **Activo** y seleccione **Guardar cambios**.

### Importar clientes y proveedores

1. En **Clientes**, seleccione **Importar clientes y proveedores** desde la lista, o **Más opciones** e **Importación** (`/clientes/importacion`).
2. Seleccione **Descargar plantilla**. Se guarda el archivo `plantilla-terceros.csv`.
3. Llene una fila por cada cliente o proveedor. Abra **Columnas de la plantilla** para ver qué lleva cada una. Guarde en Excel como «CSV UTF-8 (delimitado por comas)». Se admiten hasta 50,000 filas y 5 MB.
4. En **Archivo de la plantilla (.csv)**, elija su archivo.

   ![Pantalla de importación con un archivo elegido](imagenes/08-importacion.png)

5. Seleccione **Simular**. No se cambia nada todavía. Revise el resumen, los **Errores por fila** y las **Advertencias por fila**.
6. Si hay errores, corrija el archivo, elíjalo otra vez y vuelva a simular.
7. Cuando no haya errores, seleccione **Aplicar**. Es todo o nada: con un solo error no se guarda ninguna fila.

Reglas del archivo:

- La **clave_externa** es la clave con la que usted identifica a esa persona o empresa; es obligatoria y no se repite. Si la clave ya existe, se actualiza esa ficha. Si no existe y el identificador fiscal es de una ficha sin clave, se actualiza esa ficha. En otro caso se crea una nueva.
- En una ficha nueva son obligatorios **nombre** y **roles** (`cliente`, `proveedor` o los dos separados por una barra vertical). No se importan prospectos.
- Una celda vacía no borra datos. La importación no inactiva, no bloquea y no quita roles.
- Para escribir las columnas de condiciones (de **lista_precio** a **moneda**) se necesita el permiso Ver y editar las condiciones comerciales de un tercero. <!-- permiso: ter.tercero.condiciones -->
- Para simular y aplicar se necesitan, además de importar, los permisos de crear y de editar terceros.

Para juntar los datos antes de importar puede usar la [hoja de trabajo de clientes y proveedores](../../../../docs/guias/plantillas-importacion/07-terceros-clientes-proveedores.xlsx). El archivo que se carga debe ser CSV.

Con más de 5,000 filas la carga se hace en segundo plano y muestra el avance. En **Cargas anteriores** puede volver a ver cada una con **Ver**.

### Consultar los consumos de una unidad

1. En **Clientes**, seleccione **Consumos por unidad** (`/clientes/consumos`).
2. Elija el **Cliente**.
3. Si quiere ver una sola, elija la **Unidad (opcional)**.
4. Escriba las fechas **Desde** y **Hasta** como AAAA-MM-DD, o elíjalas en el calendario. La lista se muestra al completar los tres datos.

   ![Consumos por unidad con sus totales](imagenes/09-consumos-por-unidad.png)

Arriba aparecen los totales **Documentos** e **Importe** de todo lo filtrado. Solo salen los documentos confirmados que guardaron una unidad.

Si una unidad cambió de dueño, ya no aparece en la lista de unidades del cliente anterior, pero sus documentos de ese cliente sí salen cuando no se filtra por unidad.

## Si algo sale mal

| Mensaje exacto | Qué significa | Qué hacer |
|---|---|---|
| «Escribe el nombre.» | Falta el nombre | Captúrelo |
| «Revisa los datos: alguno no es válido.» <!-- error: core.datos_invalidos --> | Algún dato no cumple; en el alta rápida, falta el teléfono | Revise los campos; en el alta rápida escriba nombre y teléfono |
| «Ya hay una ficha parecida. Revise las coincidencias.» <!-- error: ter.tercero.posible_duplicado --> | Puede ser la misma persona | Use la ficha existente o confirme que es otra |
| «Ya existe un tercero con ese identificador fiscal. Use la ficha existente.» <!-- error: ter.tercero.identificador_fiscal_repetido --> | El identificador fiscal ya está en otra ficha | Abra la ficha que existe |
| «La clasificación elegida no existe o está inactiva.» <!-- error: ter.tercero.clasificacion_no_valida --> | La clasificación se desactivó | Elija otra |
| «Ya existe una unidad con ese tipo e identificador.» <!-- error: ter.unidad.identificador_repetido --> | La unidad ya está registrada; se indica a nombre de quién | Si es de otro cliente, use **Cambiar propietario** |
| «El propietario no existe, está inactivo o no tiene el rol de cliente.» <!-- error: ter.unidad.propietario_no_valido --> | No se puede asignar la unidad a esa ficha | Reactive la ficha o agréguele el rol de cliente |
| «Antes de aplicar hay que simular este archivo. Simula de nuevo.» <!-- error: ter.importacion.simulacion_requerida --> | No hay una simulación vigente | Seleccione **Simular** |
| «El archivo tiene errores: no se aplicó nada.» <!-- error: ter.importacion.con_errores --> | Alguna fila está mal | Corrija las filas señaladas y simule otra vez |
| «No tienes permiso para realizar esta acción.» | Su rol no lo permite | Pida el permiso al administrador |
| «No hay conexión con el servidor de la sucursal. Revisa la red e inténtalo de nuevo.» | No hay comunicación con el servidor | Revise la red |

Cada pantalla tiene sus demás mensajes en la [referencia](referencia.md).

## Relacionado

- [Referencia por pantalla](referencia.md)
- Glosario de mostrador, al final del manual.
- Crédito y cuentas por cobrar: las condiciones comerciales y el crédito de un cliente.
- Seguimiento comercial: la pestaña **Seguimiento** de la ficha.
- Catálogo, búsqueda por vehículo: el vehículo de una unidad.
