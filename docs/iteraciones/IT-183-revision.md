# IT-183 — Revisión acotada (ciclo 1 de 2)

**Veredicto: PASA** (revisión de solo lectura, 2026-12-04, HEAD `e79691f6`).

## Comprobado por lectura del diff

- **Reserva:** los 15 archivos del cambio están en la ficha. Sin migraciones, rutas ni permisos nuevos.
- **Receptor elegido solo en venta a público en general:** `ReceptorDelDocumentoAsync` (`SolicitarComprobante.cs`) lo usan `revisar`, `POST /comprobantes` y `sustituir`. Venta nominal con otro receptor: 422 (impedimento en `revisar`). Elegido distinto del público.
- **Aislamiento:** la empresa sale de la sesión; `ITerceros.ObtenerAsync` y `fis_receptor` filtran por empresa; la lectura del receptor del original filtra empresa y sucursal. Tercero ajeno o inexistente: 404.
- **Idempotencia y 409 `BR-FIS-002`:** mismo receptor o sin decirlo, 200 `yaExistia`; otro receptor, con el mismo u otro `comprobanteId`, 409 (`ya_registrado` si ese comprobante ya no ampara). Hay prueba de dos receptores a la vez.
- **Nota de crédito y global:** el egreso copia `factura.ReceptorTerceroId` y sus datos (`EmisionDeNotasDeCredito.cs:441`); la venta facturada no entra a la global. Los dos casos tienen prueba.
- **Pantalla:** envía `receptorTerceroId` y la `versionReceptor` del elegido; no ofrece el público en el selector; venta nominal sin cambios; contrato igual en los dos lados.
- **Mutaciones de la ficha:** las cinco tienen una aserción que las mata (`FacturarAQuienLaPidePruebas.cs`). Evaluado por lectura, no ejecutado en esta revisión.
- Datos de prueba inventados; sin secretos.

## Bloqueantes

Ninguno.

## Menores

1. `SustituirComprobante.cs:107-115`: «sustituir otra vez», con un sustituto ya timbrado, devuelve ese sustituto (`yaExistia`) e ignora un `receptorTerceroId` distinto, sin validarlo. La pantalla ahora permite pedirlo. El comportamiento ya ocurría con uso y forma de pago.
2. `SustituirComprobante.cs:142-148`: repetir el mismo `comprobanteId` de sustituto con otro receptor responde `yaExistia`, no 409. §6.1 punto 6 solo lo exige en `POST /comprobantes`.
3. Hallazgo A-P3 (preexistente, anotado en ficha y LEEME): se pueden guardar datos fiscales en el público en general y facturarle con un RFC ajeno por la API. Requiere decisión antes de encender `fis`.
4. Sin `ter.tercero.consultar` la pantalla trata la venta como nominal (documentado).

## No verificado

- Compilación, pruebas y mutaciones: no se corrió nada, por encargo. Se apoya en el reporte del programador; la corrida completa de Fiscal quedó colgada y las clases restantes dependen de la CI (sin PR todavía).
- La rama está detrás de `main`: actualizarla antes de integrar.
- Falta la segunda revisión con Opus (DEC-170).

Limpieza: sin procesos ni contenedores propios.
