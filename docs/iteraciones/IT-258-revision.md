# IT-258 — Revisión acotada (ciclo 1 de 2)

**Veredicto: PASA** (revisión estática de 2bc4781b y 81ae0be7; sin compilar, por encargo). Se fusiona solo con la CI en verde (Windows y Linux).

- **Reserva:** cumple. En `catalogo-api.md` solo cambian la fila de almacenes y su código en la lista de errores.
- **C-03 / R-C03-1:** `Inventarios.Aplicacion/Almacenes.cs:188-191`, después de `con_existencia` (179-185) y antes de escribir. R-C03-2 y R-C03-3: cubiertos en `AlmacenConNegativosPruebas.cs` (códigos y campos con literales propios), salvo los topes.
- **Aislamiento:** `Almacenes.cs:209-212` filtra empresa y sucursal de la sesión, almacén y estado; todo con parámetros. Sin costos en mensaje ni datos.
- **Concurrencia:** `FOR UPDATE` del almacén (167) contra `FOR SHARE` de `Libro.cs:162`, única vía que inserta negativos; la transacción es READ COMMITTED, así que la consulta ve lo confirmado tras esperar el bloqueo.
- **Mutaciones (por lectura, no ejecutadas por mí):** quitar empresa o sucursal haría contar las filas ajenas de 7 y fallar el 200 esperado; igual al quitar almacén o estado. El programador reporta muertas "sin revisar" y "sin empresa_id".
- **Bloqueantes:** ninguno.
- **Menores:** (1) sin prueba de los topes de 10 nombrados, 20 en datos y "y N más" (`ErroresInventarios.cs:108-118`). (2) Sin prueba de concurrencia desactivar contra salida con negativo. (3) La ficha no reporta ejecutada la mutación de sucursal.
- **No verificado:** compilación, pruebas (13/13 y Arquitectura 349/349 son del reporte del programador), formato y mutaciones; no hay push ni CI.

Limpieza: sin procesos ni contenedores propios.
