# Pantallas de venta y caja

Detalle por tema: `LEEME-anticipos.md`, `LEEME-correcciones.md` y `LEEME-cotizaciones.md`.

## Rutas

`/venta` (mostrador) y, bajo ventas y caja, `documentos`, `cotizaciones`, `anticipos`, `en-espera`, `reglas`, `facturas`, `turno`, `pendientes`, `turnos` y `cajas` (`rutas.ts`).

## Contratos que usa

Servicios de `bibliotecas/nucleo/`: `ventas`, `pos` y `finanzas` (línea de crédito, solo lectura).

## Venta a crédito (SPEC-VEN-001 §5.1 y §6.1, SPEC-FIN-001 §5.1, AC-FIN-01)

- `Alt+C` envía `POST /ven/documentos` con `aCredito: true`; quien decide el disponible es el servidor.
- El 428 `fin.credito.autorizar_excedente` abre el diálogo de autorización (interceptor). Si no se autoriza ahí, la pantalla ofrece pedirla otra vez o cobrar de contado (`F9`); sin permiso de cobrar, dejar el documento pendiente de cobro.
- El contado es el mismo documento con `aCredito: false` y otra clave de idempotencia.

## Trampas

- `carrito.aCredito` debe volver a falso tras un envío a crédito no registrado, o el cobro de contado saldría a crédito.
- `cobrar()` limpia el rechazo anterior del controlador: si no, el diálogo de cobro lo muestra.
- Al reintentar una respuesta perdida, el rechazo solo lo tiene `ControladorDeCobro`, no `errorDeAccion`.
- Las pruebas se filtran con `ng test --no-watch --include '**/ventas/*.spec.ts'`.
