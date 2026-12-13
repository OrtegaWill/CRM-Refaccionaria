# Estado por módulo

Corte: 2026-12-13 04:31, `main` en `9a2bba7f`. Lo mantiene el coordinador y se
actualiza **al cerrar cada ola** (lo de minuto a minuto va en `docs/CHECKPOINT.md`).
Desde el corte anterior (2026-12-12 20:05, `8e655200`) se fusionaron los PR 383, 385 a 402 y 405.

Cómo leerlo:
- **Integrado** = PR fusionado en `main` (`git log --merges main | grep IT-nnn`). No implica aceptado.
- **Aceptado** = aceptación escrita de Ortega o del cliente registrada como DEC. Al corte: **ningún módulo aceptado**;
  falta la demo de aceptación (G2). El instalador 2026.12.11.1 está sin probar instalado y no incluye las fusiones posteriores.
- Cifras: rutas y permisos de `refaccionarias-platform/src/backend/Pruebas/Arquitectura/Cuentas/CuentasDe*.cs`;
  migraciones, los `.sql` de `refaccionarias-platform/database/migrations/<prefijo>/`.
- En este corte **no se compiló ni se probó** (solo documentación). Cada PR pasa su CI antes de fusionarse; en `main`,
  la última corrida del servidor terminada en verde es la del PR 400 y la de pantallas, la del PR 405 (su instalador
  seguía en curso al corte).
- Resuelta la alerta del corte anterior: `recorridos` pasa en `main` (corrida manual 49071708517, IT-561), que no cubre
  lo fusionado después de ella.
- Las pantallas de Taller siguen detrás de la bandera `taller`, apagada.

| Módulo | Rutas / permisos / migraciones | Integrado desde el corte del 7-dic (hasta este corte) | Pendiente (aprobado, sin construir o sin cerrar) |
|---|---|---|---|
| CORE | 66 / 8 / 23 | Avisos (IT-418, 428, 436), zona horaria y organización (476, 480, 482), marca de instalación y nombre de empresa (489, 492, 493), idempotencia HMAC (450) | — |
| SYN | 10 / 5 / 15 | SYN-03 y 04, versiones firmadas (503), escritura cerrada (511), eventos y línea base de CAT, INV y VEN (507, 518, 522, 524, 527, 529), aplicar `ven.documento.*` en el central (IT-541), rutas de altas urgentes en SPEC-SYN-003 (IT-550), filas de catalogo-api (532, 537), línea base de VEN (IT-542), aplicar en el central cotizaciones y anticipo aplicado o regresado (IT-558) y el alta urgente `cat.*` (IT-546) | Aplicar `ven.devolucion.*`, `ven.anticipo.recibido` y `.devuelto` y los campos que les faltan (IT-551, sin fusionar); SYN-06; portal central (SPEC-SYN-003), licencias (004) y modo emergencia (005, ADR-015) |
| TER | 38 / 9 / 3 | Paginación por llave (440) | — |
| CAT | 41 / 7 / 5 | Sección de versión (518), alta urgente en mostrador: servidor (IT-545), pantalla (IT-547) y aplicación en el central (IT-546) | CAT-002 (V2); `SeQuita` borra códigos agregados en sucursal; imágenes por resumen; adoptar o unir un alta urgente desde el central (SPEC-CAT-003 CP-10); el central no aplica `cat.concepto.actualizado` ni el detalle de servicio (van a revisión); IT-548 sin fusionar |
| AUT | 29 / 2 / 3 | Existencia en red en la ficha de parte (458) | Unidades pesadas según SPEC-AUT-001 (E2) |
| INV | 54 / 12 / 6 | Traspasos y red completos (IN1 a IN5, pantallas; 452 a 465) | — |
| COM | 43 / 8 / 6 | Pantallas del documento del proveedor (470) | — |
| VEN | 25 / 15 / 13 | Red en faltantes (457, 460), filtro «Hasta», devoluciones (477, 501, 506), venta y cobro rediseñados (515, DEC-262), el central aplica `ven.documento.*` (541), SPEC-VEN-001 al día (544), campos opcionales de eventos solo especificados (556), línea base y totales de conciliación (542), el central aplica `ven.cotizacion.*` y `ven.anticipo.aplicado`/`regresado` (558), anticipo con orden de taller desde Caja (569 A, bandera `taller`) | IT-551 (devoluciones y anticipo recibido o devuelto en el central, campos de IT-556), sin fusionar; categoría y marca en documentos con copia firme (DEC-267, IT-548 sin fusionar); VEN-004 (V2) |
| POS | 24 / 7 / 6 | Filtro «Hasta» en pendientes de cobro (510), insignia «Taller» en pendientes y cobro (569 A) | Lo que SPEC-POS-001 §14 deja fuera |
| FIN | 26 / 9 / 10 | Consultas de por pagar para REP (467), pruebas de reloj (512, 517) | — |
| CRM | 34 / 4 / 6 | CRM-002 completo (417, 425, 432 a 441, 497) y recordatorios (502) | Recordatorios repetidos si se purgan avisos (migración crm/0006) |
| REP | 6 / 9 / 3 | Reportes de compras, por pagar, traspasos e indicadores CRM (466 a 483, 509) | — |
| FIS | 42 / 6 / 8 | Adaptador del PAC contra servidor falso, configuración del proveedor, catálogos SAT precargados (416, 424, 427, 429, 433, 454), el listado de CFDI Express se lee con `has_more` (533) | Timbrado real: bloqueado por datos y cuenta sandbox (solo Ortega); bandera `fis` apagada |
| TAL (E2) | 70 / 22 / 9 | OC-09 a OC-15 (498, 508, 519, 523, 526, 528, 530), OC-16 (531), OC-23 pantallas (534), OC-17 (536), líneas sin importes (557), pantallas OC-24 (552) y OC-25 (555), descuento manual en la línea (540), aviso «sin conexión» (566), condiciones de cierre y cierre principal en servidor, OC-18a (538), pantalla de calidad (568 A) | Nuevo cierre y cobro complementario (IT-539, PR 403); pantallas de cierre (IT-568 B y C); crédito, entrega y garantías (OC-19: IT-553, IT-554 e IT-569 B y C, sin fusionar); OC-20 y OC-27 a OC-32 (incluye demo E2); OC-21 espera respuesta del cliente; corregir tramos y cancelar actividades en pantalla (fuera de IT-555) |

Totales declarados: 508 rutas, 123 permisos, 116 migraciones `.sql` en 14 módulos (desde el corte anterior: +4 rutas,
+1 permiso y +3 migraciones: `cat/0004`, `cat/0005` y `tal/0009`; lo de los PR abiertos no se cuenta).

Transversal desde el corte del 7-dic: recorridos al día (IT-561), catálogo de API (IT-564), demo regenerable (442 a 449, 471, 488), instalador con tres modos (486, 487, 496, 516)
y mejoras de tablas y pantallas (481, 485, 491, 500, 513, 514). Del 12-dic: guiones de reserva y grupos de CI (IT-535) y
documentación de parámetros (IT-543). Delegación de Ortega hasta el 26-dic (DEC-265; con ella, DEC-266 a 268).

## Abierto al corte

| PR o ficha | Qué es | Estado |
|---|---|---|
| PR 403 · IT-539 | TAL, nuevo cierre y cobro complementario | Abierto |
| PR 404 · IT-562 | Fecha según la zona de la sucursal | Abierto |
| IT-548, 549, 551, 553, 554, 563, 565 | Categoría y marca en copia firme y unión de sustitutos (ver cola), VEN en el central, entrega y garantías de Taller, parámetro y fechas en pantalla | Sin PR o sin fusionar (ver `docs/cola-de-trabajo.md`) |
| IT-567, 570, 571 | Usuarios asignables y menores pendientes | Solo ficha |

Discrepancias abiertas:
- `EXP/02-requirements/permisos.md` se comparó completo por última vez el 7-dic (ver `docs/auditoria-memoria-2026-12-07.md`);
  no se ha vuelto a comparar (IT-545 agregó la fila de `cat.producto.alta_urgente`).
- `catalogo-api.md`: falta la fila de `GET /tal/ordenes/{id}/lineas` (IT-557) y el cierre técnico sigue titulado
  «Contrato (planeado)» aunque IT-538 ya está en `main`.
