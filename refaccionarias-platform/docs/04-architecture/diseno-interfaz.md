# Diseño de interfaz y Design System

Versión 1.4, del 2026-12-22 (paleta, esquinas y distribución del menú del prototipo de diseño aprobado por el dueño del producto; el riel en grupos y, en el celular, una barra inferior). Versión 1.3, del 2026-11-30 (SC-007: pausa de la notificación). Versión 1.2, del mismo día (SC-006: tokens de búsqueda, panel y fila, sin cambio visible). Versión 1.1, del mismo día (SC-005: `--on-primary` y hover oscuro). Versión 1.0, del mismo día. Estado: **APROBADO** (DEC-065). Lo incorporó al expediente la solicitud SC-003.

Este documento es la línea de diseño de toda la plataforma: POS, CRM, inventarios, compras, taller, finanzas, reportes y administración. Fija la identidad visual, los tokens, los componentes, los patrones y las reglas de interacción que comparte toda pantalla.

No sustituye a las especificaciones. Una especificación dice qué hace una pantalla; este documento dice cómo se ve y cómo se opera. Si chocan en comportamiento o en una regla de negocio, mandan la especificación y las reglas BR. Si chocan en apariencia, manda este documento.

## 1. Fuentes y lugar de cada pieza

| Pieza | Dónde está | Qué manda |
|---|---|---|
| Este documento | `04-architecture/diseno-interfaz.md` | Las reglas: principios, tokens, componentes, patrones, interacción, accesibilidad |
| Valores de los tokens en código | `refaccionarias-platform/src/frontend/bibliotecas/ui/tokens/tokens.css` (desde IT-002) | Los valores exactos. `Prototipo/design-system/tokens.css` queda como referencia histórica |
| Referencia visual | `Prototipo/project/` y el enlace del prototipo (`Prototipo/README.md`) | Cómo se ve cada componente y cada pantalla de ejemplo |
| Guía de implementación en Angular | `Prototipo/GUIA-ANGULAR.md` | Librerías, estructura de la biblioteca `ui`, servicio de atajos y pruebas de la interfaz. Es línea aprobada, no plan técnico |

Si los valores de este documento y los de `tokens.css` difieren, es un defecto: se corrigen los dos en el mismo cambio.

Los datos, textos de ejemplo, porcentajes y flujos simulados del prototipo son ficticios. No fijan reglas de negocio. Por ejemplo, el límite de descuento del 5 % y la tolerancia de corte de $50 son ejemplos, y siguen PENDIENTES en DP-26 y DP-08.

## 2. Principios

1. **Velocidad antes que información.** Cada pantalla muestra lo necesario para su tarea principal. El detalle se abre a un clic, en un panel, sin perder el contexto. El POS prioriza la velocidad de venta, no la cantidad de información visible.
2. **Mismo lenguaje, otra distribución.** Todos los módulos comparten tokens, componentes y patrones. La distribución se elige por la tarea:
   - el POS es búsqueda y ticket;
   - un catálogo es lista y detalle;
   - un tablero es tarjetas.

   Los módulos administrativos no copian la distribución del POS.
3. **Mouse, teclado y tacto.** Toda acción frecuente tiene atajo y un objetivo táctil suficiente.
4. **El color significa algo.** Los neutros dan la estructura y un solo acento marca la acción. El color semántico se usa solo para estados, siempre acompañado de texto.
5. **El estado del sistema siempre está a la vista.** Conexión, sincronización, turno de caja y usuario no se esconden en menús.

## 3. Tokens

Un componente nunca usa un valor suelto, sea un color hexadecimal, un tamaño o una sombra. Si falta un token, se agrega primero aquí y en `tokens.css`.

El tema se aplica con la clase `theme-light` o `theme-dark` en el elemento raíz. La preferencia del usuario se guarda.

### 3.1 Color

| Token | Claro | Oscuro | Uso |
|---|---|---|---|
| `--bg` | `#E9EBEE` | `#141619` | Fondo de la aplicación |
| `--surface` | `#FFFFFF` | `#1D2024` | Paneles, tarjetas, tablas, riel y cabecera |
| `--surface-2` | `#F4F5F7` | `#24282D` | Encabezados de tabla, hover, pie del ticket |
| `--surface-3` | `#EEF0F3` | `#2C3137` | Controles neutros, marcadores |
| `--border` | `#D9DDE2` | `#33383F` | Bordes y separadores |
| `--border-strong` | `#C6CBD2` | `#444A52` | Bordes en hover, teclas, tarjeta del cliente |
| `--text` | `#111418` | `#ECEEF1` | Texto principal |
| `--text-2` | `#4B5563` | `#B9BFC8` | Texto secundario |
| `--text-3` | `#5B6470` | `#9AA3AE` | Metadatos, encabezados de columna |
| `--primary` / `--primary-hover` | `#C93D00` / `#A93300` | `#D04000` / `#C43B00` | Acción principal (naranja del prototipo de diseño, 2026-12). El hover oscurece en los dos modos (SC-005) |
| `--on-primary` | `#FFFFFF` | `#FFFFFF` | Texto e iconos sobre `--primary` y `--primary-hover`: 5.06:1 y 6.64:1 en claro, 4.76:1 y 5.29:1 en oscuro |
| `--primary-text` / `--primary-soft` | `#A93300` / `#FFF0E8` | `#FFB08A` / `#3A2416` | Sección activa del riel, pestaña y fila seleccionadas |
| `--acento` / `--seleccion` | `#FF4F00` / `#FFF0E8` | `#FF7A3D` / `#3A2416` | Marca de la fila o el renglón seleccionado (sin texto encima) |
| `--cobrar` / `--cobrar-hover` | `#FF4F00` / `#E64700` | `#FF4F00` / `#E64700` | Botón Cobrar de Venta, con letra de `--text-title` (texto grande: 3.30:1 y 3.99:1 con blanco; WCAG pide 3:1) |
| `--info` / `--info-soft` | `#1B44B8` / `#EAF0FF` | `#9DB9FF` / `#1A2648` | Avisos e insignias informativas (descuento aplicado): siguen en azul para no confundirse con la acción |
| `--ok` / `--ok-soft` | `#13703A` / `#E6F4EC` | `#63D493` / `#11291B` | Disponible, enviado, confirmado |
| `--warn` / `--warn-soft` | `#8F4C00` / `#FFF1DE` | `#F5B451` / `#2E2210` | Poca existencia, pendiente, decisión requerida |
| `--danger` / `--danger-soft` | `#B42318` / `#FDECEA` | `#FF8F85` / `#351715` | Sin existencia, error, bloqueo, acción destructiva |
| `--focus` / `--focus-soft` | `#FF4F00` / 22 % | `#FF7A3D` / 28 % | Anillo de foco (3.30:1 y 6.31:1 sobre `--surface`) |

**Contraste.** Todos los pares de texto superan 4.5:1 en los dos modos. Se calcularon con la fórmula de WCAG 2.x, y cada valor está anotado en `tokens.css`. Con esto el diseño cumple de origen el indicador de NFR-USA-05, aunque ese requisito sigue con su estado y su entrega.

**Modo oscuro.** No es una inversión del claro. Sus colores semánticos son más claros y menos saturados, para no deslumbrar en jornadas largas.

### 3.2 Tipografía

| Token | Valor | Uso |
|---|---|---|
| `--text-display` | Inter 700, 30 px | Total del ticket, montos clave |
| `--text-title` | Inter 700, 20 px | Título de pantalla |
| `--text-heading` | Inter 600, 15 px | Títulos de panel y de diálogo |
| `--text-body` | Inter 400, 13 px | Texto, tablas, formularios |
| `--text-small` | Inter 400, 11.5 px | Metadatos |
| `--text-label` | Inter 600, 11 px, en mayúsculas | Encabezados de columna, etiquetas de sección |
| `--text-code` | JetBrains Mono 400, 12 px | SKU, número de parte, OEM, folios |

- Todo importe usa cifras tabulares (clase `num`).
- Los códigos van en monoespaciada para distinguir 0 de O y 1 de I al dictarlos.
- Las dos familias tienen licencia SIL Open Font License. Van incluidas en la aplicación y no se cargan de internet, porque la sucursal opera sin internet (DEC-038).

### 3.3 Espacio, forma y elevación

| Grupo | Valores |
|---|---|
| Espaciado (escala de 4) | 4, 8, 12, 16, 20, 24, 32, 48 |
| Radios | 7 (controles pequeños), 8 (controles), 12 (tarjetas y tablas), 16 (tarjetas táctiles), píldora |
| Tamaños de control | 28 (compacto), 36 (normal), 44 (táctil), 54 (acción principal del POS); búsqueda principal 52 (`--control-search`) y de lista 34 (`--control-search-sm`) (SC-006) |
| Estructura | Riel del POS 76 px; barra lateral administrativa 232 px; barra superior 56 px (diseño 2026-12); en el celular, barra inferior de 64 px (`--barra-inferior`) en lugar del riel; barra de estado 30 px; ticket 400 px; panel lateral y diálogo 400 px (`--panel-width`); fila de tabla 36 px por omisión (igual al encabezado, `--control-md`), entre 32 y 62 (`--row-height`; DEC-255; la lista virtual lo refleja en TypeScript y una prueba vigila que coincidan) (SC-006) |
| Movimiento | 120 a 180 ms, solo para dar continuidad; se desactiva con «reducir movimiento» |

Elevación, con sombra en dos capas: una de contacto y una difusa.

| Token | Dónde se usa |
|---|---|
| `--shadow-card` | Toda tarjeta, contenedor de tabla, barra de pestañas o selector segmentado, y tarjeta de operación |
| `--shadow-card-hover` | Tarjeta interactiva al pasar el cursor. Sube 2 px; sin movimiento con «reducir movimiento» |
| `--shadow-panel`, `--shadow-panel-r` | Panel fijo a la derecha o a la izquierda, como el ticket o la lista de órdenes. Solo sombra lateral, sin esquinas redondeadas |
| `--shadow-pop` | Diálogos, paneles laterales y menús flotantes |

### 3.4 Puntos de quiebre

| Ancho | Uso |
|---|---|
| 1366 px o más | Escritorio: mostrador y administración (NFR-USA-03) |
| 1024 a 1365 px | Escritorio compacto: las columnas se comprimen y el ticket conserva al menos 340 px |
| 768 a 1023 px | Tablet: diseño propio, no una reducción del de escritorio |
| Menos de 768 px | Teléfono: solo consulta, escaneo, cotización rápida y aprobación de autorizaciones. No se replica el POS. Excepción del taller (E2, DEC-209): recepción, hallazgos, trabajos, calidad y entrega funcionan desde 390 px |

## 4. Componentes

| Componente | Variantes y estados | Reglas |
|---|---|---|
| Botón | Primario, secundario, fantasma, destructivo. Tamaños compacto, normal, táctil y principal. Estados deshabilitado y foco | Un solo primario por zona. Icono con texto; si solo lleva icono, exige `aria-label`. En hover, el primario cambia a `--primary-hover` con texto `--on-primary` (SC-005) |
| Campo | Normal, foco, error, deshabilitado; con icono al inicio | Etiqueta arriba. El error va debajo y dice cómo corregirlo |
| Búsqueda | Principal (52 px) y de lista (34 px) | La principal normaliza códigos y tolera un error de captura en el servidor, no solo en el cliente. Muestra su atajo |
| Selector | Simple y con búsqueda | Sobre el overlay del CDK, con teclado completo |
| Selector segmentado | De 2 a 4 opciones | Vista lista o tarjetas, periodo, buscar o nuevo |
| Pestañas | Subrayadas | Para las secciones de una ficha; nunca para navegar entre módulos |
| Contador | Táctil y compacto | Cantidades del ticket |
| Insignia | Correcto, advertencia, peligro, información, neutra | Siempre con texto; nunca solo un punto de color |
| Aviso en línea | Correcto, advertencia, peligro, información | Dice qué hacer |
| Notificación breve | Neutra | Confirmaciones no críticas: 3 segundos, en una región `aria-live`. Se pausa mientras el cursor o el foco están sobre ella (SC-007, DEC-084) |
| Diálogo | Centrado | Para decidir o confirmar, como un descuento o un cobro. Atrapa el foco y se cierra con `Esc` |
| Panel lateral | Derecho | Para consultar o editar algo relacionado, como un producto o un cliente. Conserva la pantalla de fondo |
| Tabla de datos | Encabezado, fila, fila seleccionada, selección múltiple, vacía, cargando | Filas de 36 px (igual al encabezado), entre 32 y 62 px (DEC-255). Cifras a la derecha, códigos en monoespaciada. Las páginas de hasta 50 filas se pintan directamente, sin lista virtual, y el desplazamiento es el de la página (DEC-255). Desplazamiento horizontal en pantallas angostas |
| Tarjeta | De dato, de producto, de acceso rápido | Elevada con `--shadow-card`; la interactiva sube al pasar el cursor |
| Navegación | Riel (POS), barra lateral (módulos), paleta de comandos | La paleta es común a toda la plataforma |
| Indicador de conexión | En línea, sin internet, sincronizando, error de sincronización, sin servidor de sucursal | Con un clic muestra el detalle y los pendientes |
| Tecla | — | Rótulo de atajo |
| Estado vacío | Sin datos, sin resultados, error | Siempre ofrece la siguiente acción |
| Esqueleto | Líneas, filas | Para la carga. Nunca bloquea la pantalla completa |

**Excepción a DEC-255: la venta de mostrador (IT-515, DEC-262).** Es la única pantalla con alto propio: ocupa el alto visible del área de trabajo y cada columna se desplaza dentro. Los renglones del ticket se desplazan dentro de él, y el total (`--text-display`) y «Cobrar» (único primario del ticket) quedan siempre a la vista, a 1366 × 768 y a 1920 × 1080. El renglón es compacto, de dos filas: descripción, código, precio unitario e importe; debajo, cantidad, insignias, «Descuento o precio» y «Quitar». La etiqueta de la cantidad no se ve, pero el lector de pantalla la lee. El cliente va en una tarjeta con el crédito disponible resumido. Los resultados de la búsqueda van en una tabla con código, descripción, existencia y precio, si la búsqueda los manda.

**Excepción a DEC-255: rutas de taller en tableta (DEC-300 D4, 2026-12-23, Ortega; P-31, FR-TAL-048, CP-TAL-54).** El ancho mínimo de 960 px (`--ancho-minimo`, DEC-255) baja **solo en las rutas de taller y solo en tableta**, de modo que recepción, diagnóstico y actividades se usen a 768 px sin barra horizontal y con los botones de la cabecera y del riel a la vista. La rejilla de esas rutas es la del prototipo de diseño aprobado, con el riel de 76 px; el resto de la aplicación conserva el mínimo de 960 px. No es una reducción de la vista de escritorio (la de 768 a 1023 px es diseño propio, §3.4). **Pendiente de Ortega:** la medida exacta del mínimo (la recomendación del coordinador es 768 px) y el token de tableta; hasta que se fijen no se cambia `tokens.css` ni el cascarón. Después se revisan los recorridos de las demás áreas para comprobar que no cambian.

## 5. Patrones

| Patrón | Cómo funciona | Dónde se usa |
|---|---|---|
| Búsqueda principal | Un solo campo para todo tipo de código y texto: código de barras, SKU, número de parte, OEM, descripción, marca o vehículo. Enter actúa sobre el primer resultado | POS, consulta móvil |
| Lista con panel de detalle | La lista no se pierde al abrir el detalle | Productos, clientes, órdenes, compras, proveedores |
| Filtros como fichas | Cada filtro activo es una ficha que se quita con un clic | Todos los listados |
| Acciones masivas | La barra aparece solo con selección; las acciones peligrosas piden confirmación | Productos, precios, inventarios |
| Edición rápida | Campo en la fila o en un panel lateral. Se guarda de forma explícita y queda en bitácora (BR-CORE-003) | Catálogos |
| Autorización en línea | Supervisor, PIN y motivo dentro del mismo diálogo (BR-CORE-004) | Descuentos, cancelaciones, devoluciones, corte con diferencia |
| Confirmación | Diálogo solo para lo irreversible; lo reversible se deshace desde el aviso | Cancelar venta, cerrar turno |
| Estado de conexión | Indicador siempre visible, y aviso en el área de trabajo cuando el cambio afecta la tarea | Toda la plataforma |
| Navegación contextual | Del ticket a existencias, del cliente a su ficha, de la orden al taller | POS y módulos |

## 6. Distribución por módulo

Un módulo nuevo empieza eligiendo una distribución de esta tabla. Solo agrega componentes al sistema si ninguno de los existentes le sirve.

| Módulo | Distribución | Componentes y patrones principales |
|---|---|---|
| POS (punto de venta) | Riel de iconos, búsqueda principal, resultados y ticket fijo a la derecha | Búsqueda principal, tabla compacta o tarjetas, contador, diálogo de cobro, indicador de conexión |
| VEN (ventas y cotizaciones) | Lista y documento | Tabla de datos, filtros, insignias de estado |
| TER y CRM (clientes y seguimiento) | Lista y ficha, con la actividad en línea de tiempo | Tabla de datos, pestañas, insignias, tarjetas de dato, autorización en línea para crédito |
| Prospectos (CRM, V1) | Tablero por etapa o lista | Tarjeta, filtros, acciones masivas |
| CAT y AUT (productos y catálogos) | Lista con panel de detalle | Tabla de datos, filtros, acciones masivas, edición rápida |
| INV (inventarios) | Lista y documento: conteo, ajuste, traspaso | Tabla de datos, contador, autorización en línea, insignias de existencia |
| COM (compras y proveedores) | Documento con líneas, como el ticket | Búsqueda principal, tabla de datos, avisos de recepción parcial |
| TAL (taller) | Tablero de órdenes por estado y ficha de orden | Tarjeta, insignia de estado, línea de tiempo, panel lateral de refacciones |
| FIN (finanzas operativas) | Tablas densas y totales | Tabla de datos, cifras tabulares, filtros por periodo |
| REP (reportes) | Tarjetas de indicador y tablas | Tarjeta, tabla de datos, exportación |
| CORE y administración | Formularios cortos y matrices de permisos | Campo, pestañas, confirmación |

Navegación:

- **En el POS:** un riel de iconos con Venta, Ventas, Existencias, Taller (solo cobro), Caja, Catálogo y Clientes.
- **En los módulos administrativos:** una barra lateral agrupada en Comercial, Operación, Taller y Administración.
- **Comunes a los dos:** la paleta de comandos, las notificaciones, el indicador de conexión y el usuario.

## 7. Teclado

| Atajo | Acción |
|---|---|
| `F2` | Buscar producto |
| `F3` | Buscar cliente; se intercepta la búsqueda en la página del navegador |
| `F4` | Consultar precio |
| `F8` | Suspender la venta |
| `F9` | Cobrar |
| `Alt+G` | Guardar cotización (DEC-201, IT-166, PR 110) |
| `Alt+U` | Facturar, donde está el botón (DEC-201, IT-166, PR 110) |
| `Alt+D` | En la venta: «Descuento o precio» de la última línea, con el cursor en el campo (IT-515, DEC-262) |
| `Alt+E` | En la venta: ventas en espera; la lista se recorre con ↑↓ y Enter recupera (IT-515, DEC-262) |
| `↑` `↓` | En la búsqueda de la venta: marcar una fila de los resultados (IT-515, DEC-262) |
| `Enter` | En la búsqueda: el código va a la cola de lectura y se agrega si hay un solo resultado; con varios, se pide elegir. Si se marcó una fila con ↑↓, agrega esa fila (IT-515, DEC-262). En el cobro: confirmar. Tras confirmar: abrir una venta nueva con el foco en la búsqueda |
| `Esc` | Cerrar el panel o el diálogo abierto |
| `Ctrl K` | Paleta de comandos |

Reglas:

- **Confirmado (DEC-194, SC-018):** `F4` consulta precio; cotizar y facturar, fuera de las teclas reservadas.
- **DEC-201 (IT-166, PR 110):** cotizar con `Alt+G` y facturar con `Alt+U`.
- **Teclas reservadas:** no se usan `F1` (ayuda), `F5` (recargar), `F6` (barra de direcciones), `F7` (navegación con cursor), `F10`, `F11` ni `F12`.
- **Alcance:** los atajos son globales. Los administra un solo servicio, con tres alcances: global, pantalla y diálogo, y el diálogo abierto tiene prioridad.
- **Venta en efectivo:** se hace con `F9` y luego Enter. Desde IT-515 (DEC-262) el efectivo no viene escrito: el foco queda en él y, sin ningún importe capturado, Enter cobra el total en efectivo exacto (el botón lo dice). Así se cumple NFR-USA-01.
- **Cobro (IT-515, DEC-262):** un recuadro grande dice si falta, si está completo, el cambio o que un pago que no es efectivo se pasa, con una barra de avance. Cada forma de pago tiene «Poner lo que falta» y su folio de aprobación en la misma línea. El botón dice cuánto falta o cuánto se cobra. Un pago que no es efectivo no pasa de lo que falta y el cambio solo sale del efectivo; en un cobro parcial, un importe menor sigue siendo válido.
- **Lector:** nunca pulsa flechas. Por eso Enter solo usa la fila marcada si se marcó a mano y el campo dice lo mismo que se buscó; si no, la lectura entra a la cola como siempre.
- **Escáner de código de barras:** actúa como teclado y termina con Enter (`integraciones.md`). Por eso el foco vuelve a la búsqueda después de cada acción.
- **Pendiente de validar:** la lista se prueba en el sistema operativo y el navegador reales de las cajas antes de fijarla en una especificación (NFR-COM-02, PENDIENTE).

## 8. Operación sin conexión en la interfaz

Esta sección es coherente con ADR-012 y DEC-038.

| Estado | Qué ve el usuario | ¿Bloquea? |
|---|---|---|
| En línea | Indicador verde | No |
| Sin internet | Aviso ámbar. La confirmación de venta dice «Confirmada en sucursal · pendiente de enviar a central» | No: se sigue vendiendo |
| Sincronizando | Indicador azul con los pendientes | No |
| Error de sincronización | Aviso rojo con «Reintentar» | No |
| Sin servidor de sucursal | No se puede cobrar; lo capturado se conserva en memoria | Sí, el cobro |

La terminal no guarda datos de negocio. Una venta registrada en la sucursal nunca se presenta como consolidada en central.

## 9. Accesibilidad

- Se usan elementos nativos: `button`, `a` e `input` con `label`. Nunca un clic sobre un contenedor no enfocable.
- El foco es visible en todo control, con el token `--focus`.
- Diálogos y paneles atrapan el foco y lo devuelven al cerrarse.
- Los avisos de estado van en una región `aria-live="polite"`; los errores que bloquean, en `role="alert"`.
- Ningún estado se comunica solo con color.
- Se respeta la preferencia «reducir movimiento».
- Objetivos táctiles de 44 px como mínimo con puntero grueso, y de 48 px en las acciones de venta en tablet.
- Ningún mensaje de error es técnico: dice qué pasó y qué hacer (NFR-USA-04).

## 10. Cómo se verifica

| Qué | Cómo | Cuándo |
|---|---|---|
| Tokens | Una prueba compara los pares de contraste de `tokens.css` cuando cambian | Desde IT-002 |
| Componentes | Una prueba por estado: normal, foco, error, deshabilitado, vacío, cargando | Al construir cada componente |
| Accesibilidad | Análisis automático en la integración continua y revisión manual con teclado | En cada iteración con interfaz |
| Flujos de punta a punta | Venta de mostrador de tres productos y cobro de una orden, solo con teclado, en un navegador automatizado | Cuando existan SPEC-VEN-001 y SPEC-POS-001 construidas |
| Uso real | Cronometrar una venta con dos o tres cajeros del cliente de validación | Antes de liberar E1. Recomendado antes de construir el POS |

El punto 12 de la Definition of Done (`07-backlog/definition-of-done.md`) se revisa contra este documento.

## 11. Trazabilidad

| Elemento | Relación |
|---|---|
| NFR-USA-01 | Venta con teclado: sección 7 |
| NFR-USA-03 | Escritorio, tablet y teléfono: sección 3.4 |
| NFR-USA-04 | Mensajes de error: secciones 4 y 9 |
| NFR-USA-05 | Contraste: sección 3.1. El requisito conserva su estado y su entrega |
| NFR-USA-06 | Español de México, cifras tabulares y formatos: sección 3.2 |
| DEC-038, ADR-012 | Sin conexión: sección 8 |
| BR-CORE-003, BR-CORE-004 | Edición rápida con bitácora y autorización en línea: sección 5 |
| SPEC-VEN-001, SPEC-POS-001 | Su fila «Interfaz» se diseña con este documento |
| `arquitectura-modular.md` §8 | La biblioteca `ui` de `src/frontend/` implementa los tokens y componentes |

## 12. Cambios

Este documento está bajo control de cambios (`10-sdd/control-cambios.md`):

- Un token, un componente o un patrón nuevo, o el cambio de uno existente, se pide con una solicitud de cambio y lo aprueba el dueño del producto.
- Después se actualizan, en el mismo cambio, este documento, `tokens.css` y la referencia visual.
