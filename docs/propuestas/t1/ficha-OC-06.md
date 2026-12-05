# IT-nnn (OC-06) — Módulo `tal`: habilitadora del servidor del taller (borrador)

- Estado: **Borrador.** No se lanza antes del cierre de la Ola 1 (DEC-222, D-4) ni sin SC-028 aplicada (H-08).
- Programador: uno, carril P1 (servidor TAL). Modelo: Sonnet; Opus si el coordinador la juzga grande (DEC-177).
- Rama / worktree: `iter/IT-nnn-tal-habilitadora` / `/root/wt/IT-nnn`
- Clasificación: **compleja** (permisos, roles, aislamiento, migraciones de tres módulos). Integración .NET obligatoria, ≤ 10 min por corrida local.
- Iteración habilitadora de T1 (plan-terminacion.md §5.2): toma los compartidos del servidor y deja listo lo que usan OC-07 y OC-08.

## Entrada
- Especificación: SPEC-TAL-001 (Aprobada, DEC-182; modelo común B, D, E, F y §6.1 puntos 1 a 3), SPEC-TAL-003 §6.1 T8.
- Historias: US-TAL-004 (parte: máquina de estados), US-TAL-027 (parte: permisos y roles).
- Decisiones: DEC-182, DEC-222 (D-4), DEC-224 (H-08), DEC-159 (roles de origen), DEC-124 y DEC-128 punto 3 (tipos de PC).
- Datos del negocio: ninguno (no se siembra lista, campo, técnico, bahía ni importe).

## Objetivo
El servidor arranca con el módulo `tal` registrado, su migración `tal/0001`, la máquina de estados completa y probada, los permisos y los roles de taller, la serie de folios `S` y los tipos de PC que lo admiten; sin rutas de negocio todavía.

## Alcance
- **Sí:**
  1. Proyectos `Modulos/Taller/Taller.{Contratos,Dominio,Aplicacion,Api}`, código `tal`, dependencias `core`, `ter`, `cat`, `ven` y opcionales `inv`, `aut` con `IIntegracionOpcional` (copia propia, salvo que el coordinador decida mover la interfaz: pendientes, T1-1). `core_modulo` ya trae `tal` con `ter,cat,ven` (`core/0005`): no se toca.
  2. `tal/0001`: las tablas del modelo común D que son de SPEC-TAL-001 (`tal_orden`, `tal_orden_evento`) y las de §6.1 punto 3 (`tal_recepcion`, `tal_verificacion_respuesta`, `tal_pertenencia`, `tal_recepcion_borrador`, `tal_cita`, `tal_lista_verificacion`, `tal_lista_verificacion_punto`, `tal_recepcion_campo`), con llaves, índices y restricciones de la especificación, y `TablasDeTaller` con los privilegios de cada una (`tal_orden_evento` solo L I).
  3. `Orden.CambiarEstado` con la tabla B (21 filas) y `tal.orden.transicion_invalida`; las condiciones de cada fila las agrega la iteración que la usa.
  4. `DeclaracionTaller`: **todos** los permisos `tal.*` de `permisos.md` §3.4 (también los que usan T2 a T4), con sus límites, y los eventos `tal.*` de `catalogo-api.md` §7, para que ninguna iteración posterior vuelva a tocar las pruebas que leen esos documentos (pendientes, T-a).
  5. Roles de origen **Asesor de servicio**, **Jefe de taller** y **Mecánico** en una migración de `core/` con el patrón de `core/0012` (DEC-159), y sus nombres en `RolesSemilla` de los permisos de otros módulos que la matriz les da: TER, CAT, INV, VEN, FIS y CRM (`ter.tercero.consultar`, `ter.tercero.crear`, `ter.tercero.editar`, `ter.unidad.administrar`, `cat.producto.consultar`, `inv.existencia.consultar`, `ven.cotizacion.crear`, `ven.descuento.manual`, `fis.factura.emitir`, `fis.comprobante.consultar`, `crm.actividad.registrar`, `crm.actividad.consultar_todas`, `crm.oportunidad.administrar`). Donde la matriz pide límite sin cifra, nace en 0 (DEC-159).
  6. `SeriesDeFolio.Catalogo`: renglón `("tal.orden", 'S')`; `SeCreaSola` también para `tal.orden` (T4).
  7. Una migración de `syn/`: tipo Taller admite además `ter`, `cat` y `aut` (DEC-128 punto 3; T3); Almacén y Caja admiten además `tal` (T8; modelo común F, «en una sola migración»).
  8. `catalogo-api.md` §6 y §7: lo de TAL deja de decir «planeado» en lo que esta ola construye, y se aplica el texto que traiga la ficha de OC-33, si llega mientras esta está abierta.
  9. `Modulos/Taller/LEEME.md`.
- **No:** rutas de órdenes, recepción, listas, técnicos o asignaciones (OC-07, OC-08); puertos `IProcesosAbiertos`, `IImpedimentoSuspension` e `IEntidadConArchivos` (OC-07; T-d); citas (OC-21); pantallas; datos del negocio; mover `IIntegracionOpcional` de los cuatro módulos que la copian (si se decide, es otra iteración).

## Reglas y criterios que aplica
BR-TAL-002 (tabla B), BR-CORE-001/002 (aislamiento en las consultas que existan), BR-CORE-003; AC-TAL-03; NFR-PRO-04 (privilegios). Modelo común E (orden de bloqueo) se respeta desde la primera escritura.

## Dependencias revisadas (contra `origin/main`, `cd0dd43b`)
| Contrato o hecho | Estado |
|---|---|
| `core_modulo` con `tal` (`core/0005`) | Existe, `ter,cat,ven` |
| Tipo de PC `taller` solo con `tal` (`syn/0001`) | Existe; `syn/0009` ya está ocupada: la migración nueva toma el número que asigne el coordinador al integrar (hoy el siguiente libre es `0010`) |
| Siguiente número de `core/` | Hoy `0016` (último `0015_autorizacion_excluidos.sql`); lo asigna el coordinador al integrar |
| Letra `S` en `SeriesDeFolio.Catalogo` | Libre; `SeCreaSola` hoy solo cubre `inv.` |
| `TablaDeModulos` (pruebas de arquitectura) | Ya tiene `tal` con `ter, cat, ven` y opcionales `inv, aut` |
| `IIntegracionOpcional` | Cuatro copias (Ventas, Caja, Compras, Automotriz); ninguna en `Core.Contratos` |
| K12 `IArchivosVinculados` | Existe en `Core.Contratos` |
| `permisos.md` §3.4 | Tiene las columnas AS, JT y ME y los permisos `tal.*` |

## Archivos reservados
Crea:
- `src/backend/Modulos/Taller/**` (cuatro proyectos y `LEEME.md`).
- `database/migrations/tal/0001_*.sql`; una de `core/` (roles de taller) y una de `syn/` (módulos por tipo de PC), con número al integrar.
- `src/backend/Pruebas/Arquitectura/Cuentas/CuentasDeTaller.cs`; `Pruebas/Unitarias/Taller/**`; `Pruebas/Integracion/Taller/**`.

Modifica:
- `src/backend/Plataforma.sln`; `Anfitrion.Sucursal/{ModulosDeSucursal.cs, Plataforma.Anfitrion.Sucursal.csproj, AnfitrionSucursal.cs, Arranque/CuentasDeBaseDeDatos.cs, Comandos/ComandosDelServidor.cs}` (los que enumeran módulos; tocar solo si hace falta).
- `Modulos/Core/Core.Dominio/SeriesDeFolio.cs`.
- `Modulos/{Terceros/Terceros.Contratos/DeclaracionTerceros.cs, Catalogo/Catalogo.Contratos/DeclaracionCatalogo.cs, Inventarios/Inventarios.Contratos/DeclaracionInventarios.cs, Ventas/Ventas.Contratos/DeclaracionVentas.cs, Fiscal/Fiscal.Contratos/DeclaracionFiscal.cs, Crm/Crm.Contratos/DeclaracionCrm.cs}` (solo `RolesSemilla`).
- Pruebas: `Pruebas/{Arquitectura,Integracion,Unitarias}/*.csproj`; `Pruebas/Arquitectura/{ModulosDeNegocioPruebas.cs, RolesDeOrigenPruebas.cs, FoliosDeModulosPruebas.cs, FronterasDeModulosPruebas.cs, DeclaracionDeTablasPruebas.cs, Reglas/ReglasArquitectura.cs, Reglas/TablaDeModulos.cs}`; `Pruebas/Integracion/Sincronizacion/{ModulosDeLaPcPruebas.cs, TipoDePcEnElCanalPruebas.cs}`; `Pruebas/Integracion/Transversales/RolesDeOrigenPruebas.cs`; `Pruebas/Integracion/Datos/CuentasDeBaseDeDatosPruebas.cs`; las pruebas que cuentan migraciones (las que nombró IT-355; confirmarlas con `git grep` al lanzar).
- Documentos: `EXP/02-requirements/permisos.md` (solo si la prueba de roles exige ajustar algo; no se cambian permisos), `EXP/04-architecture/catalogo-api.md` §6 y §7, `EXP/05-data-model/{catalogo-tablas.md, modelo-fisico.md}` (filas de `tal/0001`, si la prueba de declaración las lee distinto), esta ficha.

Cualquier otro archivo: detenerse y avisar. `.github/workflows/backend.yml` no se toca: las pruebas `Integracion.Taller.` caen en el grupo «modulos» (pendientes, T-e).

Comprobación del coordinador antes de lanzar: IT-357, IT-355, IT-338 e IT-343 cerradas (ver `README.md`).

## Criterios comprobables (pasa o falla)
1. `ModulosDeSucursal` registra `tal` en sus dos listas; el grafo valida sin ciclos; dependencias y opcionales iguales a los literales de la prueba (`ter, cat, ven`; `inv, aut`).
2. `tal/0001` aplica sobre una base limpia y una segunda corrida no cambia nada; `DeclaracionDeTablasPruebas` y `CuentasPorModuloPruebas` en verde con `CuentasDeTaller`.
3. Con la cuenta de operar, `UPDATE` y `DELETE` sobre `tal_orden_evento` fallan por privilegio (SPEC-TAL-001 §6.1, prueba 11).
4. Prueba de tabla (AC-TAL-03), con literales propios: para cada par (origen, destino) de los 12 estados más «sin estado», `CambiarEstado` acepta exactamente las 21 filas de la tabla B y responde `tal.orden.transicion_invalida` con `estado` y `destino` en todas las demás; `entregada` y `cancelada` no tienen salida.
5. Los permisos declarados de `tal` son, uno por uno, los de `permisos.md` §3.4; solo `tal.orden.cancelar` y `tal.mano_obra.precio_bajo_minimo.autorizar` admiten límite.
6. Los roles Asesor de servicio, Jefe de taller y Mecánico existen tras migrar y traen exactamente lo que dice la matriz (prueba de roles de origen, arquitectura e integración); los límites sin cifra nacen en 0.
7. `LetraDe("tal.orden") == 'S'`, ninguna letra repetida en el catálogo y `SeCreaSola("tal.orden")` verdadero.
8. Tipos de PC (literales escritos a mano en la prueba): taller = `aut, cat, tal, ter`; almacén = `aut, cat, com, inv, tal, ter`; caja = `aut, cat, crm, fin, fis, pos, rep, tal, ter, ven`; mostrador y administración sin cambio. `AC_IT026_1` sigue probando el rechazo previo a ejecutar con un módulo que la PC de taller no admite.
9. Reglas de arquitectura en verde: Taller no referencia a POS, FIN, COM, FIS, CRM ni REP; ningún módulo del núcleo referencia a Taller (regla del giro).
10. `dotnet build`, `dotnet format --verify-no-changes` y la integración filtrada a `Taller`, `Sincronizacion`, `Transversales` y `Datos` en verde, cada corrida local ≤ 10 min.

## Mutaciones que deben morir (DEC-110: contratos y seguridad)
Agregar una transición fuera de la tabla; quitar una de las 21; dar `UPDATE` sobre `tal_orden_evento`; repetir la letra `S`; quitar `tal` del tipo Almacén; dar a Mecánico `tal.orden.consultar_todas`.

## Riesgos
Toca seis declaraciones de otros módulos (solo `RolesSemilla`) y tres carpetas de migraciones: es la iteración con más compartidos de la ola. Si una prueba que lee un documento pide más de lo reservado, se detiene y avisa (L47).

## Aprobación del plan
| Responsable técnico | Fecha | Decisión |
|---|---|---|
| | | |
