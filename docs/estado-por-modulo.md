# Estado por módulo

Corte: 2026-12-14 19:11, `main` en `e5d00363`. Lo mantiene el coordinador y se
actualiza **al cerrar cada ola** (lo de minuto a minuto va en `docs/CHECKPOINT.md`).
Desde el corte anterior (2026-12-13 04:31, `9a2bba7f`) se fusionaron los PR 403, 404, 406 a 444 y 446 a 477.

Cómo leerlo:
- **Integrado** = PR fusionado en `main` (`git log --merges main | grep IT-nnn`). No implica aceptado.
- **Aceptado** = aceptación escrita de Ortega o del cliente registrada como DEC. Al corte: **ningún módulo aceptado**;
  falta la demo de aceptación (G2).
- **Instalador:** el último anotado en `docs/CHECKPOINT.md` es el 2026.12.13.1 (`main` `9e2119ee`), sin probar
  instalado. No incluye lo fusionado después (entre otros, el botón «Terminar el trabajo» del taller).
- Cifras: rutas y permisos de `refaccionarias-platform/src/backend/Pruebas/Arquitectura/Cuentas/CuentasDe*.cs`;
  migraciones, los `.sql` de `refaccionarias-platform/database/migrations/<prefijo>/`. Las rutas del central (portal y
  enlace) no tienen cuenta ahí.
- En este corte **no se compiló ni se probó** (solo documentación). Cada PR pasa su CI antes de fusionarse. En `main`,
  las últimas corridas terminadas en verde vistas son: servidor `74c2846d`, pantallas `95e4250c`, instalador
  `e9abbd30`; las de `e5d00363` seguían en cola. `recorridos` pasó en su corrida programada sobre `d9758662`, que no
  cubre lo último.
- Las banderas `taller` y `fis` siguen apagadas en el producto; solo la instalación de demostración las enciende.

| Módulo | Rutas / permisos / migraciones | Integrado desde el corte anterior | Pendiente (aprobado, sin construir o sin cerrar) |
|---|---|---|---|
| CORE | 69 / 8 / 27 | Portal central: acceso con segundo factor, endurecimiento, alcance, pantallas y aplicación web (IT-586, 606, 614, 616, 635, 644, 641); licencias (585, 599, 627, 630); modo emergencia: suspender la venta, llaves de PC, credencial y sesión en el central (597, 609, 610, 626); la aplicación abre sin servidor (615); fecha según la zona de la sucursal (562, 565, 571) | Emisión de licencias desde el portal y llaves raíz (N7 de Ortega); recuperación por correo (falta proveedor), llave de acceso WebAuthn, acceso de soporte; revisión de seguridad externa |
| SYN | 10 / 7 / 20 | SYN-06 (584), precios de sucursal (607), cambios por el flujo y por páginas (617, 625), época nueva al restaurar (618), recuperar lo perdido (643), estado de sucursales en el portal (623, 642), reenvío de PCs (647) | Guardar en la sucursal lo recuperado (IT-649, PR 482, borrador); pantalla de estado en el portal (PR 481) y nombres (IT-652); rutas de sesión de emergencia (IT-650, propuesta) y el resto de SYN-005 (serie, venta en el central, conciliación, pantallas); sucursal nueva (SPEC-SYN-002 §8.7); prueba de 72 horas; instalador del central (DEC-138) |
| TER | 38 / 9 / 4 | Unidad obligatoria, cambio de propietario y duplicados en pantalla (612, 633, 637) | — |
| CAT | 47 / 8 / 6 | Categoría y marca en copia firme y adoptar o unir altas urgentes (548, 549); precios por sucursal CAT-002 (596, 600, 603, 607, 619, 622, 640) | Porcentajes de la política (dato del negocio); publicación y bandeja de altas urgentes en el portal |
| AUT | 29 / 2 / 3 | Existencia en red por el flujo de cambios (617) | Unidades pesadas según SPEC-AUT-001 (E2) |
| INV | 54 / 12 / 6 | Sin cambios funcionales anotados | — |
| COM | 43 / 8 / 6 | Sin cambios funcionales anotados (datos demo, 595) | — |
| VEN | 26 / 15 / 17 | El central aplica devoluciones y anticipos (551); unidad en venta y cotización, consumos por unidad y factura consolidada, VEN-004 (598, 608, 612, 613, 620, 621, 624) | VEN-004: detalle por unidad en el comprobante (depende de contador y proveedor de timbrado) |
| POS | 24 / 7 / 6 | Sin cambios funcionales anotados | Lo que SPEC-POS-001 §14 deja fuera |
| FIN | 26 / 9 / 10 | Pantallas de saldo a favor y estado de cuenta de proveedor; día «hasta» en estado de cuenta de clientes (631, 636, 639) | — |
| CRM | 34 / 4 / 6 | Presupuestos y recomendaciones del taller (580), «Ir al origen» (634) | Recordatorios repetidos si se purgan avisos |
| REP | 7 / 10 / 3 | Parámetro de rangos (563), indicadores del taller (581, 638) | Tableros consolidados del central |
| FIS | 43 / 6 / 10 | Timbrado contra el sandbox del proveedor y sus pantallas (592, 594), zona de la sucursal en claves (571) | Timbrado productivo: datos fiscales reales (solo Ortega); bandera `fis` apagada |
| TAL (E2) | 80 / 22 / 11 | Recierre y cobro complementario (539, 572), entrega, crédito, garantías y reingreso (553, 554, 569), pantallas de calidad, cierre y recierre (568), tablero y expediente (575, 576), técnicos, importes y relecturas (567, 570, 573, 574), indicadores y documentos por seguir (577, 578), terminar trabajo y acciones de la orden (601, 602, 604, 605), pruebas, recorridos y demo E2 (582) | Garantías por vencimiento y mensaje de reingreso (IT-648, PR 479); OC-21 (citas) espera al cliente; aceptación de Ortega y del cliente |

Totales declarados: 530 rutas, 127 permisos, 135 migraciones `.sql` en 14 módulos (desde el corte anterior: +22 rutas,
+4 permisos y +19 migraciones; lo de los PR abiertos no se cuenta).

Transversal desde el corte anterior: instalación de demostración con taller y facturación en sandbox (583, 588, 589,
591, 595), pruebas de integración en paralelo y por grupos (579, 587, 593, 628, 629, 632).

## Abierto al corte

| PR | Qué es | Estado |
|---|---|---|
| 478 · IT-646 | El central sirve los archivos del portal | Abierto |
| 479 · IT-648 | Garantías activas por vencimiento y mensaje de reingreso | Abierto |
| 480 · IT-645 | El portal conserva la sesión al recargar | Abierto |
| 481 · IT-651 | Portal: pantalla de estado de las sucursales | Abierto |
| 482 · IT-649 | La sucursal restaurada baja y guarda lo que perdió | Borrador |

Discrepancias abiertas:
- `EXP/02-requirements/permisos.md` se comparó completo por última vez el 7-dic (ver `docs/auditoria-memoria-2026-12-07.md`);
  no se ha vuelto a comparar.
- `docs/pendientes-por-construir.md` es un inventario de la mañana del 14-dic: parte de lo que lista ya se fusionó.
- `docs/aceptacion/guion-demo-e2.md` dice que no hay botón para terminar el trabajo ni pantalla para cancelar mano de
  obra; ambos están en `main` (IT-601 e IT-602).
