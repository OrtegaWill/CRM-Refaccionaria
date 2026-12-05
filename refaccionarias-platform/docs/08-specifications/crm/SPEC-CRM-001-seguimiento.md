# SPEC-CRM-001 — Interacciones, tareas y seguimiento

| | |
|---|---|
| Módulo | CRM |
| Entrega | E1 (seguimiento de presupuestos de taller en E2) |
| Estado | **Aprobada** para E1 el 2026-12-03 por delegación del dueño del producto (DEC-165), que la confirma al revisarla |
| Depende de | SPEC-TER-001; opcionales: SPEC-VEN-002, SPEC-TAL-002 |
| Decisiones | DEC-043 |

## 1. Objetivo

Que ningún compromiso con un cliente dependa de la memoria de una persona.

## 2. Alcance

Incluye: Interacciones; tareas con responsable y fecha; recordatorios; sección de interacciones en la vista única; lista de seguimiento de cotizaciones y de presupuestos; tareas automáticas por eventos; dos indicadores.

No incluye: Prospectos, oportunidades, embudo, segmentación y comunicaciones por canales externos (V1 y V2).

## 3. Requisitos, reglas e historias

| Tipo | Identificadores |
|---|---|
| Requisitos | FR-CRM-001 a 006, 014 |
| Reglas | BR-CRM-002, 003, 004 |
| Historias | US-CRM-001 a 004 |
| Casos de uso | UC-CRM-01, 02 |
| Criterios de aceptación | AC-CRM-01, 02, 03; CP-CRM-50, 51 |

## 4. Entidades y modelo de datos

`crm_interaccion` (`tercero_id`, `contacto_id`, `tipo`, `momento`, `resumen`, `autor_id`, `relacionado_tipo`, `relacionado_id`), `crm_tarea` (`tercero_id`, `asunto`, `responsable_id`, `fecha_compromiso`, `estado`, `resultado`, `origen_evento`, `relacionado_tipo`, `relacionado_id`). Responsabilidad de cada tabla en `05-data-model/catalogo-tablas.md`; convenciones en `05-data-model/modelo-fisico.md`.

## 5. Contratos de API

Convenciones en `04-architecture/catalogo-api.md` §1.

| Operación | Ruta | Permiso |
|---|---|---|
| Interacciones | `POST /crm/interacciones`; `GET ?terceroId=` | `crm.actividad.registrar` |
| Tareas | `POST`, `GET ?responsable=&estado=`, `PUT /crm/tareas`; `POST /{id}/cerrar`, `/reasignar` | `crm.actividad.registrar`, `crm.actividad.consultar_todas` |
| Seguimiento | `GET /crm/seguimiento` | `crm.actividad.registrar` |
| Indicadores | `GET /crm/indicadores` | `crm.actividad.consultar_todas` |

## 6. Flujos

1. Registrar una interacción puede crear en el mismo acto una tarea de seguimiento.
2. Recordatorio: tarea diaria que marca vencidas y por vencer; en E1 se muestran al abrir la aplicación; en V1 además generan aviso por bandeja (DEC-209, D17).
3. Lista de seguimiento: CRM pide a VEN (cotizaciones abiertas del usuario) y a TAL (presupuestos sin autorizar y recomendaciones) por contratos opcionales; si el módulo no está, la sección no aparece.
4. Tareas automáticas: al escuchar `ven.cotizacion.creada`, `tal.orden.rechazada`, `tal.recomendacion.registrada` o `tal.orden.entregada`, crea una tarea si el parámetro de ese evento está encendido. Los tres eventos de taller (`tal.orden.rechazada`, `tal.recomendacion.registrada`, `tal.orden.entregada`) no crean tareas en E2: pasan a V1 (DEC-209, D19).

### 6.1 Contrato detallado para construir

Fija lo que falta para programar E1: servidor y pantallas se construyen en paralelo contra este texto. Los nombres de contratos, tablas y rutas ajenas se tomaron del código; lo que **no existe todavía** lleva la marca «nuevo». Lo que el programador descubra que no cuadra se reporta y no se inventa. Las dudas van al final (N = de negocio, T = técnica). **Donde difiera de §2, §4 a §8 o §11, prevalece esta sección.**

#### 1. Alcance de E1

| Entra | Requisito | Historia |
|---|---|---|
| Registrar y consultar interacciones de un tercero | FR-CRM-001 | US-CRM-001 |
| Tareas con responsable y fecha: crear, corregir, reasignar y cerrar con resultado; las propias y las del equipo | FR-CRM-002, BR-CRM-002 | US-CRM-002 |
| Recordatorio en pantalla: «Mis pendientes» al entrar y contador en el menú | FR-CRM-003 | US-CRM-002 |
| Sección «Seguimiento» en la vista única del tercero | FR-CRM-004, FR-TER-009 | US-TER-004 |
| Lista de cotizaciones abiertas, por vencer y recién vencidas, con su último seguimiento | FR-CRM-005 | US-CRM-003 |
| Dos indicadores: tareas vencidas y conversión de cotizaciones | FR-CRM-014, primera mitad | US-CRM-003 |
| Tarea automática por cotización por vencer, con interruptor **apagado** de origen (N1) | §2 de esta especificación | — |

**Queda fuera de E1:**
- **E2:** presupuestos y recomendaciones de taller (FR-CRM-006, US-CRM-004, CP-CRM-51) y toda tarea que nazca de un evento de otro módulo, salvo las de eventos del taller.
- **V1 y V2:** avisos por bandeja (segunda mitad de FR-CRM-003; DEC-209, D17), tareas por `tal.orden.rechazada`, `tal.recomendacion.registrada` y `tal.orden.entregada` (D19), prospectos, oportunidades, embudo, segmentación, los demás indicadores, recordatorio de saldo vencido y de próximo servicio, envío de mensajes e historial de canales externos.
- **No lo pide ningún requisito y no se agrega:** horas en las tareas, prioridades, etiquetas, repetición, adjuntos, comentarios dentro de la tarea, calendario, reabrir una tarea cerrada, exportar y acciones masivas.
- **Perder, convertir o volver a cotizar** siguen siendo de VEN. CRM consulta y enlaza; nunca cambia una cotización (BR-CRM-004). El motivo de pérdida lo pide `POST /ven/cotizaciones/{id}/perder`, no CRM.

#### 2. Dependencias: cómo llega lo de otros módulos

CRM depende solo de TER (`TablaDeModulos`: `new("crm", "Crm", ["ter"])`, sin opcionales; `core_modulo.requiere = 'ter'`, ya sembrado). No referencia `Ventas.Contratos` ni ningún otro módulo de negocio, y ninguno referencia a CRM.

| Necesidad | Contrato | Estado |
|---|---|---|
| Tercero: existe, nombre, estado, público en general | `Terceros.Contratos.ITerceros.ObtenerAsync`, `NombresAsync` | Existe |
| Contacto del tercero: existe, activo y nombre | `Terceros.Contratos.IContactos` (nuevo) | Lo implementa TER sobre `ter_contacto` |
| Cotizaciones abiertas, su estado y sus cierres | `Terceros.Contratos.IDocumentosPorSeguir` (nuevo) | Lo implementa VEN; en E2, también TAL |
| Sección de la vista única | `Terceros.Contratos.ISeccionHistorialTercero` | Existe; la implementa CRM |
| Nombres de usuarios | `Core.Contratos.IUsuarios.ObtenerAsync` | Existe |
| Quién puede ser responsable en una sucursal | `Core.Contratos.IUsuariosConPermiso` (nuevo) | Lo implementa CORE |
| Módulo habilitado, con sesión | `Core.Contratos.IModulosHabilitados` | Existe |
| Módulo habilitado, sin sesión (tarea programada) | `Core.Contratos.IModulosDeEmpresa` (nuevo) | Lo implementa CORE |
| Fecha local, periodo, parámetros, bitácora, eventos, tareas | `IZonaDeLaSucursal`, `IPeriodosDeReporte`, `IParametros`, `IBitacora` y `EscritorDeBitacora`, `IEventos`, `ITareasProgramadas`, `ISucursales` | Existen |

El puerto de documentos vive en TER, como `ISeccionHistorialTercero`: VEN ya depende de TER y CRM también, así que no nace ninguna dependencia nueva ni un ciclo. Sustituye a `Ventas.Contratos.ICotizacionesAbiertas` y a `Taller.Contratos.IPresupuestosPendientes` de §11, que no existen y obligarían a CRM a conocer a VEN y a TAL (T1).

```csharp
// Terceros.Contratos, archivos nuevos. Terceros.Contratos solo referencia a Compartido: aquí no entran tipos de Core.Contratos.
record ContactoResumen(Guid Id, Guid TerceroId, string Nombre, bool Activo);
interface IContactos { Task<IReadOnlyDictionary<Guid, ContactoResumen>> ObtenerAsync(Guid empresaId, IReadOnlyCollection<Guid> contactoIds, CancellationToken ct); }

record AlcanceDeSeguimiento(Guid EmpresaId, Guid SucursalId, Guid? SoloResponsableId);
enum VistaDeSeguimiento { Abiertos, PorVencer, Vencidos }
record FiltroDeSeguimiento(VistaDeSeguimiento Vista, DateOnly Hoy, int DiasPorVencer, int DiasVencidos, Guid? ResponsableId, Guid? TerceroId);
record DocumentoPorSeguir(Guid Id, string Folio, Guid TerceroId, string TerceroNombre, Guid? ResponsableId, decimal Importe, string Moneda, DateOnly? VigenteHasta, string Estado);
record PaginaDeDocumentosPorSeguir(int Total, IReadOnlyList<DocumentoPorSeguir> Elementos);
record PeriodoDeCierres(DateOnly Desde, DateOnly Hasta, DateTimeOffset Inicio, DateTimeOffset FinExcluido, DateOnly Hoy);
record CierresDeDocumentos(int Convertidos, int Vencidos, int Perdidos);

interface IDocumentosPorSeguir
{
    string Modulo { get; }             // "ven"
    string Tipo { get; }               // "ven.cotizacion" (CotizacionDeOrigen.TipoDeOrigen)
    string Titulo { get; }             // "Cotizaciones"
    string PermisoRequerido { get; }   // PermisosDeVentas.CotizacionCrear
    string PermisoVerTodos { get; }    // PermisosDeVentas.CotizacionConsultarTodas
    Task<PaginaDeDocumentosPorSeguir> ListarAsync(AlcanceDeSeguimiento alcance, FiltroDeSeguimiento filtro, int saltar, int tomar, CancellationToken ct);  // tomar = 0: solo el total
    Task<IReadOnlyDictionary<Guid, DocumentoPorSeguir>> ObtenerAsync(AlcanceDeSeguimiento alcance, IReadOnlyCollection<Guid> ids, CancellationToken ct);   // en cualquier estado
    Task<CierresDeDocumentos> CierresAsync(AlcanceDeSeguimiento alcance, PeriodoDeCierres periodo, CancellationToken ct);
}

// Core.Contratos, archivo nuevo.
interface IUsuariosConPermiso
{
    // Solo usuarios activos. Los permisos se evalúan con EvaluadorDePermisos, igual que en IAlcanceDeConsulta.
    Task<(IReadOnlyList<UsuarioResumen> Usuarios, int Total)> ListarAsync(Guid empresaId, Guid sucursalId, string permiso, string? q, int saltar, int tomar, CancellationToken ct);
    Task<IReadOnlySet<Guid>> FiltrarAsync(Guid empresaId, Guid sucursalId, string permiso, IReadOnlyCollection<Guid> usuarioIds, CancellationToken ct);
}
interface IModulosDeEmpresa { Task<bool> EstaHabilitadoAsync(Guid empresaId, string codigoModulo, CancellationToken ct); }
```

- **Implementaciones sin sesión.** Los contratos nuevos reciben empresa, sucursal y alcance como datos y no leen la sesión, porque también los llama la tarea programada. CRM arma el alcance con la sesión o con la sucursal que recorre, nunca con lo que envía el cliente. Son de solo lectura, sin transacción propia ni bloqueos.
- **Qué devuelve VEN.** Responsable = `ven_cotizacion.creado_por`; importe = `total`; nombre = la copia `cliente_nombre`. `Abiertos`: `estado = 'abierta'` y `vigente_hasta >= Hoy`. `PorVencer`: lo mismo, con `vigente_hasta <= Hoy + DiasPorVencer`. `Vencidos`: `vigente_hasta` entre `Hoy − DiasVencidos` y `Hoy − 1`, con `estado = 'vencida'`, o `'abierta'` si la tarea de VEN aún no corrió; en ese caso responde `Estado = "vencida"`. **Decide la fecha, no la tarea.** Orden: `Abiertos` y `PorVencer`, `vigente_hasta`, `id`; `Vencidos`, `vigente_hasta DESC`, `id DESC`. Una convertida en parte sigue abierta (SPEC-VEN-002) y aparece. No viajan líneas, costo ni margen. Usa los índices por `estado, vigente_hasta` y `creado_por` de `ven/0002`.
- **CRM usa una fuente** solo si su `Modulo` está habilitado y el usuario tiene su `PermisoRequerido`. Las registradas se ordenan por `Tipo`. `SoloResponsableId` es el usuario de la sesión, salvo que tenga a la vez `crm.actividad.consultar_todas` y el `PermisoVerTodos` de la fuente. Así nadie ve por CRM una cotización que VEN le negaría.

#### 3. Entidades, estados y transiciones

- **Interacción.** Lo que se habló. No tiene estados: se registra y **no se edita ni se borra** (N6). Un error se aclara con otra interacción. El autor es quien tiene la sesión (`creado_por`); nadie registra a nombre de otro.
- **Tarea.** `abierta` → `cerrada`, y nada más. Cerrada es definitiva: si hace falta volver, se crea otra. `vencida`, `hoy` y `porVencer` **no son estados**: se derivan de `fecha_compromiso` y la fecha local de la sucursal (`IZonaDeLaSucursal`), así que son correctos aunque la tarea programada no corra.

| Situación de una tarea abierta (`vencimiento`) | Condición |
|---|---|
| `vencida` | `fecha_compromiso < hoy` |
| `hoy` | `fecha_compromiso = hoy` |
| `porVencer` | `hoy < fecha_compromiso <= hoy + crm.recordatorio_dias` |
| `aTiempo` | Después |

| Transición | Quién | Condición |
|---|---|---|
| Crear → `abierta` | `crm.actividad.registrar` | Tercero, asunto, responsable que pueda atender y fecha de hoy en adelante (BR-CRM-002) |
| Corregir asunto o fecha | El responsable, o `registrar` con `consultar_todas` | `abierta`; la fecha nueva, de hoy en adelante; sin cambiarla, una vencida sí admite corregir el asunto |
| Reasignar | Los mismos | `abierta`; el nuevo responsable puede atender y es distinto del actual |
| `abierta` → `cerrada` | Los mismos | `resultado` con texto |
| `abierta` → `cerrada` por el sistema | Tarea programada | Solo las de origen `automatica`, cuando su documento quedó `convertida` o `perdida` |

«Puede atender»: usuario activo con `crm.actividad.registrar` en la sucursal de la tarea (`IUsuariosConPermiso`).

#### 4. Tablas

Migración `database/migrations/crm/0001_interacciones_y_tareas.sql`. Convenciones de `modelo-fisico.md`: InnoDB, `utf8mb4_0900_ai_ci`, fechas en hora universal, sin disparadores ni borrado en cascada. El servidor genera los identificadores (`IGeneradorIdentificador`).

**`crm_interaccion`**

| Columna | Tipo | Nota |
|---|---|---|
| `id` | `BINARY(16)` PK | |
| `empresa_id`, `sucursal_id` | `BINARY(16)` NOT NULL | De la sesión. FK a `core_empresa` y `core_sucursal` |
| `tercero_id` | `BINARY(16)` NOT NULL | FK a `ter_tercero` (permitida: dependencia obligatoria) |
| `contacto_id` | `BINARY(16)` NULL | Sin FK: `modelo-logico.md` §8 no admite una hacia `ter_contacto`. Se valida con `IContactos` al registrar (decisión del coordinador, IT-060) |
| `tipo` | `VARCHAR(20)` NOT NULL | CHECK: `nota`, `llamada`, `visita`, `mensaje`, `queja` (N2) |
| `momento` | `DATETIME(3)` NOT NULL | Cuándo ocurrió |
| `resumen` | `VARCHAR(2000)` NOT NULL | CHECK: no vacío al recortar |
| `relacionado_tipo` | `VARCHAR(40)` `utf8mb4_bin` NULL | Opaco, por ejemplo `ven.cotizacion` |
| `relacionado_id`, `relacionado_folio` | `BINARY(16)` NULL, `VARCHAR(40)` `utf8mb4_bin` NULL | Sin FK (referencia genérica). El folio es copia, para leer la historia sin VEN |
| `creado_en`, `creado_por`, `dispositivo_id` | `DATETIME(3)` NOT NULL, `BINARY(16)` NOT NULL, `BINARY(16)` NULL | `creado_por` es el autor; FK a `core_usuario` |

- CHECK: las tres columnas `relacionado_*` van todas o ninguna.
- Índices: `ix_crm_interaccion_tercero` (`empresa_id, tercero_id, momento, id`), `ix_crm_interaccion_relacionado` (`empresa_id, relacionado_tipo, relacionado_id, momento, id`) y uno por cada FK sin índice que empiece por ella (`sucursal_id`, `tercero_id`, `contacto_id`, `creado_por`).

**`crm_tarea`**

| Columna | Tipo | Nota |
|---|---|---|
| `id`, `empresa_id`, `sucursal_id`, `tercero_id` | `BINARY(16)` NOT NULL | Como arriba. La sucursal es la de la sesión que la creó y no cambia |
| `asunto` | `VARCHAR(200)` NOT NULL | CHECK: no vacío |
| `responsable_id` | `BINARY(16)` NOT NULL | FK a `core_usuario` |
| `fecha_compromiso` | `DATE` NOT NULL | Fecha local de la sucursal |
| `estado` | `VARCHAR(20)` NOT NULL DEFAULT `'abierta'` | CHECK: `abierta`, `cerrada` |
| `resultado` | `VARCHAR(1000)` NULL | |
| `cerrada_en`, `cerrada_por` | `DATETIME(3)` NULL, `BINARY(16)` NULL | `cerrada_por` nulo si la cerró el sistema; FK a `core_usuario` |
| `origen` | `VARCHAR(20)` NOT NULL DEFAULT `'manual'` | CHECK: `manual`, `automatica` |
| `origen_clave` | `VARCHAR(160)` `utf8mb4_bin` NULL | Lo que impide duplicar una automática (punto 7) |
| `relacionado_tipo`, `relacionado_id`, `relacionado_folio` | Como en `crm_interaccion` | |
| `vencida_avisada_para` | `DATE` NULL | La `fecha_compromiso` para la que ya se publicó `crm.tarea.vencida` |
| `creado_en`, `creado_por`, `dispositivo_id`, `actualizado_en`, `actualizado_por`, `version` | Comunes | `creado_por` nulo en una automática; `version` empieza en 1 |

- CHECK: `(estado = 'cerrada') = (resultado IS NOT NULL AND cerrada_en IS NOT NULL)`; una abierta no tiene `cerrada_por`; `(origen = 'automatica') = (origen_clave IS NOT NULL)`; las tres `relacionado_*`, todas o ninguna; `version >= 1`.
- Única: `uq_crm_tarea_empresa_id_origen_clave` (`empresa_id, origen_clave`); los nulos no chocan.
- Índices: `ix_crm_tarea_responsable` (`empresa_id, sucursal_id, responsable_id, estado, fecha_compromiso, id`), `ix_crm_tarea_vencimiento` (`empresa_id, sucursal_id, estado, fecha_compromiso, id`), `ix_crm_tarea_tercero` (`empresa_id, tercero_id, creado_en, id`), `ix_crm_tarea_relacionado` (`empresa_id, relacionado_tipo, relacionado_id, estado`) y uno por cada FK sin índice propio. Los nombres son cortos porque MySQL admite 64 caracteres.

**Privilegios de la cuenta de operar** (`Crm.Contratos/TablasDeCrm.cs`, registrada en `Anfitrion.Sucursal/Arranque/CuentasDeBaseDeDatos.cs`): `crm_interaccion`, `Leer | Insertar`; `crm_tarea`, `Leer | Insertar | Actualizar`. Ninguna admite `Borrar`.

**Parámetros** (`core_parametro_definicion`, en la misma migración; niveles `empresa,sucursal`):

| Código | Tipo y límites | Omisión | Para |
|---|---|---|---|
| `crm.recordatorio_dias` | entero, 0 a 30 | 1 | Días antes de la fecha en que algo está «por vencer». Con 1 coincide con `porVencer` de `GET /ven/cotizaciones` (hoy o mañana) y con AC-CRM-02 |
| `crm.seguimiento_vencidas_dias` | entero, 0 a 365 | 30 | Días que una cotización vencida sigue en la lista (N5) |
| `crm.tarea_automatica_por_vencer` | lógico | `false` | Crear la tarea automática (N1) |

**Tipo de PC:** una migración `syn/` con el siguiente número libre agrega `crm` en `syn_tipo_dispositivo_modulo` para Mostrador y Caja, con el patrón de `syn/0006`. Administración ya admite todo (T5).

#### 5. Rutas

Base `/api/v1/crm`. Convenciones de `catalogo-api.md` §1 y de la skill `modulo-backend`. Toda escritura lleva `.Idempotente()`. Ninguna ruta acepta `empresaId` ni `sucursalId`. Todas responden `Cache-Control: no-store`. Las rutas marcadas «sesión» se mapean con `.ConSesion()` y el caso de uso exige **uno** de los dos permisos; sin ninguno, 403 `core.permiso.denegado`. Un campo desconocido o de otro tipo, 400 `core.peticion_mal_formada`.

| # | Ruta | Permiso | Responde |
|---|---|---|---|
| 1 | `POST /interacciones` | `crm.actividad.registrar` | 201 `{ interaccion, tarea }` |
| 2 | `GET /interacciones?terceroId&tipo&relacionadoId&desde&hasta&pagina&tamano` | Sesión | 200, página de `Interaccion` |
| 3 | `GET /interacciones/{id}` | Sesión | 200 `Interaccion` |
| 4 | `POST /tareas` | `crm.actividad.registrar` | 201 `Tarea` |
| 5 | `GET /tareas?alcance&responsableId&sinResponsable&estado&vencimiento&terceroId&pagina&tamano` | Sesión | 200, página de `Tarea` |
| 6 | `GET /tareas/{id}` | Sesión | 200 `Tarea` |
| 7 | `PUT /tareas/{id}` | `crm.actividad.registrar` | 200 `Tarea` |
| 8 | `POST /tareas/{id}/reasignar` | `crm.actividad.registrar` | 200 `Tarea` |
| 9 | `POST /tareas/{id}/cerrar` | `crm.actividad.registrar` | 200 `Tarea` |
| 10 | `GET /responsables?q&pagina&tamano` | `crm.actividad.registrar` | 200, página de `{ id, nombre }` |
| 11 | `GET /pendientes` | Sesión | 200 `Pendientes` |
| 12 | `GET /seguimiento?tipo&vista&responsableId&terceroId&pagina&tamano` | Sesión | 200 `Seguimiento` |
| 13 | `GET /indicadores?desde&hasta` | `crm.actividad.consultar_todas` | 200 `Indicadores` |

Sin `DELETE`; `PUT` sobre una interacción responde 405 `core.ruta.metodo_no_permitido`.

**Objetos** (enumerados en camelCase; un dato opcional sin valor va en `null`)
- `Persona` = `{ id, nombre }`. `Relacionado` = `{ tipo, id, folio }`.
- `Interaccion` = `{ id, tercero: Persona, contacto: Persona|null, tipo, momento, resumen, autor: Persona, relacionado: Relacionado|null, creadaEn }`.
- `Tarea` = `{ id, tercero: Persona, asunto, responsable: Persona, fechaCompromiso: "AAAA-MM-DD", estado, vencimiento: "vencida"|"hoy"|"porVencer"|"aTiempo"|null, resultado, cerradaEn, cerradaPor: Persona|null, origen, relacionado: Relacionado|null, creadaPor: Persona|null, creadaEn, version }`. `vencimiento` es `null` si está cerrada.

**1. Registrar una interacción**
- **Cuerpo:** `{ terceroId, contactoId?, tipo, momento?, resumen, relacionado?: { tipo, id }, tarea?: { asunto, responsableId?, fechaCompromiso } }`.
- **Efecto, en una transacción:** inserta la interacción y, si viene `tarea`, la tarea del mismo tercero y relacionado. Si la tarea no es válida, no se guarda ninguna de las dos. `momento` ausente = ahora; puede ser pasado y no futuro (se toleran 5 minutos, por el reloj de la PC). `responsableId` ausente = quien registra.
- **Validaciones:** las de «Reglas comunes», más contacto activo del mismo tercero.

**4. Crear una tarea.** Cuerpo `{ terceroId, asunto, responsableId?, fechaCompromiso, relacionado?: { tipo, id } }`. Se puede asignar a otra persona (N9).

**Reglas comunes de 1 y 4**
- Tercero de la empresa, con cualquier rol. Inexistente o de otra empresa, 422 `crm.tercero.no_valido`; «público en general» (`EsPublicoGeneral`), 422 `crm.tercero.publico_general`, porque no hay a quién dar seguimiento. Un tercero inactivo o bloqueado sí se admite: se le puede atender una queja o cobrar.
- `relacionado.tipo` debe ser el `Tipo` de una fuente disponible para el usuario, y el documento, visible para él y del mismo tercero. Si no, 422 `crm.relacionado.no_valido`, sin decir cuál de las tres falló. El folio lo pone el servidor.
- Los textos se recortan. Vacío o más largo que su columna, 422 `core.datos_invalidos` con todos los campos en `detalle`.

**5. Listar tareas**
- `alcance=mias` (omisión): `responsable_id` = la sesión. `alcance=equipo`: todas las de la sucursal; exige `crm.actividad.consultar_todas`, si no, 403 `core.permiso.denegado`.
- `responsableId` y `sinResponsable=true` solo con `alcance=equipo`; con `mias`, 422 `core.datos_invalidos`. `sinResponsable`: abiertas cuyo responsable ya no puede atender. Se toman los responsables distintos de las tareas abiertas y se pasan por `FiltrarAsync`.
- `estado` = `abierta` (omisión) o `cerrada`. `vencimiento` = `vencida`, `hoy` o `porVencer`, solo con abiertas.
- Orden: abiertas, `fecha_compromiso`, `id`; cerradas, `cerrada_en DESC`, `id DESC`.

**7. Corregir.** `{ asunto?, fechaCompromiso?, version }`; un campo ausente no cambia. Ni el tercero, ni el relacionado, ni el responsable se cambian aquí. Cambiar la fecha deja `vencida_avisada_para` en nulo, para volver a avisar. Sin cambios reales responde 200 sin subir `version` ni publicar.

**8. Reasignar.** `{ responsableId, version }`. Quien reasigna su tarea deja de verla en «Mis tareas»; la respuesta la trae por última vez.

**9. Cerrar.** `{ resultado, version }`. Cerrar no crea una interacción: el resultado ya se lee en la historia del tercero. Para dejar otro compromiso se usa la ruta 1 con `tarea`.

**Orden en 7, 8 y 9:** `SELECT … FOR UPDATE` de la tarea por `id`, `empresa_id` y `sucursal_id`; visibilidad (404 si es ajena); estado (409 `crm.tarea.transicion_invalida`); `version` (409 `core.version_obsoleta`); validaciones; escritura; bitácora y evento. Una sola fila bloqueada: no hay orden que cuidar con otros módulos.

**11. Pendientes** = `{ fecha, vencidas, paraHoy, porVencer, primeras: [ Tarea ], documentos: [ { tipo, titulo, porVencer } ], equipo?: { vencidas, sinResponsable } }`. Todo es **propio**, aunque el usuario pueda ver a los demás; `primeras` trae hasta cinco abiertas con fecha hasta `hoy + crm.recordatorio_dias`, de la más antigua a la más nueva. `equipo` viaja solo con `consultar_todas` (UC-CRM-01: la vencida también la ve su gerente). Es la ruta del contador: tres consultas por índice más una por fuente, sin nombres que no se muestren. Si una fuente falla, se omite y el resto se entrega.

**12. Seguimiento** = `{ fuentes: [ { tipo, titulo } ], tipo, vista, datos: [ Fila ], pagina, tamano, total }`. `Fila` = `{ tipo, id, folio, tercero: Persona, responsable: Persona|null, importe, moneda, vigenteHasta, estado, porVencer, ultimaInteraccion: { id, tipo, momento, autor: Persona }|null, tareaAbierta: { id, asunto, fechaCompromiso, vencimiento }|null }`.
- `tipo` ausente = la primera fuente disponible; una desconocida o no disponible, 422 `core.datos_invalidos`. Sin fuentes: 200 con `fuentes: []`, `tipo: null` y `datos: []`. No es un error.
- `vista` = `abiertos` (omisión), `porVencer` o `vencidos`. `responsableId` ajeno sin ver a todos, 403 `core.permiso.denegado`.
- La fuente pagina y ordena. CRM agrega lo suyo con **una** consulta por tabla para los identificadores de la página: la interacción más reciente por `momento`, `id`, y la tarea abierta de fecha más próxima. `tareaAbierta` incluye las de otra persona, para que dos no llamen al mismo cliente.

**13. Indicadores** = `{ periodo: { desde, hasta, zona }, tareas: { abiertas, vencidas, porResponsable: [ { responsable: Persona, abiertas, vencidas } ] }, documentos: [ { tipo, titulo, convertidas, vencidas, perdidas, cerradas, conversion } ] }`.
- `tareas` es **al momento** y de la sucursal de la sesión; `porResponsable` va por `vencidas` descendente, luego nombre e `id`. Suma exacta: Σ `porResponsable` = totales.
- `documentos` es del periodo, con las dos fechas obligatorias e inclusivas (`IPeriodosDeReporte`) y hasta 366 días; si no, 422 `core.datos_invalidos`. `cerradas` = convertidas + vencidas + perdidas; `conversion` = 100 × convertidas ÷ cerradas, con dos decimales, mitad hacia arriba, y `null` si `cerradas` es cero. Se omite la fuente sin su `PermisoVerTodos`.
- **Fecha de cierre, en VEN:** `convertida`, el día local de `actualizado_en`; `vencida`, o `abierta` con vigencia pasada, el día siguiente a `vigente_hasta`; `perdida`, el menor entre el día local de `actualizado_en` y el siguiente a `vigente_hasta`. Así, marcar hoy como perdida una cotización que venció el mes pasado la cambia de renglón, pero no la mueve de mes ni cambia la conversión. VEN toma las candidatas por rango, sin aplicar funciones a la columna, y calcula el día de las perdidas en memoria con la zona de la sucursal. Si `EXPLAIN` muestra que recorre la tabla, agrega un índice en una migración `ven/` nueva.

**Errores**

| HTTP | `codigo` | Cuándo |
|---|---|---|
| 400 | `core.peticion_mal_formada` | JSON, identificador o fecha ilegible; falta `terceroId` en la ruta 2 |
| 403 | `core.permiso.denegado`, `core.modulo.deshabilitado`, `syn.dispositivo.modulo_no_admitido` | Sin permiso; CRM deshabilitado (en escritura; D-12, DEC-204); el tipo de PC no lo admite |
| 404 | `core.no_existe` | Tarea o interacción inexistente, de otra empresa o no visible; tercero ajeno en la ruta 2 |
| 409 | `crm.tarea.transicion_invalida` | La tarea ya está cerrada |
| 409 | `core.version_obsoleta` | Otra persona la cambió |
| 409, 422 | `core.idempotencia.en_proceso`, `core.idempotencia.cuerpo_distinto` | Los del filtro de idempotencia |
| 422 | `core.datos_invalidos` | Faltan asunto o `fechaCompromiso` (AC-CRM-01), texto largo, tipo o filtro no admitido, momento futuro |
| 422 | `crm.tarea.fecha_pasada` | `fechaCompromiso` anterior a hoy |
| 422 | `crm.tarea.responsable_no_valido` | Inactivo, sin permiso en la sucursal, o el mismo al reasignar |
| 422 | `crm.tarea.resultado_requerido` | Cerrar sin resultado |
| 422 | `crm.tercero.no_valido`, `crm.tercero.publico_general`, `crm.contacto.no_valido`, `crm.relacionado.no_valido` | Referencias que no sirven |

#### 6. Permisos, aislamiento y qué ve cada quien

`DeclaracionCrm` (código `crm`, `Dependencias: ["ter"]`) declara dos permisos, los de `permisos.md` §3.4:

| Permiso | Roles de origen |
|---|---|
| `crm.actividad.registrar` | Administrador de empresa, Gerente de sucursal, Supervisor, Vendedor, Administrativo |
| `crm.actividad.consultar_todas` | Administrador de empresa, Gerente de sucursal, Supervisor, Dirección (consulta) |

Los roles de taller llegan en E2. El administrador trae `registrar` porque `RolesDeOrigenPruebas` exige que traiga todo permiso declarado; para él la matriz es un mínimo.

| Quién | Interacciones | Tareas | Cotizaciones | Indicadores |
|---|---|---|---|---|
| Vendedor (`registrar`) | Las de cualquier tercero de la empresa, de cualquier autor (N3) | Las que tiene a cargo: ver, corregir, reasignar y cerrar. Las de otros, solo como renglón en la historia del tercero | Las suyas | No |
| Supervisor y gerente (los dos permisos) | Igual | Todas las de la sucursal, también escribir | Todas, por `ven.cotizacion.consultar_todas` | Sí |
| Dirección (`consultar_todas`) | Lee | Lee las de la sucursal | Solo con los permisos de VEN; de origen no los tiene | Tareas; cotizaciones, con los permisos de VEN |
| Sin ninguno | Nada: 403, sin menú, panel ni sección | | | |

- **Aislamiento (BR-CORE-001 y 002).** Todo `SELECT` y `UPDATE` lleva `empresa_id`. Las tareas llevan además `sucursal_id`, siempre. Las interacciones se guardan con su sucursal y se leen por empresa, porque el tercero es de la empresa (nivel E en `catalogo-tablas.md`).
- Una tarea ajena responde 404, no 403: no se revela que existe. Quien la creó para otra persona tampoco la ve después en sus listas.

#### 7. Eventos, tarea programada y orden

**Publica** (constantes en `EventosDeCrm`; `IEventos`, versión 1, en la transacción del cambio y con la foto completa de la fila, DEC-139):

| Evento | Cuándo | Cuerpo |
|---|---|---|
| `crm.interaccion.registrada` | Ruta 1 | Todas las columnas de `crm_interaccion`, en camelCase |
| `crm.tarea.creada` | Rutas 1 y 4, y la automática | Todas las de `crm_tarea` |
| `crm.tarea.actualizada` | Corregir y reasignar, si algo cambió | Ídem, con `versionAnterior` |
| `crm.tarea.cerrada` | Cerrar, también por el sistema | Ídem, con `versionAnterior` |
| `crm.tarea.vencida` | La tarea programada, una vez por tarea y fecha compromiso | Ídem |

En la ruta 1 con tarea, `crm.interaccion.registrada` va antes que `crm.tarea.creada`, con el mismo `operacionId`. Una repetición idempotente no publica nada. La tarea programada publica con la empresa y la sucursal que recorre, sin usuario ni PC.

**Consume: ninguno en E1** (T2). Hoy no existe la entrega de eventos a otro módulo de la misma sucursal (SPEC-SYN-002 T4), y la lista necesita el estado de este momento, que el puerto da sin copiar datos. Cuando exista la entrega, rigen estas reglas (las tareas por eventos del taller son V1, no E2; DEC-209, D19):
- **Idempotencia:** `origen_clave` = identificador del evento. La inserción que choca con la llave única se da por hecha.
- **Orden:** por `secuencia` de la sucursal, con un cursor propio que avanza en la misma transacción que crea la tarea.
- **Un evento atrasado no resucita nada:** antes de crear se pregunta el estado actual a la fuente.

**Tarea programada `crm.tareas.revisar`** (`BackgroundService` en `Crm.Api`, con el patrón de `TareaDeVencimientoDeCotizaciones`). Corre al minuto de arrancar y cada 60 minutos (`Plataforma:Crm:MinutosEntreVueltas`; `Plataforma:Crm:TareasProgramadas = false` la apaga) y registra su resultado con `ITareasProgramadas`. Recorre las sucursales activas (`ISucursales.ListarTodasAsync`) con CRM habilitado (`IModulosDeEmpresa`), cada una con su fecha local, en lotes de 200 y **cada tarea en su transacción**:
1. **Vencidas.** Las `abierta` con `fecha_compromiso < hoy` y `vencida_avisada_para` nulo o distinto de su fecha. Bloquea la fila, vuelve a comprobar, guarda la fecha y publica. No sube `version`: no debe causar un 409 a quien la está editando.
2. **Automáticas por crear,** solo con `crm.tarea_automatica_por_vencer`. Por cada fuente habilitada, su vista `PorVencer`. Crea la tarea si el documento no tiene ninguna interacción ni tarea abierta, el tercero no es público en general y su responsable puede atender; si no puede, no la crea y lo cuenta en el detalle. Asunto: «Dar seguimiento a {folio}: vence el {dd/MM/aaaa}». Fecha compromiso: la de vigencia. `origen_clave` = `{tipo}.por_vencer:{id}:{vigenteHasta}`: dos vueltas a la vez dejan una sola; una cotización corregida, con vigencia nueva, puede generar otra.
3. **Automáticas por cerrar,** aunque el interruptor ya esté apagado. Las `automatica` abiertas cuyo documento está `convertida` o `perdida` (`ObtenerAsync`) se cierran con «{folio} quedó {estado}.» Si el documento venció, siguen abiertas: todavía se puede volver a cotizar. Si la fuente no está habilitada, no se tocan.

Un fallo en una sucursal o en una fuente no detiene a las demás. Repetir la vuelta no cambia nada.

**Bitácora (BR-CORE-003):** alta de interacción y de tarea, corrección, reasignación y cierre, con valor anterior y nuevo de responsable, fecha, estado y tipo. **Nunca el texto** de `resumen`, `asunto` ni `resultado`: solo qué campos cambiaron. La bitácora la lee otra gente y no se puede borrar.

#### 8. Datos personales

- **Se guarda:** lo que la persona escribe sobre la conversación, con quién fue (identificador del contacto), quién la registró y cuándo. La finalidad es el seguimiento comercial (`diccionario-datos.md` §18).
- **No se guarda:** teléfono, correo ni dirección (se leen en TER), copia del nombre del tercero o del contacto, grabaciones, fotografías ni archivos. CRM no implementa `IEntidadConArchivos`.
- **No sale por otro lado:** los textos no van a la bitácora, al registro técnico, a mensajes de error ni a la dirección de la página. La aplicación no guarda borradores en el navegador ni permite que el trabajador de servicio conserve respuestas de `/crm`. Sí quedan hasta 24 horas en `core_idempotencia` y viajan en los eventos propios, hacia el central de la misma empresa: es el mismo dato en su otra copia.
- **Al capturar,** bajo el campo: «Escriba solo lo necesario para dar seguimiento. No anote números de tarjeta, contraseñas ni datos de salud.» El sistema no revisa el contenido.
- **Registrar no es permiso para enviar.** `ter_contacto.consentimiento_comunicaciones` no se consulta en E1, porque no se envía nada (NFR-PRO-02 es V1). **Conservación y borrado:** N8.

#### 9. Vista única del tercero

`HistorialDeSeguimiento : ISeccionHistorialTercero`, con `Modulo` `crm`, `Titulo` «Seguimiento» y `PermisoRequerido` `crm.actividad.registrar`. Una sola sección, con interacciones y tareas de la empresa y de la sucursal de la sesión (DEC-209, H5; la sucursal no se recibe del cliente, BR-CORE-002), de la más reciente a la más antigua (`UNION ALL` con límite en cada rama, desempate por `id`).

| `ElementoDeHistorial` | Interacción | Tarea |
|---|---|---|
| `Tipo`, `Fecha` | `interaccion`, `momento` | `tarea`, `creado_en` |
| `Folio`, `Importe` | `relacionado_folio`, `null` | `relacionado_folio`, `null` |
| `Resumen` | «Llamada: » y los primeros 200 caracteres | «Tarea: {asunto}. Para el {dd/MM/aaaa}» y, cerrada, los primeros 200 del resultado |
| `Estado` | `registrada` | `abierta`, `vencida` o `cerrada` |

#### 10. Pantallas

Bandera nueva `crm`, apagada hasta que su servidor esté en `main`. Código en `app/crm/` y `nucleo/crm/`. Reglas de la skill `pantalla-frontend` y de `diseno-interfaz.md`.

| Pantalla | Qué tiene |
|---|---|
| **Sección «Seguimiento»** (`/seguimiento`, prefijo `crm.` en `DATOS_SECCIONES`) | Subsecciones «Mis tareas», «Cotizaciones» (solo si hay fuentes), «Equipo» e «Indicadores» (con `consultar_todas`). Entra a la primera que la persona pueda ver |
| **Mis tareas** (`/seguimiento/tareas`) | Segmentado «Vencidas», «Hoy», «Por vencer», «Todas las abiertas» y «Cerradas», con su número en los tres primeros. Tabla: fecha, asunto, cliente, relacionado y situación, con insignia y texto, no solo color. El renglón abre un panel con «Cerrar», «Corregir» y «Reasignar» |
| **Cotizaciones** (`/seguimiento/cotizaciones`) | Segmentado «Abiertas», «Por vencer» y «Vencidas». Tabla: folio, cliente, importe, vigencia, último seguimiento («Sin seguimiento» si no hay) y tarea abierta. Filtro de vendedor si ve a todos. Acciones: «Registrar seguimiento» y «Abrir cotización», donde se convierte, se pierde o se hace otra |
| **Equipo** (`/seguimiento/equipo`) | La tabla de tareas con responsable, filtro por persona y «Sin responsable activo», desde donde se reasigna |
| **Indicadores** (`/seguimiento/indicadores`) | Dos tarjetas (tareas vencidas y conversión), tabla por responsable y periodo, que abre en el mes en curso. Sin gráficas |
| **Panel de registro** (lateral, uno solo) | Se abre desde la ficha del tercero, la lista de cotizaciones y una tarea. Tipo, contacto, cuándo, qué se habló y «Dejar una tarea», que despliega asunto, fecha y responsable. Con cliente y relacionado ya puestos |
| **Ficha del tercero** | Pestaña «Seguimiento»: interacciones completas en línea de tiempo y botón «Registrar». El historial existente muestra la sección del punto 9 sin cambios |
| **Inicio** | Panel «Mis pendientes»: los tres números, las primeras cinco tareas y las cotizaciones por vencer. Con `equipo`, un renglón «El equipo tiene N vencidas». Hoy `/` es la pantalla pendiente: con la bandera y el permiso la sustituye `app/inicio/`; sin ellos no cambia |

- **«Abrir cotización»** necesita que `/ventas/cotizaciones?id={id}` abra ese panel; hoy esa pantalla no lee la dirección. Es un cambio corto en `app/ventas/cotizaciones.ts`, en la iteración de pantallas. Sin la bandera `cotizaciones`, el enlace no aparece.
- **Avisos.** El menú muestra junto a «Seguimiento» cuántas propias hay vencidas o para hoy, con su nombre accesible («3 pendientes»); en cero no aparece. Se pide `GET /crm/pendientes` al iniciar sesión, al guardar algo de CRM y cada 5 minutos con la ventana visible. Si falla, conserva el último número y no interrumpe. No hay sonido, ventana emergente ni aviso del sistema operativo. La bandeja de avisos es V1 (DEC-209, D17).

| Estado | Qué se ve |
|---|---|
| Cargando | Esqueleto; los filtros siguen activos |
| Vacío | Mis tareas: «No tiene tareas pendientes.» Cotizaciones: «No hay cotizaciones por vencer.» Ficha: «Todavía no hay seguimiento con este cliente.» con el botón «Registrar». Con filtros: «Nada coincide. Quite filtros.» |
| Error | Aviso con «Reintentar»; se conservan filtros y lo capturado. Nunca un cero ni una lista vacía por un error |
| Sin permiso | No hay menú, panel ni pestaña. Por dirección directa, la guardia lleva a la primera subsección permitida o al inicio. Con solo consulta no aparece ninguna acción de escribir |
| PC que no admite el módulo | La sección no aparece |
| Módulo deshabilitado | Sin menú ni acciones de escribir; su sección en la ficha queda en solo lectura (D-12, DEC-204; pendiente de construir: hoy no aparece). Si se deshabilita con la pantalla abierta, el 403 al guardar muestra «El seguimiento no está habilitado.» y lo capturado se puede copiar |
| Conflicto (409) | Vuelve a leer la tarea, muestra lo que cambió y conserva lo escrito. No reenvía solo |
| Respuesta perdida | El envío queda congelado y se repite con la misma clave (skill, L27) |

- **Teclado:** sin atajos globales nuevos; las subsecciones entran a la paleta (`Ctrl K`). En las tablas, flechas para moverse, `Enter` para abrir, `RePág` y `AvPág` para cambiar de página. En el panel, el foco entra en el primer campo, `Tab` lo recorre, `Enter` en un área de texto es salto de línea y se guarda con el botón; `Esc` cierra y, si hay texto sin guardar, pregunta. Al cerrar, el foco vuelve al renglón. La fecha se puede escribir. Errores en su campo y anunciados.

#### 11. Con un módulo deshabilitado

| Deshabilitado | Qué pasa |
|---|---|
| CRM | Sus rutas de escritura responden 403 `core.modulo.deshabilitado`; las de lectura histórica permanecen y su sección en la vista única queda en solo lectura (`arquitectura-modular.md` §6; D-12, DEC-204; T4). **Pendiente de construir:** hoy el canal niega también las lecturas y la sección no aparece. Desaparecen las opciones de menú, las acciones de escribir y los avisos; el plan técnico fija qué lecturas se ven en pantalla. La tarea programada salta a esa empresa. Ningún dato se borra; al habilitarlo reaparece todo, y lo vencido en ese tiempo se avisa una vez. VEN, TER y los demás no lo notan |
| VEN | Sin la lista de cotizaciones ni su indicador, y sin tareas automáticas nuevas. Interacciones y tareas siguen; las ligadas a una cotización muestran el folio, sin enlace |
| INV, FIN, POS, TAL | Nada cambia (AC-CRM-03) |
| TER | No se puede deshabilitar mientras CRM esté habilitado (BR-CORE-008) |

CRM no implementa `IProcesosAbiertos`: las tareas abiertas no impiden deshabilitarlo.

#### 12. Pruebas de aceptación

Integración por HTTP, con un `EscenarioCrm`, datos ficticios y reloj controlado.

| # | Prueba | Cubre |
|---|---|---|
| P1 | Sin `fechaCompromiso`, o sin asunto, 422 y no hay fila, bitácora ni evento. Sin `responsableId`, queda quien la crea | AC-CRM-01, CP-CRM-01 |
| P2 | Cotización creada por la API que vence mañana, sin seguimiento: está en `vista=porVencer`, con `porVencer: true` y `ultimaInteraccion: null`. Tras registrar una interacción, la muestra y sigue en la lista | AC-CRM-02, CP-CRM-02 |
| P3 | Empresa con TER y CRM (y CAT, que TER requiere), con INV, VEN y los demás deshabilitados: interacción y tarea se guardan y se consultan; `seguimiento` responde 200 sin fuentes | AC-CRM-03, CP-CRM-03, PI-PLA-03 |
| P4 | Una tarea para hoy sale en `pendientes.paraHoy`; al día siguiente, en `vencidas` y en `equipo.vencidas` del gerente, sin correr la tarea programada | CP-CRM-50, UC-CRM-01 |
| P5 | Interacción con tarea no válida: no queda ninguna de las dos. Válida: dos eventos en orden, con el mismo `operacionId` | BR-CRM-002 |
| P6 | Vendedor B sobre una tarea de A: 404 en ver, corregir, reasignar y cerrar; `alcance=equipo`, 403. El gerente puede todo. Dirección lee y no escribe (403). Otra sucursal y otra empresa, 404. Quien no tiene `ven.cotizacion.crear` no recibe la fuente de cotizaciones; quien tiene `consultar_todas` de CRM pero no el de VEN recibe solo las suyas (parte 2) | §9 |
| P7 | Cerrar sin resultado, 422. Dos cierres a la vez: uno gana y el otro recibe 409. Cerrada no se corrige ni se reasigna | §7 |
| P8 | Responsable inactivo, de otra sucursal o sin permiso: 422. Uno dado de baja después deja sus tareas en `sinResponsable`, y reasignar las saca | §8 |
| P9 | `relacionado` de otro tercero, de otro vendedor, inexistente o con VEN deshabilitado: mismo 422 y mismo mensaje | BR-CRM-004 |
| P10 | La tarea programada publica `crm.tarea.vencida` una vez; correrla dos veces no repite; cambiar la fecha y volver a vencer publica otra. `version` no cambia por el aviso | FR-CRM-003 |
| P11 | Interruptor apagado: ninguna automática. Encendido: una por cotización sin seguimiento; dos vueltas simultáneas, una sola; convertir o perder la cierra con su resultado; vencer, no | N1, §10 |
| P12 | Conversión con resultado a mano: convertidas, vencidas (una aún `abierta`), perdidas y una vencida marcada perdida el mes siguiente, que no cambia de mes; periodo sin cierres, `null` | FR-CRM-014 |
| P13 | Día local: a las 23:30 y a las 00:30 de una zona con desfase, «hoy» y «vencida» son los de la sucursal y no los universales | — |
| P14 | Misma `Idempotency-Key`: una fila, un evento y la misma respuesta | Regla dura 11 |
| P15 | `resumen`, `asunto` y `resultado` con una frase inconfundible no aparecen en `core_bitacora` ni en el registro técnico | NFR-PRO-01 |
| P16 | Vista única: interacciones y tareas en orden, solo las de la sucursal de la sesión (DEC-209); sin permiso, la sección no viaja; si CRM falla, las demás se entregan | CP-TER-52 |
| P17 | La cuenta de operar no puede actualizar ni borrar `crm_interaccion` ni borrar `crm_tarea`; `PUT` y `DELETE`, 405 | N6 |
| P18 | Ningún flujo de CRM cambia una fila de `ven_*`, `ter_*` ni `core_*`, salvo bitácora, idempotencia y ejecución de tareas | BR-CRM-004 |
| P19 | Arquitectura: `TablaDeModulos`, fronteras, roles contra `permisos.md`, tablas declaradas y regla del giro, en verde con CRM cargado | Reglas duras 2 y 3 |
| P20 | Pantallas: cada estado del punto 10, cuerpo exacto de cada petición, teclado, axe y respuesta perdida | DoD |

**Mutaciones que deben morir** (DEC-110: seguridad, concurrencia y contratos)

| # | Mutación | La mata |
|---|---|---|
| M1 | Quitar `sucursal_id` o `empresa_id` de la lectura o de la escritura de una tarea | P6 |
| M2 | Quitar la condición de responsable a quien no tiene `consultar_todas` | P6 |
| M3 | Armar `SoloResponsableId` con solo uno de los dos permisos | P6 (parte 2) |
| M4 | No comparar el tercero del documento relacionado | P9 |
| M5 | Quitar `FOR UPDATE` o la comparación de `version` | P7 |
| M6 | Cambiar `<` por `<=` en «vencida», o usar el día universal | P4, P13 |
| M7 | Quitar `vencida_avisada_para` de la condición | P10 |
| M8 | Quitar la llave única de `origen_clave`, o la vigencia de la clave | P11 |
| M9 | Contar `perdida` por `actualizado_en` sin el menor de las dos fechas | P12 |
| M10 | Escribir el texto en la bitácora | P15 |
| M11 | Publicar fuera de la transacción, o insertar la tarea en otra | P5 |
| M12 | Usar una fuente sin revisar módulo habilitado o `PermisoRequerido` | P3, P6 |

#### 13. Volumen

Supuesto técnico para medir, no dato del cliente: en una sucursal, 500,000 interacciones, 300,000 tareas (2,000 abiertas), 200,000 cotizaciones (3,000 abiertas) y 30 usuarios. Metas propuestas: `pendientes` en 300 ms, listas y sección del historial en 500 ms, e indicadores de un mes en 2 segundos. Ninguna recorre una tabla completa (`EXPLAIN` en la prueba). La prueba se enciende con una variable de entorno y no corre en la CI, como `VolumenDeReportesPruebas`. Un cliente con 5,000 interacciones abre igual de rápido.

#### 14. Iteraciones

| Orden | Iteración | Contiene | Archivos principales | Depende de |
|---|---|---|---|---|
| 1 | **Servidor, parte 1: interacciones y tareas** (compleja) | Módulo `Crm` y su alta; `crm/0001` y `syn/`; `IContactos`, `IUsuariosConPermiso` e `IModulosDeEmpresa`; rutas 1 a 11 (`documentos: []`); vista única; paso 1 de la tarea programada; P1, P3 a P8, P10, P13 a P19; M1, M2, M5 a M7, M10 y M11 | `Modulos/Crm/` (nuevo), `migrations/crm`, un archivo nuevo en `Core.Contratos` y otro en `Terceros.Contratos` con sus implementaciones, `ModulosDeSucursal.cs`, `CuentasDeBaseDeDatos.cs`, la solución, `Pruebas/Arquitectura/Cuentas/CuentasDeCrm.cs` | — |
| 2 | **Servidor, parte 2: cotizaciones e indicadores** (compleja) | `IDocumentosPorSeguir` en TER y su implementación en VEN; `relacionado`; rutas 12 y 13; `documentos` de la 11; pasos 2 y 3 de la tarea programada; P2, P9, P11, P12 y volumen; M3, M4, M8, M9 y M12 | `Modulos/Crm/`, un archivo nuevo en `Terceros.Contratos` y otro en `Ventas.Aplicacion`, `VentasModulo.cs` | 1 |
| 3 | **Pantallas** (compleja) | Todo el punto 10, detrás de la bandera `crm`; P20 | `app/crm/`, `app/inicio/`, `nucleo/crm/`, y los compartidos: `app.routes.ts`, `cascaron/`, `entorno*.ts`, `terceros/tercero-ficha.ts`, `ventas/cotizaciones.ts` | Este contrato; en paralelo con 1 y 2 |
| 4 | **Encender** (simple) | Bandera `crm` y recorrido contra el servidor real con vendedor, supervisor y dirección | `entorno*.ts`, recorrido | 2 y 3 |

Hasta la parte 2, `relacionado` responde 422 `crm.relacionado.no_valido`, porque no hay fuentes. La 1 y la 2 van encadenadas. La 3 no se lanza a la vez que otra iteración de pantallas que tenga reservados esos archivos compartidos.

#### 15. Dudas

**De negocio (las confirma el dueño del producto)**

| # | Pregunta | Recomendación y su consecuencia | La otra opción |
|---|---|---|---|
| N1 | ¿El sistema crea solo una tarea por cada cotización por vencer? | **Se construye, apagado de origen.** La lista y el contador ya las muestran, sin llenar a nadie de tareas. Cada empresa lo enciende cuando quiera | Encendido desde el inicio: nada se escapa, pero un mostrador que cotiza mucho amanece con decenas de tareas, y cuando son demasiadas nadie las atiende |
| N2 | ¿Qué tipos de interacción se usan? | **Nota, llamada, visita, mensaje y queja,** lista fija. Los cuatro primeros los pide FR-CRM-001; queja sale de `procesos-crm.md` §6 | Lista que edite cada empresa: más flexible, con una pantalla más y datos que no se pueden comparar |
| N3 | ¿Un vendedor ve lo que otros hablaron con un cliente? | **Sí, en la ficha de ese cliente.** El cliente es de la empresa y quien lo atienda tiene el contexto. Sus listas de tareas y cotizaciones siguen siendo solo las propias | Solo lo propio: cada quien cuida su cartera, pero el cliente repite su historia y dos vendedores pueden llamarle por lo mismo |
| N4 | ¿Qué pasa con las tareas de quien ya no trabaja aquí? | **Salen en «Sin responsable activo» y el gerente las reparte.** Nadie recibe trabajo sin saberlo, pero alguien debe repartirlas | Pasarlas solas al gerente, como decía §8: no requiere atención, pero el sistema no sabe quién es el gerente de cada quien, y si hay varios habría que elegir uno |
| N5 | ¿Con cuántos días algo está «por vencer» y cuánto se conserva una cotización vencida en la lista? | **Un día antes y 30 días después,** configurables. El día coincide con la pantalla de cotizaciones | Más días de aviso: más tiempo para llamar y listas más largas |
| N6 | ¿Se puede corregir o borrar una interacción? | **No; se aclara con otra.** La historia es confiable, pero un error de dedo se queda | Permitirlo el mismo día al autor: más cómodo, y la historia deja de ser prueba de lo que se dijo |
| N7 | Una cotización vendida en parte que después vence, ¿cuenta como convertida? | **No; cuenta como vencida,** igual que su estado (N4 de SPEC-VEN-002). El indicador cuadra con la pantalla, pero se ve un poco más bajo | Contarla como convertida: refleja mejor el esfuerzo y no coincide con el estado que se ve |
| N8 | ¿Cuánto tiempo se guarda lo hablado con un cliente y quién puede pedir que se borre? | **Sin borrado automático en E1.** Una petición de borrado se atiende a mano, con soporte. El plazo y el aviso de privacidad los valida un abogado antes de vender la plataforma a una segunda empresa | Fijar un plazo ahora: reduce los datos guardados, pero puede borrar historia útil sin que nadie lo haya validado |
| N9 | ¿Un vendedor puede dejarle una tarea a un compañero? | **Sí.** Sirve cuando el cliente es de otro o cambia el turno. La ve quien la recibe y el gerente | Solo el gerente asigna a otros: más control y más recados de palabra |

**Técnicas (las decide el coordinador; se construye con la recomendación)**
- **T1.** §6.3 y §11 piden a CRM consultar contratos de VEN y de TAL, y SPEC-VEN-002 §5.1 dice que CRM no consulta a VEN. Recomendación: el puerto `IDocumentosPorSeguir` en `Terceros.Contratos`, que implementan VEN y después TAL, con el criterio de DEC-164. Al aprobar, precisar la fila CRM → VEN de `arquitectura-modular.md` §4.
- **T2.** §6.4 y la ficha del módulo dicen que CRM escucha `ven.cotizacion.*`, y no existe la entrega local de eventos. Recomendación: ningún evento consumido en E1; la entrega local se diseña con la primera historia de E2 que la necesite.
- **T3.** §11 propone `Crm.Contratos.ITareas` para que otro módulo cree tareas. Recomendación: no construirlo; nadie lo usaría y haría que otro módulo dependiera de CRM.
- **T4.** (cerrada por D-12, DEC-204) Prevalece `arquitectura-modular.md` §6: un módulo deshabilitado conserva sus lecturas históricas. El canal, que hoy rechaza todo, debe cambiar (SPEC-CORE-002); pendiente de construir.
- **T5.** DEC-095, DEC-124 y DEC-144 no nombran a CRM. Recomendación: abrirlo en Mostrador y en Caja, como se hizo con REP; el permiso decide quién entra.
- **T6.** `crm_tarea` es de nivel empresa en `catalogo-tablas.md`, y el gerente ve «las de su sucursal». Recomendación: guardar `sucursal_id` y filtrar siempre por ella. Quien trabaje en dos sucursales ve en cada una las suyas; se revisa en V1.
- **T7.** El modelo dice `autor_id` y `origen_evento`. Recomendación: `creado_por`, para no guardar dos veces lo mismo, y `origen` con `origen_clave`.
- **T8.** La sección de la vista única admite un solo permiso, y Dirección solo tiene `consultar_todas`. Recomendación: en E1 Dirección no ve esa sección y sí la lista de interacciones; no cambiar el contrato por un caso.
- **T9.** Con `ven.cotizacion_publico_general` encendido puede haber cotizaciones sin cliente identificado. Recomendación: aparecen en la lista, y registrar seguimiento responde 422 `crm.tercero.publico_general`.
- **T10.** Al cerrar la primera iteración, poner al día `catalogo-api.md` §6 y §7 (rutas y eventos), `diccionario-datos.md` (columnas) y la ficha `06-modules/crm/README.md`.

## 7. Validaciones

- Tarea con tercero, responsable y fecha compromiso.
- Cerrar una tarea exige resultado.
- Solo el responsable o quien tiene permiso de ver todas puede cerrar o reasignar.

## 8. Excepciones y recuperación

- Responsable dado de baja: sus tareas abiertas pasan a su gerente y se avisa.
- Evento recibido dos veces: la tarea automática no se duplica (se identifica por el evento de origen).

## 9. Seguridad

Cada usuario ve sus tareas; el gerente, las de su sucursal. El contenido de las interacciones es dato personal.

## 10. Pruebas

Integración: funcionamiento con solo TER y CRM habilitados; tarea automática por evento sin duplicar; vencimiento; reasignación. Aceptación: AC-CRM-01, 02, 03.

## 11. Plan técnico

| Elemento | Detalle |
|---|---|
| Entidades | `Interaccion`, `Tarea` |
| Contratos | `Crm.Contratos.ITareas` (crear por cuenta de otro módulo); implementa `ISeccionHistorialTercero`; usa `Ventas.Contratos.ICotizacionesAbiertas` y `Taller.Contratos.IPresupuestosPendientes` como opcionales |
| Casos de uso | `RegistrarInteraccion`, `CrearTarea`, `CerrarTarea`, `ReasignarTarea`, `ConsultarSeguimiento`, `MarcarTareasVencidas`, manejadores de eventos |
| Rutas (DEC-067) | grupo `Interacciones`, grupo `Tareas`, grupo `Seguimiento` |
| Eventos | `crm.tarea.vencida` |
| Migraciones | Dos tablas; tipos de interacción; parámetros por evento |
| Interfaz | Panel "mis pendientes" en la pantalla de inicio; registro rápido de interacción desde la ficha del tercero; lista de seguimiento |
| Orden | 1) interacciones; 2) tareas; 3) recordatorios; 4) sección en la vista única; 5) seguimiento de cotizaciones; 6) tareas automáticas; 7) indicadores |

## 12. Preguntas abiertas

El detalle, con recomendación y consecuencias, está en §6.1, punto 15. Estas dos son N1 y N2.

1. ¿Qué eventos deben generar tarea automática? Demasiadas tareas automáticas hacen que nadie las atienda; se propone iniciar solo con cotizaciones por vencer.
2. Tipos de interacción del negocio.

## 13. Aprobación

| Aprobador | Fecha | Decisión |
|---|---|---|
| Dueño del producto, por delegación en el coordinador hasta las 12:00 del 2026-12-03 | 2026-12-03 | Aprobada para E1 con las recomendaciones N1 a N9 y T1 a T10 (DEC-165); por confirmar |

## 14. Estado de implementación (2026-12-05)

Esta sección no cambia alcance, contratos, reglas ni estados de aprobación. Describe lo que se verificó leyendo `origin/main` (`7327850a`): código, migraciones, nombres de pruebas, la matriz de trazabilidad y las auditorías de `docs/hallazgos/2026-12-05-*.md`. No se compiló, no se corrieron pruebas ni se consultó la CI. Los defectos de las auditorías se hallaron por lectura, sin reproducirlos.

**Construido**
- Rutas de `/api/v1/crm` (`src/backend/Modulos/Crm/Crm.Api/RutasDeCrm.cs`): interacciones, tareas (alta, corrección, reasignación y cierre), responsables, pendientes, seguimiento e indicadores. Tarea programada en `TareaDeRecordatoriosDeCrm.cs`.
- Tablas `crm_interaccion` y `crm_tarea` (`database/migrations/crm/0001`).
- Eventos declarados en `DeclaracionCrm.cs`: `crm.interaccion.registrada`, `crm.tarea.creada`, `.actualizada`, `.cerrada` y `.vencida`.
- Los identificadores de tres partes `crm.*` citados en esta especificación aparecen como literal en el código (búsqueda de texto).
- Sección «Seguimiento» de la vista única (`HistorialDeSeguimiento`), por empresa y sucursal (DEC-209; IT-216).
- Seguimiento de cotizaciones por `IDocumentosPorSeguir` (`Terceros.Contratos/DocumentosPorSeguir.cs`), que implementa Ventas (`DocumentosPorSeguirDeCotizaciones`).
- La tarea automática por cotización por vencer depende de `crm.tarea_automatica_por_vencer`, que nace apagado (`Modulos/Crm/LEEME.md`).
- Pantallas en `src/frontend/aplicacion/src/app/crm/`, bandera `crm` encendida en `app/entorno.ts`.

**Diferencias con §11**
- No existen `Crm.Contratos.ITareas` ni `Ventas.Contratos.ICotizacionesAbiertas`; el seguimiento usa `IDocumentosPorSeguir`. `IPresupuestosPendientes` (taller) es de E2.

**Pruebas (según la matriz, «Verificación de FIS, CRM y reservas»)**
- `CP-CRM-01`, `CP-CRM-02`, `CP-CRM-03` y `CP-CRM-50`: cubiertos (`Pruebas/Integracion/Crm/TareasPruebas.cs` y `SeguimientoPruebas.cs`).
- El volumen (`VolumenDeCrmPruebas.cs`, `PLATAFORMA_VOLUMEN_CRM=1`) no corre en la CI.

**Defecto abierto al redactar**
- `2026-12-05-reportes-crm.md`, H-7 (baja): «sin responsable activo» combinado con tareas cerradas da una lista equivocada (`Crm.Aplicacion/Tareas.cs`, `app/crm/tareas.ts`). En cola como IT-310.

**Pendiente o fuera de E1**
- FR-CRM-003: solo la parte en pantalla; la bandeja es V1 (DEC-209, D17). FR-CRM-006 y `CP-CRM-51` (presupuestos de taller): E2. BR-CRM-003: V1 según `2026-12-05-e1-sin-prueba.md`.
