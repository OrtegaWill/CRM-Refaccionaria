# Referencia por pantalla: clientes, proveedores y unidades

[Volver al capítulo](README.md)

Para entrar, seleccione **Clientes** en el menú. Las pestañas principales son **Terceros**, **Unidades** y **Consumos por unidad**; **Clasificaciones** e **Importación** están en **Más opciones**. Solo ve las que sus permisos permiten. Si no tiene ninguna, aparece «No tienes subsecciones de Clientes disponibles» y el botón **Volver al inicio**.

## Lo que funciona igual en todas las pantallas

| Botón u opción | Qué hace | Cuándo se usa | Permiso | Si falla |
|---|---|---|---|---|
| **Más opciones** | Muestra las demás pestañas; **Esc** la cierra | Para ir a Clasificaciones o Importación | El de cada pestaña | Sin permiso no aparece |
| **Ver 50 filas** | Cambia cuántas filas se ven; la lista vuelve a la primera página | Listas largas | El de la lista | La lista muestra su mensaje de error |
| **Primero**, **Anterior**, **Siguiente**, **Último** | Cambian de página; abajo se lee «Página 1 de 3» y el total | Listas de varias páginas | El de la lista | La lista muestra su mensaje de error |
| **Reintentar** | Vuelve a pedir la información | Cuando aparece un error | El de la pantalla | Repite el mismo mensaje |
| **Limpiar búsqueda** (la equis) | Borra lo escrito en el buscador | Para buscar otra cosa | El de la pantalla | No falla |
| **Cancelar** | Cierra el cuadro sin guardar | Cuando no quiere continuar | Ninguno | No falla |

Mensajes que pueden salir en cualquier pantalla:

- «No tienes permiso para realizar esta acción.»
- «No existe o no tienes acceso.»
- «No hay conexión con el servidor de la sucursal. Revisa la red e inténtalo de nuevo.»
- «No se pudo completar la operación por un problema del servidor. Inténtalo de nuevo; si sigue, avisa al administrador.»
- «Otra persona cambió este registro mientras lo editabas. Recarga para ver la versión vigente; tus cambios no se guardaron.»
- «Tu sesión terminó. Inicia sesión de nuevo.»

## Terceros

### Ruta y cómo se llega

**Clientes**, pestaña **Terceros**: `/clientes/terceros`.

![Lista de terceros](imagenes/01-terceros.png)

### Qué muestra

Arriba, los indicadores **Clientes activos**, **Proveedores activos**, **Datos incompletos** y **Unidades registradas** (este último solo con el permiso de unidades). Abajo, la lista con **Nombre**, **Identificador fiscal**, **Roles**, **Teléfono** (el del contacto principal), **Estado** y **Acciones**. El estado puede ser **Activo**, **Inactivo**, **Bloqueado** o **Incompleto**.

### Botones y opciones

| Botón u opción | Qué hace | Cuándo se usa | Permiso | Si falla |
|---|---|---|---|---|
| **Nuevo tercero** (**Alt N**) | Abre el alta | Para crear una ficha | Dar de alta terceros y buscar duplicados <!-- permiso: ter.tercero.crear --> | El botón no aparece sin permiso |
| **Importar clientes y proveedores** | Abre la importación | Carga por archivo | Importar clientes y proveedores <!-- permiso: ter.tercero.importar --> | El botón no aparece sin permiso |
| **Buscar tercero** (**Alt B**) | Busca por nombre, nombre comercial, identificador fiscal o teléfono mientras escribe o con **Enter** | Para hallar una ficha | Consultar terceros, contactos, direcciones y unidades <!-- permiso: ter.tercero.consultar --> | Sin permiso: «No tienes permiso para consultar terceros» |
| **Todos**, **Clientes**, **Proveedores**, **Prospectos** | Filtran por rol | Para ver un grupo | El de consultar | La lista muestra su mensaje de error |
| **Solo incompletos** | Deja las fichas a las que les falta algún dato | Para completarlas | El de consultar | La lista muestra su mensaje de error |
| **Abrir** | Abre la ficha; también con doble clic en la fila o con **Enter** | Para ver o cambiar | El de consultar | La ficha muestra su mensaje de error |
| **Quitar filtros** | Limpia búsqueda y filtros | Cuando no hay coincidencias («Ningún tercero coincide») | El de consultar | No falla |
| **Nuevo tercero** (en lista vacía, «Todavía no hay terceros») | Abre el alta | Primera ficha | Dar de alta terceros y buscar duplicados | Sin permiso no hace nada |

### Cuadro Nuevo tercero

![Cuadro de alta](imagenes/02-tercero-nuevo.png)

| Botón u opción | Qué hace | Cuándo se usa | Permiso | Si falla |
|---|---|---|---|---|
| **Alta rápida** | Pide **Nombre** y **Teléfono** | En el mostrador | Dar de alta terceros y buscar duplicados | «Revisa los datos: alguno no es válido.» <!-- error: core.datos_invalidos --> |
| **Alta completa** | Pide además **Tipo de persona**, **Nombre comercial**, **Identificador fiscal**, **Clasificación** y **Roles** | Cuando tiene todos los datos | El mismo | «La clasificación elegida no existe o está inactiva.» <!-- error: ter.tercero.clasificacion_no_valida --> |
| **Crear tercero** | Busca duplicados y crea la ficha; avisa «Tercero creado» | Al terminar de capturar | El mismo | «Escribe el nombre.» |
| **Usar esta ficha** | Abre la ficha que ya existe; en el alta completa le agrega los roles marcados que usted pueda agregar | La coincidencia es la misma persona | Dar de alta terceros y buscar duplicados; para otros roles, Editar terceros, roles, contactos y direcciones <!-- permiso: ter.tercero.editar --> | «El tercero ya tiene ese rol.» <!-- error: ter.tercero.rol_repetido --> |
| **Es otro: crear de todos modos** | Crea la ficha aunque haya parecidas | Son personas distintas | Dar de alta terceros y buscar duplicados | No aparece si coincide el identificador fiscal |

Campos: **Nombre** es obligatorio. En el alta rápida también el **Teléfono**. **Tipo de persona** viene en **Persona física** y **Roles** viene marcado **Cliente**. **Clasificación** permite escribir para buscar y se puede dejar en **Sin clasificación**.

![Aviso de fichas parecidas](imagenes/04-posible-duplicado.png)

Si falta un permiso al usar una ficha, el aviso dice, con un solo rol como proveedor, «Al usar una ficha existente no se agregará el rol proveedor: no tienes permiso.»

### Atajos de teclado

**Alt N** nuevo tercero; **Alt B** ir al buscador; en la tabla, flechas, **Inicio**, **Fin**, **RePág**, **AvPág** y **Enter** para abrir. **Esc** cierra los cuadros.

## Ficha del tercero

### Ruta y cómo se llega

Desde la lista, con **Abrir**: `/clientes/terceros/:id`.

![Ficha del tercero](imagenes/03-ficha-del-tercero.png)

### Qué muestra

El nombre con sus marcas: roles, **Inactivo**, **Bloqueado para ventas**, **Bloqueado para compras**, **Incompleto** o **Público en general**. Debajo, los botones y las pestañas. El público en general no se inactiva ni se bloquea, y no se le agregan ni quitan roles.

### Botones y opciones

| Botón u opción | Qué hace | Cuándo se usa | Permiso | Si falla |
|---|---|---|---|---|
| **Volver a terceros** | Regresa a la lista | Al terminar | Consultar terceros, contactos, direcciones y unidades | No falla |
| **Editar datos** | Abre los datos para cambiarlos | Corregir la ficha | Editar terceros, roles, contactos y direcciones <!-- permiso: ter.tercero.editar --> | «El identificador fiscal y el tipo de persona del público en general no se editan.» <!-- error: ter.tercero.publico_general_no_editable --> |
| **Agregar rol cliente** | Agrega el rol | La persona ahora es cliente | Dar de alta terceros y buscar duplicados <!-- permiso: ter.tercero.crear --> | «El tercero ya tiene ese rol.» <!-- error: ter.tercero.rol_repetido --> |
| **Agregar rol proveedor** o **Agregar rol prospecto** | Agrega el rol; avisa «Rol agregado» | La persona cumple otro papel | Editar terceros, roles, contactos y direcciones | «Ese rol no es válido para este tercero.» <!-- error: ter.tercero.rol_no_valido --> |
| **Quitar rol** (cliente, proveedor o prospecto) | Pregunta y quita; avisa «Rol quitado». Solo si tiene dos o más roles | El rol ya no aplica | Editar terceros, roles, contactos y direcciones | «El tercero no tiene ese rol, así que no se puede quitar.» <!-- error: ter.tercero.rol_no_asignado --> |
| **Datos fiscales** | Abre los datos para facturar | Cliente que pide factura, con la facturación activada | Facturar una venta y capturar los datos fiscales del receptor <!-- permiso: fis.factura.emitir --> | El botón no aparece sin permiso o sin facturación |
| **Inactivar** | Pide un **Motivo** obligatorio; la ficha deja de admitir operaciones nuevas y conserva su historial; avisa «Tercero inactivado» | Ya no se opera con esa persona | Inactivar y reactivar terceros | «El público en general no se puede inactivar.» <!-- error: ter.tercero.publico_general_protegido --> |
| **Reactivar** | Pregunta y vuelve a activar; avisa «Tercero reactivado» | La ficha estaba inactiva | Inactivar y reactivar terceros | «Esa acción no es válida en el estado actual del tercero: un tercero inactivo no se vuelve a inactivar y uno activo no se reactiva.» <!-- error: ter.tercero.transicion_invalida --> |
| **Bloquear** | Pide un **Motivo** y bloquea ventas y compras a la vez; avisa «Tercero bloqueado» | No se le debe vender ni comprar | Bloquear y desbloquear terceros | «El público en general no se puede bloquear.» <!-- error: ter.tercero.publico_general_no_bloqueable --> |
| **Cambiar bloqueo** | En una ficha bloqueada, abre **Desbloquear tercero**, pide motivo y levanta los dos bloqueos; avisa «Tercero desbloqueado» | Se autoriza volver a operar | Bloquear y desbloquear terceros | «Escribe el motivo.» |

### Editar datos

Campos: **Nombre** (obligatorio), **Tipo de persona**, **Nombre comercial**, **Identificador fiscal** y **Clasificación**. **Guardar cambios** avisa «Tercero guardado». Los roles, el estado y el bloqueo no se cambian aquí. Si el identificador fiscal es de otra ficha: «Ya existe un tercero con ese identificador fiscal. Use la ficha existente.» <!-- error: ter.tercero.identificador_fiscal_repetido -->

### Datos fiscales del cliente

Campos: **RFC**, **Nombre o razón social**, **Régimen fiscal**, **Código postal fiscal** (obligatorios), **Uso del CFDI habitual (opcional)** y **Correo (opcional)**. **Guardar datos fiscales** avisa «Datos fiscales guardados». Si falta un dato: «Escribe el RFC.», «Escribe el nombre o la razón social.», «Elige el régimen fiscal.» o «Escribe el código postal.». **Cargar lo vigente** aparece si otra persona guardó antes.

### Pestañas

| Botón u opción | Qué hace | Cuándo se usa | Permiso | Si falla |
|---|---|---|---|---|
| **Datos** | Muestra tipo de persona, clave externa (si la tiene), nombre comercial, identificador fiscal, clasificación y contacto principal | Consultar la ficha | Consultar terceros, contactos, direcciones y unidades | La ficha muestra su mensaje de error |
| **Contactos** | Personas y teléfonos | Ver o cambiar contactos | El de consultar | **Reintentar** |
| **Direcciones** | Direcciones fiscal, de entrega y de cobranza | Ver o cambiar domicilios | El de consultar | **Reintentar** |
| **Condiciones** | Condiciones comerciales; se explica en el capítulo de crédito | Precio y descuento | Ver y editar las condiciones comerciales de un tercero <!-- permiso: ter.tercero.condiciones --> | La pestaña no aparece sin permiso |
| **Documentos** | Archivos de la ficha | Guardar comprobantes o identificaciones | Editar terceros, roles, contactos y direcciones | La pestaña no aparece sin permiso |
| **Historial** | Operaciones registradas | Saber qué se ha hecho con la persona | Consultar, y el permiso de cada parte | **Reintentar** |
| **Duplicados** | Fichas parecidas | Revisar fichas repetidas | Dar de alta terceros y buscar duplicados | No aparece para el público en general |
| **Seguimiento** | Actividades comerciales; se explica en el capítulo de seguimiento | Dar seguimiento | Permisos de seguimiento | No aparece sin ellos |

#### Contactos

| Botón u opción | Qué hace | Cuándo se usa | Permiso | Si falla |
|---|---|---|---|---|
| **Ver inactivos** | Muestra también los quitados | Consultar contactos anteriores | Consultar terceros, contactos, direcciones y unidades | **Reintentar** |
| **Nuevo contacto** | Abre el formulario y **Crear contacto** avisa «Contacto creado» | Agregar una persona | Editar solo los contactos y direcciones de un tercero <!-- permiso: ter.tercero.editar_contacto --> o el de editar terceros | «El contacto necesita al menos un teléfono o un correo.» <!-- error: ter.contacto.sin_medio --> |
| **Hacer principal** | Lo pone como contacto principal; el anterior deja de serlo | Cambia la persona de contacto | El mismo | La pestaña muestra el mensaje |
| **Editar** | Cambia sus datos; **Guardar cambios** avisa «Contacto guardado» | Corregir teléfono o correo | El mismo | «Escribe un teléfono o un correo.» |
| **Quitar** | Pregunta y lo deja inactivo; avisa «Contacto quitado» | Ya no trabaja con el tercero | El mismo | La pestaña muestra el mensaje |

Campos: **Nombre** (obligatorio), **Puesto**, **Teléfono**, **Teléfono alterno**, **Correo**, **Preferencia de contacto**, las casillas **Contacto principal** y **Acepta recibir comunicaciones**. Hace falta al menos **Teléfono** o **Correo**. Sin contactos se lee «Este tercero todavía no tiene contactos.».

#### Direcciones

| Botón u opción | Qué hace | Cuándo se usa | Permiso | Si falla |
|---|---|---|---|---|
| **Ver inactivas** | Muestra también las quitadas | Consultar direcciones anteriores | Consultar terceros, contactos, direcciones y unidades | **Reintentar** |
| **Nueva dirección** | Abre el formulario; **Crear dirección** avisa «Dirección creada» | Agregar un domicilio | Editar solo los contactos y direcciones de un tercero <!-- permiso: ter.tercero.editar_contacto --> o el de editar terceros | «El tipo de dirección no es válido.» <!-- error: ter.direccion.tipo_no_valido --> |
| **Editar** | Cambia la dirección; **Guardar cambios** avisa «Dirección guardada» | Corregir un domicilio | El mismo | «Elige el tipo de dirección.» |
| **Quitar** | Pregunta y la deja inactiva; avisa «Dirección quitada» | Ya no se usa | El mismo | La pestaña muestra el mensaje |

Campos: **Tipo de dirección** (**Fiscal**, **Entrega** o **Cobranza**; obligatorio), **Calle**, **Número exterior**, **Número interior**, **Colonia**, **Municipio**, **Estado**, **Código postal**, **País** y **Referencias**. Puede haber varias del mismo tipo. Sin direcciones se lee «Este tercero todavía no tiene direcciones.».

#### Documentos

| Botón u opción | Qué hace | Cuándo se usa | Permiso | Si falla |
|---|---|---|---|---|
| **Documento** | Elige un archivo JPG, PNG o PDF de hasta 10 MB | Antes de subirlo | Editar terceros, roles, contactos y direcciones | «Solo se permiten imágenes JPG o PNG y documentos PDF.», «El archivo pesa más de 10 MB. Elige uno más pequeño.» o «El archivo está vacío.» |
| **Subir archivo** | Lo guarda; avisa «Archivo … cargado» | Después de elegirlo | El mismo | «El disco del servidor está casi lleno y no recibe archivos nuevos. Avisa al administrador.» |
| **Descargar** | Guarda el archivo en su PC | Consultarlo | El mismo | La pestaña muestra el mensaje |

Cada archivo muestra nombre, tamaño y fecha; las imágenes muestran una vista pequeña. Sin archivos se lee «Todavía no hay documentos de este tercero.».

#### Historial

Cada parte muestra **Fecha**, **Folio**, **Resumen**, **Importe** y **Estado**, con el total entre paréntesis. Sin registros se lee «Todavía no hay historial». Si una parte falla: «Esta sección no está disponible por ahora. Las demás sí se muestran.». Si el módulo está apagado: «Solo lectura: el módulo está deshabilitado. Se consulta lo ya registrado, sin operaciones nuevas.».

#### Duplicados

La tabla muestra **Nombre** (abre esa ficha), **Identificador fiscal**, **Roles**, **Estado** y **Coincide por**. Mientras busca se lee «Buscando posibles duplicados…». Sin resultados, **Sin coincidencias** y el botón **Buscar otra vez**.

## Unidades

### Ruta y cómo se llega

**Clientes**, pestaña **Unidades**: `/clientes/unidades`.

![Lista de unidades](imagenes/05-unidades.png)

### Qué muestra

**Identificador**, **Tipo**, **Descripción**, **Propietario**, **Uso** (en km o h) y **Acciones**. Sin permiso se lee «No tienes permiso para administrar unidades».

### Botones y opciones

Todos usan el permiso Administrar las unidades de los clientes. <!-- permiso: ter.unidad.administrar -->

| Botón u opción | Qué hace | Cuándo se usa | Permiso | Si falla |
|---|---|---|---|---|
| **Nueva unidad** (**Alt N**) | Abre el alta | Registrar una unidad | El de unidades | Desactivado sin permiso |
| **Buscar unidad** (**Alt B**) | Busca por identificador o descripción | Hallar una unidad | El de unidades | **Reintentar** |
| **Activas**, **De baja**, **Todas** | Filtran por estado; empieza en **Activas** | Ver dadas de baja | El de unidades | **Reintentar** |
| **Editar** | Cambia tipo, identificador, descripción, medida y lectura; también con doble clic o **Enter** | Corregir o anotar el uso | El de unidades | «El tipo de unidad no es válido.» <!-- error: ter.unidad.tipo_no_valido --> |
| **Propietarios** | Lista quién la ha tenido, desde cuándo y hasta cuándo | Saber de quién fue | El de unidades | El cuadro muestra el mensaje |
| **Más acciones** | Abre las acciones siguientes | Cambios de la unidad | El de unidades | No falla |
| **Vehículo** | Abre los datos del vehículo | Unidad que es un vehículo | El de unidades | El cuadro muestra el mensaje y **Reintentar** |
| **Cambiar propietario** | Pasa la unidad a otro cliente; solo en activas | Venta o cambio de dueño | El de unidades | «Ese cliente ya es el propietario.» <!-- error: ter.unidad.mismo_propietario --> |
| **Dar de baja** | Pregunta y la da de baja; avisa «Unidad dada de baja» | Ya no se usa | El de unidades | La lista muestra el mensaje |
| **Reactivar** | Pregunta y la activa; avisa «Unidad reactivada» | Vuelve a usarse | El de unidades | La lista muestra el mensaje |

Con la lista vacía se lee «No hay unidades» y el botón **Nueva unidad**.

### Cuadro Nueva unidad o editar

| Botón u opción | Qué hace | Cuándo se usa | Permiso | Si falla |
|---|---|---|---|---|
| **Crear tipos de unidad** | Lleva a Tipos de unidad | No hay ninguno activo | El de unidades | No falla |
| **Buscar al propietario** | Busca clientes por nombre, identificador fiscal o teléfono | Solo al crear | El de unidades y el de consultar terceros | «El propietario no existe, está inactivo o no tiene el rol de cliente.» <!-- error: ter.unidad.propietario_no_valido --> |
| **Crear unidad** o **Guardar cambios** | Guarda; avisa «Unidad creada» o «Unidad guardada» | Al terminar | El de unidades | «Ya existe una unidad con ese tipo e identificador.» <!-- error: ter.unidad.identificador_repetido --> |

Campos: **Tipo de unidad**, **Identificador** y **Descripción** son obligatorios; el **Propietario** también al crear. **Medida de uso** (**Kilómetros** u **Horas**) y **Lectura de uso** son opcionales; la lectura es un número con punto decimal. Mensajes: «Elige el tipo de unidad.», «Escribe el identificador.», «Escribe la descripción.», «La lectura debe ser un número.», «Elige al propietario.». Si el identificador ya existe, además se lee «La unidad ya existe a nombre de …» con la indicación de usar **Cambiar propietario**. Sin tipos: «Todavía no hay tipos de unidad activos y sin uno no se puede registrar una unidad.».

### Cuadro Vehículo

Muestra **Vehículo actual** o «Sin vehículo registrado».

| Botón u opción | Qué hace | Cuándo se usa | Permiso | Si falla |
|---|---|---|---|---|
| **Elegir vehículo** o **Cambiar vehículo** | Pide **Marca**, **Modelo**, **Año** y **Motor** en ese orden | Anotar qué vehículo es | El de unidades | «El vehículo elegido ya no existe. Elige otro.» <!-- error: aut.unidad.configuracion_no_valida --> |
| **Quitar vehículo** | Deja la unidad sin vehículo al guardar | Se anotó mal | El de unidades | El cuadro muestra el mensaje |
| **Guardar vehículo** | Guarda vehículo, **Placa (opcional)** y **Número de serie (opcional)**; avisa «Vehículo guardado» | Al terminar | El de unidades | «Ese número de serie ya pertenece a otra unidad.» <!-- error: aut.unidad.numero_serie_repetido --> |

Si la unidad está de baja: «La unidad está de baja: reactívela antes de cambiar su vehículo.» <!-- error: aut.unidad.unidad_en_baja -->. La placa y el número de serie no son obligatorios. Si el número de serie no tiene 17 caracteres o trae I, O o Q, se avisa y se puede guardar igual. Si para un año no hay motores, se lee «No hay configuraciones registradas para ese año. No se inventa un motor: prueba con otro año.».

### Cuadro Cambiar propietario

![Cuadro para cambiar el propietario](imagenes/06-cambio-de-propietario.png)

| Botón u opción | Qué hace | Cuándo se usa | Permiso | Si falla |
|---|---|---|---|---|
| **Buscar al cliente nuevo** y **Cliente nuevo** | Busca y elige al nuevo dueño | Siempre | El de unidades y el de consultar terceros | «Elige al cliente nuevo.» |
| **Cambiar propietario** y **Confirmar cambio** | Pregunta con los dos nombres y cambia; avisa «Propietario cambiado» | Al terminar | El de unidades | «La unidad está dada de baja.» <!-- error: ter.unidad.en_baja --> |
| **Reintentar** | Envía lo mismo sin aplicarlo dos veces | «No sabemos si el cambio se guardó. Reintenta: se envía lo mismo y no se aplica dos veces.» | El de unidades | La pantalla muestra el mensaje |
| **Volver a leer** | Lee la unidad otra vez | Otra persona la cambió y no se pudo releer | El de unidades | La pantalla muestra el mensaje |

Sin permiso de consultar terceros se lee «Para buscar al cliente nuevo te falta el permiso ter.tercero.consultar.» (ese permiso es Consultar terceros, contactos, direcciones y unidades). Si cierra sin saber el resultado, el sistema pregunta **Cerrar sin confirmar**; revise la lista antes de repetir.

### Atajos de teclado

**Alt N** nueva unidad; **Alt B** buscador; flechas y **Enter** en la tabla; **Esc** cierra los cuadros.

## Clasificaciones y tipos de unidad

### Ruta y cómo se llega

**Clientes**, **Más opciones**, **Clasificaciones**: `/clientes/clasificaciones`.

![Clasificaciones y tipos de unidad](imagenes/07-clasificaciones.png)

### Qué muestra

**Clave**, **Nombre**, **Estado** y **Acciones**; en tipos de unidad, además **Se mide en**. Sin permiso se lee «No tienes permiso para consultar clientes».

### Botones y opciones

| Botón u opción | Qué hace | Cuándo se usa | Permiso | Si falla |
|---|---|---|---|---|
| **Clasificaciones de clientes** o **Tipos de unidad** | Cambia la lista | Elegir qué administrar | Consultar terceros, contactos, direcciones y unidades <!-- permiso: ter.tercero.consultar --> | **Reintentar** |
| **Nueva clasificación** | Abre el alta | Agrupar clientes | Editar terceros, roles, contactos y direcciones <!-- permiso: ter.tercero.editar --> | «Ya existe una clasificación con esa clave.» <!-- error: ter.clasificacion.clave_repetida --> |
| **Nuevo tipo de unidad** | Abre el alta | Antes de registrar unidades | Administrar las unidades de los clientes <!-- permiso: ter.unidad.administrar --> | «Ya existe un tipo de unidad con esa clave.» <!-- error: ter.tipo_unidad.clave_repetida --> |
| **Editar** (o **Enter** en la fila) | Cambia nombre, medida y si está **Activo**; **Guardar cambios** avisa «Cambios guardados» | Corregir o desactivar | El de cada lista | El cuadro muestra el mensaje |
| **Crear clasificación** o **Crear tipo de unidad** | Guarda; avisa «Creado» | Al terminar | El de cada lista | «Escribe la clave.», «Escribe el nombre.» o «Elige si se mide en kilómetros o en horas.» |

La **Clave** no se cambia después. Nada se borra. Con la lista vacía se lee «Los valores reales son del negocio: crea la primera cuando la tengas.» o «Sin un tipo de unidad no se puede registrar ninguna unidad. Crea el primero.».

## Importar clientes y proveedores

### Ruta y cómo se llega

Desde la lista de terceros o desde **Más opciones**, **Importación**: `/clientes/importacion`.

![Pantalla de importación](imagenes/08-importacion.png)

### Qué muestra

La ayuda, la plantilla, el archivo, el resultado y **Cargas anteriores**. Si le faltan los permisos de crear y editar se lee «Para simular o aplicar necesitas además los permisos de crear y de editar terceros.». Si le falta el de condiciones: «No tienes permiso de condiciones comerciales: el archivo no puede traer valores de «lista_precio» a «moneda».».

### Botones y opciones

Todos usan el permiso Importar clientes y proveedores. <!-- permiso: ter.tercero.importar -->

| Botón u opción | Qué hace | Cuándo se usa | Permiso | Si falla |
|---|---|---|---|---|
| **Volver a la lista** | Regresa a Terceros | Al terminar | Consultar terceros, contactos, direcciones y unidades | No falla |
| **Descargar plantilla** | Guarda `plantilla-terceros.csv` | Antes de llenar | Importar | La pantalla muestra el mensaje |
| **Columnas de la plantilla** | Muestra cada columna y qué lleva | Al llenar el archivo | Importar | No falla |
| **Archivo de la plantilla (.csv)** | Elige el archivo | Antes de simular | Importar | «Solo se acepta un archivo .csv. En Excel: Archivo, Guardar como, «CSV UTF-8 (delimitado por comas)».» |
| **Simular** | Revisa el archivo sin cambiar nada | Siempre antes de aplicar | Importar, crear y editar | «El archivo no es válido: revise que tenga datos, sea CSV y use las columnas de la plantilla.» <!-- error: ter.importacion.archivo_no_valido --> |
| **Aplicar** | Guarda todo o nada; se habilita tras simular sin errores | Cuando no hay errores | Importar, crear y editar | «El archivo ya no es el que se simuló. Simula de nuevo antes de aplicar.» <!-- error: ter.importacion.simulacion_obsoleta --> |
| **Reintentar el mismo envío** | Repite el envío sin duplicar | «No sabemos si el envío llegó» | Importar | La pantalla muestra el mensaje |
| **Anteriores** y **Siguientes** | Recorren errores y advertencias | Son muchos | Importar | La pantalla muestra el mensaje |
| **Ver** | Abre una carga anterior | Revisar un resultado | Importar | La pantalla muestra el mensaje |

Otros mensajes del archivo:

- «El archivo supera el máximo de 50,000 filas o 5 MB. Divídalo en varias cargas.» <!-- error: ter.importacion.archivo_demasiado_grande -->
- «Antes de aplicar hay que simular este archivo. Simula de nuevo.» <!-- error: ter.importacion.simulacion_requerida -->
- «El archivo tiene errores: no se aplicó nada.» <!-- error: ter.importacion.con_errores -->

El resultado se titula **Resultado de la simulación**, **Carga en proceso**, **Importación aplicada** o **La carga falló: no se aplicó nada**. El resumen da filas, correctas, con error, con advertencia, terceros creados y actualizados, y filas sin cambio. Las tablas **Errores por fila** y **Advertencias por fila** muestran **Fila** (el encabezado es la 1), **Columna** y **Detalle**. Las advertencias no detienen la carga. Entre los detalles posibles:

- «La clave externa viene en más de una fila.»
- «El identificador fiscal viene en más de una fila.»
- «El identificador fiscal es de otra ficha.»
- «Es obligatorio en un tercero nuevo.»
- «La clasificación no existe o está inactiva.»
- «El contacto necesita al menos un teléfono o un correo.»
- «La ficha queda incompleta: falta confirmar el tipo de persona.» (advertencia)
- «Actualiza una ficha inactiva, que sigue inactiva.» (advertencia)
- «Se parece por nombre o teléfono a otra ficha u otra fila: se crea como distinta.» (advertencia)

Durante la carga se lee «Aplicando la importación» con el número de filas; no recargue la pantalla ni cierre la sesión. Con más de 5,000 filas dice «Procesando en segundo plano» y se actualiza sola. En **Cargas anteriores** cada una dice archivo, estado (**Simulada**, **Procesando**, **Aplicada** o **Fallida**), fecha, quién y filas. Sin cargas: «Todavía no hay cargas.».

## Consumos por unidad

### Ruta y cómo se llega

**Clientes**, pestaña **Consumos por unidad**: `/clientes/consumos`.

![Consumos por unidad](imagenes/09-consumos-por-unidad.png)

### Qué muestra

Con cliente y fechas: **Folio**, **Fecha**, **Unidad**, **Total**, **Devuelto**, **Importe**, **Por pagar** y **Saldo a crédito** (vacío si no aplica), y los totales **Documentos** e **Importe**. Sin permiso se lee «No tienes permiso para consultar las ventas».

### Botones y opciones

El permiso es Consultar los reportes de ventas de la sucursal. <!-- permiso: rep.ventas.consultar -->

| Botón u opción | Qué hace | Cuándo se usa | Permiso | Si falla |
|---|---|---|---|---|
| **Cliente** | Se escribe y salen las coincidencias, incluidas fichas inactivas y bloqueadas | Siempre | Consultar terceros, contactos, direcciones y unidades <!-- permiso: ter.tercero.consultar --> | «Para elegir un cliente necesitas además el permiso ter.tercero.consultar.» |
| **Unidad (opcional)** | Deja una sola unidad del cliente; las de baja dicen «(dada de baja)» | Ver una unidad | El de ventas y el de consultar | «No se pudieron consultar las unidades.» seguido de la causa |
| **Desde (AAAA-MM-DD)** y **Hasta (AAAA-MM-DD)** | Periodo; se escriben o se eligen en el calendario | Siempre | El de ventas | «Escribe la fecha como AAAA-MM-DD.» o «No puede ser anterior a «Desde».» |
| **Actualizar** | Vuelve a consultar | Lista vacía: «No hay consumos con esos filtros» | El de ventas | La pantalla muestra el mensaje |

Antes de consultar se lee «Elige un cliente para consultar sus consumos.», «Escribe las fechas «Desde» y «Hasta» como AAAA-MM-DD.» o «La fecha «Hasta» no puede ser anterior a «Desde».». Si el cliente tiene muchas unidades: «No se ofrecen todas las unidades del cliente; para las demás consulta todas.». Si una lectura falla pero ya había datos, se lee además «Se muestra lo último que se cargó; puede estar desactualizado.».
