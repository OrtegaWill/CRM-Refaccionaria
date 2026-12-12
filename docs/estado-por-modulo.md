# Estado por módulo

Corte: 2026-12-12 13:45, `main` en `53020620`. Lo mantiene el coordinador y se
actualiza **al cerrar cada ola** (lo de minuto a minuto va en `docs/CHECKPOINT.md`).

Cómo leerlo:
- **Integrado** = PR fusionado en `main` (`git log --merges main | grep IT-nnn`). No implica aceptado.
- **Aceptado** = aceptación escrita de Ortega o del cliente registrada como DEC. Al corte: **ningún módulo aceptado**;
  falta la demo de aceptación (G2). El instalador 2026.12.11.1 está sin probar instalado y no incluye las fusiones posteriores.
- Cifras: rutas y permisos de `refaccionarias-platform/src/backend/Pruebas/Arquitectura/Cuentas/CuentasDe*.cs`;
  migraciones, los `.sql` de `refaccionarias-platform/database/migrations/<prefijo>/`.
- En este corte se corrieron en la Mac: compilación Release, 1284 pruebas unitarias y 409 de arquitectura, en verde.
- **Alerta:** la CI `frontend` está en rojo en `main` desde `3327a8c8` (formato de `angular.json`).

| Módulo | Rutas / permisos / migraciones | Integrado desde el corte del 7-dic | Pendiente (aprobado, sin construir o sin cerrar) |
|---|---|---|---|
| CORE | 66 / 8 / 23 | Avisos (IT-418, 428, 436), zona horaria y organización (476, 480, 482), marca de instalación y nombre de empresa (489, 492, 493), idempotencia HMAC (450) | — |
| SYN | 10 / 5 / 15 | SYN-03 y 04, versiones firmadas (503), escritura cerrada (511), eventos y línea base de CAT, INV y VEN (507, 518, 522, 524, 527, 529) | Aplicar `ven.documento.*` en el central; SYN-06; portal central (SPEC-SYN-003), licencias (004) y modo emergencia (005, ADR-015) |
| TER | 38 / 9 / 3 | Paginación por llave (440) | — |
| CAT | 40 / 6 / 3 | Sección de versión (518) | CAT-002 (V2); `SeQuita` borra códigos agregados en sucursal; imágenes por resumen |
| AUT | 29 / 2 / 3 | Existencia en red en la ficha de parte (458) | Unidades pesadas según SPEC-AUT-001 (E2) |
| INV | 54 / 12 / 6 | Traspasos y red completos (IN1 a IN5, pantallas; 452 a 465) | — |
| COM | 43 / 8 / 6 | Pantallas del documento del proveedor (470) | — |
| VEN | 25 / 15 / 13 | Red en faltantes (457, 460), filtro «Hasta», devoluciones (477, 501, 506), venta y cobro rediseñados (515, DEC-262) | VEN-004 (V2); actualizar SPEC-VEN-001 (DEC-143); categoría y marca nulas en documento por origen |
| POS | 24 / 7 / 6 | Filtro «Hasta» en pendientes de cobro (510) | Lo que SPEC-POS-001 §14 deja fuera |
| FIN | 26 / 9 / 10 | Consultas de por pagar para REP (467), pruebas de reloj (512, 517) | — |
| CRM | 34 / 4 / 6 | CRM-002 completo (417, 425, 432 a 441, 497) y recordatorios (502) | Recordatorios repetidos si se purgan avisos (migración crm/0006) |
| REP | 6 / 9 / 3 | Reportes de compras, por pagar, traspasos e indicadores CRM (466 a 483, 509) | — |
| FIS | 42 / 6 / 8 | Adaptador del PAC contra servidor falso, configuración del proveedor, catálogos SAT precargados (416, 424, 427, 429, 433, 454) | Timbrado real: bloqueado por datos y cuenta sandbox (solo Ortega); bandera `fis` apagada |
| TAL (E2) | 63 / 22 / 6 | OC-09 a OC-15 (498, 508, 519, 523, 526, 528, 530) | OC-16 a OC-20, OC-23 a OC-32 (incluye pantallas y demo E2); OC-21 espera respuesta del cliente |

Totales declarados: 500 rutas, 122 permisos, 111 migraciones `.sql` en 14 módulos.

Transversal desde el corte: demo regenerable (442 a 449, 471, 488), instalador con tres modos (486, 487, 496, 516)
y mejoras de tablas y pantallas (481, 485, 491, 500, 513, 514).

Discrepancias abiertas:
- `EXP/02-requirements/permisos.md` se comparó por última vez el 7-dic (ver `docs/auditoria-memoria-2026-12-07.md`);
  no se ha vuelto a comparar.
- `catalogo-api.md` no tiene las filas «Para catalogo-api» de IT-511, 519, 523, 526, 527, 528 y 530.
