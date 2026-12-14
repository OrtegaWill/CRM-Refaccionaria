# CORE — resumen (roles de origen, IT-053)

- **Roles semilla:** `core/0003` crea «Administrador de empresa»; `core/0012` crea ocho más (Gerente de sucursal, Supervisor, Vendedor, Cajero, Almacenista, Comprador, Administrativo, Dirección (consulta)). Sin empresa, identificador fijo, solo el rol.
- **Qué concede cada uno:** lo declara cada módulo en `PermisoDeclarado.RolesSemilla` (`Declaracion*.cs`); `RegistroDePermisos` lo registra al arrancar, solo sobre roles `es_semilla = 1` y sin repetir. Un rol de empresa con el mismo nombre no se toca.
- **Límite de origen:** la entrada `"Rol=0"` concede con límite 0 (matriz «L» sin cifra); sin `=` el permiso va sin tope. Solo valido en permisos con `AdmiteLimite`.
- **Un rol semilla no se edita ni se asigna:** se copia a la empresa (`POST /core/roles/{id}/copiar`) y se asigna la copia (DEC-080).
- **Prueba de la matriz:** `Pruebas/Arquitectura/RolesDeOrigenPruebas.cs` lee `permisos.md`.
- **Trampas:** hay varios roles semilla; toda consulta `WHERE es_semilla = 1` debe filtrar por nombre.
- **Forma que recibe el fondo (`IFormasDePago.ClaveDeEfectivoAsync`, IT-062):** la de efectivo **activa** de clave menor. Con **dos activas**, el fondo, las entradas, las salidas y los retiros van solo a la de clave menor; la otra suma únicamente sus pagos. Si no queda ninguna activa, la inactiva de clave menor, para que el dinero de un turno abierto no desaparezca. Cambiar cuál está activa con un turno abierto mueve el fondo de renglón en el esperado (los cortes ya guardados no cambian).
- **Archivos para otros módulos:** `IArchivosVinculados.ObtenerAsync` (K12, IT-087) devuelve, de los identificadores pedidos, los vinculados a esa entidad y de la empresa de la sesión (y de su sucursal, salvo entidad declarada `Empresa`, DEC-212), con `Resumen` (SHA-256 en hexadecimal, minúsculas). No comprueba permiso ni existencia de la entidad: lo hace quien llama. `IArchivosGenerados` guarda sin vínculo, así que sus archivos nunca salen por aquí.
- **Alcance del archivo (DEC-212, N-11, IT-287):** cada `IEntidadConArchivos` declara `Alcance` (`Empresa` o `Sucursal`, sin valor por omisión). `GET /core/archivos` y `/{id}` filtran siempre por empresa y por sucursal solo si la entidad es de sucursal; un vínculo a una entidad no declarada cuenta como de sucursal. `core_archivo.sucursal_id` sigue guardando quien lo subió. `IArchivosVinculados` (K12, IT-292) aplica la misma regla; `Sucursal` es el valor 0 del enum.

## Verificación tras migrar o restaurar (IT-127)

El comando `verificar-datos` pide a este módulo, por `IVerificacionDeDatos` (solo lectura): huérfanas entre tablas `core_` y series de folios que retrocedieron; ofrece `ISeriesParaVerificacion` a los demás. Mientras haya módulos sin verificación, el comando termina con «Resultado: PASA (parcial: hay módulos sin revisar).» y código 0 (D-31); los guiones del instalador buscan «Resultado: PASA». Una tabla o relación nueva se agrega a su lista.

## Fallas de tareas programadas (IT-147)

`GET /core/respaldos/estado` (`core.respaldo.consultar`) trae además `tareasFallidas` (`tarea`, `falloEn`, `detalle`): las tareas cuya última ejecución en `core_tarea_ejecucion` falló, sin contar `respaldo`. La tabla es de la instalación (sin empresa). **Trampa:** solo se ve lo que corre por `ITareasProgramadas`; una `OperationCanceledException` se propaga solo si la pidió el token del llamador.

## Vigencia del certificado del servidor (IT-268, N-04)

`GET /core/respaldos/estado` trae `certificado` (`venceEn`, `diasRestantes`, `semaforo`), nulo sin certificado propio: rojo vencido, amarillo con 30 días o menos (DEC-214), verde en otro caso; no cambia el semáforo del respaldo. La fecha la da el anfitrión por `IVigenciaDelCertificado` (Compartido), registrada en `ServidorWeb.ConfigurarHttps`. **Trampa:** se lee al arrancar; tras renovar, vale al reiniciar el servicio (el instalador lo reinicia).

## Parámetros de nivel organización (D-20, IT-202)

Poner, cambiar o quitar un valor de nivel `organizacion` exige `core.parametro.editar` concedido por una asignación de **alcance de organización** (403 `core.permiso.denegado`). La aplicación no concede ese alcance (DEC-080, DEC-099, DEC-207): el nivel queda cerrado y los valores guardados siguen rigiendo. En pruebas se siembra la asignación por SQL.

## Excluidos de una autorización (R1, BR-CORE-011, IT-202)

`PeticionDeAutorizacion.Excluidos` (`ExclusionDeAutorizador`) dice quién, además de quien pide, no puede aprobar: con `SalvoAutoautorizacion` rige el parámetro y la solicitud queda marcada; sin él, nunca. Se guarda en `core_autorizacion.excluidos` (core/0015), no sale por la API ni en eventos, la lista la oculta al excluido que no podría aprobar y rechazar no cambia. **Trampa:** las solicitudes anteriores a la migración tienen `excluidos` nulo; INV conserva su comprobación posterior como respaldo.

## Costos en la bitácora (IT-158, DEC-195; revisado en IT-233)

`GET /core/bitacora` (única ruta de lectura; no hay detalle ni exportación; los reservados se abren con el permiso en la sucursal de cada registro, y en los registros sin sucursal con la de la sesión) entrega `"[oculto]"` en los campos que cada módulo declara con un `CamposReservadosDeBitacora(permiso, campos)` registrado como singleton, en cualquier nivel y sin distinguir mayúsculas. CORE no nombra permisos ajenos. La protección es por nombre de campo: todo costo nuevo que se anote en la bitácora lo declara su módulo. Hoy solo CAT (`costoReferencia`); INV, COM y VEN no anotan costos.

## Alcance de la bitácora entre sucursales (DEC-220, IT-357)

Solo salen las sucursales de la empresa (también las de baja) donde la persona tiene `core.bitacora.consultar`, más las entradas sin sucursal. **Trampa:** ese permiso exige alcance de empresa (DEC-099), así que hoy quien lo tiene ve todas; el filtro solo se nota si esa exigencia cambia (las pruebas la sustituyen). No uses `IAlcanceDeConsulta` aquí: omite las sucursales de baja.

## Historial de accesos (FR-CORE-006, DEC-226, IT-357)

`GET /core/usuarios/{id}/accesos?pagina&tamano` (`core.usuario.administrar`), `Cache-Control: no-store`, solo lectura. Usuario visible para la empresa (404 si no) y solo filas de `core_sesion` con sucursal de la empresa; las filas sin sucursal no salen (provisional, duda A2). No se purga ningún acceso (A3 provisional). Pantalla pendiente (CP-CORE-66).

## Avisos (SPEC-CORE-003, IT-418, AV1)

- **Tablas:** `core_aviso` y `core_aviso_lectura` (`core/0017`), `Leer | Insertar | Borrar`; el `Borrar` es solo de `PurgarAvisos` (AV2). Única `(empresa_id, clave_unica)`; un aviso va a un usuario **o** a un rol (CHECK), por id de `core_rol`, nunca por nombre.
- **Contrato (`Core.Contratos/Avisos.cs`):** `IAvisos.PublicarAsync(PublicarAviso) -> Resultado`. Empresa y sucursal van en el aviso (también lo llama una tarea). Inserta en la **transacción ambiente** (sin una, lanza `InvalidOperationException` sin escribir) y publica `core.aviso.publicado` v1 con `IEventos` en la misma transacción. Misma `ClaveUnica` en la empresa: éxito sin efecto ni evento. Validación (destino único, 120/500 caracteres, severidad, enlace completo) en `ValidacionDeAviso`: `core.datos_invalidos`.
- **Módulo emisor (DEC-204):** es el primer segmento de `Tipo` (`crm.tarea.vencida` -> `crm`). Si la empresa lo tiene deshabilitado en `core_modulo_habilitado`, no se publica nada; sin fila, o un prefijo que no es módulo, pasa. Lo ya publicado se sigue viendo.
- **Rutas (`RutasDeAvisos`, solo sesión, sin permiso):** `GET /avisos`, `GET /avisos/resumen`, `POST /avisos/{id}/leer`, `POST /avisos/leer-todos` (204, `.Idempotente()`). No hay ruta para publicar, editar ni borrar.
- **Quién ve qué (`VisibilidadDeAvisos.Visible`):** empresa y sucursal de la sesión, sin caducar, y `destino_usuario_id` = el usuario **o** `destino_rol_id` en los roles que el usuario tiene con una asignación de esa sucursal, de su empresa o de su organización. El rol se evalúa **al leer**: quien lo recibe después lo ve. Ajeno o inexistente: 404 `core.no_existe` idéntico.
- **Leer es `INSERT IGNORE`** sobre `(aviso_id, usuario_id)`: la cuenta no puede `UPDATE` (`ON DUPLICATE KEY UPDATE` falla con 500). «Leer todos» no toca los `critica`.
- **Trampas:** (1) un rol o usuario que no existe: un rol inexistente no guarda nada (la FK lo exige), un usuario inexistente sí guarda un aviso que nadie ve (sin FK a propósito, SPEC-CORE-003 §7). (2) Un rol **semilla** no se puede asignar (DEC-080; se asigna su copia, con otro id): un aviso al id de un rol semilla no llega a nadie hasta que se defina cómo alcanza a las copias (dudas pendientes). (3) Las pruebas con reloj ajustable deben sembrar `creado_en` con `e.Reloj.Ahora`, no con `UTC_TIMESTAMP`. (4) Orden de bloqueos: ninguno propio; la publicación solo lee y luego inserta, y el conflicto de la clave única se atrapa (1062) como éxito.

## Purga de avisos (SPEC-CORE-003 §6.5, IT-436, AV2)

- **Tarea `core.avisos.purgar`** (`TareaDePurgaDeAvisos`, una vez al día con las mismas opciones que la purga de idempotencia, registrada con `ITareasProgramadas`). La lógica es `PurgarAvisos` (`Transversales/AvisosPurga.cs`), el **único** archivo con `DELETE FROM core_aviso` y `core_aviso_lectura` (lo comprueba una prueba unitaria).
- **Qué borra, por empresa que tiene avisos:** (a) caducados (`vence_en <= ahora`), leídos o no; (b) con N, los **leídos por todos** cuya **última lectura** es anterior a `ahora - N días`: a usuario, con su lectura; a rol, cuando todos los usuarios **activos** con el rol (alcance sucursal, empresa u organización, como `VisibilidadDeAvisos`) lo leyeron y hay al menos uno. Nunca purga un no leído por antigüedad. Lotes de 500, cada uno en su transacción (lecturas primero, luego avisos, con `empresa_id`).
- **N = parámetro `core.avisos.dias_leidos`** (`core/0018`, nivel empresa, mínimo 1, **sin valor por omisión**: vacío o ausente = solo caducados). Valor pendiente de dato (lo fija el dueño).
- **Bitácora:** una entrada `core_aviso`/`purgar` por empresa con `borrados` y `diasLeidos`, sin textos. Una empresa con falla no detiene a las demás; al final la tarea queda «fallida» y reintenta a la siguiente vuelta.
- **Trampas:** un aviso a rol sin destinatarios activos, o a un usuario inexistente, solo se purga al caducar. Quien lee un aviso de rol después de purgado ya no lo ve (se purgó porque todos los actuales lo leyeron).

## Sincronización: línea base y versión de CORE (SPEC-SYN-002 §7.2, IT-464, V1A-K1)

- **Código:** `Core.Aplicacion/Sincronizacion/` (`CapturaDeCore` lee y escribe el JSON canónico; `AplicadorDeCore` escribe; `SincronizacionDeCore.cs` tiene `ExportadorDeLineaBaseDeCore`, `SeccionDeVersionDeCore` y el validador). Registrados en `CoreModulo` como `IExportadorDeLineaBase` (`Modulo = "core"`) e `ISeccionDeVersion` (`Ambito = "empresa"`). Sin rutas, permisos ni eventos nuevos.
- **Línea base (6 bloques, `formato` 1):** estructura (organización, empresa, sucursales), roles (+ permisos por **código**), usuarios (+ asignaciones), parámetros (organización, empresa y los de la sucursal), catálogos (monedas, formas de pago, motivos de la empresa), series de la sucursal. `CargarAsync` (central) aplica por identificador y no duplica; `TotalesAsync` cuenta las mismas listas y suma `foliosEmitidos` (igual en los dos lados; `desde`/`hasta` no aplican).
- **Versión (ámbito `empresa`, sección `"core"`):** un bloque con las cinco primeras secciones (sin series ni parámetros de sucursal: son de la sucursal). **La versión de CORE es `VersionDeCore.Resumen(bloque)`** (SHA-256 del JSON canónico: sin espacios, listas ordenadas por id o código, decimales a 4 dígitos, sin fechas ni `version` de fila). `ValidarAsync` y `ActivarAsync` ignoran los bloques cuya sección no es `core` (CAT, VEN…).
- **Nunca viaja:** contraseña ni su resumen, intentos, bloqueo temporal, `debe_cambiar_contrasena`, sesiones, tokens, llaves, bitácora, autorizaciones, archivos, dispositivos. `ValidarAsync` rechaza un bloque con propiedades de esos nombres.
- **Activar:** `INSERT … WHERE NOT EXISTS` y `UPDATE … WHERE NOT (… <=> …)`: repetir no toca filas ni sube `version`. Un usuario nuevo nace con el resumen `sin-contrasena` (no corresponde a ninguna contraseña; se restablece en la sucursal); uno existente conserva contraseña, intentos y bloqueo. No borra usuarios, roles, sucursales ni catálogos; sí `core_rol_permiso`, `core_asignacion_rol` (de los roles de la empresa) y `core_parametro_valor` (organización y empresa) que el central ya no trae. Corre en la transacción que abre SYN.
- **Publicar:** `ExportarAsync` lanza `InvalidOperationException("core.serie.prefijo_repetido: tipo:prefijo")` si dos sucursales de la empresa repiten un prefijo **no vacío** para un tipo de documento (§6). SYN la traduce al rechazar la publicación. Los prefijos vacíos no cuentan (dato abierto: las series nacen con prefijo vacío).
- **`core/0020`:** quita `uq_core_organizacion_nombre` (T-j). La regla de aplicación `ExisteNombreAsync` («nombre repetido», FR-CORE-001) sigue en la sucursal; en el central decide el portal.
- **Trampas:** (1) la exportación lee por `IConexionOperacion`, así que dentro de la lectura consistente de la línea base ve el mismo corte; no abrir otra conexión. (2) Una lista nueva en el JSON entra también en `TotalesAsync` (se cuenta sola) y en la versión: cambiar el formato exige subir `Formato`. (3) Un usuario solo viaja si tiene una asignación de la empresa; un usuario sin asignaciones no se exporta. (4) Zona horaria por sucursal (T6) **no** está hecha: sigue siendo de la empresa.

## Zona horaria por sucursal (SPEC-SYN-002 §15 T6, IT-476)
- **Tabla:** `core_sucursal.zona_horaria` (`core/0021`, nula = hereda la de la empresa; sin zonas sembradas). Dominio: `Sucursal.ZonaHoraria`, `Sucursal.ZonaEfectiva(propia, empresa)`.
- **Zona efectiva** = `COALESCE(s.zona_horaria, e.zona_horaria)`, luego UTC si es desconocida. La leen `ZonaDeLaSucursal` (`IZonaDeLaSucursal`), `ConsultasParaReportes` (`IPeriodosDeReporte`) y `RepositorioSucursales.BuscarUbicacionAsync` (bloqueo diario). Las firmas de los contratos no cambian: ningún otro módulo se tocó.
- **API:** `POST` y `PUT /core/sucursales` aceptan `zonaHoraria`; en `PUT`, ausente o vacía **la quita** (hereda; D2). `SucursalDto` agrega `zonaHoraria` (propia) y `zonaEfectiva`. Zona inválida: `core.datos_invalidos`.
- **Regla de cambio:** `EditarSucursal` bloquea la fila de la empresa (`FOR UPDATE`) y, si la zona efectiva cambia, pregunta a cada `IOperacionFechadaDeLaEmpresa` por la empresa (conservador, D3): `core.sucursal.zona_con_operacion` (422). Orden de bloqueos: empresa, luego sucursal.
- **Sincronización:** `zonaHoraria` por sucursal en la línea base y en la versión (se omite si es nula; un bloque sin ella hereda). El validador rechaza una zona no IANA (`core.sucursal.zona_invalida`). `fis_sucursal.zona_horaria` (FIS) es otro dato y no se unifica.
- **Trampas:** una columna nula no viaja en el JSON; `ConsultarEscalarAsync<string?>` devuelve `""` para NULL en pruebas (usa `COALESCE`).

## Empresa dueña de la organización (IT-464 m4, IT-482)
- **Tabla:** `core_organizacion.empresa_duena_id` (`core/0022`, FK a `core_empresa`): la primera empresa registrada. `CrearEmpresa` la fija si falta; la migración rellena con la empresa más antigua; una carga de sincronización en una base sin dueña la reclama.
- **Regla:** solo la dueña escribe, por sincronización, la fila de la organización y los parámetros de nivel `organizacion` (con bitácora `organizacion` / `parametro_organizacion`, acción `sincronizar`, solo si cambian). Una hermana que trae algo distinto: `core.linea_base.organizacion_ajena` / `core.version.organizacion_ajena`; iguales: se acepta y no se tocan. Quién carga lo dice el `ContextoDeCarga` autenticado, no el bloque (la línea base llega en varios bloques y solo uno trae organización y empresa).
- **m2:** `RegistrarOrganizacion` permite nombres repetidos (el identificador distingue). Sin ruta para cambiar la dueña.
- **Carrera de la dueña:** `AplicadorDeCore` lee `empresa_duena_id` con `SELECT … FOR UPDATE` sobre la fila de la organización; dos empresas que cargan a la vez en una base sin dueña se turnan y la segunda ya ve a la primera (prueba `AC_SYN_M4_06`, con un candado tomado por la prueba y una carga que debe esperarlo). Si la organización aún no existe (primera carga de un central vacío) no hay fila que bloquear: esa carrera es la de siempre del alta de la organización y no cambia.
- **Ámbito firmado en la ruta de versión:** `ActivarAsync` y `ComprobarReferenciasAsync` de la versión de CORE deciden por el ámbito firmado del bloque (organización y empresa que trae), no por un contexto autenticado como la línea base (`ContextoDeCarga`). Por eso el dueño de la organización en la versión sale del bloque y se confía en la firma del central.

## Marca de la instalación (DEC-257 y DEC-258, IT-489)
- **Tabla global** `core_instalacion_marca` (`core/0023`; `Leer | Insertar | Actualizar`): sin empresa ni sucursal, excepción razonada a BR-CORE-002 (describe la base, no un dato de operación). Claves cerradas por CHECK: `tipo` = `productiva`\|`demo`; `catalogos` = `no_solicitados`\|`cargados`\|`pendientes` (el núcleo no conoce el catálogo fiscal: el nombre es genérico; el instalador lo llena con el resultado de `cargar-catalogos-fiscales`). Sin filas rige `productiva` y `no_solicitados`.
- **Contrato** `IMarcaDeInstalacion` (`Core.Contratos/MarcaDeInstalacion.cs`): `LeerAsync`, `FijarAsync(tipo?, catalogos?)` (solo escribe lo distinto, `version + 1`, bitácora `instalacion` / `marca_instalacion` con anterior y nuevo, sin empresa ni usuario) y `CatalogosCargadosAsync` (`pendientes` → `cargados`; lo llama el comando de carga del anfitrión al terminar bien, así no hay dependencia entre módulos).
- **Comando** `marca-instalacion leer` \| `fijar [--tipo T] [--catalogos C]` (`ComandosDelServidor`): imprime `tipo=…` y `catalogos=…`; valor inválido o sin opciones, salida 2 sin escribir.
- **Ruta** `GET /core/instalacion` (solo sesión, sin permiso): `{ tipo, catalogos }`. No hay ruta para escribirla.
- **Trampas:** el volcado de la demo no trae la marca (la fija el instalador tras restaurar); una base restaurada de un respaldo conserva la suya.

## Contexto de la sesión (IT-492)
- **Ruta** `GET /core/sesiones/contexto` (`RutasDeSesion`, solo sesión, sin permiso, permitida con cambio de contraseña pendiente): `{ empresa{id,nombre}, sucursal{id,codigo,nombre,zonaHoraria} }`. `empresa.nombre` es `core_empresa.razon_social` (D1); `sucursal.zonaHoraria` es la IANA efectiva, `COALESCE(sucursal, empresa)` (IT-562). Nada fiscal ni de otras empresas; lo que mande el cliente se ignora.
- **Código:** `Core.Aplicacion/ContextoDeSesion.cs` (puerto `IConsultaDeContextoDeSesion` y caso `ConsultarContextoDeSesion`) y `Core.Infraestructura/ConsultaDeContextoDeSesion.cs` (join sucursal-empresa filtrado por ambas claves de la sesión). Error 404 `core.sesion.sin_contexto`. Sin escritura, bitácora ni evento.

## Escritura cerrada con el central (SPEC-SYN-002 §5 y §8.6 paso 2, IT-511)
- **Contrato** `IPropiedadDeLosDatos.LoAdministraElCentralAsync(empresa)` (`Core.Contratos/DatosDelCentral.cs`); lo implementa SYN (`PropiedadDeLosDatos`): hay un `syn_enlace` vigente (no revocado) de la empresa. Revocarlo reabre.
- **Filtro** `.EscrituraDelCentral()` (mismo archivo, metadato `MetadatoEscrituraDelCentral`): tras sesión y permiso, 409 `syn.dato.lo_administra_el_central` sin ejecutar. En CORE: empresas, sucursales (alta, edición, suspender, reactivar, baja), roles (alta, edición, copia), usuarios (alta, edición, bloquear, desactivar, reactivar, asignaciones) y catálogos generales.
- **Casos a mano:** `PUT /parametros/{codigo}` cierra solo niveles `organizacion` y `empresa`; `POST /usuarios/{id}/desbloquear` con el central activo usa `LiberarBloqueoDeUsuario` (levanta el bloqueo por intentos; el de un administrador da 409).
- **Abiertas** (de la sucursal): series, parámetros de sucursal, restablecer contraseña, módulos (pendiente SPEC-SYN-004), archivos, sesiones, autorizaciones, avisos.
- **Trampa:** una ruta nueva que modifique un dato del central nace abierta: márcala y súmala a la lista literal de `EscrituraCerradaPruebas`.

## Licencias, cálculo puro (SPEC-SYN-004 §4 a §7 y §9.3, IT-585, L1)

- **Carpeta `Core.Dominio/Licencias`**, sin rutas, tablas ni topes en altas (pasos 4 y 5 pendientes). Sin contrato `ILicencias` todavía.
- **Archivo:** JSON `{ documento, firma, emision: { documento, firma }, anuladas?: { documento, firma } }`, todo en base64url. La raíz firma la llave de emisión (`{ formato: 1, llaveId, publica (SPKI base64), desde, hasta }`) y la lista de anuladas (`{ formato: 1, llaves }`); la emisión firma los bytes exactos del documento. ECDSA P-256, SHA-256, P1363 (ADR-016).
- **`VerificadorDeLicencia`:** las raíces públicas (principal y reserva) entran como dato; ninguna llave en el código (N7). Orden: cadena, anuladas (las del archivo más las ya conocidas), firma, formato 1, emitida dentro de la vigencia de su llave (§10), organización, número (menor: `NumeroAnterior` = 409 `core.licencia.numero_anterior`; lo demás 422 `core.licencia.no_valida` con explicación). Los códigos viven en `CodigosDeLicencia` hasta que existan las rutas (moverlos a `ErroresCore`).
- **`DerechosEfectivos`:** estado por derecho (`PorIniciar`, `Vigente`, `PorVencer` si faltan menos de los días de aviso, `EnGracia`, `Vencido`); solo los activos (vigente, por vencer, en gracia) cuentan. Módulos con sus dependencias obligatorias, que entran como dato (`core_modulo.requiere`). Topes: por código y alcance se suman, un nulo gana, se cumplen todos los alcances que aplican; un alcance con derechos pero ninguno activo queda en 0 («no, salvo reponer»); lo no mencionado no se limita; sin licencia, nada se limita (§9.2).
- **`TiempoDeLicencia`** (será `core_licencia_tiempo`): inmutable; `ConHoraConfiable` (emisión o central) reinicia los días operados; `Leer(reloj)` cuenta un día por cada cruce de día del reloj (también atrasado; el salto que lo vuelve dudoso no cuenta), marca atrasado o dudoso y solo sube la mayor hora vista con una lectura no dudosa. `FechaEfectiva` = máx(fecha de la mayor vista, fecha confiable + días operados). Tolerancia, margen de salto, días de aviso y gracia son datos: el código no pone valores.
- **Trampas:** (1) el número igual al instalado se acepta (reinstalar la misma). (2) Una restauración regresa los contadores (§9.3.5, aceptado). (3) La revocación (efecto «vencida») aún no se modela: va con `core_licencia`.
