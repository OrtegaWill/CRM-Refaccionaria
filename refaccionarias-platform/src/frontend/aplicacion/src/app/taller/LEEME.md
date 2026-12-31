# Taller (TAL) — pantallas (IT-389, IT-410, IT-534)

Detrás de la bandera `taller` (**encendida** en `entorno.ts` y `entorno.desarrollo.ts` desde IT-1123, DEC-336; `banderas.json` puede apagarla). Contrato: SPEC-TAL-001 §6.1; servidor
(OC-06 a OC-08) ya está en `main`: IT-410 confrontó el contrato supuesto con el real; las pruebas siguen usando peticiones simuladas.

## Rutas (`/taller`, `SeccionConSubsecciones`)

| Ruta            | Pantalla                                                                                                              | Permiso                                                          |
| --------------- | --------------------------------------------------------------------------------------------------------------------- | ---------------------------------------------------------------- |
| `ordenes`       | `Ordenes`: lista con búsqueda `q`                                                                                     | `tal.orden.consultar` (y «Recibir unidad» con `tal.orden.abrir`) |
| `ordenes/:id`   | `OrdenFicha`: encabezado con `acciones`, pestañas (Recepción, Diagnóstico, Presupuesto y Bitácora; Trabajo y Entrega) | `tal.orden.consultar`                                            |
| `recepcion`     | `Recepcion`: asistente de ocho pasos                                                                                  | `tal.orden.abrir`                                                |
| `surtido`       | `Surtido`: pendientes, entrega y devolución (IT-552)                                                                  | `tal.refaccion.entregar`                                         |
| `configuracion` | `Configuracion`: listas de verificación y campos obligatorios                                                         | `tal.asignacion.administrar`                                     |

Con la bandera apagada: sin menú, `/taller/...` sigue pendiente (`rutaPendienteDeTaller`) y no sale ninguna petición a `/tal`.

## Contratos

- Usa: `TallerServicio` (`@nucleo/taller`), `ArchivosServicio` (`/core/archivos`, entidades `tal_orden_ingreso` y `tal_orden_firma_ingreso`), `TercerosServicio` (clientes y unidades), `TerceroFormulario` y `UnidadFormulario` (alta sin salir).
- Contrato confirmado contra el servidor real (IT-410): lista paginada con `puntos` (traen también los inactivos: `activo`), campos siempre los seis, respuestas `si`/`no` y `bien`/`regular`/`mal`, `acciones` de T1 `editarRecepcion`, `aceptar`, `asignar`.

## Trampas

- Borrador en el servidor (no en el equipo): al cambiar de paso y cada 20 s con cambios; abrir lo descarta. Nada del negocio en caches ni almacenamiento del navegador (lo vigila `banderas.prueba.mjs`).
- «Abrir» usa `IntentoLogico`: el mismo cuerpo repite la `Idempotency-Key`; confirmar orden abierta o agregar la nota cambia el cuerpo y por eso la clave. 409 `tal.orden.ya_abierta` = éxito.
- El folio solo se ve después del paso 6. Las fotografías y la firma se suben después de abrir (CORE exige que la orden exista).
- Fotografía: se reduce a 1600 px, se recodifica a JPEG y se quitan los segmentos APP1/APP13 (`imagen.ts`).
- Firma con el dedo: solo con puntero; la vía por teclado es el archivo de la hoja firmada o el motivo.
- Comprobante en pantalla con la marca «DOCUMENTO DE PRUEBA» (D-T5); sin textos legales (N4).
- La lista vigente la decide el servidor (la propia del tipo o la general, activas y de ingreso); la pantalla usa la misma regla y solo los puntos activos (`recepcion-datos.ts`). Sin puntos activos no hay paso ni `listaId`.
- `fechaPrometida` viaja como instante ISO (mediodía local del día escrito); el servidor no acepta «AAAA-MM-DD» suelto.
- Título del borrador: 200 caracteres como máximo.
- Aviso «Falta configurar para operar el taller» (IT-1361, `falta-configurar-taller.ts`): en el tablero, con `tal.orden.consultar_todas` y `core.parametro.editar`, avisa si falta `tal.presupuesto_vigencia_dias` o `tal.concepto_mano_obra_libre` (`valorEfectivo === ''`) y enlaza a Administración > Parámetros. Se revisa con cada lectura del tablero; sin el permiso de parámetros no se pregunta y si la lectura falla no se avisa. No bloquea: el 422 del servidor sigue mandando.

## Diagnóstico, presupuesto y autorización (IT-534, OC-23; SPEC-TAL-002)

- Sin rutas nuevas: son pestañas de la ficha. Diagnóstico: `tal.diagnostico.registrar`. Presupuesto: aparece con `tal.importe.consultar`; escribir pide `tal.presupuesto.elaborar` y autorizar `tal.presupuesto.registrar_autorizacion`.
- El cliente de la API está aquí (`presupuesto.servicio.ts`, `presupuesto.tipos.ts`), no en `nucleo/taller`.
- La pantalla no suma ni calcula importes: totales de VEN y `…/versiones/{n}/calcular` para lo elegido.
- Toda escritura usa `EnvioDeOrden`: sin respuesta se congela y se repite igual. Las pestañas visitadas no se desmontan para no perderlo; la ruta confirma antes de salir.
- En teléfono, presupuesto y autorización son de lectura (`.solo-escritorio`); diagnóstico funciona completo.
- Trampas: `PUT` de línea reemplaza la línea entera (se reenvían almacén y técnico). Al editar, el descuento a mano se precarga de `descuentoManual` (IT-540), no del descuento aplicado, que puede ser otro mayor.
- Búsqueda por vehículo (IT-1120, `busqueda-por-vehiculo.ts`): «Buscar por vehículo» en refacciones, con `obtenerVehiculoDeUnidad` y `partesDeConfiguracion` de AUT; solo existe con bandera `aut`, módulo `aut` en la PC, `cat.producto.consultar` y `ter.unidad.administrar`, y vehículo en la unidad (404 = sin opción). La compatibilidad por línea (`aplica`/`verificar`/`sin_aplicacion`) se muestra como texto y no impide nada.
- Técnico y almacén por línea (IT-1121, `linea-formulario.ts`): «Técnico» con `tal.asignacion.administrar` (`GET /tal/tecnicos?activo=true`; el Asesor no lo ve, Q-1121-a) y «Almacén» con `inv.existencia.consultar` y módulo `inv`, solo en refacciones con existencias (por vehículo se pregunta a CAT). Sin elegir, el almacén lo pone el servidor; sin selector se reenvía lo que la línea tenía.

## Surtido, devolución, refacciones y cancelar (IT-552, OC-24; SPEC-TAL-003 y 004)

- `surtido` (almacén, sin importes, se relee cada 30 s), pestaña «Trabajo» de la ficha (`refacciones.ts`: solicitar, completar reservas, ajustar, sustituir, devolver) y «Cancelar la orden»/«Clasificar consumo» desde `acciones` (`cancelacion.ts`).
- Cliente de la API en `surtido.servicio.ts`. `entregaId`, `devolucionId` y `sustitucionId` salen de `IdDeCaptura`: la misma captura los repite (428 `inv.negativo.autorizar` y reintentos).
- Las líneas salen de `GET /tal/ordenes/{id}/lineas` (IT-557, `tal.orden.consultar`, sin importes); `refacciones-lectura.ts` deja solo las refacciones que no están propuestas ni rechazadas.
- Pendiente: cancelar en teléfono (es de lectura).

## Sin conexión con el servidor (IT-566; SPEC-TAL-003 §11, FR-TAL-048)

`sin-conexion.ts`, para toda pantalla que escriba (incluidas OC-25 y entrega):

- En la pantalla de la ruta, una sola vez: `<app-taller-sin-conexion />`. Los componentes hijos no lo repiten.
- Botón que escribe: `[disabled]="envio.bloqueado()"` (con `EnvioDeOrden`, que además no envía ni repite sin servidor) o
  `sinServidor()` si la escritura no pasa por él, con la misma guarda en el método. Cerrar y cancelar usan `ocupado()`.
- Solo cuenta `sin-servidor`; «sin internet» no bloquea. Nada se borra ni se guarda en el equipo; un envío congelado
  conserva cuerpo y clave. Fotografías: quedan «Pendiente de subir» y se suben con su misma clave al volver.

## Control de calidad (IT-568 A; SPEC-TAL-004 §6.1 punto 4)

- Sin ruta nueva: `calidad.ts` se abre en la ficha con la acción `registrarCalidad` (también en 390 px: botón `.tambien-telefono`). Cliente en `calidad.servicio.ts`.
- Lee `calidad`, `listas-verificacion`, `asignaciones` (técnicos del retrabajo) y `lineas`; con `tal.asignacion.administrar`, además `tecnicos` y `actividades` para avisar a quien trabajó en la orden. Quien decide es el 422 `BR-TAL-018`.
- `controlId` sale de `IdDeCaptura` (misma captura, mismo id); `actividadId` se genera al agregar el renglón. 409 relee y no reenvía.
- Pendiente (IT-568 C): nuevo cierre y cobro complementario en la pestaña «Entrega».
- Alta de técnico (IT-567): los usuarios salen de `GET /tal/tecnicos/usuarios-asignables` (no de `/core/usuarios`, que pide permisos de CORE); se leen todas las páginas.

## Cierre técnico (IT-568 B; SPEC-TAL-004 §6.1 puntos 5 y 6)

- `cierre.ts` en la pestaña «Entrega» (la acción `cerrar` lleva ahí); cliente en `cierre.servicio.ts`: `GET condiciones-cierre`, `POST cerrar`; nombres de `lineas` y `actividades`.
- La pantalla no calcula importes. Con lo no cobrado no hay vista previa: el total nuevo llega en el 422 `ven.calculo.desactualizado` (`calculo` nulo con permiso de importes = sin cobro) y se confirma otra vez.
- Sin `tal.importe.consultar` no se conoce el `totalEsperado`: solo se cierra sin cobro (falta contrato).
- `cierreId` sale de `IdDeCaptura`; sin respuesta se repite igual. En teléfono, solo lectura.

## Nuevo cierre y cobro complementario (IT-568 C; DEC-266)

- `complementario.ts` en «Entrega» (acción `cobroComplementario`): `GET condiciones-cierre` y `lineas`, `POST cobro-complementario`. Máximo por línea: `min(noCobrada, consumida)`.
- Sin vista previa del total: «Calcular total» envía `totalEsperado` 0 y el 422 `ven.calculo.desactualizado` trae `calculo` sin escribir (falta contrato). Sin `tal.importe.consultar` no se cobra. Si no hay importe, 422 `tal.cobro_complementario.sin_importe` (IT-572) antes de autorizar: no se ofrece cobrar.
- «Volver a cerrar» (reutiliza `cierre.ts`) solo tras `tal.cobro_complementario.principal_cancelado`. IT-569 debe poner `volviendoACerrar` ante `…documento_cancelado` de la entrega.

## Crédito y entrega (IT-569 B; SPEC-TAL-004 §6.1 puntos 7, 8 y 10; contrato de IT-553)

- `entrega.ts` en «Entrega» (estados `listaEntrega` y `entregada`; acciones `pasarACredito` y `entregar`, también en 390 px). Cliente en `entrega.servicio.ts`: `GET …/entrega`, `POST …/pasar-a-credito`, `POST …/entregar`. Firma o documento: `/core/archivos`, entidad `tal_orden_firma_entrega`.
- Estado del pago e importes, solo del servidor. `documentoCancelado` (en la lectura o en el 422) pone `volviendoACerrar` y ofrece «Volver a cerrar» (`tal.orden.cerrar`, solo PC); `CierreDeLaOrden.reabrir()` quita el resultado anterior.
- Sin `tal.garantia.registrar` se envían las garantías propuestas. `entregaId` sale de `IdDeCaptura`; el 428 lo reenvía el interceptor o se repite la misma captura.

## Entrega guardada y fotografías (IT-574; contrato de IT-573)

- `GET …/entrega` trae `entrega` (nulo sin entregar): quién entregó y recibió, fecha, lectura, condición, saldo (`tal.importe.consultar`), firma (`aceptacionArchivoId`, solo `tal.orden.consultar_todas`) o motivo, y garantías. Con ella no se ofrece entregar. Se relee tras entregar y tras el 409 `tal.entrega.ya_registrada`.
- Fotografías: entidad `tal_orden_entrega`, opcionales, antes de entregar (`fotos.ts`); después solo se ven (`app-archivos-de-entidad`). Lo que quedó sin subir al entregar sigue con reintento (`soloPendientes`) y la ficha pregunta al salir.
- El comprobante enseña el `mensaje` del servidor en un rechazo (el cuerpo llega como `Blob`).

## Garantías y comprobante (IT-569 C; SPEC-TAL-004 §6.1 puntos 8 y 10; contrato de IT-554)

- `garantias-activas.ts`: en la recepción (paso 1, al elegir unidad) y arriba en la ficha. `GET /tal/garantias?unidadId=&activas=true` pide `tal.orden.consultar_todas` (§5.1 dice `consultar`; manda el servidor): sin él no se pide. Ordena por la fecha que vence antes; las de solo uso, al final.
- «Descargar comprobante de entrega» en «Entrega» con la unidad entregada: `GET …/entrega/pdf`. Cliente en `garantias.servicio.ts`.

## Tablero y expediente (IT-576, OC-27; SPEC-TAL-001 §6.1 puntos 4 y 8; contrato de IT-575)

- Rutas `tablero` (primera subsección) y `unidades/:id`, ambas con `tal.orden.consultar_todas`. Cliente en `tablero.servicio.ts`: `GET /tal/tablero`, `GET /tal/unidades/{id}/expediente?pagina&tamano=20`.
- Tablero: orden de columnas y tarjetas del servidor; relee cada 30 s y al volver a verse, nunca oculto ni con una lectura en vuelo. Bajo 1024 px, una columna con selector (`tablero.css`).
- Las opciones de técnico y bahía salen de las tarjetas vistas: `GET /tecnicos` y `/bahias` piden `tal.asignacion.administrar`.
- `expediente-contenido.ts` se usa en su ruta, y en la recepción dentro del asistente y sin enlaces (no se pierde lo capturado). La ficha enlaza a él y explica el 404 de una orden de otra sucursal.
- `totalAutorizado` solo con `tal.importe.consultar`.

## Terminar el trabajo (IT-601; SPEC-TAL-003 §6.1 punto 8, transición 12)

- Botón «Terminar el trabajo» en las acciones de la ficha: `POST /tal/ordenes/{id}/terminar-trabajo` `{ version }` (`ActividadesServicio.terminarTrabajo`), lógica en `terminar-trabajo.ts` con `IntentoLogico` (sin red se repite la misma clave).
- Sale solo si el servidor lo manda en `acciones` (IT-604: responsable o jefe). Sin respaldo por estado (IT-605).
- Sin diálogo (no es irreversible: calidad «No pasa» regresa la orden). El 422 `tal.orden.trabajo_incompleto` enseña cada condición de `detalle`; tras cualquier error se relee la orden. Solo escritorio y tableta, como el resto de la ficha.

## Rutas que no tenían pantalla (IT-602; SPEC-TAL-002 a 004)

- `ejecucion.ts` en «Trabajo» (debajo de refacciones): líneas de mano de obra y actividades con sus tramos (`GET …/lineas`, `GET …/actividades`). «Cancelar línea» (`POST …/lineas/{id}/cancelar` `{ motivo, version }`, mano de obra autorizada con `cancelarLinea` en `acciones`), «Cancelar actividad» (`POST …/actividades/{id}/cancelar` `{ motivo }`, actividad abierta con `registrarActividad` en `acciones`) y «Corregir tramo» (`POST …/tramos/{id}/corregir` `{ inicio, fin, motivo, version }`, la versión es **del tramo**, `tal.asignacion.administrar`). El 422 `tal.actividad.tramo_traslapado` va en el campo de inicio.
- `reingreso.ts`: la acción `reingresar` de la ficha (ya no deshabilitada). Refacciones con consumo; parte de la entrega como la devolución. `reingresoId` de `IdDeCaptura`; el tope lo decide el servidor (422 `tal.reingreso.sin_devolucion` con `maximo`, texto de `MENSAJES_SURTIDO`); 409 `tal.entrega_refaccion.ya_registrada` = ya entró.
- `recomendaciones-anteriores.ts` arriba en la ficha: recomendaciones del expediente que vienen de **otra** orden de la unidad; «Atender en esta orden» (`POST /tal/hallazgos/{id}/atender` `{ ordenId }`) con confirmación. Pide `consultar_todas` (expediente) y `presupuesto.elaborar`; no en órdenes entregadas o canceladas.
- Las tres escriben con `EscrituraConIntento` (`escritura-intento.ts`): `IntentoLogico` por cuerpo; sin respuesta (`sin-red`/`servidor`) se congela, no sale otro envío y solo se repite igual con la misma clave. La ficha pregunta al salir con uno por confirmar.
- Las acciones por línea (`solicitarSurtido`, `completarReservas`, `entregarRefaccion`, `devolverRefaccion`, `ajustarRequerido`, `sustituir`, `cancelarLinea`, `registrarActividad`) no llevan botón en el encabezado (IT-605). Un código nuevo sin pantalla sí sale deshabilitado.
