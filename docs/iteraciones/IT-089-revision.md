# IT-089 — Revisión, ciclo 1 (revisor, Opus, 2026-12-03, por lectura)

Único bloqueante: tres archivos de CORE fuera de la reserva escrita; **el coordinador la amplía** (estaban libres) y queda levantado.

A corregir en IT-089: «excepciones» en segundo plano filtra con todos los permisos guardados y solo revalida dos (`ReportesDeMargenes.cs:137`, `ReportesDeCaja.cs:17`); revalidar todos.

Menores para el expediente: la descarga solo revalida permiso del reporte y de costo (cumple SPEC-REP-001 §6.1); con alcance empresa el autorizador solo sale en la sucursal de quien pidió; sin prueba de alcance empresa en segundo plano.

## Ciclo 2 (revisor, Sonnet, por lectura): **PASA**

Revalida todo y solo quita (`ProcesarExportaciones.cs:224`). Menor: `con_costo` solo se revalida al descargar.
