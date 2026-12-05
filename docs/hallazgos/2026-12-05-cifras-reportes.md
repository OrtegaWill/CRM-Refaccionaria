# Hallazgos 2026-12-05: cifras de los reportes de E1

Auditoría por lectura de `main`, sin compilar ni ejecutar: nada se reprodujo. Alcance: ventas, márgenes, caja,
inventario valorizado y cartera contra SPEC-REP-001 §2 y §3. No repite `docs/hallazgos/` ni lo que corrige
`iter/IT-309-rep-servidor`. Cifras ficticias. Rutas: `M/` = `refaccionarias-platform/src/backend/Modulos/`.

## H-1 (media). `cobros` suma los anticipos en el neto y no tiene su columna
- **Dónde:** `M/Caja/Caja.Aplicacion/ConsultasCajaParaReportes.cs:15-19` (`Medidas` solo separa `ven.documento` y `fin.abono`);
  `M/Reportes/Reportes.Aplicacion/ReportesDeCaja.cs:99-108` y `:139-148`. Caja graba `pagado_tipo = 'ven.anticipo'`
  (`M/Caja/Caja.Aplicacion/Anticipos.cs:63`); REP no menciona anticipos.
- **Criterio:** SPEC-REP-001 §2.4, `cobros`: `deVentas` y `deAbonos` son el neto de cada tipo y «un tipo nuevo agrega columna en su entrega».
- **Escenario:** en un día, ventas cobradas 1,000, abonos 200 y un anticipo recibido de 300: `neto` = 1,500,
  `deVentas` = 1,000, `deAbonos` = 200; faltan 300 sin explicación en filas y totales. Si solo se devuelve un anticipo
  de 300, `neto` = -300 con ambas columnas en cero.
- **Corrección mínima:** una medida más (`pagado_tipo = 'ven.anticipo'`, mismo signo que las otras) y la columna y total
  `deAnticipos` en la definición de `cobros`, en `FilaDeCobro` y `TotalesDeCobros`. Anotar la columna en SPEC-REP-001 §2.4.
- **Prueba:** integración con los tres cobros y la devolución del anticipo: `neto = deVentas + deAbonos + deAnticipos`
  en cada agrupación y en totales.

## H-2 (media; confirmar lectura con el coordinador). En `cortes`, una forma de pago tapa a otra
- **Dónde:** `M/Caja/Caja.Aplicacion/Cortes.cs:377` guarda `diferencia_total` como suma con signo;
  `M/Caja/Caja.Aplicacion/ConsultasCajaParaReportes.cs:84` filtra `soloConDiferencia` por ese neto y `:112-114`
  calcula `faltantes` y `sobrantes` sobre el neto de cada turno.
- **Criterio:** SPEC-REP-001 §2.4, `cortes`: faltantes y sobrantes «por separado, para que uno no tape al otro»; §2.6 I5
  (por turno y forma, `diferencia = sobrantes − faltantes`). El corte mismo no compensa formas
  (`M/Caja/Caja.Dominio/CalculoDelCorte.cs`, `FueraDeTolerancia`, SPEC-POS-001 §5.1).
- **Escenario:** tolerancia 5; efectivo esperado 1,000 y declarado 900; tarjeta esperada 500 y declarada 600. El corte
  exige autorización, pero el reporte da `faltantes` = 0 y `sobrantes` = 0, y con `soloConDiferencia` el turno no aparece.
- **Corrección mínima:** `faltantes` y `sobrantes` = suma de las diferencias negativas y positivas de `Formas`;
  `soloConDiferencia` = `EXISTS` en `pos_corte_forma` con `diferencia <> 0` para el corte vigente. `diferencia` sigue
  siendo el neto.
- **Prueba:** integración con ese turno: totales `diferencia` 0, `faltantes` 100, `sobrantes` 100, y aparece con
  `soloConDiferencia=true`.

## Revisado sin defecto demostrable
Venta, cancelación y devolución cada una en su fecha (con impuestos y redondeo), márgenes con costo de la línea,
existencias al cierre de un día local, y cartera (salvo lo que ya corrige IT-309). No se verificó el cálculo de los
límites de día en CORE (`IPeriodosDeReporte`), excepciones, exportaciones ni indicadores de taller.
