# IT-263 — Revisión acotada (ciclo 1 de 2), 2026-12-04

**Veredicto: PASA** (por lectura; commits 44ddd41f, 6e031e7b y 5740f9c7). Sin bloqueantes.

- **Reserva:** los tres commits solo tocan `nucleo/finanzas/finanzas.tipos.ts`, `app/credito/`, SPEC-FIN-001 y la ficha. En la SPEC cambian §5.1, §14 y la fila «Enmienda» del encabezado, que remite a §14.
- **Tipos contra el servidor:** coinciden con `Finanzas.Aplicacion/Consultas.cs`: `documentoVentaId` nulo, `origen`, `referenciaAnterior`, `cargaId` y `partidaId` en por cobrar; `origen` omitido en movimientos de venta; `referenciaAnterior` en saldo a favor; `DocumentoAbiertoDto` sin origen.
- **Ver y abonar un saldo inicial:** por cobrar y abono muestran folio, saldo y la marca «Saldo inicial · referencia»; el abono envía solo `documentoPorCobrarId` (`abono-formulario.spec.ts`, bloque IT-263). Ninguna pantalla de crédito enlaza a una venta.
- **SPEC:** §14 «Aprobada (DEC-207)» concuerda con el registro; «uno por cliente» concuerda con la reversa en `SaldosIniciales.cs`.

## Menores (no bloquean)

1. `finanzas.tipos.ts`, `MovimientoDeCuenta.origen`: el servidor solo lo manda en el `cargo`; los abonos y reversas de un saldo inicial llegan sin él (`Consultas.cs`, estado de cuenta), así que la etiqueta «(saldo inicial)» de `estado-cuenta.ts:29` no se alcanza con el servidor actual. Anterior a esta iteración.
2. En los documentos abiertos del estado de cuenta un saldo inicial solo se distingue por el folio (ya declarado en la ficha).
3. En abono la referencia sale repetida (folio y marca), porque el servidor guarda la referencia como folio.

## No verificado

Por indicación (servidor cargado) no se compiló ni se corrieron pruebas, lint, axe ni mutaciones; las dos mutaciones de la ficha constan solo en el reporte del programador. Nada se fusiona sin la CI en verde.

Limpieza: sin procesos ni contenedores propios.
