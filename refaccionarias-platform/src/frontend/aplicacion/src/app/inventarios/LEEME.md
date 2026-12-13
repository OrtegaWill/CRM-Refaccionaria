# Pantallas de inventarios (`app/inventarios`)

Contratos: SPEC-INV-001 y SPEC-INV-002 (precisiones DEC-129). Servicio, tipos y mensajes en `bibliotecas/nucleo/inventarios`.

## Rutas y permisos

En `rutas.ts` y `permisos.ts`: existencias y kardex, valuación, reservas, negativos, resurtido, sin movimiento, almacenes, existencia inicial (`apertura`: `inv.movimiento.registrar` y `cat.costo.consultar`), conteos, ajustes y traspasos, y verificación de saldos (`verificacion`: consulta con `inv.existencia.consultar`; verificar y recalcular con `inv.saldo.recalcular`).

## Contratos que usa

- API `/inv` (`InventariosServicio`); CAT para el nombre de un producto (`conceptos.servicio.ts`); motivos de CORE (`motivos.servicio.ts`).
- Verificación de saldos (IT-377, H-40): `GET /inv/verificaciones/ultima`, `POST /inv/verificaciones` (sin cuerpo) y `POST /inv/verificaciones/recalcular` (`lineas`, `motivo`; nunca cantidades).
- Existencia inicial: `GET /inv/aperturas/plantilla` y `POST /inv/aperturas` en multiparte (`archivo`, `almacenId`, `simular`, `huella`). La captura a mano (`captura-apertura.ts`, IT-080) arma el CSV `codigo,cantidad,costo_unitario`; la línea N es la fila N + 1.

## Trampas

- «Hoy» y «no futura»: `hoyEnZona(zona)` (`@nucleo/comun/hoy-en-zona`) con `contextoDeSesion().sucursal.zonaHoraria`, no el reloj del aparato (IT-562, valuación). El kardex aún corta «hasta» con el día del equipo (DEC-218).
- Cantidades y costos: `comun-inv.ts` y `@nucleo/comun/decimal`; la coma no se acepta.
- Lo que mueve inventario sin respuesta se congela (`EnvioCongelado`) y se repite con la misma clave.
- Captura a medias: `captura-sesion.ts`. En la existencia inicial y en el conteo avisa al cerrar sesión, al recargar y al cambiar de pantalla (`canDeactivate` en `rutas.ts`). Al simular, el navegador quita el foco a lo bloqueado: `captura-apertura.ts` lo devuelve.
- `capturaDeLaSesion` registra con `CapturaServicio.registrarDePantalla`: lo que se pierde al salir de la pantalla. `permitirSalida` pregunta solo por eso (`hayEnPantalla`). Lo que sobrevive a la navegación (importación en curso, lo juntado para cotizar) usa `CapturaServicio.registrar`: pregunta al cerrar sesión y recargar, no al cambiar de pantalla (IT-230).
- Orden de bloqueos: es del servidor (ver el LEEME del módulo Inventarios); las pantallas no bloquean nada.
- `lista-inv.ts` (la usan INV, COM, VEN, crédito y AUT): `recargar()` relee la misma página sin quitar filas ni foco (`conservarFilas` de `ui-tabla`) y, si falla, conserva lo mostrado con aviso; se limpia al cambiar filtros o página, con lista vacía y con error de sesión, permiso o inexistente (IT-095).
- Un total que viaja con las filas no se escribe dentro de `consulta`: se usa `ResumenVigente` (`lista-inv-resumen.ts`, IT-162).
- Solicitud de ajuste o traspaso (IT-174, H2; L27): `SolicitudSinRespuesta` (`ajuste-formulario-envio.ts`, para los dos formularios) genera `ajusteId` o `traspasoId`, congela el envío y lo anota en `inv.diario-de-solicitudes` (`diario-de-solicitudes.ts`, solo identificadores). Sin respuesta, y al abrir el panel tras cerrarlo o recargar, consulta `GET /inv/ajustes/{id}` o `/inv/traspasos/{id}`. Un 404 repite o corrige con el mismo identificador y lo guarda en `inv.solicitud-por-reutilizar` (solo identificadores, por persona y tipo): lo reutiliza el panel siguiente, también tras recargar. Se suelta con 201, `inv.*.ya_registrado`, consulta 200 o 422 sobre ese campo. Las listas releen siempre al cerrar el panel.
- `OperacionConDiario.descartar()` con el envío en el aire no basta: la respuesta tardía lo vuelve a dejar «por confirmar»; la clase lo descarta otra vez al llegar.
- Tras un error en una acción de fila (liberar, activar o desactivar) se vuelve a leer la lista: la `version` puede estar vieja.
- Conteo (IT-312): se guarda lo **desmarcado** por id de línea (`desmarcadas`), no lo marcado. Antes de autorizar se lee el conteo completo (todas las páginas, sin `q`, misma `version`); `lineaIds` solo se omite si no hay nada desmarcado. Las lecturas del lector vacían los campos y entran a una cola; la que falla queda a la vista y no deja cerrar.
- «Agregar» con espera de por medio (`agregando`) bloquea otra línea y «Solicitar». En mínimos, el alta no deja escribir ni guardar hasta leer el registro vigente de la pareja.
- Corte del conteo (IT-358, H-46, DEC-226): `movimientosDurante` es de la apertura a la captura de la línea; sin contar o sin corte se muestra «—». Cerrar puede responder 422 `inv.conteo.recaptura_requerida` con `lineas`: se listan y se recapturan escribiendo el total (una lectura suelta sumaría sobre lo anterior).
- Verificación (IT-377): el diálogo de recálculo usa `operacionEnDialogo` y `releer`. Desde IT-379, `operacionEnDialogo` se exporta también en `@ui` y `soltada()` queda en falso tras `cerrarTodo`; la pantalla además comprueba la sesión antes de avisar (`avisarTarde`).

## Red entre sucursales (IT-462, SPEC-INV-003 §5.1, US-INV-020)

- Rutas `solicitudes-red` (`solicitud-red.ts`) y `traspasos-red` (`traspaso-red.ts`), con los permisos de traspaso (`inv.traspaso.solicitar|autorizar|recibir` para ver; crear y cancelar piden `solicitar`, rechazar y autorizar piden `autorizar`, enviar pide `solicitar`). No hay bandera propia: cuelgan de la de `inv`.
- Contratos: `/inv/solicitudes-red*` (IT-455), `/inv/traspasos` con `sucursalDestinoId` o `solicitudId` (IT-456) y `GET /inv/sucursales-red` (`[{ id, nombre }]`, **pendiente de IT-463**: hasta que exista el servidor, el selector de sucursal muestra el error de red). Tipos y llamadas en `bibliotecas/nucleo/inventarios`.
- `solicitud-red-sucursales.ts`: `SucursalesDeRed` (lee una vez) y `app-selector-sucursal-red` (vacío «No hay otras sucursales»). Solo id y nombre; nunca costos, precios, datos fiscales ni de contacto.
- Desde una solicitud recibida (`solicitud-red-detalle.ts` → «Crear traspaso») el cuerpo lleva `solicitudId` y **no** `lineas` ni destino. La lista de traspasos no tiene filtro «solo a sucursal»: se muestran todos y los de almacén abren el detalle de siempre.
- Detalle de la solicitud: no hay `GET /solicitudes-red/{id}`; se abre con la fila de la lista. Un 409 `core.version_obsoleta` cierra y la lista se relee.
- Enviar desde el detalle de IT-462 manda lo solicitado completo (sin `lineas`); el envío parcial está en `cierre-red` (IT-465).

## Recepción, cierre y existencia en red (IT-465, SPEC-INV-003 §5.1 y §5.3, AC-INV-12/13/14)

- Rutas `recepcion-red` (`inv.traspaso.recibir`), `cierre-red` (`solicitar` o `autorizar`) y `existencia-red` (`inv.existencia.consultar`; elegir producto pide `cat.producto.consultar`). Sin bandera propia ni cambio de menú: aparecen como subsecciones de `/existencias`.
- **Recibir** (`recepcion-red*.ts`): `GET /inv/traspasos-entrantes` y `/{id}`; `POST /inv/traspasos-entrantes/{id}/recibir` `{ recepcionId, almacenId?, lineas: [{ lineaId, cantidadRecibida, cantidadDanada? }], version }`. Cada cantidad es **de esta entrega**; recibido + dañado no pasa de lo que falta (enviado - recibido - dañado, con `@nucleo/comun/decimal`). `almacenId` solo si el entrante no trae almacén. `recepcionId` es el mismo en los reintentos y cambia tras registrar. Costo de envío solo con `cat.costo.consultar`.
- **Cerrar y enviar parcial** (`cierre-red*.ts`): la lista pide `GET /inv/traspasos?estado=` y filtra en pantalla los que tienen `sucursalDestinoId` (una página puede traer menos filas). Cerrar: `POST /inv/traspasos/{id}/cerrar` `{ motivo?, version }`; la diferencia por línea es enviado - recibido (no negativa); con diferencia el motivo es obligatorio y nace un ajuste `merma` pendiente de autorizar; sin diferencia el motivo no viaja. Cerrar pide `inv.traspaso.autorizar`, enviar parcial (`{ lineas: [{ lineaId, cantidad }], version }`, de cero a lo solicitado) pide `inv.traspaso.solicitar`.
- `inv.ajuste.recepcion_posterior_sin_conciliar` (422 al autorizar el ajuste, IT-461) está en `inventarios.mensajes.ts`: la salida es rechazar el ajuste y conciliar.
- **Existencia en red** (`existencia-red.ts`): `GET /inv/existencia-red?conceptoId=` (solo por `conceptoId`; no se usa `q`). `hayExistencia: false` y `disponibleEnRed: false` **no son definitivos** (se dice); la cantidad solo con `inv.existencia.consultar_red_cantidad` **y** si el servidor mandó `disponible`. Siempre se muestra la fecha del dato y su antigüedad.
- Los paneles usan `operacionEnDialogo` y `releer`; los envíos van por `EnvioCongelado` (L27).
- Pendiente: `GET /inv/sucursales-red` (IT-463) alimenta los nombres de sucursal; sin él se muestra el identificador.
