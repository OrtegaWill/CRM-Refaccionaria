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

---
# Plan exacto de cambio en el sistema (DECIDIDO por Ortega; NO aplicado hasta aprobar el prototipo)

Modo único: filas pintadas directamente (sin visor virtual), scroll de la PÁGINA, paginación al final del contenido, sin franja vacía. Logo en recuadro oscuro. Rutas bajo `refaccionarias-platform/src/frontend/`.

1. **`bibliotecas/ui/tabla/tabla.html`**: sustituir `<cdk-virtual-scroll-viewport class="cuerpo" role="rowgroup" [itemSize]="alto()">` + `*cdkVirtualFor` por `<div class="cuerpo" role="rowgroup">` + `@for (fila of filas(); track pista(fila)...)`. Conservar `id`, `data-indice`, `aria-*`, `[style.height.px]="alto()"`.
2. **`tabla.ts`**: quitar imports `CdkVirtualScrollViewport`, `CdkFixedSizeVirtualScroll`, `CdkVirtualForOf` y todo uso del viewport (scroll de la fila activa con teclado: `scrollToIndex`/`viewport`, RePág/AvPág: reemplazar por `elementoDeFila.scrollIntoView({block:'nearest'})` y salto de página por `Math.floor(innerHeight/alto)`). Ajustar `tabla.spec.ts` (pruebas que asumen virtualización). Revisar `pesados.ts` si exporta el CDK.
3. **`tabla.css`**: `:host` → `display:block; height:auto; min-height:0; overflow:visible` (conservar borde/radio/sombra; para que el radio recorte el encabezado, `overflow:clip` o `overflow:hidden` solo en `.contenedor`); `.contenedor` y `.interior` → `flex:none; min-height:auto`; `.cuerpo` → `flex:none; min-height:auto; overflow:visible` (sin `scrollbar-gutter`; quitar el hueco del encabezado `.envoltura-encabezado`). Conservar `overflow-x:auto` solo en `.contenedor` para pantallas angostas.
4. **`administracion/compartido/estilos.css`**: `.pagina` → `height:auto; min-height:0` (líneas 5-11); `.contenedor-tabla` → `flex:0 0 auto; min-height:0` (38-41). Afecta a todas las listas que lo usan (`ListaInv`, Documentos, Conceptos, Usuarios...).
5. **`administracion/administracion.css:1-6`**: `:host` → quitar `height:100%`.
6. **`cascaron/cascaron.css`**: `:host` línea 10 `height:100%` → `min-height:100%` (y `height:auto`); `grid-template-rows` línea 6 `minmax(0,1fr)` → `auto`; `.area-trabajo` (114-119) quitar `overflow:auto`; `.barra-superior` `position:sticky; top:0; z-index`; `.riel` `position:sticky; top:var(--topbar-height); align-self:start; height:calc(100vh - topbar - statusbar)`; `.barra-estado` `position:sticky; bottom:0`. El scroll pasa a la ventana (`html`/`body`). `styles.css:11-15` y `app.ts:47-50`: `height:100%` → `min-height:100%`.
7. **Ventas `.mostrador`** (`ventas/estilos.css:98-102`, `height:100%`, rejilla ticket|búsqueda): es una pantalla de altura propia (POS). Con `.area-trabajo` sin altura definida, `100%` colapsa a contenido: dejarla con `height: calc(100vh - topbar - statusbar - 2*padding)` y scroll interno de resultados propio, o `position:sticky` del ticket. No debe cambiar de aspecto en 1478x885; verificar con captura antes/después.
8. **Pantallas con altura/scroll propios que hay que revisar o excluir**: `reportes/estilos.css:1-12` (`:host`/`.pagina` `height:100%; min-height:0`) y `reportes/tabla-reporte.css:1-25` (`.visor{overflow:auto}`: «se desplaza la tabla, no la página», a propósito, con encabezado y totales fijos: DECISIÓN pendiente de Ortega si Reportes se queda con scroll propio); `activar-pc/activar-pc.css:4` e `inicio-sesion/inicio-sesion.css:4` (`height:100%`, centrado vertical, sin cambio); `cascaron.css:42` `.riel{overflow-y:auto}` (queda).
9. **Tamaños de página mayores a 50**: 2 pantallas usan 100 y 3 usan 200 filas (`grep TAMANO`), pintar 200 filas directas es aceptable pero conviene medir; no hay datos de virtualización que lo requieran con 50.
10. **Logo** (`cascaron/cascaron.html:2` `<span class="marca">Plataforma</span>` → `<a class="marca-logo"><img src="..." alt="REFAX"></a>`; copiar `docs/iconos/icon-192.png` (o `Emblema-REFAX.png`) a `aplicacion/public/`; CSS en `cascaron.css` reemplazando `.marca` (línea 29-31): recuadro `height: calc(var(--topbar-height) - var(--space-2))`, fondo = `--surface` del tema oscuro (#15181D; si se quiere tokenizar, agregar `--logo-fondo` a `tokens.css`), `img{max-height:100%;object-fit:contain}`. Actualizar `favicon.ico` de `aplicacion/public/` con el de `docs/iconos/` si Ortega lo aprueba.
11. **Colores** (`cascaron.css`): `.riel { background:#EBEBEB }` (línea ~42, hoy `var(--surface)`) y `.area-trabajo { background:#F3F3F3 }` (hoy hereda `var(--bg)` del `:host`). Tokenizar como `--riel-fondo`/`--panel-fondo` en `tokens.css` (tema claro); el tema oscuro no cambia.
12. **Pruebas a actualizar**: `tabla.spec.ts`, `cascaron.spec.ts`, pruebas de contraste de tokens si se agregan, y las de pantallas que consulten el visor virtual. Validar con la tabla de `inventario-de-pantallas.md` en 1478x885 y 1920x1080.

---
# Densidad compacta de tabla (propuesta; NO aplicada)
Hoy la fila mide `ALTO_FILA_BASE = 56` px (`bibliotecas/ui/tabla/alto-fila.ts:8`, validado 50 a 62) y se fija con `[style.height.px]="alto()"` en `tabla.html` (fila) y `[itemSize]`. Compacta = alto del encabezado = `--control-md` = 36 px (`tabla.css:50-58` `.encabezado{height:var(--control-md)}`; el prototipo lo mide con `offsetHeight`). Compacta = 36 px: no requiere reglas nuevas de altura, solo:
- `alto-fila.ts`: `ALTO_FILA_BASE = 36` y ampliar el rango válido de `altoDeFilaValido` (hoy 50-62) a 32-62; `tabla.spec.ts` (pruebas del rango) y `diseno-interfaz.md` (--row-height 56px, «50 a 62», SC-006) deben actualizarse: es cambio de Design System, decide Ortega.
- `tabla.css:86-92` `.celda`: `padding: 0 var(--space-3)` -> `0 var(--space-2)`.
- Sin cebra ni color alterno: todas las filas conservan el fondo actual y el separador fino `1px solid var(--border)` de `tabla.css:42-48` (no cambia).
- Tarjeta: `tabla.css:1-13` `:host` conserva `border-radius:var(--radius-lg)` y `overflow:hidden` (con el cambio a altura automática NO pasar a `overflow:visible`: usar `overflow:hidden` o `clip`, o `border-radius` en el encabezado) para que el fondo `--surface-2` del encabezado llegue a las esquinas redondeadas.
- Controles dentro de la fila (botón «Ver», insignias): `Boton` tamaño compacto (`data-tamano='compacto'` = 28 px, ya existe en `boton.css`) en las plantillas de celdas, o regla `.cuerpo .celda .btn`; insignia 24 -> 20 px (`insignia.css`, `height`).
- Tipografía: sin cambio (13 px `--text-body`); en 36 px queda holgada.
- Objetivo táctil: `@media (pointer: coarse)` debe conservar `--control-touch` 44 px: no compactar en táctil. Las filas de `Esqueleto` (`altoFila`) heredan el valor.
- Efecto en pantallas con `ALTO` propio: cualquier `[altoFila]` explícito en pantallas (revisar `grep altoFila`). El prototipo calcula las filas que caben en 1478×885 y 1920×1080.

---
# Nombre de empresa en la cabecera y paginación compacta (propuesta; NO aplicada)
- **Dato:** la sesión (`bibliotecas/nucleo/sesion/sesion.servicio.ts`) solo expone `usuario` y `usuarioId`; hoy el cascarón no muestra empresa. El nombre lo entrega `AdministracionServicio.obtenerEmpresaPropia()` (`bibliotecas/nucleo/administracion/administracion.servicio.ts:188`, `GET /core/empresas`, devuelve solo la empresa de la sesión): campo `razonSocial` (`administracion.tipos.ts:116-119`). Requiere permiso/ruta de CORE accesible a todo usuario: si `core.empresa.*` no lo permite, hace falta un dato en la respuesta de `GET /core/sesiones/permisos`; decide el coordinador. En `cascaron.html:2` va `<span class="empresa">{{ nombreEmpresa() }}</span>` antes del logo, con `.empresa{max-width:260px; overflow:hidden; text-overflow:ellipsis; white-space:nowrap; font:var(--text-heading)}`.
- **Paginación:** `administracion/compartido/pie-paginacion.ts` y `estilos.css`: `.pagina{gap:var(--space-3)}` o `.pie{margin-top:calc(var(--space-2) * -1)}` (16 -> 8 px entre tabla y pie), y botones `Anterior`/`Siguiente` con `data-tamano="compacto"` (`Boton`, 28 px, padding 0 12 px) o `.pie .btn{padding:0 var(--space-2)}`.

- **Nombre de empresa (ajuste):** va en la misma fila que el título del módulo, alineado a la derecha (`.fila-titulo{display:flex;justify-content:space-between}`), no en la cabecera; la cabecera queda solo con el logo.
