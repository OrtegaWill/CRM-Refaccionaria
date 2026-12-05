# IT-283 — Revisión (dinero, DEC-170; acotada DEC-105), ciclo 1 de 2

**Veredicto: PASA.** HEAD revisado `3d9598f5`, copia propia en `/tmp/claude-0/rev283`.

- **Reserva:** PASA. Los commits propios de IT-283 (`e9ca8df1`, `9e89636c`, `e3e2f9d6`, `3d9598f5`) solo tocan Caja (Aplicacion, Api, Dominio, LEEME), sus pruebas de integración, `credito/abonos.ts` y su spec, `credito/LEEME.md`, `catalogo-api.md` y la ficha. El resto del diff contra main es de IT-260/273/281, ya revisadas. Sin migraciones; FIN sin cambios.
- **Contrato (SPEC-FIN-001 §5.1, SPEC-VEN-003 §5.1):** PASA. `POST /pos/reembolsos` `tipo:"abono"` + `abonoId`; 428 `fin.abono.autorizar_reversa`; 201 con `resultado.importeRevertido` y `documentosReabiertos`; `GET pagos-reembolsables?documentoTipo=fin.abono`. La pantalla (`reversa-abono.ts:305-311`) manda el mismo cuerpo.
- **Atomicidad POS+FIN:** PASA. `IAbonos.RevertirAsync` corre dentro de `operacion.EjecutarAsync` (FIN exige transacción); una reversa parcial da 422 y el abono sigue `vigente`, sin pagos negativos (`ReversaDeAbonoPorCajaPruebas.cs:110-112`).
- **Dinero:** PASA. La reversa es total (`Reembolsos.cs:202-205`): suma = `importeRevertido` = Σ(importe − cambio) de los pagos; misma forma, tope por pago, orden de cobro y tope de efectivo del turno de quien atiende, por la ruta común. El excedente a saldo a favor ya usado lo rechaza FIN antes de escribir (422 `fin.abono.saldo_favor_usado`), y se propaga.
- **Doble reversa / idempotencia:** PASA. Otro `operacionId`: 409 `fin.abono.ya_revertido`. El mismo `operacionId` con otros `pagoId`: 409 `pos.pago.ya_registrado` (prueba :131-135). Ruta `.Idempotente()` sin cambios. La serialización la dan el `FOR UPDATE` del turno y el del cliente y el abono en FIN.
- **Permisos, autorización y aislamiento:** PASA. 403 sin `fin.abono.registrar` (:97). La autorización se liga a la acción, al abono y al importe, y es de un solo uso (FIN `ExigirAsync`). Un abono de otra sucursal da 404 antes de llamar a FIN, sin crear autorización (:139-161). SQL con `empresa_id` y `sucursal_id` de la sesión.
- **Evento y bitácora:** PASA. 1 `fin.abono.revertido`, 2 `pos.pago.devuelto` y 2 entradas de bitácora `devolver` (:123-126).
- **Pruebas:** integración filtrada (ReversaDeAbonoPorCaja, Caja.ReembolsosPruebas, AbonoPorCaja, LecturaHistoricaCaja) 31/31 en 2 min 48 s, contra el MySQL compartido.
- **Mutaciones, las 3 muertas por aserción (sin cuelgues):** M1, quitar la regla de la reversa total → muere; M2, quitar el 409 de la reversa repetida → muere; M3, quitar `fin.abono.registrar` de la ruta → muere.
- **No verificado** (sin prueba propia por la ruta de caja; se apoya en las rutas comunes o en las pruebas de FIN): dos reversas concurrentes reales, la autoautorización, el 422 con el módulo apagado (`ErroresCaja.ReversaDeAbonoNoDisponible`), el tope de efectivo, el abono sobre un saldo inicial, la sonda sin cuerpo y el corte y arqueo con pagos negativos `fin.abono` (la ruta común ya suma todo el turno).
- **Menores (no bloquean):** `Reembolsos.cs:367`: `version` es opcional para `tipo:"abono"`, mientras que SPEC-FIN-001 §5.1 la lista en el cuerpo; FIN la compara si viene. `Reembolsos.cs:300`: el comentario solo habla del anticipo.
- Pendiente fuera de revisión: la comprobación visual a 1280 px (es del aprobador) y la semilla del motivo `reversaAbono` (N5, del negocio).

Limpieza: sin procesos ni contenedores propios.
