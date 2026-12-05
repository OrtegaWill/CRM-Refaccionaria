# IT-243 — Segunda revisión (DEC-170, dinero)

- **Fecha:** 2026-12-04. **Alcance:** commits `dc0ac3b5..c1439207`, solo lectura, sin compilar ni correr pruebas (por encargo).
- **Veredicto: PASA** (H1, A1, H2 y bloqueo sin servidor). Queda sujeto a la CI en verde.

## Comprobaciones

| # | Qué | Resultado |
|---|---|---|
| 1 | Exclusividad: los 8 archivos están en la reserva (`pendientes.ts`, `cobro-dialogo.ts`, `venta-mostrador.ts`, `LEEME.md`, sus pruebas, la ficha). `cobro.ts` no cambia. | PASA |
| 2 | H1: `enviado` se fija antes de salir (`pendientes.ts:314`); con el diálogo cerrado y la fase distinta de `captura`/`registrado` la página muestra el folio y `app-envio-sin-respuesta` (`:140-149`); «Cobrar» queda deshabilitado (`:98`) y `cobrar()`/`abrirCobro()` salen sin hacer nada (`:251`, `:298`). El «no registrado» sin cancelar sigue a la vista. Lo resuelto desde la página se dice con el folio enviado y nunca con el de otro documento (`:209-227`). | PASA |
| 3 | No cobrar dos veces: además del bloqueo de la página, `ControladorDeCobro.lanzar` rechaza un envío mientras hay uno por confirmar, enviando o consultando (`cobro.ts:192`), y repetir usa la misma clave. | PASA |
| 4 | Rastro de un envío sin respuesta: se anota en el diario antes de salir (`cobro.ts:206`); al cambiar de sesión o salir, `descartar()` deja la entrada; la venta de mostrador la recupera al entrar, incluidas las de tipo documento (`venta-mostrador.ts:991-1004`). | PASA |
| 5 | A1: `cantidadesInvalidas` (`venta-mostrador.ts:830`) entra en `cobrable` (`:846`), cotización (`:1356`), espera (`:1480`) y `motivoSinCobro`; pendiente, crédito y anticipo pasan por `cobrable`. Se limpia al cancelar, cargar ticket y resolver faltantes. | PASA |
| 6 | H2: Pendientes pide `copia=false` solo la primera vez por documento (`pendientes.ts:345-351`), conforme a SPEC-POS-001 §5.1. | PASA |
| 7 | Sin servidor: `conexion.puedeCobrar()` bloquea el botón y F9 de la venta (`venta-mostrador.ts:406,415,424`, `:1569`), el anticipo (`:1625`), Pendientes (`:98`, `:251`) y el envío del diálogo (`cobro-dialogo.ts:293`). Repetir/consultar siguen con la misma clave: no duplican. | PASA |
| 8 | Pruebas: existe una prueba por cada mutación de la ficha (pendientes.spec H1 x3, H2, H7; venta-mostrador.spec A1, A3). No corridas aquí. | NO VERIFICADO localmente |
| 9 | Sin secretos ni datos reales; nada del giro en el núcleo. | PASA |

## Observaciones (no bloquean; decide el coordinador)

1. La marca de «ya impreso» vive en la pantalla: tras recargar, o si el documento se imprimió en Venta, Pendientes vuelve a dar original. Ya declarado en la ficha; cerrarlo pide al servidor.
2. Preexistente, fuera de IT-243: Pendientes no recupera el diario. Si se sale con un envío sin respuesta y se vuelve a Pendientes (no a Venta), puede salir un cobro nuevo del mismo documento con otra clave; lo frena el saldo del servidor (422 sin saldo), no la pantalla. Conviene una ficha que haga a `lanzar` mirar el diario por `documentoId`.

Limpieza: sin procesos ni contenedores propios (no se levantó nada).
