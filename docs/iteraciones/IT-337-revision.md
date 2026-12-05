# IT-337 — Revisión (dinero, DEC-170; cubre la acotada)

**Veredicto: PASA** (ciclo 1, commit 8f646fc1, 2026-12-05).

- PASA exclusividad: 3 archivos, todos reservados (`operacion-con-diario.ts`, su spec, la ficha). `main` avanzó solo en `docs/`, sin choque.
- PASA dos pestañas no toman la misma entrada: `tomarDeMuerta` (`operacion-con-diario.ts:404-447`) exige el candado de la dueña (`ifAvailable`), luego el de la toma `diario-toma:<grupo>:<id>:<dueña>:<clave>`, que se sostiene mientras vive quien tomó, y relee el diario (misma dueña y clave) antes de `tomar`. Una segunda pestaña falla en uno de los dos candados o en la relectura.
- PASA recuperable: si quien tomó muere, sus candados se sueltan y la entrada (ya a su nombre) se recupera con otro nombre de candado o por latido; si los candados fallan, queda la espera del latido. Una dueña recargada conserva el id y su candado: no se le quita. Pestaña congelada: sigue «viva» por candado y se espera el latido.
- PASA nunca se reenvía: solo `consultarEntrada` (sonda), ningún `enviar`.
- PASA guardia de doble «comprobar de nuevo» (`:246-254`): la libera en `finally`, y `descartar` cambia la vuelta.
- PASA pruebas: spec filtrado, 39/39 (con `flock` de angular.lock; carga del servidor 12.9, sin baterías).
- Mutaciones: M1 quitar la guardia del segundo clic, muere; M2 no exigir el candado de la dueña, muere; M3 sin Web Locks devolver `false` en vez de la toma directa, **sobrevive**.
- Caso declarado 1 (sin `navigator.locks` y `pestanaViva` en `false`): en producción no se alcanza, porque `vivaDe` da `null` sin candados y se espera el latido. Solo lo alcanza una pestaña sustituida en pruebas. Aceptable; por eso M3 sobrevive (observación, no bloquea).
- Caso declarado 2 (`recuperar` con latido vencido usa `tomar` sin candado, `:313-314`): dos pestañas que arrancan a la vez pueden tomar y consultar la misma entrada vencida. Es solo de lectura (doble aviso o consulta), nunca reenvía. Ya estaba en `main` y está fuera de la ficha: **se recomienda una iteración aparte**.
- Observación: el candado de la toma se sostiene toda la vida de la pestaña, aun después de resolver la entrada. Es una acumulación menor de nombres y no bloquea.
- Observación: mientras B sostiene un instante `pos-pestana-<A>`, si A recarga justo entonces se cree duplicada y cambia de id. La entrada la toma B, o queda de un id muerto que se recupera al instante. No queda atascada.
- PASA compatibilidad con IT-329 (`iter/IT-329-cobro-recupera`): archivos disjuntos y diarios distintos. Los candados de toma son distintos (`pos-toma-de-cobro:` frente a `diario-toma:`) y ambos sostienen un instante el mismo `pos-pestana-<dueña>`: si coinciden, uno falla y espera, sin doble toma.
- PASA seguridad y datos: sin secretos ni datos reales; los nombres de candado solo llevan identificadores aleatorios y la clave.
- No verificado en local: lint, `ng build` y la batería completa (los corre la CI).
- Limpieza: sin procesos ni contenedores propios.
