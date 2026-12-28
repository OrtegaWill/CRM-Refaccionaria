# Mutaciones M1 a M6 de CRM, REP y TAL (IT-977, sobre `origin/main` 69c107802)

Fecha: 2026-12-26. Revisor Sonnet. Cada mutación fue un solo cambio en una rama `desechable/IT-977-mN` (ya borradas), probada con `probar-en-github.sh` (M4 también en local). Resultado: 5 mueren por aserción, 1 sobrevive. Origen: `AUDITORIA-crm-rep-tal-main-2026-12-26.md` §3.

| M | Mutación (archivo) | Filtro | Corrida | Veredicto |
|---|---|---|---|---|
| M1 | quitar `AND empresa_id = @e` en `PorIdAsync` (`Reportes.Aplicacion/Exportaciones.cs:40`) | `ExportacionesDeLaEmpresaPruebas`, `ConjuntoCompletoEnDosSucursalesPruebas`, `CasosLiteralesDeReportesPruebas` | 52002974507 | **SOBREVIVE**: 11 de 11 pasan |
| M2 | `CostoDeReporte.EnTodasAsync` devuelve `true` (`ConsultarReportes.cs:30`) | `ReportesDeMargenesPruebas`, `ReportesCostoPorSucursalPruebas`, `ReportesDeComprasPruebas` | 52007865952 | MUERE por aserción: 3 fallas en `ReportesCostoPorSucursalPruebas` (`Assert.DoesNotContain` «costo»; esperaba Forbidden y dio OK) |
| M3 | celda de texto que empieza con `=` se escribe como `CellFormula` (`EscritorDeHoja.cs:173`) | `ReportesExportacionPruebas` | 52011627233 | MUERE por aserción: 2 fallas `AC_IT056_8_*` (`Assert.Empty`) |
| M4 | constante con `SELECT id FROM ter_tercero` en CRM (`Oportunidades.cs`) | `FronterasDeCrmPruebas` | 52015680646 (0 pruebas: ver N1); local `dotnet test Pruebas/Arquitectura` | MUERE por aserción, solo en local: `AC_IT972_el_codigo_real_de_crm_no_nombra_tablas_ajenas_sin_excepciones` («nombra 'ter_tercero'») |
| M5 | `CierreTecnico.cs:245` no crea el documento de VEN (`&& Environment.ProcessId < 0`) | `CierreTecnicoPruebas` | 52016992801 | MUERE: 27 de 34 fallan; 5 por aserción (`Assert.Equal`/`Single`), 22 por `InvalidOperationException` (JSON nulo, ruido; no se cuentan) |
| M6 | quitar `AND sucursal_id = @s` en `CargarAsync` (`Crm.Aplicacion/Oportunidades.cs`) | `OportunidadesPruebas` | 52018481205 | MUERE por aserción: `T09_N01_...otra_sucursal_u_otra_empresa_es_404` (esperaba NotFound) |

## Sobreviviente y observaciones
- **M1 sobrevive.** Ninguna prueba de REP pide una exportación de otra empresa por id: el aislamiento de `PorIdAsync` está sin cubrir. Ficha propuesta (compleja, REP; reserva `Reportes.Aplicacion/Exportaciones.cs` y `Pruebas/Integracion/Reportes/ExportacionesDeLaEmpresaPruebas.cs`): prueba que la empresa B consulta, descarga y cancela el id de una exportación de la empresa A y recibe 404; repetir M1 y que muera. Mismo hueco por revisar en `PorIdDelSolicitanteAsync` y el conteo de `:149`.
- **N1.** `pruebas.yml` solo corre `Pruebas/Integracion`; las pruebas de `Pruebas/Arquitectura` (incluida la de fronteras de CRM de IT-972) no entran en `probar-en-github.sh` (filtro sin coincidencias, corrida verde). Ficha propuesta (simple, CI): que el flujo también corra `Pruebas/Arquitectura`, o documentar que se corren en local.
- **N2.** El directorio de trabajo compartido de las sesiones tenía un `mut.sh` de otra sesión (IT-986) que pisó el mío; lancé por error una corrida duplicada de esa sesión (52011478467, rama `desechable/IT-986-m3`, no mía). Sin efecto en los resultados.

Limpieza: ramas `desechable/IT-977-*` borradas (local y origen); sin procesos ni contenedores propios.
