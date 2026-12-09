# Inventario de pantallas (base de la tabla de validación; sin validar)

Fuente: `refaccionarias-platform/src/frontend/aplicacion/src/app/**` (`app.routes.ts` y los `rutas.ts` de cada módulo), rama `origin/main` b48ed01a.
Todas las rutas existen solo con su bandera encendida (`venPos`, `inv`, `terCat`, `com`, `fin`, `rep`, `crm`, `taller`, `fis`, `core002`, `pcConParDeClaves`) y con permiso de sección. Las columnas de validación están vacías a propósito.

Columnas: ¿ancho completo? · ¿altura completa? · ¿franja vacía? · ¿scroll interno? (rellenar en la validación posterior).

| Módulo (riel) | Pantalla | Ruta real | Ancho | Altura | Franja | Scroll int. |
|---|---|---|---|---|---|---|
| Inicio | Inicio / Mis pendientes (CRM) | `` | | | | |
| Venta | Venta de mostrador | `/venta` | | | | |
| Ventas | Documentos | `/ventas/documentos` | | | | |
| Ventas | Cotizaciones | `/ventas/cotizaciones` | | | | |
| Ventas | Anticipos | `/ventas/anticipos` | | | | |
| Ventas | En espera | `/ventas/en-espera` | | | | |
| Ventas | Reglas de descuento | `/ventas/reglas` | | | | |
| Ventas | Facturas | `/ventas/facturas` | | | | |
| Caja | Mi turno | `/caja/turno` | | | | |
| Caja | Pendientes de cobro | `/caja/pendientes` | | | | |
| Caja | Turnos | `/caja/turnos` | | | | |
| Caja | Cajas | `/caja/cajas` | | | | |
| Existencias | Existencias | `/existencias/saldos` | | | | |
| Existencias | Verificación de saldos | `/existencias/verificacion` | | | | |
| Existencias | Reservas | `/existencias/reservas` | | | | |
| Existencias | Negativos pendientes | `/existencias/negativos` | | | | |
| Existencias | Valuación | `/existencias/valuacion` | | | | |
| Existencias | Almacenes | `/existencias/almacenes` | | | | |
| Existencias | Existencia inicial | `/existencias/apertura` | | | | |
| Existencias | Conteos | `/existencias/conteos` | | | | |
| Existencias | Conteo (detalle) | `/existencias/conteos/:id` | | | | |
| Existencias | Ajustes y mermas | `/existencias/ajustes` | | | | |
| Existencias | Traspasos | `/existencias/traspasos` | | | | |
| Existencias | Solicitudes a sucursales | `/existencias/solicitudes-red` | | | | |
| Existencias | Traspasos a sucursal | `/existencias/traspasos-red` | | | | |
| Existencias | Mínimos y máximos | `/existencias/minimos` | | | | |
| Existencias | Resurtido | `/existencias/resurtido` | | | | |
| Existencias | Sin movimiento | `/existencias/sin-movimiento` | | | | |
| Compras | Compras | `/compras/directas` | | | | |
| Compras | Sugerencia de compra | `/compras/sugerencia` | | | | |
| Compras | Requisiciones | `/compras/requisiciones` | | | | |
| Compras | Órdenes de compra | `/compras/ordenes` | | | | |
| Compras | Cotizaciones de proveedor | `/compras/cotizaciones` | | | | |
| Compras | Comparar cotizaciones | `/compras/comparacion` | | | | |
| Compras | Productos por proveedor | `/compras/productos-proveedor` | | | | |
| Compras | Historial de costos | `/compras/costos` | | | | |
| Crédito | Crédito de clientes | `/credito/clientes` | | | | |
| Crédito | Por cobrar | `/credito/por-cobrar` | | | | |
| Crédito | Por pagar | `/credito/por-pagar` | | | | |
| Crédito | Pagos a proveedores | `/credito/pagos-proveedor` | | | | |
| Crédito | Estado de cuenta | `/credito/estado-cuenta` | | | | |
| Crédito | Abonos | `/credito/abonos` | | | | |
| Crédito | Saldos a favor | `/credito/saldos-favor` | | | | |
| Crédito | Saldos iniciales | `/credito/saldos-iniciales` | | | | |
| Taller | Órdenes | `/taller/ordenes` | | | | |
| Taller | Orden de servicio | `/taller/ordenes/:id` | | | | |
| Taller | Recibir unidad | `/taller/recepcion` | | | | |
| Taller | Configuración del taller | `/taller/configuracion` | | | | |
| Catálogo | Conceptos | `/catalogo/conceptos` | | | | |
| Catálogo | Clasificaciones | `/catalogo/clasificaciones` | | | | |
| Catálogo | Impuestos | `/catalogo/impuestos` | | | | |
| Catálogo | Margen mínimo | `/catalogo/margenes` | | | | |
| Catálogo | Listas de precios | `/catalogo/listas` | | | | |
| Catálogo | Precios | `/catalogo/precios` | | | | |
| Catálogo | Importación | `/catalogo/importacion` | | | | |
| Catálogo | Buscar partes (AUT) | `/catalogo/buscar` | | | | |
| Catálogo | Partes por vehículo (AUT) | `/catalogo/vehiculos` | | | | |
| Catálogo | Aplicaciones (AUT) | `/catalogo/aplicaciones` | | | | |
| Catálogo | Referencias cruzadas (AUT) | `/catalogo/referencias-cruzadas` | | | | |
| Catálogo | Vínculos y números alternos (AUT) | `/catalogo/vinculos` | | | | |
| Catálogo | Versiones del catálogo (AUT) | `/catalogo/versiones` | | | | |
| Clientes | Terceros | `/clientes/terceros` | | | | |
| Clientes | Ficha del tercero | `/clientes/terceros/:id` | | | | |
| Clientes | Unidades | `/clientes/unidades` | | | | |
| Clientes | Clasificaciones y tipos de unidad | `/clientes/clasificaciones` | | | | |
| Clientes | Importar clientes y proveedores | `/clientes/importacion` | | | | |
| Seguimiento (CRM) | Mis tareas | `/seguimiento/tareas` | | | | |
| Seguimiento (CRM) | Cotizaciones | `/seguimiento/cotizaciones` | | | | |
| Seguimiento (CRM) | Prospectos | `/seguimiento/prospectos` | | | | |
| Seguimiento (CRM) | Oportunidades | `/seguimiento/oportunidades` | | | | |
| Seguimiento (CRM) | Embudo | `/seguimiento/embudo` | | | | |
| Seguimiento (CRM) | Etapas | `/seguimiento/etapas` | | | | |
| Seguimiento (CRM) | Equipo | `/seguimiento/equipo` | | | | |
| Seguimiento (CRM) | Indicadores | `/seguimiento/indicadores` | | | | |
| Reportes | Lista de reportes | `/reportes` | | | | |
| Reportes | Reporte (por clave) | `/reportes/:reporte` | | | | |
| Administración | Usuarios | `/administracion/usuarios` | | | | |
| Administración | Roles | `/administracion/roles` | | | | |
| Administración | Sucursales y empresa | `/administracion/sucursales` | | | | |
| Administración | PCs | `/administracion/pcs` | | | | |
| Administración | Autorizaciones | `/administracion/autorizaciones` | | | | |
| Administración | Bitácora | `/administracion/bitacora` | | | | |
| Administración | Parámetros | `/administracion/parametros` | | | | |
| Administración | Catálogos | `/administracion/catalogos` | | | | |
| Administración | Series de folios | `/administracion/series` | | | | |
| Administración | Módulos | `/administracion/modulos` | | | | |
| Administración | Configuración fiscal | `/administracion/fiscal` | | | | |
| Administración | Factura global | `/administracion/factura-global` | | | | |
| Administración | Cola y pendientes (fiscal) | `/administracion/cola-fiscal` | | | | |
| Sin módulo | Módulo no disponible en esta PC | `//modulo-no-admitido` | | | | |
| Sin módulo | Activar esta computadora (sin sesión) | `/—` | | | | |
| Sin módulo | Inicio de sesión (sin sesión) | `/—` | | | | |

Notas: (1) las rutas de AUT (`buscar`…`versiones`) cuelgan de `/catalogo` (`ter-cat/rutas.ts` importa `HIJAS_AUT`); (2) las de FIS (`fiscal`, `factura-global`, `cola-fiscal`) cuelgan de `/administracion` (`rutasFiscalDeAdministracion`); (3) no están verificadas las rutas de `ventas/rutas.ts` líneas 115-150 más allá de `PANTALLAS_VENTAS`/`PANTALLAS_CAJA`; (4) la lista de módulos y subsecciones completa de Existencias se leyó hasta `sin-movimiento`, revisar `inventarios/rutas.ts` por si hay más; (5) `/muestra` (solo desarrollo) queda fuera.
