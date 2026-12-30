# Referencia por pantalla de Seguimiento

Nombres de los permisos usados en las tablas:

- **Registrar**: «Registrar interacciones y trabajar las tareas propias de seguimiento». <!-- permiso: crm.actividad.registrar -->
- **Toda la sucursal**: «Ver las tareas de toda la sucursal y los indicadores de seguimiento». <!-- permiso: crm.actividad.consultar_todas -->
- **Oportunidades**: «Crear y trabajar oportunidades de venta: avanzar, ganar y perder». <!-- permiso: crm.oportunidad.administrar -->
- **Etapas**: «Configurar las etapas del embudo de oportunidades». <!-- permiso: crm.etapa.administrar -->

## Comunes a las pantallas

- **Tablas:** con la tabla enfocada, **↑** y **↓** cambian de fila, **Inicio** y **Fin** van a la primera y a la última, **Re Pág** y **Av Pág** avanzan una pantalla y **Enter** abre la fila. También se abre con doble clic.
- **Paginación:** **Primero**, **Anterior**, **Siguiente** y **Último**, bajo la tabla. **Ver 50 filas** muestra cincuenta por página.
- **Reintentar** vuelve a pedir la lista cuando hubo un error; **Volver al inicio** aparece si no tiene permiso.
- **Ventanas laterales:** **Esc** o el botón **Cerrar** (la X) las cierran. Si hay algo escrito sin guardar, pregunta «Hay una captura sin guardar. Si sales ahora se pierde. ¿Salir y descartarla?».
- **Comandos:** **Ctrl K** abre la lista; en **Ir a** elija **Seguimiento**.
- En los cuadros de varias líneas, **Enter** agrega un renglón; se guarda con el botón.

| Botón u opción | Qué hace | Cuándo se usa | Permiso | Si falla |
|---|---|---|---|---|
| **Ver 50 filas** | Muestra cincuenta filas por página | Tablas largas | El de la pantalla | — |
| **Primero**, **Anterior**, **Siguiente**, **Último** | Cambian de página | Tablas de más de una página | El de la pantalla | — |
| **Reintentar** | Vuelve a pedir la lista | Hubo un error al leerla | El de la pantalla | — |
| **Volver al inicio** | Sale de la pantalla | No tiene permiso | — | — |
| **Cerrar** (la X) o **Esc** | Cierra la ventana lateral | Al terminar | El de la pantalla | «Hay una captura sin guardar. Si sales ahora se pierde. ¿Salir y descartarla?» |

## Mis tareas

### Ruta y cómo se llega

Menú **Seguimiento**, pestaña **Mis tareas**: `/seguimiento/tareas`.

### Qué muestra

Arriba, los indicadores «Mis tareas de hoy», «Tareas vencidas», «Documentos por vencer» y, si tiene permiso para ver el embudo, «Oportunidades abiertas». Debajo, la tabla con **Fecha**, **Asunto**, **Cliente**, **Relacionado** y **Situación** (**Vencida**, **Para hoy**, **Por vencer**, **A tiempo** o **Cerrada**).

### Botones y opciones

| Botón u opción | Qué hace | Cuándo se usa | Permiso | Si falla |
|---|---|---|---|---|
| **Nueva tarea** | Abre la captura de una tarea | Para anotar un compromiso | Registrar | «La fecha de compromiso no puede ser anterior a hoy.» <!-- error: crm.tarea.fecha_pasada --> |
| **Abiertas**, **Cerradas**, **Todas** | Filtra por estado | Para revisar lo pendiente o lo hecho | Registrar o Toda la sucursal | Muestra el mensaje y **Reintentar** |
| **Vencidas**, **Hoy**, **Por vencer**, **Todas las abiertas** | Filtra las abiertas por situación; indica cuántas hay | Para empezar por lo urgente | Registrar o Toda la sucursal | Muestra el mensaje y **Reintentar** |
| **Quitar filtros** | Regresa a las abiertas, sin filtros | Si la lista salió vacía | Ninguno adicional | No aplica |
| **Cerrar** (en la tarea) | Pide el resultado y cierra la tarea | Cuando ya se atendió | Registrar | «Escriba el resultado para cerrar la tarea.» <!-- error: crm.tarea.resultado_requerido --> |
| **Corregir** | Cambia asunto o fecha | Si se reprogramó | Registrar | «La tarea ya está cerrada.» <!-- error: crm.tarea.transicion_invalida --> |
| **Reasignar** | Pasa la tarea a otra persona | Si la atenderá otro | Registrar | «Esa persona no puede atender la tarea: está inactiva, no tiene permiso en esta sucursal o ya es la responsable.» <!-- error: crm.tarea.responsable_no_valido --> |
| **Volver** | Regresa al detalle sin guardar | Si se arrepintió | Ninguno adicional | No aplica |
| **Guardar** | Guarda la tarea, el cierre, la corrección o la reasignación | Al terminar de capturar | Registrar | Mensajes de la tabla anterior |
| **Cancelar** | Cierra la captura de la tarea nueva | Para no guardar | Ninguno adicional | No aplica |
| **Repetir el envío** | Manda otra vez lo mismo sin duplicar | Si no llegó la respuesta | El de la acción | Muestra el mensaje del sistema |

### Campos y filtros

- Tarea nueva: **Cliente** (obligatorio; escriba en **Buscar cliente** nombre, teléfono o identificador), **Asunto de la tarea** (obligatorio, hasta 200 caracteres), **Fecha de compromiso (AAAA-MM-DD)** (obligatoria, no anterior a hoy) y **Responsable** (vacío: usted).
- **Resultado** (obligatorio para cerrar, hasta 1000 caracteres).

### Atajos de teclado

Los de **Comunes a las pantallas**. No hay atajos propios.

## Por seguir

### Ruta y cómo se llega

Menú **Seguimiento**, pestaña **Por seguir**: `/seguimiento/cotizaciones`. La pestaña aparece solo si hay documentos que usted puede seguir.

### Qué muestra

El título es el del documento elegido (**Cotizaciones**). Columnas: **Folio** (con la marca **Por vencer**, **Vencida** o **Rechazada**), **Documento** (solo al elegir **Todos**), **Cliente**, **Importe**, **Vigencia** (si el documento vence), **Último seguimiento** (tipo, fecha y quién; o «Sin seguimiento»), **Tarea abierta** (o «Ninguna») y **Acciones**. Arriba aparecen los mismos indicadores que en Mis tareas.

### Botones y opciones

| Botón u opción | Qué hace | Cuándo se usa | Permiso | Si falla |
|---|---|---|---|---|
| **Abiertos**, **Por vencer**, **Vencidos**, **Todos** | Elige qué documentos se listan | Para revisar el día | Registrar o Toda la sucursal | Muestra el mensaje y **Reintentar** |
| **Documento** | Elige el tipo de documento o **Todos**; aparece si hay más de uno | Para ver un solo tipo | El del documento | Muestra el mensaje y **Reintentar** |
| **Responsable** | Filtra por vendedor (**Todos** por omisión) | Supervisión | Registrar y Toda la sucursal | Muestra el mensaje en el propio campo |
| **Registrar seguimiento** | Anota el contacto con el cliente sobre ese documento | Después de llamar o visitar | Registrar | «El documento relacionado no es válido.» <!-- error: crm.relacionado.no_valido --> |
| **Crear tarea** | Deja una tarea de ese documento; no aparece en cotizaciones (use **Dejar una tarea**) | Para otros documentos | Registrar | «La fecha de compromiso no puede ser anterior a hoy.» <!-- error: crm.tarea.fecha_pasada --> |
| **Abrir cotización** | Abre la cotización en Ventas para convertirla, perderla o rehacerla | Si el cliente decidió | El que pida Ventas | No aparece si su sucursal no tiene cotizaciones |
| **Quitar filtros** | Regresa a **Abiertos** y sin responsable | Lista vacía | Ninguno adicional | No aplica |

### Campos y filtros

Panel **Registrar seguimiento**: **Tipo** (Nota, Llamada, Visita, Mensaje, Queja), **Contacto** (opcional), **Cuándo (AAAA-MM-DD HH:mm; vacío es ahora)**, **Qué se habló** (obligatorio, hasta 2000 caracteres) y **Dejar una tarea** (abre asunto, fecha y responsable).

### Atajos de teclado

**Enter** en una fila abre **Registrar seguimiento**.

## Prospectos

### Ruta y cómo se llega

**Seguimiento**, **Más opciones**, **Prospectos**: `/seguimiento/prospectos`.

### Qué muestra

Tabla con **Nombre**, **Origen**, **Calificación**, **Registrado** y **Estado** (**Prospecto** o **Cliente**). Al abrir uno: nombre, origen, calificación, fecha de registro e interés.

### Botones y opciones

| Botón u opción | Qué hace | Cuándo se usa | Permiso | Si falla |
|---|---|---|---|---|
| **Nuevo prospecto** | Abre la captura | Cliente potencial nuevo | Oportunidades | «Ya existe un tercero con ese teléfono. Úselo en lugar de duplicarlo.» <!-- error: crm.prospecto.posible_duplicado --> |
| **Todos**, **Sin convertir**, **Convertidos** | Filtra la lista | Para trabajar los pendientes | Registrar, Toda la sucursal u Oportunidades | Muestra el mensaje y **Reintentar** |
| **Abrir el existente** | Abre el registro que ya tenía ese teléfono | Aviso de posible duplicado | Oportunidades | «No existe o no tienes acceso.» |
| **Corregir** | Cambia origen, calificación e interés | Datos nuevos | Oportunidades | Muestra lo vigente si otra persona lo cambió |
| **Convertir en cliente** | Le agrega el papel de cliente, tras confirmar con **Convertir** | Cuando empieza a comprar | Oportunidades | «El prospecto ya es cliente: no se convierte otra vez.» <!-- error: crm.prospecto.ya_es_cliente --> |

### Campos y filtros

**Nombre** (obligatorio), **Teléfono** o **Correo** (al menos uno), **Origen** (hasta 80), **Calificación** (hasta 40), **Interés** (hasta 500).

### Atajos de teclado

Los comunes.

## Oportunidades

### Ruta y cómo se llega

Menú **Seguimiento**, pestaña **Oportunidades**: `/seguimiento/oportunidades`.

### Qué muestra

Tabla con **Oportunidad**, **Cliente**, **Etapa**, **Monto estimado**, **Esperada** y **Estado**. Al abrir una: monto, etapa, probabilidad, fecha, responsable, documento y el historial de etapas.

### Botones y opciones

| Botón u opción | Qué hace | Cuándo se usa | Permiso | Si falla |
|---|---|---|---|---|
| **Nueva oportunidad** | Abre la captura | Nueva posible venta | Oportunidades | «Revise los datos: alguno no es válido.» <!-- error: core.datos_invalidos --> |
| **Abiertas**, **Ganadas**, **Perdidas**, **Todas** | Filtra por estado | Revisión | Oportunidades o Toda la sucursal | Muestra el mensaje y **Reintentar** |
| **Ver las abiertas** | Vuelve a las abiertas | Lista vacía | Ninguno adicional | No aplica |
| **Avanzar** | Pasa a otra etapa abierta | Cuando progresa | Oportunidades | «La oportunidad ya está cerrada y no admite más cambios; se crea otra.» <!-- error: crm.oportunidad.transicion_invalida --> |
| **Corregir** / **Guardar cambios** | Cambia título, monto, moneda, fecha y probabilidad | Datos nuevos | Oportunidades | «No hay cambios que guardar.» |
| **Perder** / **Perder oportunidad** | La cierra como perdida con motivo | No se concretó | Oportunidades | «Elija el motivo para perder la oportunidad.» <!-- error: crm.oportunidad.motivo_requerido --> |
| **Ganar** | La cierra como ganada, tras confirmar | Se concretó | Oportunidades | «La oportunidad ya está cerrada y no admite más cambios; se crea otra.» <!-- error: crm.oportunidad.transicion_invalida --> |
| **Ganar con cotización** | Gana dejando ligada una cotización por su identificador interno | Si tiene ese identificador | Oportunidades | «El documento relacionado no es válido.» <!-- error: crm.relacionado.no_valido --> |

### Campos y filtros

**Cliente**, **Título** (hasta 200), **Monto estimado** (número con punto y hasta dos decimales), **Moneda (tres letras)** en mayúsculas, **Fecha esperada** (opcional), **Probabilidad** (entero de 0 a 100) y, al perder, **Motivo de la pérdida**.

### Atajos de teclado

Los comunes.

## Embudo

### Ruta y cómo se llega

Menú **Seguimiento**, pestaña **Embudo**: `/seguimiento/embudo`.

### Qué muestra

Una tarjeta por etapa abierta con, por cada moneda, el número de oportunidades, **Monto estimado** y **Ponderado (estimación)**. Si no hay oportunidades dice «Sin oportunidades abiertas.».

### Botones y opciones

| Botón u opción | Qué hace | Cuándo se usa | Permiso | Si falla |
|---|---|---|---|---|
| **Configurar las etapas** | Abre Etapas | Si no hay ninguna etapa | Etapas | Sin el permiso dice «Aún no hay etapas en el embudo. Pide a quien administra la empresa que las configure.» |
| **Reintentar** | Vuelve a pedir el embudo | Tras un error | Oportunidades o Toda la sucursal | Muestra el mensaje |

### Campos y filtros

No tiene.

### Atajos de teclado

Los comunes.

## Segmentos

### Ruta y cómo se llega

**Seguimiento**, **Más opciones**, **Segmentos**: `/seguimiento/segmentos`.

### Qué muestra

Tabla con **Nombre**, **Criterios**, **Creado** y **Terceros**. En **Terceros del segmento**: **Nombre** y **Última compra** (o «Sin compras»).

### Botones y opciones

| Botón u opción | Qué hace | Cuándo se usa | Permiso | Si falla |
|---|---|---|---|---|
| **Nuevo segmento** | Abre la captura | Agrupar clientes | Oportunidades | «Revise los criterios del segmento: alguno no es válido para este esquema.» <!-- error: crm.segmento.criterio_no_valido --> |
| **Ver terceros** | Muestra quiénes cumplen el segmento | Antes de contactarlos | Oportunidades | «El segmento abarca demasiados terceros para consultarlo. Acote los criterios o los días sin compra.» <!-- error: crm.segmento.demasiado_grande --> |
| **Aplicar** | Filtra por días sin compra | Buscar clientes inactivos | Oportunidades | «Revise los datos: alguno no es válido.» <!-- error: core.datos_invalidos --> |
| **Guardar** / **Cancelar** | Guarda o descarta | Al terminar | Oportunidades | «Revise los datos: alguno no es válido.» <!-- error: core.datos_invalidos --> |

### Campos y filtros

**Nombre** (obligatorio, hasta 120), **Clasificaciones**, **Roles**, **Con unidades** (**Cualquiera**, **Con unidades**, **Sin unidades**), **Desde** y **Hasta** (las dos o ninguna) y **Días sin compra** (entero de 1 en adelante).

### Atajos de teclado

Los comunes.

## Etapas

### Ruta y cómo se llega

**Seguimiento**, **Más opciones**, **Etapas**: `/seguimiento/etapas`.

### Qué muestra

**Etapas del embudo**: **Etapa**, **Orden**, **Probabilidad base (%)**, **Tipo** y **Estado**.

### Botones y opciones

| Botón u opción | Qué hace | Cuándo se usa | Permiso | Si falla |
|---|---|---|---|---|
| **Nueva etapa** | Da de alta una etapa | Al preparar el embudo | Etapas | «Revise los datos: alguno no es válido.» <!-- error: core.datos_invalidos --> |
| **Guardar** | Guarda el alta o el cambio | Al terminar | Etapas | «La etapa tiene oportunidades abiertas y no se puede desactivar.» <!-- error: crm.etapa.en_uso --> |
| **Cancelar** | Cierra sin guardar | Para descartar | Ninguno adicional | No aplica |

### Campos y filtros

**Nombre**, **Orden (entero, 0 o más)**, **Probabilidad base (0 a 100)**, **Tipo** (solo al crear) y **Estado** (**Activa**, **Desactivada**; solo al cambiar).

### Atajos de teclado

Los comunes.

## Equipo

### Ruta y cómo se llega

**Seguimiento**, **Más opciones**, **Equipo**: `/seguimiento/equipo`.

### Qué muestra

Las tareas de la sucursal, con la columna **Responsable** además de las de Mis tareas.

### Botones y opciones

| Botón u opción | Qué hace | Cuándo se usa | Permiso | Si falla |
|---|---|---|---|---|
| **Responsable** | Filtra por persona (**Todas las personas**) | Revisar a alguien | Registrar y Toda la sucursal | Muestra el mensaje en el propio campo |
| **Sin responsable activo** | Muestra las tareas abiertas cuyo responsable ya no puede atenderlas | Para reasignar | Toda la sucursal | Muestra el mensaje y **Reintentar** |
| **Nueva tarea**, **Cerrar**, **Corregir**, **Reasignar** | Igual que en Mis tareas | Atender o repartir | Registrar | «La tarea ya está cerrada.» <!-- error: crm.tarea.transicion_invalida --> |

### Campos y filtros

Estado, situación (sin números), **Responsable** y **Sin responsable activo**.

### Atajos de teclado

Los comunes.

## Indicadores

### Ruta y cómo se llega

**Seguimiento**, **Más opciones**, **Indicadores**: `/seguimiento/indicadores`.

### Qué muestra

**Tareas vencidas** (de las abiertas, al momento), **Conversión de cotizaciones** del periodo (porcentaje, o «Sin cierres»; convertidas, vencidas y perdidas), tareas por responsable, **Oportunidades abiertas por etapa** y, si pidió días, **Clientes sin compra** (última compra, o «Nunca compró»).

### Botones y opciones

| Botón u opción | Qué hace | Cuándo se usa | Permiso | Si falla |
|---|---|---|---|---|
| **Consultar** | Calcula con el periodo y los días escritos | Al cambiar fechas | Toda la sucursal | Muestra el mensaje y **Reintentar** |

### Campos y filtros

**Desde** y **Hasta** (AAAA-MM-DD o calendario; el periodo no puede pasar de 366 días) y **Clientes sin compra en (días; vacío: no se consulta)**.

### Atajos de teclado

Los comunes. **Enter** en un campo consulta.
