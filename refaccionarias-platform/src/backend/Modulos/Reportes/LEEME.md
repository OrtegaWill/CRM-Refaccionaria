# Módulo REP (reportes operativos) — resumen

SPEC-REP-001 §6.1, IT-056 parte 1 (ventas). Proyectos: `Reportes.Contratos`, `Reportes.Dominio`, `Reportes.Aplicacion`, `Reportes.Api`. Solo lectura (BR-REP-001): sin tablas de negocio; nadie depende de REP.

## Rutas (`/api/v1/rep`)
- `GET /rep` (sesión): reportes que el usuario puede abrir y cuyo módulo dueño está encendido.
- `GET /rep/{reporte}/opciones/{filtro}?desde&hasta&q&pagina&tamano` (parte 3): `{ datos: [{ id, nombre }], pagina, tamano, total }`, con el permiso, módulo y alcance del reporte; con alcance propio solo la persona de la sesión; el filtro debe estar en la definición del reporte (si no, 404). Las fuentes son `IFuenteDeOpciones` (`OpcionesDeVentas`: vendedorId, autorizadorId, marca, categoria; `OpcionesDeExcepciones`: solicitanteId, autorizadorId, accion); **la parte 2 agrega almacén y cajero con otra fuente y una línea en `ReportesModulo`**. `GET /rep` marca cada filtro con `conOpciones` y trae `totales: [{ clave, titulo, tipo }]` (los que no son columna; los de costo solo con `cat.costo.consultar`).
- `GET /rep/{reporte}`: `ventas`, `descuentos`, `descuentos-autorizados`, `devoluciones`, `mas-vendidos`, `vendedores`. Permisos: `rep.ventas.consultar` (todo lo de la sucursal) o `rep.ventas.consultar_propias` (solo lo propio). Sin `PUT`/`POST`/`DELETE`.
- Respuesta y errores: §6.1 punto 1. 403 `rep.alcance.no_permitido`, 403 `core.modulo.deshabilitado`, 422 `rep.periodo.*`, 422 `rep.consulta.demasiado_amplia` (30 s).

## Contratos
- Usa: `IConsultasVentas` (VEN, `Ventas.Contratos/ConsultasParaReportes.cs`), `IPeriodosDeReporte`, `IAlcanceDeConsulta`, `IUsuarios`, `IModulosHabilitados`, `IParametros`, `IConfiguracionDeEmpresa` (CORE).
- Ofrece: nada. CORE ofrece además `IArchivosGenerados` (la exportación, parte 4).

## Tablas y parámetros
Ninguna tabla propia. `database/migrations/rep/0001`: parámetros `rep.periodo_maximo_dias` (93), `rep.periodo_maximo_exportacion_dias` (1100), `rep.filas_en_linea`, `rep.filas_maximas_hoja`, `rep.filas_maximas_pdf`, `rep.exportacion_horas`. `syn/0006` abre REP en las PC de tipo caja y mostrador (administración ya admite todo).

## Reglas que no se ven en el código
- Venta = documentos con `creado_en` en el periodo en cualquier estado; cancelaciones y devoluciones restan en SU fecha, atribuidas al vendedor del documento original. Nunca se filtra por estado.
- Cada consulta corre en una transacción de solo lectura (REPEATABLE READ): filas y totales salen del mismo instante. Los totales son de todo el filtro.
- Alcance propio: el filtro de vendedor es siempre la sesión; pedir otro es 403 `core.permiso.denegado`. `alcance=empresa` exige el permiso general (con el propio, 403) y suma las sucursales donde el usuario lo tiene: ejecuta cada una con su alcance y agrega la columna `sucursal` (primera). Con `orden` pedido las filas se ordenan entre todas las sucursales (desempata sucursal y orden natural) y después se pagina; sin él van por sucursal. `lugar` de `mas-vendidos` es global.
- `rep.moneda.mezclada` no puede ocurrir en E1 (toda venta toma la moneda de la empresa); el código existe y no se lanza. Lo demuestra una prueba.

- Totales entre sucursales: cada total se declara en la definición (`TotalDeReporte`): `Suma`, `Derivado` (porcentaje: se recalcula con los totales ya sumados) o `DeTodoElAlcance` (se pide al módulo con todas las sucursales; hoy `descuentoPromedio`, cuya base no sale en el contrato). Uno sin declarar lanza y una prueba lo detecta. Un conteo distinto o un máximo nuevo se declara `DeTodoElAlcance` o `Derivado`, nunca `Suma`.
- `redondeo` = documentos − Σ filas; nunca pasa de un centavo por fila.

## Trampas
- REP nunca lee tablas ajenas: cada módulo implementa su `ConsultasParaReportes` sobre las suyas.
- Pruebas: el conjunto `ConjuntoDeVentas` arma todo por la API; los totales esperados están escritos a mano. Los documentos de "otra sucursal" se logran moviendo filas con SQL (`ReportesDeAlcancePruebas`).
- Volumen: `VolumenDeReportesPruebas` con `PLATAFORMA_VOLUMEN_REP=1` (y `PLATAFORMA_VOLUMEN_REP_DOCS`); no corre en la CI.
- Volumen (200,000 documentos): índice `ven/0005` (empresa, producto, creado_en, id) para el nombre del producto (última venta); sin él, ventas por producto y más vendidos tardaban 1.5 s y crecían con el catálogo.
- Zonas: las pruebas reubican `creado_en` por SQL y cambian `core_empresa.zona_horaria` (Tijuana y Nueva York en día de cambio, Auckland y Honolulu al otro lado de la fecha).
- Importes de prueba con decimales distintivos; `JsonElement.Parse`, nunca `JsonDocument.Parse(...).RootElement` (CA2026).

## Márgenes y excepciones (parte 3, SPEC-REP-001 §2.5)
- `margenes` (agrupar producto, marca, categoría) y `ventas-bajo-margen`: permiso `rep.margen.consultar`, sin alcance propio; VEN los calcula (`IConsultasVentas.MargenesAsync/BajoMargenAsync`, `ConsultasVentasParaReportesMargenes.cs`). Costo de la línea = el de la salida copiado al vender; sin costo (`costo_unitario` nulo o 0) la venta va en `ventaSinCosto` y no entra al margen; devolución con el costo de su salida, salvo `noReingresa`, que conserva el costo (la pérdida queda en el margen); cancelación resta venta y costo. Totales: `ventaSinImpuesto` = Σ filas y `redondeo` lo lleva al de los documentos (I12; sin filtro de línea); `costo` se redondea una vez sobre la suma sin redondear (I13).
- **Sin `cat.costo.consultar`:** VEN recibe `ConCosto: false` y no lee costos; además `ConsultarReportes.SinCosto` quita de columnas, filas, totales y avisos toda clave de `DefinicionDeReporte.ClavesDeCosto` (columnas `EsCosto` y totales `EsCosto`); el orden por esas columnas es 422. Sin `rep.margen.consultar` los reportes no aparecen y dan 403.
- `excepciones` (módulo `core`, permiso `core.bitacora.consultar`): `IConsultasAutorizaciones` (CORE, `ConsultasDeAutorizacionesParaReportes`). Una pendiente con `vence_en` pasado es `vencida`. Una reservada (DEC-153) devuelve valor y unidad nulos y la descripción genérica a quien no tiene el permiso de su `accion`; `valorSolicitado`, `unidad` y `descripcion` no ordenan (`SinOrden`). Índice `core/0013` (empresa, sucursal, solicitada_en, id).
- Una definición nueva declara en `TotalesPropios` todo total que no sea una columna: la prueba `AC_IT056_5` falla si un reporte devuelve uno sin declarar.

## Exportación (parte 4, SPEC-REP-001 §6.1 punto 4)
- `GET /rep/{reporte}?formato=xlsx|pdf` (`ExportarReportes`): `PrepararAsync(..., exportar: true)` valida igual que la pantalla (periodo hasta `rep.periodo_maximo_exportacion_dias`); cuenta filas; más de `filas_maximas_hoja|pdf` es 422; en línea si el periodo y las filas caben, si no 202 + `rep_exportacion` (huella única `huella_en_curso`: repetir no duplica; máximo 3 en curso).
- `EjecucionDeReportes` (sin sesión) corre en línea o `RecorrerAsync` por partes de 2,000 filas en una transacción de solo lectura; con `alcance=empresa` junta las sucursales en memoria (límite conocido).
- `GeneradorDeArchivoDeReporte` + `EscritorDeHoja` (OpenXml en flujo; todo texto inline con `quotePrefix`, nunca fórmulas) y `EscritorDePdf` (MigraDoc).
- `ProcesarExportaciones` + `ProcesadorDeExportaciones` (hosted, `Reportes:Exportacion:SegundosEntreRevisiones`): toma con comparación de `version`; «procesando» de hace más de 10 min se retoma (3 intentos); `CaducarVencidasAsync` borra el contenido y deja la fila. Permisos del solicitante en `permisos`/`con_costo`/`solo_usuario_id` (fijados al pedir); la descarga revalida permiso y costo.
- **Encabezado:** la razón social sale de `IDatosDelComprobante.ObtenerAsync(empresaId, sucursalId)` de CORE (sin sesión, la usa el segundo plano; una sucursal ajena a la empresa devuelve nulos). Los filtros van con nombre: persona o texto por la fuente de opciones (`IFuenteDeOpciones`); lo que no se resuelve (sin fuente, o fuera del periodo) dice «aplicado», nunca el identificador.
- **Tope con `alcance=empresa`:** el orden global junta las filas en memoria; más de `Reportes:AlcanceDeEmpresa:FilasMaximas` (100,000) es 422 `rep.alcance.demasiadas_filas` en pantalla y en archivo. Cada sucursal se pide con límite, así que no se carga completa.
- **PDF:** el ancho de la tabla sale de `PageSetup.GetPageSize` (PageWidth sin fijar daba columnas de ancho negativo; solo se vio abriendo el archivo).
- **Pruebas** (`Pruebas/Integracion/Reportes`): `ReportesExportacionPruebas` abre la hoja (`SpreadsheetDocument.Open`, validador de OpenXml) y lee el PDF por el texto de sus páginas (`ArchivosDeReporteDePrueba`; WinAnsi, una cadena `Tj` por palabra: se compara sin espacios). `Reportes:Exportacion:SegundosEntreRevisiones` va en 3600 por variable de entorno (`PruebaDeExportacion`; una sola colección, no hay carreras) y se procesa a mano con `ProcesarExportaciones`; `ReportesExportacionConServicioPruebas` lo deja en 1 y comprueba el servicio de verdad. Volumen: `VolumenDeExportacionPruebas` (`PLATAFORMA_VOLUMEN_REP=1`).
- **Trampas:** `filas_maximas_hoja` y `_pdf` tienen mínimo 1,000 y 100: las pruebas bajan `minimo` en `core_parametro_definicion` por SQL. Un parámetro cambia una vez por prueba (`core.version_obsoleta`). Un retorno de carro al inicio de un texto vuelve como salto de línea al leer el XML; sigue siendo texto con `quotePrefix`. Una mutación en `ConsultarReportes` línea 125 (columnas de la definición) no llega al archivo: las columnas del archivo salen del ejecutor y de `SinCosto`.
