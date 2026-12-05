# Auditoría por lectura: consultas del mostrador y caja (2026-12-05)

Alcance: SQL de búsqueda de productos, precios, existencias, turnos y cuentas por cobrar, contrastado con `database/migrations`. Solo lectura de `main`: no se compiló, ejecutó ni midió nada. Los tiempos y planes quedan por confirmar con las mediciones indicadas.

Rutas abreviadas desde `refaccionarias-platform/src/backend/Modulos/`.
No se repite `2026-12-05-catalogo.md` H4 (`BuscarIdsAsync` con `LIKE '%q%'`). El mismo método alimenta el filtro de texto de existencias (`Inventarios/Inventarios.Aplicacion/Consultas.cs:79-80`), así que su corrección debe cubrir también ese consumidor.

## C1 (alto). La lista de productos ordena por nombre sin índice
- **Dónde:** `Catalogo/Catalogo.Aplicacion/Conceptos.cs:726-728`: `COUNT(*)` y `ORDER BY c.nombre, c.id LIMIT/OFFSET`.
- **Índices** (`database/migrations/cat/0001`): `(empresa_id, codigo)`, `(empresa_id)`, `(empresa_id, estado)`, categoría, marca, unidad, sustituto y FULLTEXT `(nombre, descripcion)`. Ninguno entrega el orden por nombre.
- **Riesgo:** cada página sin texto lee y ordena todos los conceptos que pasan el filtro (con 50,000, los 50,000 para devolver una página).
- **Relacionado:** `Conceptos.cs:910-913`: un texto formado solo por palabras de menos de 3 letras no usa FULLTEXT y recorre `nombre` y `descripcion` con `LIKE '%x%'`, dos veces (conteo y página, `:756-763`).
- **Cambio mínimo:** índice `cat_concepto (empresa_id, nombre, id)`; si el filtro habitual es por estado, `(empresa_id, estado, nombre, id)`. Para palabras cortas, exigir al menos una de 3 letras o buscarlas solo por prefijo de código.
- **Medir:** con 50,000 conceptos, `EXPLAIN ANALYZE` de la consulta de `:728` antes y después; debe desaparecer `Using filesort` y las filas leídas bajar al tamaño de página más el salto.

## C2 (medio). El cálculo de la venta consulta el precio producto por producto
- **Dónde:** `Ventas/Ventas.Aplicacion/CalcularPrecios.cs:229` llama `CopiaParaLaLineaAsync` dentro del ciclo de líneas; `:312` llama `MinimoAsync` por concepto; `:389` repite el patrón para precios convenidos.
- **Costo:** `CopiaParaLaLineaAsync` (`Catalogo/Catalogo.Aplicacion/ListasYPrecios.cs`, junto a `VigenteAsync`, `:801-830`) hace 3 consultas (concepto, precio, impuestos). Con el margen son 4 por concepto distinto: una venta de 30 renglones suma unas 120 idas a la base en cada cálculo. Los índices de cada una existen; el problema es el número.
- **Cambio mínimo:** `CopiasParaLasLineasAsync(ids, lista, fecha)` y `MinimosAsync(ids)` en los contratos de CAT, con `IN (...)`, como ya hacen `ObtenerVariosAsync` e `ImpuestosAsync`.
- **Medir:** contar sentencias (`general_log` o `performance_schema.events_statements_history_long`) al calcular 1, 10 y 50 líneas; hoy crece lineal y debe quedar constante.

## C3 (medio). Sinónimos: `OR` entre dos `IN (subconsulta)`
- **Dónde:** `Automotriz/Automotriz.Aplicacion/ConsultaDeNumeros.cs:110-111`, llamado en la búsqueda de mostrador (`BusquedaDePartes.cs:196`).
- **Riesgo:** `pr.id IN (...) OR pr.tipo_parte_id IN (...)` impide partir de los índices de `parte_referencia_id` y `tipo_parte_id`; el plan esperable recorre los vínculos activos de la empresa en cada búsqueda con texto, aunque no haya ningún sinónimo. `LIMIT` no corta cuando no hay coincidencias.
- **Cambio mínimo:** dos consultas unidas con `UNION` (una por `s.parte_referencia_id`, otra por `s.tipo_parte_id`), cada una partiendo de `aut_sinonimo.termino_normalizado`; o salir antes si el término no tiene sinónimos.
- **Medir:** `EXPLAIN ANALYZE` con un término sin sinónimo y 50,000 vínculos; las filas leídas de `aut_vinculo_concepto` deben ser cero.

## C4 (medio). Lista de turnos: N+1
- **Dónde:** `Caja/Caja.Aplicacion/Turnos.cs:144-146` llama `AccesoATurnos.ComoDtoAsync` (`AccesoATurnos.cs:75`) por renglón.
- **Costo por turno:** caja, usuario, conteo de pagos, esperado (del corte, o sumas de pagos y movimientos si está abierto) y `PendientesCapturadosAsync` (`:103`), que ejecuta la lista completa de pendientes (conteo, página de 1 y usuario) solo para obtener el total. En total, unas 6 a 9 consultas por renglón.
- **Agravante:** en `ix_ven_documento_pendientes` (`ven/0001`) `saldo_por_pagar` (rango `> 0`) va antes de `vendedor_id`, así que cada conteo recorre todos los pendientes de la sucursal.
- **Cambio mínimo:** cargar cajas, usuarios y conteos por lote (`turno_id IN (...) GROUP BY turno_id`); un contrato de VEN que devuelva `COUNT(*) ... GROUP BY vendedor_id` en una consulta.
- **Medir:** sentencias y tiempo de `GET` de turnos con 25 renglones y 2,000 pendientes.

## C5 (medio). Cuentas por cobrar y abonos de toda la empresa
- **Cobrar:** `Finanzas/Finanzas.Aplicacion/Consultas.cs:122-124`. Sin cliente, `WHERE empresa_id` y `ORDER BY vence, fecha_documento, id`; el índice `(empresa_id, tercero_id, vence)` no sirve para ese orden. Cada página lee y ordena todo el histórico, incluidos los saldados. El filtro de vencidos usa `DATE_ADD(vence, ...) < @hoy`, que tampoco puede acotar por índice.
- **Cambio mínimo:** índices `(empresa_id, vence, fecha_documento, id)` y `(empresa_id, estado, vence, fecha_documento, id)`; escribir `vence < DATE_SUB(@hoy, INTERVAL @gracia DAY)`.
- **Abonos:** `Consultas.cs:220-221` ordena por `creado_en DESC` sin índice `(empresa_id, creado_en, id)`. Además `:225` arma cada renglón por separado (`:243-252`: `abonos.ArmarAsync`, tercero, usuario y motivo si hay reversa; el tercero se vuelve a leer dentro de `Abonos.ArmarAsync`).
- **Cambio mínimo:** ese índice y carga por lote de aplicaciones, terceros y usuarios.
- **Medir:** `EXPLAIN ANALYZE` con 100,000 documentos (5 % abiertos) y sentencias de una página de 25 abonos.

## C6 (bajo). Búsqueda de clientes por texto
- **Dónde:** `Terceros/Terceros.Aplicacion/Terceros.cs:714-725`: cuatro `LIKE '%q%'` y un `EXISTS` sobre `ter_contacto` con otros dos, ejecutados en el conteo y en la página.
- **Riesgo:** recorre todos los terceros de la empresa en cada búsqueda. Solo pesa con decenas de miles de clientes.
- **Cambio mínimo:** probar prefijo (`q%`) sobre `nombre`, identificador y teléfono antes del «contiene», o un FULLTEXT sobre los nombres. Cambia la semántica: requiere revisar la especificación.
- **Medir:** tiempo de la ruta con 5,000 y 50,000 clientes antes de decidir.

## Revisado sin hallazgo
Lista y folio de documentos de venta, pagos por turno y por documento, movimientos de caja, kardex por producto y almacén y disponible vendible: tienen índice acorde en las migraciones.
