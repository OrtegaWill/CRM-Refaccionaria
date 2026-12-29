# Búsqueda por vehículo y compatibilidad

## Para qué sirve

Sirve para encontrar la parte correcta para un vehículo, por número o por nombre, y para mantener al día lo que dice qué parte le queda a cada vehículo.

Una parte es compatible con un vehículo solo si existe una **aplicación** registrada para los dos. El sistema no lo deduce por el nombre ni por la descripción.

La explicación de cada botón está en la [referencia por pantalla](referencia.md).

## Quién lo hace y qué permiso necesita

Los nombres de los permisos son los que se ven en Administración > Roles.

| Quién | Tarea | Permiso |
|---|---|---|
| Vendedor de mostrador | Buscar partes y leer la ficha | Consultar el catálogo de conceptos y sus clasificaciones <!-- permiso: cat.producto.consultar --> |
| Vendedor de mostrador | Ver precios | Consultar listas de precios y precios <!-- permiso: cat.precio.consultar --> |
| Vendedor de mostrador | Ver lo disponible | Consultar existencias, kardex, reservas, almacenes, negativos, resurtido y productos sin movimiento <!-- permiso: inv.existencia.consultar --> |
| Vendedor de mostrador | Agregar partes a una cotización | Crear, corregir y cerrar cotizaciones; calcular precios para cotizar <!-- permiso: ven.cotizacion.crear --> |
| Encargado del catálogo | Aplicaciones, referencias cruzadas, vínculos y números alternos | Revisar aplicaciones y administrar referencias cruzadas, vínculos y números alternos <!-- permiso: aut.compatibilidad.revisar --> |
| Administrador | Cargar, activar y descartar versiones | Cargar, activar y descartar versiones del catálogo de compatibilidad <!-- permiso: aut.catalogo.importar --> |

El encargado del catálogo necesita además el permiso de consultar el catálogo para elegir productos, partes y vehículos.

## Antes de empezar

- Debe haber un catálogo de vehículos y partes cargado y su versión activada (vea [Cargar y activar una versión del catálogo](#cargar-y-activar-una-versión-del-catálogo)) o aplicaciones capturadas a mano.
- Para que un producto aparezca como compatible, debe estar vinculado a una parte de referencia (pantalla **Vínculos y números alternos**).
- Para ver precios debe haber al menos una lista de precios activa.
- En el menú, seleccione **Catálogo**. Las pantallas están en las pestañas de la sección; las que no se ven están en **Más opciones**.

## Pasos

### Buscar una parte por vehículo

1. Abra **Partes por vehículo** (`/catalogo/vehiculos`).
2. Elija, en este orden, **Marca**, **Modelo**, **Año** y **Motor**. El motor se elige siempre, aunque solo haya uno.

   ![Pantalla Partes por vehículo con los selectores de marca, modelo, año y motor](imagenes/02-partes-por-vehiculo.png)

3. Elija el tipo de parte. Seleccione **Abrir** para entrar a un grupo o **Ver partes** para ver las partes de un tipo. Si no quiere elegir tipo, seleccione **Ver las partes que no dependen del motor**.
4. Revise la lista. Solo salen partes con aplicación al vehículo.

   ![Lista de partes compatibles con el vehículo elegido, con las columnas de compatibilidad y disponible](imagenes/03-resultados.png)

5. Lea la columna **Compatibilidad**:
   - **Aplica:** la aplicación ya fue revisada.
   - **Verificar:** la aplicación está sin revisar. Confirme que la parte sirve antes de prometerla.
6. Para volver atrás, use la línea de ubicación de arriba: **Vehículo**, **Tipo de parte** y el nombre del grupo.

Si el tipo de parte depende del motor y el vehículo no lo trae registrado, aparece el aviso **Falta el motor**. Seleccione **Cambiar vehículo** y elija el motor. El sistema no lo completa por usted.

### Buscar por número o por nombre y ver equivalencias

1. Abra **Buscar partes** (`/catalogo/buscar`).
2. Escriba en el campo **Buscar parte** un número de parte, un código de barras o el nombre de la pieza. También puede leer el código de barras con el lector. La tecla **F2** lleva el cursor a ese campo.

   ![Pantalla Buscar partes con el campo de búsqueda, el botón Elegir vehículo y la lista de precios](imagenes/01-buscar-partes.png)

   Los guiones, espacios y mayúsculas no importan: «KR-4410», «kr 4410» y «KR4410» son la misma búsqueda.

3. Si conoce el vehículo del cliente, seleccione **Elegir vehículo** o presione **Alt V**. Con vehículo, las partes que aplican salen primero y las que no tienen aplicación dicen **Sin aplicación**.
4. Si quiere ver precios, elija una opción en **Lista de precios**. El precio solo se muestra cuando hay piezas disponibles.
5. Presione **Enter** para buscar de inmediato y abrir la ficha de la primera parte de la lista.
6. Lea bajo el nombre de cada parte por qué salió:
   - **Reemplazada por** y un código: la pieza tiene sustituto. Seleccione **Ver sustituto** para ver su ficha.
   - **Por el número** y **(equivalente)**: otra referencia vale en los dos sentidos.
   - **Por el número** y **(sustituye a)**: la parte mostrada reemplaza al número que buscó.
   - **Por el número** y **(sustituido por)**: el número que buscó reemplaza a la parte mostrada.
   - **Por su código secundario**, **Por su número alterno**, **Por el número de parte** o **Por un sinónimo del texto**.

Una **equivalencia** vale en los dos sentidos. En una **sustitución**, la pieza nueva reemplaza a la vieja, pero la vieja no reemplaza a la nueva.

Si no hay resultados, pruebe las opciones que ofrece la pantalla: **Quitar el vehículo**, **Buscar más amplio** (con cuatro letras o números o más) y **Navegar por vehículo**.

### Leer la ficha de la parte

1. En la lista, seleccione **Ficha** o presione **Enter** sobre el renglón.

   ![Ficha de la parte con compatibilidad, disponible, partes de referencia, alternativas y aplicaciones](imagenes/04-ficha-de-la-parte.png)

2. Revise, de arriba hacia abajo:
   - **Pieza reemplazada:** si aparece, ofrezca el sustituto con **Ver la ficha del sustituto**. Si todavía hay disponible de la vieja, el aviso lo dice.
   - **Compatibilidad con el vehículo:** solo si abrió la ficha con un vehículo.
   - **Disponible y precio:** **Se puede vender** cuando hay piezas; **Cotizar** cuando no. Sin existencia no se promete precio ni entrega.
   - **Partes de referencia**, **Números alternos**, **Alternativas y sustitutos** y **Aplicaciones**.
3. Cierre la ficha con la tecla **Esc** o con **Cerrar**. La lista de donde venía queda igual.

### Pasar las partes a una cotización

1. En los resultados, en la ficha o en una alternativa, seleccione **Agregar a la cotización**. En los resultados también puede hacer doble clic en el renglón.
2. Si la parte no tiene aplicación al vehículo, el sistema pregunta. Seleccione **Agregar sin aplicación** solo si está seguro, o **Cancelar**.
3. Si ya juntó partes para otro vehículo, el sistema pregunta. Con **Cambiar el vehículo**, las partes ya juntadas se quedan y la cotización lleva el vehículo nuevo. Con **Cancelar**, la parte no se agrega.
4. Junte todas las partes antes de salir. Arriba verá **Partes para cotizar** con el total y el vehículo.
5. Seleccione **Ir a cotizar**. Se abre la pantalla de venta (`/venta`) para terminar la cotización.

No se mandan precio ni existencia: los calcula la venta.

### Dar de alta y revisar una aplicación

1. Abra **Aplicaciones** (`/catalogo/aplicaciones`).
2. Seleccione **Nueva aplicación**.
3. En **Buscar parte de referencia** escriba el número o la descripción y elija la parte en **Parte de referencia**.
4. Seleccione **Elegir vehículo** y complete marca, modelo, año y motor.
5. Elija **Posición** y **Lado**, escriba la **Fuente** (de dónde salió el dato) y, si quiere, una **Nota**.
6. Seleccione **Crear aplicación**. Queda **sin revisar**: en la búsqueda saldrá como **Verificar**.
7. Para revisarla, elija un producto, una parte o un vehículo en los filtros. En el renglón, seleccione **Revisar**, confirme el vehículo y seleccione **Marcar como revisada**. Queda registrado quién la revisó y cuándo.

![Pantalla Aplicaciones filtrada por vehículo con las acciones Revisar, Editar y Retirar](imagenes/05-aplicaciones.png)

Si una aplicación está mal, no se borra: seleccione **Retirar**. Si cambia la posición o el lado, vuelve a quedar sin revisar.

### Registrar referencias cruzadas, vínculos y números alternos

- **Referencia cruzada** (`/catalogo/referencias-cruzadas`): seleccione **Nueva referencia**, escriba los dos números, elija el tipo, escriba la fuente y seleccione **Crear referencia**.

  ![Pantalla Referencias cruzadas con los números de origen y destino y el tipo de cada una](imagenes/06-referencias-cruzadas.png)

- **Vínculo** (`/catalogo/vinculos`): elija un producto, busque la parte de referencia, elija la opción (Original, Equivalente o Genérica) y seleccione **Vincular parte**. Sin vínculo, el producto no sale como compatible con ningún vehículo.
- **Número alterno** (misma pantalla): escriba el número y seleccione **Agregar número**.

  ![Pantalla Vínculos y números alternos con las partes vinculadas y los números alternos de un producto](imagenes/07-vinculos.png)

### Cargar y activar una versión del catálogo

El paquete es un archivo comprimido (ZIP) con un archivo CSV por sección, en UTF-8 y con encabezado. Las secciones son marcas, modelos, configuraciones, tiposParte, partes, aplicaciones, referenciasCruzadas, sinonimos, vinculos y numerosAlternos.

1. Abra **Versiones del catálogo** (`/catalogo/versiones`).
2. Seleccione **Cargar una versión**.
3. Elija el archivo en **Paquete del catálogo** y escriba el **Número de versión**, mayor que el de la última versión activada.
4. Seleccione **Cargar versión**. Un paquete grande se carga en segundo plano y la pantalla muestra el avance.

   ![Pantalla Versiones del catálogo con el resumen de la carga y la lista de versiones](imagenes/08-versiones.png)

5. Si el estado es **Con errores**, corrija el archivo, descarte esa versión y vuelva a cargar.
6. Si el estado es **Validada: lista para activar**, seleccione **Activar** en la lista y confirme.

Activar reemplaza a la versión activa en un solo paso y no hay regreso: para volver a algo anterior se carga un paquete con número mayor. Las aplicaciones y las referencias cruzadas del paquete no cuentan en las búsquedas hasta que se activa. Las marcas, modelos, configuraciones, tipos de parte y partes nuevas pueden aparecer en las listas desde que se cargan.

Las aplicaciones que llegan en un paquete entran sin revisar. Al cargar un catálogo nuevo, lo que no cambió conserva su revisión.

## Si algo sale mal

| Mensaje exacto | Qué significa | Qué hacer |
|---|---|---|
| «No tienes permiso para consultar partes» | Su usuario no puede consultar el catálogo. | Pida el permiso al administrador. |
| «Este tipo de parte depende del motor. Elige el motor del vehículo para ver las partes.» <!-- error: aut.configuracion.motor_requerido --> | Falta el motor del vehículo. | Elija un vehículo con motor. |
| «Esa aplicación ya existe: misma parte, vehículo, posición y lado.» <!-- error: aut.aplicacion.repetida --> | Ya está registrada. | Busque la que existe; si está retirada, reactívela. |
| «Ya hay otra versión pendiente. Espera a que termine, o actívala o descártala antes de cargar otra.» <!-- error: aut.version.pendiente --> | Solo puede haber una versión pendiente. | Active o descarte la anterior. |
| «No hay conexión con el servidor de la sucursal. Revisa la red e inténtalo de nuevo.» | La computadora no alcanza el servidor. | Revise la red y seleccione **Reintentar**. |

Los demás mensajes están en la [referencia por pantalla](referencia.md).

## Relacionado

- [Referencia por pantalla](referencia.md)
- Capítulo «Catálogo de productos y precios»: alta de productos y listas de precios.
- Capítulo «Cotizaciones»: cómo se termina la cotización.
- Capítulo «Clientes, proveedores y unidades»: datos del vehículo de cada unidad.
