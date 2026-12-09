# IT-481 — Validación (por completar en un navegador)

No se usó ningún navegador (no hay uno autorizado en el servidor). Lo que sí comprueban las pruebas automatizadas, con jsdom y sin medir pixeles:
- **Regla CSS** (`tabla.spec.ts`, `logo-empresa.spec.ts`): tarjeta con radio y `overflow:hidden`, fondo del encabezado hasta las esquinas, sin cebra, `.area-trabajo` sin `overflow`, riel pegajoso con `overflow-y:auto`, cabecera y barra de estado pegajosas, `min-width: var(--ancho-minimo)`, colores por variables.
- **Comportamiento** (`tabla.spec.ts`, `lista-inv-filas.spec.ts`): fila de 36 px por omisión y rango 32–62; 50 filas pintadas sin `cdk-virtual-scroll-viewport`; interruptor «Ver 50 filas» en la fila de controles; apagado = `floor(alto libre / 36)` filas, página 1 y pie recalculado; encendido = 50 filas; teclado y axe.
- **No comprobado en ninguna prueba:** que en pantalla haya ancho completo, altura completa, ausencia de franja vacía o de scroll interno. Todas las celdas siguientes están «por verificar en navegador» (1478×885, 1920×1080, 1280×720 y 1024×600; switch apagado y encendido).

Pantallas con interruptor «Ver 50 filas» (las que usan `ListaInv`, 40 en INV, VEN, POS, COM, FIN, REP, etc.): las demás con `ui-tabla` directo (CAT, TER, CRM, TAL, AUT, administración) tienen fila compacta, sin lista virtual y scroll de página, **sin interruptor** (su tamaño de página es propio de cada pantalla; irán en IT-485).

**Tabla nueva sin interruptor** (rutas con `ui-tabla` directo, todas «por verificar en navegador»): `/catalogo/conceptos`, `/catalogo/clasificaciones`, `/catalogo/impuestos`, `/catalogo/margenes`, `/catalogo/listas`, `/catalogo/precios`, `/catalogo/buscar` (resultados de partes), `/clientes/terceros`, `/clientes/unidades`, `/clientes/clasificaciones`, `/taller/ordenes`, `/seguimiento/cotizaciones`, `/seguimiento/oportunidades`, `/seguimiento/etapas`, `/seguimiento/indicadores`, `/seguimiento/tareas`, `/administracion/catalogos`, `/administracion/series`, `/administracion/bitacora`, `/administracion/parametros`, `/administracion/autorizaciones`.

| Módulo | Pantalla | Ruta | ¿Ancho completo? | ¿Altura completa? | ¿Franja vacía? | ¿Scroll interno? |
|---|---|---|---|---|---|---|
| Inicio | Inicio / Mis pendientes (CRM) | `` | por verificar en navegador | por verificar en navegador | por verificar en navegador | por verificar en navegador |
| Venta | Venta de mostrador | `/venta` | por verificar en navegador | por verificar en navegador | por verificar en navegador | por verificar en navegador |
| Ventas | Documentos | `/ventas/documentos` | por verificar en navegador | por verificar en navegador | por verificar en navegador | por verificar en navegador |
| Ventas | Cotizaciones | `/ventas/cotizaciones` | por verificar en navegador | por verificar en navegador | por verificar en navegador | por verificar en navegador |
| Ventas | Anticipos | `/ventas/anticipos` | por verificar en navegador | por verificar en navegador | por verificar en navegador | por verificar en navegador |
| Ventas | En espera | `/ventas/en-espera` | por verificar en navegador | por verificar en navegador | por verificar en navegador | por verificar en navegador |
| Ventas | Reglas de descuento | `/ventas/reglas` | por verificar en navegador | por verificar en navegador | por verificar en navegador | por verificar en navegador |
| Ventas | Facturas | `/ventas/facturas` | por verificar en navegador | por verificar en navegador | por verificar en navegador | por verificar en navegador |
| Caja | Mi turno | `/caja/turno` | por verificar en navegador | por verificar en navegador | por verificar en navegador | por verificar en navegador |
| Caja | Pendientes de cobro | `/caja/pendientes` | por verificar en navegador | por verificar en navegador | por verificar en navegador | por verificar en navegador |
| Caja | Turnos | `/caja/turnos` | por verificar en navegador | por verificar en navegador | por verificar en navegador | por verificar en navegador |
| Caja | Cajas | `/caja/cajas` | por verificar en navegador | por verificar en navegador | por verificar en navegador | por verificar en navegador |
| Existencias | Existencias | `/existencias/saldos` | por verificar en navegador | por verificar en navegador | por verificar en navegador | por verificar en navegador |
| Existencias | Verificación de saldos | `/existencias/verificacion` | por verificar en navegador | por verificar en navegador | por verificar en navegador | por verificar en navegador |
| Existencias | Reservas | `/existencias/reservas` | por verificar en navegador | por verificar en navegador | por verificar en navegador | por verificar en navegador |
| Existencias | Negativos pendientes | `/existencias/negativos` | por verificar en navegador | por verificar en navegador | por verificar en navegador | por verificar en navegador |
| Existencias | Valuación | `/existencias/valuacion` | por verificar en navegador | por verificar en navegador | por verificar en navegador | por verificar en navegador |
| Existencias | Almacenes | `/existencias/almacenes` | por verificar en navegador | por verificar en navegador | por verificar en navegador | por verificar en navegador |
| Existencias | Existencia inicial | `/existencias/apertura` | por verificar en navegador | por verificar en navegador | por verificar en navegador | por verificar en navegador |
| Existencias | Conteos | `/existencias/conteos` | por verificar en navegador | por verificar en navegador | por verificar en navegador | por verificar en navegador |
| Existencias | Conteo (detalle) | `/existencias/conteos/:id` | por verificar en navegador | por verificar en navegador | por verificar en navegador | por verificar en navegador |
| Existencias | Ajustes y mermas | `/existencias/ajustes` | por verificar en navegador | por verificar en navegador | por verificar en navegador | por verificar en navegador |
| Existencias | Traspasos | `/existencias/traspasos` | por verificar en navegador | por verificar en navegador | por verificar en navegador | por verificar en navegador |
| Existencias | Solicitudes a sucursales | `/existencias/solicitudes-red` | por verificar en navegador | por verificar en navegador | por verificar en navegador | por verificar en navegador |
| Existencias | Traspasos a sucursal | `/existencias/traspasos-red` | por verificar en navegador | por verificar en navegador | por verificar en navegador | por verificar en navegador |
| Existencias | Mínimos y máximos | `/existencias/minimos` | por verificar en navegador | por verificar en navegador | por verificar en navegador | por verificar en navegador |
| Existencias | Resurtido | `/existencias/resurtido` | por verificar en navegador | por verificar en navegador | por verificar en navegador | por verificar en navegador |
| Existencias | Sin movimiento | `/existencias/sin-movimiento` | por verificar en navegador | por verificar en navegador | por verificar en navegador | por verificar en navegador |
| Compras | Compras | `/compras/directas` | por verificar en navegador | por verificar en navegador | por verificar en navegador | por verificar en navegador |
| Compras | Sugerencia de compra | `/compras/sugerencia` | por verificar en navegador | por verificar en navegador | por verificar en navegador | por verificar en navegador |
| Compras | Requisiciones | `/compras/requisiciones` | por verificar en navegador | por verificar en navegador | por verificar en navegador | por verificar en navegador |
| Compras | Órdenes de compra | `/compras/ordenes` | por verificar en navegador | por verificar en navegador | por verificar en navegador | por verificar en navegador |
| Compras | Cotizaciones de proveedor | `/compras/cotizaciones` | por verificar en navegador | por verificar en navegador | por verificar en navegador | por verificar en navegador |
| Compras | Comparar cotizaciones | `/compras/comparacion` | por verificar en navegador | por verificar en navegador | por verificar en navegador | por verificar en navegador |
| Compras | Productos por proveedor | `/compras/productos-proveedor` | por verificar en navegador | por verificar en navegador | por verificar en navegador | por verificar en navegador |
| Compras | Historial de costos | `/compras/costos` | por verificar en navegador | por verificar en navegador | por verificar en navegador | por verificar en navegador |
| Crédito | Crédito de clientes | `/credito/clientes` | por verificar en navegador | por verificar en navegador | por verificar en navegador | por verificar en navegador |
| Crédito | Por cobrar | `/credito/por-cobrar` | por verificar en navegador | por verificar en navegador | por verificar en navegador | por verificar en navegador |
| Crédito | Por pagar | `/credito/por-pagar` | por verificar en navegador | por verificar en navegador | por verificar en navegador | por verificar en navegador |
| Crédito | Pagos a proveedores | `/credito/pagos-proveedor` | por verificar en navegador | por verificar en navegador | por verificar en navegador | por verificar en navegador |
| Crédito | Estado de cuenta | `/credito/estado-cuenta` | por verificar en navegador | por verificar en navegador | por verificar en navegador | por verificar en navegador |
| Crédito | Abonos | `/credito/abonos` | por verificar en navegador | por verificar en navegador | por verificar en navegador | por verificar en navegador |
| Crédito | Saldos a favor | `/credito/saldos-favor` | por verificar en navegador | por verificar en navegador | por verificar en navegador | por verificar en navegador |
| Crédito | Saldos iniciales | `/credito/saldos-iniciales` | por verificar en navegador | por verificar en navegador | por verificar en navegador | por verificar en navegador |
| Taller | Órdenes | `/taller/ordenes` | por verificar en navegador | por verificar en navegador | por verificar en navegador | por verificar en navegador |
| Taller | Orden de servicio | `/taller/ordenes/:id` | por verificar en navegador | por verificar en navegador | por verificar en navegador | por verificar en navegador |
| Taller | Recibir unidad | `/taller/recepcion` | por verificar en navegador | por verificar en navegador | por verificar en navegador | por verificar en navegador |
| Taller | Configuración del taller | `/taller/configuracion` | por verificar en navegador | por verificar en navegador | por verificar en navegador | por verificar en navegador |
| Catálogo | Conceptos | `/catalogo/conceptos` | por verificar en navegador | por verificar en navegador | por verificar en navegador | por verificar en navegador |
| Catálogo | Clasificaciones | `/catalogo/clasificaciones` | por verificar en navegador | por verificar en navegador | por verificar en navegador | por verificar en navegador |
| Catálogo | Impuestos | `/catalogo/impuestos` | por verificar en navegador | por verificar en navegador | por verificar en navegador | por verificar en navegador |
| Catálogo | Margen mínimo | `/catalogo/margenes` | por verificar en navegador | por verificar en navegador | por verificar en navegador | por verificar en navegador |
| Catálogo | Listas de precios | `/catalogo/listas` | por verificar en navegador | por verificar en navegador | por verificar en navegador | por verificar en navegador |
| Catálogo | Precios | `/catalogo/precios` | por verificar en navegador | por verificar en navegador | por verificar en navegador | por verificar en navegador |
| Catálogo | Importación | `/catalogo/importacion` | por verificar en navegador | por verificar en navegador | por verificar en navegador | por verificar en navegador |
| Catálogo | Buscar partes (AUT) | `/catalogo/buscar` | por verificar en navegador | por verificar en navegador | por verificar en navegador | por verificar en navegador |
| Catálogo | Partes por vehículo (AUT) | `/catalogo/vehiculos` | por verificar en navegador | por verificar en navegador | por verificar en navegador | por verificar en navegador |
| Catálogo | Aplicaciones (AUT) | `/catalogo/aplicaciones` | por verificar en navegador | por verificar en navegador | por verificar en navegador | por verificar en navegador |
| Catálogo | Referencias cruzadas (AUT) | `/catalogo/referencias-cruzadas` | por verificar en navegador | por verificar en navegador | por verificar en navegador | por verificar en navegador |
| Catálogo | Vínculos y números alternos (AUT) | `/catalogo/vinculos` | por verificar en navegador | por verificar en navegador | por verificar en navegador | por verificar en navegador |
| Catálogo | Versiones del catálogo (AUT) | `/catalogo/versiones` | por verificar en navegador | por verificar en navegador | por verificar en navegador | por verificar en navegador |
| Clientes | Terceros | `/clientes/terceros` | por verificar en navegador | por verificar en navegador | por verificar en navegador | por verificar en navegador |
| Clientes | Ficha del tercero | `/clientes/terceros/:id` | por verificar en navegador | por verificar en navegador | por verificar en navegador | por verificar en navegador |
| Clientes | Unidades | `/clientes/unidades` | por verificar en navegador | por verificar en navegador | por verificar en navegador | por verificar en navegador |
| Clientes | Clasificaciones y tipos de unidad | `/clientes/clasificaciones` | por verificar en navegador | por verificar en navegador | por verificar en navegador | por verificar en navegador |
| Clientes | Importar clientes y proveedores | `/clientes/importacion` | por verificar en navegador | por verificar en navegador | por verificar en navegador | por verificar en navegador |
| Seguimiento (CRM) | Mis tareas | `/seguimiento/tareas` | por verificar en navegador | por verificar en navegador | por verificar en navegador | por verificar en navegador |
| Seguimiento (CRM) | Cotizaciones | `/seguimiento/cotizaciones` | por verificar en navegador | por verificar en navegador | por verificar en navegador | por verificar en navegador |
| Seguimiento (CRM) | Prospectos | `/seguimiento/prospectos` | por verificar en navegador | por verificar en navegador | por verificar en navegador | por verificar en navegador |
| Seguimiento (CRM) | Oportunidades | `/seguimiento/oportunidades` | por verificar en navegador | por verificar en navegador | por verificar en navegador | por verificar en navegador |
| Seguimiento (CRM) | Embudo | `/seguimiento/embudo` | por verificar en navegador | por verificar en navegador | por verificar en navegador | por verificar en navegador |
| Seguimiento (CRM) | Etapas | `/seguimiento/etapas` | por verificar en navegador | por verificar en navegador | por verificar en navegador | por verificar en navegador |
| Seguimiento (CRM) | Equipo | `/seguimiento/equipo` | por verificar en navegador | por verificar en navegador | por verificar en navegador | por verificar en navegador |
| Seguimiento (CRM) | Indicadores | `/seguimiento/indicadores` | por verificar en navegador | por verificar en navegador | por verificar en navegador | por verificar en navegador |
| Reportes | Lista de reportes | `/reportes` | por verificar en navegador | por verificar en navegador | por verificar en navegador | por verificar en navegador |
| Reportes | Reporte (por clave) | `/reportes/:reporte` | por verificar en navegador | por verificar en navegador | por verificar en navegador | por verificar en navegador |
| Administración | Usuarios | `/administracion/usuarios` | por verificar en navegador | por verificar en navegador | por verificar en navegador | por verificar en navegador |
| Administración | Roles | `/administracion/roles` | por verificar en navegador | por verificar en navegador | por verificar en navegador | por verificar en navegador |
| Administración | Sucursales y empresa | `/administracion/sucursales` | por verificar en navegador | por verificar en navegador | por verificar en navegador | por verificar en navegador |
| Administración | PCs | `/administracion/pcs` | por verificar en navegador | por verificar en navegador | por verificar en navegador | por verificar en navegador |
| Administración | Autorizaciones | `/administracion/autorizaciones` | por verificar en navegador | por verificar en navegador | por verificar en navegador | por verificar en navegador |
| Administración | Bitácora | `/administracion/bitacora` | por verificar en navegador | por verificar en navegador | por verificar en navegador | por verificar en navegador |
| Administración | Parámetros | `/administracion/parametros` | por verificar en navegador | por verificar en navegador | por verificar en navegador | por verificar en navegador |
| Administración | Catálogos | `/administracion/catalogos` | por verificar en navegador | por verificar en navegador | por verificar en navegador | por verificar en navegador |
| Administración | Series de folios | `/administracion/series` | por verificar en navegador | por verificar en navegador | por verificar en navegador | por verificar en navegador |
| Administración | Módulos | `/administracion/modulos` | por verificar en navegador | por verificar en navegador | por verificar en navegador | por verificar en navegador |
| Administración | Configuración fiscal | `/administracion/fiscal` | por verificar en navegador | por verificar en navegador | por verificar en navegador | por verificar en navegador |
| Administración | Factura global | `/administracion/factura-global` | por verificar en navegador | por verificar en navegador | por verificar en navegador | por verificar en navegador |
| Administración | Cola y pendientes (fiscal) | `/administracion/cola-fiscal` | por verificar en navegador | por verificar en navegador | por verificar en navegador | por verificar en navegador |
| Sin módulo | Módulo no disponible en esta PC | `//modulo-no-admitido` | por verificar en navegador | por verificar en navegador | por verificar en navegador | por verificar en navegador |
| Sin módulo | Activar esta computadora (sin sesión) | `/—` | por verificar en navegador | por verificar en navegador | por verificar en navegador | por verificar en navegador |
| Sin módulo | Inicio de sesión (sin sesión) | `/—` | por verificar en navegador | por verificar en navegador | por verificar en navegador | por verificar en navegador |
