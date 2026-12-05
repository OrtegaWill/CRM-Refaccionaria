# IT-309 — Revisión (DEC-170, totales de dinero; cubre la acotada)

**Veredicto: PASA.** Ciclo 1 de 2. Revisado: f4e639bf y 97a0ad2b, en copia propia.

- **Reserva:** PASA. Solo módulo REP del servidor, sus pruebas y la ficha. `main` no toca REP desde la base (26 commits detrás, sin choque).
- **H-3:** no se reproduce. `ConsultarReportes.cs:149` excluye las columnas `persona` de las ordenables: `orden=creadaPor` es 422, no 200.
- **H-4:** PASA. `ReportesDeCaja.cs:280` usa `contexto.Pagina.Orden ?? "-cobradoNeto"`; «Sin movimiento de caja» se agrega después (`:282`), queda al final. Prueba `ReportesDeCajaYCarteraPruebas.cs:156-168` (`cobradoNeto`, `formaPago`, `-formaPago`).
- **H-5:** PASA. `ReportesDeCajaDefinidos.cs:56` declara `saldoAFavor` `DeTodo`. El total de empresa sale de una ejecución con todas las sucursales y el mismo contexto (`EjecucionDeReportes.cs:141-152`): conserva `clienteId` y `soloVencidos`. La exportación de empresa pasa por el mismo camino (`EjecucionDeReportes.cs:42`). Prueba `ConjuntoCompletoEnDosSucursalesPruebas.cs:108`: 2,417.63, no 4,835.26.
- **H-6:** PASA. `ReportesDeInventario.cs:152,177-180,197` cuenta `ConceptoId` distintos, y `ReportesDeInventarioDefinidos.cs:27-30` lo declara `DeTodo`. Prueba `ConjuntoCompletoEnDosSucursalesPruebas.cs:128`: dos almacenes y dos sucursales dan 1.
- **Prueba sin volver a correr:** corrida filtrada (`ConjuntoCompleto…AC_REP_001_empresa`, `sinCosto_de_existencias`, `ReportesDeCajaPruebas`), con candados de compilación y de pruebas y MySQL compartido: **8/8 en verde**.
- **Mutaciones (3/3 detectadas, sin cuelgues):**
  - M1 `saldoAFavor` como `Suma`: 4835.26 contra 2417.63.
  - M2 orden fijo `-cobradoNeto`: [380.15, 179.60] contra [179.60, 380.15].
  - M3 `sinCosto` como `Suma`: 2 contra 1.
- **Seguridad:** sin cambios de permisos ni de alcance. La empresa y las sucursales salen de la sesión (`ConsultarReportes.cs:131,179`). Sin secretos y sin datos reales: el cliente y el producto son ficticios.

**Menores (no bloquean):**
1. Con `alcance=empresa` y `orden`, el orden global sigue mezclando las filas «Sin movimiento de caja» de cada sucursal (`EjecucionDeReportes.cs:155`). El programador lo declara y queda fuera de H-4. Decide el coordinador.
2. H-5 con filtros (`clienteId`, `soloVencidos`) y con exportación quedó verificado por lectura de código, no con una prueba propia.

**No verificado aquí:** la batería completa y Windows. Quedan para la CI, porque no hay PR.

Limpieza: sin procesos ni contenedores propios.
