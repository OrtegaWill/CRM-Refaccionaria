# IT-072 — Revisión, ciclo 1 (revisor, Opus, 2026-12-03)

**FALLA.** Bloqueantes: (1) tras el segundo rechazo por fecha el comprobante queda `pendiente` con atención; ni la cola ni `/resolver` lo toman y la venta queda amparada para siempre (`ProcesadorDeCola.cs:186`, `ResolverComprobante.cs:142`, `Recuperacion.cs:77`). (2) Faltan `GET /documentos/{documentoId}` y `POST /cola/reanudar`; CP-FIS-66 reanuda con SQL.

Menores: `SolicitarComprobante.cs:337` cuenta sin `empresa_id`; `desde`/`hasta` filtran sobre hora universal; un timbre de un armado anterior queda «no reconocido»; contrato: permiso de `/fis/cola`, `acciones` vacía, código 422 `fis.comprobante.no_descargado`, columna `documento_folio`.

Pasa por lectura: BR-FIS-002, folios sin huecos, aislamiento, secretos, simulador solo en Debug, migración.

## Ciclo 2 (`203726e4`)

**PASA.** Integración filtrada 20/20, Arquitectura 349/349, tres mutaciones muertas. El segundo rechazo por fecha sigue la regla general del punto 8; riesgo heredado de la especificación: se confía en `Rechazado` como definitivo aunque haya habido un envío incierto de los mismos bytes. Quedan los menores del ciclo 1 sobre fechas en hora universal, timbre de un armado anterior y contrato de `/fis/cola`.
