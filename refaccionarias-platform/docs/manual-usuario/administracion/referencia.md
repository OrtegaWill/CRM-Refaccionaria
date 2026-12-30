# Referencia de pantallas de Administración

Ruta de entrada: menú **Administración** (`/administracion`). **Usuarios**, **PCs**, **Autorizaciones** y **Bitácora** son pestañas; las demás opciones están en **Más opciones**. Solo se muestran las que su permiso permite. Si no tiene ninguna, verá «No tiene subsecciones de administración disponibles».

Quien puede editar parámetros ve, cuando algo falta, el aviso **Falta para poder vender** con un enlace para corregirlo.

En las listas, **Ver 50 filas** cambia cuántas filas se muestran. Con el teclado: flechas, **Inicio**, **Fin**, **Re Pág** y **Av Pág** recorren la tabla; **Enter** (o doble clic) abre la fila en las pantallas que permiten abrirla. **Esc** cierra un cuadro.

Las confirmaciones tienen **Cancelar** y el botón de la acción. En algunas debe escribir un texto para que el botón se active.

## Usuarios

Dirección: `/administracion/usuarios`. Columnas: **Nombre**, **Acceso**, **Estado** y **Acciones**. Arriba aparecen indicadores de usuarios activos, PCs autorizadas y autorizaciones pendientes, según sus permisos.

![Lista de usuarios con su estado](imagenes/01-usuarios.png)

| Botón u opción                                           | Qué hace                                | Cuándo se usa                | Permiso                                                                                   | Si falla                                            |
| -------------------------------------------------------- | --------------------------------------- | ---------------------------- | ----------------------------------------------------------------------------------------- | --------------------------------------------------- |
| **Nuevo usuario** (**Alt N**)                            | Abre el alta                            | Al entrar una persona nueva  | Administrar usuarios y sus asignaciones de rol <!-- permiso: core.usuario.administrar --> | «Ya existe un usuario con ese nombre de acceso.»    |
| **Buscar por nombre o acceso** (**Alt B**)               | Busca solo en la página que está viendo | Para encontrar a alguien     | El mismo                                                                                  | Verá «Ningún usuario coincide» y **Quitar filtros** |
| **Todos**, **Activos**, **Bloqueados**, **Desactivados** | Filtra por estado                       | Para revisar cuentas         | El mismo                                                                                  | **Reintentar**                                      |
| **Abrir**                                                | Abre la ficha del usuario               | Para cambiar datos o accesos | El mismo                                                                                  | «No existe o no tiene acceso.»                      |
| **Primero**, **Anterior**, **Siguiente**, **Último**     | Cambia de página                        | Listas largas                | El mismo                                                                                  | **Reintentar**                                      |

### Cuadro Nuevo usuario

- **Nombre** (obligatorio): «Escriba el nombre de la persona.»
- **Nombre de acceso** (obligatorio): «Escriba el nombre de acceso.»
- **Crear usuario** y **Cancelar**. Si cierra mientras se guarda, el sistema pregunta: el usuario puede quedar creado, así que revise la lista antes de repetirlo.
- Al terminar, **Contraseña temporal** con **Copiar** y **Listo**. Si no se puede copiar: «No se pudo copiar de forma automática: selecciónela y cópiela a mano.»

![Cuadro de nuevo usuario](imagenes/02-usuario-nuevo.png)

### Ficha del usuario

| Botón u opción                      | Qué hace                                                               | Cuándo se usa                       | Permiso                                                                                                                                                         | Si falla                                                                                              |
| ----------------------------------- | ---------------------------------------------------------------------- | ----------------------------------- | --------------------------------------------------------------------------------------------------------------------------------------------------------------- | ----------------------------------------------------------------------------------------------------- |
| **Guardar nombre**                  | Cambia el nombre                                                       | Para corregirlo                     | Administrar usuarios y sus asignaciones de rol <!-- permiso: core.usuario.administrar -->                                                                       | Si otra persona lo cambió, **Recargar**                                                               |
| **Bloquear** (usuario activo)       | No podrá iniciar sesión y se cierran sus sesiones                      | Ausencia o sospecha de uso indebido | El mismo                                                                                                                                                        | «Esta acción no es válida en el estado actual del registro.»                                          |
| **Desbloquear** (usuario bloqueado) | Vuelve a poder iniciar sesión                                          | Tras resolver el bloqueo            | El mismo                                                                                                                                                        | El mismo mensaje                                                                                      |
| **Desactivar** (activo o bloqueado) | Ya no puede entrar; se conserva su historia                            | Baja de una persona                 | El mismo                                                                                                                                                        | El mismo mensaje                                                                                      |
| **Reactivar** (desactivado)         | Vuelve a poder entrar                                                  | Regreso de una persona              | El mismo                                                                                                                                                        | El mismo mensaje                                                                                      |
| **Restablecer contraseña**          | Cierra sus sesiones, desbloquea la cuenta y da una contraseña temporal | Olvido o bloqueo por intentos       | El mismo                                                                                                                                                        | El mensaje aparece arriba de la ficha                                                                 |
| **Agregar asignación**              | Da un rol en un alcance                                                | Al crear o cambiar de puesto        | Además: Administrar roles y sus permisos <!-- permiso: core.rol.administrar --> y Administrar empresas y sucursales <!-- permiso: core.sucursal.administrar --> | «El usuario ya tiene esa asignación.», «Elija el rol que se va a asignar.», «Elija la sucursal.»      |
| **Quitar**                          | Retira una asignación                                                  | Al cambiar de puesto                | Administrar usuarios y sus asignaciones de rol                                                                                                                  | «No se puede quitar al último administrador de la empresa: asigne ese acceso a otra persona primero.» |

**Historial de accesos** muestra cada intento de entrar, del más reciente al más antiguo: fecha, resultado (**Aceptado, sin cierre registrado**, **Aceptado, sesión cerrada** o **Rechazado**), motivo, sucursal y terminal. Usa **Primero**, **Anterior**, **Siguiente** y **Último**, de 20 en 20.

De origen, cinco contraseñas equivocadas seguidas bloquean la cuenta 15 minutos; tres bloqueos en un día necesitan al administrador; y la contraseña temporal vence a las 48 horas. La instalación puede tener otros valores.

## Roles

Dirección: `/administracion/roles`. Columnas: **Nombre**, **Origen** (**Semilla (plataforma)** o **De la empresa**) y **Acciones**.

![Lista de roles con su origen](imagenes/03-roles.png)

| Botón u opción                      | Qué hace                             | Cuándo se usa              | Permiso                                                                 | Si falla                                                                         |
| ----------------------------------- | ------------------------------------ | -------------------------- | ----------------------------------------------------------------------- | -------------------------------------------------------------------------------- |
| **Nuevo rol** (**Alt N**)           | Abre un rol vacío                    | Un puesto sin rol parecido | Administrar roles y sus permisos <!-- permiso: core.rol.administrar --> | «Ya existe un rol con ese nombre.»                                               |
| **Ver**                             | Muestra un rol de origen, sin editar | Antes de copiarlo          | El mismo                                                                | **Reintentar**                                                                   |
| **Abrir**                           | Edita un rol de su empresa           | Para ajustar permisos      | El mismo                                                                | «No existe o no tiene acceso.»                                                   |
| Casilla de permiso                  | Concede o quita el permiso           | Al armar el rol            | El mismo                                                                | «No puede conceder permisos que usted no tiene, ni con un límite mayor al suyo.» |
| Límite                              | Tope del permiso; vacío: sin límite  | Descuentos y otros topes   | El mismo                                                                | «Un límite debe ser un número de cero en adelante, o quedar vacío.»              |
| **Crear rol** / **Guardar cambios** | Guarda                               | Al terminar                | El mismo                                                                | «Escriba el nombre del rol.»                                                     |
| **Cancelar**                        | Cierra sin guardar                   | Para salir                 | El mismo                                                                | El sistema pregunta si hay cambios sin guardar                                   |
| **Crear copia**                     | Copia el rol con otro nombre         | Partir de un rol de origen | El mismo                                                                | «Escriba el nombre de la copia.»                                                 |

Junto a cada permiso aparece también, entre paréntesis, su clave interna.

![Permisos de un rol con sus límites](imagenes/04-rol-permisos.png)

## Sucursales y empresa

Dirección: `/administracion/sucursales`. Pestañas **Sucursales** y **Empresa y organización**. Columnas de sucursales: **Código**, **Nombre**, **Estado**, **Zona horaria** y **Acciones**. La marca «(hereda)» indica que usa la zona de la empresa.

![Lista de sucursales](imagenes/05-sucursal.png)

| Botón u opción                           | Qué hace                                                                                                            | Cuándo se usa                  | Permiso                                                                       | Si falla                                                                                           |
| ---------------------------------------- | ------------------------------------------------------------------------------------------------------------------- | ------------------------------ | ----------------------------------------------------------------------------- | -------------------------------------------------------------------------------------------------- |
| **Nueva sucursal** (**Alt N**)           | Abre el alta                                                                                                        | Una sucursal nueva             | Administrar empresas y sucursales <!-- permiso: core.sucursal.administrar --> | «Ya existe una sucursal con ese código.»                                                           |
| **Abrir**                                | Abre la sucursal                                                                                                    | Para cambiarla                 | El mismo                                                                      | «No existe o no tiene acceso.»                                                                     |
| **Crear sucursal** / **Guardar cambios** | Guarda nombre y zona horaria; el **Código** solo se escribe en el alta                                              | Al terminar                    | El mismo                                                                      | «La zona horaria de esta sucursal no se cambia cuando la empresa ya tiene operación fechada.»      |
| **Suspender**                            | Deja de aceptar operaciones nuevas                                                                                  | Cierre temporal                | El mismo                                                                      | «No puede suspender ni dar de baja la sucursal en la que está trabajando.»                         |
| **Reactivar**                            | Vuelve a operar                                                                                                     | Reapertura                     | El mismo                                                                      | «Esta acción no es válida en el estado actual del registro.»                                       |
| **Dar de baja**                          | Baja definitiva; hay que escribir el código de la sucursal                                                          | Cierre definitivo              | El mismo                                                                      | «La sucursal no se puede suspender ni dar de baja mientras tenga pendientes. Resuélvalos primero.» |
| **Guardar empresa**                      | Guarda **Razón social**, **Identificador fiscal**, **Moneda**, **Zona horaria** y **Los precios incluyen impuesto** | Al cambiar datos de la empresa | El mismo                                                                      | «Ya existe una empresa con ese identificador fiscal.»                                              |

La **Organización** se muestra solo para consulta.

## PCs

Dirección: `/administracion/pcs`. Columnas: **Nombre** (la suya dice «(esta PC)»), **Tipo**, **Estado**, **Método**, **Protección**, **Código sin usar**, **Última actividad** y **Acciones**.

- Estados: **Pendiente de activar**, **Activa**, **Suspendida** y **Revocada**.
- Tipos: **Caja**, **Mostrador**, **Almacén**, **Administración** y **Taller**.
- **Método**: **Equipo** es autorizada con el programa en la PC; **Navegador**, desde el navegador.
- **Protección**: dónde guarda la PC su permiso. **TPM** es el chip de seguridad; **Software**, el almacén de Windows; **Archivo**, un archivo protegido.

![Lista de PCs con su estado, método y protección](imagenes/06-pcs.png)

| Botón u opción                                        | Qué hace                                                                 | Cuándo se usa                     | Permiso                                                                                     | Si falla                                                                                                   |
| ----------------------------------------------------- | ------------------------------------------------------------------------ | --------------------------------- | ------------------------------------------------------------------------------------------- | ---------------------------------------------------------------------------------------------------------- |
| **Estado de la PC** y **Tipo de PC**                  | Filtran la lista                                                         | Para encontrar una PC             | Administrar las PC autorizadas de la sucursal <!-- permiso: syn.dispositivo.administrar --> | «Ninguna PC coincide» y **Quitar filtros**                                                                 |
| **Registrar PC** (**Alt N**)                          | Crea la PC como pendiente                                                | Computadora nueva                 | El mismo                                                                                    | «Ya existe una PC con ese nombre en esta sucursal.», «Escriba el nombre de la PC.», «Elija el tipo de PC.» |
| **Generar código** (pendiente)                        | Muestra un código de un solo uso                                         | Para activarla                    | El mismo                                                                                    | El mensaje aparece arriba de la tabla                                                                      |
| **Suspender** (activa)                                | Deja de operar; lo capturado se conserva en su pantalla                  | Pausa                             | El mismo                                                                                    | «No puedes suspender ni revocar la computadora desde la que estás trabajando. Hazlo desde otra PC.»        |
| **Reactivar** (suspendida)                            | Vuelve a operar                                                          | Fin de la pausa                   | El mismo                                                                                    | «Esta acción no es válida en el estado actual de la PC.»                                                   |
| **Revocar** (activa o suspendida)                     | Cierra sus sesiones y retira la autorización; pide escribir el nombre    | Equipo que ya no se usa           | El mismo                                                                                    | El mismo mensaje de la PC en uso                                                                           |
| **Editar** (no revocada)                              | Cambia nombre y tipo, sin tocar la autorización                          | Corregir datos                    | El mismo                                                                                    | «Otra persona cambió la PC. Se volvió a leer la lista.»                                                    |
| **Autorizar de nuevo** (activa o revocada)            | Genera un código; al usarlo, el permiso anterior deja de servir          | Reinstalación o cambio de permiso | El mismo                                                                                    | «Ya existe otra PC con ese nombre en esta sucursal. Renombre una de las dos y vuelva a autorizar.»         |
| **Anular código** (con código vigente, no suspendida) | El código deja de servir                                                 | Se entregó mal                    | El mismo                                                                                    | El mensaje aparece arriba de la tabla                                                                      |
| **Historial**                                         | Movimientos de la PC de los últimos 31 días, con fecha, acción y usuario | Saber quién cambió qué            | Consultar la bitácora <!-- permiso: core.bitacora.consultar -->                             | **Reintentar**; sin datos: «Sin movimientos en este periodo.»                                              |
| **Anterior**, **Siguiente**                           | Cambia de página                                                         | Listas largas                     | Administrar las PC autorizadas de la sucursal                                               | **Reintentar**                                                                                             |

Una PC suspendida no se autoriza de nuevo: reactívela si sigue en uso, o revóquela si se reemplaza.

![Cuadro con el código de una PC](imagenes/07-pc-codigo-de-alta.png)

En el cuadro del código: **Copiar** y **Listo**. Si no se puede copiar: «No se pudo copiar de forma automática: anótelo a mano.»

## Autorizaciones

Dirección: `/administracion/autorizaciones`. Muestra las solicitudes que usted puede resolver. Columnas: **Acción**, **Detalle**, **Solicitante**, **Valor**, **Solicitada**, **Vence**, **Estado** y **Acciones**.

![Bandeja de autorizaciones pendientes](imagenes/08-autorizaciones.png)

| Botón u opción                                                                             | Qué hace                        | Cuándo se usa         | Permiso                           | Si falla                                                                                                                                      |
| ------------------------------------------------------------------------------------------ | ------------------------------- | --------------------- | --------------------------------- | --------------------------------------------------------------------------------------------------------------------------------------------- |
| **Estado** (**Todos**, **Pendiente**, **Aprobada**, **Rechazada**, **Vencida**, **Usada**) | Filtra; abre en **Pendiente**   | Para revisar          | Permiso de autorizar de la acción | «No hay autorizaciones en este estado»                                                                                                        |
| **Actualizar**                                                                             | Vuelve a leer la lista          | Esperando solicitudes | El mismo                          | **Reintentar**                                                                                                                                |
| **Abrir**                                                                                  | Muestra la solicitud            | Para resolverla       | El mismo                          | «No existe o no tiene acceso.»                                                                                                                |
| **Aprobar**                                                                                | Autoriza                        | Si procede            | El mismo, con límite suficiente   | «El límite de esa persona no alcanza para autorizar este valor. Pida a alguien con un límite mayor.», «Escribe el motivo de la autorización.» |
| **Rechazar**                                                                               | Niega; el motivo es obligatorio | Si no procede         | El mismo                          | «Escriba el motivo del rechazo.»                                                                                                              |
| **Cerrar**                                                                                 | Sale sin resolver               | Para volver           | El mismo                          | —                                                                                                                                             |

Si ya estaba resuelta o venció, seleccione **Actualizar** en el aviso. La solicitud puede mostrar la marca **Autoautorizada**.

## Bitácora

Dirección: `/administracion/bitacora`. Columnas: **Fecha**, **Usuario**, **Acción**, **Entidad** y **Detalle**.

![Registros de la bitácora](imagenes/09-bitacora.png)

| Botón u opción           | Qué hace                                                                                     | Cuándo se usa            | Permiso                                                         | Si falla                                                                                                                                                                         |
| ------------------------ | -------------------------------------------------------------------------------------------- | ------------------------ | --------------------------------------------------------------- | -------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| **Desde** y **Hasta**    | Periodo, obligatorio, de 31 días como máximo                                                 | Toda consulta            | Consultar la bitácora <!-- permiso: core.bitacora.consultar --> | «Elija la fecha inicial y la final para consultar.», «La fecha inicial no puede ser posterior a la final.», «El rango no puede pasar de 31 días. Acórtelo e inténtelo de nuevo.» |
| **Usuario**              | Elige por nombre si administra usuarios; si no, pide el **Usuario (identificador)**          | Seguir a una persona     | El mismo                                                        | «Escriba el identificador completo del usuario»                                                                                                                                  |
| **Entidad** y **Acción** | Filtran por el texto exacto que muestra la columna                                           | Seguir un tipo de cambio | El mismo                                                        | «No hay registros en ese rango»                                                                                                                                                  |
| **Quitar filtros**       | Limpia usuario, entidad y acción y conserva las fechas                                       | Empezar de nuevo         | El mismo                                                        | —                                                                                                                                                                                |
| **Consultar**            | Busca                                                                                        | Después de elegir        | El mismo                                                        | **Reintentar**                                                                                                                                                                   |
| **Ver**                  | Muestra fecha, usuario, acción, entidad y **Qué cambió** (**Campo**, **Antes**, **Después**) | Revisar un cambio        | El mismo                                                        | «Este registro no guardó valores.»                                                                                                                                               |

Los valores que usted no tiene permiso de ver aparecen como «Oculto (requiere permiso)».
