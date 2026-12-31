# INV (inventarios) — resumen

SPEC-INV-001 y SPEC-INV-002. Servidor: `Inventarios.Api` (rutas), `Inventarios.Aplicacion` (casos de uso, SQL directo), `Inventarios.Dominio` (errores y reglas), `Inventarios.Contratos` (permisos y eventos).

## Rutas (`/api/v1/inv`)
- Almacenes y ubicaciones: `GET|POST|PUT /almacenes`, `GET|POST|PUT /ubicaciones`. Apertura por CSV: `POST /aperturas`, `GET /aperturas/plantilla`.
- Saldos y movimientos: `GET /saldos`, `GET /movimientos[/{id}]`, `POST /movimientos` (movimiento manual), `GET /valuacion`, `GET /negativos`.
- Reservas: `GET /reservas[/{id}]`, `POST /reservas/{id}/liberar`.
- Traspasos: `GET|POST /traspasos`, `POST /traspasos/{id}/autorizar|rechazar|enviar|recibir|cerrar`. Mínimos y resurtido: `GET|PUT /productos-almacen`, `GET /resurtido`, `GET /sin-movimiento`.
- Sucursales de la red (IT-463): `GET /sucursales-red` → `[ { id, nombre } ]`, activas de la empresa de la sesión sin la propia, por nombre. Pide `inv.traspaso.solicitar` o `inv.traspaso.autorizar`. Usa `ISucursales.ListarActivasAsync` (CORE, filtro en memoria).
- Conteos y ajustes: `GET|POST /conteos`, `/conteos/{id}/capturar|cerrar|cancelar|autorizar`; `GET|POST /ajustes`, `/ajustes/{id}/autorizar|rechazar`.

- Envíos sin respuesta (IT-167, H2): `POST /ajustes` y `/traspasos` aceptan `ajusteId` / `traspasoId` (llave primaria). Repetido en la sucursal: 409 `.ya_registrado`; tomado en otra empresa o sucursal: 422 `core.datos_invalidos` sin revelar nada; se consulta con `GET /{id}`.

## Existencia en el portal (IT-741)
`GET /api/v1/portal/existencias` (solo en el central; `RutasDeExistenciaDelPortal`, caso `ExistenciaDelPortal`, registrado en `AnfitrionCentral`): una consulta de saldos (`inv_saldo` + `inv_almacen`, con `empresa_id`) agrupada por concepto y sucursal para todos los conceptos de la página; permisos por sucursal con `IPermisosDelPortal`. Misma fórmula de `disponible` que `PublicarExistenciaRed` (vendibles activos, sin tránsito, nunca negativo); cantidad solo con `consultar_red_cantidad` de empresa (DEC-243). Pruebas: `ExistenciaEnElPortalPruebas`, más el caso `GET /existencias` en `PortalAlcancePruebas`. Frescura (IT-761): `ExistenciaDelPortal` pide `IFrescuraDeSucursales` (contrato de CORE; lo implementa SYN) y devuelve `ExistenciaEnRedDelPortal` con `frescura`; INV no referencia SYN. Trampa: una sucursal sin permiso solo da 403 si la persona la ve por otro rol; si no, 404.

## Contratos
Ofrece `IMovimientosPorDocumento` (entradas, salidas, reservas, compensaciones), `IReservas`, `IReservasDesatendidas`, `IExistencias` e `IAlmacenes`.
Contratos del taller (IT-082, SPEC-TAL-001 §F; sin nada de taller en INV): **K1** `ReservarAsync` reactiva una `consumida` con el total objetivo, o la deja igual sin error si no hay qué tomar; **K2** `IReservas.ConsultarDeDocumentosAsync` (por línea de origen, lotes de 500); **K3** `IReservasDesatendidas.ReservarAsync` sin sesión, siempre parcial (`Reservas.ReservarComoAsync` con un `Actor` sin usuario). K3 lanza si hay sesión en el contexto. Una reactivada lleva solo la vigencia de la llamada. `cantidadReservada` incluye lo consumido. Pruebas: `ReservasDeContratosPruebas`. Usa `IConceptos`, `IFolios`, `IAutorizaciones`, `IParametros`, `IMotivos`, `IEventos` y `IBitacora`. Nunca consulta a COM (regla dura 3).

## Tablas (`database/migrations/inv`, 0001, 0002 y 0006)
`inv_almacen`, `inv_ubicacion`, `inv_producto_almacen`, `inv_costo`, `inv_saldo`, `inv_movimiento` (solo se agrega; se compensa), `inv_reserva`, `inv_negativo_pendiente`, `inv_verificacion`, `inv_conteo[_linea]`, `inv_ajuste[_linea]`, `inv_traspaso[_linea]`. La existencia es el saldo derivado del libro (BR-INV-001 y 002).

## Orden de bloqueos
`inv_costo` del producto y luego `inv_saldo` de cada par producto-almacén, por identificador ascendente (`Libro.cs`), siempre con `FOR UPDATE`. Después, folio, y el contador de la bandeja de salida es el último (SPEC-SYN-002 §13.1). Toda operación va en `Reintento` (repite ENTERA ante 1213 o 1205; sin SAVEPOINT).

## Eventos (SPEC-SYN-002 §13.3; cuerpo completo, versión 1)
`inv.movimiento.registrado` (con `costoUnitario`, `costoPromedioResultante`, `autorizacionId`, `motivoId`, `observaciones`, `creadoEn`); reservas (`creada`, `consumida`, `liberada`); `inv.saldo.bajo_minimo`; traspaso (`solicitado`, `autorizado`, `rechazado`, `enviado`, `recibido`, `cerrado`), ajuste (`solicitado`, `autorizado`, `rechazado`) y conteo (`cerrado`, `autorizado`, `cancelado`) con foto del documento y de TODAS sus líneas (`FotoDeDocumento.cs`); `inv.almacen.*`, `inv.ubicacion.*` y `inv.producto_almacen.actualizado`. Los eventos llevan costos: ninguno se expone por HTTP. Con solo los eventos se reconstruyen existencias y costo promedio (`EventosCompletosPruebas`).

## Trampas
- `inv.reserva.creada` también significa «cambio de cantidad o de vigencia de una reserva activa» (IT-525, decisión del coordinador; sin tipo nuevo ni cambio de SPEC-INV-001). Lleva el cuerpo completo y `version`; el aplicador del central avanza por esa versión y un evento viejo no regresa la cantidad. Quien la consuma no debe leerla como alta.
- Autorizar ajustes y conteos por 428 (IT-142): el documento lleva el `motivo`; quien solicitó el ajuste (sin el parámetro de autoautorización) o contó no puede ser quien apruebe, y se comprueba al consumir (la aprobada queda sin usar hasta vencer). La captura que agrega un producto bloquea `inv_almacen` (después del conteo). `SalidaDeInventario.PermiteNegativo = false` no ofrece negativo (devolución a proveedor).
- Existencia negativa (BR-INV-006): la autorización se liga al origen del documento. Un movimiento manual tiene origen nuevo en cada intento y manda `DocumentoDeNegativo` (tipo, producto, almacén, cantidad, motivo; IT-131).
- El costo del movimiento sale en el evento, pero nunca en la bitácora ni en la respuesta de quien no tiene `cat.costo.consultar`.
- El evento se acumula al publicar y se escribe antes de confirmar: ningún módulo lee la secuencia.
- `ContratoDeAlmacenes.cs` y `ConsultaDeExistencias` los modifican otras iteraciones; avisar antes de tocarlos.
- Pruebas: `Pruebas/Integracion/Inventarios`. Las de bloqueos retienen `inv_costo` con otra conexión y ponen `SET SESSION innodb_lock_wait_timeout`; nunca `SET GLOBAL` (el MySQL de pruebas es compartido).

## Índices para reportes (IT-056 parte 2)
`inv/0003` (rotación: última salida) e `inv/0004` (`ix_inv_movimiento_entrada`: última entrada por producto y almacén, un salto por par). Costo medido de `inv/0004` al registrar movimientos: unos 11 % más por lote de 20,000 sobre 300,000 filas (480 ms contra 527 ms). `IConsultasInventario` (reportes) devuelve todas las filas del filtro; lo cruza y pagina REP.

## Valuación en hora local (IT-059)
`GET /inv/valuacion?fecha=AAAA-MM-DD` corta el día con la zona de la empresa de la sucursal (`IPeriodosDeReporte`, el mismo corte que el reporte de existencias) y rechaza una fecha futura según el día local (`IZonaDeLaSucursal`). Un instante con hora se respeta tal cual. Prueba: `ValuacionEnHoraLocalPruebas` (23:30 local cuenta ese día y coincide con `rep/existencias`).

## Verificación tras migrar o restaurar (IT-127)

El comando `verificar-datos` pide a este módulo, por `IVerificacionDeDatos` (solo lectura): saldos contra movimientos, reservas y tránsito, saldos que faltan, huérfanas entre tablas `inv_` y folios de ajuste, conteo y traspaso. Una tabla o relación nueva se agrega a su lista.

## Autorizaciones y apertura (IT-202)

- Ajustes pide excluyendo a quien solicitó (admite el parámetro de autoautorización); conteos excluye a quienes contaron **cualquier** línea (sin parámetro). La comprobación posterior al consumo se queda como respaldo.
- Apertura: «sin movimientos» se comprueba al validar y **otra vez con los saldos bloqueados** (`inv.apertura.concepto_con_movimientos`). En el CSV, una celda con contenido después de la tercera es error de fila.

## Procesos abiertos para deshabilitar INV (IT-224)

`ProcesosAbiertos.cs` implementa `IProcesosAbiertos`: traspasos que no estén `rechazado` ni `cerrado` (un `recibido` sin cerrar cuenta), conteos `abierto` o `cerrado`, reservas `activa`, ajustes `solicitado` (incluido el de un traspaso cerrado con diferencia) y negativos `pendiente` de regularizar (DEC-212, N-08), de todas las sucursales de la empresa. Un estado nuevo se agrega a esas consultas.

El resurtido (`GET /resurtido` y `IResurtido`) no incluye almacenes inactivos (DEC-212, N-10); los umbrales se conservan.

La bitácora `fijar_umbrales` usa el identificador de la fila de `inv_producto_almacen`, también en el alta.

## Desactivar un almacén (IT-258, C-03)

No se desactiva con existencia, reservado o tránsito (`inv.almacen.con_existencia`) ni con negativos pendientes (`inv.almacen.con_negativos_pendientes`, que los nombra por `IConceptos`). Los almacenes que ya estaban inactivos con negativos antes de IT-258 no se tocan: se reactivan para regularizar.

## Lectura histórica con INV apagado (IT-262, DEC-212)

Llevan `.LecturaHistorica()` 15 `GET`: `/almacenes[/{id}]`, `/ubicaciones`, `/saldos`, `/movimientos[/{id}]`, `/reservas[/{id}]`, `/valuacion`, `/conteos[/{id}]`, `/ajustes[/{id}]` y `/traspasos[/{id}]`. Siguen pidiendo su permiso, aunque sirva también para escribir. Sin marca: `/aperturas/plantilla`, `/negativos`, `/productos-almacen`, `/resurtido`, `/sin-movimiento`. Una ruta nueva nace sin marca; cambiar la lista requiere aprobación. Prueba: `LecturaHistoricaInventariosPruebas`.

## Cierre de traspaso y reservas (IT-304)

- Cerrar un traspaso recibido completo no bloquea saldos ni crea ajuste; `BloquearAsync` sin pares no hace nada.
- Reducir una reserva hasta lo consumido la deja `consumida` y publica `inv.reserva.consumida` con `pendiente` cero.
- `ConsumirReservaAsync` repetido con otro producto, almacén o cantidad es `inv.movimiento.origen_con_datos_distintos`. El movimiento no guarda la reserva: otra reserva del mismo producto, almacén y cantidad no se distingue.

## Corte del conteo en la captura (IT-356, H-46, DEC-226)

`movimientos_durante` se escribe en cada captura (apertura a captura vigente de la línea); cerrar ya no lee saldos y rechaza una línea capturada sin corte (`inv.conteo.recaptura_requerida`). El producto agregado toma como foto su existencia al abrir. Capturar bloquea: conteo, líneas, `inv_almacen` (exclusivo si agrega productos; compartido) y los `inv_saldo` de lo capturado por concepto ascendente, creando en cero el que falte; no toca `inv_costo`. Los conteos ya cerrados no se recalculan; el sistema no cancela ninguno solo. Pruebas: `ConteosCortePruebas`.

## Verificación y recálculo de saldos (IT-371, H-40, DEC-232)

Rutas: `GET /verificaciones/ultima` (`inv.existencia.consultar`, sin lectura histórica), `POST /verificaciones` y `POST /verificaciones/recalcular` (`inv.saldo.recalcular`, solo Administrador de empresa). Código en `Verificaciones.cs`; la comparación de toda la sucursal en `Tareas.cs`. `inv_verificacion.diferencias` es el total real y `detalle` guarda hasta 100. El recálculo bloquea `inv_almacen` compartido (para no cruzarse con la apertura de un conteo) y `inv_saldo` por producto y almacén; no toma `inv_costo`; suma después de bloquear. Errores `inv.verificacion.producto_en_conteo` y `.origen_inconsistente`; evento `inv.saldo.recalculado` y bitácora `inv_saldo`/`recalcular` por saldo cambiado. `VerificacionDeDatos` cuenta en `inv.saldos` solo pares con fila (los faltantes tienen su comprobación). Pruebas: `VerificacionSaldosPruebas`. Con 2 millones de movimientos y 50,000 saldos, verificar a mano tardó unos 5 s (2026-12-05).

## Reserva en el movimiento (IT-386, H-37)
`inv/0005` agrega `inv_movimiento.reserva_id` (nula, con FK a `inv_reserva`). `ConsumirReservaAsync` la fija y `Libro.Existe` la compara: repetir el origen con otra reserva (mismo producto, almacén y cantidad) o sin ella da `inv.movimiento.origen_con_datos_distintos` y no devuelve el movimiento anterior; la otra reserva queda activa. Un movimiento anterior sin `reserva_id` no coincide con un consumo (lo más restrictivo; el taller aún no consume). Prueba: `ReservasYNegativosPruebas.BR_INV_009_H37_…`.

## Existencia en red y esquema de traspasos entre sucursales (IT-452, V1D-IN1; SPEC-INV-003)
- **`inv/0006`** congela el esquema de la ola (IN2-IN5): `inv_traspaso` gana `sucursal_destino_id` y `solicitud_id`, `almacen_destino_id` pasa a nulo y el CHECK `ck_inv_traspaso_destino` reemplaza al de `inv/0002` (entre almacenes, o hacia otra sucursal sin almacén destino); tablas nuevas `inv_solicitud_red[_linea]`, `inv_solicitud_red_recibida[_linea]`, `inv_traspaso_entrante[_linea]`, `inv_recepcion_red[_linea]`, `inv_existencia_red` e `inv_existencia_publicada` (interna). Solo `inv_traspaso_entrante_linea` lleva costo (`costo_envio`, RP-INV-07). Una columna que falte va en otra migración, nunca se edita la `0006`.
- **Publicar:** `PublicarExistenciaRed` (tarea `inv.existencia.publicar`, cada `Plataforma:Inventarios:MinutosEntrePublicacionesDeExistencia`, 15 por omisión) compara el disponible actual (existencia menos reservado de los almacenes vendibles y activos, sin tránsito, nunca negativo) con `inv_existencia_publicada` y publica `inv.existencia.publicada` por lotes de `Plataforma:Inventarios:ConceptosPorEventoDeExistencia` (1000 por omisión). Intervalo y tope son técnicos: los fija el coordinador tras medir con 200,000 conceptos (D-T04). Evento y marca en la misma transacción; sin cambios no publica nada.
- **Aplicar:** `AplicarExistenciaRed.AplicarAsync(empresaId, sucursalId, sobre)` (sin SYN, D-T01; la conecta IT-617) guarda en `inv_existencia_red` solo con un `fechaCorte` más nuevo; sobre de otra empresa: `OtraEmpresa`; de la propia sucursal: se ignora; concepto desconocido: `Falta`; cuerpo ilegible o versión distinta: `Error`. Corre dentro de la transacción de quien la llama.
- **Consultar:** `GET /inv/existencia-red?conceptoId&q&sucursalId` y `IExistenciaEnRed` (`ConsultarExistenciaRed`). `disponible` solo con `inv.existencia.consultar_red_cantidad`; sin costos ni la propia sucursal; `estadoDato` según `inv.red.minutos_atraso` (sin valor: siempre `vigente`); el tiempo entre sucursales no existe hasta que haya dato. Ruta sin `LecturaHistorica`.
- **Eventos congelados** (cargas en `CargasDeEventosDeRed.cs`, prueba con literales: `EventosRedPruebas`): `inv.existencia.publicada` (publica IT-452), `inv.solicitud_red.registrada|cancelada|rechazada`, y los `inv.traspaso.enviado|recibido|cerrado` extendidos (`.recibido` lleva `sucursalOrigenId`; su destino es `sobre.SucursalId` y la solicitud se deriva del traspaso; los publican IN2-IN5; hoy los traspasos entre almacenes siguen con la foto de siempre).
- **Trampas para IN2-IN5:** (1) la serie `inv.solicitud_red` necesita una letra en `Core.Dominio/SeriesDeFolio.cs` (fuera de la reserva de IT-452; sin ella `FoliosDeModulosPruebas` rechaza la constante); (2) un traspaso entre sucursales tiene `almacen_destino_id` nulo: `Traspasos.cs` y `FotoDeDocumento.cs` leen esa columna como no nula, y `Tareas.CompararSaldosAsync` ya excluye esos traspasos del tránsito (el tránsito del destino es derivado de `inv_traspaso_entrante`, D-T06); (3) `inv_solicitud_red_recibida` y `inv_traspaso_entrante` toman el `id` del documento original: aplicar dos veces es idempotente por llave; (4) las pruebas de red usan una sola base con S1 y S2 (`EscenarioDeSesion.OtraSucursalId`); `EscenarioCentral` está disponible para el arnés de IN2-IN6 sin modificarlo.
- AC-INV-14.12 (volumen 200,000 × 5) pendiente: se mide con `PLATAFORMA_VOLUMEN_INV=1` (`ExistenciaRedVolumenPruebas`) antes de fijar los topes de publicación.

## Solicitudes entre sucursales (IT-455, V1D-IN2; SPEC-INV-003 §5.1)
- **Rutas** (`RutasDeSolicitudesRed.cs`): `GET /solicitudes-red?direccion=enviadas|recibidas&estado&desde&hasta`, `POST /solicitudes-red` (`inv.traspaso.solicitar`; `solicitudId` opcional, `Idempotency-Key`), `POST /{id}/cancelar` (destino, `.solicitar`) y `/rechazar` (origen, `.autorizar`) con `{ motivo, version }`. Sin `LecturaHistorica`. Casos de uso: `AdministrarSolicitudesRed` (`SolicitudesRed.cs`).
- **Cada sucursal escribe solo lo suyo (D-T03, BR-SYN-005).** El destino crea y cancela `inv_solicitud_red` (+ `_linea`); el origen solo rechaza su copia `inv_solicitud_red_recibida` (+ `_linea`), que escribe `AplicarSolicitudRed.AplicarAsync(empresaId, sucursalId, sobre)` (`SolicitudRedAplicar.cs`; sin SYN, la conecta IN6). `registrada` crea la copia una sola vez; `cancelada` la marca; `rechazada` marca el original del destino.
- **Serie** `inv.solicitud_red`, letra `M` (`SeriesDeFolio`; se crea sola, folio `<CÓDIGO>M-000001`). Eventos con las cargas congeladas de IT-452; `registrada` y `cancelada` los publica el destino, `rechazada` el origen.
- **Origen válido (RP-INV-02):** `ISucursales.ConsultarAsync` de la empresa de la sesión; la propia, inexistente, de otra empresa, suspendida o de baja da 422 `inv.traspaso.sucursal_no_valida`.
- **Concurrencia:** cancelar y rechazar bloquean la fila (`FOR UPDATE`) y revisan primero el estado (`solicitada`), luego la versión; el segundo en llegar recibe 409 `inv.traspaso.transicion_invalida`. Las solicitudes no mueven existencias ni reservan (BR-INV-004).
- **Decisión abierta para IN3 (la resuelve el coordinador antes de lanzarlo):** si el destino cancela y el origen rechaza antes de recibir el evento del otro, cada uno conserva su estado local y el evento contrario se ignora (un documento resuelto no se sobrescribe). Quedan estados divergentes; IN3 debe decidir qué estado manda al crear un traspaso desde una solicitud. El estado `atendida` y `traspaso_id` los usa IN3.
- Pruebas: `SolicitudesRedPruebas` (12). Orden de bloqueos: la fila del documento, luego folio y la bandeja (como el resto de INV).

## Traspaso a otra sucursal (IT-456, V1D-IN3; SPEC-INV-003 §5.1)
- **Rutas:** `POST /traspasos` acepta `sucursalDestinoId` o `solicitudId` (sin `almacenDestinoId`); `GET /traspasos-entrantes[?estado]` y `/{id}` (`inv.traspaso.recibir`, `RutasDeTraspasosEntrantes.cs`, `TraspasosEntrantes.cs`, sin `LecturaHistorica`). Casos de uso: `AdministrarTraspasos` (crear, autorizar, enviar), `AplicarTraspasoEntrante` (`TraspasoEntranteAplicar.cs`, D-T01, sin SYN; la conecta IN6) y `ConsultarTraspasosEntrantes`.
- **Crear desde solicitud:** bloquea `FOR UPDATE` la copia `inv_solicitud_red_recibida`; debe estar `solicitada` (si no, 409 `transicion_invalida`, sin traspaso ni folio) y pasa a `atendida` con su `traspaso_id`. El origen solo lee su copia (BR-SYN-005); en el cruce cancelar/rechazar la copia queda `rechazada` y bloquea. El destino marca su original `atendida` al aplicar el envío (la carga de `enviado` lleva `solicitudId`).
- **Enviar a otra sucursal:** la salida real del origen al costo promedio; no suma `en_transito` en ningún saldo; evento `inv.traspaso.enviado` con `CargaTraspasoEnviadoRed` (solo líneas con algo enviado). Los envíos entre almacenes siguen con la foto de siempre; `FotoDeDocumento` agrega `sucursalDestinoId` y `solicitudId` (nulos allí).
- **Aplicar:** crea `inv_traspaso_entrante` y líneas una vez por id; sobre sin `sucursalDestinoId` (entre almacenes) o de la propia sucursal: `Aplicado` sin escribir; solicitud propia aún desconocida o concepto desconocido: `Falta`.
- **Tránsito derivado (D-T06):** el destino no toca `inv_saldo.en_transito`; se deriva de las líneas del entrante (enviado − recibido − dañado). `recalcular` y la verificación no cambian.
- `recibir` y `cerrar` del origen sobre un traspaso a otra sucursal: 409 `transicion_invalida` (IN4 e IN5 reflejan). Orden de bloqueos: copia de la solicitud o fila del traspaso, luego `inv_costo` y `inv_saldo` del origen, folio y bandeja. Sin marca «por revisar» (D-T07). Pruebas: `TraspasosRedPruebas`.

## Recibir un traspaso entre sucursales (IT-459, V1D-IN4; SPEC-INV-003 §5.1, §6.5-6.6)
- **Ruta:** `POST /traspasos-entrantes/{id}/recibir` (`inv.traspaso.recibir`, idempotente; `RutasDeTraspasosEntrantes.cs`). Caso de uso del destino: `AdministrarRecepcionesRed` (`RecepcionesRed.cs`). Aplicador del origen: `ReflejarRecepcion` (`ReflejarRecepcion.cs`, D-T01, sin SYN; lo conecta IN6).
- **Reglas:** una `entrada_traspaso` por línea por lo recibido en buen estado, **al `costo_envio` del entrante** (nunca el costo vigente del destino, RP-INV-03); lo dañado no entra y resta del tránsito; recibido + dañado acumulado ≤ enviado (RP-INV-05). `inv_saldo.en_transito` no se toca: el tránsito es derivado de las líneas del entrante (D-T06). Un entrante sin almacén lo recibe en el `almacenId` de la primera recepción, que queda fijado.
- **Orden de bloqueos:** `inv_traspaso_entrante` → sus líneas → libro (`inv_costo`, `inv_saldo` ascendentes). Escribe `inv_recepcion_red[_linea]`, bitácora `inv_traspaso_entrante/recibir` y el evento `inv.traspaso.recibido` (carga `CargaTraspasoRecibidoRed`, sin costos).
- **Reflejo en el origen:** `ReflejarRecepcion` fija en `inv_traspaso_linea` el **máximo** entre lo guardado y lo acumulado del evento y recalcula el estado (`recibido_parcial` / `recibido`): repetir o desordenar el evento no cambia nada (no hay tabla de eventos vistos). Líneas por `conceptoId` (el entrante no guarda el id de la línea de origen). Un traspaso `cerrado` ignora el evento (`Aplicado`); un emisor que no es el destino del traspaso es `Error`.
- **Trampas:** el id desconocido para la sucursal da 409 `inv.traspaso.aun_no_llega` (no se distingue de uno ajeno, BR-SYN-005); ese código solo es 409 si `RespuestasApi.EsConflicto` incluye `.aun_no_llega`. Una recepción repetida con el mismo evento en origen con datos distintos no se detecta si las acumuladas son menores (se ignora como viejo).
- Pruebas: `RecepcionRedPruebas`.

## Cierre de un traspaso entre sucursales (IT-461, V1D-IN5; SPEC-INV-003 §5.1, §6.6-6.7)
- **Ruta:** `POST /traspasos/{id}/cerrar` pasó a `ConSesion`: el caso de uso pide `inv.traspaso.autorizar` si el traspaso es a otra sucursal y `inv.traspaso.recibir` si es entre almacenes (403 antes de mirar nada si no tiene ninguno). Caso de uso: `AdministrarTraspasos.CerrarEnRedAsync` (`Traspasos.cs`). Aplicador del destino: `AplicarTraspasoCerrado` (`TraspasoCerradoAplicar.cs`, D-T01, sin SYN; lo conecta IN6).
- **Reglas:** cierra `recibidoParcial`, `recibido` y también `enviado` sin nada recibido (diferencia total con motivo: §6 paso 7 y §8, no hay cancelar tras enviar; decisión aprobada por el coordinador); diferencia por línea = enviado − recibido (incluye el dañado). Con diferencia: motivo obligatorio, ajuste `merma` `solicitado` en el almacén de origen con `traspaso_id` (no mueve inventario al autorizarse, DEC-122 punto 3) y eventos `inv.ajuste.solicitado` + `inv.traspaso.cerrado` (carga congelada). Sin diferencia: sin motivo, sin ajuste. **No escribe `inv_saldo` ni `inv_movimiento`** (BR-INV-001; la salida del envío ya sacó la mercancía).
- **Destino:** `AplicarTraspasoCerrado` deja su `inv_traspaso_entrante` en `cerrado` con `cerrado_en` y `ajuste_origen_id`; el tránsito derivado es 0 y recibir da 409 `transicion_invalida`. Idempotente por estado; valida emisor, destino y cantidades enviadas. Sin migración (`inv/0006` ya tenía esas columnas).
- **Orden de bloqueos:** `inv_traspaso` y sus líneas `FOR UPDATE` (igual que `ReflejarRecepcion`), luego folio `inv.ajuste` y bandeja. Un reflejo que gana la carrera sube la versión: el cierre pierde con 409 `core.version_obsoleta` y se repite.
- **Recepción en camino al cerrar (B1):** el destino NUNCA da `Error` por cantidades (atascaría la cola): cierra su copia, conserva sus recepciones y deja bitácora `cierre_con_discrepancia_de_recepcion` si lo recibido o dañado difiere de la carga del cierre; `Error` solo para lo estructural. Una recepción que llega al origen después de cerrar actualiza las líneas (máximo acumulado) y la versión, escribe bitácora `recepcion_posterior_al_cierre` y NO cambia estado, ajuste ni evento; autorizar el ajuste de ese traspaso da 422 `inv.ajuste.recepcion_posterior_sin_conciliar` mientras ajuste > enviado − recibido (se rechaza). La línea del ajuste lleva `costo_unitario` = `costo_envio` (M1).
- **Trampas:** el ajuste del cierre entre sucursales sale con almacén de origen (el único que el origen conoce).
- Pruebas: `CierreRedPruebas` (11) y `ExtremoAExtremoRedPruebas` (2: AC-INV-12 y 13 con el arnés de dos sucursales).

## Consultas de traspasos para REP (IT-474, SPEC-REP-002 §5.2)

`IConsultasInventario` suma `TraspasosAsync`, `EnTransitoAsync` y `DiferenciasDeTraspasoAsync` (`ConsultasInventarioParaReportes.cs`; filtro `FiltroDeTraspasosParaReporte`). Alcance (empresa y sucursales) como dato. Traspasos y diferencias son del lado origen y solo entre sucursales (`sucursal_destino_id` no nulo); `Diferencia` = enviado − recibido (incluye dañado); `Faltante` = enviado − recibido − dañado; días en tránsito completos hasta `ahora`, nulos si está cerrado. En tránsito = líneas de `inv_traspaso_entrante` no cerrado (enviado − recibido − dañado, derivado) + `inv_saldo.en_transito` de traspasos entre almacenes. Diferencias: traspasos cerrados con `cerrado_en` en el periodo, con su ajuste; `CostoEnvio` solo con `ConCosto`. Sin rutas ni migraciones. Prueba: `ConsultasDeTraspasosParaReportesPruebas`.

## Sincronización con el central (IT-507, SPEC-SYN-002 §6 y §7.2)
- `Inventarios.Aplicacion/Sincronizacion`: `AplicadorDeEventosDeInventarios` (`IAplicadorDeEvento`, todos los tipos `inv.*`, versión 1; sin conversores porque no hay versión anterior), `ExportadorDeLineaBaseDeInventarios` (`IExportadorDeLineaBase`, módulo `inv`) y `TablasReplicadas` (lista cerrada de tablas y columnas). **Una tabla o columna nueva de INV se agrega ahí** o no llega al central.
- **Aplicar:** copia, no recalcula. El movimiento se inserta una vez (nunca UPDATE ni DELETE) y su secuencia la asigna el central; la existencia sube por delta solo al insertarlo; reservado y tránsito se vuelven a sumar de su origen; documentos y maestros solo avanzan de versión. Referencia que no ha llegado: `Falta`; de otra empresa o sucursal: `OtraEmpresa`. Claves: documento y productos (ordenan el saldo y el costo); el almacén no, salvo en sus propios eventos.
- **Entre sucursales** el central escribe las dos copias reutilizando `AplicarSolicitudRed`, `AplicarTraspasoEntrante`, `ReflejarRecepcion` y `AplicarTraspasoCerrado`. `inv.saldo.bajo_minimo` no escribe nada.

## Existencia en red por el flujo de cambios (IT-617, SPEC-SYN-002 §8.8)
- **Central:** al aplicar `inv.existencia.publicada`, `CambioDeExistenciaEnRed.RegistrarAsync` pide a `IRegistroDeCambios.DestinosAsync` las sucursales de la empresa con enlace no revocado, sin la de origen (orden de `sucursal_id`, que es el orden de bloqueo de `syn_cambio_contador`), y registra un cambio del mismo tipo y versión por destino, en la transacción de la aplicación. El cuerpo se reescribe solo con `sucursalId`, `fechaCorte` y `conceptos[{conceptoId, disponible}]` (sin costos ni campos extra). Cuerpo ilegible, disponible negativo o `sucursalId` distinta de la del sobre: `Error` (revisión) y ningún cambio.
- **Sucursal:** `AplicadorDeCambiosDeInventarios` (`IAplicadorDeCambio`, solo en `RegistrarServicios`) arma el sobre con la sucursal de ORIGEN del cuerpo y llama a `AplicarExistenciaRed.AplicarOmitiendoDesconocidosAsync`: un concepto que la sucursal no conoce se omite y se guardan los demás (D2; `AplicarAsync` sigue devolviendo `Falta`). Solo un corte más nuevo pisa al guardado.
- Fuera: carga inicial de una sucursal nueva (D3, ficha aparte) y saldo. Terceros: IT-668; traspasos: IT-686. Pruebas: `ExistenciaEnRedPorCambiosPruebas` (4).
- **D4, tamaño:** un cambio con 1,000 conceptos mide ~78 KB (200 por página ≈ 16 MB; 1,000 ≈ 78 MB). `GET /cambios` (SYN) corta la página por `BytesPorPaginaMaximo` (8 MiB, técnico): siempre al menos un cambio y `siguiente` con valor si quedó algo. La sucursal (`BajarCambios`) sigue `siguiente` y pide la página que sigue en la misma vuelta (IT-625, `PaginasDeCambiosPruebas`).
- **Trampa:** el aplicador de eventos del central ahora depende de `IRegistroDeCambios` (SYN); un anfitrión que cargue INV sin SYN no puede resolverlo.
- **Pendiente de conectar (fuera de INV):** `Anfitrion.Central` solo carga CORE y SYN. El exportador está registrado como clase, **no** como `IExportadorDeLineaBase`: hacerlo antes de que el central cargue CAT e INV (y exista la línea base de CAT, que debe cargarse antes que la de INV; hoy SYN ordena los módulos por nombre) rechazaría toda adopción.
- **Línea base:** bloques de 500 filas en orden de llaves foráneas; `ajuste_id` de traspaso y conteo en bloques de enlace al final. Cargar solo inserta lo que falta. No viajan `inv_verificacion`, `inv_existencia_red` ni `inv_existencia_publicada`.
- **Conciliación:** del día, lo que sale del libro (con `movimientos.<tipo>` y `cantidad.<tipo>`) y `saldoExistencia` = `inv_saldo` menos lo que el libro registró después del periodo (IT-836); de todo el historial, además filas por tabla y sumas de saldos.
- **Lo que los eventos de hoy no llevan:** cantidades capturadas de un conteo antes de cerrarlo. Los identificadores de las líneas de las copias de la otra sucursal los genera el central (salvo las de `inv_recepcion_red_linea`, que viajan).

## Traspasos y solicitudes por el flujo de cambios (IT-686, SPEC-SYN-002 §8.8)
- **Central:** `CambiosDeTraspasosEnRed.RegistrarAsync` envuelve el envío, la recepción y el cierre entre sucursales y las solicitudes de red: solo si la copia quedó `Aplicado`, registra un cambio del mismo tipo y versión para **una** sucursal: `enviado` y `cerrado` → destino; `recibido` → origen; `solicitud_red.registrada|cancelada` → origen; `.rechazada` → destino. Solo si está en `DestinosAsync` (enlace no revocado, D2: si no, la copia del central queda). Entre almacenes (`almacenOrigenId`) nunca.
- **Cuerpo:** el del evento más `sucursalEmisoraId` (quien lo publicó): envío, recepción y cierre no la traen y la sucursal la necesita como emisor del sobre. Lo demás va tal cual (incluye `costoEnvio`, RP-INV-07).
- **Sucursal:** `AplicadorDeCambiosDeInventarios` arma el sobre con `sucursalEmisoraId` (si falta o es la propia: `Error`) y llama a `AplicarSolicitudRed`, `AplicarTraspasoEntrante`, `ReflejarRecepcion` o `AplicarTraspasoCerrado` (idempotentes). Referencia faltante (concepto, solicitud, traspaso): `Falta`, el flujo se detiene y se reintenta (D1; también detiene existencia y terceros).
- Pruebas: `TraspasosPorCambiosPruebas` (3; A y B comparten la base: el evento pasa por el central en una transacción revertida y el cambio leído se aplica en la sucursal).

## Eventos completos de INV (IT-522, SPEC-SYN-002 §7.3 y §13.3)
Campos opcionales en versión 1 (§9.2): un cuerpo anterior sin ellos se sigue aplicando como antes.
- `inv.movimiento.registrado`: `reservaId`; `reservaTrasConsumo` `{cantidadConsumida, estado, version}` (el consumo, también el parcial, que no publica `inv.reserva.consumida`); `negativoPendiente` `{negativoId, cantidad, autorizacionId, estado, creadoEn, version}` o nulo; `negativosRegularizados` `[{negativoId, cantidadRegularizada, estado, regularizadoEn, version}]`. El aplicador los escribe solo al insertar el movimiento; reserva y negativos solo avanzan de versión; un negativo regularizado que el central no tiene es `Falta` antes de escribir.
- `inv.reserva.*`: `vigenteHasta` y `version` (leídas de la fila ya guardada). Con `version`, el central solo aplica una más nueva (con la hora fija, una `creada` repetida regresaba lo consumido).
- `inv.traspaso.recibido` (`CargaTraspasoRecibidoRed`): `almacenId` y, por línea, `recepcionLineaId` y `movimientoId`. El central inserta `inv_recepcion_red[_linea]` una vez por id (la línea del entrante, por producto) y fija `almacen_destino_id` del entrante.
- Pruebas: `SincronizacionPruebas` (reconstrucción con reserva consumida en parte, negativo regularizado en dos entradas y recepción de red) y el literal de `EventosRedPruebas`.
- Pruebas: `SincronizacionPruebas`.

## Línea base en el central (IT-524)
`ExportadorDeLineaBaseDeInventarios` ya se registra como `IExportadorDeLineaBase` (y como clase, para sus pruebas). El central carga INV con `InventariosModulo.RegistrarParaElCentral`: casos de uso, contratos, aplicador y línea base, SIN `TareasPeriodicasDeInventarios` (son de la sucursal). En la línea base INV va después de CAT (orden de registro).

## Eventos con filas en lotes (IT-876, DEC-318, Q-011)
- `EventosConFilasDeInventarios` lee las `filas` en la transacción del hecho. Si el evento entero pasa de 5,000 filas o 1 MiB: un conteo o un ajuste sale en lotes (`LotesDeInventarios.Partir`: principal con cabecera y primeras líneas, más un evento `…lote` por cada lote siguiente, hasta 1,500 líneas y unos 700 KiB cada uno; todos con `lote`, `lotes` y `lineasTotales`); los demás eventos siguen la omisión de DEC-318 (sin `filas`, marca `inv_evento`/`filas_omitidas`). Una línea que no cabe sola lanza `EventoExcedeElTopeException` (`inv.evento.filas_excede_el_tope`).
- Tipos nuevos en `DeclaracionInventarios.cs`: `inv.conteo.{cerrado,autorizado,cancelado}.lote` e `inv.ajuste.{solicitado,autorizado,rechazado}.lote`; los aplica `AplicadorDeEventosDeInventarios.LoteAsync` por identificador de línea: repetido no duplica, antes del principal espera (`Falta` del documento), de una versión anterior no cambia nada.
- Estado derivado: `LotesDeInventarios.EstadoAsync(sql, tipo, id, lineasTotales)` compara las líneas del central con `lineasTotales`; un documento `Pendiente` no se restaura. Límite: el central no guarda `lineasTotales` (sin migración), así que quien restaure debe tomarlo del evento principal; persistirlo es de una iteración con migración.
- Trampas: el principal lleva en su cuerpo solo las líneas de su lote (el cuerpo completo ya no cabía); los demás consumidores del tipo principal deben leer `lote`/`lotes`. Pruebas: `EventosDeInventariosEnLotesPruebas` (filtro `EnLotes`).
