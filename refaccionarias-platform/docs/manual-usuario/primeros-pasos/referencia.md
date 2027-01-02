# Referencia de primeros pasos y pantalla común

## Iniciar sesión

### Ruta y cómo se llega

Se abre al entrar al sistema sin una sesión activa.

### Qué muestra

Los campos **Usuario** y **Contraseña**, el botón **Entrar** y, cuando aplica, un aviso sobre la sesión o la PC.

### Botones y opciones

| Botón u opción | Qué hace | Cuándo se usa | Permiso | Si falla |
|---|---|---|---|---|
| **Entrar** | Inicia la sesión. | Al comenzar. | Ninguno | «Credenciales o acceso no válidos.» |
| **Activar de nuevo** | Pide confirmar para borrar la identidad de la PC y activarla otra vez. | Solo si la PC ya no está autorizada. | Ninguno | «No se pudo borrar la identidad de esta computadora en el navegador. Inténtelo de nuevo; si sigue, cierre la sesión y avise al administrador.» |
| **Seguir aquí** | Cancela la activación. | Si no quiere borrar. | Ninguno | — |
| **Borrar y activar de nuevo** | Borra la identidad de la PC. | Con un código del administrador. | Ninguno | El mismo aviso de arriba. |

### Campos y filtros

**Usuario** y **Contraseña** son obligatorios.

### Atajos de teclado

**Enter** entra.

## Cambie su contraseña

### Ruta y cómo se llega

Aparece sobre la pantalla cuando es su primer acceso o el administrador pidió el cambio.

### Qué muestra

Los tres campos de contraseña y la regla de la contraseña.

### Botones y opciones

| Botón u opción | Qué hace | Cuándo se usa | Permiso | Si falla |
|---|---|---|---|---|
| **Cambiar contraseña** | Guarda la contraseña nueva. | Con los tres campos llenos. | Ninguno | «La contraseña nueva no es válida.» |
| **Cerrar sesión** | Sale sin cambiarla. | Si no puede cambiarla ahora. | Ninguno | — |

### Campos y filtros

**Contraseña actual**, **Contraseña nueva** (de 4 a 8 caracteres) y **Repita la contraseña nueva** son obligatorios.

### Atajos de teclado

**Enter** envía el cambio.

## Barra superior, menú y comandos

### Ruta y cómo se llega

Están en todas las pantallas.

### Qué muestra

La barra superior muestra el logotipo, el nombre de la empresa, el estado de la conexión y su nombre de usuario. La conexión puede decir **Verificando conexión**, **En línea**, **Sin internet**, **Sincronizando**, **Error de sincronización** o **Sin servidor de sucursal**. Si hay varios avisos de estado, los que no caben quedan en **Más**. Quien tiene permiso de respaldo ve además su estado: **Respaldo al día**, **Respaldo atrasado**, **Respaldo fallido**, **Sin respaldo** o **Respaldo sin dato**. El menú de la izquierda agrupa las secciones y la barra inferior muestra los atajos disponibles.

Con **Sin servidor de sucursal** no se puede cobrar; lo capturado se conserva en pantalla. Con **Sin internet** puede seguir vendiendo.

### Botones y opciones

| Botón u opción | Qué hace | Cuándo se usa | Permiso | Si falla |
|---|---|---|---|---|
| Una sección del menú | Abre la sección. | Para trabajar en ella. | Los de la sección | Vea la pantalla de la PC que no abre un módulo. |
| **Inicio** | Vuelve a la pantalla inicial. | En cualquier momento. | Ninguno | — |
| **Comandos** | Abre la lista de comandos. | Para ir a una sección. | Ninguno | «No hay comandos que coincidan con «…».» |
| Campana de avisos | Abre **Avisos**. | Para leer avisos. | Ninguno | El aviso de error del panel, con **Reintentar**. |
| Luna o sol | Cambia entre tema claro y oscuro. | Según la luz del local. | Ninguno | — |
| Candado (**Bloquear pantalla**) | Bloquea la pantalla. | Al levantarse. | Ninguno | — |
| Salida (**Cerrar sesión**) | Cierra la sesión. | Al terminar. | Ninguno | Pregunta antes si hay datos sin guardar. |
| **Recargar** | Vuelve a cargar la aplicación. | Cuando hay una versión nueva. | Ninguno | Si hay captura sin guardar, pregunta y ofrece **Recargar y descartar**. |
| **Ver la licencia** | Abre la licencia. | Si aparece el aviso **Licencia**. | **Editar parámetros y catálogos generales** <!-- permiso: core.parametro.editar --> | — |

### Campos y filtros

En **Comandos**, el campo **Escriba un comando…** filtra la lista.

### Atajos de teclado

**Ctrl K** abre o cierra **Comandos**; **↑**, **↓**, **Inicio**, **Fin** y **Enter** eligen; **Esc** cierra.

## Inicio

### Ruta y cómo se llega

Menú **Inicio**: `/`.

### Qué muestra

El saludo, la sucursal (y la caja, si tiene turno), los indicadores, **Lo que pide atención hoy**, **Accesos rápidos** y, con permiso de seguimiento, **Mis pendientes**. Cada tarjeta aparece solo si su módulo está disponible en la PC y usted tiene permiso.

### Botones y opciones

| Botón u opción | Qué hace | Cuándo se usa | Permiso | Si falla |
|---|---|---|---|---|
| **Vendido hoy** o **Sus ventas de hoy** | Abre los documentos de venta. | Para ver las ventas del día. | **Consultar los reportes de ventas de la sucursal** <!-- permiso: rep.ventas.consultar --> o **Consultar los reportes de ventas propias (solo las del usuario)** <!-- permiso: rep.ventas.consultar_propias --> | El indicador no aparece. |
| **Por cobrar** | Abre lo que deben los clientes. | Para dar seguimiento. | **Consultar los reportes de caja y cartera de la sucursal** <!-- permiso: rep.caja.consultar --> | El indicador no aparece. |
| **Productos por agotarse** | Abre el reporte. | Para resurtir. | **Consultar los reportes de inventario** <!-- permiso: rep.inventario.consultar --> | El indicador no aparece. |
| **Ir a Caja** | Abre su turno. | Si su turno es de otro día. | Permisos de caja | — |
| **Ver cotizaciones** | Abre las cotizaciones. | Si vencen hoy o mañana. | **Crear, corregir y cerrar cotizaciones; calcular precios para cotizar** <!-- permiso: ven.cotizacion.crear --> | — |
| **Ver sugerencia** o **Ver reporte** | Abre la sugerencia de compra o el reporte. | Si hay productos por agotarse. | **Consultar los reportes de inventario** <!-- permiso: rep.inventario.consultar --> | — |
| **Ver cobranza** | Abre los saldos vencidos. | Si hay clientes vencidos. | **Consultar los reportes de caja y cartera de la sucursal** <!-- permiso: rep.caja.consultar --> | — |
| **Nueva venta**, **Ventas del día**, **Caja**, **Existencias** | Accesos directos. | A cualquier hora. | Permisos de la sección | — |
| **Buscar cualquier cosa** | Abre **Comandos**. | Para buscar una pantalla. | Ninguno | — |

### Campos y filtros

No tiene.

### Atajos de teclado

**Ctrl K** abre **Comandos**.

## Avisos

### Ruta y cómo se llega

Campana de la barra superior.

### Qué muestra

La lista de sus avisos, del más reciente a los anteriores.

### Botones y opciones

| Botón u opción | Qué hace | Cuándo se usa | Permiso | Si falla |
|---|---|---|---|---|
| Texto del aviso | Lo marca leído y, si tiene **Ir al origen**, lo abre. | Para atenderlo. | Ninguno | Aviso de error con **Reintentar**. |
| **Marcar leído** | Marca uno. | Cuando ya lo vio. | Ninguno | Aviso de error con **Reintentar**. |
| **Marcar todos como leídos** | Marca los no críticos. | Para limpiar la lista. | Ninguno | Aviso de error con **Reintentar**. |
| **Ver más** | Carga avisos anteriores. | Si hay más. | Ninguno | Aviso de error con **Reintentar**. |

### Campos y filtros

No tiene.

### Atajos de teclado

**Esc** cierra el panel.

## PC no autorizada y módulo no disponible

### Ruta y cómo se llega

Aparecen solas. La activación se ve en la pantalla **Activar esta computadora**. La de módulo no disponible es `/modulo-no-admitido`.

### Qué muestra

El motivo y la salida que corresponde.

### Botones y opciones

| Botón u opción | Qué hace | Cuándo se usa | Permiso | Si falla |
|---|---|---|---|---|
| **Volver a comprobar** | Revisa de nuevo la autorización del equipo. | Cuando el administrador lo corrigió. | Ninguno | Vuelve a aparecer el motivo. |
| **Cerrar sesión** | Sale del sistema. | En **Esta PC no está autorizada**. | Ninguno | — |
| **Activar de nuevo** | Pide confirmar y borra la identidad de la PC. | Con código nuevo. | Ninguno | Vea el aviso de borrado. |
| **Activar esta computadora** | Activa la PC con el código. | En la pantalla de activación. | Ninguno | «Escriba el código de 8 dígitos que le dio el administrador.» |
| **Volver al inicio** | Regresa a **Inicio**. | En el módulo no disponible. | Ninguno | — |

### Campos y filtros

**Código de activación** (8 dígitos, obligatorio) y **Nombre de esta computadora (opcional)**.

### Atajos de teclado

**Enter** activa.

## Pantalla bloqueada y cierre de sesión

### Ruta y cómo se llega

Candado o botón de salida de la barra superior.

### Qué muestra

La pantalla cubierta con un cuadro.

### Botones y opciones

| Botón u opción | Qué hace | Cuándo se usa | Permiso | Si falla |
|---|---|---|---|---|
| **Desbloquear** o **Continuar** | Vuelve a su trabajo. | Con su contraseña. | Ninguno | «No se pudo reanudar la sesión. Revise su contraseña; si es correcta, su acceso puede no estar disponible por ahora. Avise al administrador.» |
| **Cerrar sesión** | Sale del sistema. | Si cambiará de persona. | Ninguno | — |
| **Seguir trabajando** | Cancela el cierre. | Si hay datos sin guardar. | Ninguno | — |
| **Cerrar sesión y descartar** | Sale y borra lo capturado. | Si no lo necesita. | Ninguno | — |

### Campos y filtros

**Contraseña**.

### Atajos de teclado

**Enter** desbloquea; **Esc** cancela el cuadro de cierre.
