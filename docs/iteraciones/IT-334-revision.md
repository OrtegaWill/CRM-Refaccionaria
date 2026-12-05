# IT-334 — Revisión (concurrencia y contratos, DEC-170), ciclo 1 de 2

**Veredicto: FALLA** (commits 1a5f4bbe, 77032c0c, 0977432b; revisado el 2026-12-05)

- Reserva: PASA. El cambio solo toca archivos de la ficha más los `LEEME.md` que amplió el coordinador.
- H4, contrato `IConceptos.BuscarIdsPorTextoAsync`: PASA. Filtra por `c.empresa_id = @e` y parametriza las palabras (`Conceptos.cs:1003-1016`); el límite queda entre 1 y 10,000; `BuscarIdsAsync` no cambia (`ContratosEnProcesoPruebas.cs:22`); la única implementación es `ConceptosEnProceso` y AUT es el único consumidor nuevo.
- **Bloqueante H8: un interbloqueo sin `Idempotency-Key` responde 500.** El `FOR UPDATE` de `Conceptos.cs:617` deja que dos ediciones se bloqueen mutuamente. El reintento de la plataforma solo existe en `IdempotenciaMiddleware.cs:205`, y una petición sin clave se salta ese paso (`:50-56`). `PUT /cat/conceptos/{id}` (`RutasDeConceptos.cs:28` y `:69-73`) no repite la operación por su cuenta, a diferencia de VEN y POS (DEC-139). Así, el 1213 llega al cliente como `ERR-INTERNO`.
  - Reproducción: la prueba de la propia ficha manda la petición sin clave (`ConceptosPruebas.cs:199`, `ReemplazarAsync`). En la corrida filtrada a HEAD falló en `:219` con `Expected "cat.concepto.sustituto_no_valido"` y `Actual "ERR-INTERNO"`.
  - La prueba depende del orden: pasa solo si una edición toma la fila C antes que la otra, lo que explica el 38 de 38 del reporte del programador.
  - Falta: reintento de la operación completa (1213 y 1205) sin clave, o `409 *.reintentable`, y una prueba que cubra el caso sin clave y el caso con clave, sin depender del orden.
- Ciclos: el `FOR UPDATE` sí impide el ciclo, porque la petición perdedora se revierte entera. Lo que falla es la respuesta, no los datos.
- Mutaciones: M1, quitar el `FOR UPDATE` de la cadena: muere (2 respuestas OK). M2, quitar `BuscarIdsPorTextoAsync` de AUT: muere (`[]` en lugar de `["TXT-1"]`).
- Pruebas filtradas (`Catalogo.ConceptosPruebas`, `Catalogo.ContratosEnProcesoPruebas`, `Automotriz.BusquedaPruebas`) contra el MySQL compartido, con candados: 37 de 38; la que falla es H8.
- Menor: el pendiente de H4 sigue abierto. El `LIKE '%q%'` de `BuscarIdsAsync` todavía corre en cada búsqueda, sin medirlo con volumen.
- No verificado: la batería completa en la CI (no hay PR).
- Limpieza: sin procesos ni contenedores propios.

## Ciclo 2 (39b3b499): PASA
- Exclusividad: PASA (Conceptos.cs, ConceptosPruebas.cs, LEEME de CAT y ficha, todos reservados).
- Repetición sin duplicados: PASA. `EditarAsync` (`Conceptos.cs:272`) envuelve la transacción entera en `ReintentoDeOperacion`: bitácora y evento (`:393`) viven dentro y `ConexionOperacion.cs:132` revierte antes de repetir; con clave no repite (`ReintentoDeOperacion.cs`, transacción ajena) y repite el filtro de idempotencia. Edición de sustituto no escribe historial.
- Determinismo: PASA por diseño (`ConceptosPruebas.cs:213-222`). Retiene B y D y suelta con A y C ya bloqueados (`FOR UPDATE NOWAIT`), así que el bloqueo mutuo ocurre siempre; aserta 422 y `cat.concepto.sustituto_no_valido` sin clave y con clave (`:188-190`, `:226-228`).
- Build Release -warnaserror: rc=0. `Catalogo.ConceptosPruebas` con el MySQL compartido y candados: Failed: 0, Passed: 22, Skipped: 0, Total: 22. H8 repetida 2 veces: Failed: 0, Passed: 2;Failed: 0, Passed: 2. Fallas: ninguna
- No verificado: la CI (no hay PR). La carga del servidor estaba arriba de 11, solo se corrió lo filtrado.
- Limpieza: sin procesos ni contenedores propios.
