# IT-348 — Revisión (dinero, DEC-170; cubre la acotada), ciclo 1

**Veredicto: FALLA** (un solo punto, en U1). Commits revisados: 48dbecee, 26d8c97f, a80ef06c.

| Comprobación | Resultado |
|---|---|
| Exclusividad: 16 archivos, todos en la reserva o su ampliación | PASA |
| Pruebas filtradas (6 spec de `app/ventas`), copia propia en a80ef06c | PASA, 67/67 |
| U1 Enter: `declaracion.ts:78` `enterPasaAlSiguiente` en corte y arqueo (`turno-dialogos.ts:441`, `620`); el botón «Cerrar turno»/«Registrar arqueo» sigue enviando con Enter (el destino no es `input`) | PASA |
| U1 confirmación con formas vacías: se nombran, no sale `POST` hasta aceptar, cancelar no envía | PASA |
| U1 doble envío durante la confirmación (`turno-dialogos.ts:719`, bandera `confirmando`) | **FALLA**: sin prueba |
| U2 cobro: región viva fija y `aria-describedby` al cambio (`cobro-dialogo.ts:65`, `106`) | PASA |
| U3 devolución: región viva fija, vacía al calcular (`devolucion-panel.ts:91`, `491`) | PASA |
| U4 anticipo: error en el campo de referencia (`anticipo-detalle.ts:425`) | PASA |
| Recorridos `.mjs`: llenan con 0 las formas vacías, sin otro cambio | PASA |
| Seguridad / fronteras / secretos: solo pantallas de `ventas`, sin datos reales | PASA |

Mutaciones (copia propia):
- M1 quitar `preventDefault()` en `declaracion.ts:80`: muere (3 pruebas).
- M2 quitar `|| this.confirmando` en `turno-dialogos.ts:719`: **sobrevive** (67/67).
- M3 `errorDeReferencia` siempre `null` en `anticipo-detalle.ts:429`: muere.

Qué corregir (programador de IT-348):
1. `turno-dialogos.spec.ts`: prueba que pulse «Cerrar turno» dos veces con una forma vacía y compruebe una sola `app-confirmacion` abierta y, al aceptar, un solo `POST .../corte`; debe matar M2.
2. Recomendado: `turno-dialogos.ts:786-793`, restablecer `confirmando` en `finally` para que el formulario no quede bloqueado si `confirmar` falla.

Limpieza: sin procesos ni contenedores propios.

## Ciclo 2 (commit 20c80062): PASA

- Prueba nueva de doble pulsación (`turno-dialogos.spec.ts`): una sola `app-confirmacion` y un solo `POST .../corte`. Filtradas `turno-dialogos`, `turno-actual` y `cierre-ajeno`: 39/39.
- M2 (quitar `|| this.confirmando`, `turno-dialogos.ts:719`): ahora muere (1 prueba).
- M4 (quitar `confirmando = false` del `finally`): muere (3 pruebas). El `finally` solo se ejecuta después de que `confirmar` responde; entre ese momento y `guardando.set(true)` solo hay microtareas, así que ninguna pulsación puede volver a enviar.
- Fuera de lo revisado: `git merge origin/main` en la rama choca en `docs/iteraciones/IT-348.md`. Cancelé el merge; resolverlo le toca al coordinador.

Limpieza: sin procesos ni contenedores propios.
