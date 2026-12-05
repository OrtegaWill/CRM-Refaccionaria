# IT-288 — Revisión (dinero y migración, DEC-170; ciclo 1 de 2)

**Veredicto: PASA.** Commits `044b335b` y `218439b5`, base `626e249a` (= `origin/main`).

- **Reserva:** PASA. Los 9 archivos están en la ficha. `Pruebas/Arquitectura/Cuentas/CuentasDeFinanzas.cs` es la huella que exigen las pruebas de migraciones; `catalogo-tablas.md` y `diccionario-datos.md` son el modelo de datos de FIN.
- **Migración aditiva:** PASA. `fin/0004` solo agrega una columna `NULL` y una llave única. Se probó la actualización desde una tabla de `fin/0003` con 3 cargas `revertida` de la misma empresa: 3 filas, las 3 en nulo y sin choque, porque MySQL admite varios nulos en la llave única.
- **Unicidad sin romper flujos legítimos:** PASA. Solo se escribe al revertir una carga entera, `SaldosIniciales.cs:1175`. La reversa de partida no la toca, `:1187`. Una operación ya usada en partidas se sigue reconociendo por la consulta unida, `:1214-1216`.
- **Repetición e idempotencia:** PASA. R9 cubre la misma carga, una partida de otra carga y otra carga entera: responden 409 `operacion_repetida` con el registro de la primera, sin escribir eventos. R13 cubre la carrera: la llave única detiene la segunda reversa (`catch` en `:1180`); la transacción es READ COMMITTED (`ConexionOperacion.cs:109`) y se revierte al fallar, así que la autorización queda sin usar.
- **Aislamiento:** PASA. `empresa_id` está en el UPDATE, en las dos ramas de la consulta unida y en la llave.
- **Pruebas:** PASA. `SaldosInicialesPruebas` y `Integracion.Migraciones`, 63/63, con el MySQL compartido y el candado.
- **Mutaciones (3/3 mueren):**
  - el programador quitó el guardado de la operación: muere;
  - M1, la consulta no mira la carga: R9 da `transicion_invalida` y R13 trae otro registro;
  - M2, sin capturar la llave repetida: R13 da `ERR-INTERNO`.
- **Hueco que queda (menor, no bloquea):** dos reversas simultáneas de partidas de cargas distintas, o una de partida contra una entera, pueden confirmar con el mismo `operacionId`. No duplica dinero: cada destino se serializa con `FOR UPDATE` y lleva su propia autorización. Solo rompe la unicidad de la operación cuando el cliente reutiliza un id en dos destinos. Ya está documentado en SPEC §14.3 y en `LEEME.md`. Se recomienda una tabla de operaciones en una iteración aparte, a decisión del coordinador.
- **No verificado en local:** Release completo, formato y la batería completa. Quedan para la CI.

Limpieza: sin procesos ni contenedores propios.
