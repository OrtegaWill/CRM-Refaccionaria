# CAT (catálogo comercial) — resumen

SPEC-CAT-001. Servidor: `Catalogo.Api`, `Catalogo.Aplicacion` (SQL directo), `Catalogo.Dominio`, `Catalogo.Contratos`. Sin nada de giro (regla 2).

## Rutas (`/api/v1/cat`)
- Conceptos: `GET|POST /conceptos`, `GET|PUT /conceptos/{id}`, `POST /conceptos/{id}/desactivar|reactivar`, `GET /conceptos/{id}/historial`, `GET|POST /conceptos/{id}/equivalencias`, `PUT …/equivalencias/{equivalenciaId}`.
- Clasificaciones: `GET|POST /categorias|marcas|unidades|impuestos`, `GET|PUT …/{id}`.
- Precios de sucursal (IT-596, IT-607): `GET|PUT /politicas-precio-sucursal`, `GET|POST /precios-sucursal`, `GET /precios-sucursal/fuera-de-politica`, `POST /precios-sucursal/{id}/cancelar` (abajo).
- Precios: `GET|POST /listas-precio`, `GET|PUT /listas-precio/{id}`, `GET|POST /precios`, `POST /precios/cambio-masivo`, `POST /precios/{id}/cancelar`, `GET|PUT /margenes-minimos`.
- Importaciones: `GET|POST /importaciones`, `GET /importaciones/{id}|plantilla` (en segundo plano).

## Contratos que ofrece (en proceso; la empresa la pasa quien llama; lo ajeno no aparece)
- `IConceptos`: por id, código, lote y búsqueda de ids (`BuscarIdsAsync`: fragmento de código, código de barras o nombre, sin descripción; `BuscarIdsPorTextoAsync`: nombre y descripción por texto completo, para AUT); `ImpuestosAsync` (impuestos activos por concepto, con o sin precio; sin impuestos, lista vacía).
- `IServicios.ObtenerVariosAsync`: precio mínimo y duración; solo conceptos de tipo servicio.
- `ArchivosDeConceptos` (`IEntidadConArchivos` de CORE): imágenes de `cat_concepto`, alcance de empresa (DEC-212, N-11): se ven en todas las sucursales.
- `IEquivalencias.SonEquivalentesAsync`: sustituir `conceptoId` por `equivalenteId`; la declarada por el primero, o una bidireccional al revés. Solo activas, sin transitividad.
- `IPrecios` (vigente y copia de lo vendido), `IListasPrecio`, `IMargenesMinimos`, `ICategorias`, `IConsultasCatalogo` (REP).
- Puntos de extensión que otros implementan: `IFuenteBusqueda`, `IOperacionesDeConcepto`.
No usa a otro módulo de negocio.

## Tablas (`database/migrations/cat`)
`cat_concepto`, `cat_codigo`, `cat_producto_detalle`, `cat_servicio_detalle`, `cat_categoria`, `cat_marca`, `cat_unidad_medida`, `cat_conversion_unidad`, `cat_impuesto`, `cat_concepto_impuesto`, `cat_lista_precio`, `cat_precio`, `cat_politica_precio_sucursal`, `cat_precio_sucursal` (`cat/0006`), `cat_margen_minimo`, `cat_equivalencia`, `cat_importacion`.

## Orden de bloqueos
La fila que se cambia (`FOR UPDATE`) con su `version`; en precios, primero la lista compartida (`FOR SHARE`) y después el precio: así lo hacen el alta, el cambio masivo y la importación (que toma las listas que cita su archivo antes de validar y las retiene hasta confirmar), y esperan un cambio de forma en curso para juzgar con la que quede (IT-343). Cancelar bloquea solo el precio (`FOR UPDATE OF p`): no pide la lista. Bitácora y evento al final. Al cambiar el sustituto, después de la fila editada se bloquea cada eslabón de la cadena (IT-334): dos ediciones que cerrarían un ciclo caen en bloqueo mutuo y el reintento (el del filtro de idempotencia o, sin clave, el de `EditarAsync`) rechaza la perdedora. Esa lectura no se vuelve a hacer sin `FOR UPDATE`.

## Trampas
- La lista de conceptos sin texto ordena por `nombre, id` con `ix_cat_concepto_empresa_id_nombre_id` (`cat/0003`, IT-381): no cambies ese orden sin otro índice. `BuscarIdsAsync` (el filtro de texto de existencias) usa `LIKE '%…%'`, que recorre la empresa sin índice; en la medición (30,000 conceptos, unos 40 ms) ni un índice cubriente ni reescribir el `OR` con subconsulta como unión lo mejoraron de forma medible, y FULLTEXT o prefijo cambiaría la búsqueda (IT-381). Se deja como está.
- El costo de referencia es sin impuesto: costo y margen mínimo se comparan contra el precio sin impuesto (`PrecioNeto`, con las tasas activas del concepto) en el alta de precio, el cambio masivo y la importación (IT-343).
- Una lista con precios (también cancelados) no cambia `impuestoIncluido`: 422 `cat.lista.impuesto_no_modificable`; se crea otra lista (IT-343).
- Toda sentencia por identificador lleva además `empresa_id`, también en las uniones (IT-227).
- Cambiar el margen mínimo exige además `cat.precio.administrar` con alcance de empresa (DEC-209).
- El costo y el margen solo salen por HTTP con `cat.costo.consultar`; los contratos en proceso no lo filtran.
- Un costo o margen nuevo que se anote en la bitácora se agrega a `CamposReservadosDeBitacora` en `CatalogoModulo` (hoy `costoReferencia`, CP-CORE-59, y `margenMinimo`, DEC-212 N-09). CORE compara solo el nombre del campo, en toda la bitácora: usa un nombre que ningún módulo emplee para otra cosa.
- Los registros de `cat_margen_minimo` escritos antes de IT-248 guardan el margen como `porcentaje` (la bitácora no se edita): se declara reservado solo para esa entidad (tercer argumento de `CamposReservadosDeBitacora`).
- El precio mínimo de un servicio está en la misma forma que captura la empresa (con o sin impuesto).
- Pruebas: `Pruebas/Integracion/Catalogo`.
- Importación (IT-302): los importes llevan punto decimal y sin separador de miles (una coma es error de la fila). En `precio`, más de dos cifras tras el punto es error de la fila aunque sean ceros (se cuentan las cifras escritas, no el valor; DEC-219 H-32 B, IT-373); `costo_referencia` admite cuatro decimales. `codigo_barras` en una fila existente se agrega a los códigos del concepto (la edición reemplaza el conjunto). Toda regla nueva del alta, la edición o el precio se repite en `ValidarAsync`, o la simulación aprueba lo que después se rechaza.
- Historial del concepto: con filtro de `tipo` o sin permiso de costo se recorre toda la bitácora del concepto en CAT para filtrar antes de paginar; `total` cuenta registros, `datos` trae un renglón por campo.

## Lectura con el módulo apagado (IT-261, DEC-212)

Con `cat` deshabilitado responden solo 17 `GET` marcados `.LecturaHistorica()`: categorías, marcas, unidades e impuestos (lista y uno), conceptos (lista, uno, historial y equivalencias), importaciones (lista y una), listas de precio (lista y una) y precios; piden su permiso de siempre. Márgenes mínimos, la plantilla y toda escritura, 403 `core.modulo.deshabilitado`. Una ruta nueva nace sin marca (DEC-212). Prueba: `Pruebas/Integracion/Catalogo/LecturaHistoricaCatalogoPruebas`.

## Contratos en lote (IT-384, P-12b)
`IPrecios.CopiasParaLasLineasAsync` y `IMargenesMinimos.MinimosAsync` dan lo mismo que sus versiones individuales (la prueba `PreciosPorLotePruebas` lo compara concepto por concepto) con un número fijo de consultas: 3 para copias (conceptos, precios, impuestos) y 1 para mínimos, en vez de 3 y 1 por concepto (16 conceptos: 45 contra 3, y 14 contra 1). Lotes de 200 identificadores. El concepto ausente, inactivo o sin precio vigente no aparece en el resultado.

## Tipo «concepto» (IT-390, OC-33)
`POST /cat/conceptos` admite `tipo: "concepto"`: nace con `manejaExistencias = false` (`true` da 422 `cat.concepto.sin_existencias`), sin bloque `servicio` (422 `core.datos_invalidos`) y con tipo inmutable. Se vende y se cotiza sin almacén, reserva ni movimiento de inventario (VEN e INV se rigen por `manejaExistencias`; COM lo rechaza con BR-CAT-005). La importación **no** admite filas `concepto` (D-T3, provisional). No se siembra ningún concepto, precio ni clave SAT. Pruebas: `TipoConceptoPruebas`.

## Alta urgente en mostrador (IT-545, SPEC-CAT-003)
`POST /conceptos/alta-urgente` (`cat.producto.alta_urgente`, roles de la sucursal salvo «Dirección (consulta)»; `AltaUrgenteDeConceptos`, solo registrada en la sucursal). Solo con enlace vigente (`cat.alta_urgente.sin_central`). Una transacción: concepto `producto` con `revision_estado = 'por_revisar'` y `alta_sucursal_id` (`cat/0004`), códigos, impuestos y precio; reutiliza `AdministrarConceptos.CrearAsync` y `AdministrarPrecios.DefinirAsync`. Sin lista usa el parámetro `ven.lista_precio_por_omision` (DEC-268), pedido a CORE. Trampas: la autorización bajo el costo se liga a código, nombre, lista, importe, costo e impuestos (el id del concepto cambia en cada intento); además del alta normal cruza código interno contra códigos de barras. En esta ruta lo repetido es 409 con `existente.id`. Los eventos `cat.concepto.creado` y `cat.precio.cambiado` llevan el registro completo (con costo). La marca viaja en versión y línea base como campos opcionales que no se escriben si son nulos. Pruebas: `AltaUrgentePruebas`.

## Aplicación en el central (IT-546, SPEC-CAT-003 §6)
`Sincronizacion/AplicadorDeCatalogo.cs` (`AplicadorDeEventosDeCatalogo`, registrado en `RegistrarParaElCentral`) aplica `cat.concepto.creado` y `cat.precio.cambiado`: copia, idempotente por id, `Falta`/`OtraEmpresa`; un precio nuevo cierra al anterior de su lista y uno existente solo avanza de versión. No aplica `cat.concepto.actualizado` ni un concepto con detalle de servicio (el evento no trae el id de esa fila): van a revisión.
Código repetido (`cat/0005`): solo un alta «por revisar» que choca se guarda con `revision_motivo = 'codigo_repetido'` (columnas `codigo_unico` y `valor_unico`, nulas en esas filas). Es la cola de la oficina; mientras exista, `ExportarAsync` falla (422 `syn.version.no_publicable`). Trampa para adoptar o unir: quitar la marca exige que el código deje de repetirse (también el de la pieza unida, o la sucursal rechazaría la versión). Pruebas: `AplicacionDeCatalogoEnElCentralPruebas`.

## Adoptar y unir en el central (IT-549, SPEC-CAT-003 §6 paso 2, CP-10)
`RevisarAltasUrgentes` (`AdoptarAsync`, `UnirAsync`; sin rutas todavía (la lectura ya está en el portal, IT-687), que traduce `SesionDelPortal` a `SesionDeRevision` y exige `syn.revision.resolver`). Solo sobre `por_revisar` (si no, `cat.concepto.transicion_invalida`). Sin eventos (llega por versión), con bitácora `adoptar`/`unir` y `revisado_por`/`revisado_en`.
- Adoptar: código, nombre, categoría o precio (precio nuevo, el anterior se cierra; bajo el costo se rechaza: el portal aún no autoriza). Código interno de otro: 409 `cat.concepto.codigo_repetido`; código de barras de otro: 409 `cat.codigo.repetido` (se une).
- Unir: `sustituido` y `unido`, sustituto `activo`. Si su código choca se le pone el dado o un sufijo `~…`, y se le quitan los códigos de barras que ya son de otro. No toca ventas ni existencia.
- Ambos limpian `revision_motivo` de quien deja de chocar. La activación suelta primero los códigos que cambian (código temporal), para que otro concepto los tome en la misma versión. Pruebas: `RevisionDeAltasUrgentesPruebas`.

## Bandeja de altas urgentes en el portal (IT-687, SPEC-SYN-003 §6 y §7.3)
`RutasDeAltasUrgentesDelPortal` (solo central; el anfitrión aplica `ConSesionDePortal()` al grupo): `GET /api/v1/portal/cat/altas-urgentes?empresaId&sucursalId&motivo&pagina&tamano` y `GET …/{id}`, con `syn.revision.resolver` (texto: CAT no referencia a SYN; D1).
- Alcance: cada sucursal de `SucursalesPermitidas` por `IPermisosDelPortal.EnSucursalAsync`; un alta se ve por su `alta_sucursal_id` (D2). `empresaId`/`sucursalId` solo filtran: fuera del alcance, 404 `core.no_existe`; visible sin el permiso, 403. El permiso exige alcance de empresa: un rol de sucursal recibe 403.
- `RevisarAltasUrgentes.ListarAsync` (solo `por_revisar`, orden `creado_en, id`, paginada) y `UnaAsync` (cualquier estado de revisión, para ver lo adoptado o unido; un concepto normal no existe aquí). Toda consulta filtra por el par empresa y sucursal de alta.
- Cada alta: categoría, precio abierto (el primero por inicio), `nota` (motivo de ese precio), `revisionMotivo` (`codigo_repetido` del concepto o de alguno de sus códigos), `chocaCon` (`por`: `codigo` o `codigoBarras`). `motivo` solo admite `codigo_repetido` (otro: 422). `costoReferencia` se omite sin `cat.costo.consultar` en la sucursal del alta.
- Adoptar y unir por el portal: siguiente ficha. Pruebas: `AltasUrgentesEnElPortalPruebas` y los casos de `PortalAlcancePruebas`.

## Sección de versión «empresa» (IT-518, SPEC-SYN-002 §8.5)
`Catalogo.Aplicacion/Sincronizacion`: `SeccionDeVersionDeCatalogo` (`ISeccionDeVersion`, registrada en `CatalogoModulo`, después de CORE) y `CapturaDeCatalogo` (formato).
- Bloque `{ formato: 1, seccion: "cat", empresaId, unidades, conversiones, impuestos, marcas, categorias, conceptos, servicios, codigos, conceptoImpuestos, listas, precios, margenes, equivalencias }`, canónico (listas por `id`, importes F2, costos y porcentajes F4, factor F6, fechas UTC con milisegundos; sin columnas de origen ni `version`). Lleva `costoReferencia` y márgenes: viaja entre servidores, no a usuarios. No lleva `cat_importacion`, imágenes ni `cat_producto_detalle` (CAT nunca la escribe; la cuenta de operar solo la lee).
- Validar (sucursal, sin escribir): formato, filas de otra empresa, ids repetidos, referencias internas, ciclos (categoría padre, sustituto), ids que en la base son de otra empresa, llaves únicas en el bloque y contra filas locales que sobreviven.
- Activar: compara cada fila en su forma canónica y escribe solo lo distinto; orden de `CapturaDeCatalogo.Tablas`; categorías y conceptos en orden topológico; en precios, primero los que dejan de estar abiertos. Códigos, impuestos por concepto y conversiones se reemplazan por conjunto, solo de los conceptos y unidades que el bloque trae; una fila distinta se borra y se inserta con el mismo id (la cuenta de operar no tiene UPDATE en esas tablas). Nunca borra conceptos, precios ni clasificaciones (lo creado por la sucursal se queda).
- Empresa: por `IConfiguracionDeEmpresa` al exportar y al activar (puede llegar en el bloque de CORE de la misma versión). Moneda de la lista: solo `MonedasDeCatalogo.Mxn` (DEC-116, la regla de la ruta), sin leer tablas de CORE. Eso y las fallas de llave, referencia o regla de tabla (MySQL 1062, 1451, 1452, 3819) salen como `InvalidOperationException` `cat.version.*`: la versión queda rechazada y sigue la anterior (si salieran como `MySqlException`, SYN la reintentaría sin fin).
- Trampa: dos filas existentes que intercambian una llave única (clave; el código del concepto ya no: se suelta antes) chocan a media activación y la versión se rechaza. Pendiente: descuentos (sección de VEN) e imágenes por resumen (§8.5).
- Pruebas: `Pruebas/Integracion/Catalogo/SincronizacionDeCatalogoPruebas`.

## Escritura cerrada con el central (IT-511, SPEC-SYN-002 §5)
Las 21 escrituras de CAT llevan `.EscrituraDelCentral()` (`Core.Contratos/DatosDelCentral.cs`): con un enlace vigente de la empresa responden 409 `syn.dato.lo_administra_el_central`; las lecturas no cambian. La única escritura abierta de CAT es el alta urgente (arriba); `POST /conceptos` sigue cerrada. Prueba: `Pruebas/Integracion/Sincronizacion/EscrituraCerradaPruebas`.

## Línea base «adoptar» (IT-524, SPEC-SYN-002 §8.6)
`LineaBaseDeCatalogo` (`IExportadorDeLineaBase`, módulo `cat`, registrada en `RegistrarParaElCentral`). Mismas 13 listas y forma canónica que la versión (`CapturaDeCatalogo`), en bloques de 500 filas `{ formato: 1, seccion: "cat", lista, empresaId, filas }`; las listas que no se apuntan a sí mismas se paginan por `id`; categorías y conceptos salen completos en orden topológico (padre y sustituto antes).
- Cargar (central): formato, empresa del bloque y de cada fila = la autenticada, ids sin repetir; un id que en el central es de otra empresa rechaza el bloque; inserta solo lo que falta (no actualiza: repetir no cambia nada). Fallas 1062, 1451, 1452 y 3819 → `InvalidOperationException` `cat.linea_base.rechazada` (SYN deja la línea base rechazada con `carga_rechazada`). Lo cargado nace con `creado_en` del central y `version = 1`, sin columnas de origen (como la versión).
- Totales de todo el historial: `filas.<lista>`, `importePrecios`, `importePreciosActivos`; sin costo ni margen. Día o rango (conciliación): vacío. La empresa sale de `ISucursales.ListarTodasAsync` (CORE), sin leer sus tablas.
- El central carga CAT con `CatalogoModulo.RegistrarParaElCentral` (sin `ProcesadorDeImportaciones`).
- Pruebas: `Pruebas/Integracion/Catalogo/LineaBaseDeCatalogoPruebas` y `Sincronizacion/Central/LineaBaseCatalogoEInventariosPruebas`.

## Precios de sucursal, parte A (IT-596, SPEC-CAT-002 §4, §5, §7 a §9)
La resolución y la copia en VEN (IT-603) y la sincronización y «fuera de política» (IT-607) están abajo.
- `AdministrarPoliticasDePrecioSucursal` (`Catalogo.Aplicacion/PreciosDeSucursal.cs`): `PUT` con `cat.precio.administrar` (alcance de empresa) y `.EscrituraDelCentral()` (D3: una sucursal enlazada no tiene política, y por eso tampoco precio de sucursal). Una por (empresa, lista, categoría; nula = la lista, llave sobre la columna generada `alcance`). Se edita en su lugar con `version` y bitácora (D2); un campo nulo no cambia. No se siembra ninguna (DP-26).
- `AdministrarPreciosDeSucursal`: `POST` y cancelar con `cat.precio_sucursal.administrar` (alcance sucursal; semilla Gerente de sucursal y, por la regla de arquitectura de que el rol Administrador de empresa trae todo CAT, también él). La sucursal sale de la sesión; los registros no se editan (cierre de vigencia, como `cat_precio`).
- Reglas puras en `ReglasDePrecioDeSucursal`: política aplicable (activa, `vigente_desde` alcanzado; la de la categoría gana a la de la lista) y rango `[P×(1+min%), P×(1+max%)]` sobre el precio de empresa vigente en `vigenteDesde`, con mínimo hacia arriba y máximo hacia abajo al centavo (D1); límites incluidos.
- Errores: 422 `cat.precio_sucursal.sin_politica` (también si no hay precio de empresa vigente: no hay rango), 422 `cat.precio_sucursal.fuera_de_politica` con `rango`, los `cat.precio.*` y 428 bajo el costo (precio sin impuesto, `PrecioNeto`; documento ligado a sucursal, concepto, lista e importe).
- Orden de bloqueos: lista `FOR SHARE` → política `FOR SHARE` → precio de sucursal abierto `FOR UPDATE`. 409 `core.version_obsoleta` si el abierto cambió mientras se esperaba el bloqueo (se compara con una lectura sin bloqueo previa), si empieza en el mismo instante que el nuevo o por llave repetida. Cancelar bloquea solo el precio.
- Evento `cat.precio_sucursal.cambiado` (fila completa, sin costo) y bitácora en `cat_precio_sucursal` (`alta`, `cancelacion`) y `cat_politica_precio_sucursal` (`alta`, `cambio`). `autorizacion_id` sin llave foránea a CORE (modelo-logico §8).
- Pruebas: `Pruebas/Unitarias/Catalogo/ReglasDePrecioDeSucursalPruebas`, `Pruebas/Integracion/Catalogo/PreciosDeSucursalPruebas`.

## Precios de sucursal, parte B: resolución (IT-603, SPEC-CAT-002 §5, §6 y §10)
- `PreciosEnProceso` (`IPrecios`) toma la sucursal de `IContextoOperacion` (sin cambiar firmas). Con sesión de la misma empresa: el precio de sucursal vigente en la fecha se usa si `ReglasDePrecioDeSucursal.Resolver` lo deja dentro de la política aplicable en esa fecha, con el rango sobre el precio de empresa de esa misma fecha; si no, el de empresa. Sin precio de empresa: nulo aunque haya de sucursal. Sin sesión (fondo, central) o de otra empresa: siempre el de empresa.
- `PrecioVigente.Origen` (`OrigenesDePrecio`: `empresa`, `sucursal`; nulo solo en copias que arma VEN). Con origen `sucursal`, `PrecioId`, `Importe` y vigencia son los del precio de sucursal. AUT (búsqueda y ficha) lo hereda sin cambios.
- Individual y lote resuelven igual: el lote lee políticas una vez por llamada y, solo si la lista tiene alguna activa, una consulta más por lote de 200 (`cat_precio_sucursal` por el índice `empresa, sucursal, lista, concepto, desde`). Volumen: 50 000 conceptos y 5 sucursales, un lote de 200 más una línea por debajo de 1 s (`VolumenDePrecioDeSucursalPruebas`).
- D3: un `PUT` de política que ya rige con `vigenteDesde` futuro: 422 `core.datos_invalidos` (la política se edita en su lugar y quitarla hasta esa fecha apagaría los precios de sucursal). Al crearla sí se admite futura.
- D5: una sucursal enlazada al central sigue sin política (IT-596 D3), así que ahí nada cambia hasta la ficha C.
- Pruebas: `ReglasDePrecioDeSucursalPruebas` (resolución), `PreciosPorLotePruebas` (lote = individual con sesión, S1 contra S2, sin sesión), `Ventas/PrecioDeSucursalEnLaVentaPruebas`.

## Precios de sucursal, parte C: fuera de política y sincronización (IT-607, SPEC-CAT-002 §5 a §7; SPEC-SYN-002 §8.3, §8.5, §8.6)
- `GET /precios-sucursal/fuera-de-politica` (`cat.precio_sucursal.administrar`, paginado, solo la sucursal de la sesión): precios activos abiertos o programados (`vigente_hasta` nulo o futuro) que en `evaluadoEn` (hoy, o su inicio si es futuro) no se aplicarían, juzgados con `ReglasDePrecioDeSucursal` como al resolver. Cada uno con `precioEmpresa`, `rango` (nulos si no hay de dónde sacarlos) y `motivo`: `sinPolitica`, `sinPrecioEmpresa`, `fueraDeRango`. Cuatro consultas fijas (precios, políticas, precios de empresa de esas llaves vigentes desde hoy, y el filtro se pagina en memoria); orden código del concepto, inicio, id. Sin costo.
- Versión «empresa»: lista `politicas` (después de `listas`; `CapturaDeCatalogo`, `TablaCat.Opcional`): sigue `formato: 1`; si falta se lee vacía. Referencias a `listas` y `categorias`; llave (lista, categoría o «lista»). Una política local con la misma llave y otro id rechaza la versión (D4, no se fusiona). Se actualiza en su lugar; activar no borra.
- Línea base: 14 listas de la versión y, al final y solo aquí, `preciosSucursal` de la sucursal que exporta (`TablaCat.DeSucursal`, `CapturaDeCatalogo.TablasDeLineaBase`). El central rechaza el bloque si una fila no es de la sucursal autenticada (`cat.linea_base.rechazada: trae una fila de otra sucursal`). Totales: `filas.politicas`, `filas.preciosSucursal` (de esa sucursal) e `importePreciosSucursal`. Un central anterior rechaza la línea base con listas nuevas (D3: el central se actualiza primero).
- Central: `AplicadorDePrecioDeSucursal` (`cat.precio_sucursal.cambiado`, registrado en `RegistrarParaElCentral`). Idempotente por id y `version`; empresa del cuerpo = la del sobre (`OtraEmpresa`), sucursal del cuerpo = la del sobre (`Error`); `Falta` sin concepto, lista o usuario que canceló (llave foránea). El alta cierra el abierto anterior (`abierto = 1`, inicio menor); la cancelación primero cancela y después reabre el que cerraba en su inicio. `creado_por` nulo (D2: el evento no lo trae). Clave: `cat.concepto`.
- Trampa (D1): con sucursal enlazada nadie puede cambiar la política hasta que exista el portal (IT-596 D3): el `PUT` sigue cerrado con `.EscrituraDelCentral()`.
- Pruebas: `FueraDePoliticaPruebas`, `SincronizacionDePrecioDeSucursalPruebas`, y las de versión y línea base de arriba.
