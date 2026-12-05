# Auditoría por lectura: sesión vencida, cambio de persona y envíos en vuelo (2026-12-05)

Solo lectura sobre `main`, sin compilar ni correr pruebas. Rutas relativas a
`refaccionarias-platform/src/frontend`. Contra SPEC-CORE-001 (DEC-088 a), SPEC-CORE-002
(idempotencia) y SPEC-POS-001 §5.1 («Si se pierde la respuesta de un cobro»). No se repite lo ya
anotado en los demás archivos de esta carpeta (en particular K2, K3, K6, T3, F1, F3 y F4).

## H1. Alta. El cobro sin confirmar no se recupera si la misma persona entra escribiendo su usuario con otras mayúsculas

- **Dónde:** `bibliotecas/nucleo/sesion/sesion.servicio.ts:211` guarda como `usuario` el texto tecleado
  (`aplicacion/src/app/inicio-sesion/inicio-sesion.ts:86` solo recorta espacios). Los diarios filtran
  por igualdad exacta (`bibliotecas/nucleo/comun/diario-de-envios.ts:228`, `:233`, `:237`) y se
  consultan con ese texto (`aplicacion/src/app/ventas/venta-mostrador.ts:1023-1025`,
  `ventas/turno-actual.ts:359-362`). El servidor no distingue mayúsculas en `nombre_acceso`
  (`../backend/Modulos/Core/Core.Infraestructura/Mapeo/Mapeos.cs:114-115`, `utf8mb4_0900_as_ci`).
- **Escenario:** un cobro queda sin respuesta y el equipo se reinicia. La misma persona inicia sesión
  con su usuario escrito con distinta capitalización. La venta no consulta ni avisa del cobro
  pendiente, el corte no se bloquea y la venta puede capturarse otra vez con identificadores nuevos.
  Aplica igual a los diarios de dinero, caja, compras e inventarios.
- **Contra:** SPEC-POS-001 §5.1, puntos 2 y 3.
- **Corrección mínima:** identificar al dueño de cada entrada por el `usuarioId` que ya devuelve el
  inicio de sesión (`bibliotecas/nucleo/sesion/sesion.tipos.ts:46`), o normalizar a minúsculas al
  anotar y al filtrar en `diario-de-envios.ts` (cubre las entradas ya guardadas).
- **Prueba:** anotar un cobro con la sesión «cajera», cerrar, entrar como «Cajera»: `cobrosSinResolver`
  y `cobrosPendientesDe` de la sesión lo devuelven y la venta lo consulta. Otra persona no lo ve.

## H2. Media. Una petición de la sesión anterior puede repetirse con la sesión de la persona nueva

- **Dónde:** `bibliotecas/nucleo/sesion/sesion.interceptor.ts:107-111` repite la petición cuando
  `renovar` responde `renovada`, y `sesion.servicio.ts:455-456` responde `renovada` siempre que el token
  usado ya no sea el vigente, sin mirar si hubo un cierre (`epoca`) entre el envío y la respuesta.
  Cerrar la sesión no cancela las peticiones en vuelo.
- **Escenario:** con la red lenta o el equipo recién reanudado, una escritura sale, la persona cierra la
  sesión y otra entra; si después llega el 401 de la petición anterior, se reenvía con las credenciales
  de la nueva y el documento quedaría a su nombre. La ventana es estrecha, pero el código lo permite.
- **Contra:** SPEC-CORE-001 / DEC-088 a: el cierre explícito descarta lo capturado.
- **Corrección mínima:** el interceptor toma la generación de la sesión (la `epoca`, que cambia al cerrar
  o revocar y no al reautenticar) antes de enviar; si cambió al recibir el 401, devuelve el error sin
  renovar ni repetir.
- **Prueba:** POST pendiente, `cerrar()`, `iniciar()` de otra persona, responder 401 al primero: no sale
  un segundo POST. Control: con solo renovación o reautenticación de la misma persona, sí se repite.

## H3. Media. Cerrar la sesión descarta sin preguntar un movimiento, un saldo a favor o una factura global sin confirmar

- **Dónde:** el cierre solo pregunta por lo registrado en `CapturaServicio`
  (`sesion.servicio.ts`, `solicitarCierre`; se llega también desde
  `aplicacion/src/app/bloqueo/pantalla-bloqueo.html:42`). No se registran
  `inventarios/movimiento-formulario.ts:118` y `:153`, `ventas/saldo-favor-dialogo.ts:128` ni
  `fiscal/factura-global.ts:208` y `:224`. La guardia del panel de movimiento no interviene en el cierre
  de sesión, y estos tres envíos no tienen diario: la clave vive solo en memoria.
- **Escenario:** un movimiento manual queda sin respuesta, la sesión vence o la pantalla se bloquea y se
  elige cerrar sesión (relevo de turno). Se cierra de inmediato, sin aviso ni confirmación; quien entra
  no sabe que pudo aplicarse y, al capturarlo de nuevo, sale con otra clave y puede quedar dos veces.
  Recargar la pestaña tampoco pregunta. En saldo a favor y factura global se pierde igualmente el envío
  congelado.
- **Contra:** SPEC-CORE-001 / DEC-088 a (confirmación cuando hay captura); SPEC-CORE-002 (misma clave
  hasta tener respuesta). Distinto de K2 y T3, que tratan el cierre del panel o diálogo.
- **Corrección mínima:** en los tres, `capturaDeLaSesion(() => enviando o por confirmar, () => envio.descartar())`
  (`inventarios/captura-sesion.ts:21`), que además cubre la recarga.
- **Prueba:** por cada uno, con el envío pendiente y luego sin respuesta: `solicitarCierre()` deja
  `cierrePendiente` en verdadero; al confirmar, no queda envío que repetir. Sin envío, cierra directo.

## Reparto

Todo es de pantallas. H1 y H2 tocan `bibliotecas/nucleo` (una sola reserva, complejos: dinero y
seguridad). H3 son tres archivos de pantalla y sus pruebas.

## Límites

No se revisaron una por una las demás pantallas con `IntentoLogico` ni el corte y arqueo ante cierre de
sesión. No se verificó nada ejecutando.
