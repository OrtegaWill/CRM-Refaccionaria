# Validación del redimensionamiento (por completar en un navegador real)

Ninguna celda está medida: todas dicen «por verificar en navegador». Cómo: abrir `index.html` (o `index.html?m=ventas&v50=1&limpio=1&medir=1`, que oculta la barra del prototipo y deja en el DOM un `<pre id="res">` con las medidas) y repetir por módulo, tamaño y estado del switch «Ver 50 filas». Qué observar: ancho completo = la tarjeta de la tabla ocupa todo el ancho del área de trabajo; altura completa = con switch apagado la tarjeta llega hasta la barra de estado; franja vacía = espacio sobrante bajo la última fila o bajo el pie; scroll interno = barra dentro de la tabla o del área de trabajo (el riel puede tener la suya); filas que caben = filas pintadas con el switch apagado.

Reglas esperadas (para contrastar): una sola barra vertical a la derecha, la de la página, solo si el contenido no cabe; barra horizontal de la página solo con ventana menor a `--ancho-minimo` (960 px); el riel con su propio scroll vertical si no cabe; la tabla con scroll horizontal propio solo si sus columnas no caben.

| Módulo | Tamaño | Switch | ¿Ancho completo? | ¿Altura completa? | ¿Franja vacía? | ¿Scroll interno? | ¿Filas que caben? |
|---|---|---|---|---|---|---|---|
| Administración (Usuarios) | 1920×1080 | apagado | por verificar en navegador | por verificar en navegador | por verificar en navegador | por verificar en navegador | por verificar en navegador |
| Administración (Usuarios) | 1920×1080 | encendido (50 filas) | por verificar en navegador | no aplica (50 filas) | por verificar en navegador | por verificar en navegador | no aplica (50 filas) |
| Administración (Usuarios) | 1478×885 | apagado | por verificar en navegador | por verificar en navegador | por verificar en navegador | por verificar en navegador | por verificar en navegador |
| Administración (Usuarios) | 1478×885 | encendido (50 filas) | por verificar en navegador | no aplica (50 filas) | por verificar en navegador | por verificar en navegador | no aplica (50 filas) |
| Administración (Usuarios) | 1280×720 | apagado | por verificar en navegador | por verificar en navegador | por verificar en navegador | por verificar en navegador | por verificar en navegador |
| Administración (Usuarios) | 1280×720 | encendido (50 filas) | por verificar en navegador | no aplica (50 filas) | por verificar en navegador | por verificar en navegador | no aplica (50 filas) |
| Administración (Usuarios) | 1024×600 | apagado | por verificar en navegador | por verificar en navegador | por verificar en navegador | por verificar en navegador | por verificar en navegador |
| Administración (Usuarios) | 1024×600 | encendido (50 filas) | por verificar en navegador | no aplica (50 filas) | por verificar en navegador | por verificar en navegador | no aplica (50 filas) |
| Administración (Usuarios) | 800×600 (menor al mínimo) | apagado | por verificar en navegador | por verificar en navegador | por verificar en navegador | por verificar en navegador | por verificar en navegador |
| Administración (Usuarios) | 800×600 (menor al mínimo) | encendido (50 filas) | por verificar en navegador | no aplica (50 filas) | por verificar en navegador | por verificar en navegador | no aplica (50 filas) |
| Ventas (Documentos) | 1920×1080 | apagado | por verificar en navegador | por verificar en navegador | por verificar en navegador | por verificar en navegador | por verificar en navegador |
| Ventas (Documentos) | 1920×1080 | encendido (50 filas) | por verificar en navegador | no aplica (50 filas) | por verificar en navegador | por verificar en navegador | no aplica (50 filas) |
| Ventas (Documentos) | 1478×885 | apagado | por verificar en navegador | por verificar en navegador | por verificar en navegador | por verificar en navegador | por verificar en navegador |
| Ventas (Documentos) | 1478×885 | encendido (50 filas) | por verificar en navegador | no aplica (50 filas) | por verificar en navegador | por verificar en navegador | no aplica (50 filas) |
| Ventas (Documentos) | 1280×720 | apagado | por verificar en navegador | por verificar en navegador | por verificar en navegador | por verificar en navegador | por verificar en navegador |
| Ventas (Documentos) | 1280×720 | encendido (50 filas) | por verificar en navegador | no aplica (50 filas) | por verificar en navegador | por verificar en navegador | no aplica (50 filas) |
| Ventas (Documentos) | 1024×600 | apagado | por verificar en navegador | por verificar en navegador | por verificar en navegador | por verificar en navegador | por verificar en navegador |
| Ventas (Documentos) | 1024×600 | encendido (50 filas) | por verificar en navegador | no aplica (50 filas) | por verificar en navegador | por verificar en navegador | no aplica (50 filas) |
| Ventas (Documentos) | 800×600 (menor al mínimo) | apagado | por verificar en navegador | por verificar en navegador | por verificar en navegador | por verificar en navegador | por verificar en navegador |
| Ventas (Documentos) | 800×600 (menor al mínimo) | encendido (50 filas) | por verificar en navegador | no aplica (50 filas) | por verificar en navegador | por verificar en navegador | no aplica (50 filas) |
| Catálogo (Conceptos) | 1920×1080 | apagado | por verificar en navegador | por verificar en navegador | por verificar en navegador | por verificar en navegador | por verificar en navegador |
| Catálogo (Conceptos) | 1920×1080 | encendido (50 filas) | por verificar en navegador | no aplica (50 filas) | por verificar en navegador | por verificar en navegador | no aplica (50 filas) |
| Catálogo (Conceptos) | 1478×885 | apagado | por verificar en navegador | por verificar en navegador | por verificar en navegador | por verificar en navegador | por verificar en navegador |
| Catálogo (Conceptos) | 1478×885 | encendido (50 filas) | por verificar en navegador | no aplica (50 filas) | por verificar en navegador | por verificar en navegador | no aplica (50 filas) |
| Catálogo (Conceptos) | 1280×720 | apagado | por verificar en navegador | por verificar en navegador | por verificar en navegador | por verificar en navegador | por verificar en navegador |
| Catálogo (Conceptos) | 1280×720 | encendido (50 filas) | por verificar en navegador | no aplica (50 filas) | por verificar en navegador | por verificar en navegador | no aplica (50 filas) |
| Catálogo (Conceptos) | 1024×600 | apagado | por verificar en navegador | por verificar en navegador | por verificar en navegador | por verificar en navegador | por verificar en navegador |
| Catálogo (Conceptos) | 1024×600 | encendido (50 filas) | por verificar en navegador | no aplica (50 filas) | por verificar en navegador | por verificar en navegador | no aplica (50 filas) |
| Catálogo (Conceptos) | 800×600 (menor al mínimo) | apagado | por verificar en navegador | por verificar en navegador | por verificar en navegador | por verificar en navegador | por verificar en navegador |
| Catálogo (Conceptos) | 800×600 (menor al mínimo) | encendido (50 filas) | por verificar en navegador | no aplica (50 filas) | por verificar en navegador | por verificar en navegador | no aplica (50 filas) |
