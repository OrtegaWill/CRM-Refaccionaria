# Hallazgos INV — 2026-12-05 (auditoría por lectura, `main` en f6ca9d86)

Alcance: `Modulos/Inventarios` contra SPEC-INV-001, SPEC-INV-002 y BR-INV-001 a 012; concurrencia, idempotencia y evento en la misma transacción.
Método: solo lectura; no se compiló ni se corrió nada. Se revisó que no estuvieran ya anotados en `docs/iteraciones/`.

## H-1 (alta). Cerrar un traspaso recibido completo falla con error de SQL

- **Dónde:** `Inventarios.Aplicacion/Traspasos.cs:593-600` llama `unidad.BloquearAsync(conDiferencia…)` sin revisar antes que la lista tenga algo; con todo recibido, `conDiferencia` está vacía. `Inventarios.Aplicacion/Libro.cs:160-165` arma entonces `… AND id IN () FOR SHARE` (`Parametros("@a", 0)` devuelve cadena vacía), que MySQL rechaza (1064).
- **Regla:** SPEC-INV-002 §traspasos, `POST /inv/traspasos/{id}/cerrar`: «Con todo recibido, cierra sin más». AC-INV-02.
- **Escenario:** solicitar, autorizar, enviar 5, recibir 5 buenas (`recibido`) y `POST …/cerrar {version}`. Resultado: 500 y el traspaso se queda en `recibido` para siempre. Cuenta como proceso abierto (`ProcesosAbiertos.cs`), así que impide deshabilitar INV (IT-224).
- **Por qué no lo vio nadie:** ninguna prueba cierra un traspaso sin diferencia. `TraspasosPruebas.cs:105,213` y `PropiedadDelLibroConTraspasosPruebas.cs:72-74` (`suerte == 3` siempre recibe menos) cierran siempre con diferencia.
- **Corrección mínima:** en `Traspasos.cs`, pasar el `BloquearAsync` de la línea 600 dentro del `if (conDiferencia.Count > 0)` de la línea 607. Como defensa, en `Libro.cs:139` hacer que `BloquearAsync` devuelva `Resultado.Correcto()` cuando no hay pares.
- **Prueba que debe fallar hoy:** en `TraspasosPruebas`, `Cerrar_traspaso_recibido_completo_sin_motivo_cierra_sin_ajuste`. Recibe todo, cierra sin `motivo` y espera 200, `estado = cerrado`, `ajusteId = null` y `en_transito = 0`.

## H-2 (media). Reducir una reserva hasta lo consumido la pasa a `consumida` sin evento

- **Dónde:** `Inventarios.Aplicacion/Reservas.cs:110-124`. Con la reserva `activa` y un objetivo menor que su cantidad, si `nuevaCantidad == fila.Consumida` el estado pasa a `consumida` y `reservado` baja. En `Reservas.cs:162-165` solo se publica cuando `reactivada`.
- **Regla:** SPEC-INV-001 §5 (línea 62), que pide `inv.reserva.creada`, `.consumida` y `.liberada` «en cada cambio de estado de una reserva», en la misma transacción. Regla dura 11.
- **Escenario:** `Reservar(origen, q=5)`, `ConsumirReserva(…, 3)` y luego `Reservar(origen, q=3)`. La fila queda `consumida`, el saldo baja 2 de `reservado` y la bandeja de salida no tiene ningún `inv.reserva.consumida`. Quien replica desde los eventos (SYN o central) ve la reserva activa con 2 pendientes.
- **Corrección mínima:** en `Reservas.cs`, después del `UPDATE` (`:157-161`), publicar `EventosDeInventarios.ReservaConsumida` con `nuevaCantidad` y `fila.Consumida` cuando `estado == Consumida && fila.Estado == Activa`.
- **Prueba que debe fallar hoy:** en `ReservasDeContratosPruebas`, `Reducir_reserva_a_lo_consumido_publica_reserva_consumida`. Hace el escenario de arriba y cuenta un `inv.reserva.consumida` con `pendiente = 0`.

## H-3 (media). Repetir `ConsumirReserva` con otros datos devuelve éxito y no consume nada

- **Dónde:** `Inventarios.Aplicacion/Reservas.cs:209-213`. Si `origenMovimiento` y `tipo` ya produjeron un movimiento, devuelve ese movimiento sin comparar la reserva, el producto, el almacén ni la cantidad. El camino común sí los compara (`Libro.cs:399-404`, `inv.movimiento.origen_con_datos_distintos`), igual que `CompensarAsync` (`ContratosEnProceso.cs:195-197`).
- **Regla:** BR-INV-009: repetir **la misma** solicitud devuelve el existente. SPEC-INV-001 §5.1 define `origen_con_datos_distintos` para otro concepto o almacén.
- **Escenario:** `ConsumirReserva(resA, mov1, "salida_consumo_orden", 2)` y después `ConsumirReserva(resB, mov1, "salida_consumo_orden", 5)`, con resB de otro producto. La segunda responde correcto con el movimiento de A. resB sigue `activa`, sin salida, y quien llama (TAL o VEN) cree que surtió.
- **Corrección mínima:** en `Reservas.cs:210`, leer el movimiento existente con producto, almacén, cantidad y sentido (por ejemplo, exponer en `UnidadDeLibro` un `BuscarRegistradoAsync` que reciba la `SolicitudDeMovimiento` y use `Existe`). Si no coincide con `sinBloqueo.ConceptoId`, `sinBloqueo.AlmacenId` y `q`, devolver `OrigenConDatosDistintos`.
- **Prueba que debe fallar hoy:** en `ReservasYNegativosPruebas`, `Consumir_reserva_repetida_con_otra_reserva_o_cantidad_es_origen_con_datos_distintos`. Cubre los dos casos: otra reserva y otra cantidad.

## Revisado sin defecto demostrable
Idempotencia por origen y choque de llave (`Libro.cs:270-340`); orden de bloqueo costo→saldo y suma de la sucursal bajo `READ COMMITTED` (`ConexionOperacion.cs:109`); negativo con parámetro, permiso, bitácora y regularización (`Libro.cs:406-460`); compensación con reservas (R26-1); envío y recepción de traspasos y tránsito contra `VerificarSaldosAsync`; conteo (fórmula R27-4, segregación y ajustes posteriores); ajuste de traspaso sin movimiento (T7); vencidas (BR-INV-012); costo oculto sin `cat.costo.consultar`; todas las rutas de escritura con `.Idempotente()`.
