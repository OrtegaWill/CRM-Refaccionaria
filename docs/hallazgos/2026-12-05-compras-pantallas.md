# Auditoría por lectura: pantallas de compras y proveedores (2026-12-05)

Rama `main`, sin compilar ni ejecutar pruebas; nada se reprodujo en ejecución. Contra SPEC-COM-001 y `diseno-interfaz.md`. No repite `2026-12-05-compras.md` ni los hallazgos de teclado. La rama `iter/IT-330-inv-teclado` toca `compra-detalle.ts` y `compra-formulario.ts`: CP-4 va después de ella. Rutas relativas a `refaccionarias-platform/src/frontend/aplicacion/src/app/compras/`.

## CP-1. Alto (inventario, doble envío). Reabrir «Devolver» tras una respuesta perdida permite sacar la mercancía dos veces
- **Dónde:** `devolucion-formulario.ts:201-234` (cada panel crea su operación y su `devolucionId`, y nunca llama a `op.recuperar`); `compra-detalle.ts:898-901` (`alCerrarPanel` solo relee) y `compra-detalle.ts:549-554` (el diario se consulta solo al abrir el detalle).
- **Criterio:** SPEC-COM-001, «Si se pierde la respuesta» 3: nunca una segunda salida; el tope solo la frena si ya no queda qué devolver.
- **Escenario:** recibidas 10. Se devuelven 2 y se pierde la respuesta (la salida sí se hizo). Se cierra el panel con Esc y «Salir y descartar», y sin cerrar el detalle se abre otra vez «Devolver al proveedor». Se capturan 2 y se envía: identificador y clave nuevos, cabe en el tope y salen otras 2. El detalle no muestra aviso del envío pendiente. Lo mismo si el detalle, tras recargar, dejó la devolución como «desconocido»: el panel no lo sabe.
- **Corrección mínima:** en el panel, `await op.recuperar(compra.id)` antes de habilitar el envío (`claseDe` ya bloquea otra devolución «desconocido»), mostrar las recuperadas como en el detalle (incluida la que sí quedó) y no dejar enviar en silencio.
- **Prueba (`correccion-devolucion.spec.ts`):** `POST /com/devoluciones` sin respuesta, destruir el panel y crear otro; con la consulta en error de red no sale un segundo `POST`; con 200 se avisa que ya quedó registrada.

## CP-2. Medio (cantidad mal mostrada). La devolución muestra la recepción sin sus correcciones
- **Dónde:** `compra-detalle.ts:890` pasa `recepcion: r`; la corrección, en `compra-detalle.ts:876`, sí pasa `conCorrecciones(r, this.recepciones())`. Se pinta en `devolucion-formulario.ts:107` y `:122`.
- **Escenario:** recibida 10, corregida a 8. El panel de devolución dice «Recibida 10»; se captura 10 y el servidor lo rechaza.
- **Corrección mínima:** pasar `conCorrecciones(r, this.recepciones())` también a la devolución.
- **Prueba (`compra-detalle.spec.ts`):** con una correctiva de -2 en la lista, el panel de devolución muestra 8.

## CP-3. Bajo. Salir del detalle con Esc, la X o el fondo deja la lista de compras vieja
- **Dónde:** `compras.ts:177` solo recarga si el panel cierra con `true`; esos cierres llaman `intentarCerrar()` sin resultado (`bibliotecas/ui/superposicion/superposicion.servicio.ts:115-123`). Solo el botón «Cerrar» manda `huboCambio` (`compra-detalle.ts:366`).
- **Escenario:** se recibe toda la compra y se pulsa Esc: la lista (incluida «Pendientes de recibir») sigue con el estado y las piezas pendientes anteriores, y se puede creer que no se recibió.
- **Corrección mínima:** recargar siempre al cerrar el detalle, como ya hace `nueva()` (`compras.ts:166-168`).
- **Prueba (`compra-formulario.spec.ts` o spec de la lista):** cerrar el detalle sin resultado vuelve a pedir `GET /com/compras`.

## CP-4. Bajo (pérdida de captura). Escanear sobre una cantidad mal escrita la reemplaza por 1
- **Dónde:** `compra-detalle.ts:662`: `aCantidad(this.recibida()[l.id] ?? '') ?? 0`.
- **Escenario:** en «Recibida ahora» queda `12,` o `1,000`; se escanea ese producto: el campo pasa a `1` sin aviso del error, y «Confirmar recepción» manda 1.
- **Corrección mínima:** si el texto no está vacío y no se entiende, no tocarlo y mostrar `errorDeCantidad` en `errorModo`.
- **Prueba (`compra-detalle.spec.ts`):** escribir `1,000`, leer el código: el campo conserva el texto y aparece el mensaje.

## CP-5. Bajo (pérdida de captura). El panel de producto por proveedor se cierra sin preguntar
- **Dónde:** `productos-proveedor-formulario.ts:112` («Cancelar» usa `ref.cerrar()`) y `:129` en adelante (sin `guardarCierreDelPanel` ni `capturaDeLaSesion`).
- **Escenario:** alta a medio capturar, o envío «No se sabe si se guardó»: un clic en el fondo, Esc o «Cancelar» lo descarta sin pregunta, y con ello el envío congelado y su clave.
- **Corrección mínima:** `guardarCierreDelPanel` y `capturaDeLaSesion` con «hay cambios o envío congelado»; «Cancelar» con `ref.intentarCerrar()`.
- **Prueba (`productos-proveedor.spec.ts`):** con el código escrito, `intentarCerrar()` pide confirmación.

## CP-6. Bajo. Devolución confirmada que no se puede releer: el panel se cierra sin decir nada
- **Dónde:** `devolucion-formulario.ts:318` y `:332`.
- **Escenario:** «Consultar» responde que sí quedó (o 409 `com.devolucion.ya_registrada`) y la segunda lectura falla: el panel desaparece sin aviso ni folio.
- **Corrección mínima:** notificar «La devolución quedó registrada» antes de `ref.cerrar(true)`.
- **Prueba (`correccion-devolucion.spec.ts`):** primera consulta 200, segunda con error: hay notificación.

## Reparto
Un solo programador: CP-1, CP-2 y CP-6 (`devolucion-formulario.ts`, `compra-detalle.ts`); CP-4 en `compra-detalle.ts` tras IT-330; CP-3 y CP-5 son simples. CP-1 es complejo.

## Revisado sin defecto nuevo demostrable
Acciones por permiso (registrar, recibir, devolver, cerrar, cancelar, costos e importes), rutas, sugerencia de compra, selector de proveedor, y doble clic en compra, recepción y corrección.
