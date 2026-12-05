# IT-277 — Revisión (DEC-170, dinero; cubre la acotada)

- **Veredicto: PASA** (ciclo 1 de 2). Revisión de lectura sobre `a2484cca` y `5926542c`, sin compilar ni correr pruebas, por instrucción del coordinador.
- **Reserva:** PASA. Los dos commits tocan solo `Reportes.Dominio/ReportesDeCajaDefinidos.cs`, `Reportes.Aplicacion/ReportesDeCaja.cs`, `Reportes/LEEME.md`, `Pruebas/Integracion/Reportes/ReportesDeCajaYCarteraPruebas.cs`, `SPEC-REP-001`, `catalogo-api.md` y la ficha. Lo de COM y `ProcesarExportaciones.cs` contra main viene de la base (IT-271), no de esta iteración.
- **Sin doble conteo:** PASA. `saldoDeSaldosIniciales` es parte de `saldo` y no se le suma: `ConsultasCarteraParaReportes.cs:30-34` (`SUM(d.saldo)` y `SUM(CASE origen_tipo = 'fin.saldo_inicial')` sobre las mismas filas); el total la suma aparte (`ReportesDeCaja.cs:179`, `ReportesDeCajaDefinidos.cs:56`). La prueba fija saldo 3228.10 = 382.80 + 127.60 + 2417.63 + 300.07 y el total de la columna 2717.70 (`ReportesDeCajaYCarteraPruebas.cs:220-257`).
- **Reversas de saldos iniciales:** PASA por código. La reversa aplica una `cancelacion` por el saldo completo (`SaldosIniciales.cs:1145`), el documento queda en saldo 0 y el filtro `d.saldo > 0` lo saca del saldo y de la columna. El saldo a favor revertido queda en 0 (`UsarAsync`, `:1152`). Menor: ninguna prueba de REP revierte una partida y comprueba que desaparece.
- **Vencido y por vencer:** PASA. Incluyen los saldos iniciales (Cliente Uno: 2417.63 vencido; Cliente Tres: 300.07 por vencer). `soloVencidos` deja 2417.63 en la columna.
- **Aislamiento:** PASA. `d.empresa_id = @e AND d.sucursal_id IN (alcance)`, todo con parámetros. `limite` y `saldoAFavor` son por empresa, como dice §2.4.
- **Permisos:** PASA. Sin cambios: `rep.caja.consultar`, sin alcance propio. La prueba usa un lector que solo tiene ese permiso.
- **REP no lee tablas de FIN:** PASA. El dato llega por `FilaDeCartera.SaldoDeSaldosIniciales` (`Finanzas.Contratos/ConsultasParaReportes.cs:9`); en `Modulos/Reportes` no hay ninguna referencia a `fin_`. El contrato y la consulta de FIN ya traían el dato (FIN-SI-1) y aquí no cambian.
- **Contrato y documentos:** PASA. La clave, el título «De saldos iniciales» y el tipo `importe` coinciden en el código, SPEC-REP-001 §2.4 y `catalogo-api.md`. La prueba usa literales propios.
- **Exportación:** PASA por código. `GeneradorDeArchivoDeReporte.cs:54-56` toma las columnas y los totales de la definición. Menor: falta una prueba de xlsx o pdf con la columna nueva.
- **Mutaciones** (no ejecutadas, por la instrucción de no compilar; análisis): excluir los saldos iniciales del total da 382.80 en vez de 2800.43 y la aserción la mata; con el origen fijo en 0 falla la aserción de 2417.63 y la de 2717.70; quitar la suma del total la mata la aserción de 2717.70.
- **No verificado:** la ejecución de la prueba de integración y de la CI. Queda a `gh pr checks` del coordinador.
- **Secretos y datos reales:** ninguno; nombres y claves ficticios.
- Limpieza: sin procesos ni contenedores propios (no se levantó nada).
