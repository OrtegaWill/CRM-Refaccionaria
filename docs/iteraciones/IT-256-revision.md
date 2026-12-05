# IT-256 — Revisión acotada (ciclo 1 de 2)

- **Veredicto: PASA**, condicionado a la CI en verde (Windows y Linux) antes de fusionar.
- **Revisado:** `688003d7` (y la mezcla `142e0f8f`), por lectura; sin compilar ni ejecutar, por encargo.

## Comprobado

- **Reserva:** el commit toca `Modulos/Reportes/` (código y `LEEME.md`), las pruebas de Reportes y Compras y la ficha. Nada fuera.
- **RP-1:** `ProcesarExportaciones.cs:102-110` deja de tratar el archivo como sobrante al confirmarse «lista»; la depuración (`:131-135`) queda fuera del `try`. La falla sube a `ProcesadorDeExportaciones`, que la registra. Prueba: `AC_IT056_8_RP_1` (estado, descarga y nueva depuración).
- **CO-6:** ya corregido por IT-241 en `Recepciones.cs:272-275` y `Devoluciones.cs:237-240` (422 en `lineas[i].…`). Prueba nueva `SPEC_COM_001_CO_6`: línea repetida después de una buena, sin restos en recepción, historial, bitácora ni existencia.
- **Aislamiento, autorización y secretos:** el cambio no agrega consultas, rutas ni datos en respuestas; la depuración conserva `empresa_id` y solicitante.

## Mutaciones (analizadas por lectura, no ejecutadas)

- Devolver la depuración al `try` sin soltar `guardado`: `AC_IT056_8_RP_1` falla en `Assert.ThrowsAsync`, sin cuelgue.
- Quitar la traducción de llave repetida en recepción o en devolución: `SPEC_COM_001_CO_6` falla en `AssertLineaUsada`.

## Bloqueantes

Ninguno.

## Menores

- `ProcesarExportaciones.cs:155-158`: si una excedente falla siempre al borrarse, corta el ciclo y las más viejas que ella no se depuran.
- `ProcesarExportaciones.cs:102-121`: si `TerminarAsync` lanzara después de confirmarse en la base (confirmación perdida), el `catch` aún borraría el archivo publicado. No es el escenario de RP-1.

## No verificado

- Compilación, formato y ejecución de pruebas (9/9 y Arquitectura 349/349 son del reporte del programador). La rama no está subida ni tiene pull request: no hay CI.

Limpieza: sin procesos ni contenedores propios.
