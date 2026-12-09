# Mapa de brechas de pantallas (IT-477, 2026-12-09)

Método: rutas de `catalogo-api.md` §10 construidas en `main` (`1926039e`), cruzadas con cada método público de `bibliotecas/nucleo/*/*.servicio.ts` y su uso en `aplicacion/src/app/**` (un método sin consumidor fuera de specs = ruta sin pantalla). Se ignoran IT-461 a IT-475 sin fusionar. Resultado: la cobertura es casi total; las brechas son pocas y chicas.

| # | Módulo | Ruta de servidor | Spec / AC | Ficha lista | Bloqueo |
|---|---|---|---|---|---|
| 1 | ven | `GET /ven/devoluciones` (filtros) y `/{id}`: lista y detalle de devoluciones; hoy solo se ve la propia devolución recién hecha | SPEC-VEN-003 §5 (Aprobada, DEC-133); AC-VEN-08, CP-VEN-08; BR-VEN-013 | Sí (IT-477) | Ninguno; `ventas/**` libre en toda rama abierta |
| 2 | fin | `GET /fin/por-cobrar/{id}` (detalle de un documento por cobrar; `obtenerDocumentoPorCobrar` sin consumidor) | SPEC-FIN-001 | No (valorar si la lista ya muestra todo) | Posible duplicado de lo que ya muestra `por-cobrar` |
| 3 | rep | `GET /rep/exportaciones/{id}` (`obtenerExportacion` sin consumidor; el panel lista y descarga) | SPEC-REP-001 | No | Marginal: el panel ya cubre el caso |
| 4 | com | `PUT /com/compras/{id}` y `PUT /com/requisiciones/{id}` (cambio) | SPEC-COM-001/002 | No | Decisión de producto: el LEEME de compras las dejó fuera a propósito |
| 5 | com | `GET /com/devoluciones` (lista) | SPEC-COM-002 §5.4 | Cubierta por IT-470 (en revisión) | IT-470 |
| 6 | inv | `existencia-red`, `solicitudes-red`, `traspasos-entrantes`, `sucursales-red` | SPEC-INV-003 §5 | Cubierta por IT-462 y IT-465 (en vuelo) | IT-462, IT-465, IT-463 |
| 7 | rep | `por-pagar`, `antiguedad`, compras, traspasos | SPEC-REP-002 | Cubierta por IT-468, IT-473, IT-475 | Rutas sin fusionar; rangos DN-R-02 |
| 8 | tal | Todo `/tal/*` | SPEC-TAL-* | No | Módulo sin rutas en el código; datos del taller pendientes |
| 9 | syn / core | `/syn/enlace/*`, `/core/salud` | SPEC-SYN-002, CORE-002 | No | Lado servidor o sin sesión: no es de pantalla |

Revisados y con pantalla: core (usuarios, roles, sucursales, PCs, autorizaciones, bitácora, parámetros, catálogos, series, módulos, avisos, respaldo en indicador), ter, cat, aut, inv (saldos a sin-movimiento, conteos, ajustes, traspasos), com (órdenes, requisiciones, cotizaciones, recepciones, costos, sugerencia), ven y pos (venta, documentos, cotizaciones, anticipos, en espera, reglas, turnos, cajas, pendientes), fin, fis, crm, rep genérica.

Elegida: **#1** (IT-477). Es la única con spec Aprobada, servidor y servicio de cliente ya listos y sin ninguna pantalla; cierra el cuadre del mostrador (consultar qué se devolvió, por quién y con qué resolución) sin tocar archivos de otra rama. Siguientes: #2, #3 y #4, todas pequeñas o con decisión previa.
