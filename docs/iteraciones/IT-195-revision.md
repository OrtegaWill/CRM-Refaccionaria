# Revisión IT-195 (solo pruebas, CP-FIN-01 a 03)

- **Commit revisado:** 3d82a65c (rama `iter/IT-195-fin-pruebas-con-identificador`).
- **Modo:** acotado, solo lectura. No se compiló ni se corrieron pruebas; la ejecución queda a la CI.
- **Veredicto:** PASA en lectura. Ejecución: no verificada localmente; la CI la comprueba.

## Comprobaciones
1. Reserva: los 4 archivos de `Pruebas/Integracion/Finanzas/` más la ficha. Ninguno fuera. PASA.
2. CP-FIN-01 (AC-FIN-01, límite 10,000, saldo 9,500, venta 1,000): `CreditoExcedidoPorCajaPruebas.cs` deja la venta detenida (428, acción, importe, 1,000 y límite 500), sin documento de venta ni salida de inventario, y prueba el pago de contado (importe pagado 1,000, sin crédito) y la autorización de un solo uso. PASA.
3. CP-FIN-02 (AC-FIN-02, 10,000, 6,000 en Centro, disponible 4,000 en Norte): `CreditoEntreSucursalesPruebas.cs` coincide literal; solo se renombró. PASA.
4. CP-FIN-03 (AC-FIN-03, 500 y 300, abono 600, saldos 0 y 200): `AbonosPruebas.cs` nueva prueba `CP_FIN_03_...` con los valores literales y 2 aplicaciones. PASA.
5. No son tautológicas: los importes son los del expediente; el contrato de la respuesta (`valorSolicitado`, `importePagado`, `saldoPorPagar`, `limiteUsuario`, `accion`) aparece en el servidor por lectura. Solo se revisó por lectura que existan. Cada prueba tiene `Timeout`.
6. Sin secretos ni datos reales: datos ficticios.

## Hallazgos menores (no bloquean)
- `docs/09-testing/matriz-trazabilidad.md:539-543` cita los nombres viejos y dice «No se renombra ninguna». Queda desactualizado tras el merge; lo corrige el coordinador (fuera de la reserva).
- Helpers no leídos en detalle: `MarcoDeCobro.Producto` y el stock inicial de 50 (`EscenarioCobro.cs:48`). Si no coinciden, fallará la CI, no daría falso verde.

## Mutaciones
No corridas (solo lectura, sin compilar).

Ciclo 1 de 2.
Limpieza: sin procesos ni contenedores propios. Worktree de revisión `/tmp/claude-0/rev-IT-195` (rama `revision/IT-195-veredicto`) se conserva por la instrucción de no borrar nada.
