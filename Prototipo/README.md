# Prototipo de interfaz — POS y Design System

Exploración de diseño UX/UI del punto de venta de la plataforma ERP + CRM, hecha con Claude Design el 2026-11-30.

**Estado: APROBADO** por el dueño del producto el 2026-11-30 (DEC-065) como referencia visual oficial: bajo esta línea se diseña todo el sistema. No es la implementación del POS ni cambia la arquitectura funcional: entra a la construcción por especificaciones aprobadas y la iteración de la aplicación web (ver §12).

## Cómo verlo

- **Prototipo en línea:** https://claude.ai/artifact/Qg9RPA24nNeu3JZafQqd6o
  - El enlace es privado: solo lo abre su dueño. Para que otra persona lo vea hay que compartirlo desde el menú *Share* de la página.
  - En el canvas, pulsa *Play* sobre «POS — escritorio (interactivo)» para recorrer el flujo. «Catálogo de productos» y «Clientes» también son interactivos.
- **Fuentes en este repositorio:** `project/` contiene el canvas tal como lo guarda Claude Design (`canvas.json` y un archivo `.dc.html` por pantalla). Esos archivos dependen del entorno de Claude Design para renderizarse; no son páginas HTML independientes.

## Qué contiene

| Pantalla | Archivo | Tipo |
|---|---|---|
| POS — escritorio | `project/Main.dc.html` | Interactivo, modo claro y oscuro |
| POS — tablet táctil | `project/Tablet.dc.html` | Estático |
| Móvil — precio y existencias | `project/Movil.dc.html` | Estático, en modo oscuro |
| Catálogo de productos | `project/Catalogo.dc.html` | Interactivo, modo claro y oscuro |
| Clientes (CRM) | `project/Clientes.dc.html` | Interactivo |
| Design System | `project/DesignSystem.dc.html` | Estático |

Documentos:

| Documento | Contenido |
|---|---|
| Este archivo | Concepto, justificación, vistas, flujos, navegación, responsive, funciones simuladas, evaluación y segunda iteración, recomendaciones |
| `refaccionarias-platform/docs/04-architecture/diseno-interfaz.md` | Design System normativo, en el expediente (SC-003): tokens, componentes, patrones y cómo reutilizarlos en cada módulo. `design-system/DESIGN-SYSTEM.md` remite a él |
| `design-system/tokens.css` | Los tokens como variables CSS, modo claro y oscuro |
| `GUIA-ANGULAR.md` | Cómo implementarlo en Angular: estructura, librerías, atajos, accesibilidad, operación sin conexión |

## 1. Concepto visual

**Aplicación de escritorio comercial, no página administrativa.** Mezcla tres referencias, sin copiar ninguna:

- de los POS comerciales, la agilidad: búsqueda como centro, ticket siempre visible, cobro en dos pasos;
- de las herramientas de productividad modernas, la limpieza: neutros, una sola acción primaria por zona, paleta de comandos;
- de los tableros financieros, la claridad de datos: tablas densas, cifras tabulares, estados en insignias.

Tres reglas gobiernan todo:

1. El POS prioriza la velocidad de venta, no la cantidad de información visible.
2. CRM y módulos administrativos reutilizan el lenguaje visual, no la distribución del POS.
3. Todo funciona con mouse, teclado y pantalla táctil.

## 2. Justificación

| Decisión | Por qué |
|---|---|
| Búsqueda de 52 px arriba y al centro | Es la acción más frecuente. Acepta código de barras, SKU, número de parte, OEM, descripción, marca o vehículo en un solo campo, sin elegir antes el tipo |
| Ticket fijo a la derecha | El cajero nunca pierde de vista qué lleva la venta ni el total |
| Resultados en lista compacta por defecto, con opción de tarjetas | En refaccionaria se buscan muchos números de parte seguidos; la lista muestra 8–10 resultados sin desplazarse. Las tarjetas sirven en tablet o para quien busca por imagen |
| Riel de iconos de 76 px en el POS; barra lateral de 232 px en módulos administrativos | El POS no regala ancho a la navegación; los módulos administrativos sí necesitan ver todas sus secciones |
| Un solo color de acento (azul) y color semántico solo para estados | Cuando el rojo y el ámbar aparecen, significan algo: existencia insuficiente, error, bloqueo |
| Cifras tabulares e importe total de 30 px | Los montos se comparan de un vistazo y el total es lo más visible del ticket |
| Códigos en tipografía monoespaciada | Distingue 0 de O y 1 de I al dictar un número de parte |
| Panel lateral para consultar, diálogo centrado para decidir | Consultar un producto o un cliente no saca de la venta; descontar y cobrar exigen atención |
| Estado de conexión siempre visible y con texto | Distingue «sin internet» (la sucursal sigue vendiendo) de «sin servidor de sucursal» (no se puede cobrar), como fija la arquitectura local-first del expediente |

## 3. Identidad: color y tipografía

Resumen; el detalle está en `refaccionarias-platform/docs/04-architecture/diseno-interfaz.md`.

- **Neutros grafito** para fondo, superficies, bordes y texto.
- **Acento:** azul eléctrico, `#1F4FD1` en claro y `#3D6BF0` en oscuro.
- **Semánticos:** verde, ámbar, rojo, y azul informativo. Solo para estados, siempre con texto, y distintos también en claridad, no solo en tono.
- **Contraste:** todos los pares de texto superan 4.5:1 (calculado con la fórmula WCAG 2.x).
- **Tipografía:** Inter para la interfaz, con cifras tabulares, y JetBrains Mono para códigos. Ambas con licencia libre (SIL Open Font License).

## 4. Vistas incluidas

Las 18 vistas pedidas, y dónde está cada una:

| # | Vista | Dónde |
|---|---|---|
| 1 | Pantalla principal del POS | POS escritorio, al abrir: operaciones rápidas, más vendidos, ticket |
| 2 | Búsqueda de productos | Campo principal; normaliza códigos y tolera un error de captura |
| 3 | Resultados de búsqueda | Lista compacta o tarjetas, con coincidencia por número de parte, OEM o aplicación y aviso de equivalentes |
| 4 | Producto seleccionado | Panel lateral: precio, códigos, ubicación, aplicación, existencia en la red, equivalentes |
| 5 | Carrito con varios productos | Carga inicial de la venta |
| 6 | Selección de cliente | Panel lateral «Buscar» con crédito, RFC, descuento y últimas compras |
| 7 | Registro rápido de cliente | Panel lateral «Nuevo cliente», con validación |
| 8 | Aplicación de descuento | Botón «Descuento» en una línea; más de 5 % pide autorización |
| 9 | Selección de forma de pago | «Cobrar» |
| 10 | Pago mixto | En «Cobrar», agregando pagos de distintas formas |
| 11 | Confirmación de venta | Al confirmar el cobro |
| 12 | Consulta de ventas | Riel lateral → Ventas |
| 13 | Existencias por sucursal | Riel lateral → Existencias, o desde el producto |
| 14 | Apertura y corte de caja | Riel lateral → Caja |
| 15 | Órdenes de servicio | Riel lateral → Taller |
| 16 | Cobro de una orden de taller | Taller → OS-0012 → «Cobrar en caja» |
| 17 | Errores y estados vacíos | Búsqueda sin resultados, venta vacía, existencia insuficiente, error de pago, formulario con error, catálogo sin resultados |
| 18 | Sin conexión | Píldora de conexión de la barra superior: cada clic muestra uno de los cinco estados |

Además: paleta de comandos (`Ctrl K`), notificaciones, modo oscuro, catálogo de productos con acciones masivas y panel de detalle, ficha de cliente con actividad, adaptación a tablet y vista móvil.

## 5. Flujos de interacción

**Venta de mostrador**, el camino más corto:

1. Escribir o escanear en la búsqueda.
2. Enter agrega el primer resultado; el ticket se actualiza.
3. `F9` o «Cobrar» abre el cobro con el total ya escrito como efectivo.
4. Enter confirma.
5. Enter de nuevo abre una venta limpia con el foco en la búsqueda.

**Venta con cliente, descuento y pago mixto:** `F3` cliente → «Descuento» en la línea (con autorización si supera el límite) → «Cobrar» → agregar crédito y efectivo → confirmar.

**Existencia insuficiente:** la línea muestra el aviso y tres salidas: ajustar a lo disponible, ver otras sucursales, o pedido con anticipo. «Cobrar» queda deshabilitado hasta decidir, como exige la regla BR-VEN-003 del expediente.

**Cobro de orden de taller:** Taller → elegir orden lista para entrega → «Cobrar en caja».

- Las líneas llegan bloqueadas, con el anticipo ya aplicado.
- Un aviso recuerda que las refacciones salieron del inventario al entregarse al técnico y que el cobro no mueve inventario (BR-TAL-010).
- El POS no recibe, no diagnostica ni asigna técnicos: eso sigue en el módulo de Taller.

**Sin conexión:**

| Estado | Qué ve el cajero |
|---|---|
| Sin internet | Aviso ámbar; se sigue vendiendo. La confirmación dice «Confirmada en sucursal · pendiente de enviar a central» |
| Error de sincronización | Aviso rojo con «Reintentar» |
| Sin servidor de sucursal | No se puede cobrar; lo capturado se conserva |

Así una venta registrada en la sucursal nunca se confunde con una consolidada en central.

## 6. Navegación

```text
POS (riel de iconos)                Módulos administrativos (barra lateral)
├─ Venta  ← pantalla principal      ├─ Comercial: Punto de venta, Ventas y cotizaciones, Clientes, Prospectos y CRM
├─ Ventas                           ├─ Operación: Productos, Inventarios, Compras, Proveedores
├─ Existencias                      ├─ Taller: Órdenes de servicio, Vehículos
├─ Taller (solo cobro)              └─ Administración: Finanzas, Reportes, Usuarios y permisos
├─ Caja
├─ Catálogo → módulo Productos
└─ Clientes → módulo Clientes
Común a ambos: paleta de comandos (Ctrl K), notificaciones, estado de conexión, usuario.
```

## 7. Diseño responsive

| Ancho | Comportamiento |
|---|---|
| ≥ 1366 px (escritorio, prioridad) | Búsqueda y ticket lado a lado; tabla de resultados completa. Diseñado sobre 1440 × 900. A 1366 × 768 no se ha comprobado visualmente |
| 1024–1365 px | El ticket conserva al menos 340 px; las columnas de la tabla se comprimen |
| 768–1023 px (tablet) | Ver «POS — tablet táctil»: categorías en fichas, tarjetas, controles de 48 px o más, cobro de 64 px, acciones frecuentes abajo |
| < 768 px (móvil) | No se replica el POS. Solo consulta de precio y existencias, escaneo, cotización rápida y aprobación de autorizaciones (ver «Móvil») |

**Pantalla táctil:**

- Objetivos de 44 px como mínimo en tablet y de 48 px en las acciones de venta.
- Deslizar una línea a la izquierda la elimina; mantenerla presionada abre descuento y nota.
- Sin acciones que dependan del puntero sobre un elemento.

## 8. Atajos de teclado

| Atajo | Acción | Validación |
|---|---|---|
| `F2` | Buscar producto | Sin conflicto conocido |
| `F3` | Buscar cliente | En el navegador abre «Buscar en la página»; se intercepta |
| `F4` | Consulta de precio | Sin conflicto en la aplicación instalada |
| `F8` | Suspender venta | Sin conflicto conocido |
| `F9` | Cobrar | Sustituye al `F6` propuesto |
| `Enter` | Confirmar el cobro y abrir la venta nueva | — |
| `Esc` | Cerrar panel o diálogo | — |
| `Ctrl K` | Paleta de comandos | — |

- **`F6` se descarta:** en los navegadores mueve el foco a la barra de direcciones.
- **Pendiente de validar** en la aplicación instalada y en el sistema operativo real de las cajas, que el expediente aún no define (NFR-COM-02).
- **En el prototipo** los atajos funcionan con el foco en la búsqueda, porque el canvas de diseño no admite atajos globales. En la implementación serán globales (ver `GUIA-ANGULAR.md`).

## 9. Funcionalidades simuladas

Nada de esto registra, cobra ni sincroniza:

- **Datos:** todos son ficticios: productos, marcas (Ferromax, TracPro, Balcor, Dynaflex, Filtrac), números de parte, OEM, precios, existencias, clientes, RFC enmascarados, folios y órdenes.
- **Venta y cobro:** el cálculo de totales, IVA, descuentos, pagos, cambio y existencia insuficiente funciona solo en memoria. El folio es un contador local.
- **Estados de conexión:** se cambian a mano con la píldora.
- **Autorización de descuento:** acepta cualquier PIN de 4 dígitos.
- **Registro de cliente:** solo vive en la sesión.
- **Acciones sin efecto real:** imprimir, enviar ticket, facturar, devolver, cancelar, cerrar turno, traspasos, cotización, ventas suspendidas, importar y guardar productos. Muestran un aviso que explica qué pasaría.
- **Imágenes:** las fotografías de producto son marcadores.
- **Fuentes:** el prototipo carga Inter y JetBrains Mono desde Google Fonts. El producto debe incluirlas en la aplicación para funcionar sin internet.

## 10. Evaluación y segunda iteración

Se evaluó la primera versión con los diez criterios pedidos y se corrigió antes de entregar:

| Criterio | Hallazgo en la primera versión | Cambio en la segunda |
|---|---|---|
| Velocidad de operación | Una venta en efectivo pedía «Agregar pago» y luego «Confirmar» | El importe escrito cuenta como pago al confirmar; venta en efectivo: `F9` → Enter |
| Velocidad de operación | Tras confirmar, había que volver a la búsqueda con el ratón | «Nueva venta» toma el foco; Enter abre la venta limpia con el foco en la búsqueda |
| Navegación por teclado | `Esc` no cerraba paneles ni diálogos | `Esc` cierra cualquier panel o diálogo abierto |
| Navegación por teclado | Los atajos solo eran rótulos | `F3`, `F4`, `F8` y `F9` funcionan desde la búsqueda; `Enter` en el importe agrega o confirma |
| Accesibilidad | Contrastes estimados a ojo | Contrastes calculados; todos superan 4.5:1 en ambos modos |
| Accesibilidad | Filas de catálogo con clic sobre un contenedor no enfocable | El clic quedó en el nombre, que es un botón |
| Claridad visual | — | Sin cambio: un solo primario por zona, total de 30 px, estados con texto |
| Jerarquía | — | Sin cambio: búsqueda → resultados → ticket → total → Cobrar |
| Facilidad de aprendizaje | — | Sin cambio: barra de estado con los atajos siempre visibles, avisos que dicen qué hacer |
| Jornadas largas | — | Sin cambio: modo oscuro, sin animaciones largas, densidad de escritorio |
| Adaptabilidad | — | Sin cambio: tablet y móvil como diseños propios |
| Consistencia y reutilización | — | Sin cambio: catálogo y clientes usan los mismos tokens y componentes con otra distribución |

**Lo que no se pudo evaluar:**

- No hubo prueba con usuarios.
- No se midieron tiempos reales de operación.
- No se probó con lector de pantalla.
- No se probó el escáner de código de barras real.

## 11. Recomendaciones UX

1. **Probar con dos o tres cajeros del cliente de validación** antes de aprobar: cronometrar una venta de mostrador de tres productos y un cobro de orden.
2. **Validar los atajos en las cajas reales**, con el sistema operativo y el navegador o la aplicación instalada que se usen.
3. **Tratar el escáner como teclado:** el foco debe volver a la búsqueda después de cada acción.
4. **No mostrar más columnas en la lista de resultados** sin quitar otra; la densidad actual es el límite para 1366 px.
5. **Decidir con el negocio** el límite de descuento por rol, la tolerancia del corte y si vendedor y cajero son la misma persona. El prototipo usa 5 % y $50 como valores de ejemplo (DP-26, DP-08).

## 12. Aprobación y siguientes pasos

Aprobado el 2026-11-30 (DEC-065).

1. Registrar la decisión en `refaccionarias-platform/docs/00-governance/registro-decisiones.md`. Hecho: DEC-065.
2. Llevar el Design System al expediente como documento de UX/UI. Hecho: `refaccionarias-platform/docs/04-architecture/diseno-interfaz.md` (SC-003).
3. Definir los componentes base en la biblioteca de Angular (`GUIA-ANGULAR.md`) dentro de la iteración de la aplicación web (IT-002 en `docs/estado.md`).
4. Usarlo como base visual de CRM, inventarios, compras, taller y demás módulos, siempre a través de especificaciones aprobadas.
