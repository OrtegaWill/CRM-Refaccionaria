# Módulo TAL (taller y servicio): base habilitadora

Contrato: SPEC-TAL-001 (modelo común A a F y §6.1 puntos 1 a 3), SPEC-TAL-002 a 004 donde dan permisos, eventos y tablas. IT-388 (OC-06), DEC-182 levantada por DEC-235. OC-07 (IT-398) agrega 18 rutas: órdenes, recepción, listas, campos y borradores. OC-08 (IT-399) agrega 9 rutas: técnicos, bahías y asignaciones (27 en total); OC-09 a OC-12 llegan a 50, OC-14 a 52, OC-15 a 63, OC-16 a 65, OC-17 a 67, IT-557 a 68, OC-18a a 70, OC-18b a 71, OC-19a a 74 y OC-19b a 77 (abajo). IT-567 agrega `GET /tecnicos/usuarios-asignables` (78) y OC-20 (IT-575) el tablero y el expediente (80): `tal.asignacion.administrar`, `{ id, nombre }` de los activos con `tal.actividad.registrar` en la sucursal de la sesión, por `IUsuariosConPermiso` (CORE).

## Qué trae
| Pieza | Dónde |
|---|---|
| Código `tal`; dependencias `ter`, `cat`, `ven`; opcionales `inv`, `aut` (con su «Si falta») | `Taller.Contratos/DeclaracionTaller.cs` |
| 22 permisos de `permisos.md` §3.4 y 28 eventos `tal.*` de `catalogo-api.md` §7, todos declarados aunque los usen T2 a T4 | ídem |
| Máquina de estados: `Orden.CambiarEstado` con la tabla B (21 filas, 24 pares) y `tal.orden.transicion_invalida` (409, con `estado` y `destino` al nivel del error) | `Taller.Dominio/Orden.cs`, `ErroresTaller.cs` |
| `IIntegracionOpcional<T>` (copia propia, T1-1) registrada para `IExistencias` (inv) y `ICompatibilidad` (aut) | `Taller.Aplicacion/IntegracionOpcional.cs`, `Taller.Api/TallerModulo.cs` |
| Privilegios por tabla (`tal_orden_evento` solo L I; `tal_recepcion_borrador` es lo único que se borra) | `Taller.Contratos/TablasDeTaller.cs` |

## Tablas (`database/migrations/tal/0001`)
`tal_orden`, `tal_orden_evento`, `tal_recepcion`, `tal_verificacion_respuesta`, `tal_pertenencia`, `tal_recepcion_borrador`, `tal_cita`, `tal_lista_verificacion`, `tal_lista_verificacion_punto`, `tal_recepcion_campo`. Sin datos sembrados. Lo ajeno (cliente, unidad, archivo, documento, autorización, dispositivo) va como identificador sin llave foránea; `tal_orden.cita_id` tampoco la lleva (evita el ciclo con `tal_cita.orden_id`). Línea, presupuesto, autorización, técnicos, bahías y actividades las crean SPEC-TAL-002 a 004 (`tal_asignacion.actividad_id` lleva su llave desde `tal/0006`, OC-15).

## Fuera de TAL pero parte de esta iteración
- `core/0016`: roles de origen Asesor de servicio, Jefe de taller y Mecánico (patrón de `core/0012`). Sus nombres están en `RolesSemilla` de TAL, TER, CAT, INV, VEN, FIS y CRM. La regla del núcleo sin giro admite esos dos nombres solo en ese guion (`ReglasArquitectura.RolesDeOrigenDelGiro`).
- `syn/0010`: tipo Taller = aut, cat, tal, ter; Almacén y Caja suman `tal`.
- `SeriesDeFolio`: `("tal.orden", 'S')`; se crea sola.

## Orden de bloqueo (modelo común E)
`tal_orden` (raíz, `FOR UPDATE` y `version`), sus líneas por `numero`, CORE (autorización), INV, VEN, folio y al final eventos y bitácora. Un 1205 o 1213 repite la operación completa.

## Trampas
- Un permiso nuevo exige actualizar `Pruebas/Arquitectura/Cuentas/CuentasDeTaller.cs`, y una migración nueva su huella (no se edita una integrada).
- Solo `tal_cita` sigue `NoContrastable` (hasta OC-21); las demás ya se contrastan con el SQL de OC-07.
- `tal_orden_evento.detalle` va sin importes ni datos personales; su `nota` es texto libre.
- La orden de servicio, el consumo de inventario y el documento comercial son tres objetos distintos (CLAUDE.md, regla 10).

## OC-07 (IT-398): rutas (prefijo `/api/v1/tal`)
| Ruta | Permiso |
|---|---|
| `POST /ordenes`; `PUT /ordenes/{id}`; `PUT /ordenes/{id}/recepcion`; `POST /ordenes/{id}/recepcion/aceptacion` | `tal.orden.abrir` (idempotentes) |
| `GET /ordenes`, `/{id}`, `/{id}/bitacora`, `/{id}/recepcion`, `/{id}/recepcion/pdf` | `tal.orden.consultar` |
| `GET/POST/PUT /listas-verificacion`; `GET/PUT /campos-recepcion/{tipoUnidadId}` | leer: consultar; escribir: `tal.asignacion.administrar` |
| `GET/PUT/DELETE /recepciones-borrador` | `tal.orden.abrir`, por usuario |

Archivos: entidades `tal_orden_ingreso` (carga abrir, lectura consultar) y `tal_orden_firma_ingreso` (carga abrir, lectura consultar_todas), ambas con alcance de sucursal. Implementa además `IProcesosAbiertos` e `IImpedimentoSuspension` («Hay N órdenes de servicio abiertas.»).
Usa: ITerceros, IUnidades (lectura de uso), IFolios (`tal.orden`, serie S), IArchivosVinculados, ICompatibilidad opcional, IBitacora, IEventos.

## Trampas de OC-07
- Una orden abierta por unidad: la base va en READ COMMITTED, así que el `FOR UPDATE` previo al folio no ve a la apertura concurrente. Se vuelve a leer **después del folio** (la fila del contador serializa) y, si aparece, se revierte todo.
- Antes de pedir folio se valida todo (el folio es lo último); una falla posterior lo revierte con la transacción.
- La huella (SHA-256 del contenido canónico) se compara al firmar; tras la firma la recepción queda congelada (409 `tal.recepcion.ya_aceptada`).
- Los borradores son lo único que se borra; se purgan los de más de 30 días al guardar (T6, H-15). No publican eventos.
- `campo` y `tipoRespuesta` viajan en snake_case (alineado a las pantallas); el resto, camelCase.
- El comprobante PDF lleva la marca «DOCUMENTO DE PRUEBA» (D-T5, H-06 provisional) y ningún texto de condiciones.
- Un cambio de rutas obliga a subir `Rutas` en `CuentasDeTaller.cs`.

## OC-08 (IT-399): técnicos, bahías, asignaciones y alcance del mecánico
Tablas `tal/0002`: `tal_tecnico` (único por sucursal y usuario), `tal_bahia` (código único por sucursal; `tipos_unidad` JSON), `tal_asignacion` (`vigente_clave` generada: `orden_id` si `hasta` es nulo y el papel no es `apoyo`; única con el papel). `actividad_id` sin llave hasta OC-15 (T-c).
| Ruta | Permiso |
|---|---|
| `GET/POST /tecnicos`, `PUT /tecnicos/{id}`; `GET/POST /bahias`, `PUT /bahias/{id}` | `tal.asignacion.administrar` |
| `GET /ordenes/{id}/asignaciones` | `tal.orden.consultar` (con alcance) |
| `POST /ordenes/{id}/asignaciones`, `POST …/{asignacionId}/retirar` | `tal.asignacion.administrar` |
También `GET /ordenes?tecnicoId=` (órdenes con asignación vigente de ese técnico). Eventos: `tal.tecnico.*`, `tal.bahia.*`, `tal.asignacion.registrada|cerrada` y `tal.orden.actualizada` en cada asignar y retirar.

**Alcance del mecánico** (`AlcanceDelTecnico`, un solo lugar): sin `tal.orden.consultar_todas` la orden existe solo si su técnico (por `usuario_id`) tiene asignación con `hasta` nulo; si no, 404. Lo aplican `ConsultarOrdenes.CargarAsync` (detalle, bitácora, recepción, comprobante y todas las escrituras), `ListarAsync` y las entidades de archivo (`ArchivosDeOrden.ExisteAsync` y `ArchivosDeHallazgo.ExisteAsync`). Lo que una operación acaba de escribir se relee con `conAlcance: false`.

## Trampas de OC-08
- Orden de bloqueo al asignar: orden `FOR UPDATE`, luego técnico y bahía `FOR SHARE` (quien los desactiva espera), luego la vigente del papel `FOR UPDATE OF a` (no bloquear la fila del técnico en el `JOIN`). Desactivar toma técnico/bahía `FOR UPDATE` y no toca la orden.
- Asignar y retirar suben la versión de la orden (SPEC-TAL-001, modelo común E; DEC-240) y publican `tal.orden.actualizada`. Dos asignaciones simultáneas con la misma versión: la segunda, ya serializada por el bloqueo, recibe 409 `core.version_obsoleta`; con la versión nueva y sin motivo, 422 `motivo_requerido`.
- Dos renglones de `tal_orden_evento` al pasar a diagnóstico: `asignada` (sin estado) y `asignar_diagnostico` (recibida a en_diagnostico).
- `actividadId` se rechaza (422) hasta OC-15. `retirar` sobre un papel que no es `apoyo` o sobre una ya cerrada: 422 `tal.asignacion.no_retirable` (código propuesto; T-g sin cierre).
- `ocupadaPor` lista solo órdenes abiertas (no entregadas ni canceladas) con asignación vigente, de la sucursal de la sesión.
- Un cambio de rutas obliga a subir `Rutas` en `CuentasDeTaller.cs`; la migración nueva, su huella.

## OC-09 (IT-498): hallazgos, borrador del presupuesto y líneas con cálculo (SPEC-TAL-002 §6.1 puntos 1 a 4)
Tablas `tal/0003`: `tal_hallazgo`, `tal_presupuesto` (`abierto_clave` generada: una versión abierta por orden), `tal_orden_linea`, `tal_presupuesto_linea`, `_impuesto`, `_autorizacion`, `tal_autorizacion`, `tal_autorizacion_linea` (estas cinco, solo inserción y `NoContrastable` hasta OC-10/11), la llave que cierra el ciclo línea ↔ copia, y los siete parámetros `tal.*` del punto 1 (vacíos o con la recomendación).
| Ruta | Permiso |
|---|---|
| `GET /ordenes/{id}/hallazgos` | `tal.orden.consultar` (con alcance) |
| `POST /ordenes/{id}/hallazgos`, `PUT …/{hallazgoId}`, `POST …/{hallazgoId}/descartar` | `tal.diagnostico.registrar` |
| `POST /hallazgos/{hallazgoId}/atender` `{ ordenId }` | `tal.presupuesto.elaborar` |
| `POST /ordenes/{id}/presupuestos`; `POST /ordenes/{id}/lineas`; `PUT`/`DELETE /ordenes/{id}/lineas/{lineaId}` (`DELETE` con `?version=`) | `tal.presupuesto.elaborar` |
Usa: `ICalculoPorOrigen` (VEN, con el cliente de la orden: el propietario, 001 N6), `IConceptos` (tipo del concepto), `IParametros`, `IAlmacenes` e `ICompatibilidad` opcionales.

Archivos de un hallazgo (IT-782, PR 618; `ArchivosDeHallazgo` en `ArchivosYProcesos.cs`): entidad `tal_hallazgo` con `entidadId` = id del hallazgo; carga `tal.diagnostico.registrar`, lectura `tal.orden.consultar`; el hallazgo debe ser de la empresa y sucursal de la sesión y su orden estar al alcance del técnico.

## Trampas de OC-09
- TAL no calcula: cada alta, cambio o retiro de línea recalcula **todo** el borrador con VEN y guarda la copia de precio en `tal_orden_linea` y los totales en `tal_presupuesto`. Un error de VEN sube tal cual y revierte la línea.
- La descripción se fija al guardar la línea (la del usuario o el nombre del concepto); el recálculo solo refresca código, unidad y precios.
- Almacén solo si el concepto maneja existencias y INV está habilitado: el de la línea, o `tal.almacen_surtido` → `ven.almacen_venta` → único vendible; sin ninguno, 422 `tal.almacen.no_definido`. No reserva (BR-INV-010).
- «Ya presupuestado» = la línea que cita el hallazgo tiene copia en `tal_presupuesto_linea` (solo existe al enviar, OC-10).
- Crear versión: el principal vacío en `recibida`/`en_diagnostico`; con líneas desde `presupuestada`/`rechazada` (OC-10, abajo); el complementario, OC-13 (hoy 409 `tal.presupuesto.estado_no_valido`).
- `LineaOrdenDto.descuentoManual` es el porcentaje capturado (IT-540), aunque gane otro descuento; `descuento` es el aplicado.
- Sin `tal.importe.consultar` se omiten precios, descuento (también `descuentoManual`), impuestos, importes y totales, y el 428 de «enviar» va reservado (sin valor, límite ni detalles). Los borradores no publican evento; los hallazgos publican `tal.hallazgo.guardado` con la fila.
- Códigos propuestos (sin nombre en la especificación): `tal.hallazgo.ya_registrado`, `tal.hallazgo.no_abierto`, `tal.presupuesto.ya_registrado`, `tal.linea.ya_registrada`, `tal.linea.no_editable`.

## OC-10 (IT-508): enviar, versiones, descartar, consulta e impresión (SPEC-TAL-002 §6.1 punto 4 y §6.3)
Sin migración: escribe las copias de `tal/0003` (`tal_presupuesto_linea`, `_impuesto`, `_autorizacion`, ya contrastadas con el SQL). 41 rutas.
| Ruta | Permiso |
|---|---|
| `POST /ordenes/{id}/presupuestos/{version}/enviar` `{ totalEsperado, observaciones?, autorizacionId?, version }` | `tal.presupuesto.elaborar` |
| `POST /ordenes/{id}/presupuestos/{version}/descartar` `{ motivo, version }` | `tal.presupuesto.elaborar` |
| `GET /ordenes/{id}/presupuestos`, `/{version}`, `/{version}/pdf` | `tal.importe.consultar` (con alcance) |
Clases: `EnviarPresupuesto` (enviar, descartar), `ConsultarPresupuestos` (lista, detalle, PDF; `ArmarAsync` es el único armado), `PresupuestoComun.cs` (filas, lectores, `ArmadoDePresupuesto.Visible`, `EscrituraDePresupuesto`). Usa además `IServicios` (precio mínimo, CAT), `IAutorizaciones` (CORE), `IZonaDeLaSucursal` e `IDatosDelComprobante`.

**Enviar**, en una transacción: orden `FOR UPDATE` y versión; la versión `borrador`; transición filas 3, 4 o 7 con `Orden.CambiarEstado` (reenviar con la orden en `presupuestada` deja solo el renglón); aceptación de la recepción o su motivo (principal); al menos una línea (422 `tal.presupuesto.sin_lineas`); vigencia (422 `tal.presupuesto.vigencia_no_configurada`); recálculo con VEN y `totalEsperado` (422 `tal.presupuesto.desactualizado` con `calculo`, visible según permiso); excepciones; copias, huella, `vigente_hasta = hoy local + días − 1`; renglón `presupuesto_enviado`, bitácora y `tal.orden.presupuestada` (con `reemplazaA`).
**Excepciones** (DEC-137, DEC-147): una autorización por acción en todo el presupuesto, documento `tal.presupuesto`, identificador = huella de las líneas amparadas, el presupuesto, la versión y el cliente. Orden: `tal.mano_obra.precio_bajo_minimo.autorizar` (`precioAplicado < precioMinimo`, valor = mayor % por debajo a 4 decimales, límite 0), después las de `RequiereAutorizacion` de VEN por acción. Mismo orden de intentos que `ConfirmarVenta.ExigirAutorizacionesAsync`.
**Crear versión** en `presupuestada`: la enviada pasa a `reemplazado` en ese momento (CP-TAL-56) y sus líneas propuestas se mueven vivas al borrador nuevo; en `rechazada` (C2) las `rechazada` vuelven a `propuesta`. Se recalcula con VEN; si VEN falla, nace igual con lo guardado y la advertencia de VEN.
**Descartar**: borrador, o complementario enviado sin respuesta; líneas propuestas a `cancelada` («Presupuesto descartado»), apaga `complementario_pendiente`, `tal.presupuesto.descartado`. Principal enviado: 409 `tal.presupuesto.estado_no_valido`.
**Consultar**: el enviado (y autorizado, rechazado, reemplazado) sale de su copia; el borrador se recalcula al leer (si VEN falla, lo guardado con advertencia). `vencido` = `enviado` y `vigente_hasta` < hoy local. PDF: copia, marca BORRADOR, REEMPLAZADO, VENCIDO o DESCARTADO, espacio de firma, sin leyendas (N6).

## Trampas de OC-10
- Ninguna respuesta sale sin `ArmadoDePresupuesto.Visible`: el evento lleva todo, la respuesta no (L42). El 422 `desactualizado` también pasa por ahí.
- La autorización interna queda ligada a la huella: cambiar precio, cantidad o versión exige otra (prueba de 340 tras aprobar 350).
- Las líneas se mueven entre versiones (`presupuesto_id`); la copia de la versión anterior no se toca. Un borrador descartado no tiene copia: su detalle sale de lo guardado en las líneas.
- `reservada` y `porSurtir` salen de INV al leer (K2, `EsperaDeRefacciones.SurtidoAsync`, desde OC-11).

## OC-11 (IT-519): autorización del cliente, reserva y espera (SPEC-TAL-002 §6.1 punto 4, §6.2, §6.5)
Sin migración (usa `tal_autorizacion` y `_linea` de `tal/0003`, ahora contrastadas). 44 rutas.
| Ruta | Permiso |
|---|---|
| `POST /ordenes/{id}/autorizaciones` `{ autorizacionId, presupuestoVersion, presupuestoHuella, resultado, lineasAutorizadas, lineasRechazadas, autorizo, medio, evidenciaArchivoId?, observaciones?, version }` | `tal.presupuesto.registrar_autorizacion` (idempotente) |
| `GET /ordenes/{id}/autorizaciones` (sin `totalAutorizado` si no hay `tal.importe.consultar`) | `tal.orden.consultar` (con alcance) |
| `POST /ordenes/{id}/presupuestos/{version}/calcular` `{ lineas: [id] }` (sin efecto ni idempotencia: `EscriturasSinIdempotencia`) | `tal.importe.consultar` |
Clases: `AutorizarPresupuesto` (registrar, listar, calcular), `EsperaDeRefacciones` (`SurtidoAsync`, `RevisarAsync` = **RevisarEspera**, la única que decide las filas 8, 10 y 11; las OC siguientes solo la llaman), dominio `AutorizacionesDelCliente` y `SurtidoDeOrden`. Entidad de archivo `tal_orden_autorizacion` (carga `registrar_autorizacion`, lectura `consultar_todas`). Usa además `IReservas` (opcional, `inv`), `IArchivosVinculados`, `IConceptos`.

**Registrar**, una transacción: orden `FOR UPDATE`; `autorizacionId` ya guardado → 409 `tal.autorizacion.ya_registrada` (antes de comparar versión); versión de la orden (409); la versión del presupuesto `enviado` con la misma huella (si no, 409 `tal.presupuesto.version_no_vigente` con `versionVigente`); complementario solo en `autorizada`/`en_proceso`/`en_espera_refaccion`; vencido por la fecha local (422 `tal.presupuesto.vencido`); líneas `FOR UPDATE`; cobertura y resultado (422 `BR-TAL-004`); medio y evidencia (N5; 422 `BR-TAL-004`); archivo vinculado a `tal_orden_autorizacion` de la orden y no usado (422 `tal.archivo.no_valido`). Efecto: `total_autorizado` por VEN con `CopiaFirme`; inserta autorización y líneas; líneas a `autorizada` (cantidad de la versión, `presupuesto_linea_id`, no requerida 0) o `rechazada`; versión a `autorizado`/`rechazado`; reserva con `IReservas.ReservarAsync(("tal.orden_linea", orden, línea), …, objetivo, null, admiteParcial: true)` en orden de concepto y almacén; recomendaciones; fila 5/6 (complementario: renglón y apaga `complementario_pendiente`); cargo por diagnóstico; `RevisarEspera`; cierre (versión +1); bitácora; eventos `tal.orden.autorizada|rechazada`, `tal.hallazgo.guardado` y `tal.recomendacion.registrada` por recomendación.

## Trampas de OC-11
- **No hay salida al autorizar** (regla dura 10): solo `ReservarAsync`. El objetivo es `consumido de la reserva + pendiente` (modelo común B), nunca la cantidad presupuestada ni la de líneas rechazadas.
- Rige la copia de la versión (BR-CAT-002): el total y `calcular` usan `CopiaFirme`, nunca el catálogo vivo.
- La línea rechazada sin hallazgo hace nacer uno (`origen = rechazo`, `clase = recomendacion`) y desde entonces lo cita: otro rechazo de la misma línea (C2) no crea otro.
- Cargo por diagnóstico (§6.5): solo en el principal que queda `rechazada` con `tal.diagnostico_cobrar_al_rechazar`; concepto de tipo `concepto` y activo, precio de lista de VEN; si falta algo, advertencia `tal.diagnostico.cargo_no_configurado` y el rechazo sigue. Al reenviar desde `rechazada` (fila 7) `EnviarPresupuesto` cancela esa línea (la única autorizada en una orden rechazada).
- `RevisarAsync` cambia el estado con el sistema como autor (`usuario_id` nulo, acción `revisar_espera`); sin INV, faltante 0.
- Fuera de OC-11: sustitución al autorizar (OC-14). La corrección y los complementarios llegan con OC-13 (abajo).

## OC-12 (IT-523): solicitar, entregar, devolver y ajustar lo requerido (SPEC-TAL-003 §6.1 puntos 1 a 7)
Migración `tal/0004`: `tal_linea_surtido` (id = línea; solo la solicitud) y `tal_entrega_refaccion` (solo inserción; `sentido` entrega/devolución; `movimiento_id` nulo sin INV; `costo_unitario` solo para el cierre). 50 rutas.
| Ruta | Permiso |
|---|---|
| `POST /ordenes/{id}/solicitudes-surtido` `{ lineas?, nota? }` | `tal.refaccion.solicitar` |
| `GET /surtido-pendiente?q&ordenId&solicitadas&almacenId&pagina&tamano` | `tal.refaccion.entregar` (con alcance) |
| `GET /ordenes/{id}/lineas` (IT-557: cantidades y sustituta, **sin importes**; 68 rutas) | `tal.orden.consultar` (con alcance) |
| `GET /ordenes/{id}/lineas/{lineaId}/entregas` | `tal.orden.consultar` (con alcance) |
| `POST /ordenes/{id}/lineas/{lineaId}/entregas` `{ entregaId, cantidad, tecnicoId, almacenId?, nota? }` | `tal.refaccion.entregar` |
| `POST /ordenes/{id}/lineas/{lineaId}/devoluciones` `{ devolucionId, entregaOriginalId, cantidad, motivo, condicion, reponer, tecnicoId, almacenDestinoId?, nota? }` | `tal.refaccion.devolver` |
| `POST /ordenes/{id}/lineas/{lineaId}/ajustar-requerido` `{ cantidadNoRequerida, motivo, version }` | `tal.presupuesto.elaborar` |
Clases: `SurtirRefacciones` (todo lo anterior), dominio `Refacciones` (estados admitidos, BR-TAL-008/009, validación de la devolución). Usa además `IMovimientosPorDocumento` (opcional, `inv`), `IAlmacenes`, `IExistencias`, `IUsuarios`.

## Trampas de OC-12
- **Entregar saca contra la reserva:** `ConsumirReservaAsync(origen = línea, movimiento = ("tal.entrega_refaccion", orden, entregaId))`, nunca `RegistrarSalidasAsync`. Si lo reservado no cubre, primero `ReservarAsync` con el objetivo total (consumido de la reserva + pendiente) y parcial; si aun así no alcanza, 422 `BR-INV-006` con `disponible` y todo se revierte (la orden no cambia).
- Dos barreras de BR-TAL-008: la validación previa y la condición del `UPDATE` de `cantidad_consumida`.
- Devolver compensa la salida original (`CompensarAsync`, al costo de salida). Vendible: al almacén de origen (destino prohibido); no vendible: `almacenDestinoId` (activo y no vendible) o el único no vendible, si no 422 `tal.almacen.no_definido`. La dañada exige nota y es no vendible. `reponer: false` suma a no requerida (lo pendiente no cambia); `true` vuelve a reservar.
- Ajustar: valor absoluto 0..autorizada−consumida; pendiente 0 libera la reserva; si no, `ReservarAsync` con el objetivo nuevo. Todo no requerido sin consumo: línea `cancelada` con el motivo.
- Entregar y devolver no piden `version`; ajustar sí. Todas suben la de la orden y llaman `RevisarEspera`; si cambia el estado, `tal.orden.actualizada`. Eventos y respuestas sin costo.
- Sin hacer aquí: sustituta viva al ajustar y `completar-reservas`/tarea (OC-14).

## OC-13 (IT-526): complementario y corrección de autorizaciones (SPEC-TAL-002 §6.1 punto 4, §6.4)
Sin rutas ni migración nuevas (50 rutas).
- **Complementario:** `POST /ordenes/{id}/presupuestos` con `esComplementario: true` solo en `autorizada`, `en_proceso` o `en_espera_refaccion` (`Presupuestos.AdmiteComplementario`); el principal, en sus estados de siempre. Nace vacío o, si hay un complementario enviado sin respuesta, éste pasa a `reemplazado` y sus líneas propuestas pasan al nuevo. Enciende `complementario_pendiente`; enviar no cambia el estado; autorizar, rechazar o descartar lo apaga.
- **Corrección:** la misma ruta `POST /ordenes/{id}/autorizaciones` con `corrigeId` (la vigente de esa versión: ninguna otra la corrige) y `motivoCorreccion` (1 a 300). Solo con la orden en los tres estados de arriba, versión `autorizado` o `rechazado` con su huella, sin vigencia; misma evidencia que el registro. Cambian solo las líneas con otra decisión (`CorreccionesDeAutorizacion.ConTrabajo`): a rechazada, consumo neto cero, autorizada y no requerida a cero, libera **solo su** reserva y deja recomendación; a autorizada, cantidad de la versión, no requerida cero, reserva con `ObjetivoDeReserva` (INV reactiva la liberada) y su hallazgo vuelve a `necesario` si ninguna otra línea rechazada lo cita. Sin ninguna `autorizada`/`realizada` en la orden: 422 `tal.autorizacion.sin_lineas`. Renglón `autorizacion_corregida`, bitácora `corregir`, evento `tal.orden.autorizada`/`rechazada` con `corrigeId`.

## Trampas de OC-13
- `corrigeId` que no es de la versión o ya se corrigió: 422 `core.datos_invalidos` en el campo (la especificación no da código). Estado de la orden fuera de los tres: 409 `tal.presupuesto.estado_no_valido`.
- La regla de consumo está dos veces (dominio y condición del `UPDATE`): una mutación debe quitar las dos.
- Pendiente de OC-14/OC-15: aplicar la sustitución al corregir y «sin actividad iniciada» (aún no hay actividades).

## OC-14 (IT-528): sustitución y reservas (SPEC-TAL-003 §6.1 puntos 4, 6 y 7; SPEC-TAL-002 §6.1 «Efecto» paso 3)
Migración `tal/0005`: `tal_sustitucion` y `tal_sustitucion_impuesto` (solo inserción). 52 rutas.
| Ruta | Permiso |
|---|---|
| `POST /ordenes/{id}/lineas/{lineaId}/sustituir` `{ sustitucionId, lineaNuevaId, conceptoId, cantidad, motivo, version }` → 201 `{ sustitucionId, lineaOriginal, lineaNueva, heredaAutorizacion, reservada, porSurtir, estadoOrden, version }` | `tal.presupuesto.elaborar` |
| `POST /ordenes/{id}/completar-reservas` (sin cuerpo) → 200 `{ lineas: [{ lineaId, reservada, porSurtir }], estadoOrden, version }` | `tal.refaccion.solicitar` |
Clases: `SustituirLinea` (sustituir; `AplicarAsync` = **Sustitucion.Aplicar**, `AplicarAlAutorizarAsync`, `MoverReservasAsync`), `CompletarReservas` (ruta y tarea), `Taller.Api/TareaDeCompletarReservas` (`BackgroundService`), dominio `Sustituciones`. Usa además `IEquivalencias` (K6, CAT) e `IReservasDesatendidas` (K3, opcional `inv`).

**Sustituir**, con la orden bloqueada: original refacción `autorizada` (si no, 422 `BR-TAL-003`), otro concepto (422 `tal.sustitucion.mismo_concepto`), producto (422 `BR-CAT-005`), `cantidad ≤ pendiente` (422 `tal.sustitucion.excede_pendiente` con `lineaId` y `pendiente`); precio de lista con VEN (sus errores suben tal cual). **Hereda** (N6) si es equivalente (K6), `precio_aplicado` ≤ el de la original y VEN no pide autorización: línea `autorizada` con el `presupuesto_id` de la original, `presupuesto_linea_id` nulo, impuestos en `tal_sustitucion_impuesto`, `Aplicar` y reservas. Si no, línea `propuesta` en el complementario en borrador (lo crea si no hay; con uno enviado sin respuesta, 409 `tal.presupuesto.version_abierta`) y la original no cambia. Renglón `linea_sustituida`, bitácora, `tal.linea.sustituida` (las dos líneas, sin importes ni costo, como los demás eventos de TAL). Importes en la respuesta solo con `tal.importe.consultar`.
**Aplicar**: suma la cantidad a lo no requerido de la original («sustituida»); sin nada pendiente ni consumido, la cancela; la condición del `UPDATE` repite la regla. Al autorizar (registro o corrección) se aplica la primera vez que la sustituta queda autorizada (sin `autorizada` previa en `tal_autorizacion_linea`); rechazar una sustituta no deja recomendación ni revive a la original. Evento con `lineasSustituidas`.
**Completar reservas / tarea**: objetivo total por faltante y `RevisarEspera`. La tarea (`tal.completar_reservas`, cada `Plataforma:Taller:SegundosEntreReservas` = 60, primera vuelta tras `SegundosAntesDeLaPrimeraVuelta` = 60; `Plataforma:Taller:TareasProgramadas = false` la apaga) recorre las órdenes por la fecha de autorización más antigua de sus líneas pendientes y luego por id (N7, `CompletarReservas.Candidatas`), una por transacción, `FOR UPDATE SKIP LOCKED`, en lotes de 200 con cursor (fecha, id) hasta agotar (`LoteDeCandidatas`). Los anfitriones de `EscenarioTaller` la apagan.

## Trampas de OC-14
- La tarea no tiene sesión: K2 (`ConsultarDeDocumentosAsync`) la pide, así que lo consumido de la reserva sale de `tal_entrega_refaccion` (entregas con movimiento) y el faltante, de `ResultadoReserva.CantidadNoReservada`. Llama a INV por cada línea pendiente aunque ya esté reservada (sin cambio no escribe).
- La tarea solo escribe en la orden si cambia de estado (renglón `revisar_espera` sin usuario, versión +1, `tal.orden.actualizada` sin el detalle de recepción, que pide sesión).
- Ajustar lo requerido no baja de lo que reemplazan las sustitutas vivas (`autorizada`/`realizada`): 422 `core.datos_invalidos` con `minimo` (la especificación no da código).
- En la corrección, las reservas de las originales se mueven después de las de la versión (dos pasadas); en el registro y al heredar, en una sola por concepto.

## OC-15 (IT-530): actividades, tramos, incidencias y terminar el trabajo (SPEC-TAL-003 §6.1 puntos 2, 4, 7 y 8)
Migración `tal/0006`: `tal_actividad` (`en_curso_tecnico` generada y **única**: un técnico, una actividad corriendo, N5) y `tal_actividad_tramo` (`abierto_clave` única: un tramo abierto por actividad); llave `tal_asignacion.actividad_id` → `tal_actividad`. 63 rutas.
| Ruta | Permiso |
|---|---|
| `GET /ordenes/{id}/actividades` → `{ elementos: [actividad] }` | `tal.orden.consultar` (con alcance) |
| `GET /mis-actividades?estado&pagina&tamano` (las del técnico del usuario; sin precios) | `tal.actividad.registrar` |
| `POST /ordenes/{id}/actividades` `{ actividadId, clase, lineaId?, descripcion, tecnicoId, tiempoEstimadoMin? }` (trabajo y retrabajo, además `tal.asignacion.administrar`) | `tal.actividad.registrar` |
| `POST /ordenes/{id}/actividades/{actId}/iniciar`, `/pausar { motivo }`, `/terminar { observaciones?, archivoIds?, lineaRealizada }`, `/cancelar { motivo }` → `{ actividad, estadoOrden, version }` | `tal.actividad.registrar` |
| `POST …/{actId}/tramos/{tramoId}/corregir { inicio, fin, motivo, version }` (versión del tramo; bitácora general) | `tal.asignacion.administrar` |
| `POST /ordenes/{id}/incidencias { actividadId, descripcion, archivoIds? }` (nace terminada, 0 min) | `tal.actividad.registrar` |
| `POST /ordenes/{id}/terminar-trabajo { version }` (fila 12; 422 `tal.orden.trabajo_incompleto` con todas las faltas en `detalle`) | `tal.actividad.registrar` (responsable o quien ve todas) |
| `POST /ordenes/{id}/lineas/{lineaId}/cancelar { motivo, version }` (mano de obra sin actividades) | `tal.presupuesto.elaborar` |
Clases: `RegistrarActividades` (todo lo anterior), dominio `Actividades` (transiciones, minutos, faltas), entidad de archivos `ArchivosDeProceso` (`tal_orden_proceso`: carga `tal.actividad.registrar`, lectura `tal.orden.consultar`). Eventos `tal.actividad.registrada|actualizada` (`{ actividad, tramo, folio }`) y `tal.orden.actualizada` si cambia el estado.
Usa también: `AsignarOrden` (admite `actividadId`; reasignar pasa las pendientes al nuevo técnico y con una en curso o pausada responde 409 `tal.asignacion.actividad_abierta`), `TecnicosYBahias` (no desactiva con actividad sin terminar), `AutorizarPresupuesto` (corregir a rechazada exige «sin actividad iniciada»).

## Trampas de OC-15
- **Orden de bloqueo:** orden `FOR UPDATE`, líneas, actividad `FOR UPDATE OF a`, tramo. N5 tiene dos barreras: la validación (409 `tal.tecnico.con_actividad_en_curso` con `actividadId`, `folio`, `descripcion`) y la llave única; si la llave salta (dos aparatos, dos órdenes), la operación se repite entera y la segunda vuelta da el 409.
- **Hora del servidor** (`IReloj`, truncada): un tramo se abre al iniciar y se cierra al pausar, terminar o cancelar. Minutos = suma de segundos de los tramos cerrados, redondeo al más cercano con la mitad hacia arriba. Los tramos olvidados no se cierran solos.
- Fila 9 solo desde `autorizada` al iniciar un trabajo o retrabajo (exige responsable vigente con bahía, 422 `tal.asignacion.requerida`). Una de diagnóstico se admite también en `en_diagnostico`.
- Corregir un tramo abierto lo cierra y la actividad pasa a `pausada`; se recalculan minutos, inicio (y fin si ya terminó). Sin traslape con otro tramo del mismo técnico (422 `tal.actividad.tramo_traslapado`), sin futuro.
- Terminar una actividad de mano de obra exige `lineaRealizada`; con `true` y sin otras abiertas de la línea, ésta pasa a `realizada` (consumida = autorizada). Terminar el trabajo: refacciones con consumo y conceptos a `realizada`, refacciones sin consumo a `cancelada` (motivo de lo no requerido o «Sin consumo al terminar el trabajo»); la condición del `UPDATE` repite «nada pendiente».
- Mecánico acotado: solo actúa en las actividades de su técnico (404 en las demás) y solo crea las suyas. Terminar el trabajo: el responsable vigente o quien ve todas (si no, 403).
- La incidencia toma el técnico del usuario si está asignado; si no, el responsable o el de diagnóstico vigente. El aviso en el tablero es de OC-20.
- Pruebas: `ActividadesYTerminarTrabajoPruebas` crea su escenario con `Plataforma:Taller:TareasProgramadas=false`.

## OC-16 (IT-531): cancelar la orden y clasificar lo que no regresa (SPEC-TAL-001 §6 «Cancelar»; SPEC-TAL-004 §6.1 punto 9)
Migración `tal/0007`: `tal_consumo_no_cobrado` (solo inserción; sin `cierre_id`, que agrega OC-18). 65 rutas.
| Ruta | Permiso |
|---|---|
| `POST /ordenes/{id}/cancelar` `{ motivo (5 a 300), autorizacionId?, version }` → 200 `OrdenDetalle` (con `cancelacion { motivo, autorizacionId, canceladaEn }`) | `tal.orden.cancelar` |
| `POST /ordenes/{id}/clasificar-consumo` `{ consumos: [{ lineaId, cantidad, clasificacion (garantia, cortesia, cargoInterno), motivo }], autorizacionId?, version }` → 200 `{ consumos, estadoOrden, version }` | `tal.orden.cancelar` |
Clases: `CancelarOrden` (las dos), dominio `Cancelacion`. Usa además `IAnticipos.ConsultarAsync` (VEN, origen `tal.orden`), `IAutorizaciones`, `IReservas.LiberarReservaAsync` (opcional). Acciones nuevas en `OrdenDetalle`: `cancelar`, `clasificarConsumo`.

**Cancelar**, una transacción: orden `FOR UPDATE` y versión; filas 19 a 21 y ningún trabajo/retrabajo iniciado y no cancelado (409 `tal.orden.transicion_invalida`); por línea consumida − clasificada = 0 (422 `BR-TAL-017` con `lineas`); anticipos con saldo (422 `tal.orden.anticipo_pendiente` con `folios`); límite 0 en `tal.orden.cancelar` → `tal.orden.cancelacion.autorizar` (valor 1, `Cantidad`); suelta todas las reservas de la orden; líneas propuestas y autorizadas a `cancelada` con el motivo (la clasificada conserva su consumo, cobrada 0); versión abierta (`borrador`/`enviado`) a `descartado`; actividades abiertas a `cancelada` con su tramo cerrado; asignaciones vigentes con `hasta`; orden `cancelada` (un solo `UPDATE` con `cancelada_en`, motivo, autorización y `complementario_pendiente = 0`); renglón `cancelar`, bitácora, `tal.orden.cancelada`.
**Clasificar**: `autorizada`, `en_espera_refaccion`, `en_proceso`, sin trabajo iniciado; cada línea, refacción autorizada de la orden (422 en su campo); lo clasificado + lo pedido ≤ consumido (422 `BR-TAL-021`); siempre 428 `tal.consumo_no_cobrado.autorizar` (valor Σ `precio_aplicado` × cantidad, `Importe`, límite 0; reservada sin `tal.importe.consultar`). Inserta filas, renglón `consumo_clasificado`, versión +1, bitácora, `tal.consumo.clasificado`. No mueve inventario.
**Devolver** (OC-12) con la orden abierta no deja lo consumido por debajo de lo clasificado: 422 `tal.devolucion.consumo_clasificado` (esa pieza entra después como reingreso, OC-18).

## Trampas de OC-16
- `tal_orden` tiene `ck (estado = 'cancelada') = (cancelada_en IS NOT NULL)`: el cambio de estado y `cancelada_en` van en el mismo `UPDATE` (no sirve `EscrituraDePresupuesto.CerrarAsync`).
- Orden de bloqueo: orden, actividades `FOR UPDATE`, líneas `FOR UPDATE`, CORE, INV. Quitar el `FOR UPDATE` de la orden deja pasar dos cancelaciones con la misma versión (lo prueba `CancelarOrdenPruebas`).
- «Iniciada» = `inicio IS NOT NULL` y no cancelada, mismo criterio que corregir una autorización (OC-15).
- Pendiente de OC-18: `cierre_id`, que el cierre cuente lo ya clasificado y el reingreso de una pieza clasificada.

## OC-17 (IT-536): control de calidad y regreso a trabajo (SPEC-TAL-004 §6.1 punto 4)
Migración `tal/0008`: `tal_control_calidad` y `tal_control_calidad_prueba` (solo inserción), llave de `tal_actividad.control_calidad_id` y parámetro `tal.calidad_revision_independiente` (lógico, sucursal, encendido). 67 rutas.
| Ruta | Permiso |
|---|---|
| `GET /ordenes/{id}/calidad` → `{ elementos: [ronda] }` | `tal.orden.consultar` (con alcance) |
| `POST /ordenes/{id}/calidad` `{ controlId, resultado, listaId?, respuestas, pruebas, motivo?, observaciones?, retrabajos, version }` → 201 `{ controlId, ronda, resultado, estadoOrden, acciones, version }` | `tal.calidad.liberar` |
Clases: `ControlDeCalidad`, dominio `Calidad`, entidad de archivos `tal_orden_terminado` (`ArchivosDeTerminado`). `pasa` no cambia el estado; `noPasa` es la fila 13 y crea actividades `retrabajo` pendientes. Eventos `tal.calidad.registrada` (`{ control, orden }`) y `tal.orden.actualizada` si cambia el estado. Acción `registrarCalidad` en el detalle de la orden.

## Trampas de OC-17
- **Vale la última ronda:** OC-18 (cierre) exige que la de mayor `ronda` sea `pasa`.
- BR-TAL-018 cuenta tramos de actividades `trabajo` y `retrabajo` de la orden (no los de diagnóstico), aunque ya no esté asignado; `acciones` no la evalúa: la valida el `POST`.
- Lista vigente: `momento = 'calidad'`, activa, la del tipo de unidad o la general. Con lista, `listaId` obligatorio (422 `BR-TAL-020`); respuestas en `tal_verificacion_respuesta` con la `ronda`.
- Los retrabajos siguen las reglas de crear actividad: técnico activo y asignado; `lineaId` de una línea `autorizada` o `realizada`. Terminar un retrabajo de una línea ya realizada no pide `lineaRealizada`.
- Códigos propuestos: `tal.calidad.ya_registrada`, `tal.calidad.ya_aprobada`.

## OC-18a (IT-538): condiciones de cierre y cierre principal (SPEC-TAL-004 §6.1 puntos 1, 2 filas 14 a 16, 3, 5, 6 y 11)
Migración `tal/0009`: `tal_cierre` (`vigente_clave` generada; `uq (vigente_clave, clase)` es la barrera de TAL contra dos documentos; `uq (orden_id, numero)`, `uq (documento_id)`), `tal_cierre_linea` (solo inserción) y `cierre_id` nulo en `tal_consumo_no_cobrado`. 70 rutas.
| Ruta | Permiso |
|---|---|
| `GET /ordenes/{id}/condiciones-cierre` → `{ cumple, condiciones, lineas, documento?, anticipos?, porPagar?, version }` (sin `tal.importe.consultar` no viajan los importes) | `tal.orden.consultar` (con alcance) |
| `POST /ordenes/{id}/cerrar` `{ cierreId, consumosNoCobrados?, totalEsperado, autorizacionId?, version }` → 200 `{ cierreId, estado, documento?, anticiposAplicados, advertencias, version }` | `tal.orden.cerrar` |
Clases: `CierreTecnico` (`VerificarCondicionesCierreAsync` es la única función de las condiciones, para el GET y el cierre), dominio `Cierre`, `CopiasFirmes` en `PresupuestoComun.cs` (también la usa `AutorizarPresupuesto`). Usa `IDocumentosPorOrigen`, `IAnticipos`, `ICalculoPorOrigen`, `IConsultaDeDocumentos` (VEN), `ITerceros`, `IReservas` opcional. Acción `cerrar` en el detalle.

**Cerrar**, una transacción: orden `FOR UPDATE`; `cierreId` existente (o la orden ya en `lista_entrega`/`entregada` con su cierre vigente) → 200 con lo guardado, sin comparar versión ni cuerpo (AC-TAL-12); `cierreId` de otra orden → 409 `tal.cierre.ya_registrado`; versión; estado `en_control_calidad` o `rechazada` (si no, 409 `tal.orden.estado_no_admitido`); líneas `FOR UPDATE`; condiciones (422 `BR-TAL-011` con `detalle` de todas las que fallan); no cobrados solo en refacciones que entran y sin pasar de lo consumido menos lo clasificado (422 `core.datos_invalidos` / `BR-TAL-021`); total de VEN en forma firme contra `totalEsperado` (422 `ven.calculo.desactualizado`, también con total 0); 428 `tal.consumo_no_cobrado.autorizar` solo por lo nuevo; anticipos del más antiguo hasta cubrir; `IDocumentosPorOrigen.CrearAsync` (principal, clave `tal.orden:{orden}:principal:{numero}`, refacciones `SurtidaPorOrigen` con el costo promedio de sus entregas netas); `tal_cierre`, líneas, no cobrados con `cierre_id`; `cantidad_cobrada`; filas 14/15 y 16 (renglones `cerrar` y `lista_entrega`); asignaciones con `hasta`; bitácora `cerrar`; `tal.orden.terminada`.

## Trampas de OC-18a
- **Cobrar = consumida − no cobrada** en refacciones (nunca lo autorizado); mano de obra y conceptos, lo autorizado. Lo clasificado para cancelar (`cierre_id` nulo) cuenta como no cobrado y no se vuelve a autorizar.
- El cargo por diagnóstico de una orden rechazada (concepto `autorizada`) no tiene copia en la versión: viaja con precio convenido = su `precio_aplicado` y el cierre lo pasa a `realizada` (D1 de la ficha).
- `concepto-no-vendible`: el cliente bloqueado lo dice TER (`BloqueadoVentas`); el concepto inactivo o el cliente no válido, el cálculo de VEN.
- VEN responde `YaExistia` solo si otra petición cerró: se lanza `OperacionGanadaPorOtraException` y la repetición responde el cierre guardado. La llave de `tal_cierre` también.
- La repetición (mismo `cierreId` u orden ya cerrada) lee los anticipos aplicados y el aviso de `IAnticipos.ConsultarAsync`: VEN no da las aplicaciones por documento. El `cierreId` de otra sucursal u otra orden es 409.

## OC-18b (IT-539): nuevo cierre, cobro complementario y restricción de cancelar (SPEC-TAL-004 §6.1 puntos 2 fila 17 y 6; DEC-266)
Sin migración: `tal_cierre` pasa a Leer, Insertar y Actualizar (solo `estado`, de `vigente` a `reemplazado`). 71 rutas.
| Ruta | Permiso |
|---|---|
| `POST /ordenes/{id}/cerrar` también en `lista_entrega` con el documento del principal vigente `cancelado` (fila 17 y 16) | `tal.orden.cerrar` |
| `POST /ordenes/{id}/cobro-complementario` `{ cierreId, lineas: [{ lineaId, cantidad }], totalEsperado, autorizacionId?, version }` → 200 `{ cierreId, estado, documento, lineas, advertencias, version }` | `tal.orden.cerrar` (siempre 428 `tal.consumo_no_cobrado.autorizar`) |
Clases: `CierreTecnico` (parcial: `CierreTecnico.cs` y `CobroComplementario.cs`), `RestriccionDeTaller` (`IRestriccionesDeDocumento` de VEN). Acción `cobroComplementario` en `lista_entrega` y `entregada`.

**Nuevo cierre:** con la orden bloqueada se pregunta a VEN (`IConsultaDeDocumentos`) el estado del documento del principal vigente; confirmado, sin documento o entregada → 200 con el vigente (repetición). Cancelado → versión, condiciones (sin volver a exigir calidad), el principal y el complementario con documento cancelado pasan a `reemplazado`, nace el cierre `numero + 1` (clave `tal.orden:{orden}:principal:{numero}`), anticipos otra vez del más antiguo, renglones `cerrar` (lista_entrega → terminada) y `lista_entrega`, `tal.orden.terminada` con `reemplazaA`. Lo no cobrado de cierres anteriores sigue contando y no se vuelve a autorizar (DEC-266 (1)): las condiciones suman todas las filas de `tal_consumo_no_cobrado` de la orden.
**Complementario:** `lista_entrega` o `entregada`; principal cancelado → 422 `tal.cobro_complementario.principal_cancelado`; complementario vigente sin cancelar → 409 `tal.cobro_complementario.ya_vigente` (con documento cancelado, se reemplaza: DEC-266 (2)); solo refacciones realizadas, por línea ≤ `consumida − cobrada` (sin lo del que se reemplaza; 422 `tal.cobro_complementario.excede`); total de VEN no mayor que 0 → 422 `tal.cobro_complementario.sin_importe`, antes de autorizar y escribir (DEC-265); total de VEN contra `totalEsperado`; 428; documento `complementario` (clave `…:complementario:{numero}`), **sin anticipos** (D5); `cantidad_cobrada` = suma de cierres vigentes; renglón `cobro_complementario`, bitácora, `tal.cobro_complementario.generado`.
**Restricción:** VEN la llama al cancelar con el documento bloqueado; TAL toma la orden con `FOR SHARE` antes de leer sus cierres (ciclo 1: sin eso, cancelar y cobrar el complementario a la vez dejaban el principal cancelado con el complementario vigente). La entrega (OC-19) debe bloquear o releer el principal con la orden bloqueada. `entregada` → «La unidad ya se entregó; registra una devolución.»; principal con complementario vigente no cancelado → no (DEC-266 (3)).

## Trampas de OC-18b
- VEN no avisa de la cancelación: la fila 17 la hace el nuevo cierre. La repetición de un cierre reemplazado responde su documento cancelado y sin anticipos aplicados (D7).
- La repetición del principal toma lo aplicado de `IAnticipos.ConsultarAsync`: exacto solo porque el complementario no aplica anticipos. **Contrato que falta en VEN:** aplicaciones de anticipos por documento (para aplicar anticipos al complementario).
- Orden de los `UPDATE`: el reemplazado antes del `INSERT` del vigente (`uq (vigente_clave, clase)`).
- Pruebas: `CierreTecnicoPruebas.NuevoCierre.cs` (parcial de `CierreTecnicoPruebas`); cancelan en VEN por HTTP con motivo y autorización.

## OC-19a (IT-553): pasar a crédito, entregar y garantías (SPEC-TAL-004 §6.1 puntos 7, 8 y 10)
Migración `tal/0010`: `tal_entrega` (`uq (orden_id)`; `ck` archivo o motivo, uno; `ck` solo `con_saldo` lleva saldo y autorización), `tal_garantia` (`uq (orden_linea_id)`; `ck` fecha o uso) y los cuatro `tal.garantia_*` de empresa, vacíos. 74 rutas.
| Ruta | Permiso |
|---|---|
| `GET /ordenes/{id}/entrega` → `{ estado, condicionPago (prevista o documentoCancelado), saldo?, documentos: [{ id, clase, folio, estado, aCredito, total?, saldoPorPagar? }], lecturaIngreso, manoObra: { dias, uso }, refaccion: { dias, uso }, lineasConGarantia, version }` (para la pantalla, IT-568; sin `tal.importe.consultar` no viajan saldo ni importes; ampliación del coordinador) | `tal.orden.consultar` (con alcance) |
| `POST /ordenes/{id}/pasar-a-credito` `{ clase?, autorizacionId?, version }` → 200 `{ documentoId, importeACredito?, vence, saldoPorPagar: 0, version }` | `tal.orden.entregar` |
| `POST /ordenes/{id}/entregar` `{ entregaId, lecturaUsoSalida?, recibioNombre, aceptacionArchivoId? \| sinAceptacionMotivo?, garantias: [{ lineaId, dias?, uso?, condiciones? }], autorizacionId?, version }` → 200 `{ entregaId, estado, condicionPago, saldoAlEntregar?, garantias, version }` | `tal.orden.entregar` (428 `tal.entrega.sin_pago.autorizar` con saldo) |
Clases: `EntregaDeUnidad`, dominio `Entrega`, entidad de archivo `tal_orden_firma_entrega` (carga `entregar`, lectura `consultar_todas`). Usa `ISaldoDeDocumentos` (VEN), `IUnidades.RegistrarLecturaAsync` (TER), `IAutorizaciones`, `IParametros`, `IArchivosVinculados`, `IZonaDeLaSucursal`. Acciones `pasarACredito` y `entregar` en `lista_entrega`. Eventos `tal.orden.entregada`, uno `tal.garantia.otorgada` por garantía; el crédito publica `tal.orden.actualizada` (VEN, `ven.documento.pagado`).

## Trampas de OC-19a
- **Orden de bloqueo.** Entregar: orden `FOR UPDATE` y el documento **releído sin bloquear** (`ConsultarVariosAsync`); la restricción de cancelar (documento → orden `FOR SHARE`) ya serializa. Pasar a crédito: VEN bloquea el documento, así que se toma **antes** que la orden (`BloquearAsync`) y, si el cierre vigente cambió, se repite. Nunca bloquear un documento después de la orden.
- `condicionPago` viaja en camelCase (`sinCobro`, `pagado`, `credito`, `conSaldo`) y se guarda en snake_case. Un complementario cancelado no cuenta ni impide entregar; el principal cancelado, 422 `tal.entrega.documento_cancelado`.
- Garantía: fecha local + días (el día final cuenta) y lectura + uso. Con los parámetros vacíos, toda garantía capturada pide `tal.garantia.registrar` (403). `pagada_en` solo en `pagado` y `credito`.
- Segunda entrega (otra clave u otro `entregaId`): 409 `tal.entrega.ya_registrada` con la primera; el `entregaId` de otra orden, 409 sin datos.
- Pruebas: `CierreTecnicoPruebas.Entrega.cs`; la pausa `FallaDeTaller.PausaAlConsultarSaldosMs` abre la carrera con cancelar y con el crédito. OC-19b los agrega (abajo).

## OC-19b (IT-554): comprobante de entrega, garantías y reingreso de piezas (SPEC-TAL-004 §6.1 puntos 8, 9 y 10)
Sin migración. 77 rutas.
| Ruta | Permiso |
|---|---|
| `GET /ordenes/{id}/entrega/pdf` (sin entrega: 409 `tal.orden.estado_no_admitido`) | `tal.orden.consultar` (con alcance) |
| `GET /garantias?unidadId&clienteId&activas&pagina&tamano` → `{ id, ordenId, folio, unidadId, lineaId, tipo, descripcion, desde, vigenteHastaFecha?, vigenteHastaUso?, activa, motivoInactiva?, condiciones? }` | `tal.orden.consultar_todas` |
| `POST /ordenes/{id}/reingresos` `{ reingresoId, lineaId, entregaOriginalId, cantidad, condicion, motivo, nota?, almacenDestinoId?, version }` → 201 `{ reingresoId, lineaId, movimientoId, cantidad, consumida, cobrada, devuelta, reingresable, estadoOrden, version }` | `tal.refaccion.devolver` |
Clases: `SurtirRefacciones.Reingreso.cs` (parcial; comparte inserción y `CompensarAsync` con devolver), `ConsultarGarantias` (`ListarAsync`, `ActivasDeUnidadAsync` para el expediente de OC-20), `ComprobanteDeEntrega` (`DatosAsync` + `GeneradorDePdfDeEntrega`), dominio `Reingresos` y `Garantias`. Usa `IConsultaDeDocumentos.ObtenerAsync` (VEN, sin bloquear) e `IUnidades.ObtenerAsync` (TER, última lectura). Acción `reingresar` en `lista_entrega`, `entregada` y `cancelada`.

## Trampas de OC-19b
- **Tope dos veces** (dominio y condición del `UPDATE`): `consumida − cobrada + devuelta`, con `devuelta` = suma de `CantidadDevuelta` de las líneas de documento de los cierres vigentes. Una mutación debe quitar las dos. Antes del tope va BR-TAL-009 (lo que queda de la entrega original).
- **Orden de bloqueo:** orden `FOR UPDATE`, líneas, INV; VEN se lee sin bloquear (una devolución en VEN solo sube el tope). Reingresos simultáneos: uno gana, los demás 409 por versión.
- Reingreso: `reponer = 0` (lo no requerido sube lo mismo que baja lo consumido), técnico = el de la entrega original (R1), renglón `pieza_reingresada`, evento `tal.refaccion.devuelta` con `reingreso: true`. Lo cobrado no cambia.
- `activa` con la fecha **local** (`IZonaDeLaSucursal`) y la última lectura de TER: el día final y la lectura igual al límite siguen cubiertos; `motivoInactiva` `fecha` o `uso` (R3). Con `activas`, la fecha filtra en SQL y el uso en memoria: la página se arma después.
- `GET /garantias` va de la más reciente a la más antigua; con `activas=true`, antes de paginar, por fecha límite (sin fecha al final), luego uso (sin uso al final) e `id` (IT-648).
- Comprobante sin precios para nadie; el saldo al entregar solo con `tal.importe.consultar` (R5). Marca «DOCUMENTO DE PRUEBA» (N6); nada de piezas usadas (N7).
- Pruebas: `CierreTecnicoPruebas.Reingreso.cs` (zona `Etc/GMT-14` con el reloj de la prueba a las 12:00 UTC para que fecha local y UTC difieran); `ReingresosYGarantiasPruebas` (unitarias).

## IT-573: releer la entrega y fotografías (SPEC-TAL-004 §6.1 punto 8; DEC-265)
Sin rutas ni migración nuevas. `GET /ordenes/{id}/entrega` agrega `entrega: null | { entregaId, momento, entrego: { id, nombre }, recibioNombre, lecturaUsoSalida, condicionPago, saldoAlEntregar?, aceptacionArchivoId?, sinAceptacionMotivo?, garantias[] }`: el saldo con `tal.importe.consultar`, el archivo de la firma con `tal.orden.consultar_todas`, y el nombre por `IUsuarios` (CORE). Entidad de archivos `tal_orden_entrega` (`ArchivosDeEntrega`): carga `tal.orden.entregar`, lectura `tal.orden.consultar`, opcionales.
Trampa: el cierre pone `hasta` en las asignaciones, así que tras cerrar el mecánico acotado recibe 404.

## OC-20 (IT-575): tablero, expediente y vista única del cliente (SPEC-TAL-001 §6.1 punto 4; DEC-265 D1 a D4)
Sin migración. 80 rutas. Ambas rutas con `tal.orden.consultar_todas` (D1: rige §6.1; el mecánico recibe 403).
| Ruta | Respuesta |
|---|---|
| `GET /tablero?tecnicoId&bahiaId&soloRetrasadas` | `{ generadoEn, truncado, columnas: [ { estado, total, tarjetas: [ { ordenId, folio, unidad { id, identificador, descripcion, placa }, vehiculo, cliente, tecnico?, bahia? { id, codigo, nombre }, fechaPrometida, diasEnEstado, alertas } ] } ] }` |
| `GET /unidades/{unidadId}/expediente?pagina&tamano` | `{ unidad, propietarioActual, ordenes: { total, pagina, tamano, datos }, recomendaciones, garantias }` |
Clases: `ConsultarTablero`, `ConsultarExpediente` (también `TotalesAutorizadosAsync`), `HistorialDeOrdenes` (`ISeccionHistorialTercero`, «Órdenes de servicio», por empresa), dominio `Tablero`. Usa `IUsuarios` (nombres de técnicos), `IReservas` opcional (K2), `IUnidades` y `ITerceros.NombresAsync` (TER), `ConsultarGarantias.ActivasDeUnidadAsync`.

**Tablero:** una consulta con ventanas (`COUNT(*) OVER` y `ROW_NUMBER() ≤ 300` por estado) trae tarjetas, técnico (responsable vigente o, si no, diagnóstico), bahía, total de cada columna y las alertas de TAL por `EXISTS`; la segunda, las refacciones surtibles de las tarjetas elegidas, y una sola llamada a INV decide `refaccionFaltante`. El tope de 300 se aplica en memoria en el orden de las columnas: cada columna conserva su `total`. Alertas, en este orden: `retraso` (fecha prometida pasada), `complementarioPendiente`, `sinAceptacion` (las dos, banderas de la orden), `presupuestoVencido` (`enviado` y `vigente_hasta` < hoy local), `refaccionFaltante`, `incidencia` (actividad `incidencia`, mientras esté abierta) y `tramoAbierto` (tramo sin `fin` de más de 12 h). D3: sin alerta de «llegó la pieza» ni «pagó y no recoge».
**Expediente:** por **empresa** (otras sucursales y otros propietarios, BR-TER-004); unidad inexistente o de otra empresa, 404. Cancelada: `id, folio, fecha, estado, motivo` y nada más. `refacciones` = líneas con `cantidad_consumida > 0`; `trabajos` = mano de obra y conceptos `autorizada`/`realizada`. `totalAutorizado` (con `tal.importe.consultar`) = suma de `tal_autorizacion.total_autorizado` no corregidas. Recomendaciones = hallazgos `recomendacion` + `abierto` de las órdenes de la unidad.

## Trampas de OC-20
- Columnas: `rechazada` tras `presupuestada` y `terminada` antes de `listaEntrega`, solo si tienen órdenes (decisión de IT-575; §4 no las ubica).
- Mutaciones que deben morir: sin `empresa_id` en el expediente (cuenta la orden de otra empresa), sin `sucursal_id` en el tablero, la ruta con `tal.orden.consultar`, `totalAutorizado` sin permiso, detalle de la cancelada y `cantidad_presupuestada` en `refacciones` (`TableroYExpedientePruebas`).
- La PI de volumen siembra 20,000 entregadas y 100 abiertas por SQL y mide la mejor de tres (≤ 2 s); con 350 abiertas, `truncado`.


## OC-29 (IT-577): presupuestos y recomendaciones por seguir (SPEC-TAL-005 §5.1; DEC-265 D1 a D3)
| Pieza | Dónde |
|---|---|
| Dos `Terceros.Contratos.IDocumentosPorSeguir`: `tal.presupuesto` («Presupuestos de taller») y `tal.recomendacion` («Trabajos recomendados»); permisos `tal.presupuesto.elaborar` y `tal.orden.consultar_todas`; sin sesión y solo lectura | `Taller.Aplicacion/DocumentosPorSeguirDeTaller.cs`, `TallerModulo` |
| Folio `<orden> v<n>` y `<orden> h<n>`. Presupuestos: enviada de `presupuestada` o complementaria (nunca de cancelada); en `rechazada`, la última rechazada (solo en abiertos). Recomendaciones: abiertas, de órdenes en cualquier estado | ídem |
| Cierres: la autorización vigente, fechada la primera vez; vencida = sin respuesta al día siguiente de su vigencia, en esa fecha | ídem |

## Trampas de OC-29
- CRM marca «por vencer» en su lista solo si `Estado == "abierta"`; las fuentes de TAL dicen `presupuestada` (pendiente de OC-31).
- `ObtenerAsync` no recibe `Hoy`: la fecha local sale de `IZonaDeLaSucursal.FechaLocalDeSucursalAsync`. `PeriodoDeCierres` no trae zona: el desfase sale de `Inicio − Desde`.

## OC-30 (IT-578): `IConsultasTaller` (SPEC-TAL-005 §5.2)
Sin rutas ni migración. `Taller.Contratos/ConsultasTaller.cs` (referencia `Core.Contratos` por `AlcanceDeReporte` y `PeriodoDeReporte`) lo consume REP (OC-32). Sin sesión y sin comprobar permisos: el importe de los pendientes exige `tal.importe.consultar` en quien lo muestre. Métodos: `OrdenesAbiertasAsync`, `OrdenesTerminadasAsync`, `PendientesDeAutorizacionAsync` (un renglón por versión enviada sin respuesta, también vencida), `CumplimientoDeFechasAsync`. Usa además `IPeriodosDeReporte` (zona de cada sucursal). `SoloUsuarioId` = asesor de la orden; lista de sucursales vacía = nada.

## Trampas de OC-30
- Terminadas y lista para entrega cuentan solo la **primera** llegada (`tal_orden_evento`); la orden que vuelve (fila 17) no cuenta otra vez. No usar `terminada_en` ni `lista_entrega_en`: cada cierre los sobrescribe.
- La fecha prometida se puede editar hasta la entrega: la vigente al llegar es `fechaPrometidaAnterior` del primer renglón `editar` posterior con `cambiaPromesa`; si se agrega otra vía que cambie la promesa en `lista_entrega`, debe dejar ese detalle.

## Modo emergencia (IT-610; SPEC-SYN-005, ADR-015 punto 1)
`POST /tal/ordenes/{id}/cerrar` y `/cobro-complementario` crean el documento de VEN (`IDocumentosPorOrigen`): llevan `.SuspendibleEnEmergencia()` antes de `.Idempotente()`. Con la venta suspendida, 409 `syn.emergencia.activa` sin cierre ni documento; el 409 no queda bajo la clave. Pruebas: `Pruebas/Integracion/Sincronizacion/EmergenciaEnEscriturasPruebas.cs`.

## IT-638: indicador 11 (SPEC-REP-002 §5.3)
`IConsultasTaller.ReingresosPorGarantiaAsync`: órdenes `tipo = 'garantia'` por `creado_en` en el periodo, sin canceladas, y órdenes entregadas por `entregada_en`. Con `SoloUsuarioId`, solo las del asesor.

## Sincronización con el central (IT-661, SPEC-SYN-002 §7.3, §8.3, §8.4)
- `Taller.Aplicacion/Sincronizacion/AplicadorDeTallerTablas.cs`: las 32 tablas que viajan (sin `empresa_id` ni columnas generadas; no viajan `tal_recepcion_borrador` ni `tal_cita`). `RegistroDeTaller.EventoAsync` (único punto) agrega `filas` a los 27 `tal.*` que se publican: la orden completa (ella, su bitácora, todo lo que cuelga de ella, las listas que cita y los campos de su tipo de unidad, que no tienen evento) o la fila del técnico o la bahía. Versión 1, campo opcional.
- `AplicadorDeTaller` (lo registra `TallerModulo.RegistrarParaElCentral`, que llama `AnfitrionCentral`): copia sin recalcular. Tabla con «actualizar» en `TablasDeTaller`: gana la `version` mayor o igual; sin él, se inserta una vez. Nada se borra. `tal_orden_linea.presupuesto_linea_id` cierra un ciclo: se escribe al final.
- Referencias: técnico, bahía, otra orden (garantía, hallazgo atendido) o cualquier fila de TAL ausente: `Falta(tal.tecnico|tal.bahia|tal.orden|…)`; de otra empresa o sucursal: `OtraEmpresa`. Un usuario ausente: `Falta(tal.referencia)`. Sin `filas`: solo comprueba la raíz (D1: orden anterior al enlace, la trae IT-663).
- Llaves de la empresa (D2): lista vigente de otra sucursal para el mismo momento y tipo de unidad entra con `activa = 0`; campo obligatorio ya definido por otra sucursal se omite. Folio, técnico y bahía son únicos por sucursal: no chocan. Folio repetido de la misma sucursal con otro id: `Error`.
- Claves: orden, técnico, bahía y tercero (cliente).
- Pruebas: `Pruebas/Integracion/Sincronizacion/Central/AplicacionDeTallerPruebas.cs` (la última, con el anfitrión central real).

## Línea base y conciliación (IT-663, SPEC-SYN-002 §7.2, §8.6 y §8.10)
- `Taller.Aplicacion/Sincronizacion/LineaBaseDeTaller.cs` (`ExportadorDeLineaBaseDeTaller`, módulo `tal`; lo registra `TallerModulo.RegistrarParaElCentral`, en la sucursal y en el central): las mismas tablas y columnas que `TablasDeTallerReplicadas` más `empresa_id`, en su orden; toda la historia (D1).
- Autorreferencias (`orden_original_id`, `sustituye_a_id`, `entrega_original_id`, `corrige_id`): se exporta por niveles, la fila citada en un bloque anterior. Ciclo `tal_orden_linea.presupuesto_linea_id`: la línea viaja sin él y el bloque `tal_orden_linea#presupuesto_linea_id` (después de las copias del presupuesto) lo completa solo si está nulo. Sin desactivar llaves foráneas.
- Carga: solo inserta lo que falta. Bloque con fila de otra empresa o sucursal, identificador ajeno o padre ausente o ajeno: se rechaza completo. D2 (como IT-661): lista vigente que choca con otra de la empresa entra con `activa = 0`; campo obligatorio ya definido para el tipo de unidad no se inserta y cuenta el que está (llave natural).
- Totales: `ordenes` y `ordenes.<estado>`, `entregas`, `cierres`, `refacciones.<sentido>` y `cantidadRefacciones.<sentido>` (día local por `creado_en`); del historial, además `filas.<tabla>` y `filas.tal_orden_linea.presupuesto_linea_id`. Las filas de la empresa (listas, puntos, campos) se cuentan solo las de esta línea base (estado del exportador: el mismo objeto exporta o carga y totaliza).
- Pruebas: `Pruebas/Integracion/Sincronizacion/Central/LineaBaseDeTallerPruebas.cs` (dos sucursales, rechazos, conciliación y extremo a extremo con el anfitrión central).

## Unidad en el documento comercial (IT-750, DEC-296 punto 2)
- `CierreTecnico.UnidadParaElDocumento(orden)`: copia de la orden (identificador, descripción) más `Placa <placa>` y `VIN <número de serie>` si existen y no son el identificador, recortada a 200 sin partir palabra. La usan el cierre técnico y el cobro complementario al llamar a `IDocumentosPorOrigen`. El giro (placa, VIN) vive solo aquí.
