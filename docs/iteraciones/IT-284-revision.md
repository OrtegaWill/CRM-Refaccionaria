# IT-284 — Revisión (dinero, DEC-170; cubre la acotada)

- **Veredicto: PASA.** Commits `25bc4d24` y `0644ec82` sobre `26e79b9a` (main). Ciclo 1 de 2.
- **Reserva:** PASA. `venta-mostrador.ts`, `cobro.ts`, sus spec, `LEEME.md` de `app/ventas` y la ficha; `envio-sin-respuesta.ts` y su spec, con la ampliación del coordinador (01:35) anotada en la ficha.
- **Sonda y diario sin cambios:** PASA. `rutaDeEntrada`, `preguntar`, `anotar` y `diario-de-cobro.ts` no se tocan; la sonda sale de `datos.ruta`, no del `modo`. Las pruebas por clase afirman la consulta y la ruta de la sonda (`/pos/ventas`, `/ven/documentos`, `/pos/cobros`, `/pos/reembolsos`).
- **Textos y acciones por clase:** PASA. `claseDeEntrada` (`cobro.ts:122`) y `TEXTOS_DE_RECUPERACION`. La reversa, el abono y el `documento` sin ruta (entrada vieja, `incierta`) no muestran «Última venta» ni el comprobante (`venta-mostrador.ts:1016`). El aviso «anterior sin confirmar» se toma de la clase (`envio-sin-respuesta.ts:155`). Si la recuperación no tiene cuerpo, no se ofrece «Repetir» ni «Reintentar» (`hayEnvio` es falso).
- **El comprobante se conserva donde corresponde:** PASA. Venta: sí. Cobro de documento: sí, sin folio. El pendiente y el crédito lo conservan porque `recuperar` ya fija su `modo` (`cobro.ts:413`) y el efecto de cierre arma su «Documento pendiente de cobro» o «Venta a crédito». Las pruebas por caso lo comprueban.
- **Pruebas filtradas** (`ventas/venta-mostrador`, `envio-sin-respuesta` y `cobro*`): 113 de 113.
- **Mutaciones (3), todas muertas:**
  - M1, toda entrada se trata como venta: 16 fallas. La primera versión no compiló; se rehízo para que compilara.
  - M2, comprobante para toda clase: 2 fallas (reversa e incierta).
  - M3, `modo` fijado solo para el anticipo, como antes: 5 fallas.
- **Menor (no bloquea):** una entrada vieja de tipo `venta` sin pagos ni ruta pudo ser un pendiente antiguo (lo dice el comentario de `rutaDeEntrada`). `cobro.ts:123` la toma como venta: dice «El cobro anterior sí quedó registrado… No se cobró de nuevo». El comprobante sí corresponde al documento. Ya se comportaba así antes y no hay prueba para este caso.
- **No verificado aquí:** la batería completa, el lint y la compilación los corre la CI. No hay PR.
- Limpieza: sin procesos ni contenedores propios. La copia `/tmp/claude-0/rev-IT-284` se borró.
