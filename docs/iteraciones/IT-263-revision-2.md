# IT-263 — Segunda revisión (DEC-170, dinero)

- **Revisor:** revisor (Opus), 2026-12-04. Commits 44ddd41f, 6e031e7b, 5740f9c7. Solo lectura.
- **Veredicto: PASA.**

## Comprobaciones
1. **Exclusividad: PASA.** 11 archivos, todos en la reserva (`nucleo/finanzas/finanzas.tipos.ts`, `app/credito/*`, SPEC-FIN-001 §5.1 y §14, la ficha).
2. **Importe oculto con `documentoVentaId` nulo: PASA.** Ningún `.ts` fuera de pruebas lee `documentoVentaId` (solo el tipo, `finanzas.tipos.ts:71`); nada filtra ni agrupa por él. `abono-formulario.ts` lista por `track d.id` y muestra `d.saldo` sin cambios; `por-cobrar.ts:100` solo cambia la columna Origen. Prueba: `consultas-fin.spec.ts` (saldo 417.63 visible, sin enlace) y `abono-formulario.spec.ts` (dos filas, saldo visible).
3. **Duplicado o documento equivocado: PASA.** El abono viaja con `documentoPorCobrarId: 'dc-9'` y nada de venta (`abono-formulario.spec.ts`, segunda prueba); la marca es solo texto (`comun-fin.ts` `marcaDeSaldoInicial`), sin cálculo. El `track d.id` evita filas repetidas.
4. **Contrato frente al servidor: PASA.** `Consultas.cs:15-19` manda `DocumentoVentaId` `Guid?`, `Origen` "saldoInicial"/"venta", `ReferenciaAnterior`, `CargaId`, `PartidaId` omitidos si nulos; `MovimientoDeCuenta.Origen` solo "saldoInicial" (`Consultas.cs:169`); `SaldoFavorDto.ReferenciaAnterior` (`Consultas.cs:50`). Coinciden con `finanzas.tipos.ts`.
5. **Enmienda de SPEC-FIN-001: PASA.** §5.1 y §14.4 dicen un `fin.aplicacion.registrada` por cliente con partidas `cargo` revertidas; el servidor publica dentro de `foreach (cliente)` solo si `aplicaciones.Count > 0` (`SaldosIniciales.cs:1135-1170`) y lo prueba `SaldosInicialesPruebas.cs:522-524` (2 eventos, uno por cliente). El respaldo por folio de la marca coincide con §14.3 (`folio` = referencia anterior, línea 313). Estado «Aprobada (DEC-207)» con P-SI-7 pendiente, sin cambiar el texto técnico.
6. **Secretos o datos reales: PASA.** Solo datos sintéticos (`ANT-0001`, 417.63).

## Observaciones (no bloquean)
- En el abono, cuando `referenciaAnterior` falta, la marca repite el folio junto al folio («ANT-0001 Saldo inicial · ANT-0001»). Cosmético.
- `DocumentoAbiertoDto` del estado de cuenta no trae `origen` (ya anotado en la ficha).

## No verificado localmente
- Pruebas de Angular no corridas aquí: carga del servidor 17.4 (> 8, regla 9). Se revisaron sus aserciones; la ejecución queda a la CI. Mutaciones no repetidas.

Limpieza: sin procesos ni contenedores propios.
