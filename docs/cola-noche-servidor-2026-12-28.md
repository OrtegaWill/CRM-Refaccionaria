# Cola nocturna del servidor, 2026-12-28 (IT-1090 a IT-1099)

Planificador del servidor, 2026-12-27/28. Diez fichas **solo de pruebas** (cero cambios de producto), escritas desde especificaciones Aprobadas y huecos documentados, para unas 12 horas de dos frentes de servidor: **VPS** (integración en GitHub, DEC-298) y **lab-refax** (Docker local con `probar.sh`, DEC-324/325; una compleja a la vez). Todas crean un archivo de prueba nuevo y distinto; disjuntas entre sí y con los PR abiertos al 2026-12-28 (`gh pr list --state open --json number,files`). Sin FIS (DEC-310), sin respaldo local (DEC-309), sin OpenCode, sin IT-859/IT-860.

| Orden | Ficha | Frente | Tipo (DEC-104) | Carga estimada | Revisor | Dependencias | Archivo nuevo (`Pruebas/Integracion/…`) |
|---|---|---|---|---|---|---|---|
| V1 | IT-1090 lecturas de COM ajenas (10 grupos de rutas; M1–M6) | VPS | compleja (seguridad) | 2.5 h | Sonnet | ninguna | `Compras/LecturasDeComprasAjenasPruebas.cs` |
| V2 | IT-1092 lecturas de VEN ajenas (8 grupos; M1–M6) | VPS | compleja (seguridad, importes) | 2.5 h | Sonnet + Opus | ninguna | `Ventas/LecturasDeVentasAjenasPruebas.cs` |
| V3 | IT-1094 POS por identificador: cajas, turnos, corte, reapertura, pagos (3 variantes; M1–M6) | VPS | compleja (dinero) | 3 h | Sonnet + Opus | ninguna | `Caja/RutasDeCajaAjenasPruebas.cs` |
| V4 | IT-1096 opciones de filtros de REP con datos ajenos (M1–M5) | VPS | compleja (seguridad) | 2 h | Sonnet | ninguna | `Reportes/OpcionesDeReportesAjenasPruebas.cs` |
| V5 | IT-1098 inventario de topes de cuerpo y 413 por módulo (M1–M5) | VPS | compleja (contrato) | 2 h | Sonnet | ninguna | `Anfitrion/TopesDeCuerpoDeclaradosPruebas.cs` |
| L1 | IT-1091 escrituras de COM sobre documento ajeno (M1–M6) | lab-refax | compleja (seguridad, inventario) | 2.5 h | Sonnet + Opus | ninguna | `Compras/AccionesDeComprasAjenasPruebas.cs` |
| L2 | IT-1093 escrituras de VEN sobre documento ajeno (M1–M6) | lab-refax | compleja (dinero, inventario) | 2.5 h | Sonnet + Opus | tras L1 (una a la vez) | `Ventas/AccionesDeVentasAjenasPruebas.cs` |
| L3 | IT-1095 cuentas por pagar de FIN ajenas (M1–M5) | lab-refax | compleja (dinero) | 2 h | Sonnet + Opus | tras L2 | `Finanzas/PorPagarAjenoPruebas.cs` |
| L4 | IT-1097 CAT: precios de sucursal y escrituras del catálogo ajenas (M1–M6) | lab-refax | compleja (precios) | 2 h | Sonnet + Opus | tras L3 | `Catalogo/CatalogoAjenoPruebas.cs` |
| L5 | IT-1099 PS-46 paginación extrema en todas las listas (M1–M5) | lab-refax | compleja (contrato) | 2.5 h | Sonnet | tras L4 | `Transversales/PaginacionExtremaPruebas.cs` |

**Orden recomendado.** VPS: V1 → V2 → V3 → V4 → V5 (en serie; la CI la vigila el coordinador y el VPS no la espera para tomar la siguiente: DEC-260 punto 3). lab-refax: L1 → L2 → L3 → L4 → L5 (una compleja a la vez por memoria). Paquetes de revisión (DEC-107): {IT-1090, IT-1091} COM, {IT-1092, IT-1093} VEN, {IT-1094, IT-1095} dinero (Opus), {IT-1096, IT-1097}, {IT-1098, IT-1099} transversales.

**Reservas:** solo el archivo nuevo de cada fila y su ficha. El coordinador las registra en `docs/estado.md` al lanzar (este PR no toca `estado.md` ni `cola-de-trabajo.md`).

**Regla común:** si un caso da 2xx con un recurso ajeno, el programador se detiene, no corrige y reporta defecto de producto con `archivo:línea` (plantilla de aislamiento, DEC-333).

**Pregunta abierta (no bloquea):** IT-1098, ¿toda ruta de escritura debe declarar tope de cuerpo aunque no lleve `Idempotency-Key`? Si sí, es cambio de producto con ficha propia.
