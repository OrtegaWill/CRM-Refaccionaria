# IT-159 — Revisión acotada, ciclo 1 (solo lectura, sin compilar ni correr pruebas): FALLA

1. Salida sin diario: no encontré ninguna entre las que usan diario (cobro/anticipo/abono/reversa `ventas/cobro.ts:192`, devolución `operacion-de-dinero.ts:91`, aplicar anticipo `aplicar-anticipo-dialogo.ts:257`, retiro/depósito `turno-dialogos.ts:318-328`); apertura, corte y saldo a favor no usan diario.
2. De más: nada que no mueva dinero queda bloqueado (pendiente, crédito y cancelación o devolución sin reembolso salen); la consulta no exige `disponible()`.
3. FALLA `ventas/turno-dialogos.ts:248-328`: al reintentar un retiro o depósito ya enviado, si reescribir el diario da `false`, devuelve `SIN_DIARIO` (clase `regla`), que `envio-congelado.ts` trata como no aplicado: borra envío y entrada y dice «No se registró» aunque pudo registrarse.
4. Arreglo: exigir `anotado` solo en el primer envío (como `salio` en `operacion-con-diario.ts:153-160`) y prueba de reintento con escritura fallida. Viene de IT-156 (IT-159 no tocó el archivo, que está en su reserva).
5. No verificado: pruebas, mutación de CP-POS-56 y `npm run verificar` (solo lectura); el fallo de la línea 3 sale de leer el código y requiere que falle la reescritura en el reintento.

# Ciclo 2 (revisor, Opus, por lectura)

**PASA** (`05e03d7d`). Observación menor: sin usuario en sesión el cobro, la devolución y el anticipo no anotan y salen (el retiro no); anotada en la fila.
