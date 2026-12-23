# Estado por módulo

Corte: 2026-12-22, `main` en `091b7f772`. Lo mantiene el coordinador y se
actualiza **al cerrar cada ola** (lo de minuto a minuto va en `docs/CHECKPOINT.md`).
Desde el corte anterior (2026-12-14 19:11, `e5d00363`) se fusionaron 139 PR (de los números 478 a 620; lista:
`git log --merges --oneline e5d00363..main`, filtrando «Merge pull request»). Cada fila nombra sus PR según las carpetas
de módulo que tocó cada uno (`git diff --name-only <merge>^1 <merge>`); un PR que toca dos módulos aparece en los dos.

Cómo leerlo:
- **Integrado** = PR fusionado en `main` (`git log --merges main | grep IT-nnn`). No implica aceptado.
- **Aceptado** = aceptación escrita de Ortega o del cliente registrada como DEC. Al corte: **ningún módulo aceptado**;
  falta la demo de aceptación (G2).
- **Instalador:** el último anotado en `docs/CHECKPOINT.md` es el 2026.12.13.1 (`main` `9e2119ee`), sin probar
  instalado. No incluye lo fusionado después (entre otros, el botón «Terminar el trabajo» del taller).
- Cifras: rutas y permisos de `refaccionarias-platform/src/backend/Pruebas/Arquitectura/Cuentas/CuentasDe*.cs`;
  migraciones, los `.sql` de `refaccionarias-platform/database/migrations/<prefijo>/` (`ls *.sql`, sin el `LEEME.md`).
  Las rutas del central (portal y enlace) no tienen cuenta ahí.
- En este corte **no se compiló ni se probó** (solo documentación). Cada PR pasa su CI antes de fusionarse. En `main`
  (`091b7f77`), la corrida de `secretos` sobre `bccebbad` terminó en verde; la de `frontend` sobre `bccebbad` seguía en
  curso y la de `instalador-central` en cola. La del servidor no se consultó en este corte. Las corridas anteriores
  (servidor `74c2846d`, pantallas `95e4250c`, `recorridos` `d9758662`) no se revisaron aquí.
- Las banderas `taller` y `fis` siguen apagadas en el producto; solo la instalación de demostración las enciende.

| Módulo | Rutas / permisos / migraciones | Integrado desde el corte anterior | Pendiente (aprobado, sin construir o sin cerrar) |
|---|---|---|---|
| CORE | 69 / 8 / 29 | Portal central: acceso con segundo factor, endurecimiento, alcance, pantallas y aplicación web (IT-586, 606, 614, 616, 635, 644, 641); licencias (585, 599, 627, 630); modo emergencia: suspender la venta, llaves de PC, credencial y sesión en el central (597, 609, 610, 626); la aplicación abre sin servidor (615); fecha según la zona de la sucursal (562, 565, 571). Desde el 14-dic (carpeta Core): #480 (IT-645), #484 (IT-652), #485 (IT-650), #489 (IT-656), #509 (IT-679a), #511 (IT-683), #516 (IT-685), #526 (IT-688), #528 (IT-691), #530 (IT-690), #536 (IT-694), #540 (IT-704), #543 (IT-710), #561 (IT-727a), #567, #574, #578 (IT-740), #598 (IT-761) | Emisión de licencias desde el portal y llaves raíz (N7 de Ortega); recuperación por correo (falta proveedor), llave de acceso WebAuthn, acceso de soporte; revisión de seguridad externa |
| SYN | 13 / 8 / 27 | SYN-06 (584), precios de sucursal (607), cambios por el flujo y por páginas (617, 625), época nueva al restaurar (618), recuperar lo perdido (643), estado de sucursales en el portal (623, 642), reenvío de PCs (647). Desde el 14-dic (carpeta Sincronizacion): #482 (IT-649), #484 (IT-652), #485 (IT-650), #487 (IT-654), #489 (IT-656), #506 (IT-680), #509 (IT-679a), #511 (IT-683), #512 (IT-684), #516 (IT-685), #517 (IT-679b), #526 (IT-688), #528 (IT-691), #530 (IT-690), #533 (IT-693), #534 (IT-692), #536 (IT-694), #538 (IT-701), #540 (IT-704), #541 (IT-695), #542 (IT-705), #545 (IT-713), #561 (IT-727a), #565 (IT-727b), #566 (IT-733), #573 (IT-736), #598 (IT-761) | El resto de SYN-005 (serie, venta en el central, conciliación, pantallas); sucursal nueva (SPEC-SYN-002 §8.7); prueba de 72 horas; instalador del central (DEC-138) |
| TER | 38 / 9 / 4 | Unidad obligatoria, cambio de propietario y duplicados en pantalla (612, 633, 637). Desde el 14-dic (carpeta Terceros): #488 (IT-657), #515 (IT-668) | — |
| CAT | 47 / 8 / 7 | Categoría y marca en copia firme y adoptar o unir altas urgentes (548, 549); precios por sucursal CAT-002 (596, 600, 603, 607, 619, 622, 640). Desde el 14-dic (carpeta Catalogo): #521 (IT-687), #526 (IT-688), #531 (IT-702), #532 (IT-703), #540 (IT-704), #574, #588 (IT-752, migración 0007), #604 (IT-766) | Porcentajes de la política (dato del negocio); publicación y bandeja de altas urgentes en el portal |
| AUT | 29 / 2 / 3 | Existencia en red por el flujo de cambios (617). Desde el 14-dic: ningún PR toca su carpeta | Unidades pesadas según SPEC-AUT-001 (E2) |
| INV | 54 / 12 / 6 | Desde el 14-dic (carpeta Inventarios): #520 (IT-686), #579 (IT-741), #598 (IT-761) | — |
| COM | 43 / 8 / 6 | Desde el 14-dic (carpeta Compras): #502 (IT-659), #510 (IT-662). Datos demo (595) | — |
| VEN | 26 / 15 / 17 | El central aplica devoluciones y anticipos (551); unidad en venta y cotización, consumos por unidad y factura consolidada, VEN-004 (598, 608, 612, 613, 620, 621, 624). Desde el 14-dic (carpeta Ventas): #505 (IT-677), #587 (IT-750) | VEN-004: detalle por unidad en el comprobante (depende de contador y proveedor de timbrado) |
| POS | 24 / 7 / 6 | Desde el 14-dic (carpeta Caja): #483 (IT-653), #486 (IT-655), #505 (IT-677), #536 (IT-694), #590 (IT-754) | Lo que SPEC-POS-001 §14 deja fuera |
| FIN | 26 / 9 / 10 | Pantallas de saldo a favor y estado de cuenta de proveedor; día «hasta» en estado de cuenta de clientes (631, 636, 639). Desde el 14-dic (carpeta Finanzas): #495 (IT-658), #503 (IT-660) | — |
| CRM | 34 / 4 / 6 | Presupuestos y recomendaciones del taller (580), «Ir al origen» (634). Desde el 14-dic: ningún PR toca su carpeta | Recordatorios repetidos si se purgan avisos; aplicador de CRM en el central (PR 619, abierto) y su línea base (IT-783, en cola) |
| REP | 7 / 10 / 3 | Parámetro de rangos (563), indicadores del taller (581, 638). Desde el 14-dic (carpeta Reportes): #498 (sin IT en el título) | Tableros consolidados del central |
| FIS | 43 / 6 / 10 | Timbrado contra el sandbox del proveedor y sus pantallas (592, 594), zona de la sucursal en claves (571). Desde el 14-dic (carpeta Fiscal): #514 (IT-664), #519 (IT-666), #586 (IT-751), #587 (IT-750) | Timbrado productivo: datos fiscales reales (solo Ortega); bandera `fis` apagada |
| TAL (E2) | 80 / 22 / 11 | Recierre y cobro complementario (539, 572), entrega, crédito, garantías y reingreso (553, 554, 569), pantallas de calidad, cierre y recierre (568), tablero y expediente (575, 576), técnicos, importes y relecturas (567, 570, 573, 574), indicadores y documentos por seguir (577, 578), terminar trabajo y acciones de la orden (601, 602, 604, 605), pruebas, recorridos y demo E2 (582). Desde el 14-dic (carpeta Taller): #479 (IT-648, garantías por vencimiento), #508 (IT-661), #513 (IT-663), #587 (IT-750), #618 (IT-782, archivos del hallazgo) | OC-21 (citas) espera al cliente; aceptación de Ortega y del cliente |

Totales declarados: 533 rutas, 128 permisos, 145 migraciones `.sql` en 14 módulos (desde el corte anterior: +3 rutas,
+1 permiso y +10 migraciones; lo de los PR abiertos no se cuenta).

Transversal desde el corte anterior: instalación de demostración con taller y facturación en sandbox (583, 588, 589,
591, 595), pruebas de integración en paralelo y por grupos (579, 587, 593, 628, 629, 632). Pantallas (carpeta
`src/frontend`, sin fila propia; 41 PR): #478, #479, #480, #481, #484, #490, #491, #493, #497, #499, #501, #504, #518,
#523, #524, #525, #527, #529, #535, #537, #539, #548, #556, #572, #577, #580, #581, #582, #584, #585, #589, #590, #592,
#599, #600, #602, #605, #610, #611, #617, #620.

## Abierto al corte

| PR | Qué es | Estado |
|---|---|---|
| 609 · IT-772 | Recorrido de teclado: cobro de un pendiente | Borrador |
| 612 · IT-771 | Recorrido de taller (PI-TAL-01 y CP-TAL-54) | Borrador |
| 616 · IT-777 | Llaves foráneas de INV, CAT, TER, CRM y REP (NFR-INT-04) | Borrador |
| 619 · IT-753 | Aplicador de CRM en el central | Abierto (no es borrador) |
| 621 · IT-763 | Demo con saldo a favor aplicado al documento del taller (RC-04) | Borrador |

Discrepancias abiertas:
- `EXP/02-requirements/permisos.md` se comparó completo por última vez el 7-dic (ver `docs/auditoria-memoria-2026-12-07.md`);
  no se ha vuelto a comparar.
- `docs/pendientes-por-construir.md` es un inventario de la mañana del 14-dic: parte de lo que lista ya se fusionó.
  La viñeta del central se corrigió en el corte del 22-dic (IT-788).
- `docs/aceptacion/guion-demo-e2.md` dice que no hay botón para terminar el trabajo ni pantalla para cancelar mano de
  obra; ambos están en `main` (IT-601 e IT-602).
