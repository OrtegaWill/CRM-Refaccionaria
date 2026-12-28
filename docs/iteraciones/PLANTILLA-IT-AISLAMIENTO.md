# IT-nnnn: <ruta o grupo de rutas>: <recurso> de OTRA EMPRESA / OTRA SUCURSAL (plantilla de aislamiento)

Complementa `PLANTILLA-IT.md`. Úsala en toda ficha de prueba de aislamiento (BR-CORE-001, BR-CORE-002). Origen: las lecciones de las revisiones Opus (DEC-333, `docs/lecciones.md`).

- **Estado / Tipo / Programa / Entrada:** como en `PLANTILLA-IT.md`. Solo pruebas: cero cambios de producto.

## Rutas (una fila por ruta)
| Acta / fila | Ruta | Filtro que debe actuar (archivo:línea) | Control propio esperado (código exacto) |

## Variantes (obligatorias cuando el recurso tiene empresa y sucursal)
1. **Otra empresa, misma sucursal** (prueba solo el filtro de empresa).
2. **Misma empresa, otra sucursal** (prueba solo el filtro de sucursal, BR-CORE-002).
3. **Otro solicitante o propietario**, si la ruta filtra por persona (mutación propia).
Si la entidad no tiene sucursal (p. ej. AUT) o no filtra por persona, la ficha lo declara con el archivo:línea que lo demuestra.

## Aceptación (pasa o falla)
- El recurso ajeno es REAL (sembrado o movido por SQL con las llaves foráneas activas; todas las tablas que la ruta puede tocar).
- Respuesta exacta: 404 `core.no_existe` (o el código que fija la spec); nunca «distinto de 404». El cuerpo es el mismo que el de un identificador inexistente.
- Sin efecto: conteo de filas y `CHECKSUM TABLE` de todas las tablas salvo `core_idempotencia` (justificar la exclusión), más estado y versión del recurso.
- **Control posterior** con el recurso devuelto a su sitio: 2xx o el 4xx de regla exacto; así el 404 solo lo explica el filtro. No debe quedar vacío por otra barrera (visibilidad por creador, fechas del escenario, estado).
- Si algún caso da 2xx con un recurso ajeno es defecto de producto: detenerse, no corregir y reportar con `archivo:línea`.

## Mutaciones que deben morir (DEC-110; una por filtro, cada una por su propia aserción)
- M1 quitar el filtro de empresa de <archivo:línea>. M2 quitar el de sucursal. M3 quitar el de persona. Cada una se aplica **sola**, en local primero, y muere por una **aserción** (estado HTTP o igualdad), no por excepción ni por otra causa.
- Un mutante equivalente se declara con la razón de código (llamadores, UPDATE previo) y **sin afirmar cobertura de otro PR sin leer su diff**.

## Archivos reservados (exclusivos)
Un archivo de prueba nuevo y esta ficha. Comprobar con `gh pr list --state open --json number,files` y `docs/estado.md`.

## Validación y entrega
Mac: `semaforo-local.sh 'FullyQualifiedName~Clase'`; lab-refax: `probar.sh` filtrado (DEC-325); win-claude: Docker local (DEC-331); VPS: GitHub (DEC-298). PR en borrador; reporte ≤40 líneas.
