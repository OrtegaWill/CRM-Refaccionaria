# IT-160 — Revisión acotada, ciclo 1 (88919ca9, 36bf7aa8, 23b8d1fd; solo lectura, sin compilar ni correr pruebas)

- **Veredicto: FALLA** por pruebas, no por un defecto hallado en el código. Los 13 archivos están en la reserva. Mutaciones, pantallas y repetición de conteos: no verificadas.
- Bloqueos PASA: `ContratosEnProceso.cs` bloquea el saldo (`BloquearAsync`) antes de medir reservas; con ReadCommitted (`ConexionOperacion.cs:109`) ve lo confirmado. Orden conteo, líneas, almacén, saldo (`Conteos.cs`), sin ciclo nuevo hallado.
- Apertura simultánea y autorización PASA: almacén `FOR UPDATE` antes de buscar `abierto`/`cerrado` (carrera ya probada en `ConteosPruebas.cs:220`); R27-2 va antes del 428 y del ajuste; la ruta conserva permiso e idempotencia y «quien cuenta no autoriza».
- Mutaciones RC-1: «existencia sin restar reservado» muere (CP-55); «aplicar a entradas» muere (CP-61); «quitar `FOR UPDATE`» en `AfectaReservasAsync` sobrevive y es equivalente (saldo ya bloqueado). Solo muere (CP-59) si la lectura sin candado se mueve antes de `BloquearAsync`.
- Mutaciones RC-2: «quitar `cerrado`» muere (CP-62/63). «No excluir el ajuste propio» sobrevive y **es equivalente**: el conteo está `cerrado` y su ajuste se crea después de la consulta, en la misma transacción que lo pasa a `autorizado`.
- «Omitir el candado del almacén al autorizar»: no equivalente (ajustaría dos veces), pero puede sobrevivir: `ConteosPendientesPruebas.cs:113` depende del azar. Falta prueba determinista (retener el candado como en CP-59 y exigir que la autorización espere).
- Falta: sin prueba nueva de CP-INV-60, 67 (ni la de DEC-196, ajuste manual posterior) y 68; CP-58 de la ficha es la regresión `correccion_sin_existencia` (confirmar que la cubre una existente); CP-55/57 no comprueban bitácora ni eventos (`CorreccionConReservasPruebas.cs:19`).
- Falta: CP-65 usa una sola línea, no prueba que «solo ajusta las demás» (`ConteosPendientesPruebas.cs:104-109`); no hallé spec de pantalla para `inv.conteo.ajuste_posterior` (`conteo-detalle.ts`). Pendiente de la ficha: LEEME, `catalogo-api.md`, SPEC-COM-001.

# Ciclo 2

`d1ad6b9b`, `df0791ed`: pruebas y formato; la mutación del candado muere. El coordinador da por **PASA** (producto sin cambios); fusionar exige la CI.
