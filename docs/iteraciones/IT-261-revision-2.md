# IT-261, segunda revisión (DEC-170: permisos y fiscal)

- **Fecha:** 2026-12-04. **Revisor:** segunda revisión, sesión distinta a la del programador.
- **Cambio revisado:** 00666734, 136365d2 y 36ab45fd sobre 4dcebdd3 (copia propia, desacoplada).
- **Veredicto: PASA.**

## Comprobaciones

1. **Lista aprobada.** Las marcas son exactamente las rutas «Sí» de `docs/borradores/rutas-lectura-modulo-apagado.md`: FIS 6, TER 11 y CAT 17. Ninguna marca en `/cola`, `/emisor`, `/emisor/certificados`, `/sucursal`, `/preparacion`, `/catalogos`, `/claves-concepto`, `/receptores`, `/globales/propuesta`, `/documentos-sin-comprobante`, `/importaciones/plantilla`, `/margenes-minimos` ni `/duplicados`. Las únicas marcas fuera de estos módulos son las de VEN (C2-a). PASA.
2. **Sin escrituras ni efectos.** Las lecturas de FIS (`LecturaDeComprobantes.ListarAsync`, `ObtenerAsync`, `XmlAsync` y `EstadoDeDocumentoAsync`, y `ImprimirComprobante.GenerarAsync`) solo hacen `SELECT`. El XML se entrega desde `fis_comprobante_xml`, después de comprobar su SHA-256. El PDF se arma en memoria con MigraDoc y no se guarda. Ninguna toca el PAC, la red, el CSD ni los secretos, y el lector XML prohíbe DTD y resolvedor. Un barrido de los métodos de lectura de TER y CAT que llaman las 28 rutas marcadas no encontró `INSERT`, `UPDATE`, `DELETE`, `EjecutarAsync`, bitácora, publicación, `FOR UPDATE`, `HttpClient` ni descifrado. La consulta de importaciones de CAT no devuelve `contenido`. PASA.
3. **Permisos.** Cada ruta conserva su `ConPermiso` (P2). Las pruebas fijan 200 con permiso y 403 `core.permiso.denegado` sin él. Lo no marcado, escrituras incluidas, responde 403 `core.modulo.deshabilitado`: FIS 34, TER 27 y CAT 23. PASA.
4. **Aislamiento.** Las consultas toman la empresa de la sesión, y FIS también su sucursal. Las pruebas confirman que lo ajeno no sale en las listas y que su detalle responde 404. PASA.
5. **Nada fiscal activo con `fis` apagada.** No hay migraciones, eventos, semillas ni cambios de configuración. Solo pasan los `GET` marcados de registros ya timbrados. La cola, la emisión, la cancelación y la configuración siguen negadas. PASA.
6. **Reserva.** Todos los archivos están en la fila C2-d, los tres `LEEME.md`, SPEC-CORE-002 (solo la nota) y la ficha. PASA.
7. **Pruebas.** El build Release con `-warnaserror` terminó con 0 errores. Las tres clases `LecturaHistorica{Fiscal,Terceros,Catalogo}Pruebas`, contra el MySQL compartido, dieron 6/6.

## Observaciones (no bloquean)

- La rama está 52 commits detrás de `main`. SPEC-CORE-002 cambió en las dos ramas, pero en partes distintas: la fusión de prueba no dio conflictos. Hay que actualizar la rama antes de integrar.
- Las pruebas no cuentan filas ni bitácora antes y después de cada `GET`. La ausencia de efectos está verificada por lectura del código, no por una prueba.
- Los 3 `GET` de `Terceros.Api/RutasDeImportaciones.cs` quedan negados porque no están en la lista aprobada. Es lo correcto: abrirlos pediría una aprobación nueva.
- La carga del servidor estaba en 12.5: solo se corrió lo filtrado. La batería completa queda para la CI.

Limpieza: sin procesos ni contenedores propios.
