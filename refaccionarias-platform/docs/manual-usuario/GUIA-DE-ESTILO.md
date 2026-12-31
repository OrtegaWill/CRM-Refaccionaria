# Guía de estilo del manual de usuario

Esta guía es obligatoria para todo capítulo del manual. El guion `herramientas/manual/comprobar-manual.mjs` revisa de forma automática lo que se puede revisar (palabras, imágenes, rutas, enlaces, permisos, mensajes, secciones y lo excluido); el resto lo revisa quien lee el capítulo contra la pantalla.

## Las cinco reglas del manual

<!-- palabras-prohibidas:inicio -->

1. **Palabras que nunca aparecen.** Ni en el texto, ni en las capturas, ni en el nombre de un archivo, ni en el texto alternativo de una imagen. Los datos que se ven son verosímiles e inventados, sin nada de un negocio real. Las palabras son estas (la misma lista que usa el guion; no importan mayúsculas ni acentos, y cuentan también su plural y su femenino):

- «ejemplo»
- «demo»
- «demostración»
- «sandbox»
- «example»
- «ficticio»
- «lorem»
- «de prueba»
- «modo pruebas»
- «ambiente de pruebas»

2. **Facturación como en producción.** La facturación y el timbrado se explican tal como funcionan en la operación diaria. Si el sistema trabaja en otro modo, eso va en las notas internas de la ficha, nunca en el manual.

<!-- palabras-prohibidas:fin -->

3. **Tono formal y directo, de mostrador.** Se escribe en forma de usted, con frases cortas y verbos al principio: «Seleccione la opción **Cobrar** y elija la forma de pago». Vocabulario sencillo, sin palabras técnicas ni de programación: no se habla de servidores, códigos internos, banderas ni números de error. Use las palabras del [glosario](glosario.md).
4. **Toda la funcionalidad construida.** Cada opción, botón, campo, filtro y atajo de la pantalla: qué hace, cuándo se usa, qué permiso pide y qué pasa si falla, con el texto exacto del mensaje. El manual se organiza en capítulos por tarea (el flujo del día) y una referencia por pantalla.
5. **Todo se puede comprobar.** Cada afirmación coincide con la pantalla real, con la especificación aprobada o con el código. Lo que no está construido no se documenta, aunque esté planeado.

## Cómo se escribe

- **Botones y opciones:** en **negritas** y con el texto exacto de la pantalla, con sus mayúsculas: «Seleccione **Abrir turno**». Si un botón está en el menú **Más opciones**, dígalo: «Abra **Más opciones** y seleccione **Exportar**».
- **Rutas de menú:** con el signo «>» entre cada nivel: **Caja > Mi turno**.
- **Dirección de una pantalla:** cuando ayude, entre comillas invertidas, tal como la usa el sistema: `/caja/turno`. El guion comprueba que exista.
- **Mensajes del sistema:** entre comillas «», idénticos a la pantalla, letra por letra, con su punto final. Al lado, invisible para el lector, el comentario con su clave: `«Agregue al menos un producto.» <!-- error: ven.documento.sin_lineas -->`. El guion compara el texto con el del código.
- **Permisos:** con el nombre que se ve en **Administración > Roles**, y al lado el comentario con su clave: `necesita el permiso para cancelar ventas <!-- permiso: ven.venta.cancelar -->`. La clave nunca se escribe en el texto visible.
- **Pasos:** numerados, uno por acción, en forma de usted. Si un paso tiene captura, la imagen va justo después del paso.
- **Si algo sale mal:** mensaje exacto → qué significa → qué hacer.
- **Enlaces entre capítulos:** relativos, con su ancla cuando haga falta: `[Abrir el turno](../caja/abrir-turno.md#antes-de-empezar)`.

## Capturas de pantalla

- **Nombre del archivo:** `NN-<pantalla>-<estado>.png`, con dos cifras de orden, en minúsculas y sin acentos: `01-venta-vacia.png`, `04-venta-descuento.png`.
- **Lugar:** la carpeta `imagenes/` del capítulo. Cada imagen se cita al menos una vez y cada imagen citada existe.
- **Texto alternativo:** una frase que diga qué muestra: `![Pantalla de venta con dos productos y el total](imagenes/03-venta-con-lineas.png)`.
- **Perfil:** escritorio de 1366×768 (la PC de mostrador). El perfil grande de 1920×1080 solo cuando la pantalla lo necesite.
- **Tema:** solo tema claro.
- **Datos:** los de la siembra del manual: sucursal, personas, productos y clientes inventados y verosímiles. Nunca datos de un negocio real, ni correos, teléfonos o RFC que puedan existir.
- **Cuándo se captura:** solo cuando la fila del capítulo en [el estado del rediseño](estado-rediseno.md) diga «sí». La redacción puede avanzar antes; para redactar sin las imágenes, el guion acepta `--borrador`.

## Archivos de cada capítulo

- Una carpeta por módulo (`mostrador/`, `caja/`…), con un archivo por tarea, que sigue la [plantilla de capítulo](PLANTILLA-CAPITULO.md), y un `referencia.md`, que sigue la [plantilla de pantalla](PLANTILLA-PANTALLA.md) con una sección por pantalla.
- Un `README.md` opcional en la carpeta del módulo, con el índice de sus tareas.
- Los nombres de archivo van en minúsculas, sin acentos y con guiones.

## Lo que no se documenta

- Lo que no está construido o no tiene especificación aprobada: tienda en línea, nómina, contabilidad completa, aplicación nativa, asistentes automáticos y modo de emergencia.
- La autorización de teléfonos y tabletas, hasta que se escriba su capítulo «después, al congelar pantallas». Ese capítulo, los de Taller (carpeta `taller/`, IT-1327) y los de traspasos entre sucursales (carpeta `traspasos-entre-sucursales/`, IT-1331) llevan al principio el comentario `<!-- capitulo: despues -->`.

## Qué revisa el guion

Desde `refaccionarias-platform/src/frontend`:

```
node herramientas/manual/comprobar-manual.mjs ../../docs/manual-usuario/<carpeta> [--textos <dir>] [--borrador]
```

1. Ninguna de las palabras de la regla 1 en el texto, los nombres de archivo, los textos alternativos ni el texto visible de las capturas (`--textos`, la carpeta donde quedó el texto de cada captura).
2. Cada imagen citada existe en `imagenes/` y ninguna sobra (con `--borrador`, la que falta es solo un aviso).
3. Cada dirección citada entre comillas invertidas existe en el sistema.
4. Cada enlace interno lleva a un archivo y a un ancla que existen.
5. Cada clave de permiso existe en el modelo de permisos y cada clave de mensaje existe, con su texto idéntico en la misma línea.
6. Cada capítulo tiene las secciones de la plantilla, en su orden, y cada pantalla de la referencia tiene la tabla de botones.
7. Nada de lo excluido aparece fuera de un capítulo «después».

Dos excepciones, y solo estas: el bloque de esta guía que contiene la lista de palabras (entre los comentarios `palabras-prohibidas:inicio` y `palabras-prohibidas:fin`) no cuenta para la regla 1, y las dos plantillas solo pasan la regla 1, porque sus marcas son de relleno. Un bloque así fuera de esta guía es un error.
