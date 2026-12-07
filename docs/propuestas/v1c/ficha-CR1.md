# IT-nnn (V1C-CR1) — CRM: etapas y oportunidades (borrador)

- Estado: **Borrador.** Se lanza con T-07, T-09, T-10 y N-01 decididas (`dudas.md`).
- Programador: uno, carril C (CRM servidor). Modelo: **Sonnet**.
- Rama / worktree: `iter/IT-nnn-crm-oportunidades` / `/root/wt/IT-nnn`
- Clasificación: **compleja** (reglas, transacciones de varias tablas, concurrencia, idempotencia).
  Integración .NET obligatoria, ≤ 10 min por corrida local. Sin segunda revisión Opus (sin dinero real).

## Entrada
- Especificación: SPEC-CRM-002 §4, §5, §6.3-6.4, §7-§9, salvo prospectos, embudo, segmentos y avisos.
- Historias: US-CRM-011. Criterios: AC-CRM-05.
- Datos del negocio: etapas, `probabilidad_base` y motivos «pendiente de dato»: nada se siembra; las pruebas
  crean los suyos.

## Objetivo
Un vendedor registra oportunidades sobre un tercero, las mueve entre etapas con historial y las cierra como
ganadas o perdidas con motivo; el Administrador de empresa configura las etapas.

## Alcance
- **Sí:**
  1. `crm/0003_etapas_y_oportunidades.sql` (número al integrar): `crm_etapa`, `crm_oportunidad`,
     `crm_oportunidad_historial` con los CHECK de §4 (`perdida` exige motivo; probabilidad 0-100; monto ≥ 0).
     `TablasDeCrm.cs`: historial `Leer | Insertar`; ninguna con `Borrar`.
  2. Permisos en `DeclaracionCrm.cs`: `crm.oportunidad.administrar` con los roles semilla de `permisos.md`
     §3.4 y `crm.etapa.administrar` solo Administrador de empresa (T-07; fila en `permisos.md`).
  3. Tipo de motivo `crm.oportunidad.perdida` con `IDeclaraTiposDeMotivo` (T-10).
  4. Rutas: `GET/POST/PUT /api/v1/crm/etapas`; `POST/GET /oportunidades`, `GET/PUT /oportunidades/{id}`,
     `POST /oportunidades/{id}/avanzar`, `/ganar`, `/perder`. Idempotencia en toda escritura; `version` y
     `SELECT … FOR UPDATE`.
  5. Visibilidad (T-09, N-01): responsable = usuario; con `crm.actividad.consultar_todas`, la sucursal.
  6. Eventos `crm.oportunidad.creada`, `.avanzada`, `.ganada`, `.perdida` en la transacción; bitácora de
     ganar, perder y cambios de etapas.
  7. Ganar puede guardar una referencia opaca de cotización (`relacionado_*`, patrón de SPEC-CRM-001); no
     crea venta ni cotización (BR-CRM-004).
  8. `Modulos/Crm/LEEME.md`, filas en `catalogo-api.md`, `catalogo-tablas.md`, `modelo-fisico.md`, `permisos.md`.
- **No:** prospectos (CR2), embudo e indicadores (CR3), segmentos (CR4), avisos (CR5), pantallas.

## Reglas y criterios que aplica
BR-CRM-003, BR-CRM-004, BR-CORE-001 a 003; §7 de la spec; DEC-212 (rutas nuevas negadas con CRM apagado
salvo las lecturas `GET /oportunidades` y `/{id}`, que llevan `.LecturaHistorica()`).

## Archivos reservados
Crea: `database/migrations/crm/0003_*`; archivos nuevos `Oportunidades*`, `Etapas*` en `Crm.Aplicacion`,
`Crm.Api`, `Crm.Dominio`; `Pruebas/{Integracion,Unitarias}/Crm/Oportunidades*`, `Etapas*`.
Modifica: `Modulos/Crm/**` (`DeclaracionCrm.cs`, `TablasDeCrm.cs`, `RutasDeCrm.cs`, `ErroresCrm.cs`,
`CrmModulo.cs`, `LEEME.md`); documentos: `permisos.md` (§3.4), `catalogo-api.md`, `catalogo-tablas.md`,
`modelo-fisico.md` (filas `crm`), esta ficha.
Mecánicos permitidos: `Cuentas*`, `ModulosDeNegocioPruebas`, `RolesDeOrigenPruebas`, `DeclaracionDeTablasPruebas`,
`LecturaHistorica*Pruebas`, `CanalDePeticionesPruebas`, `instalador/pruebas/probar-*`, pruebas que cuentan
migraciones.

## Criterios comprobables (literales propios, L4)
1. Con etapas `Contacto` (abierta, 10), `Propuesta` (abierta, 50), `Ganada` (ganada), `Perdida` (perdida):
   `POST /oportunidades` `{ terceroId, titulo: "Flotilla norte", montoEstimado: 1000.00, moneda: "MXN",
   fechaEsperada: hoy+30 }` → 201 en `Contacto`, `probabilidad: 10`, `estado: "abierta"`.
2. `avanzar` a `Propuesta` y de regreso a `Contacto` → 200 y 200; historial con 2 filas en orden.
3. `perder` sin motivo → 422 `crm.oportunidad.motivo_requerido` (AC-CRM-05); con motivo → 200 `perdida`.
4. `avanzar`, `PUT` o `ganar` sobre una cerrada → 409 `crm.oportunidad.transicion_invalida`.
5. Dos `avanzar` con la misma `version` en carrera con barrera → una 200 y una 409 `core.version_obsoleta`.
6. Misma `Idempotency-Key` y cuerpo → misma respuesta, un solo evento `crm.oportunidad.creada`.
7. `montoEstimado: -1`, `probabilidad: 101` o `fechaEsperada` de ayer al crear → 422 `core.datos_invalidos`.
8. Tercero «público en general» → 422 `crm.tercero.publico_general`.
9. Desactivar `Propuesta` con una oportunidad abierta → 422 `crm.etapa.en_uso`; sin abiertas → 200 y la
   cerrada que la usó sigue legible.
10. Vendedor V1 no ve la de V2 (404 `core.no_existe`); el gerente con `consultar_todas` ve ambas; otra
    sucursal u otra empresa → 404.
11. `POST /etapas` sin `crm.etapa.administrar` → 403; un cuerpo con `empresaId` o `sucursalId` se rechaza o
    se ignora y la fila usa los de la sesión.
12. `ganar` no inserta nada en tablas `ven_*` (conteo antes y después).
13. Build, formato, arquitectura e integración filtrada a `Integracion.Crm.` en verde, ≤ 10 min.

## Mutaciones que deben morir (DEC-110: reglas y aislamiento)
Quitar el CHECK o la validación de motivo; permitir avanzar una cerrada; quitar el filtro de responsable;
quitar `version` del `UPDATE`; publicar el evento fuera de la transacción.

## Aprobación del plan
| Responsable técnico | Fecha | Decisión |
|---|---|---|
| | | |
