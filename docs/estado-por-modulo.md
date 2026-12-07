# Estado por módulo

Corte: 2026-12-07 08:30, `main` en `b5be0a0c`. Lo mantiene el coordinador y se
actualiza **al cerrar cada ola** (no cada 20 minutos: lo de minuto a minuto va en
`docs/CHECKPOINT.md`). Creado por la auditoría de memoria del 2026-12-07.

Cómo leerlo:
- **Integrado** = PR fusionado en `main` (comprobable con `git log --merges main | grep IT-nnn`). No implica aceptado.
- **Aceptado** = aceptación escrita de Ortega o del cliente registrada como DEC. Al corte: **ningún módulo aceptado**
  (`docs/plan-19-dic/resumen.md`, «Hoy hay 0 módulos aceptados»; sin DEC de aceptación posterior hasta DEC-246).
- Cifras de código: las que declara cada módulo en `refaccionarias-platform/src/backend/Pruebas/Arquitectura/Cuentas/CuentasDe*.cs`
  (las pruebas de arquitectura fallan si no cuadran) y los `.sql` de `refaccionarias-platform/database/migrations/<prefijo>/`.

| Módulo (prefijo) | Especificaciones aprobadas (entrega) | Rutas / permisos / migraciones `.sql` | Integrado en `main` | En curso al corte | Pendiente (aprobado, sin construir) |
|---|---|---|---|---|---|
| CORE (`core`) | CORE-001, CORE-002 (E1); CORE-003 avisos (V1-c) | 60 / 8 / 16 | E1 | IT-418 AV1 avisos (rama, sin PR) | — |
| SYN (`syn`) | SYN-001 (E1); SYN-002 a 004 (V1); SYN-005 emergencia (V2, ADR-015) | 10 / 5 / 12 | E1 (terminales); V1-a SYN-01 (IT-406) y SYN-02 (IT-411) | IT-419 SYN-03 (rama, sin PR) | SYN-004, SYN-005 |
| TER (`ter`) | TER-001 (E1) | 38 / 9 / 3 | E1; TR1 (IT-412) | — | — |
| CAT (`cat`) | CAT-001 (E1); CAT-002 precios por sucursal (V2) | 40 / 6 / 3 | E1 (con IT-390, concepto) | — | CAT-002 |
| AUT (`aut`) | AUT-001 (E1) | 29 / 2 / 3 | E1 | — | Unidades pesadas (E2, según SPEC-AUT-001) |
| INV (`inv`) | INV-001, INV-002 (E1); INV-003 traspasos y red (V1-d) | 45 / 11 / 5 | E1 | — | INV-003 |
| COM (`com`) | COM-001 (E1); COM-002 (V1-b) | 43 / 8 / 6 | E1; V1-b C1 a C4 y pantallas PC1, PC2 | — | Resto de V1-b según `docs/plan-19-dic/` (PC3 en cola) |
| VEN (`ven`) | VEN-001 a 003 (E1); VEN-004 (V2) | 25 / 15 / 13 | E1 | — | VEN-004 |
| POS (`pos`) | POS-001 (E1; ficha «Implementada» en lo de su §14) | 24 / 7 / 6 | E1 | — | Lo que SPEC-POS-001 §14 deja fuera |
| FIN (`fin`) | FIN-001 (E1); FIN-002 (V1-b) | 26 / 9 / 10 | E1; V1-b F1 a F3 y PF1 | — | PF2 en cola |
| CRM (`crm`) | CRM-001 (E1); CRM-002 embudo (V1-c) | 13 / 2 / 2 | E1 | IT-417 CR1 (PR 263) | Resto de CRM-002 |
| REP (`rep`) | REP-001 (E1); REP-002 (V1-d) | 6 / 6 / 2 | E1 | — | REP-002 |
| FIS (`fis`) | FIS-001 (E1, sin PAC, DEC-167); FIS-002 PAC como diseño (DEC-244) | 40 / 6 / 7 | E1 sin timbrado real; FX1 (IT-414), FX2 (IT-415) contra servidor falso | IT-416 FX3 (PR 262) | Timbrado real: bloqueado por CE-13, CE-10, CE-15 y la cuenta sandbox (solo Ortega); bandera `fis` apagada |
| TAL (`tal`) | TAL-001 a 005 (E2) | 27 / 22 / 2 | Base (IT-388), recepción OC-07 (IT-398), OC-08 (IT-399), pantallas (IT-389, IT-410) | — | Resto de E2 según `docs/borradores/plan-taller-e2.md` y `docs/plan-19-dic/` |

Totales declarados: 426 rutas, 116 permisos, 90 migraciones `.sql` en 14 módulos.

Discrepancias abiertas al corte (ver `docs/auditoria-memoria-2026-12-07.md`):
- `EXP/02-requirements/permisos.md` no lista 11 permisos que el código declara (`cat.precio.autorizar`,
  `com.documento_proveedor.{registrar,autorizar_diferencia}`, `com.requisicion.registrar`, `core.respaldo.consultar`,
  `fin.cxp.{consultar,autorizar_reversa}`, `fin.saldo_inicial.{cargar,autorizar_reversa}`, `ter.tercero.{bloquear,inactivar}`).
  Lista 10 que el código aún no declara; varios están aprobados y por construir (DEC-243: `inv.existencia.consultar_red_cantidad`,
  `rep.crm.consultar`; `syn.emergencia.*` de SPEC-SYN-005).
- El «Estado» de las fichas IT-400 a IT-415 sigue en «En curso» aunque están integradas: manda `git`.

Para regenerar las cifras:

```
for f in refaccionarias-platform/src/backend/Pruebas/Arquitectura/Cuentas/*.cs; do grep -oE 'Rutas: [0-9]+|Permisos: [0-9]+' "$f" | tr '\n' ' '; echo "$f"; done
find refaccionarias-platform/database/migrations -name '*.sql' | wc -l
```
