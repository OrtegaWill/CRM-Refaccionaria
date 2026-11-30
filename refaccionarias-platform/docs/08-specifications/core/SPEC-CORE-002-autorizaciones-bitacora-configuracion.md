# SPEC-CORE-002 — Autorizaciones, bitácora, parámetros, folios, módulos y servicios transversales

| | |
|---|---|
| Módulo | CORE |
| Entrega | E1 (avisos en E2) |
| Estado | **Aprobada** el 2026-11-30 por el dueño del producto (DEC-060) |
| Depende de | SPEC-CORE-001 |
| Decisiones | ADR-005, ADR-011 |

## 1. Objetivo

Dar a todos los módulos los mecanismos comunes de control: excepciones autorizadas por otra persona, registro de todo lo sensible, configuración por niveles, folios sin duplicados e idempotencia.

## 2. Alcance

Incluye: Autorización de excepciones; bitácora; parámetros jerárquicos; catálogos generales; series de folios; habilitación de módulos con dependencias; archivos; avisos; tareas programadas; idempotencia; publicación de eventos; respaldo y su estado.

No incluye: Configuración publicada por versiones y licencias (V1); avisos por correo (V1).

## 3. Requisitos, reglas e historias

| Tipo | Identificadores |
|---|---|
| Requisitos | FR-CORE-009 a 017, 021 a 023 |
| Reglas | BR-CORE-003 a 009, 011 a 013 |
| Historias | US-CORE-005 a 013 |
| Casos de uso | UC-CORE-04 a 09 |
| Criterios de aceptación | AC-CORE-03 a 08; AC-INV-05; CP-CORE-54 a 58 |

## 4. Entidades y modelo de datos

`core_autorizacion`, `core_bitacora`, `core_parametro_definicion`, `core_parametro_valor`, `core_moneda`, `core_forma_pago`, `core_motivo`, `core_division_territorial`, `core_serie_folio`, `core_modulo`, `core_modulo_habilitado`, `core_archivo`, `core_archivo_vinculo`, `core_aviso`, `core_tarea_ejecucion`, `core_idempotencia`. Diccionario de datos §11 y §12. Responsabilidad de cada tabla en `05-data-model/catalogo-tablas.md`; convenciones en `05-data-model/modelo-fisico.md`.

## 5. Contratos de API

Convenciones en `04-architecture/catalogo-api.md` §1.

| Operación | Ruta | Permiso |
|---|---|---|
| Autorizaciones | `GET /core/autorizaciones?estado=pendiente`; `POST /{id}/aprobar`, `/rechazar` | El permiso de autorizar de la acción |
| Bitácora | `GET /core/bitacora` | `core.bitacora.consultar` |
| Parámetros y catálogos | `GET`, `PUT /core/parametros`; `GET`, `POST`, `PUT /core/catalogos/{nombre}` | `core.parametro.editar` |
| Series | `GET`, `POST`, `PUT /core/series` | `core.folio.administrar` |
| Módulos | `GET /core/modulos`; `POST /{codigo}/habilitar`, `/deshabilitar` | `core.modulo.habilitar` |
| Archivos | `POST /core/archivos`; `GET /core/archivos/{id}` | El de la entidad vinculada |
| Avisos | `GET /core/avisos`; `POST /{id}/leer` | Sesión |
| Salud y respaldo | `GET /core/salud`; `GET /core/respaldos/estado` | Sin sesión; administrador |

## 6. Flujos

1. Autorización: diagrama de `04-architecture/arquitectura-core.md` §4. La aprobación puede hacerse en la misma terminal (el autorizador captura sus credenciales sin cerrar la sesión del solicitante) o desde la sesión del autorizador.
2. Folio: se obtiene bloqueando la fila de la serie dentro de la transacción del documento.
3. Idempotencia: al inicio de una escritura se busca la clave; si existe con el mismo resumen del cuerpo, se devuelve la respuesta guardada; si el cuerpo difiere, 422.
4. Habilitar módulo: se valida el grafo de dependencias. Deshabilitar: se valida que ningún módulo habilitado lo requiera y que no tenga procesos abiertos; cada módulo expone la consulta de sus procesos abiertos.

## 7. Validaciones

- El autorizador tiene el permiso y el límite suficiente, y no es el solicitante (salvo parámetro).
- Una autorización sirve una vez, para un documento, y vence.
- Valor de parámetro dentro de su rango y en un nivel que admite excepción.
- Archivo de tipo y tamaño permitidos.
- Serie única por sucursal y tipo de documento.

## 8. Excepciones y recuperación

- Autorización vencida: la operación original vuelve a pedirla.
- Tarea programada fallida: registro, reintento según su política y aviso al administrador.
- Respaldo fallido o con más de 24 horas: aviso y estado en rojo.
- Disco sobre 85 %: aviso; al 95 % se rechaza la carga de archivos nuevos, no la operación.

## 9. Seguridad

La bitácora no tiene operaciones de cambio ni borrado. Los valores registrados excluyen contraseñas y secretos. La autoautorización, cuando el parámetro la permite, queda marcada y aparece en un reporte.

## 10. Pruebas

Integración: autorización por tercero, rechazo, autoautorización impedida, límite insuficiente; folios en concurrencia (50 documentos desde 5 conexiones); idempotencia con cuerpo igual y distinto; habilitación con y sin dependencias; deshabilitación con procesos abiertos; resolución de parámetros por nivel. Operación: respaldo y restauración completa con verificación de saldos.

## 11. Plan técnico

| Elemento | Detalle |
|---|---|
| Entidades | `Autorizacion`, `RegistroBitacora`, `ParametroDefinicion`, `ParametroValor`, `SerieFolio`, `Modulo`, `ModuloHabilitado`, `Archivo`, `Aviso`, `ClaveIdempotencia` |
| Contratos | `Core.Contratos.IAutorizaciones`, `IBitacora`, `IParametros`, `IFolios`, `IArchivos`, `IAvisos`, `IModulos`, `ITareasProgramadas`, `IEventos`; interfaz `IDeclaracionModulo` que cada módulo implementa |
| Casos de uso | `SolicitarAutorizacion`, `ResolverAutorizacion`, `ConsultarBitacora`, `EditarParametro`, `DefinirSerie`, `HabilitarModulo`, `DeshabilitarModulo`, `GuardarArchivo`, `PublicarAviso` |
| Infraestructura | Interceptor de bitácora automática en la capa de datos; filtro de idempotencia; ejecutor de tareas; guion de respaldo y verificación |
| Controladores | `AutorizacionesController`, `BitacoraController`, `ParametrosController`, `CatalogosController`, `SeriesController`, `ModulosController`, `ArchivosController`, `AvisosController`, `SaludController` |
| Migraciones | Las tablas listadas; catálogos generales iniciales |
| Interfaz | Diálogo de autorización reutilizable por todos los módulos; consulta de bitácora; pantallas de parámetros, series y módulos; bandeja de avisos; indicador de respaldo |
| Orden | 1) idempotencia y eventos; 2) folios; 3) bitácora; 4) parámetros y catálogos; 5) autorizaciones; 6) módulos; 7) archivos; 8) tareas y respaldo; 9) avisos (E2) |

## 12. Preguntas abiertas

Ninguna cambia el diseño: son valores de parámetros o evaluaciones para una etapa posterior. No impidieron la aprobación (DEC-060). Los valores deben estar definidos antes de liberar; mientras tanto se construye con valores de prueba (`10-sdd/metodologia-sdd.md` §5, regla 4).

1. ¿Se permite la autoautorización en sucursales con un solo responsable? Parámetro apagado por defecto.
2. Metas de respaldo y recuperación (DP-23).
3. Plazo de conservación de la bitácora.

## 13. Aprobación

| Aprobador | Fecha | Decisión |
|---|---|---|
| Dueño del producto | 2026-11-30 | Aprobada (DEC-060) |
