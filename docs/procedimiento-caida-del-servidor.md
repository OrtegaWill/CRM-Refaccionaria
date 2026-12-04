# Procedimiento ante la caída del servidor de la sucursal

**BORRADOR por aprobar por el dueño del negocio. No está vigente.** Cubre el punto 9.3 de la lista de liberación; falta aprobarlo, entregarlo y explicarlo al personal. Lo marcado **[P-n]** es una decisión pendiente (ver al final).

## Qué se puede y qué no

- **Sin internet**, pero con la red local y el servidor encendidos, se sigue trabajando en el sistema. Esto no es una caída. (Falta probarlo en el sitio: punto 5.8.)
- **Sin servidor** no se puede vender, cobrar, consultar precios ni existencias: las PCs no guardan datos del negocio (ADR-012). El modo emergencia (DEC-093) **no existe todavía**.
- La captura posterior **no admite fecha ni hora anteriores en la venta**: queda con la fecha, el turno, el folio y los precios del momento en que se captura. No hay modo de captura de contingencia ni un campo en la venta para el folio de la nota manual.

## 1. Al detectar la falla

1. Anote la hora y la última operación confirmada (folio) de cada caja.
2. Si una pantalla de cobro quedó con «No se recibió respuesta», **no cobre de nuevo en el sistema ni borre los datos del navegador**. Anótelo: se resuelve al volver (paso 4.2).
3. Revise energía, red local y que el equipo servidor esté encendido. Reinícielo si corresponde.
4. Avise al responsable **[P-1]**. Si no vuelve en **[P-2]** minutos, se pasa a venta manual.

## 2. Venta manual (solo si el dueño la aprueba, [P-3])

Use notas en papel numeradas de forma consecutiva. En cada una anote:

- número de nota, fecha, hora, quién vendió y quién cobró;
- cliente (si no es público en general);
- código de cada producto, cantidad, precio cobrado y de dónde salió ese precio **[P-4]**;
- descuento y quién lo autorizó **[P-5]**;
- total, forma de pago, cambio y referencia de la terminal bancaria;
- si pide factura **[P-9]**.

Anote aparte las entradas y salidas de efectivo, y la mercancía recibida o movida. No invente precios, existencias ni compatibilidades: si no se pueden confirmar, aplica **[P-4]**. Crédito, devoluciones, cancelaciones y abonos: **[P-6]**.

## 3. Recuperar el servidor

- Si el equipo vuelve a arrancar y el sistema no: revise MySQL, el registro del servicio y el certificado (`refaccionarias-platform/instalador/LEEME.md`, «Recuperación»).
- Si el equipo se perdió: restaure en otro equipo con el último respaldo y la **clave de recuperación**, con el paquete de la misma versión o posterior (mismo documento, «Restaurar en un equipo nuevo»). Los respaldos de Windows y Linux no son intercambiables.
- El respaldo es diario: **se puede perder hasta un día de operación** (DEC-121). La meta de recuperación de 4 horas con equipo de reemplazo es provisional **[P-7]**.

## 4. Al volver el sistema

1. Compruebe que se puede entrar y ver el último folio. Si hubo restauración, compare con los comprobantes impresos: todo lo posterior al respaldo falta y hay que identificarlo **[P-8]**. Revise saldos y folios antes de vender.
2. En la PC donde quedó un cobro sin respuesta, siga el aviso en pantalla (**Reintentar** repite el mismo envío sin duplicarlo). Compruebe en **Ventas → Documentos** antes de capturar su nota.
3. Revise **Caja → Mi turno**. Si no hay turno abierto, ábralo. Qué hacer con un turno de un día anterior y en qué turno se captura lo manual: **[P-10]**.
4. Capture las notas en orden, en **Venta**. Antes de cobrar, compare el total con la nota: el sistema calcula con los precios vigentes. Un precio distinto requiere el ajuste «Descuento o precio» con su permiso o autorización; si no se permite, no lo fuerce **[P-11]**.
5. Anote en la nota el folio del sistema y fírmela. Como la venta no tiene campo para el número de nota, el cruce se lleva en papel.
6. Compras recibidas: regístrelas en **Compras → Compras**; ahí sí hay «Documento del proveedor» y «Fecha del documento» (opcional).
7. Movimientos de efectivo: **Caja → Mi turno → Registrar movimiento**; ese formulario tiene «Observaciones» para anotar la fecha real. El efectivo de las ventas ya entra al capturarlas: no lo registre dos veces.
8. Si el sistema rechaza una captura por falta de existencia, no haga ajustes para forzarla: repórtelo **[P-12]**.
9. Al terminar, haga arqueo o corte y concilie notas, folios, efectivo y vales de la terminal. Conserve las notas **[P-13]**.

## 5. Prevención

- El indicador de respaldo no debe estar en rojo («Sin respaldo», fallido o con más de 26 horas).
- Respaldo en otra unidad o equipo, clave de recuperación guardada fuera del servidor y restauración probada (puntos 5.2 y 5.3).
- Respaldo de energía del servidor y de la red (punto 5.9).

## Preguntas para el dueño

| N.º | Decisión pendiente |
|---|---|
| P-1 | ¿Quién es el responsable y su suplente? ¿A quién se llama para soporte? |
| P-2 | ¿Cuántos minutos se espera antes de vender a mano? |
| P-3 | ¿Se autoriza la venta manual, o se detiene la venta? |
| P-4 | ¿De dónde se toman los precios sin sistema (lista impresa, cada cuánto se renueva)? ¿Qué se hace si no hay precio o no se puede confirmar existencia o compatibilidad? |
| P-5 | ¿Se permiten descuentos en venta manual? ¿Quién autoriza? |
| P-6 | ¿Se permiten crédito, abonos, devoluciones o cancelaciones sin sistema? ¿Con qué límite? |
| P-7 | ¿Se aceptan la pérdida máxima de un día y las 4 horas de recuperación? ¿Habrá equipo de reemplazo? |
| P-8 | Tras restaurar, ¿quién reconstruye lo perdido y a partir de qué documentos? |
| P-9 | ¿Qué se le dice al cliente que pide factura? (La facturación está apagada; confirmar el trato fiscal con el contador.) |
| P-10 | ¿En qué turno y por qué cajero se captura lo manual? ¿Cómo se explica una diferencia de caja? |
| P-11 | Si el precio cambió entre la venta manual y la captura, ¿cuál se respeta y quién autoriza? |
| P-12 | ¿Quién resuelve una captura rechazada (existencia, crédito)? |
| P-13 | ¿Plazo para terminar la captura y tiempo de conservación de las notas? ¿Qué formato de nota se usa? |

Aprobado por: ______________________ Fecha: ______________
