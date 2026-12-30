# Referencia por pantalla: búsqueda por vehículo y compatibilidad

Permisos (nombres de Administración > Roles):

- **Consultar**: Consultar el catálogo de conceptos y sus clasificaciones <!-- permiso: cat.producto.consultar -->
- **Precios**: Consultar listas de precios y precios <!-- permiso: cat.precio.consultar -->
- **Existencias**: Consultar existencias, kardex, reservas, almacenes, negativos, resurtido y productos sin movimiento <!-- permiso: inv.existencia.consultar -->
- **Cotizar**: Crear, corregir y cerrar cotizaciones; calcular precios para cotizar <!-- permiso: ven.cotizacion.crear -->
- **Revisar**: Revisar aplicaciones y administrar referencias cruzadas, vínculos y números alternos <!-- permiso: aut.compatibilidad.revisar -->
- **Versiones**: Cargar, activar y descartar versiones del catálogo de compatibilidad <!-- permiso: aut.catalogo.importar -->

Mensajes que pueden salir en cualquiera de estas pantallas:

| Mensaje exacto                                                                                                                    | Qué hacer                                              |
| --------------------------------------------------------------------------------------------------------------------------------- | ------------------------------------------------------ |
| «No hay conexión con el servidor de la sucursal. Revisa la red e inténtalo de nuevo.»                                             | Revise la red y repita.                                |
| «No se pudo completar la operación por un problema del servidor. Inténtalo de nuevo; si sigue, avisa al administrador.»           | Repita; si sigue, avise.                               |
| «No tienes permiso para realizar esta acción.»                                                                                    | Pida el permiso al administrador.                      |
| «Tu sesión terminó. Inicie sesión de nuevo.»                                                                                      | Vuelva a entrar.                                       |
| «No existe o no tiene acceso.»                                                                                                    | El registro ya no está disponible; vuelva a buscarlo.  |
| «Otra persona cambió este registro mientras usted lo editaba. Recargue para ver la versión vigente; sus cambios no se guardaron.» | Cierre, vuelva a abrir el registro y repita el cambio. |
| «Revisa los datos: alguno no es válido.» <!-- error: core.datos_invalidos -->                                                     | Lea el detalle que aparece junto al mensaje y corrija. |

En las listas de partes y de versiones, aplicaciones y referencias, el interruptor **Ver 50 filas** (encendido al abrir) muestra 50 renglones por página; apagado, muestra los que caben en la pantalla. Al pie están **Primero**, **Anterior**, **Siguiente** y **Último**, con el número de página y el total.

En las tablas, las flechas mueven la selección y **Enter** o el doble clic abren el renglón.

En **Aplicaciones**, **Referencias cruzadas** y **Versiones del catálogo**:

- Si no tiene el permiso, aparece el aviso de la pantalla con **Volver al inicio**.
- Si la lista no carga, aparece el mensaje con **Reintentar**. Si ya había datos, se conservan y el aviso agrega «Se muestra lo último que se cargó; puede estar desactualizado.»

Para elegir un producto escriba en **Buscar producto** su código, código de barras o nombre, y después selecciónelo en **Producto**. Si la búsqueda falla aparece el mensaje con **Reintentar**. La parte de referencia se elige igual, con **Buscar parte de referencia** (número o descripción).

## Buscar partes

### Ruta y cómo se llega

**Catálogo** > **Más opciones** > **Buscar partes**: `/catalogo/buscar`.

### Qué muestra

El campo de búsqueda, el vehículo elegido, la lista de precios y los resultados. Sin nada escrito ni vehículo, dice «Busca una parte».

![Pantalla Buscar partes con el campo de búsqueda, el botón Elegir vehículo y la lista de precios](imagenes/01-buscar-partes.png)

### Botones y opciones

| Botón u opción                                           | Qué hace                                                                                                                                           | Cuándo se usa                          | Permiso   | Si falla                                                             |
| -------------------------------------------------------- | -------------------------------------------------------------------------------------------------------------------------------------------------- | -------------------------------------- | --------- | -------------------------------------------------------------------- |
| **Buscar parte**                                         | Busca por número, código de barras o texto. Busca solo tras una pausa; **Enter** busca de inmediato y abre la primera ficha. La X limpia el campo. | Siempre que busque una pieza.          | Consultar | «No tienes permiso para consultar partes», con **Volver al inicio**. |
| **Elegir vehículo** / **Cambiar vehículo** (**Alt V**)   | Abre el cuadro para elegir marca, modelo, año y motor.                                                                                             | Cuando conoce el vehículo del cliente. | Consultar | El mensaje aparece dentro del cuadro.                                |
| **Quitar vehículo**                                      | Busca sin vehículo.                                                                                                                                | Para ver todo lo que coincide.         | Consultar | No aplica.                                                           |
| **Lista de precios**                                     | Muestra precios de la lista elegida. Sin lista no hay precio.                                                                                      | Para cotizar de palabra.               | Precios   | Sin el permiso o sin listas activas, no aparece.                     |
| **Motor del vehículo** (aviso **Falta el motor**)        | Elige el motor y repite la búsqueda.                                                                                                               | Cuando lo pide el aviso.               | Consultar | Si no hay motores que sirvan, cambie de vehículo.                    |
| **Reintentar**                                           | Repite la búsqueda.                                                                                                                                | Cuando aparece un error.               | Consultar | Vuelve a mostrar el mensaje.                                         |
| **Ficha**                                                | Abre la ficha de la parte. También con **Enter** en el renglón.                                                                                    | Para ver detalles y alternativas.      | Consultar | La ficha muestra el mensaje y **Reintentar**.                        |
| **Ver sustituto**                                        | Abre la ficha del sustituto.                                                                                                                       | Cuando dice **Reemplazada por**.       | Consultar | La ficha muestra el mensaje y **Reintentar**.                        |
| **Agregar a la cotización** (o doble clic en el renglón) | Junta la parte para cotizar.                                                                                                                       | Al armar una cotización.               | Cotizar   | Sin el permiso no aparece.                                           |
| **Ir a cotizar**                                         | Abre la pantalla de venta (`/venta`) con las partes juntadas.                                                                                      | Al terminar de juntar.                 | Cotizar   | Solo aparece si hay partes juntadas.                                 |
| **Actualizar**                                           | Vuelve a pedir la lista cuando está vacía.                                                                                                         | Si no ve lo que esperaba.              | Consultar | Muestra el mensaje.                                                  |
| **Elegir vehículo** (pantalla inicial)                   | Igual que el botón de arriba.                                                                                                                      | Antes de buscar.                       | Consultar | Igual que arriba.                                                    |
| **Quitar el vehículo** (sin resultados)                  | Repite la búsqueda sin vehículo.                                                                                                                   | Cuando no hay resultados.              | Consultar | No aplica.                                                           |
| **Buscar más amplio** (sin resultados)                   | Busca por el principio del número. Aparece con cuatro letras o números o más.                                                                      | Cuando no hay coincidencia exacta.     | Consultar | Si tampoco hay, quite el vehículo o navegue por vehículo.            |
| **Navegar por vehículo** (sin resultados)                | Abre **Partes por vehículo**.                                                                                                                      | Cuando no tiene el número.             | Consultar | No aplica.                                                           |

### Campos y filtros

- **Buscar parte:** texto libre. No distingue guiones, espacios ni mayúsculas en los números.
- **Lista de precios:** opcional.

Columnas: **Código**, **Producto**, **Opción** (Original, Equivalente o Genérica), **Compatibilidad** (solo con vehículo), **Disponible**, **Precio** (solo con permiso de precios) y **Acción** (**Disponible para vender** o **Cotizar**, y los botones).

- **Disponible** dice «Disponible: » y la cantidad, o «Sin existencia disponible»; queda vacío sin el permiso de existencias.
- **Precio** solo aparece si hay piezas disponibles y eligió lista. Debajo de la tabla se indica la lista y si incluye impuesto.
- **Compatibilidad:** **Aplica**, **Verificar**, **Sin aplicación** o **Sin dato**, y debajo posición y lado.
- Orden: primero lo que aplica, luego lo que hay en existencia y después original, equivalente y genérica.

Aviso: «Hay tipos de parte que dependen del motor y no se muestran porque el vehículo no trae motor. Elige un vehículo con motor para verlos.»

### Atajos de teclado

- **F2:** lleva el cursor a **Buscar parte**.
- **Alt V:** elegir vehículo.
- **Enter:** buscar y abrir la primera ficha.
- **Esc:** cierra el cuadro o la ficha.

## Elegir vehículo (cuadro)

### Ruta y cómo se llega

Con **Elegir vehículo** en **Buscar partes**, **Aplicaciones** o en el alta de una aplicación.

### Qué muestra

Los selectores **Marca**, **Modelo**, **Año** y **Motor**. Al elegir el motor, el cuadro se cierra.

### Botones y opciones

| Botón u opción                            | Qué hace                                                                   | Cuándo se usa           | Permiso   | Si falla                                                                                                                                                             |
| ----------------------------------------- | -------------------------------------------------------------------------- | ----------------------- | --------- | -------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| **Marca**, **Modelo**, **Año**, **Motor** | Elige el vehículo paso por paso; cada uno se activa al elegir el anterior. | Para fijar el vehículo. | Consultar | Aparece el mensaje arriba de los selectores. Si no hay motores, dice «No hay configuraciones registradas para ese año. No se inventa un motor: prueba con otro año.» |
| **Cancelar**                              | Cierra sin cambiar nada.                                                   | Si no quiere elegir.    | Consultar | No aplica.                                                                                                                                                           |

### Campos y filtros

Los cuatro son necesarios. **Marca**, **Modelo** y **Año** permiten escribir para buscar. En **Motor**, una opción puede decir «Sin motor registrado».

### Atajos de teclado

**Esc:** cancelar.

## Partes por vehículo

### Ruta y cómo se llega

**Catálogo** > **Partes por vehículo**: `/catalogo/vehiculos`.

### Qué muestra

Primero los selectores de vehículo, después los tipos de parte y al final las partes. Arriba, la línea de ubicación.

![Pantalla Partes por vehículo con los selectores de marca, modelo, año y motor](imagenes/02-partes-por-vehiculo.png)

![Lista de partes compatibles con el vehículo elegido, con las columnas de compatibilidad y disponible](imagenes/03-resultados.png)

### Botones y opciones

| Botón u opción                                            | Qué hace                                                 | Cuándo se usa                                               | Permiso   | Si falla                                                                                                                                   |
| --------------------------------------------------------- | -------------------------------------------------------- | ----------------------------------------------------------- | --------- | ------------------------------------------------------------------------------------------------------------------------------------------ |
| **Marca**, **Modelo**, **Año**, **Motor**                 | Igual que en el cuadro de vehículo.                      | Al entrar.                                                  | Consultar | «No tienes permiso para consultar partes», con **Volver al inicio**.                                                                       |
| **Vehículo** (línea de ubicación)                         | Cambia de vehículo.                                      | Para empezar otra búsqueda.                                 | Consultar | No aplica.                                                                                                                                 |
| **Tipo de parte** y nombres de grupo (línea de ubicación) | Regresa a ese nivel.                                     | Para elegir otro tipo.                                      | Consultar | Aparece el mensaje y **Reintentar**.                                                                                                       |
| **Abrir**                                                 | Entra a un grupo de tipos.                               | Para bajar de nivel.                                        | Consultar | Aparece el mensaje y **Reintentar**.                                                                                                       |
| **Ver partes**                                            | Lista las partes de ese tipo.                            | Cuando ya sabe qué pieza busca.                             | Consultar | «El tipo de parte no es válido. Elige otro.» <!-- error: aut.tipo_parte.no_valido -->                                                      |
| **Ver las partes que no dependen del motor**              | Lista partes sin elegir tipo.                            | Para ver de todo.                                           | Consultar | Aparece el mensaje y **Reintentar**.                                                                                                       |
| **Cambiar vehículo** (aviso **Falta el motor**)           | Vuelve a los selectores.                                 | Cuando el tipo depende del motor y el vehículo no lo tiene. | Consultar | No aplica.                                                                                                                                 |
| **Motor del vehículo**                                    | Elige uno de los motores ofrecidos y muestra las partes. | Cuando lo pide el aviso.                                    | Consultar | «Este tipo de parte depende del motor. Elija el motor del vehículo para ver las partes.» <!-- error: aut.configuracion.motor_requerido --> |
| **Reintentar**                                            | Repite la consulta.                                      | Ante un error.                                              | Consultar | Vuelve a mostrar el mensaje.                                                                                                               |
| **Ficha**, **Ver sustituto**                              | Abren la ficha.                                          | Para ver detalles.                                          | Consultar | La ficha muestra el mensaje.                                                                                                               |
| **Agregar a la cotización** y **Ir a cotizar**            | Juntan partes y abren la venta.                          | Al cotizar.                                                 | Cotizar   | Sin el permiso no aparecen.                                                                                                                |
| **Actualizar**                                            | Vuelve a pedir la lista vacía.                           | Si no ve partes.                                            | Consultar | Muestra el mensaje.                                                                                                                        |

### Campos y filtros

El tipo que depende del motor lleva la marca **Depende del motor**. Si ningún tipo tiene aplicación, dice «No hay tipos de parte con aplicación a este vehículo.» Si la lista sale vacía, dice «Ninguna parte aplica a este vehículo». Si faltan tipos por el motor, el aviso dice «Hay tipos de parte que dependen del motor y no se muestran: el vehículo no trae motor.» Las columnas son las de **Buscar partes**, sin **Precio**.

### Atajos de teclado

**Enter** en un renglón abre la ficha; **Esc** la cierra.

## Ficha de la parte

### Ruta y cómo se llega

No tiene dirección propia: se abre como panel desde **Buscar partes** o **Partes por vehículo** con **Ficha**, **Enter** o **Ver sustituto**.

### Qué muestra

Código, nombre y marca; si el producto no está activo, su estado. Después, las secciones de la captura.

![Ficha de la parte con compatibilidad, disponible, partes de referencia, alternativas y aplicaciones](imagenes/04-ficha-de-la-parte.png)

### Botones y opciones

| Botón u opción                                                         | Qué hace                                               | Cuándo se usa                | Permiso   | Si falla                                                                |
| ---------------------------------------------------------------------- | ------------------------------------------------------ | ---------------------------- | --------- | ----------------------------------------------------------------------- |
| **Ver la ficha del sustituto**                                         | Abre la ficha de la pieza nueva.                       | Aviso **Pieza reemplazada**. | Consultar | Muestra el mensaje y **Reintentar**.                                    |
| **Agregar a la cotización** (en **Disponible y precio**)               | Junta esta parte.                                      | Al cotizar.                  | Cotizar   | Sin el permiso no aparece.                                              |
| **Ficha** (en alternativas)                                            | Abre la ficha de esa alternativa.                      | Para compararla.             | Consultar | Muestra el mensaje y **Reintentar**.                                    |
| **Agregar a la cotización** (en alternativas, o doble clic en la fila) | Primero revisa si aplica al vehículo y la junta.       | Al ofrecer otra opción.      | Cotizar   | Dice «No se agregó: no se pudo evaluar la compatibilidad.» y el motivo. |
| **Primero**, **Anterior**, **Siguiente**, **Último**                   | Cambian de página en **Aplicaciones** (20 por página). | Cuando hay muchas.           | Consultar | Muestra el mensaje y **Reintentar**.                                    |
| **Reintentar**                                                         | Vuelve a pedir la ficha.                               | Ante un error.               | Consultar | Muestra el mensaje.                                                     |
| **Cerrar**                                                             | Cierra el panel.                                       | Al terminar.                 | Consultar | No aplica.                                                              |

### Campos y filtros

- **Compatibilidad con el vehículo:** vehículo evaluado, resultado y, si hay, posición y lado. Los resultados explican:
  - **Aplica:** «Aplicación revisada para este vehículo.»
  - **Verificar:** «Aplicación sin revisar: confirma que sirve antes de prometerla.»
  - **Sin aplicación:** «No hay aplicación para este vehículo: no se presenta como compatible. Cotiza.»
- **Disponible y precio:** cantidad, «Sin existencia» o «No maneja existencias»; precio solo si se puede vender y abrió la ficha con una lista de precios; y **Se puede vender** o **Cotizar**.
- **Partes de referencia:** número, descripción, tipo de parte y opción. Si no hay, lo dice: sin vínculo no hay compatibilidad.
- **Números alternos:** aparece solo si hay.
- **Alternativas y sustitutos:** pieza, relación (**Equivalente**, **Sustituye** o **Misma parte**), opción, disponible, precio (si eligió lista) y acciones. Si no hay, dice «No hay alternativas registradas.»
- **Aplicaciones:** vehículo, posición, lado, nota y estado (**Revisada** o **Verificar: sin revisar**). Si no hay, dice que la pieza no se presenta como compatible con ningún vehículo.

### Atajos de teclado

**Esc:** cerrar.

## Pasar partes a la cotización (preguntas)

### Ruta y cómo se llega

Salen al seleccionar **Agregar a la cotización**.

### Qué muestra

Un cuadro de confirmación, o el aviso «agregada a la cotización» con el código de la parte (con «Compatibilidad: verificar.» si la aplicación está sin revisar).

### Botones y opciones

| Botón u opción             | Qué hace                                                              | Cuándo se usa                                | Permiso | Si falla                                           |
| -------------------------- | --------------------------------------------------------------------- | -------------------------------------------- | ------- | -------------------------------------------------- |
| **Agregar sin aplicación** | Junta una parte que no tiene aplicación al vehículo.                  | Cuadro **Parte sin aplicación al vehículo**. | Cotizar | Si cambia la sesión mientras decide, no se agrega. |
| **Cambiar el vehículo**    | La cotización lleva el vehículo nuevo; las partes juntadas se quedan. | Cuadro **Otro vehículo**.                    | Cotizar | Con **Cancelar** no se agrega la parte.            |
| **Cancelar**               | Cierra sin agregar.                                                   | Si duda.                                     | Cotizar | No aplica.                                         |

### Campos y filtros

No tiene campos.

### Atajos de teclado

**Esc:** cancelar.

## Aplicaciones

### Ruta y cómo se llega

**Catálogo** > **Más opciones** > **Aplicaciones**: `/catalogo/aplicaciones`.

### Qué muestra

Las aplicaciones del producto, la parte o el vehículo elegidos. Sin ninguno dice «Elige un producto, una parte o un vehículo para ver sus aplicaciones.» Columnas: **Parte**, **Vehículo**, **Posición**, **Lado**, **Fuente**, **Estado** (**Revisada**, **Verificar: sin revisar** o **Retirada**), **Revisó** (quién y fecha) y **Acciones**.

![Pantalla Aplicaciones filtrada por vehículo con las acciones Revisar, Editar y Retirar](imagenes/05-aplicaciones.png)

### Botones y opciones

| Botón u opción                             | Qué hace                                                                     | Cuándo se usa                                        | Permiso | Si falla                                                                                                                |
| ------------------------------------------ | ---------------------------------------------------------------------------- | ---------------------------------------------------- | ------- | ----------------------------------------------------------------------------------------------------------------------- |
| **Nueva aplicación**                       | Abre el formulario de alta.                                                  | Para registrar que una parte le queda a un vehículo. | Revisar | «No tienes permiso para revisar compatibilidades»                                                                       |
| **Elegir vehículo** / **Quitar vehículo**  | Filtra por vehículo.                                                         | Para revisar lo de un vehículo.                      | Revisar | El cuadro muestra el mensaje.                                                                                           |
| **Revisar**                                | Abre la confirmación de revisión. Solo en aplicaciones vigentes sin revisar. | Después de comprobar que sirve.                      | Revisar | «La aplicación ya está revisada o retirada.» <!-- error: aut.aplicacion.transicion_invalida -->                         |
| **Marcar como revisada**                   | Confirma la revisión, con nota opcional.                                     | En el cuadro **Revisar aplicación**.                 | Revisar | El mensaje aparece en el cuadro.                                                                                        |
| **Editar** (o **Enter** / doble clic)      | Cambia posición, lado, nota o fuente.                                        | Para corregir.                                       | Revisar | «Este dato viene del catálogo de plataforma y no se edita desde la empresa.» <!-- error: aut.catalogo.de_plataforma --> |
| **Retirar**                                | Pide confirmación; la aplicación deja de contar y conserva su historial.     | Si está mal.                                         | Revisar | El mensaje aparece arriba de la lista.                                                                                  |
| **Reactivar**                              | Pide confirmación y la vuelve a poner vigente.                               | Si se retiró por error.                              | Revisar | El mensaje aparece arriba de la lista.                                                                                  |
| **Crear aplicación** / **Guardar cambios** | Guarda el formulario.                                                        | Al terminar de capturar.                             | Revisar | Ver los mensajes de abajo.                                                                                              |
| **Cancelar**                               | Cierra sin guardar.                                                          | Si no quiere guardar.                                | Revisar | No aplica.                                                                                                              |
| **Actualizar**                             | Vuelve a pedir la lista vacía.                                               | Si no ve registros.                                  | Revisar | Muestra el mensaje.                                                                                                     |

Las aplicaciones del catálogo de plataforma dicen «Catálogo de plataforma: solo lectura» y no tienen acciones.

Mensajes del alta y la edición:

- «Esa aplicación ya existe: misma parte, vehículo, posición y lado.» <!-- error: aut.aplicacion.repetida -->
- «La parte o el vehículo ya no existen. Elíjalos de nuevo.» <!-- error: aut.aplicacion.referencia_no_valida -->
- «La posición o el lado no son válidos.» <!-- error: aut.aplicacion.posicion_o_lado_no_valido -->
- «Este tipo de parte depende del motor. Elija el motor del vehículo para ver las partes.» <!-- error: aut.configuracion.motor_requerido -->
- Si falta un dato: «Elige la parte.», «Elige el vehículo.», «Elige la posición.», «Elige el lado.» o «Escribe la fuente de la aplicación.»

### Campos y filtros

- Filtros: **Producto** (con **Buscar producto**), **Parte de referencia** (con **Buscar parte de referencia**), vehículo, **Revisión** (**Sin revisar**, al abrir; **Revisadas**; **Todas**) y **Estado de la aplicación** (**Vigentes**, al abrir; **Retiradas**; **Todas**). Hace falta al menos un producto, una parte o un vehículo.
- Formulario: **Parte de referencia**, vehículo, **Posición** (Delantera, Trasera, No aplica), **Lado** (Izquierdo, Derecho, Ambos, No aplica), **Nota** (opcional) y **Fuente** (obligatoria).
- Al editar no se cambian la parte ni el vehículo: retire la aplicación y cree otra. Al cambiar posición o lado aparece «Cambiar la posición o el lado devuelve la aplicación a «sin revisar»: habrá que revisarla de nuevo.»

### Atajos de teclado

**Enter** en un renglón: editar. **Esc:** cerrar el formulario o el cuadro.

## Referencias cruzadas

### Ruta y cómo se llega

**Catálogo** > **Más opciones** > **Referencias cruzadas**: `/catalogo/referencias-cruzadas`.

### Qué muestra

**Origen**, **Destino**, **Tipo**, **Fuente**, **Nota**, **Estado** y **Acciones**. En las sustituciones indica qué número sustituye a cuál.

![Pantalla Referencias cruzadas con los números de origen y destino y el tipo de cada una](imagenes/06-referencias-cruzadas.png)

### Botones y opciones

| Botón u opción                             | Qué hace                                          | Cuándo se usa               | Permiso | Si falla                                                                                                                |
| ------------------------------------------ | ------------------------------------------------- | --------------------------- | ------- | ----------------------------------------------------------------------------------------------------------------------- |
| **Nueva referencia**                       | Abre el alta.                                     | Para unir dos números.      | Revisar | «No tienes permiso para administrar referencias cruzadas»                                                               |
| **Buscar por número**                      | Busca en origen y destino.                        | Para hallar una referencia. | Revisar | Muestra el mensaje.                                                                                                     |
| **Editar** (o **Enter** / doble clic)      | Cambia nota y fuente.                             | Para corregirlas.           | Revisar | «Este dato viene del catálogo de plataforma y no se edita desde la empresa.» <!-- error: aut.catalogo.de_plataforma --> |
| **Retirar**                                | Pide confirmación; deja de ampliar las búsquedas. | Si está mal.                | Revisar | El mensaje aparece arriba de la lista.                                                                                  |
| **Reactivar**                              | Pide confirmación y la vuelve vigente.            | Si se retiró por error.     | Revisar | El mensaje aparece arriba de la lista.                                                                                  |
| **Crear referencia** / **Guardar cambios** | Guarda el formulario.                             | Al terminar.                | Revisar | Ver los mensajes de abajo.                                                                                              |
| **Cancelar**                               | Cierra sin guardar.                               | Si no quiere guardar.       | Revisar | No aplica.                                                                                                              |
| **Actualizar**                             | Vuelve a pedir la lista vacía.                    | Si no ve registros.         | Revisar | Muestra el mensaje.                                                                                                     |

Las de plataforma dicen «Catálogo de plataforma: solo lectura».

Mensajes:

- «Esa referencia cruzada ya existe.» <!-- error: aut.referencia.repetida -->
- «Un número no puede ser equivalente ni sustituto de sí mismo.» <!-- error: aut.referencia.consigo_misma -->
- «La sustitución daría un ciclo: un número terminaría sustituyéndose a sí mismo.» <!-- error: aut.referencia.ciclo_de_sustitucion -->
- «El número no puede quedar vacío; escriba letras o dígitos.» <!-- error: aut.numero.vacio -->
- Si falta un dato: «Escribe el número de origen.», «Escribe el número de destino.» o «Escribe la fuente de la referencia.»

### Campos y filtros

- Filtros: número, **Tipo de referencia** (**Todas**, **Equivalentes**, **Sustituciones**) y **Estado de la referencia** (**Vigentes**, al abrir; **Retiradas**; **Todas**).
- Formulario: **Número de origen**, **Número de destino**, **Tipo** (**Equivalente (vale en los dos sentidos)** o **Sustitución (el destino sustituye al origen)**), **Nota** (opcional) y **Fuente** (obligatoria). Al editar, los números y el tipo no se cambian: retire y cree otra.

### Atajos de teclado

**Enter** en un renglón: editar. **Esc:** cerrar el formulario.

## Vínculos y números alternos

### Ruta y cómo se llega

**Catálogo** > **Más opciones** > **Vínculos y números alternos**: `/catalogo/vinculos`.

### Qué muestra

Trabaja un producto a la vez. Sin producto dice «Elige un producto para ver y administrar sus vínculos y números alternos.» Debajo: **Partes de referencia** y **Números alternos**.

![Pantalla Vínculos y números alternos con las partes vinculadas y los números alternos de un producto](imagenes/07-vinculos.png)

### Botones y opciones

| Botón u opción                             | Qué hace                                                  | Cuándo se usa                               | Permiso             | Si falla                                                                                                                                        |
| ------------------------------------------ | --------------------------------------------------------- | ------------------------------------------- | ------------------- | ----------------------------------------------------------------------------------------------------------------------------------------------- |
| **Buscar producto** y **Producto**         | Elige el producto.                                        | Antes de todo.                              | Revisar y Consultar | «No tienes permiso para administrar vínculos», con **Volver al inicio**. Si no hay coincidencias, dice «Sin resultados para» y lo que escribió. |
| **Vincular parte**                         | Une el producto con una parte de referencia.              | Para que sea compatible con vehículos.      | Revisar             | «Ese producto ya está vinculado a esa parte.» <!-- error: aut.vinculo.repetido -->                                                              |
| **Editar** (vínculo) y **Guardar vínculo** | Cambia la opción.                                         | Si la opción está mal.                      | Revisar             | El mensaje aparece arriba.                                                                                                                      |
| **Desactivar** / **Activar** (vínculo)     | El vínculo deja de contar o vuelve a contar. No se borra. | Si el vínculo no procede.                   | Revisar             | El mensaje aparece arriba.                                                                                                                      |
| **Agregar número**                         | Registra otro número del producto.                        | Cuando el producto se pide con otro número. | Revisar             | «Ese número alterno ya está registrado para el producto.» <!-- error: aut.numero.repetido -->                                                   |
| **Editar** (número) y **Guardar número**   | Corrige el número.                                        | Si se capturó mal.                          | Revisar             | «El número no puede quedar vacío; escriba letras o dígitos.» <!-- error: aut.numero.vacio -->                                                   |
| **Desactivar** / **Activar** (número)      | Deja de buscarse o vuelve a buscarse.                     | Si ya no se usa.                            | Revisar             | El mensaje aparece arriba.                                                                                                                      |
| **Cancelar**                               | Sale de la edición.                                       | Si no quiere cambiar.                       | Revisar             | No aplica.                                                                                                                                      |

Otros mensajes:

- «El producto no existe, está inactivo o no es un producto.» <!-- error: aut.vinculo.concepto_no_valido -->
- «La parte de referencia no existe.» <!-- error: aut.vinculo.parte_no_valida -->
- Si falta un dato: «Elige la parte.» o «Escribe el número.»

### Campos y filtros

- Vínculo: **Parte de referencia** (con **Buscar parte de referencia**) y **Opción** (**Original**, al abrir; **Equivalente**; **Genérica**).
- Número alterno: **Número alterno**. La tabla muestra además el **Normalizado**, que es el que el sistema compara.
- Cada renglón dice **Activo** o **Inactivo**.

### Atajos de teclado

**Enter** dentro de un formulario lo envía.

## Versiones del catálogo

### Ruta y cómo se llega

**Catálogo** > **Más opciones** > **Versiones del catálogo**: `/catalogo/versiones`.

### Qué muestra

La sección plegada **Cargar una versión** y la lista **Versiones**: **Versión**, **Estado**, **Archivo**, **Filas** (procesadas, total y errores), **Cargada**, **Activada** y **Acciones**.

Estados: **Cargando**, **Incompleta**, **Con errores**, **Validada: lista para activar**, **Activa**, **Reemplazada** y **Descartada**.

![Pantalla Versiones del catálogo con el resumen de la carga y la lista de versiones](imagenes/08-versiones.png)

### Botones y opciones

| Botón u opción                         | Qué hace                                                                        | Cuándo se usa                       | Permiso   | Si falla                                                                                                         |
| -------------------------------------- | ------------------------------------------------------------------------------- | ----------------------------------- | --------- | ---------------------------------------------------------------------------------------------------------------- |
| **Cargar una versión**                 | Abre o cierra la carga.                                                         | Para subir un paquete.              | Versiones | «No tienes permiso para importar el catálogo»                                                                    |
| **Paquete del catálogo**               | Elige el archivo.                                                               | Antes de cargar.                    | Versiones | «El archivo no es válido. Revise que sea el paquete del catálogo.» <!-- error: aut.version.archivo_no_valido --> |
| **Cargar versión**                     | Sube el archivo. Se activa al elegir archivo.                                   | Con archivo y número listos.        | Versiones | Ver los mensajes de abajo.                                                                                       |
| **Detalle** (o **Enter** / doble clic) | Muestra resumen por sección y todos los errores, de 50 en 50.                   | Para revisar una versión.           | Versiones | Muestra el mensaje y **Reintentar**.                                                                             |
| **Activar**                            | Pide confirmación y pone esa versión en uso. Solo en validadas.                 | Cuando ya revisó el resumen.        | Versiones | «La versión tiene errores: corríjalos y vuelva a cargar el paquete.» <!-- error: aut.version.con_errores -->     |
| **Descartar**                          | Abre el cuadro para descartar versiones incompletas, con errores o validadas.   | Si no se va a usar.                 | Versiones | «Esta acción no es válida en el estado actual de la versión.» <!-- error: aut.version.transicion_invalida -->    |
| **Descartar versión**                  | Confirma con el motivo. Lo cargado queda sin efecto y se conserva el historial. | En el cuadro **Descartar versión**. | Versiones | «Escriba el motivo del descarte.» <!-- error: aut.version.motivo_requerido -->                                   |
| **Cancelar**                           | Cierra sin descartar.                                                           | Si cambia de idea.                  | Versiones | No aplica.                                                                                                       |
| **Reintentar** (detalle)               | Vuelve a pedir el detalle.                                                      | Ante un error.                      | Versiones | Muestra el mensaje.                                                                                              |
| **Actualizar**                         | Vuelve a pedir la lista vacía.                                                  | Si no ve versiones.                 | Versiones | Muestra el mensaje.                                                                                              |

Importante: el mensaje de un error al **Activar** aparece dentro de **Cargar una versión**. Si al activar no cambia el estado, abra esa sección.

Una versión **Incompleta** dice «Reenvía el mismo archivo para continuar»: cargue el mismo archivo con el mismo número.

Mensajes de la carga y la activación:

- «El archivo es demasiado grande.» <!-- error: aut.version.archivo_demasiado_grande -->
- «El número de versión debe ser mayor que el de la última versión activada.» <!-- error: aut.version.numero_no_valido -->
- «Ese número de versión ya existe con otro contenido. Use un número mayor.» <!-- error: aut.version.numero_con_otro_contenido -->
- «Ya hay otra versión pendiente. Espera a que termine, o actívala o descártala antes de cargar otra.» <!-- error: aut.version.pendiente -->
- «La carga se interrumpió. Vuelva a enviar el mismo archivo para continuar o descarte la versión.» <!-- error: aut.version.incompleta -->
- «La versión todavía se está cargando. Espere a que termine.» <!-- error: aut.version.en_proceso -->
- «La sustitución daría un ciclo: un número terminaría sustituyéndose a sí mismo.» <!-- error: aut.referencia.ciclo_de_sustitucion -->
- Si falta el número: «Escribe el número de la versión: un entero mayor que cero.»

### Campos y filtros

- **Paquete del catálogo:** archivo ZIP con un CSV por sección. La sección reglasNormalizacion todavía no se admite.
- **Número de versión:** número entero mayor que cero.
- Resultado de la carga: filas totales, procesadas y con error; tabla por sección con **Creados**, **Actualizados**, **Sin cambio** y **Retirados**; y tabla de errores con **Sección**, **Fila**, **Columna** y **Error**. La pantalla muestra los primeros errores; en **Detalle** están todos los guardados.
- Una carga grande muestra «Cargando en segundo plano» con el avance; puede quedarse y se actualiza sola.

### Atajos de teclado

**Enter** en un renglón: ver el detalle. **Esc:** cerrar el detalle o el cuadro.
