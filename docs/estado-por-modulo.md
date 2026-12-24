# Estado por módulo

Corte: 2026-12-24, `main` en `2cc08dfd4`. Lo mantiene el coordinador y se
actualiza **al cerrar cada ola** (lo de minuto a minuto va en `docs/CHECKPOINT.md`).
Desde el corte anterior (2026-12-22, `091b7f772`) se fusionaron 57 PR (de los números 609 a 712; lista:
`git log --merges --oneline 091b7f772..main`, filtrando «Merge pull request»). Lo fusionado entre el 14 y el 22-dic (139 PR, 478 a 620;
`git log --merges --oneline e5d00363..091b7f772`) sigue anotado en cada fila bajo «Desde el 14-dic». Cada fila nombra sus PR según las carpetas
de módulo que tocó cada uno (`git diff --name-only <merge>^1 <merge>`, carpetas `Modulos/<Módulo>/` y `Pruebas/Integracion/<Módulo>/`); un PR que toca dos módulos aparece en los dos.

Cómo leerlo:
- **Integrado** = PR fusionado en `main` (`git log --merges main | grep IT-nnn`). No implica aceptado.
- **Aceptado** = aceptación escrita de Ortega o del cliente registrada como DEC. Al corte: **ningún módulo aceptado**;
  falta la demo de aceptación (G2).
- **Instalador:** el último anotado en `docs/CHECKPOINT.md` es el 2026.12.13.1 (`main` `9e2119ee`), sin probar
  instalado. No incluye lo fusionado después (entre otros, el botón «Terminar el trabajo» del taller).
- Cifras: rutas y permisos de `refaccionarias-platform/src/backend/Pruebas/Arquitectura/Cuentas/CuentasDe*.cs`;
  migraciones, los `.sql` de `refaccionarias-platform/database/migrations/<prefijo>/` (`ls *.sql`, sin el `LEEME.md`).
  Las rutas del central (portal y enlace) no tienen cuenta ahí.
- En este corte **no se compiló ni se probó** (solo documentación) y **no se consultó la CI de `main`**. Cada PR pasa su CI antes de fusionarse (DEC-312: lo del rediseño, además, con `ver-pr.sh` en LISTO).
- Las banderas `taller` y `fis` siguen apagadas en el producto; solo la instalación de demostración las enciende.

| Módulo | Rutas / permisos / migraciones | Integrado desde el corte anterior | Pendiente (aprobado, sin construir o sin cerrar) |
|---|---|---|---|
| CORE | 69 / 8 / 29 | Portal central: acceso con segundo factor, endurecimiento, alcance, pantallas y aplicación web (IT-586, 606, 614, 616, 635, 644, 641); licencias (585, 599, 627, 630); modo emergencia: suspender la venta, llaves de PC, credencial y sesión en el central (597, 609, 610, 626); la aplicación abre sin servidor (615); fecha según la zona de la sucursal (562, 565, 571). Desde el 14-dic (carpeta Core): #480 (IT-645), #484 (IT-652), #485 (IT-650), #489 (IT-656), #509 (IT-679a), #511 (IT-683), #516 (IT-685), #526 (IT-688), #528 (IT-691), #530 (IT-690), #536 (IT-694), #540 (IT-704), #543 (IT-710), #561 (IT-727a), #567, #574, #578 (IT-740), #598 (IT-761) Desde el 22-dic (carpeta Core, solo pruebas): #692 (pruebas de altas urgentes del portal). | Emisión de licencias desde el portal y llaves raíz (N7 de Ortega); recuperación por correo (falta proveedor), llave de acceso WebAuthn, acceso de soporte; revisión de seguridad externa |
| SYN | 13 / 8 / 27 | SYN-06 (584), precios de sucursal (607), cambios por el flujo y por páginas (617, 625), época nueva al restaurar (618), recuperar lo perdido (643), estado de sucursales en el portal (623, 642), reenvío de PCs (647). Desde el 14-dic (carpeta Sincronizacion): #482 (IT-649), #484 (IT-652), #485 (IT-650), #487 (IT-654), #489 (IT-656), #506 (IT-680), #509 (IT-679a), #511 (IT-683), #512 (IT-684), #516 (IT-685), #517 (IT-679b), #526 (IT-688), #528 (IT-691), #530 (IT-690), #533 (IT-693), #534 (IT-692), #536 (IT-694), #538 (IT-701), #540 (IT-704), #541 (IT-695), #542 (IT-705), #545 (IT-713), #561 (IT-727a), #565 (IT-727b), #566 (IT-733), #573 (IT-736), #598 (IT-761) Desde el 22-dic (carpeta Sincronizacion): #647 (IT-811, eventos informativos del central), #635 (IT-796, orden de eventos en el central), #627 (IT-784, comandos del central sin fugas), #643 (IT-799, `MensajeSeguro`), #619 (IT-753) y #640 (IT-783). | El resto de SYN-005 (serie, venta en el central, conciliación, pantallas); sucursal nueva (SPEC-SYN-002 §8.7); prueba de 72 horas; instalador del central (DEC-138) |
| TER | 38 / 9 / 4 | Unidad obligatoria, cambio de propietario y duplicados en pantalla (612, 633, 637). Desde el 14-dic (carpeta Terceros): #488 (IT-657), #515 (IT-668) Desde el 22-dic: #636 (IT-792, pruebas de edición de clasificaciones y tipos), #616 (IT-777, llaves foráneas en migraciones) y #687 (rama `servidor/estado-todos`, toca varias carpetas). | — |
| CAT | 47 / 8 / 7 | Categoría y marca en copia firme y adoptar o unir altas urgentes (548, 549); precios por sucursal CAT-002 (596, 600, 603, 607, 619, 622, 640). Desde el 14-dic (carpeta Catalogo): #521 (IT-687), #526 (IT-688), #531 (IT-702), #532 (IT-703), #540 (IT-704), #574, #588 (IT-752, migración 0007), #604 (IT-766) Desde el 22-dic: #649 (IT-802, adoptar o unir altas urgentes en el portal), #616 (IT-777, llaves) y #700 (rama `diseno/15-todos-estado`). | Porcentajes de la política (dato del negocio); publicación y bandeja de altas urgentes en el portal |
| AUT | 29 / 2 / 3 | Existencia en red por el flujo de cambios (617). Desde el 14-dic: ningún PR toca su carpeta Desde el 22-dic (carpeta Automotriz): #670 (IT-800, pruebas de activar y descartar la misma versión a la vez) y #687. | Unidades pesadas según SPEC-AUT-001 (E2) |
| INV | 54 / 12 / 6 | Desde el 14-dic (carpeta Inventarios): #520 (IT-686), #579 (IT-741), #598 (IT-761) Desde el 22-dic: #641 (IT-798, pruebas de ajustes concurrentes), #652 (IT-813, dos desenlaces en carreras), #663 (rama `correccion/traspasos-a-sucursal`), #616 (IT-777, llaves) y #687. | — |
| COM | 43 / 8 / 6 | Desde el 14-dic (carpeta Compras): #502 (IT-659), #510 (IT-662). Datos demo (595) Desde el 22-dic: #631 (IT-787, pruebas de proveedor concurrente), #645 (IT-801, cancelar y recibir a la vez), #651 (IT-812) y #652 (IT-813). | — |
| VEN | 26 / 15 / 17 | El central aplica devoluciones y anticipos (551); unidad en venta y cotización, consumos por unidad y factura consolidada, VEN-004 (598, 608, 612, 613, 620, 621, 624). Desde el 14-dic (carpeta Ventas): #505 (IT-677), #587 (IT-750) Desde el 22-dic: #628 (IT-785, anticipos concurrentes), #652 (IT-813) y #687. | VEN-004: detalle por unidad en el comprobante (depende de contador y proveedor de timbrado) |
| POS | 24 / 7 / 6 | Desde el 14-dic (carpeta Caja): #483 (IT-653), #486 (IT-655), #505 (IT-677), #536 (IT-694), #590 (IT-754) Desde el 22-dic: #623 (IT-786, caja con efectivo concurrente) y #651 (IT-812). | Lo que SPEC-POS-001 §14 deja fuera |
| FIN | 26 / 9 / 10 | Pantallas de saldo a favor y estado de cuenta de proveedor; día «hasta» en estado de cuenta de clientes (631, 636, 639). Desde el 14-dic (carpeta Finanzas): #495 (IT-658), #503 (IT-660) Desde el 22-dic: #682 (IT-808, pruebas del orden de bloqueo del proveedor). | — |
| CRM | 34 / 4 / 6 | Presupuestos y recomendaciones del taller (580), «Ir al origen» (634). Desde el 14-dic: ningún PR toca su carpeta Desde el 22-dic: #619 (IT-753, aplicador en el central), #640 (IT-783, línea base), #634 (IT-794, concurrencia), #642 (IT-806, prueba de etapa en conflicto), #657 (IT-819, dos desenlaces), #616 (IT-777, llaves) y #687. | Recordatorios repetidos si se purgan avisos |
| REP | 7 / 10 / 3 | Parámetro de rangos (563), indicadores del taller (581, 638). Desde el 14-dic (carpeta Reportes): #498 (sin IT en el título) Desde el 22-dic: #630 (IT-791, literales de CP) y #616 (IT-777, llaves). | Tableros consolidados del central |
| FIS | 43 / 6 / 10 | Timbrado contra el sandbox del proveedor y sus pantallas (592, 594), zona de la sucursal en claves (571). Desde el 14-dic (carpeta Fiscal): #514 (IT-664), #519 (IT-666), #586 (IT-751), #587 (IT-750) Desde el 22-dic: #681 (IT-828, consolidado con taller). | Timbrado productivo: datos fiscales reales (solo Ortega); bandera `fis` apagada |
| TAL (E2) | 80 / 22 / 11 | Recierre y cobro complementario (539, 572), entrega, crédito, garantías y reingreso (553, 554, 569), pantallas de calidad, cierre y recierre (568), tablero y expediente (575, 576), técnicos, importes y relecturas (567, 570, 573, 574), indicadores y documentos por seguir (577, 578), terminar trabajo y acciones de la orden (601, 602, 604, 605), pruebas, recorridos y demo E2 (582). Desde el 14-dic (carpeta Taller): #479 (IT-648, garantías por vencimiento), #508 (IT-661), #513 (IT-663), #587 (IT-750), #618 (IT-782, archivos del hallazgo) Desde el 22-dic: #639 (IT-797, surtido concurrente), #622 (IT-788, documentación atrasada), #652 (IT-813) y #687. | OC-21 (citas) espera al cliente; aceptación de Ortega y del cliente |

Totales declarados (del corte del 22-dic; no se recalcularon en este corte): 533 rutas, 128 permisos, 145 migraciones `.sql` en 14 módulos (desde el corte anterior: +3 rutas,
+1 permiso y +10 migraciones; lo de los PR abiertos no se cuenta).

Transversal desde el corte anterior: instalación de demostración con taller y facturación en sandbox (583, 588, 589,
591, 595), pruebas de integración en paralelo y por grupos (579, 587, 593, 628, 629, 632). Pantallas (carpeta
`src/frontend`, sin fila propia; 41 PR): #478, #479, #480, #481, #484, #490, #491, #493, #497, #499, #501, #504, #518,
#523, #524, #525, #527, #529, #535, #537, #539, #548, #556, #572, #577, #580, #581, #582, #584, #585, #589, #590, #592,
#599, #600, #602, #605, #610, #611, #617, #620.

Transversal desde el 22-dic: pantallas (carpeta `src/frontend`, sin fila propia; 26 PR): #609, #612, #624, #625, #626, #632, #633, #637, #638, #644, #646, #650, #653, #654, #655, #658, #659, #663, #676, #678, #693, #695, #700, #701, #703, #712. Instalador (`instalador/`): #706. Migraciones de llaves foráneas: #616 (IT-777). Demo: #621 (IT-763). Solo documentación y herramientas: #698 (`docs/fase0-equipo`) y #705 (`docs/guion-rediseno`). Lista: `git log --merges --oneline 091b7f772..main`.

## Abierto al corte

Los 25 PR abiertos el 2026-12-24 (`gh pr list --state open`). Los de base "integra/autorizacion-fase1" son la autorización por equipo físico (DEC-314 y DEC-315): nada entra a `main` hasta que Ortega confirme la fase 0.

| PR | Qué es | Estado |
|---|---|---|
| 711 | IT-849: autorizar-equipo.ps1 y guía para autorizar una PC | Borrador, base "integra/autorizacion-fase1" |
| 710 | IT-874: recorrido del rediseño con filas estables al elegir | Borrador |
| 709 | IT-843: sesión sin desafío con un certificado reconocido | Borrador, base "integra/autorizacion-fase1" |
| 708 | IT-853 (parte 1): ADR-018 y enmienda DEC-314 de SPEC-SYN-001 | Borrador, base "integra/autorizacion-fase1" |
| 707 | IT-857: la huella viaja al central en syn.pc.actualizada | Borrador, base "integra/autorizacion-fase1" |
| 704 | IT-842: huella del equipo desde la conexión TLS (contrato, Kestrel, canal y verificador) | Borrador, base "integra/autorizacion-fase1" |
| 702 | IT-841b: endurecer reversa syn/0028 y autorizar de nuevo | Borrador, base "integra/autorizacion-fase1" |
| 699 | IT-848: renovación diaria del certificado del servidor (ADR-018 decisión 9) | Borrador, base "integra/autorizacion-fase1" |
| 697 | IT-840: los eventos de inventarios llevan las filas completas (R5) | Borrador |
| 694 | IT-838: enmiendas de DEC-300 (D2 a D5) y DEC-292 (a) | Borrador |
| 690 | IT-826: llaves foraneas de VEN (ven/0018) | Borrador |
| 685 | IT-835: eventos de ventas con filas completas | Borrador |
| 684 | IT-836: comando conciliar-base (B5a) | Borrador |
| 679 | IT-831: IFolios.AvanzarHastaAsync | Borrador |
| 677 | IT-834: TER acepta el RFC duplicado con marca de revisión (DEC-305) | Borrador |
| 674 | IT-829 lista de documentos con unidad | Borrador |
| 673 | IT-807: RespuestasApi responde 409 a emergencia.activa y sucursal_en_linea | Abierto (no es borrador) |
| 672 | IT-827: permisos 403 de rutas restantes del portal | Abierto (no es borrador) |
| 671 | IT-823: dos desenlaces en carreras de dinero restantes | Abierto (no es borrador) |
| 669 | IT-825: no emitir órdenes con enlace porEnlazar | Borrador |
| 668 | IT-824: teclado completo en Taller | Abierto (no es borrador) |
| 667 | IT-822: permisos 403 de rutas de PCs y órdenes del portal | Abierto (no es borrador) |
| 666 | IT-821: huecos de dinero en reversa de abono y corte | Abierto (no es borrador) |
| 661 | IT-804: Portal: listar y cancelar invitaciones | Borrador |
| 656 | IT-803: indicadores de taller 7 y 8 (ingresos) | Borrador |

Discrepancias abiertas:
- `EXP/02-requirements/permisos.md` se comparó completo por última vez el 7-dic (ver `docs/auditoria-memoria-2026-12-07.md`);
  no se ha vuelto a comparar.
- `docs/pendientes-por-construir.md` es un inventario del 14-dic; en el corte del 24-dic (IT-839) se anotó en su inicio lo que ya
  se fusionó y se pudo comprobar. El resto de sus líneas no se recotejó.
- `docs/aceptacion/guion-demo-e2.md` dice que no hay botón para terminar el trabajo ni pantalla para cancelar mano de
  obra; ambos están en `main` (IT-601 e IT-602).
