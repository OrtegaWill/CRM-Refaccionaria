# IT-209 — Segunda revisión (DEC-170, dinero), 2026-12-04

**Veredicto: PASA.** Solo lectura del diff contra `origin/main`, la ficha y el borrador (opción A, DEC-207); sin compilar ni correr pruebas: los resultados de pruebas y mutaciones son los del reporte de la ficha, no se repitieron.

| Comprobación | Resultado |
|---|---|
| Otra sucursal o empresa | PASA. La consulta filtra `empresa_id`/`sucursal_id` de la sesión (`Comprobantes.cs:87`); un id ajeno da 422 sin distinguir (prueba con `CopiarPagoAsync`, `ReembolsosPruebas.cs`). El documento ajeno sigue en 404 antes de mirar `reembolso`. |
| Mezcla de operaciones | PASA. Guarda de `turno_id` + `creado_en` (`Comprobantes.cs:110`); `creado_en` es `DATETIME(3)` y lo pone un solo `ahora` por operación (`Reembolsos.cs:200`). Un subconjunto de la operación se acepta: lo no pedido sale bajo COPIA (no da un original de más). |
| Un 422 no deja bitácora | PASA. La validación va antes de la bitácora; cubierto con `copia=true` en todos los rechazos. |
| Reintento e idempotencia | PASA. Los `pagoId` son estables por operación (`idsDePago` por `compensaAPagoId`, solo se limpian en `nuevaOperacion` tras confirmarse; `devolucion-panel.ts:771-774`, `:855-858`); el reintento reenvía el mismo cuerpo. |
| Nota «pagoId del último envío» | PASA. El panel solo muestra un resultado a la vez y no admite otro envío después; lo recuperado usa sus propios `pagoIds` (`devolucion-panel.ts:436`, `cancelacion-panel.ts:237`). Si el último envío no coincidiera con lo registrado, el servidor contesta 422: falla cerrado, sin imprimir un original. Sin prueba de ese caso límite (no bloquea). |
| Recarga | PASA. `ReembolsosPorVer` vive en memoria: tras recargar no hay «Ver el reembolso anterior»; lo recuperado del diario se imprime una vez como original por instancia y sale del diario al resolverse. |
| Otra PC | PASA. Sin diario ni memoria; solo queda la reimpresión (`documentos.ts:365`, `anticipo-detalle.ts:300`) con `copia=true`. La reimpresión antigua del anticipo va sin `reembolso` y con `copia=true` (`anticipo-detalle.ts:306-308`). |
| Concurrencia en el registro de la impresión | PASA dentro del límite aceptado. El servidor no registra impresiones (descartado en el borrador §2); en la pantalla el `Set.add` va antes de abrir el diálogo, así que un doble clic da copia. |
| Plantilla | PASA. Los `false` van después de `*** COPIA ***` y de «Otros reembolsos (COPIA)»; sin el campo, el texto es el de antes (`impresion.ts:118-149`). |

**Riesgo residual (límite aceptado por DEC-207, no viene de esta iteración):** quien tenga `pos.cobro.registrar` y conozca los `pagoId` puede pedir `copia=false` de la misma operación otra vez, por la API o desde dos pestañas o PC con el mismo diario. El servidor confía en la terminal, igual que antes con `copia=false`. Ya no hay ningún camino para que un reembolso **anterior** salga como original.
