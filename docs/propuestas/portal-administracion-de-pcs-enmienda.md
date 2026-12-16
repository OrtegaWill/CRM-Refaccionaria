# Enmienda propuesta: administración de PCs desde el portal central (DEC-280, DEC-281)

**Incorporada a las especificaciones el 2026-12-15** (SPEC-SYN-001, SPEC-SYN-002, SPEC-SYN-003, SPEC-CAT-002 y `permisos.md`).

Estado: PROPUESTA del planificador, con dudas resueltas por el coordinador (DEC-283). No es especificación aprobada hasta que se incorpore a SPEC-SYN-001/002/003; las fichas esperan a que se fusionen los PR 517 e IT-687 (comparten PortalAlcancePruebas.cs y catalogo-api.md). Las fichas del servidor van en serie.

## Propuesta: administración de PCs desde el portal central (DEC-280, DEC-281)

Todo lo hice en solo lectura. Las rutas citadas están bajo `/Users/won/CRM-Refaccionaria/refaccionarias-platform/` salvo que diga otra cosa. Marco con **[NV]** lo que no pude verificar.

### Lo que ya existe y lo que cambia el diseño
- **Partes de la enmienda ya escritas.** SPEC-SYN-003 §8.8 y SPEC-SYN-002 §10 ya mencionan `reactivarPc`. Siguen sin cambiar SYN-003 §2 y §6, ni SYN-001 §5 y §11. La propuesta de DEC-281 sugiere guardar la enmienda en `docs/propuestas/portal-administracion-de-pcs-enmienda.md`.
- **Órdenes que hay hoy.** `TiposDeOrden.Permitidos` tiene solo suspenderPc, revocarPc, suspenderVenta y reanudarVenta (`CambiosYOrdenesEnElCentral.cs:46-65`). `EmitirOrden` acepta solo `EsSobrePc` con cuerpo `{ dispositivoId }` y vigencia de 24 h (`VigenciaDeOrdenHoras`). En la sucursal, `OrdenSobrePc` lee solo `dispositivoId` (`CambiosYOrdenesEnLaSucursal.cs:408`). `IOrdenDelCentral`, `OrdenDelCentral` y `ResultadoDeOrden` viven en `Core.Contratos/Sincronizacion.cs:130-136`, así que POS puede implementar su propia orden sin depender de SYN.
- **Error de orden de ejecución (existe hoy).** `OrdenarSobrePc` devuelve la orden del mismo tipo que siga pendiente (`PcsYOrdenesDelPortal.cs:150-160`). Con reactivar, si alguien suspende, luego reactiva y luego vuelve a suspender, recibe la primera suspensión y la PC termina activa, contra su última intención. Corrección: solo se reutiliza una orden pendiente igual si es la última pendiente de esa PC.
- **Orden en la sucursal [NV].** La sucursal ejecuta `ORDER BY recibida_en, id`, y todas las órdenes de un mismo latido llegan con la misma `recibida_en`. Los ids son UUIDv7, pero no comprobé que el orden de bytes en `BINARY(16)` respete el tiempo. Para cumplir DEC-280 («por orden de emisión») hay que mandar `emitidaEn` o un número de orden y ordenar por ese campo.
- **Datos que se filtran hoy.** `GET /ordenes` devuelve el `cuerpo` completo (`OrdenDelPortalDto.Cuerpo`), y la bitácora de la sucursal guarda `["cuerpo"]` (`CambiosYOrdenesEnLaSucursal.cs:351`). Con `altaPc` los dos expondrían el resumen del código, así que hay que ocultarlo en ambos.
- **Las PCs pendientes no llegan al central.** `RegistrarDispositivo` y `GenerarCodigo` no publican `syn.pc.actualizada`; solo lo hacen activar, cambiar de estado y las órdenes. Una PC pendiente creada en la sucursal no aparece en el portal.
- **Renombrar no existe.** `Dispositivo` no tiene ese método (`PcsEnElCentral.cs` lo anota como D1). `PcReplicada` excluye a propósito la última actividad y la descripción del equipo.
- **Caja.** POS exige una PC **activa** para asignarla (`Caja.Aplicacion/Cajas.cs:102` y `:199`), aplica BR-POS-005 (turno abierto → `pos.caja.con_turno_abierto`) y la llave `uq_pos_caja_sucursal_id_pc_id`. Por eso una caja **no se puede asignar en el alta**, que es lo que pedía el diseño.
- **Historial.** En la sucursal existe `core_sesion` (estado activa/cerrada/rechazada, motivo, `dispositivo_id`; sin IP) y `GET /core/usuarios/{id}/accesos` (SPEC-CORE-001 §5.1). Faltan tres cosas:
1. Nada de `core_sesion` viaja al central (`CapturaDeCore` solo manda usuarios).
2. El rechazo por PC no activa se guarda con `dispositivo_id` y sucursal nulos (`CasosDeUsoDeSesion.cs:96-99`), así que no se puede atribuir a la PC.
3. Una PC suspendida recibe 403 ya en `/syn/desafios` y nunca llega a iniciar sesión, y ese 403 no deja registro (SYN-001 §7: «no cuenta») [NV: no revisé `EmitirDesafio` completo].
- **Pruebas de alcance.** `PortalAlcancePruebas.cs:231` exige que cada ruta del portal tenga su caso con dos organizaciones. Toda ficha que agregue rutas tiene que editar ese archivo, que ya tienen reservado PR 517 e IT-687.

### (1) Enmienda propuesta
**SYN-002 §10:** agregar `altaPc`, `renombrarPc`, `reasignarPc` y `reactivarPc` (este con DEC-280). La orden de caja la ejecuta POS. Ninguna lleva texto libre más allá de `nombre`.

**SYN-001:** en §5 y §7, la PC pendiente también nace por orden del central con un id dado por él, y su código puede llegar ya resumido. En §11, nuevos casos de uso `RenombrarDispositivo` y `CrearPcPorOrden`. La sucursal publica `syn.pc.actualizada` también al registrar y al renombrar.

**SYN-003 §2, §6 y §8.3.** Todas las rutas usan la base `/api/v1/portal`, responden 202 con la orden, toman el alcance de la sesión y devuelven 404 `core.no_existe` para lo ajeno.

| Capacidad | Ruta | Permiso | Segundo factor |
|---|---|---|---|
| Alta | `POST /sucursales/{id}/pcs {nombre,tipo}` → 202 `{dispositivoId, codigo, venceEn, orden}` | `syn.dispositivo.administrar` | **Sí** (crea una credencial; agregarlo a la lista de §8.3) |
| Otro código | `POST /pcs/{id}/codigo` → 202 igual | mismo | **Sí** |
| Renombrar | `POST /pcs/{id}/renombrar {nombre}` | mismo | No |
| Reasignar caja | `POST /pcs/{id}/reasignar {cajaId\|null}` y `GET /sucursales/{id}/cajas` (copia de `pos_caja`) | mismo [Ortega: ¿también un permiso de POS?] | No |
| Reactivar | `POST /pcs/{id}/reactivar` | mismo | **Sí** (DEC-280) |
| Historial | `GET /pcs/{id}/historial?antesDe&tamano` (cursor fecha+id, tamaño máximo 200, `no-store`) | mismo | No |

**Órdenes y cómo las ejecuta la sucursal:**
- **`altaPc {dispositivoId, nombre, tipo, resumen(hex SHA-256), venceEn}`.** Primero comprueba el tope de licencia con `ILicencias` (PR 516, DEC-279).
- Si la PC no existe, la registra **con ese id** como `pendiente` y le crea un código a partir del resumen (`CodigoActivacion.CrearConResumen`, con `VenceEn` igual al de la orden, que es hora del central).
- Si ya existe `pendiente`, anula los códigos vigentes y guarda el nuevo: así funciona «otro código».
- Si existe en otro estado: `transicion_invalida`.
- Publica `syn.pc.actualizada`.
- Rechazos: `nombre_repetido`, `tipo_no_valido`, `codigo_repetido` (resumen ya presente; muy improbable, el portal pide otro), `core.licencia.tope_alcanzado`.
- **`renombrarPc {dispositivoId, nombre}`.** Aplica a pendiente, activa o suspendida. Nombre único entre las no revocadas.
- **`reactivarPc {dispositivoId}`.** Solo desde `suspendida`, con `Dispositivo.Reactivar`.
- **`reasignarPc {dispositivoId, cajaId|null}`.** La ejecuta POS (`IOrdenDelCentral` en Caja.Aplicacion).
- En una transacción quita la PC de la caja anterior y la pone en la nueva.
- Rechaza si la PC no está activa, si alguna de las dos cajas tiene turno abierto, o si la caja destino ya tiene PC (`pos.caja.dispositivo_ya_asignado`; no hay intercambio implícito).
- Solo cajas de la misma sucursal; una caja ajena se trata como `no_existe`.
- Emite `pos.caja.actualizada`, y así se actualiza la copia del central.

**Estados de la orden:** los de siempre (pendiente, ejecutada, rechazada, vencida, cancelada), y la PC sigue con los cuatro de SYN-001.

**Errores en el central (comprobación previa sobre la copia; la sucursal tiene la última palabra):**
- 409 `syn.dispositivo.transicion_invalida`;
- 422 `syn.dispositivo.nombre_repetido`, contando también las altas y renombres pendientes;
- 422 `syn.dispositivo.tipo_no_valido`;
- 409 si el enlace no está activo (lo que ya hace `EmitirOrden`);
- 403 `portal.sesion.confirmar`.

**Idempotencia:**
- Se conserva la reutilización de una orden igual, corregida como arriba.
- Un nuevo `renombrarPc` o `reasignarPc` cancela el anterior que aún no se entregó.
- En la sucursal, `INSERT IGNORE` por id de orden, y PC con id fijo.
- En el alta **no se guarda la respuesta** (contiene el código). Repetir la misma clave de idempotencia devuelve 409 `syn.pc.alta_repetida` con el `dispositivoId` y se ofrece «Generar otro código».

**Bitácora:**
- En el central: emitir, cancelar y resultado, como hoy, con `solicitada_por`.
- En la sucursal: `orden_central` con quién la pidió, **sin `resumen`**.
- Tras ejecutar o vencer, se borra `resumen` del cuerpo en `syn_orden` y en `syn_orden_recibida`.

**Vencimiento:** `altaPc` y otro código vencen a los 15 min de generarse (orden y código a la vez). Las demás vencen a las 24 h, como hoy.

**Sucursal desconectada:**
- La pantalla muestra «pendiente de que la sucursal se conecte» y la hora de su última llamada.
- En el alta, si la sucursal está «Sin conexión», se avisa **antes** de generar: «el código vence a las HH:MM; si la sucursal no se conecta antes, habrá que generar otro».
- Una orden vencida se muestra como tal, con el botón «Generar otro código».
- El alta local y `codigo-primera-pc` siguen existiendo para una sucursal sin enlace.

**Alta: evaluación del diseño recomendado.**
- **Se mantiene:** el central genera el código con CSPRNG (`CodigoActivacion.GenerarTexto`), lo muestra una sola vez y solo viaja el SHA-256. Esto resuelve el conflicto del análisis §8: el código aparece aunque la sucursal esté caída.
- **Riesgo 1: fuerza bruta fuera de línea.** Hay 10^8 códigos posibles, así que quien lea el resumen saca el código en segundos. Mitigantes:
- vida de 15 min;
- la activación solo se alcanza en la red local de la sucursal [NV: no lo comprobé en el despliegue];
- límites de 5 intentos en 15 min por origen y por código;
- el resumen se oculta del portal y de la bitácora, y se borra al terminar.

El riesgo que queda: alguien que comprometa el central y esté en la red de la sucursal en esos 15 min. Lo acepto.
- **Alternativas al resumen:**
- PBKDF2 con sal: un ataque de 10^8 pasaría de segundos a decenas de minutos, pero la búsqueda por resumen tendría que recorrer los códigos vigentes. Opcional, no lo recomiendo ahora.
- Código más largo: cambia SYN-001 §7.
- Que la sucursal genere el código y lo devuelva: necesita la sucursal en línea y el código en claro viajaría.
- **Riesgo 2: el código en memoria del central.** Vive solo dentro de la petición. Hay que asegurar que ningún registro escriba cuerpos de petición o respuesta [NV]. Respuesta con `no-store`; el diálogo lo borra al cerrarse.
- **Riesgo 3: repetición.** Código de un solo uso, id de PC fijo, y una orden repetida no hace nada.
- **Corrección:** quito la **caja** del alta. Se asigna con reasignar cuando la PC ya está activa. Aceptar una PC pendiente en POS bloquearía cajas con PCs que nunca se activan.

**Historial de accesos (qué viaja):**
- **Evento nuevo de CORE `core.sesion.registrada` v1**, en la misma transacción que escribe en `core_sesion`: `{sesionId, sucursalId, dispositivoId, usuarioId|null, resultado: iniciada|cerrada|rechazada, motivo (código), ocurrio}`.
- Sin nombre de acceso tecleado, IP, navegador ni datos de token.
- Antes hay que corregir que el rechazo por PC no activa conserve `dispositivo_id` y la sucursal.
- **Evento nuevo de SYN `syn.pc.rechazada` v1** para el 403 de desafío o canal de una PC suspendida o revocada: `{dispositivoId, motivo, primera, ultima, cuantas}`, agregado por PC y por hora para acotar el volumen.
- **Renovaciones: no viajan.** Multiplican el volumen, y SPEC-CORE-001 ya dice que no agregan filas.
- **Ciclo de vida de la PC:** sale de lo que el central ya tiene (`syn_orden` y su bitácora, cambios de `syn.pc.actualizada`).
- **En el central:** tabla de solo inserción `core_acceso_de_sucursal`, única por id de evento. La consulta la expone CORE con un contrato nuevo, y SYN compone la línea de tiempo sin leer tablas ajenas.
- **Retención:** la decide Ortega. Mientras tanto no se purga, igual que con A3.

### (2) Pantalla (ampliar `src/frontend/bibliotecas/portal/pantallas/pcs-y-ordenes.ts`)
- **Tarjetas de totales** (activas, pendientes, suspendidas, revocadas) y una fila «por crear» que sale de las órdenes `altaPc` pendientes.
- **Filtros** de estado y tipo; **tabla** con nombre, tipo, estado (`ui-insignia`), caja y fecha de activación.
- **Acciones por estado, todas con `ui/superposicion` y `operacionEnDialogo`:**
- «Alta de PC»: nombre y tipo. Luego un diálogo del código en `--font-mono` grande, con cuenta atrás hasta `venceEn`, el aviso «se muestra una sola vez» y el estado de la sucursal. No hay botón para volver a verlo; se cierra con Esc.
- «Renombrar», con campo validado.
- «Asignar caja», con selector de cajas libres de la sucursal y la opción «sin caja».
- «Reactivar»: confirmación y luego segundo factor, como revocar.
- «Historial»: línea de tiempo paginada con «Cargar más».
- **Respuestas:** cada 202 muestra `ui-aviso tono="aviso"` con «pendiente de que la sucursal se conecte». Rechazos de la sucursal con un mensaje por código en `portal.mensajes.ts`.
- **Estilo:** tokens de `diseno-interfaz.md` §3.1, teclado completo, foco visible y vista de teléfono.

### (3) Fichas (servidor primero)
Archivos en disputa:
- `PortalAlcancePruebas.cs` y `catalogo-api.md`: PR 517 e IT-687.
- `Sincronizacion/LEEME.md`: PR 517.
- `CasosDeUsoDeDispositivos.cs`: PR 516.
- `portal.mensajes.ts`, `portal.rutas.ts` y `marco-del-portal.ts`: PR 518.
- `CambiosYOrdenesEn*.cs`: IT-686 los declaró «no tocar».

Por eso todas las fichas del servidor van **en serie**, después de que se fusionen 517 e IT-687.

| Ficha | Contenido | Clase | Archivos reservados | Depende de |
|---|---|---|---|---|
| A (IT-688) | `reactivarPc`; cuerpo genérico en `EmitirOrden`; corrección de la reutilización de órdenes; orden por `emitidaEn`; ocultar `cuerpo` en `GET /ordenes` | simple | `CambiosYOrdenesEnElCentral.cs`, `CambiosYOrdenesEnLaSucursal.cs`, `PcsYOrdenesDelPortal.cs`, `RutasDePcsYOrdenesDelPortal.cs`, `SincronizacionModulo.cs`, `PortalAlcancePruebas.cs`, `catalogo-api.md`, `Sincronizacion/LEEME.md`, prueba nueva `ReactivarPcDesdeElPortalPruebas.cs` | fusión de 517 e IT-687 |
| B (IT-689) | `renombrarPc` (`Dispositivo.Renombrar`; publicar en registrar y renombrar) | simple | `Dispositivo.cs` y los de A | A |
| C (IT-690) | `altaPc` y otro código; ocultar y borrar el resumen | compleja | `CodigoActivacion.cs`, `CasosDeUsoDeDispositivos.cs`, nuevos `AltaDePcDelPortal.cs` y `AltaDePcPorOrden.cs`, y los de A | B, PR 516 |
| D (IT-691) | `reasignarPc` en POS y `GET /sucursales/{id}/cajas` | compleja | nuevos `Caja.Aplicacion/Sincronizacion/ReasignarPcPorOrden.cs` y `Caja.Api/RutasDeCajasDelPortal.cs`; `CajaModulo.cs` [NV: el nombre], `Anfitrion.Central/AnfitrionCentral.cs` (una línea), `TiposDeOrden` | A |
| E1 (IT-692) | Evento `core.sesion.registrada`, rechazo con PC conservada, tabla y aplicador en el central, contrato de consulta | compleja | `CasosDeUsoDeSesion.cs`, nuevo `Core.Contratos/AccesosDePc.cs`, migración core nueva, nuevo `Core.Aplicacion/Sincronizacion/AccesosEnElCentral.cs` | 516 (CoreModulo.cs) |
| E2 (IT-693) | `syn.pc.rechazada` agregada por hora, y la ruta del historial | compleja | `CasosDeUsoDeActivacion.cs`, migración syn nueva, ruta | E1, A |
| F1 (IT-694) | Pantalla: renombrar, reactivar, reasignar | simple | `pcs-y-ordenes.ts`, `.servicio.ts`, `.tipos.ts` con sus `.spec.ts`; `portal.mensajes.ts` | 518, A, B, D |
| F2 (IT-695) | Pantalla: alta y diálogo del código | compleja | nuevo `pantallas/dialogo-codigo-pc.ts` con su spec, y los de F1 | C, F1 |
| F3 (IT-696) | Pantalla: historial | simple | nuevo `pantallas/historial-pc.ts` con su spec | E2, F1 |

### (4) Dudas
**Solo Ortega puede resolverlas:**
- (O1) ¿Quién puede dar de alta, reactivar y reasignar desde el portal: solo el administrador de empresa, o también el gerente de sucursal? Hoy el gerente solo suspende (SYN-003 §4).
- (O2) «Todo desde el portal»: con el enlace activo, ¿se cierran el alta, el renombre y la reactivación en la sucursal (409 `syn.dato.lo_administra_el_central`), o conviven los dos lados? Las PCs hoy son dato de la sucursal (SYN-002 §5).
- (O3) ¿Cuánto tiempo guarda el central el historial de accesos? (Es SPEC-CORE-001 A3.)
- (O4) ¿Quién ve el historial con nombres de personas: el gerente o solo el administrador?
- (O5) ¿Se permite el alta desde el portal con la sucursal sin conexión, solo con un aviso, o se bloquea?

**Técnicas, con mi recomendación:**
- Caja fuera del alta: sí.
- SHA-256 simple más ocultar el resumen, en lugar de PBKDF2: sí.
- 409 sin el código para un alta repetida: sí.
- No crear una fila fantasma en la copia del central; mostrar la PC «por crear» desde las órdenes: sí.
- Renovaciones fuera del historial: sí.
- Segundo factor en alta, otro código y reactivar; no en renombrar, reasignar ni historial: sí.
- Reasignar a una caja ocupada se rechaza, sin intercambio implícito: sí.
- `emitidaEn` explícita para ordenar las órdenes en la sucursal: sí.
- [NV] Confirmar en código:
- el intervalo del latido de la sucursal: con 15 min de vigencia conviene que sea de 60 s o menos;
- que la copia de `pos_turno` en el central sirva para saber si hay turno abierto;
- que no haya registro de cuerpos de petición o respuesta en el central.

### Archivos clave para implementar
- /Users/won/CRM-Refaccionaria/refaccionarias-platform/src/backend/Modulos/Sincronizacion/Sincronizacion.Aplicacion/CambiosYOrdenesEnElCentral.cs
- /Users/won/CRM-Refaccionaria/refaccionarias-platform/src/backend/Modulos/Sincronizacion/Sincronizacion.Aplicacion/CambiosYOrdenesEnLaSucursal.cs
- /Users/won/CRM-Refaccionaria/refaccionarias-platform/src/backend/Modulos/Sincronizacion/Sincronizacion.Aplicacion/PcsYOrdenesDelPortal.cs
- /Users/won/CRM-Refaccionaria/refaccionarias-platform/src/backend/Modulos/Sincronizacion/Sincronizacion.Api/RutasDePcsYOrdenesDelPortal.cs
- /Users/won/CRM-Refaccionaria/refaccionarias-platform/src/backend/Modulos/Core/Core.Aplicacion/CasosDeUsoDeSesion.cs
- /Users/won/CRM-Refaccionaria/refaccionarias-platform/src/frontend/bibliotecas/portal/pantallas/pcs-y-ordenes.ts
