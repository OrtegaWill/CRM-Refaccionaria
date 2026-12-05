# IT-262: revisión acotada

- **Veredicto: PASA (revisión estática).** Ciclo 1 de 2. Commits `962978ae` y `f716aa76`. Sin compilar ni probar (servidor cargado, por encargo).
- **Reserva:** PASA. Los commits propios tocan 4 `Rutas*.cs` de `Inventarios.Api`, el LEEME de Inventarios, la prueba nueva y la ficha. El merge `c5dfdf3c` no trae cambios propios en conflictos.
- **Contrato:** PASA. Las 15 marcas coinciden con las 15 «Sí» de `rutas-lectura-modulo-apagado.md`. Sin marca: las 5 «No» (`/negativos`, `RutasDeExistencias.cs:35`) y las 22 escrituras. 15 + 27 = 42 rutas mapeadas.
- **Permisos y aislamiento:** PASA. Cada ruta conserva su `ConPermiso` o `ConSesion`; las lecturas revisadas filtran empresa y sucursal de la sesión (`Consultas.cs`, `Conteos.cs`, `Traspasos.cs`) y no escriben. No cambia código de aplicación.
- **Pruebas (plan §4, puntos 1 a 4):** cubiertas por lectura en `LecturaHistoricaInventariosPruebas.cs`: apagado por la API, 200 con permiso y 403 sin él en las 15, datos de otra sucursal y empresa fuera (listas, valuación 57.05, detalles 404), 27 rutas negadas y lista igual al literal. Los puntos 5 y 6 no son de C2-c.
- **Mutaciones (plan §5):** no ejecutadas por el revisor. Por lectura, la 7 muere en la prueba de la lista; la 5 (saldos sin sucursal) muere en la de lecturas, como reporta el programador.
- **Bloqueantes:** ninguno. **Menores:** ninguno.
- **No verificado:** compilación, pruebas (39/39 y 349/349 según la ficha), formato y CI (rama sin push ni PR).
- **Condiciones para fusionar:** CI verde en Linux y Windows; IT-212 e IT-252, sobre las que se apila, integradas antes o juntas; segunda revisión de seguridad que pide el plan C2 (DEC-170).
- Limpieza: sin procesos ni contenedores propios.
