# IT-214 — Segunda revisión (DEC-170, facturación)

**Revisor, 2026-12-04, Opus. Solo lectura, sin compilar ni correr pruebas** (la evidencia de pruebas es la del programador y la CI). Diff `main...HEAD` (`081bee56`).

**Veredicto: PASA**, con una condición para encender `fis` (punto 4).

1. **Exclusividad:** PASA. Los 12 archivos del diff están en la reserva.
2. **Únicas lecturas de `fis_receptor` para timbrar:** `SolicitarComprobante.cs:181` y `RevisarComprobante.cs:108`, ambas tras `EsPublicoEnGeneralAsync` (`SolicitarComprobante.cs:421`). No hay otra lectura en FIS (grep). El alta y el cambio se cortan en `Receptores.cs:45` antes de validar o escribir.
3. **Caminos revisados:**
   - Sustituir: sin receptor nuevo toma `receptor_tercero_id` del original (`SustituirComprobante.cs:126`) y vuelve a pasar por Solicitar: si es el público, BR-FIS-001. Lo prueba `FacturarAQuienLaPidePruebas` (A_P3_BR_FIS_001).
   - Global: receptor fijo genérico (`FacturaGlobal.cs:419` y `:560`); no lee `fis_receptor`.
   - Nota de crédito y su reintento: copian el receptor de la factura timbrada (`EmisionDeNotasDeCredito.cs:407`). Así debe ser, porque el egreso tiene que coincidir con el CFDI que relaciona. Solo pasa si ya existe una factura a RFC ajeno, y ese caso lo decide una persona (enmienda, punto 3).
   - Cola, reintento y rearmado (`ProcesadorDeCola.cs:105`): usan la copia guardada en `fis_comprobante`. No releen el receptor.
   - Identificación del público: por la bandera `ter_tercero.es_publico_general`, que se crea una sola vez por empresa (`Terceros.cs:199`) y TER no deja cambiarla. Elegir a otro tercero exige `EsPublicoGeneral: false` (`SolicitarComprobante.cs:415`). Sin camino nuevo.
   - Importación de terceros: no marca el público ni escribe `fis_receptor`. Un tercero importado con el nombre «público en general» pero sin la bandera es un cliente nominal. Es error de captura, no de esta iteración (observación).
4. **Comprobante pendiente:** se acepta como pendiente operativo, no como defecto. Uno `pendiente`, armado antes a nombre del público con RFC ajeno, conserva su copia y la cola lo timbraría. Hoy no hay forma de que exista donde `fis` nunca se encendió.
   - **Condición antes de encender `fis` en cualquier base:** consultar `fis_comprobante` con `receptor_tercero_id` = público y RFC no genérico en `pendiente` o `porConfirmar`.
   - Si está `pendiente` y su cola también, se descarta (`DescartarComprobante.cs:54`).
   - Si está en `porConfirmar` no se puede descartar y lo decide una persona.
   - Recomendación (no bloquea): candado en la cola para no timbrar al público con RFC no genérico.
5. **Pruebas:** la A-P3 está invertida. Cubre alta y cambio (422 sin escritura ni bitácora) y que revisar, facturar y sustituir no usen la fila, que sigue legible. Las 2 mutaciones de la ficha mueren según el reporte (no se repitieron).
6. **Pendiente del coordinador:** falta `fis.receptor.publico_en_general` en `catalogo-api.md`, que está fuera de la reserva.

Limpieza: no se levantó ningún proceso ni contenedor.
