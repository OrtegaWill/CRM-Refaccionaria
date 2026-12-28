# Guía de estilo del manual

Para quien escribe un capítulo. La comprueba `herramientas/manual/comprobar-manual.mjs`.

## Reglas

1. Los datos que aparecen en el texto y en las capturas son verosímiles e inventados. Nada de un negocio real.

<!-- lista-prohibida -->
Palabras que no aparecen nunca (ni en el texto, ni en capturas, ni en nombres de archivo): «ejemplo», «demo», «demostración», «sandbox», «example», «ficticio», «lorem», «de prueba», «modo pruebas», «ambiente de pruebas».
<!-- fin-lista-prohibida -->

2. La facturación y el timbrado se explican como se usan en el trabajo diario.
3. Tono formal y directo, en forma de usted y con palabras de mostrador: «Seleccione la opción **Cobrar** y elija la forma de pago».
4. Se documenta toda la funcionalidad construida: cada opción y botón, cuándo se usa, qué permiso necesita, qué pasa si falla y el mensaje exacto.
5. Todo se puede comprobar en la pantalla, en la especificación aprobada o en el código. Lo que no existe no se escribe.

## Cómo se escribe

- **Botones y opciones:** en negritas y con el texto exacto de la pantalla: **Cobrar**, **Nueva venta**.
- **Mensajes:** entre comillas «», idénticos a la pantalla. En la misma línea va el comentario `<!-- error: código -->` cuando el mensaje es de un error del sistema.
- **Permisos:** con su nombre visible y, en la misma línea, el comentario `<!-- permiso: código -->`.
- **Rutas de pantalla:** entre comillas invertidas, tal como se ven en la dirección: `/caja/turno`.
- **Capturas:** archivo `imagenes/NN-<pantalla>-<estado>.png`, con un texto alternativo que diga qué se ve. Se toman a 1366×768 y en tema claro.

## Archivos de cada capítulo

Cada capítulo es una carpeta `NN-nombre-del-capitulo/` con:

- `README.md`: el capítulo, con las secciones de la [plantilla de capítulo](PLANTILLA-CAPITULO.md).
- `referencia-<pantalla>.md`: una por pantalla, según la [plantilla de pantalla](PLANTILLA-PANTALLA.md).
- `imagenes/`: las capturas, todas citadas por algún archivo.

Mientras las capturas no existan, se comprueba con `--borrador`.
