# Módulo TAL (taller y servicio): base habilitadora

Contrato: SPEC-TAL-001 (modelo común A a F y §6.1 puntos 1 a 3), SPEC-TAL-002 a 004 donde dan permisos, eventos y tablas. IT-388 (OC-06), DEC-182 levantada por DEC-235. OC-07 (IT-398) agrega 18 rutas: órdenes, recepción, listas, campos y borradores. OC-08 (IT-399) agrega 9 rutas: técnicos, bahías y asignaciones (27 en total).

## Qué trae
| Pieza | Dónde |
|---|---|
| Código `tal`; dependencias `ter`, `cat`, `ven`; opcionales `inv`, `aut` (con su «Si falta») | `Taller.Contratos/DeclaracionTaller.cs` |
| 22 permisos de `permisos.md` §3.4 y 28 eventos `tal.*` de `catalogo-api.md` §7, todos declarados aunque los usen T2 a T4 | ídem |
| Máquina de estados: `Orden.CambiarEstado` con la tabla B (21 filas, 24 pares) y `tal.orden.transicion_invalida` (409, con `estado` y `destino` al nivel del error) | `Taller.Dominio/Orden.cs`, `ErroresTaller.cs` |
| `IIntegracionOpcional<T>` (copia propia, T1-1) registrada para `IExistencias` (inv) y `ICompatibilidad` (aut) | `Taller.Aplicacion/IntegracionOpcional.cs`, `Taller.Api/TallerModulo.cs` |
| Privilegios por tabla (`tal_orden_evento` solo L I; `tal_recepcion_borrador` es lo único que se borra) | `Taller.Contratos/TablasDeTaller.cs` |

## Tablas (`database/migrations/tal/0001`)
`tal_orden`, `tal_orden_evento`, `tal_recepcion`, `tal_verificacion_respuesta`, `tal_pertenencia`, `tal_recepcion_borrador`, `tal_cita`, `tal_lista_verificacion`, `tal_lista_verificacion_punto`, `tal_recepcion_campo`. Sin datos sembrados. Lo ajeno (cliente, unidad, archivo, documento, autorización, dispositivo) va como identificador sin llave foránea; `tal_orden.cita_id` tampoco la lleva (evita el ciclo con `tal_cita.orden_id`). Línea, presupuesto, autorización, técnicos, bahías y actividades las crean SPEC-TAL-002 a 004 (`tal_asignacion.actividad_id` sin llave hasta OC-15, T-c).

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

**Alcance del mecánico** (`AlcanceDelTecnico`, un solo lugar): sin `tal.orden.consultar_todas` la orden existe solo si su técnico (por `usuario_id`) tiene asignación con `hasta` nulo; si no, 404. Lo aplican `ConsultarOrdenes.CargarAsync` (detalle, bitácora, recepción, comprobante y todas las escrituras), `ListarAsync` y las entidades de archivo (`ArchivosDeOrden.ExisteAsync`). Lo que una operación acaba de escribir se relee con `conAlcance: false`.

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

## Trampas de OC-09
- TAL no calcula: cada alta, cambio o retiro de línea recalcula **todo** el borrador con VEN y guarda la copia de precio en `tal_orden_linea` y los totales en `tal_presupuesto`. Un error de VEN sube tal cual y revierte la línea.
- La descripción se fija al guardar la línea (la del usuario o el nombre del concepto); el recálculo solo refresca código, unidad y precios.
- Almacén solo si el concepto maneja existencias y INV está habilitado: el de la línea, o `tal.almacen_surtido` → `ven.almacen_venta` → único vendible; sin ninguno, 422 `tal.almacen.no_definido`. No reserva (BR-INV-010).
- «Ya presupuestado» = la línea que cita el hallazgo tiene copia en `tal_presupuesto_linea` (solo existe al enviar, OC-10).
- Crear versión: el principal vacío en `recibida`/`en_diagnostico`; con líneas desde `presupuestada`/`rechazada` (OC-10, abajo); el complementario, OC-13 (hoy 409 `tal.presupuesto.estado_no_valido`).
- Sin `tal.importe.consultar` se omiten precios, descuento, impuestos, importes y totales, y el 428 de «enviar» va reservado (sin valor, límite ni detalles). Los borradores no publican evento; los hallazgos publican `tal.hallazgo.guardado` con la fila.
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
- `reservada` y `porSurtir` viajan en 0 hasta OC-11 (reserva al autorizar).
