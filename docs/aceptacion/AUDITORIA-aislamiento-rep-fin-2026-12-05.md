# Auditoría de aislamiento: SQL de Reportes y bitácora y consultas de Finanzas (2026-12-05)

Revisor, solo lectura sobre `main` (`d177306e`), sin compilar ni correr pruebas. Cubre lo que
`AUDITORIA-seguimiento-2026-12-04.md` (sección «Cobertura que las auditorías dejaron sin revisar»)
dejó pendiente: SQL de los reportes y bitácora de Finanzas. Reglas: BR-CORE-001, BR-CORE-002,
SPEC-CORE-002, SPEC-FIN-001, «Aislamiento» («el crédito y los saldos son de la empresa»), SPEC-REP-001.

`M/` = `refaccionarias-platform/src/backend/Modulos/`.

## Qué se revisó

- REP: `ConsultarReportes`, `OpcionesDeFiltros`, `ExportarReportes`, `ProcesarExportaciones`,
  `ConsultarExportaciones`, `Exportaciones` (`rep_exportacion` y `rep_exportacion_cupo`).
- SQL que REP pide a los módulos dueños: `ConsultasVentasParaReportes*` (VEN),
  `ConsultasCajaParaReportes` (POS), `ConsultasInventarioParaReportes` (INV),
  `ConsultasCarteraParaReportes` (FIN), `ConsultasDeAutorizacionesParaReportes` y
  `ConsultasParaReportes` (CORE), `ConsultasCatalogoParaReportes` (CAT).
- FIN: `Consultas.cs`, `Libro.cs`, `Abonos.cs`, `SaldosIniciales.cs` (consultas), `Tareas.cs`,
  `Comun.cs` (bitácora y eventos) y el escritor y la consulta de bitácora de CORE que usa FIN.

## Sin hallazgo

- La empresa y las sucursales de todo reporte salen de la sesión (`ConsultarReportes.cs:127-131`,
  `OpcionesDeFiltros.cs:298-301`); `empresaId` y `sucursalId` de la petición se descartan
  (`ExportarReportes.cs:76`). Las exportaciones se leen por empresa y solicitante
  (`Exportaciones.cs:33-63`); el segundo plano recalcula sucursales con el permiso vigente.
- VEN, POS, INV, CORE y FIN filtran `empresa_id` y `sucursal_id IN (alcance)` en cada consulta de
  reporte. Las subconsultas de INV por `almacen_id` o `secuencia` no cruzan sucursales
  (`secuencia` es única, `inv/0001:196`). Cancelación y devolución solo ocurren en la sucursal del
  documento, así que filtrar por la sucursal de la corrección es equivalente.
- FIN acota todo por `empresa_id` de la sesión, como manda SPEC-FIN-001, «Aislamiento» (crédito, saldos y
  saldos a favor de la empresa; la sección «Crédito» es de empresa por DEC-209). Las escrituras
  toman empresa y sucursal del `Actor` de la sesión; la bitácora de FIN se escribe con la empresa
  y la sucursal de la operación (`Comun.cs:32-34`, `SaldosIniciales.cs:731-748`).

## Hallazgos

### H1. La consulta de bitácora no se acota por sucursal (media; requiere decisión)

- **Dónde:** `M/Core/Core.Aplicacion/Transversales/Bitacora.cs:95` (filtro solo por
  `b.empresa_id`) y `:109-116` (campos reservados evaluados con los permisos de la sucursal de la
  sesión). Ruta: `M/Core/Core.Api/RutasTransversales.cs:34`.
- **Regla:** BR-CORE-001 y regla dura 4 (el dato es de empresa **y** sucursal); los permisos se
  asignan por sucursal (`IAlcanceDeConsulta`). SPEC-CORE-002 §5.1 no fija el alcance.
- **Escenario:** una persona con `core.bitacora.consultar` asignado solo en la sucursal A recibe las
  entradas de bitácora de la sucursal B (abonos, reversas y saldos a favor de FIN, cortes, ajustes).
  Si tiene `cat.costo.consultar` en A pero no en B, también ve sin ocultar los costos registrados
  en B. El reporte `excepciones` de REP, en cambio, sí limita a las sucursales con permiso.
- **Corrección mínima:** filtrar `b.sucursal_id` por las sucursales donde la persona tiene
  `core.bitacora.consultar` (las entradas con `sucursal_id` nulo, de empresa, siguen visibles) y
  evaluar los campos reservados contra la sucursal de cada entrada; prueba con dos sucursales y
  permiso en una. Antes, el dueño decide si la bitácora es de empresa o de sucursal.

### H2. Total `saldoAFavor` de `cartera` duplicado con `alcance=empresa` (media; fuera de aislamiento, hallado de paso)

- **Dónde:** `M/Finanzas/Finanzas.Aplicacion/ConsultasCarteraParaReportes.cs:33` (saldo a favor de
  la empresa, sin sucursal: `fin_saldo_favor` no la tiene) y
  `M/Reportes/Reportes.Dominio/ReportesDeCajaDefinidos.cs:56` (`saldoAFavor` declarado `Suma`).
  Lo mismo para `limite` por fila (`:32`), que no se totaliza.
- **Regla:** SPEC-REP-001, totales entre sucursales (un dato de empresa repetido por sucursal se
  declara `DeTodoElAlcance`, no `Suma`; LEEME de REP).
- **Escenario:** un cliente con documentos abiertos en dos sucursales y 100.00 a favor aparece en
  las dos ejecuciones con 100.00; el total del reporte de empresa dice 200.00. No hay prueba que
  mencione `saldoAFavor`.
- **Corrección mínima:** declarar `saldoAFavor` como `TotalDeReporte.DeTodo` (o que FIN lo
  devuelva una sola vez por cliente en todo el alcance) y agregar el caso a
  `ConjuntoCompletoEnDosSucursalesPruebas`; mutación: volverlo `Suma` debe fallar.

## Límites

Sin compilar, sin pruebas ni mutaciones. No se revisaron pantallas, eventos de FIN hacia SYN ni la
sincronización de saldos entre sucursales (V1).
