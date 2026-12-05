# IT-267 — revisión acotada (ciclo 1 de 2), 2026-12-04

Commits 7bb3d0a9..39fd7d98 y 6cde54a5..563027eb. Solo lectura: sin compilar, sin probar, sin correr mutaciones.

## Veredicto: FALLA

## Bloqueante

- **B1. La reversa de abono se sondea en la ruta equivocada (C4, R5; mutación «ruta equivocada»).**
  - `credito/reversa-abono.ts:311` envía por `controlador.cobrarDocumento`, y `ventas/cobro.ts:517` anota la entrada como `documento` (documentoId = operacionId), aunque el envío sale a `/pos/reembolsos`.
  - Tras recargar o salir sin respuesta, `ventas/venta-mostrador.ts:991-1004` recupera toda entrada que no sea `abono`, con el `PosServicio` real, que ahora tiene `sondar`.
  - `GET /pos/pagos/{pagoId}` da 404 y `rutaDeCobro('documento')` sondea `/pos/cobros` con la clave de la reversa. La clave vale por usuario y ruta: responde 400, o sea un «no» definitivo y falso; se borra la entrada (y deja de bloquear el corte) aunque la reversa pueda confirmarse después.
  - Reproducir: revertir un abono en efectivo, retener la respuesta de `/pos/reembolsos`, recargar y abrir mostrador.
  - La ruta fija del adaptador (`credito/adaptador-de-pos.ts:16-29`) no cubre este camino, y `reversa-abono.ts:182` ni siquiera la pasa. La entrada debe distinguir la reversa (o no sondearse), con una prueba de recuperación desde mostrador.

## Menores

- SPEC-POS-001 está reservada y no se tocó: «Si se pierde la respuesta de un cobro» (punto 2, «404 si no se registró») no menciona plazo ni sonda y contradice R1.
- La precisión de SPEC-CORE-002 §5.1 (coordinador, DEC-214) no aparece en esta rama.
- Abono y reversa siguen sin sonda en sus pantallas (`credito/abono-formulario.ts:281`, `credito/reversa-abono.ts:182`): ahí un 404 sigue valiendo «no». Declarado en la ficha; necesita reserva.
- Mutación «sondear esperando autorización» (C3) no se corrió aparte; `sonda-de-clave.spec.ts:167` solo la cubre por el mecanismo de envío en el aire.
- La espera agotada fija un 500 y no el 409 del diseño: hallazgo declarado, decide el coordinador.

## Comprobado por lectura

- Reserva: todos los archivos del diff están en la reserva o en la ampliación.
- Hay prueba para las demás mutaciones de la ficha (`sonda-de-clave.spec.ts`, `operacion-con-diario.spec.ts`, `cobro.spec.ts`).
- LEEME de `nucleo/comun` y `ventas` coincide con el código leído.

## No verificado

Pruebas, build, lint, .NET y resultado de las mutaciones (solo el reporte del programador). La revisión de dinero la hace otra sesión.

Limpieza: sin procesos ni contenedores propios.

---

# Ciclo 2 (último), 2026-12-04 23:01 — commits e3453ae2, 0d045567, da5a34cf

Solo lectura; sin correr pruebas.

## Veredicto: NO PASA (escala al coordinador)

- **B1 cerrado (PASA).** La reversa sale por el adaptador sin `ruta` → `rutaDelEnvio: null` (`credito/adaptador-de-pos.ts:26`), la entrada `documento` sin ruta da `rutaDeEntrada` = `null` (`ventas/cobro.ts:594-600`) y se usa `sinRutaCierta` (`cobro.ts:456`): ya no se sondea `/pos/cobros` ni sale un «no» falso.
- **O2 cerrado (PASA).** `aplicarSaldoFavor` usa `HttpClient` sin plazo (`nucleo/ventas/devoluciones.servicio.ts:141`); prueba en `cotizaciones-devoluciones.servicio.spec.ts:215`.
- **SPEC-POS-001 punto 2 y 3 (PASA):** el texto coincide con el código (404 no basta, sonda en la ruta del envío, sin ruta cierta queda «desconocido»).
- **Nuevo bloqueante N1: una entrada sin ruta cierta queda «desconocido» indefinidamente y bloquea el corte.**
  - Su única salida es la clave vencida (`nucleo/comun/sonda-de-clave.ts:135`), pero la edad se mide desde `desde = e.latido` (`ventas/cobro.ts:607`), no desde el envío. El latido se renueva cada 5 s mientras la entrada está apartada (`cobro.ts:366`) y `tomar` lo reinicia al recuperarla (`comun/diario-de-envios.ts:218`). Cada vez que se abre Venta, el reloj de 24 h vuelve a empezar. La purga de 7 días (`diario-de-envios.ts:152`) también se mide por latido.
  - `turno-actual.ts:360-367` bloquea el corte mientras exista cualquier cobro pendiente, y la entrada recuperada no tiene cuerpo para repetirla.
  - Reproducir: revertir un abono en efectivo, perder la respuesta de `/pos/reembolsos`, abrir Venta (404 → desconocido) e intentar el corte: queda bloqueado mientras la caja se use a diario. Lo mismo pasa con las entradas `documento` o «venta sin pagos» anotadas antes de esta corrección.
  - El cobro de otras ventas no se bloquea (la entrada queda apartada).
  - Para cerrarlo hace falta medir la vigencia desde el envío (no desde el latido), anotar la ruta real de la reversa (`reembolso`, O1, archivo fuera de reserva) o definir una salida autorizada. Esto es decisión del coordinador.

Limpieza: sin procesos ni contenedores propios.

---

# Verificación de N1 (Opus), 2026-12-04 23:13 — commits ae07d6d5, 3df8187e (+ ampliación 02821138)

Solo lectura; sin correr pruebas (hora límite).

## Veredicto: PASA (N1 cerrado, por lectura)

- **Sale a las 24 h del envío y nunca antes (PASA).** `anotar` corre justo antes de salir (`ventas/cobro.ts:251`, `comun/operacion-con-diario.ts:198`) y la entrada nueva lleva latido = envío; `renovarLatido` y `tomar` fijan `enviadoEn` una sola vez (`comun/diario-de-envios.ts:222`, `:246`) y reanotar la misma clave lo conserva (`:205-209`). La sonda corta con `ahora - desde >= 24 h` (`comun/sonda-de-clave.ts:135`) y `desde` sale de `enviadoEnDe` (`cobro.ts:610`, `operacion-con-diario.ts:342`).
- **Ningún camino acorta la edad (PASA).** Entradas viejas sin `enviadoEn`: se fija con el latido guardado, que es igual o posterior al envío real, así que solo puede alargarse. Varias pestañas: todas copian el mismo valor ya fijado. Recuperación: `clavesRecuperadas` guarda `desde` ya calculado. Tomar y renovar no lo mueven. La clave en memoria del envío vivo (`cobro.ts:257`) usa la hora de la última repetición, que es posterior (conservador).
- **Sin volver a cobrar con la clave viva (PASA).** El «no» por vencimiento solo llega tras 404 y ≥ 24 h desde que se anotó, antes de salir; una clave nueva reinicia `enviadoEn` porque `anotar` exige la misma clave para conservarlo.
- **Compras e inventarios (PASA).** Sus adaptadores (`compras/operacion.ts:84`, `inventarios/ajuste-formulario-envio.ts:275`) no pasan clave ni latido: sin cambio de comportamiento; `enviadoEn` es opcional en la validación (`diario-de-envios.ts:152`) y la purga de 7 días cuenta desde el envío.
- **Reserva (PASA).** `diario-de-envios.ts` entra por la ampliación (02821138); los demás archivos están en `nucleo/comun/` y `app/ventas/`.
- **Menor:** la ampliación se registró después del commit que tocó el archivo. Cambios de reloj del equipo pueden adelantar la salida (problema anterior, fuera de N1).

## No verificado

Pruebas, lint y mutaciones (solo el reporte del programador: 85 archivos en verde, 2 mutaciones mueren). Lo confirma la CI. Siguen pendientes O1 y los menores del ciclo 2.

Limpieza: sin procesos ni contenedores propios.
