# IT-204 — Segunda revisión (DEC-170, permisos de costo)

- **Fecha:** 2026-12-04. Revisor de segunda revisión, sesión distinta a la del programador. Solo lectura: no se compiló ni se corrieron pruebas (por encargo); la evidencia de ejecución es la de la ficha y la CI.
- **Base:** `e70f5b70`..`384b5f98`. Hallazgos H1 y H3 de `docs/aceptacion/AUDITORIA-consultas-2026-12-04.md`.

## Veredicto: PASA

| # | Comprobación | Resultado |
|---|---|---|
| 1 | Exclusividad: los 6 archivos están en `Modulos/Reportes/`, `Pruebas/Integracion/Reportes/` y la ficha. RP-1 no se tocó (es de IT-202) y quedó anotado. | PASA |
| 2 | Pantalla, una sucursal: costo según la sesión (`ConsultarReportes.cs:145-147`). Empresa: `CostoDeReporte.EnTodasAsync` sobre las sucursales cubiertas (`ConsultarReportes.cs:28-34`, `:145`). | PASA |
| 3 | Orden: las columnas de costo salen de `ordenables` antes de `ValidarOrden` → 422 (`ConsultarReportes.cs:148-149`). Ningún `OrdenPorOmision` de las definiciones es columna de costo (`codigo`, `-diasSinSalida`, etc.). | PASA |
| 4 | Contexto: `cat.costo.consultar` se quita de `Permisos` sin costo (`ConsultarReportes.cs:181-185`), así `excepciones` tampoco muestra valores reservados de costo. | PASA |
| 5 | Archivo en línea y pedido en cola: usan la misma `ConsultaPreparada`; `con_costo` pedido = `p.ConCosto` efectivo (`ExportarReportes.cs:152`). | PASA |
| 6 | Generación: costo = pedido **y** vigente en las sucursales del archivo (`ProcesarExportaciones.cs:211`); nunca se agrega; se guarda el efectivo (`:250-253`); permisos del contexto recortados (`:217-221`). | PASA |
| 7 | Descarga: costo en las sucursales del archivo (`sucursales_generadas` o la del archivo), no en la de la sesión (`ConsultarExportaciones.cs:111-119`). | PASA |
| 8 | Defensa en profundidad: `EjecucionDeReportes.SinCosto` sigue quitando claves, totales y avisos de costo; las opciones de filtros piden siempre sin costo (`OpcionesDeFiltros.cs:322`, `GeneradorDeArchivoDeReporte.cs:127`). | PASA |
| 9 | Alcance empresa: `EmpresaId` sale siempre de la sesión o de la exportación guardada; ningún parámetro del cliente lo cambia. | PASA |
| 10 | Pruebas: las 3 nuevas (`ReportesCostoPorSucursalPruebas.cs:24`, `:53`, `:89`, con `Timeout`) verifican pantalla, orden 422, archivo en línea, generación, descarga 403 y `fallida` sin archivo; las dos mutaciones de la ficha mueren por lectura (prueba 1 y pruebas 2-3). | PASA (por lectura) |

## Exportación fallida si se perdió el costo y el orden era por costo

Se acepta. Generar con otro orden cambiaría lo que la persona pidió sin avisarle, y generar con ese orden dejaría ver el costo por la posición de las filas. Cerrarla como `rep.exportacion.permiso_perdido` (`ProcesarExportaciones.cs:212-215`, `:72-75`) coincide con la pantalla, que da 422 por la misma petición, y con la segunda opción que propone la auditoría para H3. No queda archivo (`archivo_id` nulo, comprobado en la prueba 3).

## Observaciones (no bloquean)

- O1. Queda una ventana entre `ArmarAsync` y `TerminarAsync`: si el costo se pierde durante la generación, el archivo se guarda con `con_costo = 1`. La descarga vuelve a mirar el permiso y da 403, así que no sale. Es el riesgo residual de H3, acotado a la duración de la generación.
- O2. Sin prueba propia para descargar un archivo de una sucursal desde una sesión de otra sucursal. El código (`ConsultarExportaciones.cs:114`) lo resuelve bien.
- O3. Pendiente declarado: `excepciones` con `alcance=empresa` oculta los valores reservados distintos del costo según la sucursal de la sesión (DEC-153). Queda fuera de H1/H3 y debe ir a la cola.
- O4. El texto de `CodigoPermisoPerdido` (`ConsultarExportaciones.cs:147`) no menciona el costo. Mejora menor de mensaje.

Limpieza: sin procesos ni contenedores propios (no se levantó nada).
