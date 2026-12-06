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
Ofrece `ITerceros` (consulta por lote y por identificador) para VEN, COM, FIN, CRM y POS, `IContactos` e `IUnidades` (consulta, propietario en una fecha y `RegistrarLecturaAsync`: va en la transacción de quien llama, con su sesión; una lectura menor sin `permitirMenor` devuelve la actual sin cambiar nada; un cambio sube `version`, deja bitácora y publica `ter.unidad.actualizada`). `ITerceros.BuscarPorClavesExternasAsync` (lote, sin bloqueo; para FIN §14). Usa de CAT `IListasPrecio` e `IListasPrecioPorClave`, y de CORE `IMonedasPorClave` (por clave; `ExisteActivaAsync` valida el `monedaId` del PUT de condiciones) e `IPeriodosDeReporte` (fechas de vigencia en la zona de la sucursal). La vista única entrega también la sección de un módulo apagado, con `soloLectura` (D-12).

## Tablas (`database/migrations/ter/0001`)
`ter_tercero`, `ter_tercero_rol`, `ter_contacto`, `ter_direccion`, `ter_condicion_cliente`, `ter_condicion_proveedor`, `ter_clasificacion`, `ter_tipo_unidad`, `ter_unidad`, `ter_unidad_propietario` (vigencias). `ter/0002`: `ter_tercero.clave_externa` (única por empresa, sin distinguir mayúsculas) y `ter_importacion`. Las columnas de búsqueda son generadas: no se escriben.

## Orden de bloqueos
El tercero (`FOR UPDATE`) con la `version` esperada, y después sus hijos. Sin otro módulo en medio; el contador de la bandeja de salida va al final de la operación.

## Eventos (SPEC-SYN-002 §13.3; foto completa, versión 1; `FotoDeRegistro.cs`)
- `ter.tercero.creado` y `.actualizado`: el registro completo con roles, contactos, direcciones, condiciones y `versionAnterior`. Cada cambio de un hijo (contacto, dirección, condiciones) publica `.actualizado` del tercero.
- `ter.unidad.creada`, `.actualizada` y `ter.unidad.propietario_cambiado`: la unidad con sus vigencias de propietario.
- Es el único maestro que viaja en ambos sentidos. Ninguna de estas tablas guarda secretos.

## Importación
- `PlanificadorDeImportacion` valida y decide sin escribir; `AplicadorDeImportacion` escribe con bitácora y un evento por tercero; `ImportarTerceros` orquesta (inmediata hasta `Plataforma:Terceros:FilasInmediatas`, 5000; más, en cola). El archivo se borra al terminar.
- La carga real bloquea primero las fichas que resuelve (orden por id). Una llave única tomada a media aplicación revierte toda la carga.
- La inmediata registra «procesando» en otra operación antes de aplicar: `GET /{id}` responde mientras el `POST` sigue abierto (404 mientras aún valida).
- Las opciones se leen al usarse, no en `RegistrarServicios`.
- Un bloqueo mutuo o espera agotada deja la carga `fallida` con un detalle propio; el reintento, o el reenvío con el mismo `id` y archivo por quien la envió, reabre ese registro. Cualquier otro uso del `id` es «Ya se usó».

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
