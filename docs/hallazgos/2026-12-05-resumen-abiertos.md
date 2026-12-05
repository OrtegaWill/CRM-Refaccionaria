# Resumen de hallazgos del 2026-12-05 y su estado

Corte: 5 de diciembre, cerca de las 7:40 a.m., `main` en `8eae53e6`. Solo lectura de documentos, `git` y `gh`: no se compiló
ni se corrieron pruebas, y no se releyó el código corregido. El estado cambia por minutos.

**Estados:** **main** = PR fusionado (o documentos en `main`) · **PR** = abierto, sin fusionar (no se confirmó su CI final) ·
**rama** = commits locales sin subir · **cola** = ficha sin rama · **hoja** = espera decisión (H-01 a H-27 en
`docs/hoja-decisiones-2026-12-05.md`; H-28 a H-45 en `docs/hoja-decisiones-2026-12-05-manana.md`) · **sin asignar**.
«PASA» y «FALLA» salen de la ficha de revisión. «(NC)» = no confirmado. Los archivos de hallazgos van sin el prefijo `2026-12-05-`.

## 1. Sin asignar, por severidad

No se halló ficha (hasta IT-349), rama ni PR que los atienda. La búsqueda fue por nombre de archivo y palabras clave (NC que no exista
trabajo sin anotar).

| Severidad | Hallazgo | Qué es | Nota |
|---|---|---|---|
| Alta | consultas-pos C1 | Lista de productos ordena por nombre sin índice | Por lectura; falta medir |
| Alta (defecto de prueba) | pruebas-fragiles F-1 | Volumen CRM siembra con la fecha real y consulta con reloj fijo; puede aprobar en falso | La rama IT-318 toca el archivo y conserva `UTC_DATE()` |
| Media | sesion-vencida H3 | Cerrar sesión descarta sin preguntar movimiento, saldo a favor o factura global sin confirmar | IT-346 solo cubre el cambio masivo; IT-347 lo deja pendiente. No se halló el registro en `main` ni en IT-328, 330, 346 y 347 |
| Media | devoluciones D-2 | No se puede indicar el almacén de regreso en pantalla | IT-349 lo deja aparte; conviene tras D-1 |
| Media | consultas-pos C2 | El cálculo de venta consulta precio producto por producto | |
| Media | consultas-pos C3 | Sinónimos con `OR` entre dos subconsultas | |
| Media | consultas-pos C4 | Lista de turnos con N+1 | |
| Media | consultas-pos C5 | Cuentas por cobrar y abonos sin índice para el orden, y N+1 | |
| Media | interfaz-pos U3 (mostrador) | El total de la venta no se anuncia | La parte de devolución va en IT-348 |
| Media | pruebas-fragiles F-2 | Volumen CRM: una sola medición en frío | IT-318 agrega índice (rama); no se halló cambio de la forma de medir (NC) |
| Media | pruebas-fragiles F-3 | `app.spec.ts` espera 50 y 20 ms una importación diferida | |
| Baja | archivos H-2 | Importación muy grande no da el 422 del contrato | |
| Baja | devoluciones D-3 | A un servicio se le ofrecen destinos que el servidor rechaza | |
| Baja | interfaz-pos U5 | «Quitar» línea sin deshacer | |
| Baja | consultas-pos C6 | Búsqueda de clientes con «contiene» | Requiere revisar especificación y medir |
| Baja | pruebas-fragiles F-4 | Lector de versiones AUT con 300 ms | |
| Baja | pruebas-fragiles F-5 | Indicadores CRM: mes calculado dos veces | |
| Sin severidad | sesiones-terminales, obs. 1 | El código de una PC pendiente revocada no se anula | La hoja de la mañana §3 lo marca programable |
| Sin severidad | compras, «Sin pantalla» | No hay edición de compra en pantalla | Confirmar contra IT-038 (NC) |
| Sin severidad | precios, dudas | Lista desactivada sigue vendiendo; impuesto desactivado sale sin él | Sin regla que lo decida; no se halló en las hojas (NC) |
| Sin severidad | e1-sin-prueba P9 y P10 | Confirmar origen de reservas en E1; leyenda del PDF con vehículo | P10 es dato del negocio |
| Sin severidad | taller-cotejo C-17, H-1, H-5, H-6, H-7 | Huecos y precisiones documentales | La hoja H-10 deja C-17, H-1, H-6 y H-7 al coordinador |
| Sin severidad | actualizacion, «Recomendado» | Corrida real de actualización desde `f99e1f3d` en Linux y Windows | Sin defecto; sin evidencia de ejecución (NC) |
| Observación | dinero, segunda pasada | Venta en espera acepta precio o descuento manual en 0 | No es defecto |

## 2. Altos, críticos y graves que no están en `main`

| Hallazgo | Estado |
|---|---|
| anticipos A1 (dinero) | hoja H-45; sin programar |
| consultas-pos C1 | sin asignar |
| pruebas-fragiles F-1 | sin asignar |
| devoluciones D-1 (inventario) | IT-349 lanzada; rama sin commits |
| interfaz-pos U1 | IT-348, rama; última revisión anotada: FALLA (doble envío en la confirmación sin prueba) |
| sesion-vencida H1 | IT-347, PR 187 |
| teclado T1 y T2 | IT-328, PR 186 (ciclo 2 PASA) |
| catalogo H2 y H3 (graves) | IT-302, PR 188 (PASA) |
| teclado-2 K1, K2, K4 | IT-330, rama (PASA) |
| teclado-2 K3 | IT-331, rama (PASA); IT-346 completa el cierre de sesión |
| teclado-3 F1 | IT-335, rama (PASA); IT-339 relee listas |

## 3. Todos los hallazgos

| Archivo y hallazgo | Severidad | Iteración | Estado |
|---|---|---|---|
| actualizacion | sin defectos | — | corrida real sin asignar |
| aislamiento H-1 | Baja | IT-292 | rama; revisión «no verificado» (falta ejecutar) |
| anticipos A1 | Alta | — | hoja H-45 |
| archivos H-1 | Media | IT-344 | cola (sobre IT-309) |
| archivos H-2 | Baja | — | sin asignar |
| catalogo H1 | Grave | IT-303 | main (PR 181) |
| catalogo H2, H3 | Grave | IT-302 | PR 188 |
| catalogo H4 | Media | IT-334 | rama (revisión ciclo 2 PASA, 7:39) |
| catalogo H5, H6 | Media | IT-303 | main |
| catalogo H7 | Media | IT-302 | PR 188 (aviso de cambio de unidad queda fuera) |
| catalogo H8 | Media | IT-334 | rama (revisión ciclo 2 PASA, 7:39) |
| catalogo H9 | Menor | IT-302 | PR 188 |
| catalogo H10 | Menor | IT-303 | main |
| compras H1, H2 | Alto | IT-298 (H1 servidor), IT-299 | main (PR 174 y 173) |
| compras H3, H4 | Medio | IT-299 | main |
| compras H5 | Medio | IT-298 | main |
| compras H6 | Medio | IT-299 | main |
| compras H7, H8, H9 | Bajo | IT-298 | main |
| compras, decisiones 1 y 2 | decisión | — | hoja H-19 y H-20 |
| compras, sin pantalla de edición | — | — | sin asignar (NC) |
| consultas-pos C1 a C6 | C1 alto; C2-C5 medio; C6 bajo | — | sin asignar |
| devoluciones D-1 | Alta | IT-349 | en curso; sin commits |
| devoluciones D-2, D-3 | Media, Baja | — | sin asignar |
| dinero (dos pasadas) | sin defectos | — | una observación sin asignar |
| e1-sin-prueba P1 | prioridad 1 | IT-303, IT-304 | main |
| e1-sin-prueba P2, P3, P4 | prueba faltante | IT-322 | rama (PASA) |
| e1-sin-prueba P5, P6 | prueba faltante | IT-327 | rama; AC-TER-01 omitida (`Skip`), hoja H-28 |
| e1-sin-prueba P7, P8 | decisión | — | hoja H-21 y H-26 |
| e1-sin-prueba P9, P10 | decisión o dato | — | sin asignar |
| e1-sin-prueba, contraste con matriz | documental | IT-311, IT-323 | main |
| idempotencia H1 y observación | sin severidad | — | hoja H-34 |
| instalador H1, H2 | Alta | IT-300 | main (PR 169) |
| instalador H3, H4 | Media | IT-300 | main; H4 (Windows) sin comprobación local anotada (NC) |
| interbloqueos H1, H2 | Media, Baja | IT-338 | rama (PASA); envoltura opcional con reintento no hecha |
| interfaz-pos U1 | Alta | IT-348 | rama (FALLA) |
| interfaz-pos U2, U4 | Media | IT-348 | rama (FALLA de la iteración) |
| interfaz-pos U3 | Media | IT-348 (devolución) | rama; mostrador sin asignar |
| interfaz-pos U5 | Baja | — | sin asignar |
| inventario H-1, H-2, H-3 | Alta, Media, Media | IT-304 | main (PR 182); resto de H-3 (otra reserva igual) en hoja H-37 |
| mensajes 1 a 11 | sin severidad | IT-345 | rama; revisión no hallada (NC) |
| pantallas A1, A2 | Alta, Media | IT-313 | main (PR 175) |
| pantallas B1, D1 | Media, Baja | IT-296 | main (PR 170) |
| pantallas C1, C2 | Media, Baja | IT-297 | main (PR 171) |
| pantallas E1 | Baja | IT-313 | main |
| pantallas-2 A1, A2, A3 | Crítica, Alta, Media | IT-312 | main (PR 177) |
| pantallas-2 B1, B2 | Alta, Media | IT-315 | main (PR 179) |
| pantallas-2 C1, D1 | Media | IT-312 | main |
| pantallas-2 E1, E2, F1 | Media, Baja, Baja | IT-315 | main |
| permisos-bitacora, obs. 1 y 2 | sin defectos | — | hoja H-35 y H-36 |
| precios H1 | Media-alta | IT-342 | rama; revisión no hallada (NC) |
| precios H2, H3 | Media | IT-343 | cola (sobre IT-334) |
| precios, dudas | duda | — | sin asignar |
| pruebas-fragiles F-1, F-2 | Alta, Media | — (IT-318 solo índice) | sin asignar |
| pruebas-fragiles F-3, F-4, F-5 | Media, Baja, Baja | — | sin asignar |
| pruebas-fragiles, recorridos (PDF, token, número de serie) | — | IT-316 | main (PR 176) |
| pruebas-fragiles, recorridos (`tienda` 403, desborde en `automotriz`) | — | IT-319 | rama (PASA); falta repetir la corrida (NC) |
| reportes-crm H-1, H-2 | Media, Baja | IT-308 | main (PR 178) |
| reportes-crm H-3 | Media | IT-309 | no se reprodujo; sin cambio |
| reportes-crm H-4, H-5, H-6 | Baja | IT-309 | rama (PASA) |
| reportes-crm H-7 | Baja | IT-310 | main (PR 180) |
| sesion-vencida H1, H2 | Alta, Media | IT-347 | PR 187 |
| sesion-vencida H3 | Media | — | sin asignar |
| sesiones-terminales, obs. 1 | observación | — | sin asignar |
| sesiones-terminales, obs. 2 | observación | — | hoja H-30 |
| taller-cotejo C-1 a C-7 y C-9 a C-12 | documental | IT-301 | main (alcance exacto aplicado: NC) |
| taller-cotejo C-8, C-14 a C-16; C-13 | documental | — | hoja H-10; hoja H-09 |
| taller-cotejo BR-TAL y P-1 a P-10 | decisión | — | hoja H-08 a H-18 (P-9 es H-18) |
| taller-cotejo C-17, H-1, H-5 a H-7 | hueco | — | sin asignar; H-2 a H-4 dependen de las hojas H-12, H-11 y H-13 |
| teclado T1, T2, T3, T4, T5 | Alta, Alta, Media, Baja, Baja | IT-328 | PR 186; lectura directa en «Cantidad» en hoja H-31 |
| teclado-2 K1, K2, K4, K5 | Alta, Alta, Alta, Media | IT-330 | rama (PASA) |
| teclado-2 K3, K6 | Alta, Baja | IT-331 (K3 también IT-346) | rama (PASA) |
| teclado-3 F1, F3, F4, F5 | Alta, Media, Media, Baja | IT-335 (IT-339) | rama (IT-335 PASA; revisión de IT-339 NC) |
| teclado-3 F2 | Media | IT-340 | rama (PASA) |
