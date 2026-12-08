# SYN (sincronización y dispositivos) — resumen

SPEC-SYN-001 y SPEC-SYN-002 §13. Servidor: `Sincronizacion.Api`, `.Aplicacion`, `.Dominio`, `.Contratos`, `.Infraestructura` (EF, solo dispositivos). La central existe solo simulada (`Anfitrion.Central`, DEC-138), con el enlace de SYN-01 (IT-406).

## Rutas (`/api/v1/syn`)
`GET|POST /dispositivos`, `GET /dispositivos/{id}`, `POST /dispositivos/{id}/codigo|suspender|reactivar|revocar` (permiso `syn.dispositivo.administrar`); `POST /activacion` y `POST /desafios` (sin sesión, con límite; ver «Límites»); `GET /estado`.

## Enlace con el central (IT-406, SPEC-SYN-002 §7.1 y §10)
- `Anfitrion.Central` migra los 14 módulos del producto (mismo ejecutor y números), carga servicios de CORE y SYN y mapea solo `GET /api/v1/salud` y `RutasDelEnlace` (`/api/v1/syn/enlace/alta|desafios|accesos`). La sucursal NO mapea estas rutas. Canal propio: `CanalDelCentral` (correlación y error uniforme), gzip en ambos sentidos. Migra con una sola cuenta (dos cuentas: pendiente del instalador del central).
- Central (`CasosDeUsoDelEnlace.cs`, SQL directo): `GenerarCodigoDeEnlace(SesionDelPortal, sucursalId, modo)`, `CambiarEstadoDelEnlace` (suspender, reactivar, revocar; bitácora `enlace` con el usuario), `DarDeAltaElEnlace`, `EmitirDesafioDeEnlace`, `EmitirAccesoDeEnlace`, `VerificarTokenDeEnlace` (para SYN-02). Las rutas del portal son de SYN-003.
- Alta: 422 uniforme `syn.enlace.alta_no_valida`; 5 fallos en 15 min por origen y por código (regla de PC). Cambio de equipo = código nuevo sobre enlace activo: sustituye la clave y borra los tokens. Token: 32 bytes, 1 h, ligado a la huella de la clave.
- Sucursal: `EnlazarSucursal` y comando `enlazar-central --url --codigo`. Solo `https://` (se rechaza antes de llamar); `ClienteDelCentral` sin ajuste de certificado; el manejador lo da `IManejadorDelCentral` (las pruebas lo sustituyen con TryAdd). Privada PKCS#8 en `Plataforma:Sincronizacion:ArchivoDeClaveDelEnlace` (por omisión `datos/enlace-central.key`, 600 en Linux); en la base solo la huella.
- Orden: candado de origen, después de código (alta) o de origen (desafío), fuera de la transacción; dentro, `FOR UPDATE` del código y del enlace.
- Contratos de §7.2 congelados en `Core.Contratos/Sincronizacion.cs` (solo firmas; nadie los implementa aún).

## Envío, recepción y latido (IT-411, SPEC-SYN-002 §7.1, §8.1, §8.2, §9.3)
- Central (`RecepcionDelCentral.cs`): `POST /api/v1/syn/enlace/eventos` y `/latido` con `Authorization: Bearer <token>` (`VerificarTokenDeEnlace`; 401 token, 403 suspendido/revocado). `RecibirEventos`: identidad de cada evento (403 `identidad_distinta` + alerta), época (409 `epoca`), hueco (409 `hueco` con `recibidoHasta`), repetidos por id y resumen (409 `secuencia_usada` + alerta), inserción y `recibido_hasta`. 413 si el cuerpo descomprimido pasa de `BytesPorLote`. El resumen lo calcula MySQL: `SHA2(CAST(JSON_OBJECT(...) AS CHAR))`, sobre el JSON ya normalizado. `RecibirLatido`: estado de la sucursal y desfase (marca + bitácora `desfase_reloj`).
- Alerta (SC-034 T-d): bitácora (`alerta_identidad`, `alerta_secuencia`) en transacción aparte, y `syn_estado_sucursal.alerta`.
- Sucursal (`EnvioAlCentral.cs`): `EnviarAlCentral` (candado `syn.envio`, uno por servidor; lote desde `recibido_hasta + 1` de la época, tope de eventos y bytes del cuerpo, sin partir operación; conducta ante cada código; `envio_detenido` para secuencia usada, época, identidad y versión), `EnviarLatido` (aparte; devuelve `suspendido` a `enlazado`), `ConsultarEstadoDelEnlace` (`/syn/estado`). Token en memoria (`EstadoDelEnvio`), firmado con la privada del archivo (`IAlmacenDeClaveDelEnlace.LeerAsync`). `TareaDeEnvio` despierta cada intervalo o con `SenalDeEnvio` (la bandeja avisa al confirmar). `Plataforma:Sincronizacion:Enlace` (`OpcionesDelEnlace`): intervalo 60 s, 500 eventos, 1 MB, desfase 120 s, espera máxima 60 s (pendiente de dato, D-411-1), `EnvioAutomatico`.
- Purga: además `secuencia <= purgable_hasta` del enlace vigente (0 sin enlace o sin respaldo del central).

## Aplicación en el central y cola de revisión (IT-419, SPEC-SYN-002 §8.3, §8.4)
- `AplicarPendientes` (`AplicacionEnElCentral.cs`): candado con nombre `syn.aplicacion` por sucursal (otra vuelta de la misma sucursal recibe `Ocupada`); en orden de secuencia, la unidad es la operación (`operacion_id`; sin él, el evento) en UNA transacción, en un alcance nuevo marcado `AplicacionEnCurso` (la bandeja de salida no escribe: sin eco). Cada evento: identidad del sobre contra `syn_sucursal_enlace` → conversores en cadena (`IConversorDeEvento`) → `IAplicadorDeEvento` de su tipo. Al final: `aplicado`, revisión cerrada y `aplicado_hasta` (mayor secuencia sin hueco de no aplicados ni descartados).
- Fallas: `Falta` → `enEspera` (se reintenta en cada vuelta; a las `HorasEnEspera` → `enRevision`/`esperaVencida`); `Error`, excepción del aplicador, sin aplicador o sin conversor → `enRevision`; `OtraEmpresa` (o sobre de otra empresa) → `enRevision` + alerta (bitácora `revision`/`alerta_identidad_ajena` y `syn_estado_sucursal.alerta`). Cancelación o falla de conexión: no se registra nada (D-419-4). Una operación posterior con una `Clave` común con una abierta queda `enEspera`/`detras` (no vence); las demás siguen.
- `TareaDeAplicacion`: solo la agrega `Anfitrion.Central` (`SincronizacionModulo.AgregarAplicacionDelCentral`); despierta cada `IntervaloSegundos` o con `SenalDeAplicacion` (la recepción avisa); sucursales en paralelo (`SucursalesEnParalelo`). Opciones `Plataforma:Sincronizacion:Aplicacion` (`OpcionesDeAplicacion`): 5 s, 4, 24 h, 200 operaciones por vuelta, `TiposInformativos` vacía (descartar siempre se rechaza: pendiente de dato), `AplicacionAutomatica`.
- Cola (`ColaDeRevision.cs`, rutas del portal en SYN-003): `ConsultarRevisiones(sesion, soloAbiertas)`, `ResolverRevision(sesion, id, reintentar|descartar, nota)`: nota obligatoria (≤ 500), empresa de la sesión (404), cerrada → 409, bitácora en la misma transacción; tras resolver corre una vuelta para lo que esperaba detrás.
- Sin aplicadores registrados (hoy, hasta V1A-VEN/POS/INV), todo lo recibido va a revisión `sinAplicador`: al llegar el aplicador, se reintenta desde la cola.
- Riesgo aceptado (D-419-2, pendiente para SYN-09): una operación que el envío partió por pasar sola el tope podría aplicarse antes de recibir su resto.

## Línea base «adoptar» y conciliación (IT-430, SPEC-SYN-002 §8.6 pasos 3 a 5, §8.10; ADR-017)
- Sucursal (`LineaBaseDeLaSucursal.cs`): `TomarLineaBase` abre una lectura consistente sobre la conexión de la operación (`SET TRANSACTION ISOLATION LEVEL REPEATABLE READ` + `START TRANSACTION WITH CONSISTENT SNAPSHOT`, sin tocar `Compartido`); el corte es `syn_bandeja_contador.ultima_secuencia` leída DENTRO de esa lectura; los `IExportadorDeLineaBase` deben leer por `IConexionOperacion` (única forma de ver la lectura). Guarda las partes como `preparada` (reanudar sube la misma instantánea); totales de «todo el historial» = `TotalesAsync(sucursal, DateOnly.MinValue, DateOnly.MaxValue)`. `SubirLineaBase` (abrir idempotente, `PUT` de las partes que faltan con resumen, cerrar; `BytesPorSegundo` sin tope por omisión: D-02 pendiente de dato) y `AbandonarLineaBase`. Aceptada: `recibido_hasta = corte` y lo ≤ corte queda `enviado`. Con una línea base `preparada`, `EnviarAlCentral` espera (`EnEspera`). `TomarLineaBase` no aplica con envíos previos (`recibido_hasta > 0`) ni sin exportadores.
- Central (`LineaBaseEnElCentral.cs`): las partes se guardan sin cargar; `CerrarAsync` (candado `syn.aplicacion` fuera; dentro `syn_estado_sucursal` FOR UPDATE → `syn_linea_base` FOR UPDATE → módulos) carga y compara en UNA transacción: si no cuadra o falta un exportador se revierte todo y la línea base queda `rechazada`. Aceptada: `recibido_hasta = aplicado_hasta = corte`.
- Conciliación (`ConciliacionDiaria.cs`): `ConciliarDelDia` (sucursal; día local cerrado por `IZonaDeLaSucursal`; no concilia con eventos sin enviar ni con línea base sin resolver) y `RecibirConciliacion` (central; pendientes = eventos sin aplicar ni descartar). `TareaDeLineaBaseYConciliacion`: línea base automática APAGADA por omisión; conciliación automática, desde `HoraDeConciliacion` (02:00, técnico).
- Rutas del central: `/linea-base`, `/linea-base/{id}/partes/{n}` (PUT, hasta 64 MB descomprimido), `/linea-base/{id}/cerrar`, `/conciliaciones`. Tablas: `syn/0014` (`syn_linea_base`, `syn_linea_base_parte`, `syn_conciliacion`).
- Trampas: sin rutas ni permisos nuevos en la sucursal; un enlace `adoptar` sin línea base preparada sigue enviando desde la secuencia 1 (cerrar esa puerta es de SYN-05 / portal); `IClienteDelCentral.LlamarAsync(…, metodo, …)` tiene implementación por omisión que lanza (los falsos de prueba no lo necesitan); el módulo de prueba es `Central/ExportadorDePrueba.cs` (`prueba_venta`).

## Contratos
Ofrece `IEventos` (la bandeja de salida) y el verificador de dispositivo. `IEventos.PublicarAsync` NO devuelve la secuencia: ningún módulo la usa.

## Tablas (`database/migrations/syn`, 0001 a 0014)
`syn_tipo_dispositivo[_modulo]`, `syn_dispositivo`, `syn_codigo_activacion`, `syn_intento_activacion`, `syn_desafio`, `syn_bandeja_contador` (una fila por sucursal), `syn_bandeja_salida` (`secuencia`, `operacion_id`, `estado`, `enviado_en`, `epoca`). Enlace (0011): `syn_enlace` (sucursal); `syn_sucursal_enlace`, `syn_codigo_enlace`, `syn_intento_enlace`, `syn_desafio_enlace`, `syn_token_enlace` (central; secretos solo como resumen). 0012: `syn_bandeja_entrada`, `syn_estado_sucursal` (central) y en `syn_enlace` `aplicado_hasta`, `desfase_segundos`, `envio_detenido`, `fallos_seguidos`, `reintentar_en`. 0013: `syn_revision` y `syn_revision_clave` (central).

## Bandeja de salida (`BandejaDeSalida.cs`)
- `PublicarAsync` valida y acumula en memoria; el evento se escribe AL FINAL, antes de confirmar, con todos los de la operación juntos y el mismo `operacion_id`. Operación revertida: ningún evento ni hueco en la secuencia.
- `operacion_id` sale de `IGeneradorIdentificador` (no de `Guid.CreateVersion7()`), el mismo en toda la transacción.
- Se reserva con un `UPDATE` del contador de la sucursal (nunca `MAX(secuencia)`: la purga lo haría retroceder). Es el ÚLTIMO bloqueo de toda operación (SPEC-SYN-002 §13.1).
- Purga: solo lo ya enviado, contado desde `enviado_en` (DEC-139, sustituye a DEC-096); sin central no se purga.
- Reintento: `Compartido/Datos/ReintentoDeOperacion` repite la operación completa ante 1213 y 1205 (también envueltos por EF), tope 3, solo con clave de idempotencia; un 409 reintentable nunca se guarda bajo la clave.

## Límites (DEC-094, DEC-212)
- Cifra única: 5 en 15 minutos y 15 de espera (`ReglasDeActivacion`, `EsperaPorIntentos`).
- Activación: fallos por origen y por código (resumen). Respuesta: el 422 uniforme. Se purgan los de más de 30 minutos (ventana más espera) en cada intento.
- Desafíos: por origen cuentan los emitidos sin contestar con firma válida (`syn_desafio.origen`, que queda nulo al contestarse). Respuesta: 429, nunca 403 (la aplicación cerraría la sesión). Además, 20 vivos por PC.
- El origen es `Connection.RemoteIpAddress`: si algún día hay un proxy delante, todas las PC compartirían cupo.

## Orden de bloqueos
Activación y desafíos toman, ANTES de la transacción, candados con nombre (`GET_LOCK`, `CandadoPorClave`) y los sueltan después de confirmar (IT-157): activación, primero origen y después código; desafíos, origen. Con la lectura confirmada, un bloqueo dentro de la transacción no bastaba sin una fila por origen.
Existencias y costo (INV), crédito, folio y, por último, el contador de la bandeja. Central: la fila de `syn_estado_sucursal` (FOR UPDATE) serializa los lotes de una sucursal; se crea antes, en transacción propia. Aplicación: candado `syn.aplicacion` de la sucursal (fuera) → `syn_estado_sucursal` → eventos de la operación → filas del módulo → `syn_revision`. Una operación que toma el contador antes que el folio se interbloquea (reproducido el 2026-12-02).

## Trampas
- Pruebas del enlace: `Pruebas/Integracion/Sincronizacion/Central/EscenarioCentral.cs` (central en TestServer, base propia, `RedSimulada`: cortar, perder la respuesta, retrasar). En TestServer el origen es siempre `desconocido`: todas las peticiones comparten el límite.
- Las pruebas de bloqueos usan `SET SESSION innodb_lock_wait_timeout`, nunca `SET GLOBAL` (MySQL compartido), y la secuencia/`MAX` se prueba purgando la más alta.
- Aplicación: `Central/ModuloDeAplicacionDePrueba.cs` (aplicadores y conversores solo de pruebas, tablas `prueba_*` que crea la prueba) y `ArnesDeAplicacion.cs`; `EscenarioCentral` apaga la tarea (`AplicacionAutomatica=false`) y las pruebas llaman `AplicarAsync`.
- `Pruebas/Integracion/Sincronizacion/ModuloDeMostradorDePrueba.cs` es un módulo solo de pruebas que imita a VEN; sus datos son ficticios.
- Los cuerpos de INV y TER se completaron sin subir la versión del evento (aún no hay sucursal en producción); después de la primera instalación real, todo cambio sube de versión.

## Puerto de PC para otros módulos (IT-059, DEC-164)
`ConsultaDeDispositivos` también implementa `IDispositivoDeLaSucursal` (CORE): verdadero solo si la PC existe, está activa y es de la empresa y la sucursal pedidas. Lo usa POS al asignar PC a una caja.
