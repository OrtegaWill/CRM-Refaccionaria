# TER (terceros) — resumen

SPEC-TER-001. Servidor: `Terceros.Api`, `Terceros.Aplicacion` (SQL directo), `Terceros.Dominio`, `Terceros.Contratos`.

## Rutas (`/api/v1/ter`)
- Terceros: `GET|POST /terceros`, `GET|PUT /terceros/{id}`, `POST /terceros/{id}/roles` y `DELETE /terceros/{id}/roles/{rol}`, `POST /terceros/{id}/inactivar|reactivar|bloquear`, `POST /terceros/buscar-duplicados`, `GET /terceros/{id}/duplicados|historial`, `GET|PUT /terceros/{id}/condiciones`.
- Contactos y direcciones: `GET|POST /terceros/{id}/contactos|direcciones`, `PUT|DELETE` por subrecurso.
- Importación (SPEC-TER-001 §14, `ter.tercero.importar`, alcance de empresa): `POST /importaciones` (multiparte `archivo`, `simular`, `huella?`, `id?`), `GET /importaciones/plantilla|/importaciones|/importaciones/{id}`.
- `GET|POST|PUT /clasificaciones`; unidades: `GET|POST|PUT /unidades`, `GET /unidades/{id}/propietarios`, `POST /unidades/{id}/cambiar-propietario`; `GET|POST|PUT /tipos-unidad`.
- Documentos del tercero por `/core/archivos` (`ArchivosDeTerceros`, `ter.tercero.editar`): alcance de empresa (DEC-212, N-11), se ven en todas las sucursales.

- `POST /terceros/{id}/roles` va con `.ConSesion()`: el permiso depende del rol y lo comprueba `AgregarRolAsync` (`cliente`: `ter.tercero.crear`; otro: `ter.tercero.editar`; DEC-219 H-28 A). Quitar un rol sigue con `editar`.

## Contratos
Ofrece `IRolesDeTercero` y `ICriteriosDeSegmento` para CRM (IT-412, abajo) y `ITerceros` (consulta por lote y por identificador) para VEN, COM, FIN, CRM y POS, `IContactos` e `IUnidades` (consulta, propietario en una fecha y `RegistrarLecturaAsync`: va en la transacción de quien llama, con su sesión; una lectura menor sin `permitirMenor` devuelve la actual sin cambiar nada; un cambio sube `version`, deja bitácora y publica `ter.unidad.actualizada`). `ITerceros.BuscarPorClavesExternasAsync` (lote, sin bloqueo; para FIN §14). Usa de CAT `IListasPrecio` e `IListasPrecioPorClave`, y de CORE `IMonedasPorClave` (por clave; `ExisteActivaAsync` valida el `monedaId` del PUT de condiciones) e `IPeriodosDeReporte` (fechas de vigencia en la zona de la sucursal). La vista única entrega también la sección de un módulo apagado, con `soloLectura` (D-12).

## Tablas (`database/migrations/ter/0001`)
`ter_tercero`, `ter_tercero_rol`, `ter_contacto`, `ter_direccion`, `ter_condicion_cliente`, `ter_condicion_proveedor`, `ter_clasificacion`, `ter_tipo_unidad`, `ter_unidad`, `ter_unidad_propietario` (vigencias). `ter/0004`: `ter_condicion_cliente.exige_unidad` (IT-598). `ter/0003`: `ter_contacto.telefono_clave` y `telefono_alterno_clave` (solo dígitos, generadas, con índice por empresa). `ter/0002`: `ter_tercero.clave_externa` (única por empresa, sin distinguir mayúsculas) y `ter_importacion`. Las columnas de búsqueda son generadas: no se escriben.

## Orden de bloqueos
El tercero (`FOR UPDATE`) con la `version` esperada, y después sus hijos. Sin otro módulo en medio; el contador de la bandeja de salida va al final de la operación.

## Eventos (SPEC-SYN-002 §13.3; foto completa, versión 1; `FotoDeRegistro.cs`)
- `ter.tercero.creado` y `.actualizado`: el registro completo con roles, contactos, direcciones, condiciones y `versionAnterior`. Cada cambio de un hijo (contacto, dirección, condiciones) publica `.actualizado` del tercero.
- `ter.unidad.creada`, `.actualizada` y `ter.unidad.propietario_cambiado`: la unidad con sus vigencias de propietario.
- Es el único maestro que viaja en ambos sentidos. Ninguna de estas tablas guarda secretos.
- D2 (IT-657): la foto del tercero lleva además `clasificacion` (la fila, o `null`) y la de la unidad `tipoUnidad`: no tienen evento propio. Campo opcional, sin subir la versión del evento.
- `ter.unidad.propietario_cambiado` es un aviso: las vigencias viajan en el `.creada` o `.actualizada` de la misma operación.

## En el central (IT-657, SPEC-SYN-002 §8.3 y §8.6; `Terceros.Aplicacion/Sincronizacion`)
- `TercerosModulo.RegistrarParaElCentral` (también la llama la sucursal): `AplicadorDeTerceros` y `ExportadorDeLineaBaseDeTerceros` (módulo `ter`). `AnfitrionCentral` la llama.
- Aplicador: gana la versión mayor del tercero o de la unidad; la foto que gana reescribe hijos por su id (contactos, direcciones, condiciones, vigencias) y los roles (quita los que faltan; los nuevos con id del central y `desde` = hora del evento). Calcula `nombre_busqueda` e `identificador_fiscal_clave` (con `IIdentificadoresGenericos`; el central registra el de FIS). Clasificación o tipo que falta: se escribe desde la foto o `Falta`. Propietario que falta: `Falta(ter.tercero)`. Fila ajena: `OtraEmpresa`. RFC repetido con otro id: se acepta con `posible_duplicado = 1` (DEC-305 P8, ter/0005; la llave única va sobre `clave_fiscal_unica`, la línea base lo marca igual y no rechaza el bloque; sin fusión automática). Otra llave de negocio repetida con otro id (clave, público en general): `Error` (revisión, D1). Usuario o moneda que falta (FK): `Falta(ter.referencia)`.
- DEC-265 (`ClavesDelCentral`, aplicador y línea base): cada fila conserva su id; un segundo «público en general» de la empresa queda con `es_publico_general = 0`; una clave de clasificación o de tipo de unidad repetida con otro id se guarda como `clave~<12 dígitos finales del id>`.
- Orden dentro de la foto: el contacto que deja de ser principal antes que el nuevo; la vigencia que se cierra antes que la nueva.
- Claves: `ter.tercero`; `ter.unidad` más los terceros propietarios.
- Línea base: por empresa (sin `sucursal_id`), en orden clasificación → tercero → rol (natural: tercero y rol) → contacto → dirección → condiciones (natural: tercero) → tipo → unidad → propietario. Solo inserta lo que falta. Totales: `filas.<tabla>` del historial (en el central, tras cargar, solo las filas de esa línea base); por día, vacío.
- Pruebas: `Pruebas/Integracion/Sincronizacion/Central/{AplicacionDeTercerosPruebas,LineaBaseDeTercerosPruebas}`.

## Cambios hacia las sucursales (IT-668, SPEC-SYN-002 §8.8 y §9.1; `Sincronizacion/CambiosDeTerceros.cs`)
- Central: `IAplicadorDeEvento` es `CambiosDeTercerosEnElCentral`, que envuelve a `AplicadorDeTerceros` (registrado también como clase). Para `ter.tercero.creado|actualizado`: bloquea el tercero, aplica y, solo si la foto quedó escrita (versión mayor), registra el MISMO tipo, versión y cuerpo para `IRegistroDeCambios.DestinosAsync` (empresa del sobre, sin la de origen ni revocadas), en la transacción de la aplicación. Una foto vieja o repetida no se reenvía.
- Sucursal: `AplicadorDeCambiosDeTerceros` (`IAplicadorDeCambio`, solo en `RegistrarServicios`). Bloquea el tercero; de otra empresa: `OtraEmpresa`. Local con versión ≥ y misma versión y fechas: nada (idempotente). Local con versión ≥ distinta (edición local, D1): se queda la local y bitácora `ter_tercero`/`cambio_del_central_descartado` (versión local y recibida, cambio y cursor). Si no, escribe con `AplicadorDeTerceros` (Falta detiene y se reintenta, D2) y bitácora `cambio_del_central`. No publica eventos (sin eco).
- Fuera: unidades, condiciones y crédito como dato del central, saldo y **fusión** (no existe en TER: sin columna ni evento; SPEC-TER-001 la deja para V1).
- Pruebas: `Central/CambiosDeTercerosPruebas.cs` (dos sucursales de la empresa y una de otra).

## Importación
- `PlanificadorDeImportacion` valida y decide sin escribir; `AplicadorDeImportacion` escribe con bitácora y un evento por tercero; `ImportarTerceros` orquesta (inmediata hasta `Plataforma:Terceros:FilasInmediatas`, 5000; más, en cola). El archivo se borra al terminar.
- La carga real bloquea primero las fichas que resuelve (orden por id). Una llave única tomada a media aplicación revierte toda la carga.
- La inmediata registra «procesando» en otra operación antes de aplicar: `GET /{id}` responde mientras el `POST` sigue abierto (404 mientras aún valida).
- Las opciones se leen al usarse, no en `RegistrarServicios`.
- Un bloqueo mutuo o espera agotada deja la carga `fallida` con un detalle propio; el reintento, o el reenvío con el mismo `id` y archivo por quien la envió, reabre ese registro. Cualquier otro uso del `id` es «Ya se usó».

## Búsqueda y duplicados con volumen (IT-1079, SPEC-TER-001 §5.1, §6.1 y §14.9)
- `q` de la lista: los teléfonos van como `t.id IN (SELECT c.tercero_id FROM ter_contacto c WHERE c.empresa_id = @e …)`, que MySQL materializa una vez. No volver al `EXISTS` correlacionado: era cerca de 60 % de la consulta (200,000 terceros: 660 a 690 ms contra 260 a 280 ms sin él).
- Duplicados por nombre: todos los candidatos, por lotes de 5,000 con cursor `(longitud_busqueda, id)`. Sin tope.
- Volumen: `PLATAFORMA_VOLUMEN_TER=1` (`VolumenDeBusquedaDeTercerosPruebas`; 50,000 bloquea a 1 s, 200,000 solo anota) y en `volumen.yml`. Equivalencia y aislamiento: `BusquedaDeTercerosPruebas`.

## Trampas
- Toda sentencia por identificador lleva además `empresa_id`, aunque antes haya una lectura filtrada (IT-227).
- «Público en general» nace perezosamente (listar o `PublicoEnGeneralAsync`) con origen, bitácora y `ter.tercero.creado` (IT-157). Sin sesión no hay sucursal: queda sin evento.
- El cuerpo se lee de las filas ya guardadas dentro de la transacción, no del DTO de entrada.
- `DeclaracionTerceros.cs` lo reserva otra iteración.
- Las unidades las crea el propietario; editar o dar de baja también publica (antes no).
- Pruebas: `Pruebas/Integracion/Terceros` (`EventosDeTercerosPruebas`).

## Lectura con el módulo apagado (IT-261, DEC-212)

Con `ter` deshabilitado responden solo 11 `GET` marcados `.LecturaHistorica()`: terceros (lista, ficha, condiciones, historial, contactos y direcciones), clasificaciones, unidades (lista, una y propietarios) y tipos de unidad; piden su permiso de siempre. Duplicados, importaciones y toda escritura, 403 `core.modulo.deshabilitado`. Una ruta nueva nace sin marca (DEC-212). Prueba: `Pruebas/Integracion/Terceros/LecturaHistoricaTercerosPruebas`.

## Permiso limitado (IT-383, H-29 A, provisional; SPEC-TER-001 §5.2)
`ter.tercero.editar_contacto` cubre solo POST/PUT/DELETE de contactos y direcciones. Esas seis rutas van con `.ConSesion()` y `AdministrarContactosYDirecciones` comprueba (antes de leer el tercero) el limitado **o** `ter.tercero.editar`. Las copias de rol anteriores no reciben el permiso nuevo solas. Asesor de servicio lo recibirá cuando TAL declare su rol. Prueba: `PermisoLimitadoDeTercerosPruebas`.

## Puertos para CRM (IT-412, SPEC-CRM-002 §5, §6.1, §6.6; T-05)
- `IRolesDeTercero` (`RolesDeTerceroEnProceso`): `RegistrarProspectoAsync(empresa, {nombre, telefono?, correo?})` → `Registrado(id)` o `Duplicado(id)`; `AgregarRolAsync` (solo `cliente` y `prospecto`, idempotente: repetir no cambia versión, bitácora ni evento); `RolesAsync`. Corren en la transacción ambiente de quien llama y con su sesión: una empresa distinta a la de la sesión es `core.no_existe`. El permiso lo pide la ruta de CRM; TER deja bitácora (`alta`, `rol_alta`) y evento (`ter.tercero.creado` / `.actualizado`).
- Duplicado: mismo teléfono **solo dígitos** (principal o alterno de un contacto activo, columnas `telefono_clave` de `ter/0003`); gana el más antiguo. Sin identificador fiscal en los datos mínimos; el correo no detecta duplicado. `BuscadorDeDuplicados` (alta completa y `buscar-duplicados`) sigue con teléfono exacto: no se cambió.
- Carrera: las altas de prospecto con teléfono se serializan por empresa con `FOR UPDATE` sobre la ficha «público en general» (se crea si falta) y la búsqueda de duplicado va con `FOR SHARE` para ver lo ya confirmado. Orden de bloqueos: público en general, después el tercero y sus hijos. Sin teléfono (solo correo) no bloquea.
- `ICriteriosDeSegmento` (`CriteriosDeSegmentoEnProceso`): `ListarAsync(empresa, {clasificaciones?, roles?, conUnidades?}, saltar, tomar)`; Y entre criterios, O dentro de uno; solo `activo`, nunca «público en general», orden por nombre e id; `tomar` de 1 a 200. Sin sesión (como `ITerceros`). **Sin «zona»**: TER no la define (pendiente de dato). `conUnidades` = propietario vigente de una unidad `activa`.
- **Recorrido por llave (IT-440, TR2):** `ICriteriosDeSegmento.ListarDespuesDeAsync(empresa, criterios, despuesDeId?, tomar)` devuelve `{elementos, siguienteDespuesDeId?}`: mismos filtros, orden por **id** (no por nombre), sin `COUNT` ni `OFFSET` (se pide `tomar + 1` fila para saber si hay más); `tomar` 1 a 200. Úsalo para recorrer todo un segmento; `ListarAsync` sigue para páginas con total. Medido con 50,000 clientes (lotes de 200): 0.37 s por llave frente a 48 s con `saltar`. `ter_tercero` no tiene sucursal: el aislamiento es por empresa. Sin migración (sirve la llave primaria).
- Pruebas: `RolesDeTerceroPruebas`, `CriteriosDeSegmentoPruebas` (volumen de 100,000 con `PLATAFORMA_VOLUMEN_SEGMENTOS=1`, no corre en la CI). Pendiente: la prueba de volumen de 100,000 (`PLATAFORMA_VOLUMEN_SEGMENTOS=1`) y el `EXPLAIN` se corren en la CI o con el servidor libre.

## Marca «exige unidad» (IT-598, SPEC-VEN-004)
- `ter_condicion_cliente.exige_unidad` (`ter/0004`). `PUT /terceros/{id}/condiciones` con `cliente.exigeUnidad`: ausente o nulo conserva la guardada (la pantalla que no lo envía no la apaga, D2); `true`/`false` la cambian. Permiso `ter.tercero.condiciones` (D1; el §9 dice `ter.tercero.administrar`, que no existe). Bitácora `clienteExigeUnidad`; viaja en `condicionesCliente.exigeUnidad` de `ter.tercero.actualizado`.
- Contrato: `CondicionesDeCliente.ExigeUnidad` (último parámetro, por omisión `false`). VEN la lee ahí, nunca de la tabla.
- **Trampa:** la importación (`PlanDeImportacion`) no toca la columna: crea la fila con `0` y al actualizar la conserva.
