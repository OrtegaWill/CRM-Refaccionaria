# Iteraciones propuestas — Ola V1-c: avisos y CRM comercial (BORRADOR)

Plan técnico propuesto por un agente de planeación (DEC-032). No lanza nada: lo aprueba el coordinador y
asigna los IT-nnn. Rutas relativas a `refaccionarias-platform/`. Nombres provisionales V1C-xx.

## Entrada

- SPEC-CORE-003 (avisos) y SPEC-CRM-002 (prospectos, oportunidades, embudo, segmentación), **Aprobadas**
  (DEC-238, SC-031). Recomendaciones de `docs/propuestas/v1c/dudas-negocio.md` aceptadas.
- DEC-237: V1-c **no** entra al alcance del 19 de diciembre (segunda entrega). Se programa con los
  carriles que V1-a, V1-b, V1-d y el taller dejen libres; no desplaza a ninguno (prioridad POS y traspasos).
- Contraste con `main` (`ccc2ad1c`), ver `dudas.md`:
  - **`core_aviso` no existe.** SPEC-CORE-003 §4 dice «ya existe en `core/0005`»; `core/0005` dice «`core_aviso`
    es de E2 y no se crea aquí» y `catalogo-tablas.md` la marca «planeado». La migración **la crea** (T-01).
  - No existen `IAvisos`, rutas `/core/avisos`, `core_aviso_lectura`, ni la tarea `core.avisos.purgar`.
  - `core_rol` no tiene código, solo `nombre` e `id` (fijo en los semilla, `core/0012`, `core/0016`): el
    contrato `string? Rol` de §5 no tiene a qué apuntar (T-02).
  - CRM (`Modulos/Crm`, `crm/0001`, `crm/0002`) tiene interacciones, tareas, seguimiento, indicadores y la
    tarea `crm.tareas.revisar` (campo `vencida_avisada_para`). Depende solo de TER (`TablaDeModulos`).
  - `crm.oportunidad.administrar` está en `permisos.md` §3.4 pero **no** se declara en `DeclaracionCrm.cs`.
  - TER: `ter_tercero_rol` ya admite `prospecto` (CHECK de `ter/0001`). `ITerceros` no agrega roles ni da
    de alta terceros; no existen `IRolesDeTercero` ni `ICriteriosDeSegmento`. `IDocumentosPorSeguir` (TER,
    implementado por VEN en `DocumentosPorSeguirDeCotizaciones.cs`) no da compras por tercero.
  - Motivos: patrón `IDeclaraTiposDeMotivo` (como `TiposDeMotivoDeInventarios.cs`); no hace falta
    migración de CORE para el tipo `crm.oportunidad.perdida` (sin semilla: «pendiente de dato»).
  - Taller: no se declaran `tal.orden.rechazada`, `tal.recomendacion.registrada`, `tal.orden.entregada` ni
    `tal.servicio.proximo_vencer`; no existe la entrega de eventos a módulos de la sucursal (SYN-002 T4).
  - Migraciones libres hoy: `core/0017`, `crm/0003`. V1A-K1 y las licencias (V1-a, carril K) también
    piden `core/00nn`: el número se fija al integrar.

## Carriles y orden

```
K  CORE servidor (serie):   AV1 ─► AV2
T  TER servidor:            TR1
V  VEN servidor:            VS1 (puerto de compras por tercero; carril VEN libre)
C  CRM servidor (serie):    CR1 ─► CR2 (tras TR1) ─► CR3 (tras VS1) ─► CR4 (tras TR1, VS1) ─► CR5 (tras AV1)
P  pantallas:               PA1 (tras AV1) · PC1 (tras CR2) ─► PC2 (tras CR3) ─► PC3 (tras CR4)
Bloqueada:                  CR6 tareas por eventos del taller (SYN-002 T4 y eventos de taller)
Cierre:                     X1
```

- AV1, TR1 y CR1 no comparten archivos: pueden ir **a la vez** (tres programadores) si sus carriles están
  libres. CR1 no necesita a TR1: las oportunidades se crean sobre terceros existentes con `ITerceros`.
- Dentro de CRM todo va en serie (carpeta, migraciones `crm/`, `RutasDeCrm.cs`, `DeclaracionCrm.cs`).
- **No hay S0 de semilla de roles:** cada módulo declara `RolesSemilla` en su `Declaracion*.cs` y CORE
  la registra al arrancar (`core/0016` lo explica). Los roles semilla ya existen.

## Iteraciones

Todas **complejas** (DEC-104: contratos entre módulos, aislamiento, transacciones de varias tablas,
concurrencia). Integración .NET obligatoria, ≤ 10 min por corrida local, revisor; aprobador al cierre.
Ninguna toca dinero real, inventario ni facturación: **sin segunda revisión Opus** salvo donde se marca
«2R» (aislamiento entre usuarios y contrato que usan todos los módulos).

| Id | Qué | Spec / historias / AC | Archivos reservados (crea o modifica) | Depende | Modelo | Mutaciones que deben morir |
|---|---|---|---|---|---|---|
| **AV1** | `core/0017` crea `core_aviso` y `core_aviso_lectura`; `Core.Contratos/Avisos.cs` (`IAvisos`, `PublicarAviso`); publicar en la transacción ambiente con `clave_unica`; `GET /avisos`, `/avisos/resumen`, `POST /avisos/{id}/leer`, `/leer-todos`; evento `core.aviso.publicado` | CORE-003 §4-§9; US-CORE-013; AC-CORE-10, 11; CP-CORE-58 | `Modulos/Core/**` (salvo `Core.Contratos/Sincronizacion.cs`); `migrations/core/0017_*`; `Pruebas/*/Core/Avisos*` | T-01, T-02, T-03 | Sonnet, **2R** | ver ficha |
| **AV2** | Tarea `core.avisos.purgar` (leídos por todos con más de N días y caducados); parámetro sin valor por omisión (sin valor: solo purga caducados); `Borrar` solo en `core_aviso` y `core_aviso_lectura` | CORE-003 §6.5, §8 | `Modulos/Core/**`; `Pruebas/*/Core/Avisos*` | AV1; T-04 | Sonnet | purgar un no leído; purgar sin parámetro; purgar de otra empresa |
| **TR1** | `Terceros.Contratos`: `IRolesDeTercero` (alta de prospecto con datos mínimos y detección de duplicado BR-TER-001; agregar rol; roles de un tercero) y `ICriteriosDeSegmento` (clasificación, zona, roles, unidades; paginado; consulta con volumen) | CRM-002 §5, §6.1, §6.6 | `Modulos/Terceros/**`; `Pruebas/*/Terceros/RolesDeTercero*`, `CriteriosDeSegmento*` | T-05 | Sonnet | duplicar tercero con mismo teléfono; agregar rol en otra empresa |
| **VS1** | Puerto hermano de `IDocumentosPorSeguir` en `Terceros.Contratos` (`IComprasDeTerceros`: última compra confirmada, compras en un periodo, «sin compra en N días» paginado) e implementación en VEN, sin que CRM conozca a VEN | CRM-002 §5 (tercer punto), §6.6; REP-002 §5.4 | `Terceros.Contratos/ComprasDeTerceros.cs` (nuevo); `Ventas.Aplicacion/ComprasDeTerceros*.cs` (nuevo) y el registro del contrato en `Ventas.Api`; `Pruebas/Integracion/Ventas/ComprasDeTerceros*` | TR1 integrada (carpeta `Terceros.Contratos`); carril VEN libre; T-06 | Sonnet | contar venta cancelada; contar devuelta como compra; otra sucursal sin alcance |
| **CR1** | `crm/0003` (`crm_etapa`, `crm_oportunidad`, `crm_oportunidad_historial`); etapas (alta, cambio, desactivar con `crm.etapa.en_uso`); oportunidades (crear, corregir, avanzar, ganar, perder con motivo, cerrada definitiva); declarar `crm.oportunidad.administrar`; tipo de motivo `crm.oportunidad.perdida`; eventos `crm.oportunidad.*` | CRM-002 §4-§9 (sin prospectos ni segmentos); US-CRM-011; AC-CRM-05 | `Modulos/Crm/**`; `migrations/crm/0003_*`; `Pruebas/*/Crm/Oportunidades*`, `Etapas*` | T-07, N-01, N-02 | Sonnet | ver ficha |
| **CR2** | `crm/0004` `crm_prospecto_dato`; prospectos (alta, consulta, corrección) y conversión en una transacción con `IRolesDeTercero`; eventos `crm.prospecto.*` | §6.1-6.2; US-CRM-010; AC-CRM-04 | `Modulos/Crm/**`; `migrations/crm/0004_*`; `Pruebas/*/Crm/Prospectos*` | CR1; TR1 integrada | Sonnet | convertir dos veces; rol a medias; duplicado no detectado |
| **CR3** | `GET /embudo` (por etapa y moneda, ponderado rotulado); `GET /indicadores` con `oportunidadesPorEtapa` y `clientesSinCompra` (N obligatorio al consultar) | §6.5, FR-CRM-014; AC-CRM-06 | `Modulos/Crm/**`; `Pruebas/*/Crm/Embudo*`, `Indicadores*` | CR2; VS1 integrada | Sonnet | sumar monedas distintas; contar cerradas en el embudo; N por omisión |
| **CR4** | `crm/0005` `crm_segmento` (criterios JSON con versión); `POST/GET/PUT /segmentos`, `GET /segmentos/{id}/terceros` (calculado al consultar, paginado, volumen) | §6.6; US-CRM-012; AC-CRM-07 | `Modulos/Crm/**`; `migrations/crm/0005_*`; `Pruebas/*/Crm/Segmentos*` | CR3; TR1, VS1 | Sonnet | criterio desconocido aceptado; tercero de otra empresa en la lista |
| **CR5** | Recordatorios por bandeja: `crm.tareas.revisar` publica con `IAvisos` (por vencer y vencida, una vez por tarea y fecha; también oportunidades con fecha esperada); el fallo del aviso no deshace la tarea | §6.7; FR-CRM-003; AC-CRM-08 | `Modulos/Crm/**` (`RevisarTareas.cs`, `TareaDeRecordatoriosDeCrm.cs`); `Pruebas/*/Crm/RecordatoriosPorBandeja*` | CR4; AV1 integrada | Sonnet | avisar dos veces la misma fecha; avisar a otro responsable |
| CR6 | Tareas por `tal.*` y próximo servicio | §6.8, §6.9 | — | **Bloqueada** (T-08) | — | — |
| **PA1** | Campana con contador en el encabezado, bandeja, marcar leído y «leer todos» (salvo críticos), enlace al origen; teclado completo | CORE-003 §5, §6.2-6.3 | `app/avisos/**` (nuevo); `bibliotecas/nucleo/avisos/**` (nuevo); `app/cascaron/cascaron.{html,ts,css}` y su spec | AV1 | Sonnet | — |
| **PC1** | Prospectos (lista, ficha, alta con aviso de duplicado, convertir) y oportunidades (ficha, avanzar, ganar, perder con motivo) | US-CRM-010, 011 | `app/crm/prospecto*`, `oportunidad*` (nuevos); `app/crm/rutas.ts`, `permisos.ts`; `app/cascaron/menu.ts` | CR2 | Sonnet | — |
| **PC2** | Tablero de embudo (por etapa y moneda), administración de etapas, indicadores ampliados | US-CRM-011, 013 | `app/crm/embudo*`, `etapa*` (nuevos); `app/crm/indicadores.ts`, `rutas.ts` | CR3; PC1 | Sonnet | — |
| **PC3** | Editor de segmentos y lista resultante paginada | US-CRM-012 | `app/crm/segmento*` (nuevos); `app/crm/rutas.ts` | CR4; PC2 | Sonnet | — |
| **X1** | Criterios literales AC-CORE-10, 11 y AC-CRM-04 a 08; volumen de segmentos; demo «prospecto → oportunidad → ganada; tarea vencida → aviso» | todas | `Pruebas/Integracion/Crm/CriteriosLiteralesV1c*`, `…/Core/AvisosCriteriosLiteralesV1c*` (nuevos); `volumen.yml` | todo | Sonnet | — |

Total: 14 lanzables (CR6 bloqueada). Las fichas de AV1, TR1 y CR1 están en esta carpeta
(`ficha-AV1.md`, `ficha-TR1.md`, `ficha-CR1.md`); las demás se detallan cuando la anterior del carril
esté en revisión.

## Choques revisados

- **`Modulos/Core/**`**: AV1 y AV2 contra V1A-K1, V1A-K2 y V1A-L1..L3 (carril K de V1-a, `core/00nn`).
  Uno a la vez; AV1 cede si K1 ya está abierta. `Core.Contratos/Sincronizacion.cs` es de IT-406 (SYN-01):
  AV1 no lo toca; crea `Core.Contratos/Avisos.cs`.
- **`Terceros.Contratos`**: TR1 y VS1 crean archivos ahí. VS1 solo abre con TR1 integrada (o el
  coordinador le pasa la reserva de `ComprasDeTerceros.cs`). V1A-TER (V1-a) también toca `Modulos/Terceros`.
- **`Modulos/Ventas`**: VS1 solo crea archivos nuevos y registra el contrato; espera a que no haya otra
  iteración con reserva en `Ventas.Api` (registro) — taller (TAL → VEN), V1A-VEN.
- **`app/cascaron/`**: PA1 (`cascaron.*`) y PC1 (`menu.ts`) son archivos distintos, pero V1-b (IT-402,
  IT-405) y V1-d reservan `menu.ts`: PC1 espera a que se libere.
- **Pruebas de arquitectura y contadores**: CR1 (permiso nuevo), AV1 (tablas, rutas, evento) y CR2/CR4
  (tablas) los tocan como «mecánicos permitidos»; dos iteraciones que cambian el mismo contador no se
  integran a la vez: la segunda se reconcilia con `main` (regla de exclusividad 8).
- **Con V1-d:** REP-002 §5.4 (indicadores de CRM en REP) lee lo que dejan CR3 y VS1; va después de esta ola.

## Riesgos

- **Contrato de toda la plataforma (AV1):** `IAvisos` lo adoptarán todos los módulos; congelarlo mal cuesta
  caro (L5). Segunda revisión con Opus en AV1 (aislamiento de destinatarios y contrato).
- **Transacción entre módulos (AV1, CR2, CR5):** publicar un aviso o agregar un rol debe ocurrir en la
  transacción ambiente del que llama (como `IBitacora`), y un fallo del aviso **no** deshace el hecho de
  negocio (CORE-003 §8): son dos requisitos que tiran en sentido contrario. Ver T-03.
- **Volumen de segmentos (TR1, VS1, CR4):** la consulta cruza terceros, roles, unidades y compras; probar
  con 100,000 terceros y medir con `EXPLAIN` antes de crear índices (SPEC-REP-001 §6.1).
- Datos sin valor (orígenes, etapas, motivos, días de purga): las pruebas los crean; nada se siembra.

## Advertencias comunes

Las de `docs/propuestas/v1a/iteraciones-propuestas.md` («Advertencias comunes»): contadores, huellas,
rutas, series y permisos (`Cuentas*`, `ModulosDeNegocioPruebas`, `RolesDeOrigenPruebas`,
`DeclaracionDeTablasPruebas`, `LecturaHistorica*Pruebas`, `CanalDePeticionesPruebas`,
`instalador/pruebas/probar-*`, pruebas que cuentan migraciones) como mecánicos permitidos; carreras con
barrera, nunca `Task.Delay`; MySQL compartido con `SET SESSION`. Las pruebas `Integracion.Core.Avisos*`
caen en el grupo «core a-c» y las de CRM en «modulos» de `backend.yml`: no se toca. Toda ruta nueva de CRM
nace negada con el módulo apagado salvo las de lectura que se marquen `.LecturaHistorica()` (DEC-212).
