# SPEC-INV-003 — Traspasos entre sucursales y existencia en red

| | |
|---|---|
| Módulo | INV |
| Entrega | V1 (bloque V1-d) |
| Estado | **Aprobada (DEC-239)** el 2026-12-06 por el dueño del producto, con las recomendaciones de las dudas DN-I-01 a DN-I-12 (§12). Lo marcado «pendiente de dato» lo fija el negocio y no se inventa |
| Depende de | SPEC-INV-001 y SPEC-INV-002 (traspaso entre almacenes, sin cambiarlo), SPEC-SYN-002 (sobre, idempotencia, flujo de cambios), SPEC-SYN-003 (existencia en red en el portal), SPEC-CORE-002 (autorizaciones, folios) |
| Decisiones | BR-INV-001, 002, 004, 006, 007, 008; BR-SYN-004 y 005; BR-AUT-006; BR-COM-001 (bodega central, fuera de este borrador); DEC-004 (nada de replicación de tablas) |

## 1. Objetivo

Que una sucursal pueda pedir mercancía a otra de la misma empresa y recibirla con la salida y la entrada ligadas a un mismo traspaso, y que el vendedor sepa qué hay en las demás sucursales, con la antigüedad del dato a la vista.

## 2. Alcance

Incluye: solicitud entre sucursales; traspaso con origen en una sucursal y destino en otra; recepción total, parcial y con diferencia en el destino; existencia en red (copia de lectura con fecha) en la sucursal y en el portal; eventos y contratos para ello.

No incluye: traspaso entre almacenes de una misma sucursal (SPEC-INV-002, sin cambios); traspaso entre empresas (DN-I-01); bodega central y compra centralizada (FR-COM-011, BR-COM-001; spec propia); transporte, fletes y rutas; apartar piezas en otra sucursal (la existencia en red es informativa, SPEC-SYN-003 §7.4); venta desde una sucursal con mercancía de otra; modo sin servidor (V2, BR-SYN-006); pantallas del portal (SYN-003).

## 3. Requisitos, reglas e historias

| Tipo | Identificadores |
|---|---|
| Requisitos | FR-INV-013 (entre sucursales), FR-INV-016; FR-VEN-006 y FR-COM-009 (consumen, no cambian) |
| Reglas | BR-INV-001, 002, 003, 004, 006, 007, 008; BR-SYN-004, 005; BR-AUT-006; BR-CORE-003, 004 |
| Reglas del traspaso | RP-INV-01 a 07 (§7) |
| Historias | US-INV-020 (traspaso entre sucursales) y US-INV-021 (existencia de otras sucursales). No define historias nuevas |
| Casos de uso | UC-INV-05 (variante entre sucursales) |
| Criterios de aceptación | AC-INV-12 a AC-INV-14 (§10; AC-INV-09 a 11 ya existen con otro texto) |

## 4. Entidades y modelo de datos

Principio (BR-SYN-005): cada documento es de la sucursal que lo hizo. El traspaso viaja entre sucursales **solo como eventos por el central**; ninguna sucursal escribe en la base de otra.

| Tabla | Dueño | Qué es |
|---|---|---|
| `inv_traspaso`, `inv_traspaso_linea` (existentes) | Origen | Agregan `sucursal_destino_id` (nulo = traspaso entre almacenes, como hoy) y `almacen_destino_id` pasa a nulo cuando hay `sucursal_destino_id` (T1) |
| `inv_solicitud_red`, `inv_solicitud_red_linea` (nuevas) | Destino | Lo que el destino pide: `folio` (serie `inv.solicitud_red`), `sucursal_origen_id`, `almacen_destino_id`, `estado` (`solicitada`, `atendida`, `rechazada`, `cancelada`), `traspaso_id` (opaco, nulo), `motivo`; líneas con `concepto_id`, `cantidad` |
| `inv_traspaso_entrante` (nueva) | Origen; copia de solo lectura en el destino | Cabecera y líneas del traspaso tal como llegó por evento: folio de origen, líneas, `cantidad_enviada`, `costo_envio`, estado |
| `inv_recepcion_red`, `inv_recepcion_red_linea` (nuevas) | Destino | Cada recepción: `traspaso_entrante_id`, `almacen_id`, líneas con `cantidad_recibida` y `cantidad_danada`; produce las `entrada_traspaso` |
| `inv_existencia_red` (nueva) | Copia en la sucursal; la dueña de cada dato es la sucursal que lo informa | `sucursal_origen_id`, `concepto_id`, `disponible`, `fecha_corte`, `recibido_en`. Única `(sucursal_origen_id, concepto_id)`. **Sin costos** |

Convenciones de `modelo-fisico.md` (id, empresa, sucursal, version, auditoría). Las tablas nuevas tienen su prefijo `inv_` y ninguna otra la lee (regla dura 3). Qué es «disponible» publicado: existencia − reservado, **sin** lo que está en tránsito hacia esa sucursal (BR-INV-007).

## 5. Contratos

Convenciones: las de SPEC-INV-002 §5.1 (listas paginadas, `version`, `Idempotency-Key`, identificador de documento UUID v7 de la terminal y 409 `*.ya_registrado`, sin `DELETE`, aislamiento por sesión, costos solo con `cat.costo.consultar`).

### 5.1 Solicitud, envío y recepción

| Operación | Ruta | Permiso |
|---|---|---|
| Solicitar (la hace el destino) | `POST /inv/solicitudes-red` `{ solicitudId?, sucursalOrigenId, almacenDestinoId, motivo?, lineas: [ { conceptoId, cantidad } ] }` → 201 con folio | `inv.traspaso.solicitar` |
| Ver solicitudes enviadas o recibidas | `GET /inv/solicitudes-red?estado&direccion=enviadas\|recibidas&desde&hasta` | cualquiera de los tres permisos de traspaso |
| Cancelar (destino) / rechazar (origen) | `POST /inv/solicitudes-red/{id}/cancelar`, `/rechazar` `{ motivo, version }` | `.solicitar` / `.autorizar` |
| Crear el traspaso (origen) | `POST /inv/traspasos` con `sucursalDestinoId`, `solicitudId?` y `lineas`; o desde una solicitud recibida | `inv.traspaso.solicitar` |
| Autorizar, enviar, cerrar | Las de SPEC-INV-002 §5.1, con las diferencias de §6 | `.autorizar` |
| Traspasos por recibir | `GET /inv/traspasos-entrantes?estado` | `inv.traspaso.recibir` |
| Recibir (destino) | `POST /inv/traspasos-entrantes/{id}/recibir` `{ recepcionId?, lineas: [ { lineaId, cantidadRecibida, cantidadDanada? } ], version }` | `inv.traspaso.recibir` |

- `sucursalDestinoId` y `sucursalOrigenId` son **el otro extremo del documento, no el alcance**: la sucursal propia sale siempre de la sesión (BR-CORE-002). Se validan contra las sucursales activas de la **misma empresa** que da CORE; otra empresa, inactiva o la propia: 422 `inv.traspaso.sucursal_no_valida` (T2).
- **Origen y estados:** los de `procesos-inventario.md` §4, con la misma lista unificada. `recibidoParcial` y `recibido` en el origen son un **reflejo** del evento de recepción del destino, no una acción del origen.
- **Enviar** (origen): como SPEC-INV-002, una `salida_traspaso` por línea con `costoEnvio` = costo promedio vigente del origen, y publica `inv.traspaso.enviado` con cabecera, líneas y costo (regla del evento completo, SYN-002 §7.3). No suma `en_transito` local: el destino aún no lo conoce.
- **Recibir** (destino): una `entrada_traspaso` por línea, por lo recibido en buen estado, **al `costoEnvio` del origen** (RP-INV-03), resta de `en_transito` y publica `inv.traspaso.recibido`. Se puede recibir varias veces.
- **Errores propios:** 422 `inv.traspaso.sucursal_no_valida`; 422 `inv.traspaso.cantidad_mayor_disponible` (el origen; sin excepción de negativo, BR-INV-006); 422 `inv.traspaso.recibido_mayor_enviado`; 409 `inv.traspaso.transicion_invalida`; 409 `inv.traspaso.ya_registrado` y `inv.recepcion.ya_registrada`; 409 `inv.traspaso.aun_no_llega` (el destino pide recibir algo que el central no le ha entregado, §8); 404 `core.no_existe` para lo de otra sucursal o empresa.

### 5.2 Eventos (misma transacción; nombres propuestos, T3)

| Evento | Lo publica | Lleva | Quién lo consume |
|---|---|---|---|
| `inv.solicitud_red.registrada`, `.cancelada`, `.rechazada` | Destino / origen | Documento y líneas, estado, quién, cuándo, motivo | La otra sucursal, por el flujo de cambios |
| `inv.traspaso.enviado` (extendido) | Origen | Cabecera, `sucursalDestinoId`, líneas con `cantidadEnviada` y `costoEnvio`, `solicitudId` | Destino (crea `inv_traspaso_entrante` y suma `en_transito`) |
| `inv.traspaso.recibido` (extendido) | Destino | Recepción y líneas | Origen (refleja estado y diferencia) |
| `inv.traspaso.cerrado` | Origen | Estado final, diferencia, `ajusteId` | Destino |
| `inv.existencia.publicada` | Cada sucursal | Por concepto cambiado: `disponible` y `fechaCorte`. **Sin costos** | Central, y de él a las demás sucursales |

Cada evento lleva su `operacion_id`, `version` e identificador global (BR-SYN-004): recibirlo dos veces no duplica. Hoy `inv.traspaso.enviado`, `.recibido` y `.cerrado` no llevan lo anterior (SYN-002 §13.3): se amplían junto con esta spec (enmienda propuesta en SC-032).

### 5.3 Existencia en red (FR-INV-016)

- **`GET /inv/existencia-red?conceptoId&q&sucursalId`** (`inv.existencia.consultar`) →
  `{ conceptoId, codigo, nombre, sucursales: [ { sucursalId, nombre, hayExistencia, disponible?, fechaCorte, antiguedadMin, estadoDato } ] }`. **DN-I-07 (C):** `hayExistencia` va siempre; `disponible` (cantidad exacta) solo a gerente y almacén. Qué permiso lo distingue es pendiente de dato: hoy `inv.existencia.consultar` lo tienen todos los roles y no se inventa otro (§9). `estadoDato`: `vigente` o `atrasado` según un umbral parametrizado (`inv.red.minutos_atraso`, **pendiente de dato**, DN-I-06; sin valor, el estado es siempre `vigente` y la fecha se muestra igual). **No** devuelve costos ni la existencia de la propia sucursal (esa es `/inv/saldos`).
- **Tiempo de entrega y sucursal más cercana:** se muestran solo si el negocio dio el dato por par de sucursales (pendiente de dato, DN-I-08; SPEC-SYN-003 §7.4, BR-AUT-006). Sin dato, el campo se omite; no se calcula ni se promete.
- Sin existencia en toda la red: el contrato dice `disponibleEnRed: false` y la ficha deriva a cotización (BR-AUT-006); INV no promete precio ni fecha.
- **Contrato en proceso (solo lectura):** `Inventarios.Contratos.IExistenciaEnRed.Consultar(conceptoIds)`, para la ficha de AUT y el faltante de VEN. Ninguno de ellos lee las tablas de INV (T4: confirmar que AUT y VEN ya pueden depender de INV por contrato).
- **Contrato que implementa INV para el flujo de cambios:** `IAplicadorDeCambioCentral` de SYN-002 sobre `inv_existencia_red` y `inv_traspaso_entrante`. INV no conoce a SYN.

## 6. Flujos

1. **Destino solicita:** crea la solicitud; su evento sube al central y baja al origen.
2. **Origen decide:** rechaza o crea el traspaso (con `solicitudId`); autoriza según su límite por rol (BR-CORE-004); autorizar **no reserva** (RP-INV-01, como SPEC-INV-002 T6).
3. **Origen envía:** salida y evento, una transacción; la mercancía sale con su folio y su impresión.
4. **Central relaya** al destino por el flujo de cambios. El destino ve el traspaso en «por recibir» con `en_transito` sumado.
5. **Destino recibe:** cuenta lo físico; recepción total, parcial o con daño; entrada al costo de envío; evento de regreso.
6. **Origen refleja** `recibidoParcial` o `recibido`; **cierra**. Con diferencia, `motivo` obligatorio y se crea un ajuste `solicitado` (DN-I-04, A: el destino registra la diferencia y el origen autoriza el ajuste; el reparto de responsabilidad es política del negocio). Nada se edita: una diferencia se compensa con un movimiento nuevo (BR-INV-001).
7. **Cancelación tras enviar:** no existe. Si la mercancía no llega o se devuelve, se registra como diferencia o como un traspaso de regreso, que es otro documento.

## 7. Validaciones y reglas propuestas

| Regla | Texto | Respuesta |
|---|---|---|
| RP-INV-01 | Autorizar no aparta existencia; solo enviar saca (BR-INV-004) | — |
| RP-INV-02 | Origen y destino son sucursales distintas de la misma empresa | 422 `inv.traspaso.sucursal_no_valida` |
| RP-INV-03 | La entrada en el destino usa el costo con que salió; el costo promedio del destino se recalcula con él (BR-INV-008). Un cambio posterior del costo del origen no cambia lo ya enviado | — |
| RP-INV-04 | Lo enviado no excede el disponible del origen; no hay excepción de negativo en un traspaso | 422 `inv.traspaso.cantidad_mayor_disponible` |
| RP-INV-05 | Lo recibido más lo dañado no excede lo enviado, acumulado | 422 `inv.traspaso.recibido_mayor_enviado` |
| RP-INV-06 | El tránsito no es disponible en el destino hasta recibir (BR-INV-007) | — |
| RP-INV-07 | Los costos viajan solo en los eventos del traspaso entre sucursales de la misma empresa; la existencia en red nunca los lleva | — |

## 8. Excepciones y recuperación

| Situación | Tratamiento |
|---|---|
| Petición repetida (reintento de la terminal) | Mismo `Idempotency-Key` y cuerpo: misma respuesta. Identificador ya existente con otra clave: 409 `*.ya_registrado`, sin folio, movimiento ni evento nuevos (precisión H2 de SPEC-INV-002) |
| Sin internet al enviar | El origen **sí puede enviar**: la salida es local y el evento queda en la bandeja de salida. El destino no lo sabrá hasta que haya central |
| Mercancía llega antes que el evento | El destino no puede recibir lo que no conoce: 409 `inv.traspaso.aun_no_llega`. La pantalla muestra el folio de origen y «sin sincronizar». Sin recepción a ciegas en V1 (DN-I-05, A); se reabre si el negocio opera con internet inestable |
| Evento de recepción llega dos veces o fuera de orden | Se reconoce por su identificador global y por `version`; no duplica la entrada |
| Falla a mitad de enviar o recibir | Una sola transacción por documento: o todo o nada (NFR-INT-01) |
| Daño o faltante | Diferencia en la línea; ajuste por autorizar al cerrar; no hay movimiento oculto |
| Dato de existencia en red viejo | Se muestra con su fecha y `estadoDato: atrasado`; nunca se oculta la antigüedad |
| Sucursal sin enlace con el central o suspendida | No emite ni recibe traspasos; los abiertos siguen en `en_transito` hasta reanudar. Procesos abiertos impiden deshabilitar INV (SPEC-CORE-002 §6) |
| Recuperación de un respaldo del origen | Los traspasos enviados que la copia no conoce se reconcilian con el central (SYN-002 §8.9) |

## 9. Seguridad

- Permisos de SPEC-INV-002 (`inv.traspaso.solicitar`, `.autorizar`, `.recibir`) y `inv.existencia.consultar`; sin permisos nuevos propuestos. Cantidades exactas de otras sucursales (DN-I-07, C): gerente y almacén; mostrador solo «hay / no hay». El permiso que lo separa queda pendiente de dato y de `permisos.md`; hasta entonces el contrato omite `disponible` salvo para esos dos roles.
- Todo paso del traspaso en bitácora (usuario, valores, `autorizacionId`); autorización con límite por rol (BR-CORE-004; el límite es pendiente de dato, DN-I-11: sin límite capturado, todo traspaso pide autorización).
- Empresa y sucursal propias siempre de la sesión; el otro extremo, validado contra CORE. Un usuario de una sucursal no consulta ni recibe un traspaso que no es suyo (404).
- Los eventos no llevan secretos; los costos solo se muestran con `cat.costo.consultar`.

## 10. Pruebas

| Nivel | Casos |
|---|---|
| Integración (obligatoria; compleja) | Traspaso completo entre dos sucursales con central simulado; recepción parcial en dos entregas; daño y cierre con ajuste; en tránsito no cuenta como disponible; costo de entrada = costo de envío; idempotencia de cada paso; evento recibido dos veces |
| Concurrencia | Dos envíos del mismo traspaso; envío contra una venta que agota el disponible (gana una, la otra 422) |
| Aislamiento | Otra empresa y otra sucursal responden 404; traspaso entre empresas rechazado |
| Contrato | Literales propios para cada error y evento (L4); `inv_existencia_red` sin columnas de costo |
| Existencia en red | Dato con antigüedad; sin dato de entrega no se muestra tiempo; sin existencia en la red, `disponibleEnRed: false` |
| Aceptación | **AC-INV-12** traspaso entre sucursales extremo a extremo; **AC-INV-13** el saldo del origen más el tránsito más el saldo del destino se conserva; **AC-INV-14** la existencia en red muestra la fecha de cada sucursal |
| Volumen | 200,000 conceptos por 5 sucursales en `inv_existencia_red`; consulta por código bajo el umbral de búsqueda de SPEC-AUT-001 |

Mutaciones que deben morir: enviar sin descontar el origen; sumar el tránsito al disponible; recibir más de lo enviado; usar el costo vigente del destino en vez del envío; duplicar la entrada con el evento repetido; aceptar `sucursalOrigenId` como alcance.

## 11. Plan técnico

| Elemento | Detalle |
|---|---|
| Entidades | `SolicitudRed`, `TraspasoEntrante`, `RecepcionRed`, `ExistenciaRed`; `Traspaso` gana destino de sucursal |
| Casos de uso | `SolicitarEnRed`, `AtenderSolicitud`, `EnviarTraspasoRed`, `AplicarTraspasoEntrante`, `RecibirTraspasoRed`, `ReflejarRecepcion`, `PublicarExistencia`, `AplicarExistenciaRed`, `ConsultarExistenciaRed` |
| Rutas (DEC-067) | grupos `SolicitudesRed`, `TraspasosEntrantes`, `ExistenciaRed`; las de traspaso existentes se amplían |
| Eventos | §5.2 |
| Migraciones | Carpeta `inv/`, siguiente número libre al integrar; ninguna integrada se edita |
| Archivos de otros módulos | `Core.Contratos` (contrato del aplicador de cambios) y SYN (flujo de cambios para traspaso y existencia): **reservas de otro dueño, se piden al coordinador**. VEN y AUT consumen `IExistenciaEnRed` en una iteración propia |
| Orden | 1) contrato y eventos congelados con SYN (L5); 2) existencia en red (solo lectura, bajo riesgo); 3) solicitud; 4) traspaso y recepción; 5) cierre con diferencia; 6) pantallas |

Clasificación: **compleja** (inventario, concurrencia, sincronización, costo). Revisión con segunda pasada Opus (DEC-170, inventario). Una sola iteración por vez en `Modulos/Inventarios` (regla de exclusividad).

## 12. Preguntas abiertas

Dudas de negocio resueltas por DEC-239 con la recomendación de cada una: DN-I-01 solo misma empresa; DN-I-02 solicitud opcional (`solicitudId` nulo); DN-I-03 autorizar no aparta; DN-I-04 el destino registra y el origen autoriza el ajuste; DN-I-05 sin recepción a ciegas; DN-I-07 cantidad por rol; DN-I-09 el flete no suma al costo del destino en V1; DN-I-10 los códigos solo locales «por revisar» no se traspasan hasta que el central los adopte.

**Pendiente de dato (sin valor inventado):** `inv.red.minutos_atraso` (DN-I-06); tiempo entre cada par de sucursales y sucursal más cercana (DN-I-08); límite de autorización por rol (DN-I-11); si hay más de un almacén por sucursal en el cliente de validación (DN-I-12, no cambia esta especificación).

Dudas técnicas (T1 a T5). T2 y T3 se resuelven con las enmiendas propuestas en SC-032, que no edita SPEC-SYN-002:

- **T1.** ¿Una sola tabla `inv_traspaso` con destino de sucursal o tabla aparte? Se propone la primera para reutilizar estados y reportes.
- **T2.** `sucursalDestinoId` en el cuerpo roza la regla «ninguna ruta acepta `sucursalId`»: es el otro extremo, no el alcance. Enmienda propuesta en SC-032 (excepción documentada a la regla de SPEC-INV-002 §5.1).
- **T3.** Nombres definitivos de eventos; el flujo de cambios de SYN-002 §8.8 lista «los eventos del origen, para el destino» pero no el regreso destino → origen: **enmienda a SYN-002, propuesta en SC-032**.
- **T4.** Verificado: `arquitectura-modular.md` ya declara AUT → INV y VEN → INV opcionales por contrato (filas de la matriz de dependencias); `IExistenciaEnRed` amplía el contrato ya declarado. Redacción en SC-032.
- **T5.** Frecuencia y tamaño del evento `inv.existencia.publicada` (por cambio, por lote o por intervalo); medir con volumen realista.

## 13. Aprobación

| Aprobador | Fecha | Decisión |
|---|---|---|
| Dueño del producto | 2026-12-06 | Aprobada, DEC-239 |
