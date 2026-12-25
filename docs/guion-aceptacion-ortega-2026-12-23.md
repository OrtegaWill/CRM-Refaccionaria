# Guion de aceptación para Ortega (corte 2026-12-23)

> Lo prepara el coordinador refac4. Solo lista lo que ya está fusionado en `main` y se puede ver o tocar; **no lo he ejecutado yo en pantalla** (sin celular ni demo). Los pasos salen de las fichas y de los títulos de los PR. Cada punto: qué hacer, qué debe pasar, y en qué ficha está el criterio exacto. Datos ficticios; nada de timbrado productivo (DEC-295/296).
> Marca cada punto: ✅ pasa · ❌ falla (anota qué viste) · ➖ no aplica. Lo ❌ vuelve al coordinador como defecto, no como cambio de producto.

## A. Rediseño base (PR 637)
1. Entrar con un usuario con **contraseña temporal**: debe pedir el cambio de contraseña **antes** de mostrar Inicio, sin pantallas rotas ni mensajes de error de reportes o turno.
2. Inicio, menú lateral y tablas: colores, tipografía y paneles iguales al prototipo (`Prototipo/`). Revisa que un mismo componente (tabla, pestañas, botón) se vea igual en dos menús distintos.
3. **Celular (menos de 768 px) y barra inferior:** no pude probarlos. Revisa que el menú sea utilizable y que no haya texto cortado. Anota el modelo del equipo.

## B. Teclado completo (PR 653, 655, 659)
Sin usar el mouse, en CRM (prospectos, segmentos, etapas), Catálogo y Automotriz:
1. `Tab` recorre campos y botones en orden lógico; `Enter` guarda; `Esc` cierra el panel o diálogo y **devuelve el foco** al botón que lo abrió.
2. Tras guardar o recibir un error, lo capturado no se pierde.
3. Fichas con el criterio exacto: IT-816 (Catálogo), IT-817 (CRM), IT-818 (Automotriz).

## C. Portal: adoptar y unir altas urgentes (PR 649 y 654, IT-815)
Necesitas un usuario con permiso `syn.revision.resolver` y un alta urgente en estado «por revisar» (datos de prueba).
1. **Adoptar:** cambia solo un campo y una nota; debe guardar y mostrar el estado «adoptado». Los botones desaparecen o se desactivan.
2. **Unir:** el sustituto solo se elige de los que chocan; sin choque, «Unir» queda desactivado con su motivo. Pide confirmación antes de unir.
3. Si dos personas resuelven la misma alta, la segunda ve un aviso (conflicto) sin perder lo que escribió.

## D. Rediseño integrado (PR 676, 693, 700, 701 y 703)
> Lo agregó claude duet (IT-875). Cada criterio sale de lo que comprueban los recorridos `rediseno`, `tienda`, `facturacion`, `anticipos` y `taller` en GitHub, en PC (1366×800) y celular (390×844), con datos de demostración. No se probó en un celular físico ni con timbrado productivo.

**En todos los menús (revísalo en dos o tres pantallas de cada uno):**
1. **Pestañas y «Más opciones»:** las pestañas son las del prototipo, en su orden; las demás pantallas del menú están en «Más opciones» y todas abren. ✅/❌/➖
2. **Tablas:** encabezado de columnas fijo al bajar; desplazamiento propio horizontal y vertical; 50 filas por página con Primero, Anterior, Siguiente y Último compactos. ✅/❌/➖
3. **Tablas sin cortes (IT-871, PR 703):** ningún título de columna ni importe aparece cortado con «…»; un título largo se parte en dos líneas. Prueba una existencia negativa en Existencias: se ve la cifra completa y la insignia «Negativa». ✅/❌/➖
4. **Filtros:** cada combo de estado vuelve a «Todos» o «Todas» y la lista queda como estaba sin filtro; el cliente o proveedor se busca en un solo combo donde se escribe y aparecen coincidencias. ✅/❌/➖
5. **Fechas:** cada campo de fecha acepta escribirla o elegirla en el calendario; una fecha imposible (31/02) se rechaza con aviso junto al campo. ✅/❌/➖
6. **Botones y pantalla:** ningún botón tapado ni fuera de la pantalla, y sin desplazamiento lateral de la página, en PC y en celular. ✅/❌/➖
7. **Encabezado:** igual que antes del rediseño: logo y nombre, estatus, Comandos Ctrl K, avisos, usuario, tema oscuro, bloquear y cerrar sesión. ✅/❌/➖

**Por menú (pestañas a la vista; lo demás en «Más opciones»):**
8. **Venta:** ticket, tarjeta de cliente y botón Cobrar del prototipo; descuento, avisos y «Quitar» por renglón; cantidad editable escribiendo o con + y −. ✅/❌/➖
9. **Caja:** Mi turno, Pendientes de cobro, Turnos y Cajas. ✅/❌/➖
10. **Ventas:** Documentos, Cotizaciones, Devoluciones y Facturas (Facturas solo con Fiscal activo); Anticipos, En espera y Reglas de descuento en «Más opciones». El detalle de venta conserva su tabla de líneas y su desglose; el de factura, el panel «Comprobante fiscal». ✅/❌/➖
11. **Existencias:** Existencias, Ajustes y mermas, Traspasos, Conteos y Resurtido; Reservas y Negativos pendientes con «Todos» (IT-870). ✅/❌/➖
12. **Compras:** Compras, Sugerencia de compra, Órdenes de compra y Comparar cotizaciones. ✅/❌/➖
13. **Catálogo:** Conceptos, Partes por vehículo, Listas de precios e Importación. Conceptos tiene «Estado» con Activos, Inactivos y Todos (IT-870, cambio de servidor); Aplicaciones y Referencias cruzadas con «Todas». ✅/❌/➖
14. **Crédito:** Por cobrar, Crédito de clientes, Por pagar y Abonos. ✅/❌/➖
15. **Clientes:** Terceros, Unidades (con «Todas», IT-870) y Consumos por unidad. ✅/❌/➖
16. **Seguimiento:** Por seguir, Mis tareas, Oportunidades y Embudo; Por seguir y Mis tareas con «Todos» (IT-870). ✅/❌/➖
17. **Reportes:** la lista de reportes en fichas; cada uno abre su pantalla con sus filtros. ✅/❌/➖
18. **Administración:** Usuarios, PCs, Autorizaciones y Bitácora; con Fiscal activo, Configuración fiscal, Factura global y Cola y pendientes. ✅/❌/➖
19. **Taller (solo con su módulo activo, IT-872):** Tablero, Órdenes, Técnicos y bahías y Surtido. En Surtido, la línea elegida queda a la vista con el foco; al abrir una orden no aparece «Retomar» de un borrador anterior; la pestaña «Entrega» solo se ve en cierre, complementario o entrega. ✅/❌/➖

**Decisiones de Ortega (decididas, DEC-320 y su corrección del 2026-12-24; aplicadas en IT-888):** Por seguir > combo «Documento» con «Todos», que junta las fuentes por vigencia; botones a la derecha en los formularios (también en Taller; el asistente de Recepción sigue centrado); se acepta el clic extra de «Más opciones»; «Mis exportaciones» muestra solo las propias (la vista del administrador es IT-892, por validar); «(opcional)» solo donde el campo lo es (se agregó en la recepción de una compra); se conservan los dos nombres, «Factura consolidada» y «Factura global», porque son pantallas distintas; el encabezado muestra hasta cinco estatus y el resto en «Más»; en Venta, Enter con la búsqueda vacía no agrega nada (se agrega con doble clic o «Agregar»).

**Siguen pendientes de fusión (otro guion):** teclado en Taller (IT-824, PR 668), permisos 403 del portal (IT-822 e IT-827), huecos de dinero en Caja (IT-821), consolidado con documento de taller (IT-828), RFC duplicado con marca (IT-834) e indicadores de taller (IT-803).

## Pedido para la sesión de diseño (reenvíalo tal cual)
Para cerrar el rediseño necesito: (1) la lista y el orden de los menús que **faltan** (ya hay PR de base, Ventas, Caja, Existencias, Compras, Catálogo, Crédito, Clientes, Seguimiento, «Todos», Reportes y Administración; por revisar: Taller, Fiscal, Automotriz, Inventarios, Usuarios y permisos); (2) (ya confirmado por Ortega: eres la sesión «claude duet» y los PR de diseño son tuyos); (3) si `ui-indicador` y el estilo de panel de Ventas pasarán a `bibliotecas/ui` (el paquete inicial está en 499.79 kB de un tope de 500 kB). Mientras no haya respuesta, no abro ficha de consolidación.
