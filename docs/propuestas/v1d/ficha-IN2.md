# IT-nnn (V1D-IN2) — Solicitudes entre sucursales (borrador)

- Estado: **Borrador.** Se lanza con IN1 integrada y D-T03 decidida (`dudas.md`).
- Programador: uno, carril I (INV servidor). Modelo: **Sonnet**.
- Rama / worktree: `iter/IT-nnn-inv-solicitud-red` / `/root/wt/IT-nnn`
- Clasificación: **compleja** (documento entre sucursales, idempotencia, concurrencia, aislamiento).
  Integración .NET obligatoria, ≤ 10 min por corrida local. Sin segunda revisión Opus (no mueve existencias).

## Entrada
- Especificación: SPEC-INV-003 §5.1 (filas de solicitud), §5.2 (`inv.solicitud_red.*`), §6.1-6.2, §7
  (RP-INV-02), §8 (repetición), §9. Aprobada (DEC-239).
- Historias: US-INV-020 (parte: solicitar). Criterios: parte de AC-INV-12.
- Datos del negocio: ninguno. Sucursales ficticias de una misma empresa y una de otra empresa.

## Objetivo
El destino pide mercancía a otra sucursal de su empresa; el origen ve la solicitud recibida y la rechaza;
el destino la cancela; cada cambio viaja como evento y se refleja en la otra sucursal.

## Alcance
- **Sí:**
  1. `POST /api/v1/inv/solicitudes-red` `{ solicitudId?, sucursalOrigenId, almacenDestinoId, motivo?, lineas }`
     → 201 con folio de la serie `inv.solicitud_red`; publica `inv.solicitud_red.registrada`.
  2. `GET /inv/solicitudes-red?estado&direccion=enviadas|recibidas&desde&hasta` (enviadas de
     `inv_solicitud_red`; recibidas de `inv_solicitud_red_recibida`).
  3. `POST /inv/solicitudes-red/{id}/cancelar` (destino, `.solicitar`) y `/rechazar` (origen, `.autorizar`)
     `{ motivo, version }`; publican `.cancelada` y `.rechazada`.
  4. `AplicarSolicitudRed(sobre)` (D-T01): en el origen crea o actualiza la copia recibida; en el destino
     aplica el rechazo a su original. Idempotente por id global del evento y `version`.
  5. Validación de la otra sucursal con `ISucursales` de CORE: misma empresa, activa, distinta de la propia
     → si no, 422 `inv.traspaso.sucursal_no_valida`.
  6. Bitácora de crear, cancelar y rechazar.
- **No:** crear el traspaso desde la solicitud (IN3); pantallas (PI1).

## Reglas y criterios que aplica
BR-CORE-001 a 004; BR-SYN-004, 005; RP-INV-02; excepción de `sucursalOrigenId` (SC-033 E-4).

## Archivos reservados
Crea: archivos nuevos `SolicitudesRed*` en `Inventarios.Aplicacion`, `Inventarios.Api`, `Inventarios.Dominio`;
`Pruebas/{Integracion,Unitarias}/Inventarios/SolicitudesRed*`.
Modifica: `Modulos/Inventarios/**` (`InventariosModulo.cs`, `ErroresInventarios.cs`, `LEEME.md`);
`catalogo-api.md` (filas `/inv/solicitudes-red`); esta ficha. Usa sin modificar `EscenarioCentral.cs`.
Mecánicos permitidos: los contadores de rutas y series (`Cuentas*`, `LecturaHistorica*Pruebas`,
`CanalDePeticionesPruebas`, `FoliosDeModulosPruebas`).

## Criterios comprobables (literales propios, L4)
1. En S2 (destino), `POST /inv/solicitudes-red` con `sucursalOrigenId: S1`, una línea `{ conceptoId: C1,
   cantidad: 4 }` → 201 con folio de la serie `inv.solicitud_red`, `estado: "solicitada"`, y un evento
   `inv.solicitud_red.registrada` en la bandeja de S2.
2. El arnés entrega ese sobre a S1 → `GET ?direccion=recibidas` en S1 lista la solicitud con su folio de S2;
   entregarlo dos veces deja una sola copia.
3. `sucursalOrigenId` = S2 (la propia), una sucursal inactiva o una de otra empresa → 422
   `inv.traspaso.sucursal_no_valida`; ninguna fila ni evento.
4. Cuerpo con `sucursalId` o `empresaId` → se rechaza o se ignora; la fila usa los de la sesión.
5. S1 rechaza con `{ motivo: "Sin existencia", version }` → 200; evento `.rechazada`; aplicado en S2, su
   original queda `rechazada`.
6. S2 cancela una ya rechazada → 409 `inv.traspaso.transicion_invalida`.
7. Misma `Idempotency-Key` y cuerpo → misma respuesta; mismo `solicitudId` con otra clave → 409
   `inv.traspaso.ya_registrado`, sin folio ni evento nuevos.
8. Cancelar y rechazar en carrera con barrera sobre la misma versión → una 200 y una 409.
9. Usuario de S3 consulta la solicitud de S2 → 404 `core.no_existe`.
10. Sin `inv.traspaso.solicitar` → 403 al crear; sin `.autorizar` → 403 al rechazar.
11. Build, formato, arquitectura e integración filtrada a `Integracion.Inventarios.SolicitudesRed` en verde.

## Mutaciones que deben morir
Aceptar la propia sucursal u otra empresa; tomar el alcance de `sucursalOrigenId`; aplicar dos veces el
mismo evento; permitir que el origen edite el original.

## Aprobación del plan
| Responsable técnico | Fecha | Decisión |
|---|---|---|
| | | |
