# IT-204 — Revisión acotada (ciclo 1 de 2)

**Veredicto: PASA** (lectura; sin compilar ni correr pruebas). Falta CI y segunda revisión con Opus (DEC-170).

- **Reserva:** PASA. Los 6 archivos del cambio contra `e70f5b70` están en `Modulos/Reportes/`, `Pruebas/Integracion/Reportes/` o son la ficha.
- **H1:** PASA. Pantalla y archivo en línea (`ConsultarReportes.cs:144-148`), descarga en las sucursales del archivo (`ConsultarExportaciones.cs:111-119`). Las sucursales salen del servidor o de la exportación guardada.
- **H3:** PASA. `ProcesarExportaciones.cs:211-215` vuelve a mirar el permiso, nunca lo agrega, y `TerminarAsync` guarda el efectivo.
- **Contrato:** sin rutas, campos ni códigos nuevos. `rep.exportacion.permiso_perdido` ya existía y está en `catalogo-api.md:907`; SPEC-REP-001 no lo nombra, pero admite `fallida` con motivo (§4 y §9) y prohíbe ordenar por costo sin permiso (§6.1 punto 3). Fallar es una decisión restrictiva compatible.
- **Mensaje en pantalla:** no hace falta uno nuevo; el panel muestra `error.mensaje` del servidor (`exportaciones-panel.ts:76-78`).
- **Reportes sin costo:** sin cambio de contenido por lectura (`ClavesDeCosto` vacío: no hay fallo por orden). Con `alcance=empresa` solo puede cambiar la marca `con_costo`, y la descarga queda igual o menos exigente.
- **Pruebas y mutaciones:** 3 pruebas nuevas con importes literales y control positivo. Por lectura, las 2 mutaciones de la ficha mueren (H1 primera prueba; H3 tercera). No ejecutadas aquí; vale el resultado del programador hasta la CI.
- **Bloqueantes:** ninguno.
- **Menores:**
  - `ConsultarExportaciones.cs:145`: el mensaje habla de permiso o sucursal del reporte; en el caso del orden por costo no dice que basta pedirla sin ese orden.
  - Sin prueba de descarga de un archivo de una sola sucursal desde una sesión de otra (declarado en la ficha).
- **Para el coordinador (fuera de alcance, declarado):** `excepciones` con `alcance=empresa` oculta valores reservados según los permisos de la sucursal de la sesión (`ReportesDeMargenes.cs:136`); mismo patrón que H1. RP-1 sigue pendiente en Inventarios.
- **No verificado:** compilación, pruebas, formato, CI en Linux y Windows, regresión.

Limpieza: sin procesos ni contenedores propios.
