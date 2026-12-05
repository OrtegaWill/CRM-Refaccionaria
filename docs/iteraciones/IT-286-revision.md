# IT-286 — Revisión (facturación, DEC-170; cubre la acotada)

- **Veredicto: PASA.** Commits `3875766e` y `11a55990` en `iter/IT-286-fis-volumen-revision` (base IT-261, ya revisada). Solo lectura, sin compilar ni correr pruebas (encargo).
- **Reserva: PASA.** `3875766e`: prueba nueva `Pruebas/Integracion/Fiscal/VolumenDeRevisionDeNotasPruebas.cs` y la ficha. `11a55990`: `EmisionDeNotasDeCredito.cs` (la tarea), `ReintentoDeNotaDeCreditoPruebas.cs` (su prueba), SPEC-FIS-001 y `Modulos/Fiscal/LEEME.md`, dentro de la ampliación del coordinador (ficha y `docs/estado.md`, `d7825273`).
- **Qué se detecta: PASA.** `EmisionDeNotasDeCredito.cs:186-190`: solo cambia `Add` por `Insert(0, …)`; consultas, conteos, condición `reintentables > 0` y «sin diferencias» iguales. Las demás aserciones (`NotaDeCreditoPruebas.cs:174`, `ReintentoDeNotaDeCreditoPruebas.cs:177`) no dependen del orden; ninguna pantalla lee el texto.
- **fis: PASA.** Sin banderas, parámetros de producto, PAC ni migraciones; la prueba crea parámetros y series solo en su base desechable.
- **Resumen tras el corte: PASA.** El corte está en `Core.Aplicacion/Transversales/Respaldo.cs:41` (500). `VolumenDeRevisionDeNotasPruebas.cs:88` corre la tarea real y exige que `detalle` empiece con el resumen; `ReintentoDeNotaDeCreditoPruebas.cs:155` fija el orden (la mutación «resumen al final» muere ahí, según reporte).
- **Volumen fuera de CI y sin datos: PASA.** `[PruebaDeVolumen(Timeout = 540_000)]` se omite sin `PLATAFORMA_VOLUMEN_REN=1` (`Rendimiento/VolumenDeMostradorPruebas.cs:174-182`); `.github` no la define. `numeros_prueba` y las copias viven en la base de la prueba, que `MySqlDesechable.cs:174` borra. Datos ficticios (folios `VOL-`, `VF`, `VE`).
- **SPEC y LEEME: PASA.** SPEC-FIS-001 §859 y LEEME:154 dicen «al principio» y el porqué; coinciden con el código.
- **Sin secretos ni datos reales: PASA.**
- **No verificado:** compilación, formato y corridas (el programador reporta 4/4 filtradas, Release `-warnaserror` y Arquitectura en verde); queda a la CI.

## Juicio: sin reintentables no hay resumen

Sí conviene corregirlo, pero en otra iteración. Con `reintentables = 0` (el caso común: egresos sin emitir o en espera, sin rechazos) y más de unos 11 documentos, la bitácora conserva una lista parcial sin total y no se nota que está truncada. Además, `conDiferencia` cuenta devoluciones sin egreso vivo, no documentos con diferencia (un egreso de más da diferencia sin sumar). Propuesta: anteponer siempre que haya diferencias «documentos con diferencia: K, devoluciones sin nota: N, reintentables: M». Cambia el texto acordado (el LEEME lo limita a «solo si hay algo que reintentar»; la SPEC no lo condiciona) y las pruebas CP_FIS_71 y DEC_195: lo decide el coordinador con la SPEC, no esta revisión.

Limpieza: sin procesos ni contenedores propios (no se levantó nada).
