# Administración: usuarios, roles, PCs, autorizaciones y bitácora

## Para qué sirve

Aquí se dan de alta las personas que usan el sistema, se decide qué puede hacer cada una, se autorizan las computadoras de la sucursal, se resuelven las solicitudes que necesitan autorización y se revisa quién hizo qué.

## Quién lo hace y qué permiso necesita

Normalmente lo hace quien tiene el rol **Administrador de empresa**. El menú **Administración** muestra solo las opciones para las que usted tiene permiso.

| Tarea                | Permiso, como aparece en **Roles**                                                          |
| -------------------- | ------------------------------------------------------------------------------------------- |
| Usuarios             | Administrar usuarios y sus asignaciones de rol <!-- permiso: core.usuario.administrar -->   |
| Roles                | Administrar roles y sus permisos <!-- permiso: core.rol.administrar -->                     |
| Sucursales y empresa | Administrar empresas y sucursales <!-- permiso: core.sucursal.administrar -->               |
| PCs                  | Administrar las PC autorizadas de la sucursal <!-- permiso: syn.dispositivo.administrar --> |
| Bitácora             | Consultar la bitácora <!-- permiso: core.bitacora.consultar -->                             |
| Autorizaciones       | Cualquier permiso de autorizar (por cada acción hay uno)                                    |

Los permisos de Usuarios, Roles, Sucursales, PCs y Bitácora solo valen si el rol se asigna a **Toda la empresa** (o a toda la organización). El rol **Administrador de empresa** los trae de origen.

### Roles de origen

El sistema trae estos roles. No se modifican: se copian y se ajusta la copia.

| Rol de origen            | Alcance habitual                     |
| ------------------------ | ------------------------------------ |
| Administrador de empresa | Toda la empresa                      |
| Gerente de sucursal      | Una sucursal                         |
| Supervisor               | Una sucursal                         |
| Vendedor                 | Una sucursal                         |
| Cajero                   | Una sucursal                         |
| Almacenista              | Una sucursal                         |
| Comprador                | Toda la empresa                      |
| Administrativo           | Toda la empresa                      |
| Asesor de servicio       | Una sucursal                         |
| Jefe de taller           | Una sucursal                         |
| Mecánico                 | Una sucursal, limitado a sus órdenes |
| Dirección (consulta)     | Toda la empresa                      |

## Antes de empezar

- Tenga a la mano el nombre de la persona y el nombre de acceso que usará.
- Para dar de alta una PC, tenga la computadora junto a usted o a quien la vaya a autorizar: el código vence pronto.
- Los pasos para autorizar la computadora están en la guía [Autorizar equipos](../../../../docs/guias/autorizar-equipos.md).

## Pasos

### Dar de alta un usuario y asignarle un rol

1. Entre a **Administración** y elija **Usuarios** (`/administracion/usuarios`).

   ![Lista de usuarios con su estado](imagenes/01-usuarios.png)

2. Seleccione **Nuevo usuario** (o presione **Alt N**).
3. Escriba el **Nombre** y el **Nombre de acceso** y seleccione **Crear usuario**.

   ![Cuadro de nuevo usuario](imagenes/02-usuario-nuevo.png)

4. El sistema muestra la **Contraseña temporal** una sola vez. Use **Copiar** o anótela, entréguela en persona y seleccione **Listo**. La persona tendrá que cambiarla al entrar. La fecha de vencimiento aparece en el mismo cuadro.
5. En la lista, seleccione **Abrir** en la fila del usuario.
6. En **Asignaciones de rol** elija el **Rol**, el **Alcance de la asignación** (**Una sucursal**, **Toda la empresa** o **Toda la organización**) y, si es una sucursal, la **Sucursal**. Seleccione **Agregar asignación**. Sin una asignación la persona no puede entrar.

Para ver el formulario de asignación necesita además los permisos de Roles y de Sucursales.

### Crear un rol a partir de uno de origen

1. Entre a **Administración**, elija **Roles** (`/administracion/roles`; si no lo ve como pestaña, está en **Más opciones**).

   ![Lista de roles con su origen](imagenes/03-roles.png)

2. En el rol de origen seleccione **Ver**.
3. En **Copiar este rol** escriba el **Nombre de la copia** y seleccione **Crear copia**.
4. En la lista, abra la copia con **Abrir**.
5. Marque o desmarque los permisos. En los que admiten límite, escriba el número; si lo deja vacío no hay límite.

   ![Permisos de un rol con sus límites](imagenes/04-rol-permisos.png)

6. Seleccione **Guardar cambios**.

No puede conceder permisos que usted no tiene ni con un límite mayor al suyo.

### Revisar la sucursal y la empresa

1. Entre a **Administración**, **Más opciones**, **Sucursales y empresa** (`/administracion/sucursales`).
2. La pestaña **Sucursales** muestra cada sucursal; la pestaña **Empresa y organización** muestra los datos de la empresa.

   ![Lista de sucursales](imagenes/05-sucursal.png)

### Dar de alta una PC, suspenderla o revocarla

1. Entre a **Administración** y elija **PCs** (`/administracion/pcs`).

   ![Lista de PCs con su estado, método y protección](imagenes/06-pcs.png)

2. Seleccione **Registrar PC** (o **Alt N**), escriba el **Nombre de la PC**, elija el **Tipo de PC** y seleccione **Registrar PC**. Queda como **Pendiente de activar**.
3. En su fila seleccione **Generar código**. El código se muestra una sola vez, se usa una sola vez y vence a la hora que indica el cuadro. Anótelo y seleccione **Listo**.

   ![Cuadro con el código de una PC](imagenes/07-pc-codigo-de-alta.png)

4. En la computadora nueva ejecute el programa _autorizar-equipo_ y escriba el código, como explica la guía [Autorizar equipos](../../../../docs/guias/autorizar-equipos.md).
5. Para detener una PC un tiempo, seleccione **Suspender** y confirme. Con **Reactivar** vuelve a operar.
6. Para retirar su autorización, seleccione **Revocar**, escriba el nombre de la PC y confirme. Se cierran sus sesiones abiertas. Si la vuelve a usar, seleccione **Autorizar de nuevo**: conserva su nombre, su caja y su historial.

No puede suspender ni revocar la PC desde la que está trabajando.

### Aprobar o rechazar una autorización pendiente

1. Entre a **Administración** y elija **Autorizaciones** (`/administracion/autorizaciones`). La lista abre con el filtro **Pendiente**.

   ![Bandeja de autorizaciones pendientes](imagenes/08-autorizaciones.png)

2. Seleccione **Abrir** en la solicitud.
3. Revise la **Acción**, el **Valor solicitado**, el **Solicitante** y los demás datos.
4. Seleccione **Aprobar** o **Rechazar**. Para rechazar debe escribir el **Motivo**; para aprobar solo si el campo dice **Motivo (obligatorio)**.
5. Quien pidió la autorización vuelve a guardar con los mismos datos y la operación termina.

Cuando quien autoriza está junto a la persona que pide, puede hacerlo en esa misma terminal: en el cuadro de autorización, **Autorizar aquí**, escriba **Acceso del autorizador** y **Contraseña del autorizador** y seleccione **Autorizar**. La sesión de quien pide no se cierra. Si no está, seleccione **Esperar a otra persona**: la solicitud queda en su bandeja.

### Consultar la bitácora

1. Entre a **Administración** y elija **Bitácora** (`/administracion/bitacora`). Abre con los últimos 7 días.
2. Ajuste **Desde** y **Hasta** (como máximo 31 días). Si quiere, filtre por **Usuario**, **Entidad** o **Acción**.
3. Seleccione **Consultar**.

   ![Registros de la bitácora](imagenes/09-bitacora.png)

4. Seleccione **Ver** para conocer qué cambió, con el valor de antes y el de después.

La bitácora es solo de consulta: no se puede cambiar ni borrar.

## Si algo sale mal

| Mensaje exacto                                                                                                                    | Qué significa                                             | Qué hacer                                                                                     |
| --------------------------------------------------------------------------------------------------------------------------------- | --------------------------------------------------------- | --------------------------------------------------------------------------------------------- |
| «Ya existe un usuario con ese nombre de acceso.»                                                                                  | El nombre de acceso está en uso                           | Escriba otro                                                                                  |
| «No puede asignar un alcance mayor que el suyo.»                                                                                  | Intentó dar más alcance del que tiene                     | Pida ayuda a quien tenga ese alcance                                                          |
| «El rol tiene permisos que exigen alcance de toda la empresa. Asígnelo con alcance de empresa.»                                   | El rol trae permisos de administración                    | Elija **Toda la empresa**                                                                     |
| «No se puede quitar al último administrador de la empresa: asigne ese acceso a otra persona primero.»                             | Se quedaría sin administrador                             | Asigne antes el rol a otra persona                                                            |
| «No puede conceder permisos que usted no tiene, ni con un límite mayor al suyo.»                                                  | El rol excede lo suyo                                     | Quite el permiso o baje el límite                                                             |
| «Un rol semilla no se edita. Cópielo y cambie la copia.»                                                                          | Intentó cambiar un rol de origen                          | Cree una copia                                                                                |
| «Ya existe una PC con ese nombre en esta sucursal.»                                                                               | El nombre está repetido                                   | Escriba otro nombre                                                                           |
| «No puedes suspender ni revocar la computadora desde la que estás trabajando. Hazlo desde otra PC.»                               | Es la PC en uso                                           | Hágalo desde otra PC                                                                          |
| «Esta solicitud ya fue resuelta, venció o ya se usó. Actualice la lista.»                                                         | Otra persona la resolvió o venció                         | Seleccione **Actualizar**                                                                     |
| «No puede autorizar su propia solicitud. Pida a otra persona que la autorice.»                                                    | La solicitud es suya                                      | Pida a otra persona                                                                           |
| «El límite de esa persona no alcanza para autorizar este valor. Pida a alguien con un límite mayor.»                              | El límite no basta                                        | Busque a alguien con límite mayor                                                             |
| «Credenciales o acceso no válidos.» <!-- error: core.sesion.credenciales_o_acceso_no_validos -->                                  | El acceso o la contraseña del autorizador no se aceptaron | Vuelva a escribirlos con cuidado: los intentos fallidos cuentan para el bloqueo de esa cuenta |
| «Otra persona cambió este registro mientras usted lo editaba. Recargue para ver la versión vigente; sus cambios no se guardaron.» | Alguien más guardó antes                                  | Seleccione **Recargar** y repita el cambio                                                    |
| «No tienes permiso para realizar esta acción.»                                                                                    | Su rol no lo permite                                      | Pida el permiso al administrador                                                              |
| «No hay conexión con el servidor de la sucursal. Revisa la red e inténtalo de nuevo.»                                             | No hay red hacia el servidor                              | Revise la red de la sucursal                                                                  |

## Relacionado

- [Referencia por pantalla](referencia.md)
- Guía [Autorizar equipos](../../../../docs/guias/autorizar-equipos.md)
