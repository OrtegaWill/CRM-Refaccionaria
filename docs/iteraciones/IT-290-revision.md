# IT-290 — Revisión (dinero, DEC-170; cubre la acotada), ciclo 1 de 2

**Veredicto: PASA.** Commits `dce90b28` y `6b4c8912` (2026-12-05).

- **Reserva:** PASA. Solo `app/credito/` (abonos, reversa-abono, sus spec, LEEME), `app/ventas/envio-sin-respuesta.ts` (el texto sale de ahí) y la ficha.
- **C1 (textos):** PASA. `envio-sin-respuesta.ts:298` `TEXTOS_DE_REVERSA` con `[reversa]="true"` (`reversa-abono.ts:141`); los mensajes del controlador sobre un «cobro» se traducen (`reversa-abono.ts:228`). Prueba `reversa-abono.spec.ts` «nunca de cobrar» (`not.toMatch(/cobr/i)`). Venta, cobro y anticipo sin cambio de texto.
- **C2 (Abonos):** PASA. `abonos.ts:147` `consultarReversas()`: solo entradas que esta pestaña puede recuperar (`cobroSinResolverDe`); la de otra pestaña viva avisa y no se consulta (y `recuperar` además exige `tomarCobro`, `cobro.ts:408`). Solo el controlador borra, y solo con `registrado`/`no-registrado`; con `desconocido` la entrada se aparta y sigue. El envío en el aire lo cubre la sonda común (`cobro.ts:183` y `:532`, conjunto del módulo): un 404 con envío vivo da `desconocido`.
- **No revertir dos veces:** PASA. «Revertir» deshabilitado mientras se consulta (`abonos.ts:137`, `:282`); si quedó registrada se recarga la lista («Revertido»); el panel sigue consultando lo pendiente antes de dejar enviar.
- **Pruebas modificadas:** solo se agregaron (0 líneas quitadas en los spec). Las nuevas usan `HttpTestingController` y el diario real.
- **Corrida:** `ng test` de `app/credito` y `app/ventas`: 44 archivos en verde.
- **Mutaciones (3, mueren):** M1 borrar la entrada tras consultar sin respuesta definitiva → muere («sin respuesta definitiva… el aviso y la entrada siguen»). M2 tomar la entrada de otra pestaña viva → muere («la que tiene otra pestaña viva no se consulta ni se borra»). M3 el panel de reversa con textos de cobro → muere (C1).
- **Menores (no bloquean):** (1) no hay prueba en `abonos.spec.ts` de consultar desde el aviso con la reversa todavía en el aire en esta pestaña; la protección es la sonda común, ya probada en ventas. (2) La rama sale de `76310b46`; `main` ya tiene el PR 164 (IT-287, núcleo de empresa, archivos disjuntos): actualizar antes de fusionar (regla 8).
- **No verificado:** CI (sin push ni PR), lint/formato/compilación por la CI.
- Sin secretos ni datos reales.
- Limpieza: sin procesos ni contenedores propios.
