# Estrategia para avanzar más rápido, por módulo

Corte: 2026-12-13, 09:45. Base: `estado-por-modulo.md`, `cola-de-trabajo.md` y tiempos de la CI. Lo marcado «(est.)» es
estimación. No acepta ni cambia alcance.

## 1. Dónde está el tiempo
- Revisadas y sin fusionar: IT-548, 549, 551, 563, 567, 570, 573 a 578. Se programa más rápido de lo que se integra.
- Cada PR de servidor tarda 20 a 70 min por grupo de integración; caben dos a la vez.
- En la Mac, dos compilaciones a la vez suben la carga a 14–40 y el intercambio a 7–8 GB.
- Ningún módulo está aceptado: falta la demo (G2).

## 2. Cambios de método
| # | Cambio | Efecto (est.) |
|---|---|---|
| 1 | Integrar por paquete de módulo, no por ficha. Las ramas encadenadas suben juntas; cada ficha conserva su revisión | 12 PR de servidor pasan a 3 |
| 2 | Fusionar IT-579 y partir después «inventario y compras» (52 min) y «modulos» | Grupo más lento: 70 → 52 min o menos |
| 3 | Medir cuánto de la integración se va en crear y migrar bases de prueba; si es la mayor parte, usar una base plantilla (hipótesis sin medir) | Por medir |
| 4 | Un programador de servidor, uno de pantallas y un revisor. El revisor no repite en local lo que corre la CI, salvo mutaciones de dinero, inventario y aislamiento | Menos esperas por carga |
| 5 | Quitar los árboles de trabajo ya fusionados y excluir `~/wt` de Spotlight (lo decide y hace Ortega) | Menos carga |

## 3. Paquetes
| Orden | Paquete | Contenido |
|---|---|---|
| A | TAL servidor | IT-554 (PR 411) y después IT-567, 570, 573, 575, 577, 578 en un solo PR |
| B | Independientes | IT-548, 549, 551, 563 |
| C | Pantallas de TAL | IT-569 C, 574, 576 |
| D | CRM y REP | IT-580, 581 |
| E | Demo E2 | IT-582 (OC-28), cuando A a D estén en `main` |

## 4. Cierre por módulo
| Módulo | Falta | Cómo cierra |
|---|---|---|
| CORE, TER, INV, COM, FIN, POS | Nada aprobado sin construir (POS: lo que su §14 deja fuera) | Demo de aceptación |
| TAL | Paquetes A, C y E. OC-21 (citas) espera al cliente | A, C, E |
| CRM | IT-580 (lo de recordatorios repetidos ya está en IT-502) | D |
| REP | IT-581 | D |
| VEN | IT-548 e IT-551; VEN-004 es de V2 | B |
| CAT | IT-548; adoptar o unir ya está en IT-549 (sus rutas del portal, tras IT-586); CAT-002 es de V2 | B e IT-586 |
| SYN | IT-551; SYN-06; portal central, licencias y modo emergencia (ADR-015) | Bloque propio, después de E2 |
| AUT | Unidades pesadas (confirmar antes si su sección está aprobada) | Ficha tras confirmar |
| FIS | Timbrado real: datos del emisor y cuenta del proveedor | Depende de Ortega |

## 5. Orden
1. Cerrar TAL (A, C) y lo independiente (B). 2. CRM y REP (D). 3. Demo E2 y aceptación junto con E1. 4. SYN.
