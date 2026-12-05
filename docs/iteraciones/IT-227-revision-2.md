# IT-227 — Segunda revisión (DEC-170, aislamiento entre empresas)

- **Fecha:** 2026-12-04. Solo lectura, sin compilar ni correr pruebas. Commits 729a13ec, a2a4f1c1, 768dc17b.
- **Veredicto: PASA.**

## Comprobaciones
1. **Exclusividad:** 9 `.cs` de TER, CAT y AUT, tres `LEEME.md` y la ficha. Todo dentro de la reserva. PASA.
2. **Filas globales o sin empresa:** las 16 tablas de TER y CAT que se tocan declaran `empresa_id BINARY(16) NOT NULL` (`database/migrations/ter/0001…`, `cat/0001…`). Ninguna fila legítima queda fuera del nuevo filtro. PASA.
3. **`aut_version_catalogo` (`empresa_id NULL` = plataforma):** los UPDATE de `Versiones.cs:150,237,240,293` van detrás de un INSERT con `@e = sesion.EmpresaId` (`:133`) o de `ObtenerInternoAsync(..., propia: true)` (`:201,:272`). Una versión de plataforma nunca llegaba a esos UPDATE, así que el filtro no anula ninguna escritura válida. PASA.
4. **`aut_version_error` (sin `empresa_id`):** `ErroresDeVersionVisible` usa `SqlDeAutomotriz.Visible` (`Comun.cs:160`, que incluye `empresa_id IS NULL`). Los errores de las versiones de plataforma siguen visibles. PASA.
5. **Procesos sin sesión:** `CargaEnSegundoPlano.cs` no se tocó y no llama a `CompletarAsync` ni a `ObtenerInternoAsync`. `PublicoEnGeneral` tampoco se tocó. PASA.
6. **JOIN en `ConsultasCatalogoParaReportes.cs:27`:** al alta y al cambio, el concepto valida su unidad dentro de la empresa (`Conceptos.cs:561`), así que el INNER JOIN con la misma empresa no pierde filas válidas. PASA, pendiente de la CI de REP, que no se corrió en local.

## Las dos sentencias que se dejaron fuera
- **`Terceros.cs:182`** (roles de posibles duplicados): las claves de `criterios` salen de consultas filtradas por `@e` (`:140-166`) y el resultado se proyecta sobre `detalle`, que también está filtrado. No se puede filtrar nada de otra empresa. Es una brecha de defensa en profundidad, no una fuga. No bloquea; conviene añadir `empresa_id = @e` en una iteración posterior.
- **`Conceptos.cs:643`** (`UPDATE cat_servicio_detalle … WHERE concepto_id = @c`): solo se ejecuta cuando `actual.Servicio` no es nulo. `actual` se leyó con el lector filtrado por empresa (ahora con `empresa_id = @e`, `:121`) y `@c` es un GUID de un concepto de la misma empresa. No es explotable. No bloquea; recomiendo añadir `AND empresa_id = @e` por coherencia con H6.

## No verificado
La compilación, las pruebas y las de volumen de AUT y REP no se corrieron en esta revisión: quedan para la CI. Esta revisión solo cubre la lógica de los filtros.

Limpieza: sin procesos ni contenedores propios (no se levantó nada).
