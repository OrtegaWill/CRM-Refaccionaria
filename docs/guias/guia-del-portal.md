# Guía del portal central

Para quien administra una organización desde el portal. Describe lo que el portal hace hoy, pantalla por pantalla.
Lo que todavía no existe está al final, en «Lo que todavía no hace el portal».

Los textos entre comillas son los que verás en pantalla. Los nombres de personas, correos y sucursales de los ejemplos
son inventados.

## 1. Qué es el portal y quién entra

El portal es la aplicación web del servidor central. Desde él se administran las empresas y sucursales de una
organización, se enlazan sucursales, se dan de alta y se controlan las PCs, se revisa lo que no llegó bien de las
sucursales y se publican precios y catálogo hacia ellas. No sustituye al sistema del mostrador: cada sucursal sigue
vendiendo con su propio servidor aunque no haya conexión con el central.

Quién entra (SPEC-SYN-003 §4):

| Persona | Qué ve | Qué hace |
|---|---|---|
| Dueño o administrador de la organización | Todas sus empresas | Todo lo de su organización |
| Administrador de empresa | Su empresa | Es el único rol que hoy trae los permisos de sincronización del portal: administrar PCs, administrar el enlace y las órdenes, resolver la cola de revisión, publicar versiones y consultar el estado de las sucursales |
| Dirección (consulta) | Lo de su alcance | Hoy no trae ningún permiso de sincronización del portal |
| Gerente de sucursal | Su sucursal | Hoy no administra PCs desde el portal. Trae el permiso de abrir y cerrar la emergencia de su sucursal |
| Contador externo | Lo fiscal y las ventas de una empresa | Es un rol de la especificación; hoy no existe como rol semilla ni trae permisos del portal |

Un cajero o un vendedor no tiene acceso al portal si nadie se lo da de forma expresa.

Cómo se decide qué puedes hacer:

- **El servidor decide.** El portal ofrece las acciones y el servidor acepta o rechaza según tu rol y tu alcance. Por eso
  puedes ver un botón y recibir «No tienes permiso para esta acción. Pídelo al administrador.».
- **Una lista sin permiso nunca se ve vacía.** Si no puedes ver una lista, el portal lo dice: «No tienes permiso para
  ver esta lista. Pídelo al administrador.».
- Esta guía indica, para cada acción, qué pantalla la ofrece y si pide repetir el segundo factor. El nombre exacto de
  cada permiso lo define el servidor y no se repite aquí.

### 1.1 El menú

El marco del portal muestra un menú con estas entradas, en este orden: Empresas, Sucursales, Política de precios,
Estado de las sucursales, Cola de revisión, Altas urgentes, PCs y órdenes, Emergencia, Versiones, Invitar
administrador, Mis sesiones y Códigos de recuperación.

Cada pantalla de sesión completa tiene su propia dirección (por ejemplo `empresas` o `pcs-y-ordenes`, relativa al lugar
donde esté montado el portal). Si abres una dirección sin la sesión que pide, el portal te lleva a la pantalla que
corresponde: sin sesión, a «Entrar al portal»; con solo la contraseña, a «Segundo factor».

### 1.2 El segundo factor repetido

Algunas acciones piden repetir el segundo factor aunque la sesión esté abierta. Al intentarlas, el portal abre un
formulario titulado «Repite tu segundo factor para continuar» y deja la pantalla inerte detrás. Escribes el código y la
acción se reintenta una sola vez. Con Escape cancelas y la acción **no** se hace; el portal te lo dice con un mensaje
propio de cada acción (se citan en cada sección).

Si el servidor lo pide y no lo repites, el mensaje general es «Esta acción pide repetir tu segundo factor.».

Acciones que lo piden en el portal de hoy:

| Acción | Sección |
|---|---|
| Revocar el enlace de una sucursal | 5 |
| Invitar a un administrador | 14 |
| Dar de alta una PC (generar código) y generar otro código | 7.2 y 7.3 |
| Revocar una PC | 7.5 |
| Reactivar una PC | 7.6 |
| Abrir una emergencia | 11 |
| Pedir el cierre de una emergencia | 11 |
| Dar de alta o cambiar una credencial de emergencia | 11 |
| Publicar una versión | 12 |
| Restaurar una versión | 13 |

Acciones que **no** lo piden: suspender una PC, renombrar una PC, asignar caja, ver el historial de una PC, suspender el
enlace de una sucursal, generar el código de enlace, reintentar o descartar en la cola de revisión, guardar una política
de precios, dar de baja una credencial de emergencia, crear o editar empresas y sucursales.

## 2. Aceptar la invitación (`invitacion`)

Una persona nueva entra al portal con una invitación que le envía otro administrador (sección 14). La invitación es un
código que se muestra una sola vez a quien invita.

Dónde: pantalla «Aceptar invitación». También se llega desde «Entrar al portal» con el enlace «Tengo un código de
invitación».

Qué escribes: «Código de invitación», «Nombre» y «Contraseña».

Qué pasa al aceptar:

1. Se crea la cuenta y aparece «Cuenta creada», con tu correo.
2. El portal muestra **una sola vez** el secreto del segundo factor y un enlace «Abrir en la aplicación de códigos».
   El aviso dice: «Agrega este secreto a tu aplicación de códigos ahora. Al salir de esta pantalla ya no se podrá ver.».
3. Con «Ya lo agregué: entrar» pasas a la pantalla de entrada.

No hay código QR: agrega el secreto a mano o abre el enlace en la aplicación de códigos. El secreto no queda guardado
en el navegador.

Permiso: ninguno (todavía no tienes sesión). Segundo factor repetido: no.

Mensajes que puedes ver:

- «Escribe o pega el código de invitación.», «Escribe tu nombre.» y «Escribe una contraseña.» (campos vacíos).
- «La invitación no existe, ya se usó o venció. Pide una nueva.»
- «La contraseña o los datos no cumplen la política del portal.» y, según la regla que falle: «La contraseña no tiene
  el largo que pide el portal.», «Esa contraseña es muy común o apareció en filtraciones. Elige otra.» o «La
  contraseña no puede contener tu correo.»
- «Demasiados intentos. Espera antes de volver a intentar.» (con el tiempo de espera cuando el servidor lo indica:
  «Demasiados intentos. Podrás intentar de nuevo en N s.»).
- «El portal no está configurado. Avisa al administrador.»

La contraseña del portal es distinta de la del mostrador. El largo mínimo lo fija el servidor; el portal no lo copia.

## 3. Entrar, segundo factor y recuperación

### 3.1 Entrar (`entrar`)

Pantalla «Entrar al portal»: «Correo» y «Contraseña», botón «Entrar». Si ya tienes una invitación, el enlace «Tengo un
código de invitación» lleva a la sección 2.

Permiso: ninguno. Segundo factor repetido: no (entrar solo pasa la contraseña; el segundo factor es el paso siguiente).

Mensajes:

- «Escribe tu correo.» y «Escribe tu contraseña.» (campos vacíos).
- «Correo o contraseña no válidos.» La respuesta es igual exista o no el correo.
- «Demasiados intentos. Espera antes de volver a intentar.» El botón queda deshabilitado durante la espera. La cuenta
  no se bloquea para siempre por intentos ajenos.
- «Tu sesión del portal terminó. Vuelve a entrar.» y «La sesión de esta pestaña ya no es válida. Vuelve a entrar.»
  cuando la sesión venció o la marca de la pestaña ya no sirve. La primera visita no muestra ningún aviso.
- «No hay conexión con el portal. Revisa tu red e inténtalo de nuevo.» y «El portal no pudo responder. Inténtalo de
  nuevo en un momento.»

### 3.2 Segundo factor (`segundo-factor`)

Tras la contraseña, el portal pide el segundo factor. Es obligatorio para todos. Escribes el código de «tu aplicación de
códigos» y pulsas «Confirmar».

Si perdiste la aplicación, el botón «Usar un código de recuperación» cambia el campo a «Código de recuperación»; con
«Usar la aplicación de códigos» regresas. Cada código de la aplicación y cada código de recuperación sirve **una sola
vez**.

Esta pantalla solo se ve con la contraseña ya pasada. Con la sesión completa te manda a «Mis sesiones».

Mensajes:

- «Escribe el código.»
- «El código no es válido o ya se usó.»
- «Falta confirmar tu segundo factor.»
- «Demasiados intentos. Espera antes de volver a intentar.»

### 3.3 Códigos de recuperación (`codigos`)

Pantalla «Códigos de recuperación». El botón «Generar códigos nuevos» produce un juego nuevo. Se muestra «Se muestran una
sola vez»: «Guárdalos en un lugar seguro. Cada uno sirve una vez si pierdes tu aplicación de códigos.» Al generar uno
nuevo, **los anteriores dejan de servir**. «Ya los guardé» los borra de la pantalla y no hay forma de volver a verlos.

Permiso: el de tu propia cuenta. Segundo factor repetido: no.

### 3.4 Mis sesiones (`sesiones`)

Pantalla «Mis sesiones». Lista las sesiones abiertas de tu cuenta con «Abierta … · último uso …»; la tuya lleva la
insignia «Esta sesión». Cada una tiene el botón «Cerrar» (el nombre accesible dice «Cerrar la sesión abierta» con la
fecha). Sirve para cerrar una sesión que dejaste abierta en otro equipo.

Estados vacíos y errores: «No hay sesiones abiertas» (con «Actualizar») y «No se pudieron cargar las sesiones» (con
«Reintentar»).

Permiso: el de tu propia cuenta. Segundo factor repetido: no.

### 3.5 Si pierdes el segundo factor

Sin código de recuperación, hoy no hay recuperación desde la pantalla: pide ayuda a otro administrador de tu
organización. Ver «Lo que todavía no hace el portal».

## 4. Empresas (`empresas`)

Pantalla «Empresas»: lista las empresas de tu alcance y permite crear y editar.

- «Nueva empresa» abre el formulario con: «Razón social», «Identificador fiscal», «Moneda» (código de tres letras),
  «Zona horaria» (Región/Ciudad) y una casilla de activa. Se guarda con «Guardar».
- Para editar, eliges la empresa en la lista y cambias lo que haga falta.

Permiso: lo decide el servidor al guardar; sin permiso de lista, el portal lo dice. Segundo factor repetido: no.

Mensajes:

- «Escribe la razón social.», «Escribe el identificador fiscal.», «Escribe la moneda (código de tres letras).» y
  «Escribe la zona horaria (Región/Ciudad).»
- «Ya hay una empresa con ese identificador fiscal.»
- «Otra persona cambió esto mientras lo editabas. Se cargó la versión nueva; tus datos siguen escritos: revísalos y
  guarda otra vez.» Si ocurre, revisa lo que escribiste y guarda de nuevo.
- «Ya no existe o no está a tu alcance. Actualiza la lista.»
- «No hay empresas a tu alcance» y «No se pudieron cargar las empresas».

## 5. Sucursales y enlace (`sucursales`)

Pantalla «Sucursales». Filtra por empresa; cada fila muestra código, nombre, empresa y zona horaria efectiva.

Crear y editar:

- «Nueva sucursal» pide: «Empresa de la sucursal», «Código», «Nombre» y «Zona horaria (vacía: la de la empresa)».
- Mensajes de captura: «Elige la empresa de la sucursal.», «Escribe el código de la sucursal.» y «Escribe el nombre
  de la sucursal.»
- «Ya hay una sucursal con ese código en la empresa.»
- El conflicto de edición («Otra persona cambió esto…») se maneja igual que en empresas.

Enlazar una sucursal con el central (acciones por fila):

| Botón | Qué hace |
|---|---|
| «Código: adoptar» | Genera un código de enlace para una sucursal que **ya opera** y se adopta en el central |
| «Código: nueva» | Genera un código de enlace para una sucursal **nueva** |
| «Suspender enlace» | Suspende el enlace de la sucursal con el central |
| «Revocar enlace» | Corta el enlace; para volver a enlazar hará falta un código nuevo |

Reglas del código de enlace:

- Se muestra **una sola vez**, con su vencimiento («Vence …»), junto a «Entrégalo al instalador ahora; al salir de
  esta pantalla ya no se podrá ver.». «Ya lo entregué» lo borra.
- No se guarda en el navegador ni en la dirección.
- Si el modo no es válido: «El modo del código de enlace no es válido.»
- Si el enlace no está en un estado que permita la acción: «El enlace no está en un estado que permita esa acción.»

Suspender: el aviso es «Se suspendió el enlace de …». No pide segundo factor.

Revocar:

1. El portal pide confirmación en pantalla: «¿Revocar el enlace de …?», con «Sí, revocar».
2. Luego pide repetir el segundo factor.
3. Si lo cancelas: «No se revocó el enlace: no se repitió el segundo factor.» No se revoca ni se da por hecho.
4. Si se revocó: «Se revocó el enlace de ….»

Permiso: lo decide el servidor en cada acción. Segundo factor repetido: solo al revocar.

En la versión actual el portal no muestra el estado del enlace: las tres acciones aparecen siempre y, si no aplican, el
servidor responde con el error de arriba.

## 6. Estado de las sucursales (`estado`)

Pantalla «Estado de las sucursales». Una tarjeta por sucursal con su insignia de estado, una sugerencia y los datos
informados. «Actualizar» vuelve a consultar; **no hay refresco automático**. Las sucursales con problema se listan primero.

Estados y qué hacer (SPEC-SYN-003 §7.5):

| Estado | Qué significa | Qué hacer (texto del portal) |
|---|---|---|
| «Al día» | Llamó hace poco y no hay atraso | Nada |
| «Sin conexión» | No llama desde hace más del tiempo configurado | «Revisar internet o el servidor. La sucursal puede estar vendiendo con normalidad.» |
| «Atrasada» | Llama, pero lo aplicado va detrás de lo generado más de lo permitido | «Esperar o revisar la velocidad.» |
| «Con error» | Hay un hueco, una operación en revisión, versión rechazada, reloj mal o servidor duplicado | «Abrir el detalle.» (la cola de revisión, sección 8, es el siguiente paso) |
| «Actualización necesaria» | Su aplicación ya no alcanza la versión mínima | «Actualizar con el instalador.» |
| «Sin enlazar» | La sucursal existe pero no tiene enlace con el central | Sin sugerencia: genera un código de enlace (sección 5) |

Datos por sucursal: «Última llamada», «Versión», «Pendientes», «Disco», «Último respaldo», «Desfase del reloj» (con
«(reloj mal)» si se marcó), «Alerta» y «Revisiones abiertas». Lo que la sucursal no informó se muestra como dato
faltante, no como cero.

Estados vacíos y errores: «No hay sucursales a tu alcance», «No se pudieron cargar los estados» (con «Reintentar»).

Permiso: el de consultar el estado de sucursales. Segundo factor repetido: no.

## 7. PCs y órdenes (`pcs-y-ordenes`)

Pantalla «PCs y órdenes». Eliges una sucursal («Elige una sucursal») y ves sus PCs y las órdenes que el central le
mandó.

Importante: desde el portal no se cambia la PC directamente. Cada acción crea una **orden** para la sucursal, y la
sucursal la ejecuta **cuando se conecte**. Por eso, tras la mayoría de las acciones verás: «Queda pendiente de que la
sucursal se conecte.»

Arriba aparecen los totales por estado: Activas, Pendientes, Suspendidas y Revocadas. Estados de una PC: «Pendiente de
activar», «Activa», «Suspendida» y «Revocada».

La tabla de PCs tiene las columnas Nombre, Tipo, Estado, Caja, Activación («Sin activar» si aún no) y Acciones.
Tipos de PC: Caja, Mostrador, Almacén, Administración y Taller. Si la sucursal no tiene PCs: «La sucursal no tiene PCs
registradas.»

### 7.1 Permisos

Todas las acciones sobre PCs (suspender, revocar, reactivar, dar de alta, generar otro código, renombrar, asignar caja y
ver el historial) piden el mismo permiso, «administrar PCs», que hoy trae el administrador de empresa. El portal no
distingue «solo suspender» para el gerente de sucursal: esa diferencia está decidida, pero el servidor aún no la aplica.
Cada sección del portal responde por separado: si una sección no te deja, ves el aviso de falta de permiso
solo en esa sección.

### 7.2 Dar de alta una PC

Botón «Alta de PC» (sobre la tabla de la sucursal elegida). El diálogo pide «Nombre (1 a 100 caracteres)» y «Tipo». Con
«Generar código» el portal pide repetir el segundo factor y genera un **código de activación que vale 15 minutos**.

- Antes de generar, el portal revisa si la sucursal está conectada. Si está «Sin conexión» o no se pudo saber, avisa con
  la hora en que vencerá el código y te deja continuar: «No se pudo saber si la sucursal está conectada: el código
  podría vencer antes de que se conecte.»
- El código aparece en un diálogo «Código de alta de la PC …», con cuenta atrás. «Se muestra una sola vez. Anótalo
  ahora: al cerrar ya no se puede volver a ver.» Se cierra con «Ya lo anoté, cerrar» o con Escape.
- Al cerrar, el aviso es que la PC **queda por crear**, nunca que ya está creada: «La PC queda por crear hasta que la
  sucursal se conecte y se active con el código.» La fila aparece en «Por crear».
- En la PC se escribe el código en la activación de la PC (ver la guía de configuración inicial de la sucursal).

Mensajes:

- «Escribe el nombre de la PC, de 1 a 100 caracteres.» y «Elige el tipo de la PC.»
- «Ya hay una PC con ese nombre en la sucursal (o un alta pendiente).»
- «Elige un tipo de PC de la lista.» y «Revisa el nombre y el tipo de la PC.»
- «Esta alta ya se había generado y su código no se puede volver a mostrar. Genera otro código.»
- «La sucursal rechazó el alta: ya tiene todas las PCs de su licencia.»
- «La sucursal rechazó el código por repetido. Genera otro código.»
- «No se generó el código: no se repitió el segundo factor.»
- «El código ya venció. Genera otro código.»

### 7.3 Generar otro código

Si el código venció o no lo anotaste, la PC pendiente (o la alta vencida en «Por crear») tiene «Generar otro código».
Pide repetir el segundo factor. El anterior deja de servir. Si la PC ya no está en un estado que lo permita: «La PC ya
no está en un estado que permita generar un código.»

### 7.4 Suspender una PC

Botón «Suspender» en la fila. **No pide segundo factor.** Crea una orden que se ejecuta al conectarse la sucursal:
«Queda pendiente de que la sucursal se conecte.» La orden aparece en «Órdenes».

### 7.5 Revocar una PC

Botón «Revocar» (rojo). El portal pregunta «¿Revocar la PC …?» y explica: la PC deja de operar en cuanto la sucursal se
conecte y **no se puede volver a activar**. Con «Sí, revocar» pide repetir el segundo factor. «No revocar» cancela.

- Si cancelas el factor: «No se revocó la PC: no se repitió el segundo factor.»

### 7.6 Reactivar una PC

Solo para PCs suspendidas. Diálogo «¿Reactivar la PC …?». Pide repetir el segundo factor. Si no lo repites: «No se
reactivó la PC: no se repitió el segundo factor.»

### 7.7 Renombrar una PC

Disponible en PCs pendientes, activas y suspendidas. Diálogo «Renombrar la PC …». **No pide segundo factor.**

- «Escribe un nombre de 1 a 100 caracteres.»
- «Ya hay otra PC con ese nombre en la sucursal.»

### 7.8 Asignar caja a una PC

Disponible en PCs activas. Diálogo «Asignar caja a la PC …». **No pide segundo factor.** Solo se ofrecen cajas activas,
sin turno abierto y sin otra PC asignada (o la que ya es de esa PC). Para dejar la PC sin caja se elige «sin caja».

Mensajes:

- «No se puede cambiar la caja: tiene un turno abierto. Ciérralo primero.» y «La caja tiene un turno abierto: ciérralo
  antes de cambiarla.»
- «Esa caja ya tiene otra PC asignada.» y «La caja está inactiva.»
- «No se pudieron leer las cajas de la sucursal. Actualiza la lista.»

### 7.9 Historial de una PC

Botón «Historial» en la fila. Abre un panel en la misma pantalla con los accesos de esa PC, lo más reciente arriba.
«Cargar más» trae más mientras haya; «Cerrar historial» lo cierra. El usuario se muestra con un identificador corto.
**No pide segundo factor.** Sin permiso se avisa; nunca se muestra una lista vacía en su lugar.

### 7.10 Mensajes comunes de las acciones de PC

- «La PC no está en un estado que permita esa acción. Actualiza la lista.»
- «La licencia ya no permite activar más PCs.»
- «La sucursal no reconoció esa PC en su lista.»
- «No se confirmó si se hizo. Revisa la lista antes de repetir la acción.» (red caída o error del servidor: no se
  sabe si la orden se creó; revisa «Órdenes» antes de repetir).

### 7.11 Órdenes

La sección «Órdenes» lista lo que el central pidió a la sucursal. Columnas: Tipo, Sucursal, Estado, Creada, Vence,
Entregada, Detalle y Acciones. Se puede filtrar por estado. Si no hay: «No hay órdenes con ese filtro.»

Ver y cancelar órdenes pide otro permiso, «administrar el enlace de las sucursales» (el mismo de la sección 5). Hoy solo
lo trae el administrador de empresa, de modo que quien tenga el permiso de PCs pero no este no verá las órdenes.

Tipos: Suspender PC, Revocar PC, Suspender la venta, Reanudar la venta, Dar de alta una PC, Renombrar PC, Reactivar PC,
Asignar caja a una PC.

Estados: «Pendiente», «Ejecutada», «Rechazada», «Vencida» y «Cancelada».

«Cancelar» aparece siempre en la fila; el servidor decide si procede. Solo se cancela una orden pendiente, vigente y que
la sucursal aún no recibió. Si no: «Esa orden ya no se puede cancelar: solo una pendiente, vigente y que la sucursal
aún no recibió. La de suspender la venta no se cancela.» Si el filtro de estado no es válido: «El estado elegido para
filtrar no es válido.»

Una orden rechazada trae en Detalle la razón que dio la sucursal, traducida con los mismos mensajes de la sección 7.10.

## 8. Cola de revisión (`revisiones`)

Pantalla «Cola de revisión». Lista las operaciones de las sucursales que el central no pudo aplicar solas. Filtros:
«Sucursal» y «Motivo». El servidor corta la lista en 500 elementos. Si no hay: «No hay operaciones en la cola».

Motivos:

| Motivo | Significado |
|---|---|
| «Falta un dato anterior» | Falta una operación previa |
| «Detrás de otra operación detenida» | Espera a otra que está detenida |
| «Venció la espera» | Esperó más de lo permitido |
| «Es de otra empresa» | No pertenece a la empresa de la sucursal |
| «Error al aplicar» | Falló al aplicarse en el central |
| «Versión incompatible» | La versión de quien la mandó no es compatible |
| «El central no sabe aplicarla» | El central no tiene cómo aplicar ese tipo |

Estados: «En espera», «En revisión» y «Cerrada».

Acciones por fila (ambas piden una nota):

- **Reintentar**: «Nota del reintento»; confirma con «Confirmar reintento». Si funciona: «La operación se aplicó.» Un
  reintento que el servidor acepta pero deja la revisión abierta **no** se da por bueno.
- **Descartar**: «Nota del descarte»; confirma con «Confirmar descarte». Resultado: «La operación se descartó.»
  «Descartar» se ofrece siempre; decide el servidor.

La nota es obligatoria y de 500 caracteres como máximo: «Escribe una nota que explique la decisión.» y «La nota admite
500 caracteres como máximo.» Los rechazos del servidor sobre la revisión se muestran con el texto del servidor.

Permiso: lo decide el servidor. Segundo factor repetido: no. Si el nombre de la sucursal no está disponible por falta de
permiso de estado, se muestra su identificador.

## 9. Altas urgentes (`altas-urgentes`)

Pantalla «Altas urgentes»: solo lectura. Son altas de catálogo que una sucursal hizo en una urgencia y que quedan para
revisión central. Filtros: «Empresa», «Sucursal» y «Motivo» (hoy solo «Código repetido»). Cambiar un filtro vuelve a la
página 1. Cada alta muestra código y nombre; «Ver detalle» abre un panel con lo que choca («Choca con»); «Cerrar
detalle» lo cierra. El costo de referencia solo aparece si el servidor lo manda. Estados: «Por revisar», «Adoptada» y
«Unida».

Desde esta pantalla **no se puede** adoptar ni unir: es consulta.

Mensajes: «No hay altas urgentes por revisar», «No se pudieron cargar las altas urgentes» (con «Consultar de nuevo») y
«Ya no existe o no está a su alcance.» si el detalle ya no existe.

Permiso: lo decide el servidor (sin permiso se dice, no se muestra una lista vacía). Segundo factor repetido: no.

## 10. Política de precios (`politica-de-precios`)

Pantalla «Política de precios». Un aviso fijo lo resume: «Los cambios quedan en el borrador; llegan a las sucursales
cuando se publique una versión». Es decir, guardar aquí **no** cambia precios en las sucursales; hay que publicar
(sección 12).

Filtro «Empresa». Dos pestañas: «Política» y «Precios de sucursal».

### 10.1 Pestaña «Política»

Tabla «Políticas por lista y categoría» con: Lista, Categoría, Mínimo, Máximo, Estado, Vigente desde y Acción. La
política fija entre qué porcentajes puede variar el precio de una sucursal respecto al de la empresa. Si una categoría
tiene su propia política, **gana la de la categoría** sobre la de la lista.

- Filtro «Lista de precios».
- «Nueva política» y, por fila, «Cambiar» abren el formulario: «Lista de precios», «Categoría» (o «Toda la lista»),
  «Variación mínima (%)», «Variación máxima (%)», «Activa» y «Vigente desde (AAAA-MM-DD HH:mm; vacío: de inmediato)».
- «Guardar en el borrador» guarda. Si no hay certeza de que se guardó, el botón pasa a «Reintentar el mismo envío».
- Éxito: «La política quedó guardada en el borrador.»

Mensajes:

- «Elige la lista.», «Escribe el porcentaje: no hay valor por omisión.»
- «Escribe un porcentaje con punto decimal y hasta cuatro decimales (puede ser negativo).»
- «La variación mínima no baja de -100 %.» y «La variación mínima no puede pasar de la máxima.»
- «Usa AAAA-MM-DD o AAAA-MM-DD HH:mm.»
- «No hay cambios que guardar.»
- «No se confirmó si la política quedó guardada. Revisa la lista antes de repetir el cambio.»
- Sin permiso de cambio: «No tienes permiso para cambiar la política de precios: la vista queda en solo lectura.» y no
  aparecen «Nueva política» ni «Cambiar».
- «No hay políticas de precio de sucursal» y «No se pudieron cargar las políticas».

### 10.2 Pestaña «Precios de sucursal»

Se elige la sucursal (obligatoria; «Elige una sucursal para ver sus precios.»). Lista los precios propios que la sucursal
tiene registrados y la fecha en que el central los conoció. La casilla «Solo fuera de política (según el borrador)»
filtra los que no cumplen la política, con el motivo: «Sin política de la empresa para esta lista», «Sin precio de la
empresa del que sacar el rango» o «Fuera del rango de la política», junto con el precio de la empresa.

Vacíos: «La sucursal no tiene precios propios conocidos» y «No hay precios fuera de política».

Permiso: lo decide el servidor; el gerente de sucursal solo consulta. Segundo factor repetido: **no** en el portal de hoy,
porque guardar solo cambia el borrador. Repetirlo ocurre al publicar.

## 11. Emergencia (`emergencia`)

Pantalla «Emergencia». Tiene dos pestañas: «Emergencias» y «Credenciales». Es lo construido hasta hoy; los pasos de
conciliación todavía no están disponibles («Los pasos de la conciliación aún no están disponibles.»).

### 11.1 Pestaña «Emergencias»

Tabla «Sucursales» con el estado de emergencia de cada una: «Normal», «En emergencia», «Conciliando» y «Cerrada»,
más últimos latidos («Sin latido» si no hay) y la suspensión pendiente («Sin suspensión» o «Suspensión pendiente de que
la sucursal se conecte»). «Actualizar» recarga.

**Abrir emergencia** («Abrir emergencia en …»):

1. Escribes el «Motivo (obligatorio)», de hasta 500 caracteres.
2. El portal advierte: «La sucursal dejará de vender en cuanto se conecte; solo se podrá vender de contado desde las PCs
   autorizadas.»
3. «Abrir emergencia» pide repetir el segundo factor. «No abrir» cancela.

Mensajes: «Escribe el motivo de la emergencia.», «El motivo admite 500 caracteres como máximo.», «No se abrió la
emergencia: no se repitió el segundo factor.», «La sucursal se conectó hace poco; revise su servidor antes de abrir.»,
«Falta capturar los minutos sin conexión para permitir la emergencia.» y «Ya hay una emergencia abierta. Se actualizó la
lista.»

**Pedir cierre**: «Sí, pedir cierre» (el «Motivo (opcional)» puede ir vacío); «No pedir cierre» cancela. Pide repetir el
segundo factor. Advierte que no se puede deshacer. Mensajes: «No se pidió el cierre de la emergencia: no se repitió el
segundo factor.» y «La emergencia no está en un estado que permita esa acción. Se actualizó la lista.»

**Ver detalle**: «Detalle de la emergencia», con los pasos de la conciliación cuando estén disponibles; «Cerrar detalle».

### 11.2 Pestaña «Credenciales»

«Credenciales de emergencia» de una sucursal («Sucursal»): se dan de alta, cambian o dan de baja las credenciales con las
que se podrá vender en emergencia. Estados: «Activa» y «De baja».

- «Dar de alta o cambiar» (en una credencial existente) y «Dar de alta a otro usuario» (se escribe su identificador: el
  portal aún no tiene lista de usuarios): «Guardar credencial» pide repetir el segundo factor. La contraseña solo
  existe en el diálogo y nunca se muestra después.
- «Dar de baja»: **no** pide segundo factor.
- Mensajes: «Escribe la contraseña de emergencia.», «Escribe el identificador del usuario.» y «No se guardó la
  credencial: no se repitió el segundo factor.»

Permiso: lo decide el servidor. Esta función se apoya en SPEC-SYN-005 en lo ya construido; lo no construido está en la
última sección.

## 12. Versiones: ver y publicar (`versiones`)

Pantalla «Versiones». Reúne tres cosas: las versiones publicadas, «Qué cambia» el borrador y «Publicar el borrador».

Filtros: «Empresa» (por omisión «Según tu sesión») y «Ámbito» (Empresa o Automotriz). «Actualizar» recarga.

### 12.1 Versiones publicadas

Cada versión muestra número, fecha («Publicada»), «Nota», «Tamaño» en bytes y, si se restauró, «Restaurada de». Página de
25 con «Anterior» y «Siguiente». Si no hay: «Todavía no hay versiones publicadas».

«Ver sucursales» abre el panel «Sucursales de la versión N» con el estado de esa versión en cada sucursal:

| Estado | Texto |
|---|---|
| Activa | «Activa» |
| Rechazada | «Rechazada: » y el motivo |
| En espera | «Esperando confirmación en la sucursal» |
| Sin noticias | «Sin noticias» |

«En espera» significa que la sucursal aún no confirmó que aplicó esa versión (por ejemplo, porque no se ha conectado).
No es un error: espera a la conexión de la sucursal. «Cerrar sucursales» cierra el panel.

### 12.2 Qué cambia

Compara el borrador contra la última versión: «Contra la versión N, publicada …» o «Primera publicación.». Muestra por
sección cuántas altas, cambios y bajas hay (la sección «Catálogo comercial» trae el detalle: «Precios que cambian: N %»,
«Conceptos nuevos», «Conceptos desactivados», «Precios» con el antes y el después, y «Políticas de precio»). El costo de
referencia solo se ve con el permiso correspondiente.

Si falta algo, aparece «Faltan datos para publicar» con la lista de faltantes; mientras existan, no se puede publicar.

La pantalla guarda una **huella del borrador** de lo que viste. Al publicar se manda esa huella: así se publica
exactamente lo que revisaste.

### 12.3 Publicar el borrador

Sección «Publicar el borrador».

1. Escribe la «Nota de la versión (obligatoria)», hasta 500 caracteres. Hay contador.
2. «Publicar» abre «¿Publicar a todas las sucursales?» con un resumen («Contra la versión N, X precios cambian (P %).»).
3. «Sí, publicar» pide repetir el segundo factor. «No publicar» cancela.
4. Éxito: «Versión N publicada.» Si ya estaba: «Ya estaba publicada como versión N.»

Qué bloquea el botón: «Para publicar hace falta ver primero qué cambia en el borrador.» (no hay huella) y «No se puede
publicar mientras falten datos.» (hay faltantes).

Mensajes:

- «Escribe una nota: es obligatoria.» y «La nota tiene más de 500 caracteres.»
- «El borrador cambió mientras lo revisabas; vuelve a ver las diferencias.» (alguien guardó otro cambio; se recargan las
  diferencias y se vuelve a empezar).
- «Faltan datos para publicar.»
- «El central no tiene clave para firmar versiones. Avisa al administrador.»
- «Revisa los datos.»
- «No tienes permiso para publicar versiones. Pídelo al administrador.»
- «No se publicó: no se repitió el segundo factor.»
- «No hubo respuesta: puede que sí haya quedado. Repite el mismo envío; si ya estaba, se te dirá.» El botón pasa a
  «Repetir el mismo envío». Es seguro repetirlo: la huella evita que se publique dos veces.
- Sin permiso para ver: «No tienes permiso para ver las versiones. Pídelo al administrador.» y «No tienes permiso para
  ver qué cambia. Pídelo al administrador.»

Qué ocurre después: la versión nueva se firma y queda disponible para todas las sucursales. Cada sucursal la aplica
cuando se conecta; mientras tanto aparece «Esperando confirmación en la sucursal». La existencia de la versión se ve en
«Versiones publicadas».

## 13. Restaurar una versión

En cada versión publicada, el botón «Restaurar» (se habilita cuando ya se cargó el ámbito y la empresa).

1. «¿Restaurar la versión N?» explica: «Restaurar publica de nuevo el contenido de esta versión con un número nuevo. No
   cambia el borrador: las diferencias siguientes mostrarán lo que se deshizo.»
2. Escribe la «Nota de la restauración (obligatoria)».
3. «Sí, restaurar» pide repetir el segundo factor. «No restaurar» cancela.
4. Éxito: «Versión N restaurada como versión M.» Si ya estaba: «Ya estaba publicada como versión M.»

Mensajes: «Escribe una nota: es obligatoria.», «No se restauró: no se repitió el segundo factor.» y los mismos errores de
servidor de la sección 12.3 (sin permiso, «Ya no existe o no está a tu alcance.», sin respuesta).

Restaurar no borra versiones ni toca el borrador: crea una versión nueva con el contenido de la elegida.

## 14. Invitar administradores (`invitar`)

Pantalla «Invitar administrador». Escribes el «Correo» de la persona y pulsas «Invitar». Pide repetir el segundo factor.

El portal muestra «Invitación creada» con el código **una sola vez**: «Se muestra una sola vez» y «Vence …». Entrégalo a
esa persona por un canal que uses normalmente; ella lo escribe en «Aceptar invitación» (sección 2). «Invitar a otra
persona» limpia la pantalla.

Mensajes:

- «Escribe el correo de la persona que invitas.»
- «No se envió la invitación: no se repitió el segundo factor.»
- Sin permiso: «No tienes permiso para esta acción. Pídelo al administrador.»

El portal **no envía correo**: el código se entrega a mano.

## 15. Lo que todavía no hace el portal

Para evitar sorpresas, esto no existe hoy en el portal:

- **Auditoría.** No hay una pantalla para consultar quién hizo qué. Lo único parecido es el historial de accesos de una
  PC (sección 7.9). La auditoría del portal se está construyendo aparte.
- **Suspender PCs solo para el gerente de sucursal.** Está decidido (DEC-283), pero el servidor aún no lo aplica: todas
  las acciones sobre PCs piden el mismo permiso.
- **Existencia en red.** No hay consulta de existencias entre sucursales. Se está construyendo aparte.
- **Tableros y reportes.** No hay tableros ni exportaciones.
- **Acceso de soporte.** El portal no tiene un flujo para autorizar a soporte a entrar a los datos de una organización.
- **Recuperación por correo.** Si pierdes la contraseña o todos tus códigos, no hay «Olvidé mi contraseña». La
  recuperación se pide a otro administrador de tu organización.
- **Llave de acceso (WebAuthn).** El segundo factor es solo la aplicación de códigos (más los códigos de recuperación).
- **Código QR.** El secreto del segundo factor se agrega a mano o con el enlace.
- **Emisión de licencias.** El portal no emite ni administra licencias; solo avisa cuando una alta choca con el límite.
- **Estado del enlace de una sucursal.** Las acciones de enlace se ofrecen siempre y el servidor decide si proceden.
- **Lista de usuarios.** Para dar de alta la credencial de emergencia de otro usuario hay que escribir su
  identificador.
- **Adoptar o unir altas urgentes.** La pantalla es solo de consulta.
- **Pasos de conciliación de una emergencia.** El portal avisa que aún no están disponibles.
- **Aviso fuera del portal** (correo u otro canal) cuando una sucursal cae.

## 16. Resumen rápido de acciones

| Quiero… | Voy a | Segundo factor |
|---|---|---|
| Entrar | `entrar` y `segundo-factor` | Parte de la entrada |
| Aceptar mi invitación | `invitacion` | No |
| Ver o cerrar mis sesiones | `sesiones` | No |
| Generar códigos de recuperación | `codigos` | No |
| Crear o editar una empresa | `empresas` | No |
| Crear o editar una sucursal | `sucursales` | No |
| Generar un código de enlace | `sucursales` | No |
| Suspender el enlace de una sucursal | `sucursales` | No |
| Revocar el enlace de una sucursal | `sucursales` | Sí |
| Ver cómo están las sucursales | `estado` | No |
| Dar de alta una PC | `pcs-y-ordenes` | Sí |
| Generar otro código de alta | `pcs-y-ordenes` | Sí |
| Suspender una PC | `pcs-y-ordenes` | No |
| Revocar una PC | `pcs-y-ordenes` | Sí |
| Reactivar una PC | `pcs-y-ordenes` | Sí |
| Renombrar una PC o asignar caja | `pcs-y-ordenes` | No |
| Ver el historial de una PC | `pcs-y-ordenes` | No |
| Cancelar una orden pendiente | `pcs-y-ordenes` | No |
| Reintentar o descartar en la cola | `revisiones` | No |
| Consultar altas urgentes | `altas-urgentes` | No |
| Cambiar la política de precios (borrador) | `politica-de-precios` | No |
| Publicar el borrador | `versiones` | Sí |
| Restaurar una versión | `versiones` | Sí |
| Abrir o pedir cierre de una emergencia | `emergencia` | Sí |
| Alta o cambio de credencial de emergencia | `emergencia` | Sí |
| Baja de credencial de emergencia | `emergencia` | No |
| Invitar a un administrador | `invitar` | Sí |
