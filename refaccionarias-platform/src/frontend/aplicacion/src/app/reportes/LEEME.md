# Pantallas de reportes (IT-057, SPEC-REP-001 §6.1)

Detrás de la bandera `rep`, encendida desde que pasó el recorrido contra el servidor real (`herramientas/recorrido`, guion `reportes`). Los avisos breves van en la barra superior para no tapar la paginación.

## Rutas

- `/reportes`: lista por grupo con buscador (`lista-reportes.ts`).
- `/reportes/:reporte`: pantalla común de los 18 reportes (`reporte.ts`), guiada por `GET /rep` y por `columnas` de la respuesta. «Hoy» y los atajos de periodo salen del `hoy` de `GET /rep` (fecha local de la sucursal), nunca del reloj de la PC; se toma al abrir el reporte.
- Panel «Mis exportaciones» (`exportaciones-panel.ts`): consulta cada 5 s mientras haya una en curso.

## Contrato (en `bibliotecas/nucleo/reportes/`)

- Usa: `GET /rep`, `GET /rep/{reporte}`, `GET /rep/{reporte}/opciones/{filtro}?desde&hasta&q&pagina&tamano`,
  `GET /rep/exportaciones[/{id}[/archivo]]`. Solo lecturas; empresa y sucursal salen de la sesión.
- Filtros `vendedorId`, `cajeroId`, `cajaId`, `categoriaId`, `marcaId`, `almacenId` son selectores con las opciones del
  servidor (`selector-de-filtro.ts`); con alcance propio el filtro no aparece ni se piden opciones.
- Los totales que no son columna salen de `definicion.totales` (`clave`, `titulo`, `tipo`); sin definición no se muestran.
- La entrada del riel también se abre con `core.bitacora.consultar` (`cascaron/secciones.ts`).

## Compras (IT-468, SPEC-REP-002 §5.1)

- `compras-proveedor`, `pendientes-recibir`, `ordenes-abiertas`: salen de `GET /rep` (grupo «Compras», después de Inventario); la lista los vuelve a filtrar con `rep.compras.consultar` (`permisos.ts`, también abre la sección).
- Importes (`importeRecibido`, `importeDevuelto`, `importe`): sin `cat.costo.consultar` no hay columna, total ni orden; la lista común de `nucleo/reportes/costos.ts` no los trae, así que `costos-compras.ts` los esconde por reporte (`claveVisibleEn`). Si IT futura los pasa a `CLAVES_DE_COSTO`, se puede quitar.
- Filtros por id (proveedor, almacén, producto, categoría, marca): sin fuente de opciones en el servidor, la pantalla no los muestra (regla de `conOpciones`). Quedan el periodo, `q` y `tipo` (requisicion|orden).

## Reglas de la pantalla

- No suma nada: filas, totales, redondeo y «N registros» son del servidor (criterio 1).
- Sin `cat.costo.consultar` no hay columna, total, orden ni filtro de costo o margen (`costos.ts`).
- Cada consulta lleva un número; cambiar un filtro la invalida y atenúa lo visible (criterio 4).

## Trampas

- Los botones son `button[uiBoton]`: un `<a uiBoton>` no recibe estilo.
- La tabla (`tabla-reporte.ts`) maneja el teclado en cada `tr` (lint de accesibilidad); el foco se mueve con `closest('tbody')`.
- Las pruebas de la pantalla son lentas en frío: con carga alta del servidor una puede fallar la primera vez por tiempo.
- La muestra visual usa un simulador con datos inventados; no está en el repositorio.

## Por pagar y antigüedad (IT-473, SPEC-REP-002)

- `por-pagar` y `antiguedad` salen de `GET /rep`; la lista los filtra con `rep.pagar.consultar` (`permisos.ts`, también abre la sección). Sin fuente de opciones, el filtro de proveedor no se muestra; `soloVencidos` es lógico.
- Antigüedad: `tipo` siempre se manda (`pagar` por omisión); `cobrar` solo se ofrece con `rep.caja.consultar` (el servidor igual responde 403). `corte` no admite fechas futuras (se compara con el `hoy` de `GET /rep`). Columnas `rango1..N` salen tal cual de `columnas`; los rangos reales son dato pendiente (DN-R-02), no se inventan.
- `rep.antiguedad.sin_rangos` (422): «Aún no hay rangos de antigüedad configurados.»
