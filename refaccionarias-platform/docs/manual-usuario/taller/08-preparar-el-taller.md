<!-- capitulo: despues -->

# Preparar el taller: técnicos, bahías y configuración

## Para qué sirve

Para dar de alta a las personas que trabajan en el taller y los lugares de trabajo, y para dejar listas las listas de verificación de ingreso y de calidad y los datos obligatorios al recibir una unidad.

## Quién lo hace y qué permiso necesita

El jefe de taller o el gerente, con **Administrar técnicos, bahías, asignaciones, listas de verificación y campos obligatorios**. <!-- permiso: tal.asignacion.administrar -->

## Antes de empezar

- Cada técnico debe ser antes un usuario activo del sistema: vea [Administración](../administracion/README.md).
- Los tipos de unidad se crean en Clientes: vea [Preparar clasificaciones y tipos de unidad](../clientes/README.md#preparar-clasificaciones-y-tipos-de-unidad).

## Pasos

### Técnicos

1. Seleccione **Taller > Técnicos y bahías** (`/taller/tecnicos-bahias`).

   ![Técnicos y bahías con sus listas](imagenes/19-tecnicos-bahias.png)

2. Seleccione **Nuevo técnico**, elija el **Usuario**, escriba las **Especialidades (opcional)** y seleccione **Guardar**. Aparece «Técnico registrado.»
3. **Editar** cambia las especialidades. **Desactivar** deja de ofrecerlo para asignar; **Activar** lo regresa.

### Bahías

1. En la misma pantalla seleccione **Nueva bahía**.
2. Escriba el **Código** y el **Nombre**. En **Tipos de unidad que admite (sin marcar: todos)** marque los tipos, si la bahía no sirve para todos.
3. Seleccione **Guardar**. Aparece «Bahía registrada.»
4. Cada bahía dice si está **Activa** o **Inactiva** y qué órdenes la ocupan. **Editar**, **Desactivar** y **Activar** funcionan como en los técnicos.

### Listas de verificación

1. Seleccione **Taller > Configuración** (`/taller/configuracion`).

   ![Configuración del taller con listas y campos obligatorios](imagenes/20-configuracion.png)

2. Seleccione **Nueva lista** (o **Crear la primera lista**). Escriba el **Nombre de la lista**, elija el **Momento** (**Ingreso** o **Calidad**) y el **Tipo de unidad** (**Todos los tipos** o uno), y deje marcada **Activa**.
3. Seleccione **Agregar punto** por cada punto. Escriba el **Texto del punto**, elija la **Respuesta** (**Sí o no**, **Bien, regular o mal** o **Texto libre**) y marque **Obligatorio** si hace falta. **Quitar punto** lo borra.
4. Seleccione **Guardar lista**. **Editar** abre una lista guardada; **Cancelar** sale sin guardar.

Al recibir una unidad, el asistente usa la lista de ingreso activa de su tipo de unidad o, si no hay, la de todos los tipos. Sin una lista vigente, el paso **Lista de verificación** no aparece.

### Campos obligatorios de la recepción

1. En **Campos obligatorios de la recepción**, elija el **Tipo de unidad**.
2. En **Obligatorios al recibir** marque los que deben capturarse: **Lectura de uso**, **Nivel de combustible**, **Condiciones de la unidad**, **Síntomas**, **Fecha prometida** y **Pertenencias y daños**.
3. Seleccione **Guardar campos**.

## Si algo sale mal

| Mensaje exacto | Qué significa | Qué hacer |
|---|---|---|
| «No tiene permiso para configurar el taller.» | Su rol no tiene el permiso. | Pida a quien administra la sucursal que lo revise. |
| «Elija el usuario.» | Falta el usuario del técnico. | Elíjalo. |
| «Ese usuario ya está registrado como técnico en la sucursal.» <!-- error: tal.tecnico.ya_registrado --> | Ya existe ese técnico. | Edite el que existe. |
| «Ese usuario no existe o está inactivo.» <!-- error: tal.tecnico.usuario_no_valido --> | El usuario no está activo. | Actívelo en Administración. |
| «El técnico tiene trabajo abierto: ciérrelo antes de desactivarlo.» <!-- error: tal.tecnico.con_trabajo_abierto --> | El técnico tiene un trabajo sin cerrar. | Pida que lo termine. |
| «El código y el nombre son obligatorios.» | Faltan datos de la bahía. | Escríbalos. |
| «Ya hay una bahía con ese código en la sucursal.» <!-- error: tal.bahia.codigo_repetido --> | El código se repite. | Use otro. |
| «La bahía tiene órdenes asignadas: ciérrelas antes de desactivarla.» <!-- error: tal.bahia.ocupada --> | La bahía está ocupada. | Cambie la asignación de esas órdenes. |
| «Escriba el nombre de la lista.» | Falta el nombre. | Escríbalo. |
| «Escriba el texto de cada punto o quítelo.» | Hay un punto vacío. | Escriba su texto o quítelo. |
| «Ya hay otra lista activa para ese tipo de unidad y momento.» <!-- error: tal.lista.repetida --> | Solo puede haber una lista activa por tipo y momento. | Desactive la otra o cambie el tipo. |

## Relacionado

- [Recibir una unidad](01-recibir-una-unidad.md)
- [Referencia: Técnicos y bahías](referencia.md#técnicos-y-bahías)
- [Referencia: Configuración del taller](referencia.md#configuración-del-taller)
