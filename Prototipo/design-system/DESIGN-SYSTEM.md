# Design System de la plataforma ERP + CRM

Versión 1.0 — 2026-11-30 — Estado: **APROBADO** (DEC-065). Es la línea de diseño de toda la plataforma.

Fuente visual: artboard «Design System» del prototipo (`../project/DesignSystem.dc.html`). Tokens en código: `tokens.css`.

## 1. Principios

1. **Velocidad antes que información.** Cada pantalla muestra lo necesario para su tarea principal; el detalle se abre a un clic, en un panel, sin perder el contexto.
2. **Mismo lenguaje, otra distribución.** Todos los módulos comparten tokens, componentes y patrones. La distribución se elige por la tarea: el POS es búsqueda y ticket; un catálogo es lista y detalle; un tablero es tarjetas.
3. **Mouse, teclado y tacto.** Toda acción frecuente tiene atajo y un objetivo táctil suficiente.
4. **El color significa algo.** Neutros para la estructura, un acento para la acción, y color semántico solo para estados, siempre acompañado de texto.
5. **El estado del sistema siempre está a la vista.** Conexión, sincronización, turno de caja y usuario no se esconden en menús.

## 2. Tokens

Todos los valores están en `tokens.css`. Un componente nunca usa un hexadecimal suelto: si falta un token, se agrega aquí primero.

### 2.1 Color

| Token | Claro | Oscuro | Uso |
|---|---|---|---|
| `--bg` | `#F4F5F7` | `#0D0F12` | Fondo de la aplicación |
| `--surface` | `#FFFFFF` | `#15181D` | Paneles, tarjetas, tablas |
| `--surface-2` | `#F7F8FA` | `#1A1E24` | Encabezados de tabla, hover |
| `--surface-3` | `#EEF0F3` | `#222730` | Controles neutros, marcadores |
| `--border` | `#E2E5EA` | `#2A3038` | Bordes y separadores |
| `--border-strong` | `#CDD2D9` | `#3B424C` | Bordes en hover, teclas |
| `--text` | `#111418` | `#ECEEF1` | Texto principal |
| `--text-2` | `#4B5563` | `#B9BFC8` | Texto secundario |
| `--text-3` | `#5F6672` | `#9AA1AB` | Metadatos, encabezados de columna |
| `--primary` | `#1F4FD1` | `#3D6BF0` | Acción principal, selección, foco |
| `--ok` / `--ok-soft` | `#13703A` / `#E6F4EC` | `#63D493` / `#11291B` | Disponible, enviado, confirmado |
| `--warn` / `--warn-soft` | `#8F4C00` / `#FFF1DE` | `#F5B451` / `#2E2210` | Poca existencia, pendiente, decisión requerida |
| `--danger` / `--danger-soft` | `#B42318` / `#FDECEA` | `#FF8F85` / `#351715` | Sin existencia, error, bloqueo, destructivo |
| `--primary-text` / `--primary-soft` | `#1B44B8` / `#EAF0FF` | `#9DB9FF` / `#1A2648` | Información, descuento aplicado, fila seleccionada |

Todos los pares de texto superan 4.5:1 (WCAG 2.x). El modo oscuro no es una inversión: sus semánticos son más claros y menos saturados para no deslumbrar en jornadas largas.

### 2.2 Tipografía

| Token | Valor | Uso |
|---|---|---|
| `--text-display` | Inter 700, 30 px | Total del ticket, montos clave |
| `--text-title` | Inter 700, 20 px | Título de pantalla |
| `--text-heading` | Inter 600, 15 px | Títulos de panel y diálogo |
| `--text-body` | Inter 400, 13 px | Texto, tablas, formularios |
| `--text-small` | Inter 400, 11.5 px | Metadatos |
| `--text-label` | Inter 600, 11 px, mayúsculas | Encabezados de columna, etiquetas de sección |
| `--text-code` | JetBrains Mono 400, 12 px | SKU, número de parte, OEM, folios |

Todo importe usa cifras tabulares (`.num`). Las dos familias tienen licencia SIL Open Font License y deben ir incluidas en la aplicación, no cargarse de internet.

### 2.3 Espaciado, radios, elevación, tamaños

- Espaciado en escala de 4: 4, 8, 12, 16, 20, 24, 32, 48.
- Radios: 7 (controles pequeños), 8 (controles), 12 (tarjetas, tablas), 16 (tarjetas táctiles), píldora.
- Elevación (dos capas: sombra de contacto + sombra difusa): `--shadow-card` en toda tarjeta, contenedor de tabla, barra de pestañas y tarjeta de operación; `--shadow-card-hover` en tarjetas interactivas al pasar el cursor (suben 2 px; sin movimiento con «reducir movimiento»); `--shadow-panel` / `--shadow-panel-r` en paneles fijos (venta en curso, lista de órdenes); `--shadow-pop` en diálogos y paneles laterales. Ajuste del 30 nov 2026 con la referencia `../referencias/estilo-tarjetas.jpg` (solo el estilo de tarjeta).
- Controles: 28 (compacto), 36 (normal), 44 (táctil), 54 (acción principal del POS).
- Estructura: riel del POS 76 px; barra lateral administrativa 232 px; barra superior 52 px; barra de estado 30 px; ticket 400 px.
- Breakpoints: escritorio ≥ 1366, compacto 1024–1365, tablet 768–1023, móvil < 768.
- Movimiento: 120–180 ms, solo para continuidad; desactivado con «reducir movimiento».

## 3. Componentes

| Componente | Variantes y estados | Notas |
|---|---|---|
| Button | primario, secundario, fantasma, destructivo; sm, md, táctil, principal; deshabilitado, foco | Un solo primario por zona. Icono + texto; solo icono exige `aria-label` |
| Input | normal, foco, error, deshabilitado; con prefijo de icono | Etiqueta arriba, error debajo con la acción para corregir |
| Search | principal (52 px) y de lista (34 px) | La principal normaliza códigos y tolera un error de captura; muestra su atajo |
| Select / Dropdown | simple, con búsqueda | Basado en el overlay del CDK; teclado completo |
| Segmented | 2–4 opciones | Vista lista/tarjetas, periodo, buscar/nuevo |
| Tabs | subrayado | Secciones de una ficha; nunca para navegar entre módulos |
| Stepper | táctil y compacto | Cantidades del ticket |
| Badge | ok, warn, danger, info, neutral | Siempre con texto; nunca solo un punto de color |
| Callout | ok, warn, danger, info | Aviso en línea que dice qué hacer |
| Toast | neutral | Confirmaciones no críticas, 3 s, región `aria-live` |
| Modal | centrado | Decidir o confirmar: descuento, cobro. Atrapa el foco; `Esc` cierra |
| Drawer | lateral derecho | Consultar o editar algo relacionado: producto, cliente. Conserva la pantalla de fondo |
| Data grid | encabezado, fila, fila seleccionada, selección múltiple, vacío, cargando | Filas de 50–62 px; cifras a la derecha; códigos en mono; desplazamiento horizontal en pantallas angostas |
| Card y tile | tarjeta de dato, tarjeta de producto, acceso rápido | Elevadas en reposo con `--shadow-card`; el tile interactivo sube con `--shadow-card-hover` |
| Navigation | riel (POS), barra lateral (módulos), paleta de comandos | La paleta es común a toda la plataforma |
| Connection pill | en línea, sin internet, sincronizando, error, sin servidor | Clic para ver el detalle y los pendientes |
| Kbd | — | Rótulo de atajo |
| Empty state | sin datos, sin resultados, error | Siempre ofrece la siguiente acción |
| Skeleton | líneas, filas | Para carga; nunca un bloqueo de pantalla completa |

## 4. Patrones

| Patrón | Cómo funciona | Dónde se usa |
|---|---|---|
| Búsqueda principal | Un campo para todo tipo de código y texto; Enter actúa sobre el primer resultado | POS, consulta móvil |
| Lista con panel de detalle | La lista no se pierde al abrir el detalle | Productos, clientes, órdenes, compras, proveedores |
| Filtros como fichas | Cada filtro activo es una ficha que se quita con un clic | Todos los listados |
| Acciones masivas | La barra aparece solo con selección; las acciones peligrosas piden confirmación | Productos, precios, inventarios |
| Edición rápida | Campo en la fila o panel lateral; guardar explícito; queda en bitácora | Catálogos |
| Autorización en línea | Supervisor, PIN y motivo dentro del mismo diálogo | Descuentos, cancelaciones, devoluciones, cierre de turno con diferencia |
| Confirmación | Diálogo solo para lo irreversible; lo reversible se deshace con un aviso | Cancelar venta, cerrar turno |
| Estado de conexión | Píldora siempre visible y aviso en el área de trabajo cuando cambia algo que afecta la tarea | Toda la plataforma |
| Navegación contextual | Del ticket a existencias, del cliente a su ficha, de la orden al taller | POS y módulos |

## 5. Reutilización por módulo

| Módulo | Distribución recomendada | Componentes y patrones principales |
|---|---|---|
| CRM y clientes | Lista y ficha; actividad en línea de tiempo | Data grid, tabs, badge, tarjetas de dato, autorización en línea para crédito |
| Prospectos | Tablero por etapa o lista | Card, filtros, acciones masivas |
| Productos y catálogos | Lista con panel de detalle | Data grid, filtros, acciones masivas, edición rápida |
| Inventarios | Lista y documento (conteo, ajuste, traspaso) | Data grid, stepper, autorización en línea, badges de existencia |
| Compras y proveedores | Documento con líneas, como el ticket | Búsqueda principal, data grid, callouts de recepción parcial |
| Taller | Tablero de órdenes por estado y ficha de orden | Card, badge de estado, timeline, drawer de refacciones |
| Finanzas | Tablas densas y totales | Data grid, cifras tabulares, filtros por periodo |
| Reportes | Tarjetas de indicador y tablas | Card, data grid, exportación |
| Administración | Formularios cortos y matrices de permisos | Input, tabs, confirmación |

Regla: un módulo nuevo empieza eligiendo una distribución de esta tabla y solo agrega componentes al sistema si ninguno existente sirve.
