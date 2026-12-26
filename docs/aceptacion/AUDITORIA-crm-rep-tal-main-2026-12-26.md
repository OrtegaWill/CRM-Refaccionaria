# Auditoría de módulo sobre `main`: CRM, REP y TAL (IT-967)

Fecha: 2026-12-26. Base: `origin/main` (6b2cf175b). Revisor Sonnet, modo acotado (DEC-105): lectura estática del código; sin baterías pesadas. Rutas relativas a `refaccionarias-platform/src/backend/Modulos/`.

## Resultado: PASA con 3 observaciones menores y 6 mutaciones NO EJECUTADAS (ver §3)

## 1. Reglas verificadas

| Regla | Veredicto | Evidencia |
|---|---|---|
| BR-CORE-001/002 en CRM | PASA | Toda lectura/escritura de `crm_*` lleva `empresa_id` (y `sucursal_id` en oportunidades, tareas, recordatorios): `Crm/Crm.Aplicacion/Oportunidades.cs:74,198`, `Recordatorios.cs:62`, `Seguimiento.cs:109-119`, `ConsultasParaReportes.cs:23,95`. Interacciones y prospectos se leen por empresa porque el tercero es de nivel empresa: `Interacciones.cs:183`, SPEC-CRM-001 línea 308 (decisión documentada, no defecto). |
| Visibilidad de oportunidad por responsable | PASA | `Oportunidades.cs:74` y `:198-202`: sin permiso de ver todas, se filtra `responsable_id = @u`; la sucursal sale de la sesión. |
| Regla 3: CRM solo depende de TER | PASA | `Crm.*.csproj` referencian solo Core.Contratos, Terceros.Contratos, Compartido y proyectos de CRM. Ninguna consulta SQL de CRM toca tablas que no sean `crm_*` (grep de FROM/JOIN/INTO/UPDATE sin resultados ajenos). |
| BR-CORE-001/002 en REP | PASA | REP solo ejecuta SQL propio sobre `rep_exportacion`, `rep_exportacion_cupo`: con `empresa_id` en `Exportaciones.cs:40-70,149,162,167`. Los datos de otros módulos entran por contratos (`*.Contratos`) con `AlcanceDeReporte` (empresa + sucursales con permiso: `ConsultarReportes.cs:131-134,179`). |
| Excepción justificada: SQL global de REP | OBSERVACIÓN | `Exportaciones.cs:154,157` y `ProcesarExportaciones.cs:25` consultan sin `empresa_id`: es el procesador de fondo que recorre pendientes y caducadas de todas las empresas; las actualizaciones posteriores sí filtran (`ProcesarExportaciones.cs:172,190,264,292`). Aceptable, pero ver O1. |
| Permisos `rep.*.consultar` | PASA | `DeclaracionReportes.cs:11-20`; `ConsultarReportes.cs:90-91,109-134`: sin permiso general ni propio, 403 `PermisoDenegado`; sin alcance, `AlcanceNoPermitido`. |
| Costos/márgenes sin `cat.costo.consultar` | PASA | `ConsultarReportes.cs:23-33` (costo solo si hay permiso en TODAS las sucursales cubiertas, restrictivo); columnas y totales `EsCosto` (`DefinicionDeReporte.cs:38`, `TotalesDeReporte.cs:18`); la descarga lo reevalúa (`ConsultarExportaciones.cs:138,265,295`). Márgenes exigen además `rep.margen.consultar`. |
| Exportaciones sin fórmulas (PS-44) | PASA | `EscritorDeHoja.cs:174,215` escriben todo texto como `InlineString`, nunca `CellFormula`; estilo `quotePrefix` (`:221`); `ValoresDeArchivo.Limpiar` quita caracteres de control. Prueba que lo demuestra con `=cmd|...`, `+`, `-`, `@`, tab y retorno: `Pruebas/Integracion/Reportes/ReportesExportacionPruebas.cs:191-248` y `AssertSinFormulasNiVinculosNiMacros` (:110,204,244). |
| TAL: aislamiento | PASA | Listados con `empresa_id` y `sucursal_id`: `ConsultarOrdenes.cs:221`, `TecnicosYBahias.cs:48,235`; listas por empresa `AdministrarListas.cs:32`; mutaciones críticas filtran ambos: `SurtirRefacciones.Reingreso.cs:130`. TAL solo lee/escribe `tal_*`. |
| Regla 3 / regla 10 en TAL | PASA | `Taller.*.csproj`: depende de Ventas, Inventarios, Automotriz, Catalogo, Terceros, Core (permitido: TAL → VEN e INV). Sin referencias a Caja/POS. El cobro se hace con documento de VEN: `CierreTecnico.cs`/`CobroComplementario.cs` usan `Plataforma.Ventas.Contratos`; reserva/salida por `Inventarios.Contratos` (`CompletarReservas.cs:5`). El documento nace en el cierre y el cobro complementario exige `tal.consumo_no_cobrado.autorizar` (`CobroComplementario.cs:13-15`). |

## 2. Observaciones (sin hallazgo bloqueante)

- **O1 (menor, severidad baja).** Consultas de TAL por `id` hijo sin `empresa_id`/`sucursal_id` literal: `AsignarOrden.cs:73`, `EditarOrden.cs:54` (`MAX(numero)` por `orden_id`), `AlcanceDelTecnico.cs:15,36,50`, `SurtirRefacciones.Reingreso.cs:189`, `DocumentosPorSeguirDeTaller.cs:165`. El `orden_id` ya viene de una orden cargada con empresa y sucursal, así que no hay fuga hoy; defensa en profundidad faltante. Ficha propuesta: endurecer esas consultas (simple, TAL).
- **O2 (menor).** Procesador de exportaciones sin `empresa_id` en el barrido (`Exportaciones.cs:154,157`): documentar en el código que es intencional (hoy solo el comentario general lo sugiere). Ficha propuesta: comentario más prueba de que no cruza empresas.
- **O3 (informativa).** Sin PR ni CI revisados: la batería completa la corre la CI. No se corrió `gh pr checks` por ser revisión de `main` sin cambio de código.

## 3. Mutaciones (DEC-110)

Por el modo acotado (sin baterías pesadas, integración solo vía `probar-en-github.sh` sobre rama desechable) NO se ejecutaron. Estado: **no verificadas**. Prueba que debería matar cada una, localizada por lectura:

| Mutación | Estado | Prueba esperada |
|---|---|---|
| M1 quitar `empresa_id` en consulta de REP | no ejecutada | `Reportes/ConjuntoCompletoEnDosSucursalesPruebas.cs`, `CasosLiteralesDeReportesPruebas.cs` |
| M2 costo sin permiso | no ejecutada | `Reportes/ConjuntoDeMargenesParaReportes.cs` y pruebas CP-REP-61 |
| M3 celda con `=` | no ejecutada | `ReportesExportacionPruebas.cs:191-248` |
| M4 CRM lee tabla de TER | no ejecutada | solo existe la barrera por referencias de proyecto (`.csproj`); no se halló prueba de arquitectura que falle por SQL ajeno. Ficha propuesta: prueba que busque tablas no `crm_` en SQL de CRM. |
| M5 TAL cobra sin VEN | no ejecutada | `Taller/CierreTecnicoPruebas.*` |
| M6 oportunidad visible desde otra sucursal | no ejecutada | `Crm/OportunidadesPruebas.cs`, `OportunidadesEscenario.cs` |

## 4. Verificaciones

- `git status` limpio fuera del acta. Solo se agregó este archivo.
- Limpieza: sin procesos ni contenedores propios.
