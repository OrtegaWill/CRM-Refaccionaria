# IT-302 — Revisión (revisor, ciclo 1 de 2, 2026-12-05)

**Veredicto: PASA** (rama `iter/IT-302-cat-importacion` en 6e1b7bbb; revisión de datos, precios e importación, DEC-170, que cubre la acotada).

- **Reserva:** PASA. 5 archivos, todos del módulo CAT, sus pruebas, su LEEME y la ficha.
- **H2:** PASA. `Importaciones.cs:663-669` suma el código de barras a los códigos que ya tiene el concepto y no lo repite: la comparación SQL `valor = @v` no distingue mayúsculas, igual que `ValidarCodigos`. Lo prueba `ImportacionYHistorialDefectosPruebas.cs:19`, con 2 secundarios, otro código de barras y una repetición en mayúsculas o minúsculas.
- **H3:** PASA. `Importaciones.cs:167` usa `Number & ~AllowThousands`: `12,50` y `1,250.00` dan error de fila, tanto al simular como al aplicar (`:46`), y no se guarda nada.
- **H7:** PASA. La simulación valida el estado inactivo, el precio programado (`vigente_desde >= ahora`, la misma regla que `desde <= abierto.Desde` en `ListasYPrecios.cs:348`), las longitudes, que el código de barras no sea igual al código y los topes de importe. Lo prueba `:65` con un error por fila.
- **H9:** PASA en lo funcional. `Conceptos.cs:818-841` filtra antes de paginar y contar, y descarta repetidos por `Id`. Lo prueba `:105`.
- **Aislamiento:** las consultas nuevas llevan `empresa_id` y parámetros. No exponen costos nuevos y no tocan la bitácora.
- **Pruebas locales:** filtro `ImportacionYHistorialDefectosPruebas|Catalogo.Importacion|FR_CAT_014`, 16 de 16 en verde. La batería completa queda para la CI.
- **Mutaciones (3), todas mueren:** M1 (H2, enviar solo el código de barras) hace fallar 1 prueba; M2 (H3, volver a `NumberStyles.Number`) hace fallar 2; M3 (H7, la consulta de programados vacía) hace fallar 1. Todas fallan de forma limpia, sin cuelgue.

**Menores (no bloquean):**
1. H9, rendimiento: un usuario sin `cat.costo.consultar` recorre toda la bitácora del concepto en cada página, aunque no filtre por `tipo`. Por cada bloque de 500 hace un `COUNT(*)` y un `OFFSET`, y lo carga todo en memoria, sin tope (`Conceptos.cs:824-837`). Arreglarlo exige pasar el filtro de acciones a `IConsultaDeHistorial` de CORE (fuera de la reserva). Propuesta: una iteración aparte.
2. H9, prueba: con 6 registros nunca se recorre más de un bloque (500), así que la vuelta del ciclo queda sin probar.
3. H3: `1.250` se lee como 1.25. Es coherente con la regla de punto decimal; no lo cambio sin una decisión del dueño.
4. Sigue pendiente lo que reporta el programador: el cambio de unidad en la simulación, y que `total` cuente registros mientras `datos` trae un renglón por campo.

Limpieza: sin procesos ni contenedores propios (copias `/tmp/claude-0/rev302-revisor-*` retiradas; el pid 685332, que quedó huérfano por la colisión de `rev.sh`, ya está detenido).
