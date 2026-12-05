# IT-322 — Revisión acotada (ciclo 1 de 2)

- **Commit revisado:** `ab6ea097`. **Veredicto: PASA** (por lectura).
- **Reserva:** cumple; solo `CriteriosLiteralesE1Pruebas.cs` y la ficha.
- **AC-CORE-02:** reproduce Centro/Norte; envía `sucursalId` de Norte en documento y línea; exige registro en Centro o 4xx (con venta de control) y nada en Norte (`ven_documento`, `pos_pago`, `inv_movimiento`).
- **AC-CORE-03:** cifras 5 %, 15 % y 10 % literales; exige 428 con límite 5, línea con 10 %, solicitante, autorizador, motivo y momentos de solicitud y resolución.
- **AC-VEN-08:** 2 piezas en efectivo; autorización con motivo; entrada de 2 que compensa la salida original; pago de -200 en el turno actual (distinto del de la venta); mismo folio y estado cancelado.
- **Bloqueantes:** ninguno.
- **Menor** (`CriteriosLiteralesE1Pruebas.cs:30-66`): Norte no tiene turno abierto (ni se le prepara para vender). Un defecto que tomara toda la sucursal del cuerpo probablemente acabaría en 4xx y pasaría por la rama de rechazo, que el criterio admite. Hoy `VentaConCobroPeticion` no declara `sucursalId`. Para más sensibilidad: preparar Norte para vender o fijar el desenlace esperado (201 en Centro).
- **No verificado:** ejecución de las pruebas (sin integración por carga del servidor; el programador reporta 3 de 3), CI (sin push al programar) y mutaciones (ninguna corrida; la sensibilidad se juzgó por lectura).
- Limpieza: sin procesos ni contenedores propios.
