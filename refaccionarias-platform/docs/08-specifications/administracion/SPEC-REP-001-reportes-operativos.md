# SPEC-REP-001 — Reportes operativos e indicadores básicos

| | |
|---|---|
| Módulo | REP |
| Entrega | E1 (indicadores de taller en E2) |
| Estado | **Aprobada** para E1 el 2026-12-03 por delegación del dueño del producto (DEC-160), que la confirma al revisarla |
| Depende de | SPEC-VEN-001, SPEC-INV-001, SPEC-POS-001, SPEC-FIN-001; en E2, SPEC-TAL-001 y SPEC-TAL-004 |
| Decisiones | ADR-005 (REP solo lee consultas publicadas) |

## 1. Objetivo

Dar al gerente y al dueño la información para dirigir la operación diaria, con cifras que coinciden exactamente con los documentos que las originan.

## 2. Alcance

Incluye: reportes de ventas, vendedores, inventario, caja, cartera y márgenes; exportación a hoja de cálculo y PDF; generación en segundo plano de los pesados; en E2, cuatro indicadores del taller.

No incluye: reportes de compras completos, consolidado entre sucursales, tablero ejecutivo e indicadores comerciales (V1); analítica avanzada (futuro).

## 3. Requisitos, reglas e historias

| Tipo | Identificadores |
|---|---|
| Requisitos | FR-REP-001 a 007, 012; FR-TAL-050 |
| Reglas | BR-REP-001 |
| Historias | US-REP-001 a 005 |
| Casos de uso | UC-REP-01 |
| Criterios de aceptación | CP-REP-50 a 54 |

## 4. Entidades y modelo de datos

`rep_exportacion` (`reporte`, `filtros`, `formato`, `estado`, `archivo_id`, `solicito_id`, `solicitado_en`, `terminado_en`). REP no tiene tablas de datos de negocio: cada módulo publica consultas de lectura en su paquete de contratos y REP las compone.

## 5. Definición de los reportes

Las fórmulas son PROPUESTAS; las fuentes listan los reportes sin definirlos [D-01 §7.13].

| Reporte | Fórmula o contenido | Fuente | Permiso |
|---|---|---|---|
| Ventas por periodo | Suma del total de documentos confirmados en el periodo, menos devoluciones registradas en el periodo; desglose por día, caja, vendedor, producto, marca, categoría, forma de pago | VEN, POS | `rep.ventas.consultar` |
| Descuentos | Suma del monto de descuento por tipo; lista de líneas con excepción autorizada y su autorizador | VEN, CORE | `rep.ventas.consultar` |
| Devoluciones y cancelaciones | Documentos, importes, motivos y autorizadores | VEN | `rep.ventas.consultar` |
| Más vendidos | Cantidad e importe por producto en el periodo | VEN | `rep.ventas.consultar` |
| Rendimiento de vendedores | Ventas netas, número de documentos, descuento promedio y devoluciones por vendedor | VEN | `rep.ventas.consultar` |
| Existencias y valuación | Existencia × costo promedio por producto y almacén, a la fecha | INV | `rep.inventario.consultar`; valuación con `cat.costo.consultar` |
| Por agotarse | Productos con disponible menor o igual al punto de reorden | INV | `rep.inventario.consultar` |
| Sin movimiento | Productos con existencia y sin salidas en N días | INV | `rep.inventario.consultar` |
| Negativos y reservas | Negativos pendientes; reservas activas con su documento | INV | `rep.inventario.consultar` |
| Cortes de caja | Por turno: esperado, declarado, diferencia, autorizador | POS | `rep.caja.consultar` |
| Cobros por forma de pago | Suma de pagos confirmados menos devueltos | POS | `rep.caja.consultar` |
| Cartera | Saldo por cliente, vencido y por vencer | FIN | `rep.caja.consultar` |
| Márgenes | (Importe sin impuesto − cantidad × costo al vender) por línea; agregado por producto, marca y categoría | VEN | `rep.margen.consultar` |
| Ventas bajo margen | Líneas con autorización por margen | VEN, CORE | `rep.margen.consultar` |
| Excepciones | Autorizaciones del periodo por tipo, solicitante y autorizador; autoautorizaciones | CORE | `core.bitacora.consultar` |
| Indicadores de taller (E2) | Indicadores 1, 2, 10 y 12 de `06-modules/taller/README.md` §8 | TAL | `rep.taller.consultar` |

## 6. Contratos de API

| Operación | Ruta | Permiso |
|---|---|---|
| Consultar un reporte | `GET /rep/{reporte}?desde=&hasta=&…` | El del reporte |
| Exportar | `GET /rep/{reporte}?formato=xlsx` o `pdf` | El del reporte |
| Estado de una exportación en segundo plano | `GET /rep/exportaciones/{id}` | Quien la solicitó |
| Lista de reportes disponibles | `GET /rep` | Sesión; solo los de módulos habilitados y con permiso |

## 7. Flujos

1. La consulta valida permiso y filtros, pide los datos a la consulta publicada por el módulo dueño y devuelve la página.
2. Si el periodo o el volumen supera el umbral (parámetro), responde 202 y genera el archivo en segundo plano; avisa al terminar.
3. Las columnas de costo y margen se quitan de la respuesta si el usuario no tiene `cat.costo.consultar`.

## 8. Validaciones

- Periodo obligatorio y con un máximo configurable para la consulta en línea.
- El reporte solo incluye la sucursal de la sesión; con alcance de empresa, las sucursales que el usuario cubre.
- Un reporte de un módulo deshabilitado no está disponible.

## 9. Excepciones y recuperación

- Exportación fallida: estado de error con motivo; puede solicitarse de nuevo.
- Reporte lento: se optimiza la consulta publicada del módulo dueño; REP no crea copias de datos en E1 ni E2.

## 10. Seguridad

Solo lectura (BR-REP-001). Las exportaciones son archivos del solicitante. Las hojas de cálculo exportadas no contienen fórmulas ejecutables (PS-44).

## 11. Pruebas

Cada reporte contra el conjunto de datos de demostración con resultado conocido: el total del reporte de ventas coincide con la suma de documentos menos devoluciones; la valuación, con existencia por costo; el corte, con los pagos del turno. Omisión de costos sin permiso. Reporte no disponible con módulo deshabilitado. Reporte operativo de un mes en 10 segundos o menos (NFR-REN-06). Casos CP-REP-50 a 54.

## 12. Plan técnico

| Elemento | Detalle |
|---|---|
| Contratos que REP consume | Una interfaz de consulta por módulo: `Ventas.Contratos.IConsultasVentas`, `Inventarios.Contratos.IConsultasInventario`, `Pos.Contratos.IConsultasCaja`, `Finanzas.Contratos.IConsultasCartera`, `Taller.Contratos.IConsultasTaller`, `Core.Contratos.IConsultasAutorizaciones` |
| Entidades | `Exportacion`; definición declarativa de cada reporte (nombre, filtros, columnas, permiso, módulo requerido) |
| Casos de uso | `ConsultarReporte`, `ExportarReporte`, `GenerarExportacionEnSegundoPlano` |
| Rutas (DEC-067) | grupo `Reportes`, grupo `Exportaciones` |
| Migraciones | `rep_exportacion`; permisos |
| Interfaz | Lista de reportes; pantalla común de filtros, tabla y exportación; panel de indicadores del taller |
| Orden | 1) infraestructura común y exportación; 2) ventas; 3) inventario; 4) caja y cartera; 5) márgenes y excepciones; 6) indicadores de taller (E2) |

## 13. Preguntas abiertas

1. Resuelta (DEC-160): las ventas, por la fecha del documento; las devoluciones, por su propia fecha.
2. Qué reportes usa hoy el cliente de validación y con qué cortes.

## 14. Aprobación

| Aprobador | Fecha | Decisión |
|---|---|---|
| Coordinador, por delegación del dueño del producto | 2026-12-03 | Aprobada para E1 (DEC-160) |
