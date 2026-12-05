# IT-273 — Revisión (DEC-170, dinero; acotada DEC-105) — ciclo 1 de 2

**Veredicto: PASA.** Revisado c1569ab1 (propios: 37d638a8, bb4950ea, c1569ab1 sobre ae5340ab).

- **Reserva:** PASA. Tocados `credito/abono-formulario.ts`, `reversa-abono.ts` y sus spec, más `credito/abonos.spec.ts` (ampliación del coordinador, `docs/estado.md:14`) y la ficha.
- **Ruta sondeada = ruta del envío:** PASA. `cobrarAbono` → `POST /pos/cobros` (`finanzas.servicio.ts:131`) y `abono-formulario.ts:290` pasa `{ tipo: 'cobro' }`; `revertirAbono` → `POST /pos/reembolsos` (`finanzas.servicio.ts:154`) y `reversa-abono.ts:42` pasa `{ tipo: 'reembolso' }`. La entrada se anota con esa ruta (`cobro.ts:524`) y el mostrador la lee con `rutaDeEntrada` (`cobro.ts:595`), así que sondea la misma ruta. Saldos iniciales (`saldo-inicial-detalle.ts:572`, `saldos-iniciales.ts:534`) usan envío congelado sin diario de caja ni sonda; `FinanzasServicio` sigue sin plazo: sin cambio.
- **404 sin «no» falso ni duplicado:** PASA. Con ruta, el 404 solo no libera: decide la sonda (`abono-formulario.spec.ts` «DEC-214 R5»; `reversa-abono.spec.ts` «tras un 404… /pos/reembolsos (no a /pos/cobros)», con la misma clave).
- **Entradas viejas (C4):** PASA. Sin ruta no hay POST y queda «desconocido» y bloqueado (`abono-formulario.spec.ts` «DEC-214 C4»). Bloquea el corte hasta que la entrada caduca (7 días; `diseno-h8-plazo.md:12`, C2): no es para siempre.
- **Cierre y reapertura:** PASA por lectura y pruebas existentes. El abono revisa al montar solo las entradas `tipo === 'abono'` (`abono-formulario.ts:405`); la reversa usa un `operacionId` nuevo por documento (`reversa-abono.ts:318`): no se cruzan.
- **Menor (no bloquea):** `adaptador-de-pos.ts:31` ignora la ruta de la entrada y usa la fija del adaptador. Hoy es correcto por el filtro anterior; si una pantalla de crédito llegara a leer entradas de la otra, sondearía la ruta equivocada.
- **Pruebas:** `ng test --include 'aplicacion/src/app/credito/**/*.spec.ts'`: 130 de 130. Delta de main posterior: solo `docs/`, sin `src/`.
- **Mutaciones (3, todas mueren):** M1 abono sin ruta: 6 fallan. M2 reversa con ruta de cobro: 2 fallan. M3 `anotar` no guarda `reembolso` (`cobro.ts:524`): 1 falla.
- **No verificado:** CI de GitHub (sin PR ni push de esta rama).
- Limpieza: sin procesos ni contenedores propios.
