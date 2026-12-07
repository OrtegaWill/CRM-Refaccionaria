# IT-nnn (V1C-AV1) — Avisos: tabla, contrato y bandeja (borrador)

- Estado: **Borrador.** Se lanza con T-01, T-02 y T-03 decididas (`dudas.md`).
- Programador: uno, carril K (CORE servidor). Modelo: **Sonnet**.
- Rama / worktree: `iter/IT-nnn-avisos` / `/root/wt/IT-nnn`
- Clasificación: **compleja** (contrato entre módulos, aislamiento por destinatario, idempotencia).
  Integración .NET obligatoria, ≤ 10 min por corrida local. Segunda revisión con Opus (DEC-170: aislamiento
  y contrato que adoptarán todos los módulos).

## Entrada
- Especificación: SPEC-CORE-003 §4 a §9 (Aprobada, DEC-238), con las correcciones T-01 y T-02.
- Historias: US-CORE-013. Criterios: AC-CORE-10, AC-CORE-11, CP-CORE-58.
- Datos del negocio: ninguno (los días de purga son de AV2). Empresa, sucursales, usuarios y roles ficticios.

## Objetivo
Un módulo publica un aviso por `IAvisos` a un usuario o a un rol de una sucursal, sin duplicarlo, y cada
usuario ve, cuenta y marca como leídos solo los suyos y los de sus roles en su sucursal.

## Alcance
- **Sí:**
  1. `core/0017_avisos.sql` (número al integrar): crea `core_aviso` (columnas de §4, con `destino_rol_id`
     por T-02; CHECK de exactamente un destino; CHECK de severidad; única `(empresa_id, clave_unica)`;
     índice `(empresa_id, destino_usuario_id, creado_en)` y otro para rol) y `core_aviso_lectura`
     (PK `aviso_id, usuario_id`). Privilegios `Leer | Insertar` en `TablasDeCore.cs`.
  2. `Core.Contratos/Avisos.cs` (nuevo): `PublicarAviso` (con `Guid? RolId`), `IAvisos.PublicarAsync`.
     Inserta en la transacción ambiente (T-03 a); misma `ClaveUnica` = éxito sin efecto ni evento.
  3. Evento `core.aviso.publicado` (versión 1, cuerpo completo) en la misma transacción.
  4. Rutas (grupo `Avisos`, DEC-067): `GET /api/v1/core/avisos?leido&severidad&pagina&tamano`,
     `GET /avisos/resumen`, `POST /avisos/{id}/leer` (204, idempotente), `POST /avisos/leer-todos` (204,
     sin críticos). Solo sesión; sin `POST` público.
  5. Rol evaluado al **leer**: usuarios activos con asignación vigente de ese rol en la sucursal de la sesión.
  6. Módulo emisor deshabilitado: `PublicarAsync` no inserta (DEC-204); lo ya publicado se sigue viendo.
  7. Filas de `catalogo-api.md` (`/core/avisos`), `catalogo-tablas.md` (de «planeado» a construida),
     `modelo-fisico.md`; `Modulos/Core/LEEME.md`.
- **No:** purga (AV2); pantalla (PA1); ningún consumidor (CR5); correo o empuje en tiempo real.

## Reglas y criterios que aplica
BR-CORE-001, 002 (filtro por empresa y sucursal en todo `SELECT`), BR-CORE-003 (sin datos sensibles; leer
no se registra), regla 11 (evento en la transacción), DEC-204, DEC-209 D17.

## Archivos reservados
Crea: `database/migrations/core/0017_avisos.sql`; `Modulos/Core/Core.Contratos/Avisos.cs`; archivos nuevos
`Avisos*` en `Core.Aplicacion`, `Core.Api` y `Core.Infraestructura`; `Pruebas/{Integracion,Unitarias}/Core/Avisos*`.
Modifica: `Modulos/Core/**` (registro del contrato, rutas, `TablasDeCore.cs`, `DeclaracionCore.cs`,
`LEEME.md`) **salvo** `Core.Contratos/Sincronizacion.cs` (IT-406); documentos: `catalogo-api.md` (filas
`/core/avisos`), `catalogo-tablas.md` y `modelo-fisico.md` (filas `core_aviso*`), esta ficha.
Mecánicos permitidos: contadores y huellas (`Cuentas*`, `CuentasPorModuloPruebas`, `DeclaracionDeTablasPruebas`,
`LecturaHistorica*Pruebas`, `CanalDePeticionesPruebas`, `instalador/pruebas/probar-*`, pruebas que cuentan
migraciones; confirmar con `git grep`). Cualquier otro archivo: detenerse y avisar.

Comprobación del coordinador: nadie tiene `Modulos/Core/**` ni `migrations/core/` (V1A-K1, V1A-L*).

## Criterios comprobables (pasa o falla; literales propios, L4)
1. `PublicarAsync` a usuario U1 de la sucursal S1 con `Tipo = "prueba.hecho.ocurrido"`, `Titulo = "Aviso uno"`
   → una fila en `core_aviso` y un renglón `core.aviso.publicado` en la bandeja de salida con ese tipo y título.
2. Dos publicaciones con `ClaveUnica = "prueba:1:2026-12-10"` → una fila y un solo evento. Con la misma clave
   en otra empresa → dos filas (una por empresa).
3. Ni usuario ni rol, o ambos → 422 `core.datos_invalidos`; título de 121 caracteres o mensaje de 501 → 422.
4. Transacción del que llama revertida tras publicar → ni aviso ni evento (la publicación viajó en ella).
5. Aviso a rol R (id fijo de un rol semilla) en S1: U1 y U2 con R en S1 lo ven; U3 con R en S2 no; U4 que
   recibe R **después** de publicar sí lo ve (rol evaluado al leer).
6. U1 marca leído → `GET /avisos/resumen` de U1 baja en 1 y el de U2 no cambia (AC-CORE-11).
7. `POST /avisos/{id}/leer` dos veces → 204 y 204, una sola fila de lectura. Carrera con barrera de los dos
   → una sola fila.
8. `leer-todos` con un `info` y un `critica` sin leer → `{ noLeidos: 1, criticosNoLeidos: 1 }`.
9. Aviso de U1 leído por U2, o de otra empresa o sucursal → 404 `core.no_existe` con el mismo cuerpo que un
   id inexistente.
10. Módulo emisor deshabilitado → `PublicarAsync` no inserta; los avisos anteriores siguen en la lista.
11. `GET /avisos?tamano=50` con 120 avisos → 50 elementos, orden `creadoEn` descendente; elemento con las
    llaves exactas `id, tipo, titulo, mensaje, severidad, creadoEn, leido, enlace`.
12. Arquitectura: `Core.Contratos/Avisos.cs` no referencia módulos; `core_aviso` y `core_aviso_lectura` sin
    `Actualizar` ni `Borrar`; ningún texto automotriz, fiscal ni de taller en los archivos nuevos (regla 2).
13. `dotnet build`, `dotnet format --verify-no-changes`, arquitectura e integración filtrada a
    `Integracion.Core.Avisos` en verde, cada corrida ≤ 10 min.

## Mutaciones que deben morir (DEC-110: seguridad y contratos)
Quitar el filtro de `sucursal_id` en la lista; quitar el filtro de empresa; evaluar el rol al publicar;
ignorar `clave_unica`; marcar críticos en «leer todos»; publicar fuera de la transacción ambiente.

## Riesgos
`IAvisos` lo consumirán todos los módulos: cambiarlo después cuesta una SC por módulo (L5). Si T-02 o T-03
no están decididas, no se lanza.

## Aprobación del plan
| Responsable técnico | Fecha | Decisión |
|---|---|---|
| | | |
