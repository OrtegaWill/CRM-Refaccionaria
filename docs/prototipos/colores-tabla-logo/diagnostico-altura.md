# Diagnóstico: dónde nace la altura fija / el scroll interno de las tablas

Archivos bajo `refaccionarias-platform/src/frontend/` (origin/main b48ed01a). Cadena de alturas, de fuera hacia dentro:

1. `aplicacion/src/styles.css:11-15` `html, body { height: 100% }` y `aplicacion/src/app/app.ts:47-50` `:host { height: 100% }`: la aplicación mide exactamente el viewport.
2. `aplicacion/src/app/cascaron/cascaron.css:10` `:host { height: 100% }` con `grid-template-rows: topbar minmax(0, 1fr) statusbar` (línea 6): la fila central NUNCA crece con el contenido.
3. `cascaron.css:114-119` `.area-trabajo { overflow: auto; padding }`: el scroll de la página es del panel, no de la ventana (ver nota: es legítimo, pero encierra todo).
4. `aplicacion/src/app/administracion/compartido/estilos.css:5-11` `.pagina { height: 100%; min-height: calc(var(--space-12)*6) }` (usada por `ListaInv`, `inventarios/lista-inv.ts:40`, y por Documentos, Conceptos, Usuarios...): ocupa el 100% del panel, no el de su contenido. Idéntico en `administracion/administracion.css:1-6` (`:host { height: 100% }`).
5. `compartido/estilos.css:38-41` `.contenedor-tabla { flex: 1 1 auto; min-height: 288px }`: se estira a todo el alto sobrante (origen de la franja vacía cuando hay pocas filas) y se encoge a 288 px mínimo.
6. `bibliotecas/ui/tabla/tabla.css:1-13` `:host { display:flex; height: 100%; min-height: 288px; overflow: hidden }`: la tarjeta de la tabla fija su alto al del contenedor y recorta lo que sobra.
7. `tabla.css:16-31` `.contenedor` / `.interior` `flex: 1 1 auto; min-height: 0` y `tabla.css:66-70` `.cuerpo { flex: 1 1 auto; min-height: 0 }`.
8. `tabla.html:38` `<cdk-virtual-scroll-viewport class="cuerpo">`: el CDK le aplica `overflow: auto; contain: strict` (estilos de `@angular/cdk/scrolling`). `contain: strict` impide que tome su alto del contenido: necesita un alto dado por el contenedor. Resultado: el cuerpo es el scroll interno.

Efecto: con >N filas, scroll interno de la tabla y la paginación pegada al borde inferior del viewport; con pocas filas, la tarjeta blanca se estira hasta el fondo (franja vacía bajo la última fila).

## Corrección propuesta (en el componente compartido, sin tocar pantallas)
- `tabla.css` `:host`: `height: auto` (quitar `100%`), `overflow: visible`; `.contenedor`/`.interior`/`.cuerpo`: `flex: 0 0 auto`, `min-height: auto`.
- El visor virtual con `contain: strict` no puede crecer por contenido. Como todas las listas paginadas son de 50 filas (`TAMANO_DE_PAGINA = 50`, `lista-inv.ts:20`), basta renderizar las filas sin `cdk-virtual-scroll-viewport` (div normal) cuando la lista es paginada, o usar `cdkVirtualScrollingElement` / `ScrollingModule` con el scroll de ventana si se quiere conservar virtualización. Decisión de ingeniería pendiente; no se tocó código.
- `compartido/estilos.css` `.pagina`: `height: auto; min-height: 0`; `.contenedor-tabla`: `flex: 0 0 auto`.
- `cascaron.css`: `:host { min-height: 100% }` con `grid-template-rows: topbar auto statusbar` y `.area-trabajo { overflow: visible }`, con barra superior y riel `position: sticky` (ver el prototipo, modo «propuesto»). Alternativa de menor impacto: dejar `.area-trabajo { overflow: auto }` (scroll del panel, no interno de la tabla) y solo corregir los puntos 4-8.
- Efecto colateral a vigilar: pantallas que dependen de `height: 100%` (p. ej. `ventas/estilos.css:98-102` `.mostrador { height: 100% }`, la venta de mostrador) no deben cambiar.
