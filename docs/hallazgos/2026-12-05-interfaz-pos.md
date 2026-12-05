# Auditoría por lectura: interfaz de mostrador, caja, abonos y devoluciones (2026-12-05)

Sobre `main`, sin compilar ni ejecutar. Contra `refaccionarias-platform/docs/04-architecture/diseno-interfaz.md` §1, §4, §5 y §9.
Rutas desde `refaccionarias-platform/src/frontend/aplicacion/src/app/`. No repite lo ya anotado en `docs/hallazgos/`.
No es exhaustiva.

## U1. Alta. «Cerrar turno» se dispara con Enter desde cualquier campo, y lo no capturado se declara como cero
- **Dónde:** `ventas/turno-dialogos.ts:619` (`submit` llama a `cerrar`), `654-663` (el único botón de envío es «Cerrar turno») y `711` en adelante (sin confirmación); `ventas/declaracion.ts:75-85` (un campo vacío se envía como `0`).
- **Regla:** §5 «Confirmación: diálogo solo para lo irreversible … cerrar turno».
- **Escenario:** el cajero escribe el efectivo contado y pulsa Enter para pasar a la siguiente forma de pago. El envío implícito cierra el turno con las demás formas en cero. Si el resultado cae en tolerancia o la persona tiene el permiso de diferencia, el turno queda cerrado. Si no, ya quedó una declaración con diferencia y, por SPEC-POS-001 (DEC-157), otra distinta exige autorización aunque cuadre.
- **Corrección mínima:** en los campos de la declaración, motivo y observaciones, Enter hace `preventDefault()` y pasa al campo siguiente; solo envía el botón. Si queda alguna forma vacía, `confirmar(...)` nombrándola antes de enviar.
- **Prueba:** escribir solo el primer importe y despachar `keydown` Enter: `defaultPrevented` es verdadero y no sale `POST /pos/turnos/{id}/corte` (jsdom no envía solo). Pulsar «Cerrar turno» con una forma vacía: aparece la confirmación y no hay petición hasta aceptarla.

## U2. Media. El cambio a entregar no se anuncia al registrar el cobro
- **Dónde:** `ventas/cobro-dialogo.ts:69-85`: el aviso «Cobro registrado» (`70-79`) trae folio y saldo; el cambio está fuera, en un `dl` sin región viva (`80-84`). El foco va a «Nueva venta» (`324-329`), que no lo describe. Mientras se captura, «Falta» y «Cambio» (`157-167`) tampoco están en una región viva.
- **Regla:** §9, avisos de estado en una región `aria-live="polite"`.
- **Escenario:** con lector de pantalla, «F9, Enter» registra el cobro y deja el foco en «Nueva venta». El importe del cambio no se oye; el siguiente Enter cierra el diálogo.
- **Corrección mínima:** una región `aria-live="polite"` presente desde que se abre el diálogo, que reciba «Cobro registrado, folio X. Cambio $Y»; y `aria-describedby` del botón «Nueva venta» hacia el cambio.
- **Prueba:** cobrar con efectivo de más: la región existe antes del envío (mismo nodo) y después contiene el importe del cambio; el botón enfocado lo referencia.

## U3. Media. El total de la venta y el importe a devolver cambian sin anunciarse
- **Dónde:** `ventas/venta-mostrador.ts:442-455`: solo «Calculando…» tiene `role="status"`, y el bloque se sustituye por los totales, sin región viva. `ventas/devolucion-panel.ts:285-295`: igual con «Se devuelve» (`data-importe-devolucion`).
- **Regla:** §9, avisos de estado en una región `aria-live="polite"`.
- **Escenario:** se escanea un producto o se cambia una cantidad a devolver; el servidor recalcula y el lector de pantalla oye como mucho «Calculando…», nunca el importe resultante.
- **Corrección mínima:** en cada pantalla, una región `aria-live="polite"` fija (fuera de los `@if`) con una sola frase: «Total $X» o «Se devuelve $X», vacía mientras se calcula.
- **Prueba:** antes de calcular la región ya está en el DOM; tras la respuesta, ese mismo nodo contiene el importe; tras un segundo cálculo cambia su texto.

## U4. Media. «Devolver» de un anticipo queda deshabilitado sin decir que falta la referencia
- **Dónde:** `ventas/anticipo-detalle.ts:221-229` (campo de referencia sin `[error]` ni marca de obligatorio), `382-396` (`faltanReferencias` apaga `puedeDevolver`) y `250-257` (botón sin motivo asociado).
- **Regla:** §4 «Campo»: el error va debajo y dice cómo corregirlo. En devoluciones sí se dice: «Escribe la referencia del reembolso.» (`ventas/devolucion-panel.ts`, en `devolver`).
- **Escenario:** reembolso con una forma que pide referencia; con importe y motivo ya puestos, «Devolver» sigue apagado y nada indica por qué.
- **Corrección mínima:** `[error]="'Escribe la referencia del reembolso.'"` en el campo vacío cuando ya hay importe y motivo; o un texto junto al botón, enlazado con `aria-describedby` (como `motivo-en-espera` en `venta-mostrador.ts`).
- **Prueba:** plan con referencia obligatoria, importe y motivo, referencia vacía: botón deshabilitado y texto visible con la causa; al escribirla, desaparece y el botón se habilita.

## U5. Baja. «Quitar» una línea del ticket no pide confirmación ni se puede deshacer
- **Dónde:** `ventas/venta-mostrador.ts:422-434` y `1010-1013`; `ventas/carrito.ts:136-145`.
- **Regla:** §5 «lo reversible se deshace desde el aviso».
- **Escenario:** un clic (o Enter con el foco en «Quitar») borra la línea con su cantidad y su descuento o precio capturado. No hay aviso ni «Deshacer»; hay que volver a buscarla y ajustarla.
- **Corrección mínima:** notificación «Se quitó <producto>» con «Deshacer», que reponga la línea completa en su posición y recalcule. No agregar un diálogo.
- **Prueba:** línea con descuento: quitar y «Deshacer»; vuelve con el mismo `lineaId`, cantidad, ajuste y posición, y sale un cálculo nuevo.

## Revisado sin defecto demostrado
- Estados solo por color: las insignias, los avisos y las lecturas del escáner revisados llevan texto.
- Cancelar venta tiene diálogo de confirmación; «Cobrar» apagado en mostrador tiene, en los casos revisados, un aviso o campo que dice la causa.

## Reparto
- U1: `ventas/turno-dialogos.ts`, `ventas/declaracion.ts` (la declaración también la usa el arqueo) y sus pruebas.
- U2: `ventas/cobro-dialogo.ts`. U3 (devolución): `ventas/devolucion-panel.ts`. U4: `ventas/anticipo-detalle.ts`.
- U3 (mostrador) y U5: `ventas/venta-mostrador.ts` y `ventas/carrito.ts`; comprobar antes las reservas en `docs/estado.md`.
