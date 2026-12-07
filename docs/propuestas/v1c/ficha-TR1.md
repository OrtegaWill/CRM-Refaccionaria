# IT-nnn (V1C-TR1) — TER: roles de tercero y criterios de segmento (borrador)

- Estado: **Borrador.** Se lanza con T-05 decidida (`dudas.md`).
- Programador: uno, carril T (TER servidor). Modelo: **Sonnet**.
- Rama / worktree: `iter/IT-nnn-ter-roles` / `/root/wt/IT-nnn`
- Clasificación: **compleja** (contrato entre módulos, transacción ambiente, duplicados, volumen).
  Integración .NET obligatoria, ≤ 10 min por corrida local. Sin segunda revisión Opus.

## Entrada
- Especificación: SPEC-CRM-002 §5 («Contratos internos que usa»), §6.1, §6.6 (Aprobada, DEC-238); SPEC-TER-001.
- Historias: US-CRM-010 (alta y conversión, lado TER), US-CRM-012 (criterios, lado TER).
- Datos del negocio: ninguno. Terceros ficticios.

## Objetivo
CRM puede dar de alta un prospecto con datos mínimos, detectar el duplicado, agregar un rol y listar
terceros por criterios propios de TER, sin tocar tablas de TER.

## Alcance
- **Sí:**
  1. `Terceros.Contratos/RolesDeTercero.cs` (nuevo): `IRolesDeTercero` con `RegistrarProspectoAsync(empresaId,
     DatosMinimosDeProspecto { Nombre, Telefono?, Correo? })` → `Registrado(id)` | `Duplicado(id)`;
     `AgregarRolAsync(empresaId, terceroId, rol)` (idempotente; `cliente`, `prospecto`); `RolesAsync`.
     Corre en la transacción ambiente del que llama (T-05).
  2. Duplicado (BR-TER-001): mismo identificador fiscal no genérico (`IIdentificadoresGenericos`) o mismo
     teléfono normalizado en la empresa.
  3. `Terceros.Contratos/CriteriosDeSegmento.cs` (nuevo): `ICriteriosDeSegmento.ListarAsync(empresaId,
     CriteriosDeTer { Clasificaciones?, Zonas?, Roles?, ConUnidades? }, saltar, tomar)` → página de
     `{ terceroId, nombre }` y total; sin «público en general».
  4. Implementación en `Terceros.Aplicacion`, registro en `Terceros.Api`; bitácora del alta y del rol.
  5. Prueba de volumen con 100,000 terceros (variable de entorno, fuera de la CI) y `EXPLAIN` documentado
     en `Modulos/Terceros/LEEME.md`; índice nuevo solo si `EXPLAIN` lo pide (entonces `ter/0003`, avisar).
- **No:** rutas HTTP nuevas; criterios de compras (VS1); nada de CRM.

## Reglas y criterios que aplica
BR-TER-001, BR-CRM-001, BR-CORE-001, 003; CLAUDE.md regla 3 (CRM solo → TER).

## Archivos reservados
Crea: `Modulos/Terceros/Terceros.Contratos/RolesDeTercero.cs`, `CriteriosDeSegmento.cs`; archivos nuevos en
`Terceros.Aplicacion`; `Pruebas/Integracion/Terceros/RolesDeTercero*`, `CriteriosDeSegmento*`.
Modifica: `Modulos/Terceros/**` (registro, `LEEME.md`); `database/migrations/ter/0003_*` solo si `EXPLAIN`
lo exige (avisar antes); esta ficha. Mecánicos permitidos: los contadores de siempre si hay migración.

Comprobación del coordinador: nadie tiene `Modulos/Terceros/**` (V1A-TER de V1-a).

## Criterios comprobables (literales propios, L4)
1. `RegistrarProspectoAsync(E1, { Nombre: "Prospecto Uno", Telefono: "5550001111" })` → `Registrado(id)`;
   el tercero tiene exactamente el rol `prospecto`.
2. Mismo teléfono escrito `"555 000 1111"` → `Duplicado(id del criterio 1)`; no hay segundo tercero.
3. Mismo teléfono en la empresa E2 → `Registrado` (aislamiento).
4. Sin teléfono ni correo, o nombre vacío → error de datos (`core.datos_invalidos`).
5. `AgregarRolAsync(E1, id, "cliente")` dos veces → una fila `cliente`; `prospecto` se conserva.
6. `AgregarRolAsync` con el tercero de E2 desde E1 → «no existe»; ninguna fila nueva.
7. Transacción del que llama revertida → ni tercero ni rol (viajan en ella).
8. `ICriteriosDeSegmento` con `Roles: ["cliente"], Zonas: [Z1]` sobre 6 terceros ficticios → exactamente los
   2 ids esperados escritos en la prueba; «público en general» nunca aparece.
9. Página de 50 sobre 120 → 50 y total 120, orden estable por nombre e id.
10. Arquitectura: `Terceros.Contratos` no referencia CRM ni VEN; `crm` sigue dependiendo solo de `ter`.
11. Build, formato, arquitectura e integración filtrada a `Integracion.Terceros.` en verde, ≤ 10 min.

## Mutaciones que deben morir
Comparar el teléfono sin normalizar; buscar duplicado fuera de la empresa; agregar el rol sin idempotencia;
incluir «público en general» en criterios.

## Aprobación del plan
| Responsable técnico | Fecha | Decisión |
|---|---|---|
| | | |
