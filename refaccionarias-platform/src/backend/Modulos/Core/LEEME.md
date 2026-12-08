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
