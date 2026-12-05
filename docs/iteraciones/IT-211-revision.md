# IT-211 — Revisión acotada (ciclo 1 de 2)

**Veredicto: PASA** (revisión por lectura del commit c21d10b9; sin compilar ni correr pruebas, por encargo).

- Reserva: los 9 archivos del cambio están en `Modulos/Finanzas/`, `Pruebas/Integracion/Finanzas/` y la ficha.
- FI-1: una entrada por saldo movido con saldo anterior y nuevo (`Finanzas.Aplicacion/SaldosFavor.cs:104`); las agregadas se quitaron; la reversa de abono liga la autorización (`Abonos.cs:406` y `:413`). Prueba `BitacoraDeSaldosPruebas`.
- FI-2: bitácora `devolucion` en la misma transacción, después de las salidas por repetida o sin saldo (`Credito.cs:277`). Prueba con repetición.
- FI-3: transacción y captura por cliente, `PrepararReintento` tras la falla, la cancelación del servidor se propaga, ejecución `fallido` con conteos y tipos de error (`Tareas.cs:115-184`). Prueba en `TareasDeFinanzasPruebas.cs:66`.
- Aislamiento y datos sensibles: sin consultas nuevas sin `empresa_id`; el detalle de la tarea no lleva mensajes de error.
- Mutaciones de la ficha: no repetidas. El programador reporta las tres muertas; por lectura, las aserciones (dos entradas por saldo, una entrada de devolución, dos avisados) las detectan.

## Menores (no bloquean)

- La bitácora de `revertir_abono` sobre saldos nacidos de una cancelación (`Abonos.cs:413`) no tiene aserción propia; la prueba solo cubre el excedente del abono (`:406`).
- `TareasPeriodicasDeFinanzas.cs:48-52`: si falla el registro de la ejecución, los fallos por cliente no llegan al log; queda solo el de la vuelta.

## No verificado

- Compilación, formato, pruebas y mutaciones: los cubren la CI y la evidencia del programador. La rama no tiene push ni PR.
- La rama no contiene `origin/main`: actualizar antes de fusionar y exigir CI verde en Windows y Linux.
- Segunda revisión con Opus (DEC-170): pendiente.

Limpieza: sin procesos ni contenedores propios.
