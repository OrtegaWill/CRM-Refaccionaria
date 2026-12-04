# IT-182 — Revisión acotada (ciclo 1 de 2)

**Veredicto: PASA** (revisión de solo lectura sobre `df30a769`; la fusión queda condicionada a la CI en verde).

## Comprobado leyendo

- **Reserva:** los 6 archivos del cambio están en la ficha. Sin secretos ni datos reales.
- **Contrato:** las firmas no cambian (`enviar` y `reintentar` ya admitían `null`). Los consumidores que llaman `descartar()` tratan `null` sin dejar `ocupado` ni la fase colgados: compras (compra, corrección, devolución, detalle), ventas (anticipo, devolución, cancelación, aplicar anticipo, movimiento de caja, `ControladorDeCobro`), crédito (línea), inventarios (conteo, ajuste, traspaso, apertura) y fiscal (atender, reintentar nota, cancelar y sustituir). `cobro.ts:209-211`: con `null`, `confirmarRepetido` sale porque la fase es `captura`.
- **Diario:** una respuesta posterior a `descartar()` no llega a `cerrar` ni a `resolver`; la entrada queda a nombre de quien envió y `recuperar` la vuelve a consultar. Con el envío en el aire, un 404 es `desconocido`.
- **Sin reenvío automático:** `descartar()` anula la llamada congelada; descartado antes de salir, no sale.
- **Pruebas:** usan diferidas y un diario en memoria; cubren las dos mutaciones de la ficha (fase revivida y entrada perdida).

## Menores (no bloquean)

1. `aplicacion/src/app/ventas/cobro.ts:219` (`consultar`), `:248` (`recuperar`) y `consultarSinConfirmar`: una respuesta tardía tras `descartar()` aún puede cambiar la fase y resolver el diario de cobros, sin la protección del 404. Fuera de reserva y ya declarado por el programador: conviene una iteración propia (dinero).
2. `bibliotecas/nucleo/comun/operacion-con-diario.ts`: `enElAire` es por pestaña. Tras `descartar()` se detiene el latido (ya ocurría antes), así que otra pestaña podría tomar la entrada al vencer y borrarla con un 404 si el envío siguiera sin responder.

## No verificado

- Pruebas, compilación, lint y mutaciones: no se corrieron (encargo de solo lectura, carga 12.98) y la rama no tiene CI. El resultado de `npm run verificar` y de las mutaciones es el reportado por el programador.

Limpieza: sin procesos ni contenedores propios.
