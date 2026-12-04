# IT-214 — Revisión (ciclo 1 de 2)

**Revisor:** modo acotado, 2026-12-04, sobre `081bee56`. Solo lectura del diff contra `origin/main` (sin compilar ni correr pruebas).

## Veredicto: PASA (la fusión queda condicionada a la CI y a la segunda revisión con Opus, DEC-170)

- **Reserva:** PASA. Los 12 archivos del diff están en la reserva; `HistorialDelClientePruebas.cs` y `estado-fiscal*` no se tocan.
- **Guardar en el público:** PASA. `Receptores.cs:45-48` falla antes de validar y escribir (alta y cambio). Prueba: `FacturarAQuienLaPidePruebas.cs:287` (422, sin filas ni bitácora; la fila vieja conserva RFC y versión).
- **Fila guardada al facturar:** PASA. Solo hay dos lecturas de `fis_receptor` para facturar (`SolicitarComprobante.cs:181-189`, `RevisarComprobante.cs:108-116`) y ambas descartan al público; `sustituir` pasa por la primera. Empresa tomada de la sesión.
- **Público sin receptor (BR-FIS-001):** PASA. Misma respuesta que antes sin fila; la venta no se bloquea. Factura a quien la pide (F15) sin cambios.
- **Factura global:** PASA. Ningún archivo de `Globales/` cambia y no lee `fis_receptor`.
- **No se borran filas:** PASA. Sin `DELETE`, `UPDATE` ni migración; la prueba afirma que la fila sigue y se lee por `GET /receptores/{publico}` y `GET /comprobantes?terceroId=`.
- **Pantalla:** PASA. `facturar-dialogo.ts:616-620` deja «sin datos» si `revisar` dice `BR-FIS-001`; mensaje nuevo en `fiscal.mensajes.ts:31`; caso en `facturar.spec.ts:361`.
- **Datos:** RFC y nombres inventados.

## Mutaciones (juzgadas por lectura, no ejecutadas)

1. Admitir el guardado: la mata `A_P3_guardar_..._es_422` (espera 422 y conteos iguales).
2. Usar la fila del público al facturar (en `Solicitar` o en `Revisar`): la mata `A_P3_BR_FIS_001_una_fila_vieja_...` (revisar, facturar y sustituir).
El programador reporta que las dos mueren por aserción.

## Menores (no bloquean)

- Un comprobante `pendiente` armado antes a nombre del público conserva su copia y la cola lo enviaría; uno timbrado y su nota de crédito conservan ese receptor. Está en la ficha y en el LEEME: decidir antes de encender `fis`.
- `facturar-dialogo.ts:617`: el retorno temprano omite los demás impedimentos de la misma revisión; solo ocurre sin datos válidos.
- Falta `fis.receptor.publico_en_general` en `catalogo-api.md` (fuera de reserva; coordinador).

## No verificado

Compilación, formato, pruebas .NET y de Angular, y Windows/Linux: sin ejecución propia ni PR; lo cubre la CI.

Limpieza: sin procesos ni contenedores propios.
