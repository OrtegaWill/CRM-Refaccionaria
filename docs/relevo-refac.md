# Relevo «refac» — 5 de diciembre de 2026, 9:35 a.m.

Para la sesión que continúe como coordinador. Complementa `docs/CHECKPOINT.md` y `docs/estado.md`.

## Órdenes vigentes

- **No lanzar tareas** (Ortega, 5 de diciembre, 8:01 y 9:28). Nada de iteraciones, agentes ni auditorías hasta que lo pida.
- DEC-215 venció a las 8:00: lo que le toque aprobar a Ortega se le pregunta.
- La orden de máxima capacidad quedó sin efecto; no hay tareas programadas (cron) en la sesión anterior.
- Se mantienen las restricciones de siempre (repositorio público, no borrar ramas ni worktrees, no tocar permisos, no detener sesiones ajenas, `fis` apagada, DEC-182, SPEC-FIS-002 sin aprobar).
- Responder en español, corto y directo.

## Estado

- Integrado en `main` hasta el PR 188. Sin agentes en curso. La fila de subida está detenida.
- Siguiente decisión: **DEC-220**. Siguiente iteración: **IT-354**.
- Las ramas sin subir existen **solo en este servidor** (`/root/wt/IT-nnn`).

## 1. PR abiertos

| PR | Iteración | Comprobaciones (9:30) | Nota |
|---|---|---|---|
| 189 | IT-320 | en verde | base de IT-340. `ver-pr.sh` pedía actualizar con `main` o daba `estado=unknown`: volver a mirar |
| 190 | IT-340 | **1 falla** (frontend Windows) | ver abajo |
| 191 | IT-348 | en verde | **trae el código de IT-340**: no integrar antes de resolver el 190 |
| 192 | IT-349 | en verde | independiente |

**Falla del 190:** `administracion/usuarios/usuarios.spec.ts`, «criterio 3: la temporal se muestra una sola vez…», `expected 1 to be +0` (job 145704554096). IT-340 no toca `usuarios`; Linux pasó y 189 y 191 pasaron Windows, así que **parece** prueba inestable (sin confirmar). Es un criterio de seguridad: confirmar con una nueva corrida y, si repite, investigar. IT-339 (sin subir) toca esa pantalla.

## 2. Ramas revisadas, en fila de subida

| # | Rama | Título | Estado |
|---|---|---|---|
| 1 | `iter/IT-320-abono-otra-pestana` | IT-320: aviso de abono sin confirmar en otra pestaña | PR 189 |
| 2 | `iter/IT-340-releer-al-cerrar` | IT-340: corte, reversa y abono releen la pantalla al cerrar | PR 190 |
| 3 | `iter/IT-348-corte-enter` | IT-348: Enter ya no cierra el turno; avisos de caja anunciados | PR 191 |
| 4 | `iter/IT-342-cotizacion-lista` | IT-342: convertir una cotización usa una sola lista y forma de precio | sin subir |
| 5 | `iter/IT-349-devolucion-almacen` | IT-349: la devolución exige un almacén que corresponda al destino | PR 192 |
| 6 | `iter/IT-350-devolucion-pantalla` | IT-350: la devolución permite elegir almacén y no ofrece destinos que se rechazan | sin subir |
| 7 | `iter/IT-331-dialogos-precios` | IT-331: diálogos de precios y terceros que se cerraban en vuelo | sin subir |
| 8 | `iter/IT-346-captura-congelada` | IT-346: cerrar sesión con un cambio de precios sin respuesta lo avisa | sin subir |
| 9 | `iter/IT-335-dialogos-admin-crm` | IT-335: diálogos de CRM, línea de crédito y administración | sin subir |
| 10 | `iter/IT-324-inv-errores` | IT-324: errores sin capturar en inventario en pantalla | sin subir |
| 11 | `iter/IT-330-inv-teclado` | IT-330: Enter, lecturas y diálogos en inventario y compras | sin subir |
| 12 | `iter/IT-352-devolucion-proveedor` | IT-352: la devolución a proveedor no se duplica tras perder la respuesta | sin subir |
| 13 | `iter/IT-309-rep-servidor` | IT-309: reportes, saldo a favor, costo faltante y orden | sin subir |
| 14 | `iter/IT-292-core-archivos-empresa` | IT-292: aislamiento por sucursal en archivos vinculados y moneda | sin subir |
| 15 | `iter/IT-329-cobro-recupera` | IT-329: el cobro de una pestaña cerrada se recupera sin esperar | sin subir |
| 16 | `iter/IT-318-crm-historial` | IT-318: historial de CRM con volumen | sin subir |
| 17 | `iter/IT-337-diario-una-pestana` | IT-337: una sola pestaña toma la operación abandonada | sin subir |
| 18 | `iter/IT-339-admin-listas` | IT-339: usuarios y equipos releen la lista al cerrar | sin subir |
| 19 | `iter/IT-345-mensajes` | IT-345: mensajes de error que faltaban | sin subir |
| 20 | `iter/IT-338-reintentable` | IT-338: bloqueo mutuo sin clave responde reintentar en vez de error 500 | sin subir |
| 21 | `iter/IT-341-aut-reanudar` | IT-336 e IT-341: una versión automotriz incompleta se puede reanudar | sin subir |
| 22 | `iter/IT-334-cat-busqueda-ciclo` | IT-334: búsqueda de catálogo y ciclo de sustitutos | sin subir |
| 23 | `iter/IT-319-pendientes-y-ficha` | IT-319: pendientes con cambio de contraseña y ficha de parte | sin subir |
| 24 | `iter/IT-321-importacion-aplicar` | IT-321: habilitar «Aplicar» tras una simulación en segundo plano | sin subir |
| 25 | `iter/IT-322-e1-literales` | IT-322: pruebas literales de la primera entrega | sin subir |
| 26 | `iter/IT-327-e1-literales-2` | IT-327: pruebas literales de la primera entrega, segunda parte | sin subir |
| 27 | `iter/IT-325-cot-texto` | IT-325: texto de cotización ya creada | sin subir |
| 28 | `iter/IT-351-mostrador-deshacer` | IT-351: total anunciado y «Deshacer» al quitar una línea | sin subir |
| 29 | `iter/IT-326-crm-indicadores` | IT-326: indicadores de CRM con cambio de contraseña pendiente | sin subir |

- Se suben con `docs/herramientas/antes-de-subir.sh iter/<rama>` (máximo 2 corridas de backend sin terminar), unión previa de `origin/main` en el worktree, `git push -u` y `gh pr create`. Los guiones `fila.sh` y `subir.sh` estaban en el scratchpad de la sesión (`/tmp/claude-0/s/109328102040/scratchpad/`) y pueden desaparecer. Quedó además una copia en `/tmp/fila.sh` y `/tmp/subir.sh`.
- Orden obligado por encadenamiento: 320 → 340 → 348 → 350; 331 → 346; 335 → 339; 324 → 330 → 352; 325 → 351 (con 328, ya integrada).
- IT-292 se integra solo con la CI en verde (revisión «no verificado» en local).
- IT-318 necesita además la corrida `volumen.yml` en GitHub.

## 3. Sin terminar o sin lanzar

| Qué | Estado |
|---|---|
| IT-353 (autorización de crédito ligada al cliente) | detenida; commit `9623526c` local con prueba en `Skip`. H-48 A ya decidida (DEC-219) |
| IT-343 (CAT: costo sin impuesto y forma de lista) | ficha en cola, sin rama; va sobre IT-334 |
| IT-344 (hora de sucursal en reportes exportados) | ficha en cola, sin rama; va sobre IT-309 |

## 4. Programable por DEC-219 (cuando Ortega lo pida)

- Dinero e inventario: H-48, H-45 (reversa de abono tras devolución), H-46 (conteo; antes enmendar SPEC-INV-002).
- Para cerrar E1: H-40 (diferencias de inventario; resolver duda T7), H-28 (vendedor agrega rol cliente; quitar `Skip` de IT-327), H-39 (historial de accesos; enmienda SPEC-CORE-001).
- Mejoras: H-29, H-31, H-32, H-37. Antes del taller: H-47 C (el encabezado hoy toma la forma de la primera línea, `CalcularPrecios.cs:374` en IT-342).
- Documentos: H-30 y H-42 (solicitud de cambio), H-33 a H-36, H-41, H-43, H-44.

## 5. Hallazgos sin programar (`docs/hallazgos/2026-12-05-*.md`)

- Altos: consultas-pos C1 (productos ordenados sin índice); pruebas-fragiles F-1 (volumen CRM puede aprobar en falso); terceros TER-H1 (a un cliente inactivo con adeudo se le rechaza el abono; quitar rol requiere decidir).
- Medios y bajos: terceros TER-H2; cifras-reportes H-1 y H-2; autorizaciones A-2, A-3; conteos C-2, C-3; compras H10 y dos temas de costo; compras-pantallas CP-3 a CP-6; sesion-vencida H3; consultas-pos C2 a C6; archivos H-2 (413 en vez de 422); interfaz y observaciones menores.
- `docs/hallazgos/2026-12-05-resumen-abiertos.md` tiene corte 7:40: no incluye lo posterior.

## 6. Observaciones de revisiones, sin atender

- IT-351: `quitar()` no borra `erroresDeCantidad`; al deshacer puede revivir un error que apaga el cobro.
- IT-350: falta prueba con `lineas[1]` en `pedirAlmacen`. IT-349: `CompensarAsync` de INV no revisa tipo de almacén.
- IT-352: falta prueba de envío durante la consulta. IT-341: si cambia `FilasPorLote` a media carga, la versión queda `cargando`.
- IT-338: en importación de catálogo con `id` del cliente, tras el 409 el reenvío responde 400. IT-347: línea de `comun/LEEME.md` sobre `.duenos`.
- IT-329: aviso de venta (A7) y listas de abonos, reversas y anticipos aún esperan. IT-337: `recuperar` con latido vencido sin candado.
- IT-302 H9: rendimiento del historial (requiere contrato de CORE). IT-304: consumo repetido con otra reserva (H-37).
- `R13_BR_FIN_004`: un revisor vio ERR-INTERNO en registros ajenos de su carpeta; origen sin confirmar.
- IT-334: la búsqueda antigua `LIKE` sigue en `BuscarIdsAsync`.

## 7. Documentos por poner al día

- Precisiones: SPEC-VEN-002 §5.1 (línea nueva usa la lista cotizada), SPEC-TAL-001 línea 444 (K12 frente a DEC-212).
- LEEME de Ventas, inventarios y crédito; `catalogo-api.md` y especificaciones de idempotencia (H-34 A).
- Matriz de trazabilidad (AC-AUT-04 y lo que se integre); reservas de iteraciones ya integradas en `docs/estado.md`.
- Instalador nuevo desde `main` y actualizar `docs/guia-prueba-pos.md` (el paquete actual vence el 8 de diciembre, 4:22 a.m.).
- Lección L66: quitar `dotnet build-server shutdown` de la skill (propuesta para cierre de ola). Algunos revisores escribieron el veredicto en `main` en vez del worktree.

## 8. Solo Ortega

- Sin responder: texto de la bitácora (en el resumen de las 7:47 y abajo) y hoja `docs/hoja-decisiones-2026-12-05.md` (H-01 a H-27; H-02 ratifica DEC-216 a 218).
- Aceptación de olas y del cliente, equipo real, PAC y SPEC-FIS-002, DEC-182, datos del negocio, autorizar PowerShell local, `/feedback`.
- Registro de lo aprobado bajo DEC-215 y cómo revertirlo: `docs/aprobaciones-dec-215.md`.

Texto de la bitácora, para copiar:

> Apruebo: la consulta de la bitácora solo muestra las sucursales en las que el usuario tiene el permiso `core.bitacora.consultar`, y el costo reservado se oculta según el permiso en la sucursal de cada registro. Regístralo como decisión. No acepto con esto ningún otro punto.

## Restos en el servidor (no borrar sin Ortega)

Worktrees en `/root/wt`, copias en `/tmp/claude-0/`, carpetas `dist`, `docs/herramientas/__pycache__/` y `node_modules` sin seguimiento. Contenedor `plataforma-mysql-pruebas` encendido (propio, compartido).
