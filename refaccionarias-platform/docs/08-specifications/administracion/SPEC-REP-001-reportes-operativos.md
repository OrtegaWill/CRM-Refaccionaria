# SPEC-REP-001 — Reportes operativos e indicadores básicos

| | |
|---|---|
| Módulo | REP |
| Entrega | E1 (indicadores de taller en E2) |
| Estado | **Aprobada** para E1 el 2026-12-03 por delegación del dueño del producto (DEC-160), que la confirma al revisarla |
| Depende de | SPEC-VEN-001, SPEC-INV-001, SPEC-POS-001, SPEC-FIN-001; en E2, SPEC-TAL-001 y SPEC-TAL-004 |
| Decisiones | ADR-005 (REP solo lee consultas publicadas) |

## 1. Objetivo

Dar al gerente y al dueño la información para dirigir la operación diaria, con cifras que coinciden exactamente con los documentos que las originan.

## 2. Alcance

Incluye: reportes de ventas, vendedores, inventario, caja, cartera y márgenes; exportación a hoja de cálculo y PDF; generación en segundo plano de los pesados; en E2, cuatro indicadores del taller.

No incluye: reportes de compras completos, consolidado entre sucursales, tablero ejecutivo e indicadores comerciales (V1); analítica avanzada (futuro).

## 3. Requisitos, reglas e historias

| Tipo | Identificadores |
|---|---|
| Requisitos | FR-REP-001 a 007, 012; FR-TAL-050 |
| Reglas | BR-REP-001 |
| Historias | US-REP-001 a 005 |
| Casos de uso | UC-REP-01 |
| Criterios de aceptación | CP-REP-50 a 54 |

## 4. Entidades y modelo de datos

`rep_exportacion` (`reporte`, `filtros`, `formato`, `estado`, `archivo_id`, `solicito_id`, `solicitado_en`, `terminado_en`). REP no tiene tablas de datos de negocio: cada módulo publica consultas de lectura en su paquete de contratos y REP las compone.

## 5. Definición de los reportes

Las fórmulas son PROPUESTAS; las fuentes listan los reportes sin definirlos [D-01 §7.13].

| Reporte | Fórmula o contenido | Fuente | Permiso |
|---|---|---|---|
| Ventas por periodo | Suma del total de documentos confirmados en el periodo, menos devoluciones registradas en el periodo; desglose por día, caja, vendedor, producto, marca, categoría, forma de pago | VEN, POS | `rep.ventas.consultar` |
| Descuentos | Suma del monto de descuento por tipo; lista de líneas con excepción autorizada y su autorizador | VEN, CORE | `rep.ventas.consultar` |
| Devoluciones y cancelaciones | Documentos, importes, motivos y autorizadores | VEN | `rep.ventas.consultar` |
| Más vendidos | Cantidad e importe por producto en el periodo | VEN | `rep.ventas.consultar` |
| Rendimiento de vendedores | Ventas netas, número de documentos, descuento promedio y devoluciones por vendedor | VEN | `rep.ventas.consultar` |
| Existencias y valuación | Existencia × costo promedio por producto y almacén, a la fecha | INV | `rep.inventario.consultar`; valuación con `cat.costo.consultar` |
| Por agotarse | Productos con disponible menor o igual al punto de reorden | INV | `rep.inventario.consultar` |
| Sin movimiento | Productos con existencia y sin salidas en N días | INV | `rep.inventario.consultar` |
| Negativos y reservas | Negativos pendientes; reservas activas con su documento | INV | `rep.inventario.consultar` |
| Cortes de caja | Por turno: esperado, declarado, diferencia, autorizador | POS | `rep.caja.consultar` |
| Cobros por forma de pago | Suma de pagos confirmados menos devueltos | POS | `rep.caja.consultar` |
| Cartera | Saldo por cliente, vencido y por vencer | FIN | `rep.caja.consultar` |
| Márgenes | (Importe sin impuesto − cantidad × costo al vender) por línea; agregado por producto, marca y categoría | VEN | `rep.margen.consultar` |
| Ventas bajo margen | Líneas con autorización por margen | VEN, CORE | `rep.margen.consultar` |
| Excepciones | Autorizaciones del periodo por tipo, solicitante y autorizador; autoautorizaciones | CORE | `core.bitacora.consultar` |
| Indicadores de taller (E2) | Indicadores 1, 2, 10 y 12 de `06-modules/taller/README.md` §8 | TAL | `rep.taller.consultar` |

## 6. Contratos de API

| Operación | Ruta | Permiso |
|---|---|---|
| Consultar un reporte | `GET /rep/{reporte}?desde=&hasta=&…` | El del reporte |
| Exportar | `GET /rep/{reporte}?formato=xlsx` o `pdf` | El del reporte |
| Estado de una exportación en segundo plano | `GET /rep/exportaciones/{id}` | Quien la solicitó |
| Lista de reportes disponibles | `GET /rep` | Sesión; solo los de módulos habilitados y con permiso |

### 6.1 Contrato detallado (coordinador, DEC-076 A; contrato primero)

Lo fija el coordinador para que la interfaz y el servidor se construyan en paralelo. No cambia el alcance de §2 ni las decisiones de DEC-160; precisa las fórmulas de §5 con las columnas que existen en `database/migrations` (las de cancelaciones y devoluciones son `ven/0003` y `ven/0004`, de IT-050). Lo que el servidor descubra que no cuadra se reporta y no se inventa. Las dudas van al final (T = técnica, N = de negocio). **Donde difiera de §5, §6 o §12, prevalece esta sección.** Los indicadores de taller son E2 y no entran.

#### 1. Reglas comunes
- **Solo lectura (BR-REP-001).** REP no lee tablas de otros módulos: pide los datos por los contratos del punto 5. Cada consulta y cada exportación corre completa en una sola transacción de solo lectura con vista consistente, de modo que filas, totales y páginas de un archivo salen del mismo instante. Ninguna ruta crea, cambia ni cancela un documento.
- **Periodo.** `desde` y `hasta` son fechas de calendario (`AAAA-MM-DD`) obligatorias en los reportes marcados «periodo», **inclusivas las dos**, en la zona de la sucursal. CORE las convierte en instantes: se toma `creado_en >= inicio(desde)` y `creado_en < inicio(hasta + 1 día)`. Nunca se usa el día UTC ni la hora de la PC. Un día de cambio de horario dura 23 o 25 horas y no se pierde ni repite nada. El día de una fila se asigna con esos mismos límites. **Reportes «al momento».** No llevan periodo: muestran la situación al generarse y la respuesta lo dice en `generadoEn`. «Hoy» es la fecha local de la sucursal.
- **Sucursal.** Por omisión, la de la sesión (BR-CORE-002). Ninguna ruta acepta `empresaId` ni `sucursalId`. `alcance=empresa` suma las sucursales que el usuario cubre con el permiso del reporte y agrega la columna `sucursal`; sin una asignación de empresa, 403 `rep.alcance.no_permitido`. Un filtro que nombre algo de otra empresa o sucursal no cubierta responde 404 `core.no_existe`. **Alcance propio.** Con `rep.ventas.consultar_propias` el filtro `vendedorId` es siempre el usuario de la sesión; con `rep.caja.consultar_propios`, el cajero del turno es siempre él. Pedir el de otra persona responde 403 `core.permiso.denegado`. Quien tiene también el permiso general ve todo.
- **Paginación y orden.** `pagina` (desde 1) y `tamano` (50 por omisión, máximo 200). `orden` admite una sola clave de columna, con `-` para descendente; cada reporte dice la suya por omisión. El identificador de la fila desempata siempre, para que una página no repita ni salte filas. Una clave desconocida, o de una columna omitida por permisos, responde 422 `core.datos_invalidos`.
- **Totales sobre todo el filtro,** nunca sobre la página; son iguales en todas las páginas y en la exportación. Las cantidades de productos con unidades distintas no se suman.
- **Redondeo (DEC-142).** Los importes de documentos, pagos, abonos y cortes ya están en centavos y se suman tal cual. Los de línea (`DECIMAL(18,6)`) se suman con todos sus decimales y **cada grupo mostrado** se lleva a centavos, mitad hacia arriba. Como la venta se redondea por documento, la suma de los grupos puede diferir por centavos del total de los documentos: la diferencia se muestra en `totales.redondeo` y no se reparte. Así, **Σ de todas las filas + `redondeo` = total**, exacto. Los porcentajes llevan dos decimales, se calculan con importes sin redondear y van en `null` si el divisor no es mayor que cero. **Moneda.** Una sola, la de la empresa, en `moneda`. Si el filtro encontrara otra, 422 `rep.moneda.mezclada`: no se suman monedas.
- **Respuesta 200:** `{ reporte, periodo?: { desde, hasta, zona }, alcance: "sucursal"|"empresa", generadoEn, moneda, agrupar?, columnas: [ { clave, titulo, tipo } ], datos: [ { …una propiedad por columna } ], totales: { … }, avisos: [ { codigo, mensaje } ], pagina, tamano, total }`. `tipo` es `texto`, `codigo`, `fecha`, `fechaHora`, `importe` (2 decimales), `costo` (4), `cantidad` (4), `porcentaje` (2), `entero`, `logico` o `persona` (`{ id, nombre }`). La pantalla y los archivos se arman con `columnas`. Una fila trae además los identificadores para abrir el documento (`documentoId`, `conceptoId`, `clienteId`), que no son columnas ni se exportan. **Sin datos:** 200 con `datos: []` y totales en cero. No es un error.

| HTTP | `codigo` | Cuándo |
|---|---|---|
| 400 | `core.peticion_mal_formada` | Fecha, número o identificador ilegible |
| 403 | `core.permiso.denegado`, `core.modulo.deshabilitado`, `rep.alcance.no_permitido` | Sin permiso; REP o el módulo dueño deshabilitado; alcance de empresa no cubierto |
| 404 | `core.no_existe` | Reporte desconocido, filtro ajeno o exportación de otra persona |
| 422 | `rep.periodo.requerido`, `rep.periodo.invertido`, `rep.periodo.excede_maximo` | Falta una fecha; `hasta` es anterior a `desde`; más días que el máximo, y entonces trae `maximoDias` y, si cabe en una exportación, `exportable: true` |
| 422 | `rep.consulta.demasiado_amplia` | La consulta en línea pasó de 30 segundos: se cancela en la base y se sugiere acotar o exportar |
| 422 | `core.datos_invalidos` | Filtro, `agrupar` u `orden` no admitido por ese reporte, con `detalle` |

**Parámetros nuevos** (valores técnicos, nivel empresa): `rep.periodo_maximo_dias` 93 (en línea), `rep.periodo_maximo_exportacion_dias` 1,100, `rep.filas_en_linea` 5,000, `rep.filas_maximas_hoja` 200,000, `rep.filas_maximas_pdf` 5,000 y `rep.exportacion_horas` 72.

#### 2. Reportes de E1
Ruta: `GET /api/v1/rep/{reporte}`. «Ventas» es `rep.ventas.consultar` o `rep.ventas.consultar_propias`; «Caja», `rep.caja.consultar` o `rep.caja.consultar_propios`.

**2.1 Qué cuenta como venta, cancelación y devolución (base de todos los reportes de VEN)**

- **V** = documentos de `ven_documento` con `creado_en` en el periodo, **en cualquier `estado`**. **C** = filas de `ven_cancelacion` con su propio `creado_en` en el periodo. **D** = filas de `ven_devolucion` con su propio `creado_en` en el periodo. El estado actual del documento no se filtra: si se filtrara, cancelar hoy una venta de ayer cambiaría el reporte de ayer, que DEC-160 prohíbe (T1, N1).
- **Venta neta = Σ V.`total` − Σ C.`importe` − Σ D.`importe`.** Un documento con devoluciones no se puede cancelar (SPEC-VEN-003), así que nada se resta dos veces.
- **Valor de una línea vendida** = `ven_documento_linea.base + Σ ven_documento_linea_impuesto.monto`. No se usa `importe`, que no trae el impuesto cuando `precios_con_impuesto = 0`. El valor de una línea cancelada es ese mismo; el de una devuelta, `ven_devolucion_linea.importe`. **A quién se atribuye.** Toda corrección se atribuye al vendedor (`vendedor_id`) y a la caja (`turno_id` → caja) **del documento original**, en la fecha de la corrección (N2).

| Situación | Efecto |
|---|---|
| Cancelada el mismo día | El día suma la venta y resta la cancelación: neto cero, y las dos se ven en sus columnas |
| Cancelada otro día | El día de la venta no cambia; el día de la cancelación resta el `total` completo. Un periodo con solo correcciones puede quedar negativo y así se muestra |
| Devolución parcial o en varias partes | Cada parte resta su importe en su fecha. La última agota el total del documento al centavo |
| Venta a crédito o pendiente de cobro | Cuenta completa el día del documento, se haya cobrado o no |
| Abono | No es venta: aparece en `cobros` y baja `cartera` |
| Pago con saldo a favor | La venta cuenta completa; el saldo aplicado no es dinero de caja y no aparece en `cobros` |
| Devolución a saldo a favor | Resta la venta neta; no toca la caja |
| Cambio entregado y reembolso | El cambio no es venta ni cobro: lo cobrado es `importe − cambio`. El reembolso es un pago negativo en la fecha y el turno de quien devuelve, no en los de la venta |

**2.2 Reportes de ventas (módulo requerido: VEN)**

| Reporte | Permiso | Filtros además del periodo | Columnas | Orden por omisión |
|---|---|---|---|---|
| `ventas` | Ventas | `agrupar` = `dia` (omisión), `caja`, `vendedor`, `producto`, `marca`, `categoria`, `formaPago`; `vendedorId`, `cajaId`, `clienteId`, `conceptoId`, `marca`, `categoria` | La del grupo y: `documentos`, `ventaBruta`, `cancelado`, `devuelto`, `ventaNeta`, `impuestos`, `ventaNetaSinImpuesto` | `dia`; en los demás, `-ventaNeta` |
| `descuentos` | Ventas | `vendedorId` | `tipo`, `lineas`, `otorgado`, `cancelado`, `neto` | `-neto` |
| `descuentos-autorizados` | Ventas | `vendedorId`, `autorizadorId`, `excepcion` = `descuento` o `precio` | `fecha`, `folio`, `cliente`, `vendedor`, `codigo`, `descripcion`, `cantidad`, `excepcion`, `precioLista`, `precioAplicado`, `descuentoPorcentaje`, `descuentoMonto`, `autorizador`, `heredada`, `cancelada` | `-fecha` |
| `devoluciones` | Ventas | `tipo` = `cancelacion` o `devolucion`; `vendedorId`, `motivoId`, `autorizadorId` | `fecha`, `tipo`, `folio` (el de la devolución; vacío al cancelar), `folioVenta`, `fechaVenta`, `cliente`, `vendedor`, `importe`, `reembolsado`, `aSaldoFavor`, `sinDinero`, `motivo`, `autorizador`, `autorizadorPlazo`, `registro` | `-fecha` |
| `mas-vendidos` | Ventas | `por` = `importe` (omisión) o `cantidad`; `marca`, `categoria`, `tipoConcepto` | `lugar`, `codigo`, `descripcion`, `marca`, `categoria`, `unidad`, `cantidadNeta`, `ventaNeta`, `documentos` | Según `por`, descendente; solo filas con cantidad neta mayor que cero |
| `vendedores` | Ventas | `vendedorId` | `vendedor`, `documentos`, `ventaBruta`, `cancelado`, `devuelto`, `ventaNeta`, `descuento`, `descuentoPromedio`, `devoluciones`, `porcentajeDevuelto` | `-ventaNeta` |

- **`ventas` por `dia`, `caja` y `vendedor`:** `documentos` = número de V; `ventaBruta` = Σ V.`total`; `cancelado` = Σ C.`importe`; `devuelto` = Σ D.`importe`; `impuestos` = Σ V.`impuestos` − Σ `impuestos` de los documentos de C − Σ `ven_devolucion_linea_impuesto.monto` de D; `ventaNetaSinImpuesto` = `ventaNeta` − `impuestos`. Por día sale una fila por cada día con movimiento (venta, cancelación o devolución) en el periodo; los días sin movimiento no salen. Un periodo sin movimiento responde `datos: []`, como cualquier reporte sin datos. Un documento sin `turno_id` (confirmado sin cobro) va a la fila «Sin caja».
- **Por `producto`, `marca` y `categoria`:** las mismas columnas con el valor de las líneas; `documentos` cuenta documentos distintos y no se suma entre filas. Marca y categoría son la copia de la línea (`marca_nombre`, `categoria_nombre`), no el catálogo de hoy; vacías, «Sin marca» y «Sin categoría». `totales` trae los importes de los documentos y `redondeo`. Con un filtro de producto, marca o categoría, en cualquier agrupación, todo se calcula por línea, los totales son los de las filas y `redondeo` no viaja.
- **Por `formaPago`:** exige además `rep.caja.consultar`. Filas: una por forma, con `cobradoNeto` = Σ(`pos_pago.importe − cambio`) con `pagado_tipo = 'ven.documento'` y `creado_en` en el periodo, y una última fila «Sin movimiento de caja» = venta neta − Σ formas. Esa fila reúne crédito, pendientes, saldo a favor y cobros de ventas de otros días, y puede ser negativa. No se combina con otro filtro ni con el permiso de solo lo propio. Con un turno abierto en el periodo y sin `pos.corte.autorizar_diferencia`, 422 `rep.ventas.turnos_abiertos` (corte a ciegas).
- **`descuentos`:** `otorgado` = Σ `descuento_monto` de las líneas de V con `descuento_tipo <> 'ninguno'`, por tipo; `cancelado` = lo mismo en los documentos de C; `neto` = la resta. Una devolución parcial no lo reduce (T8). `totales.redondeo` lo lleva a Σ V.`descuento_total` − Σ el de C. Un precio a mano no es descuento: sale en `descuentos-autorizados`. **`descuentos-autorizados`:** líneas de V con fila en `ven_documento_linea_autorizacion` y `excepcion` `descuento` o `precio`. Una cancelada después sigue en la lista, con `cancelada: true`.
- **`devoluciones`:** unión de C y D. `reembolsado` = `importe_reembolsado`; `aSaldoFavor` = `saldo_favor_generado` (C) o `importe_saldo_favor` (D); `sinDinero` = `importe` − las dos anteriores (pendiente o crédito que dejó de deberse). `motivo` sale de `IMotivos`; los autorizadores, de `autorizacion_id` y `autorizacion_plazo_id`. Totales por `tipo` y en conjunto. **`mas-vendidos`:** `cantidadNeta` = cantidad de las líneas de V − la de C − `ven_devolucion_linea.cantidad` de D, por `concepto_id`. Código y descripción son los de la última venta. **`vendedores`:** `descuentoPromedio` = 100 × Σ `descuento_total` ÷ Σ (`descuento_total` + `total`, o `subtotal` si `precios_con_impuesto = 0`), sobre V; es ponderado, no el promedio de los porcentajes. `porcentajeDevuelto` = 100 × `devuelto` ÷ `ventaBruta`.

**2.3 Reportes de inventario (módulo requerido: INV; permiso `rep.inventario.consultar`)**

Filtros de todos: `almacenId`, `tipoAlmacen` (`vendible`, `noVendible`), `conceptoId`, `categoriaId`, `marcaId`, `q`. Aquí marca y categoría son las actuales del catálogo. Todas las filas traen `almacen`, `codigo`, `nombre`, `categoria`, `marca` y `unidad`.

| Reporte | Tiempo | Columnas propias y fórmula |
|---|---|---|
| `existencias` | Al momento, o `fecha` pasada | `existencia`, `reservado`, `disponible` (= existencia − reservado), `enTransito`, de `inv_saldo`; `costoPromedio`, de `inv_costo` (es por sucursal, no por almacén); `valor` = redondeo a centavos de existencia × costo, por fila. Totales: `valor` (Σ de las filas, como `GET /inv/valuacion`), `valorPositivo`, `valorNegativo`, `valorEnTransito` (aparte, no se suma a `valor`) y `sinCosto` (productos con existencia y costo nulo o cero). `incluirCero` (falso) agrega los saldos en cero |
| `por-agotarse` | Al momento | Filas de `inv_producto_almacen` con `punto_reorden` y `disponible <= punto_reorden`; sin fila de saldo cuentan como cero. `existencia`, `disponible`, `enTransito`, `minimo`, `puntoReorden`, `maximo`, `sugerido` (misma regla que `IResurtido`). Sin punto de reorden no aparece: el aviso `rep.inventario.sin_punto_reorden` dice cuántos productos con existencia no lo tienen |
| `sin-movimiento` | Al momento | `dias` obligatorio, de 1 a 3,650. Productos con `existencia > 0` y sin `salida_venta` ni `salida_consumo_orden` en los últimos `dias` días locales. Traspasos, mermas y ajustes no cuentan como rotación. `existencia`, `ultimaSalida`, `ultimaEntrada`, `diasSinSalida` (vacío si nunca salió), `valor` (N5) |
| `kardex-resumido` | Periodo | `inicial` = `existencia_resultante` del último movimiento anterior al periodo, o cero; `entradas` y `salidas` = Σ `cantidad` de `inv_movimiento` por `sentido`; `final` = inicial + entradas − salidas. Lo pide FR-REP-002 y faltaba en §5 (T4) |
| `negativos` | Al momento | `inv_negativo_pendiente` con `estado = 'pendiente'`: `fecha`, `cantidad`, `regularizada`, `pendiente`, `autorizador`, `existenciaActual` |
| `reservas` | Al momento | `inv_reserva` con `estado = 'activa'`: `fecha`, `origenTipo`, `cantidad`, `consumida`, `pendiente`, `vigenteHasta`, `vencida`, `creadaPor`. El origen es texto opaco con su identificador; INV no sabe qué documento es |

- **Existencias negativas:** aparecen, se valúan con signo negativo y la fila lleva `negativa: true`; no se ocultan ni se ponen en cero. **`fecha` pasada:** cierre de ese día local. La existencia es la `existencia_resultante` del último movimiento de cada producto y almacén, y el costo, el `costo_promedio_resultante` del último movimiento del producto en la sucursal (orden `creado_en`, `secuencia`). `reservado`, `disponible` y `enTransito` no tienen historia y se omiten. Una fecha futura responde 422.

**2.4 Reportes de caja (POS) y cartera (FIN)**

| Reporte | Permiso | Filtros | Columnas | Orden |
|---|---|---|---|---|
| `cortes` | Caja | Periodo, `cajaId`, `cajeroId`, `soloConDiferencia` | `caja`, `cajero`, `estado`, `abiertoEn`, `cerradoEn`, `fondoInicial`, `esperado`, `declarado`, `diferencia`, `tolerancia`, `autorizador`, `cortadoPor`, `motivo`, `declaraciones`, `reaperturas` y `formas: [ { forma, declarado, esperado, diferencia } ]` | `-abiertoEn` |
| `cobros` | Caja | Periodo, `agrupar` = `formaPago` (omisión), `dia`, `caja`, `cajero`, `turno`; `formaPagoId`, `cajaId`, `cajeroId` | La del grupo y: `operaciones`, `cobrado`, `devuelto`, `neto`, `deVentas`, `deAbonos`, `cambioEntregado` | Grupo |
| `cartera` | `rep.caja.consultar` (no con el de alcance propio) | `clienteId`, `soloVencidos` | `cliente`, `documentos`, `saldo`, `saldoDeSaldosIniciales`, `porVencer`, `vencido`, `diasMaximo`, `limite`, `saldoAFavor` | `-vencido`, luego `-saldo` |

- **`cortes`:** un turno pertenece al día en que se abrió (`pos_turno.abierto_en`), aunque se corte al día siguiente. Solo cuenta el corte `tipo = 'corte'` y `estado = 'vigente'`; los arqueos y los cortes anulados no. `esperado` y `declarado` son Σ de `pos_corte_forma`; `diferencia` es `diferencia_total`. **Un turno abierto aparece con `estado: "abierto"` y sin esperado, declarado ni diferencia para todos:** este reporte no calcula el esperado en vivo. Totales: `turnos`, `turnosAbiertos`, `esperado`, `declarado`, `diferencia` con signo, `faltantes` y `sobrantes` por separado, para que uno no tape al otro.
- **`cobros`:** sobre `pos_pago` con `creado_en` en el periodo, sin filtrar por `estado`, porque la devolución es otra fila. `cobrado` = Σ(`importe − cambio`) de los positivos; `devuelto` = −Σ `importe` de los negativos; `neto` = la resta; `deVentas` y `deAbonos` = el neto con `pagado_tipo` `ven.documento` y `fin.abono` (un tipo nuevo agrega columna en su entrega); `cambioEntregado` es informativo. El fondo, las entradas, las salidas y los retiros no son cobros.
- **Corte a ciegas (DEC-153, DEC-157):** sin `pos.corte.autorizar_diferencia`, `cobros` excluye los pagos de turnos abiertos y avisa `rep.caja.turnos_abiertos_excluidos` con cuántos. Así nadie deduce el efectivo esperado por el reporte (SPEC-POS-001, T11).
- **`cartera`:** al momento. Por cliente, `saldo` = Σ `fin_documento_cobrar.saldo` mayor que cero; `vencido`, los de `vence < hoy`; `porVencer`, el resto. Los días de gracia bloquean el crédito y no cambian lo vencido. `limite` es el de `fin_linea_credito` y `saldoAFavor` = Σ `fin_saldo_favor.saldo`: los dos son de la empresa, son informativos y **no se restan** del saldo. `saldo`, `porVencer` y `vencido` incluyen los saldos iniciales de cartera (SPEC-FIN-001 §14); `saldoDeSaldosIniciales` (título «De saldos iniciales») es la parte de `saldo` que viene de ellos, cero si no hay, y tiene total (T-SI-4). Un cliente sin adeudo no aparece. La venta de contado pendiente de cobro no es cartera: la lista el punto de venta.

**2.5 Márgenes y excepciones**

| Reporte | Permiso | Filtros | Columnas | Orden |
|---|---|---|---|---|
| `margenes` | `rep.margen.consultar` | Periodo, `agrupar` = `producto` (omisión), `marca`, `categoria`; `vendedorId`, `marca`, `categoria` | La del grupo y: `cantidadNeta` (solo por producto), `ventaSinImpuesto`, `ventaSinCosto`, `costo`, `margen`, `margenPorcentaje` | `-ventaSinImpuesto` |
| `ventas-bajo-margen` | `rep.margen.consultar` | Periodo, `vendedorId`, `autorizadorId` | `fecha`, `folio`, `cliente`, `vendedor`, `codigo`, `descripcion`, `cantidad`, `precioSinImpuesto`, `ventaSinImpuesto`, `costoUnitario`, `costo`, `margen`, `margenPorcentaje`, `autorizador`, `cancelada` | `-fecha` |
| `excepciones` | `core.bitacora.consultar` | Periodo, `accion`, `estado`, `solicitanteId`, `autorizadorId`, `soloAutoautorizadas` | `solicitadaEn`, `accion`, `descripcion`, `valorSolicitado`, `unidad`, `motivo`, `solicitante`, `autorizador`, `estado`, `resueltaEn`, `notaResolucion`, `autoautorizada` | `-solicitadaEn` |

- **`margenes`:** una línea **tiene costo** si `ven_documento_linea.costo_unitario` es mayor que cero. `ventaSinImpuesto` = Σ `base` de V − la de C − Σ `ven_devolucion_linea.base` de D, en todas las líneas. `ventaSinCosto` es la parte de las líneas sin costo (servicios y productos sin costo registrado) y **no entra al margen**: contarla daría un margen de 100 % que no existe (N4). `costo` = Σ `cantidad × costo_unitario` de V − la de C − Σ `ven_devolucion_linea.cantidad × costo_unitario` de D. Una pieza que no reingresó (`noReingresa`, sin costo) no devuelve su costo: la pérdida queda en el margen (N3). `margen` = `ventaSinImpuesto` − `ventaSinCosto` − `costo`; `margenPorcentaje` = 100 × `margen` ÷ (`ventaSinImpuesto` − `ventaSinCosto`). El costo es el del momento de vender: un cambio posterior no revalúa (BR-INV-008).
- **`ventas-bajo-margen`:** líneas de V con autorización `excepcion = 'margen'`, con los valores al vender (`precioSinImpuesto` = `base ÷ cantidad`). El mínimo que regía no se guarda en la línea y no se muestra.
- **`excepciones`:** `core_autorizacion` con `solicitada_en` en el periodo. Una `pendiente` con `vence_en` pasado se muestra `vencida`. Si la fila es `reservada`, `valorSolicitado`, `unidad` y `descripcion` solo los ve quien tiene el permiso de esa `accion` (DEC-153). Totales: cuántas por estado y cuántas autoautorizadas.

**2.6 Igualdades que se prueban** (integración, con un conjunto que incluya todos los casos de 2.1, de 2.3 y un turno reabierto)

| # | Igualdad |
|---|---|
| I1 | `ventas.ventaNeta` es la misma por día, caja, vendedor, producto, marca, categoría (con `redondeo`) y forma de pago, y en el reporte `vendedores`; y es Σ documentos − Σ cancelaciones − Σ devoluciones (CP-REP-50) |
| I2 | El reporte de un mes = Σ de sus días consultados uno a uno. Cancelar o devolver hoy no cambia ningún importe de venta de un día anterior |
| I3 | `ventas.cancelado` + `ventas.devuelto` = `devoluciones.importe`; y `devoluciones.reembolsado` = −Σ de los pagos negativos de ventas en `pos_pago` |
| I4 | `cobros.neto`, por forma de pago = Σ de los turnos abiertos en el mismo periodo. Se cumple por periodo porque un turno de un día anterior no cobra ni reembolsa (`pos.turno.de_dia_anterior`) |
| I5 | En cada turno cerrado y por forma: `pos_corte_forma.esperado` = neto del turno, más, solo en efectivo, fondo + entradas − salidas − retiros. Y `declarado − esperado` = `diferencia` = `sobrantes − faltantes` (CP-REP-52) |
| I6 | `cobros.deVentas` = Σ pagos − Σ reembolsos de `ven_documento_pago_aplicado` (sin `saldoFavor`) |
| I7 | `cobros.deAbonos` = Σ `fin_abono.importe` registrados en el periodo − Σ de los revertidos en el periodo con reembolso en caja |
| I8 | Σ `importe_a_credito` de V = Σ `fin_documento_cobrar.importe` con `fecha_documento` en el periodo |
| I9 | `cartera.saldo` = Σ `importe` − Σ aplicaciones + Σ reversas de `fin_abono_aplicacion`; `saldo = porVencer + vencido`, por cliente y en total |
| I10 | `existencias.valor` = Σ existencia × costo promedio, fila por fila a centavos (CP-REP-51) = `valorPositivo + valorNegativo`; y con `fecha` de hoy = al momento |
| I11 | `kardex-resumido`: inicial + entradas − salidas = final; con `hasta` hoy, `final` = `inv_saldo.existencia`; el final de un periodo es el inicial del siguiente |
| I12 | `margenes.ventaSinImpuesto` + `redondeo` = `ventas.ventaNetaSinImpuesto`, en las tres agrupaciones |
| I13 | `margenes.costo` = Σ cantidad × costo de `salida_venta` − el de `entrada_devolucion_cliente` en INV, en el mismo periodo |
| I14 | Los totales del archivo exportado = los de la pantalla, con los mismos filtros y sin cambios entre los dos |

#### 3. Costos y márgenes
- **Sin `cat.costo.consultar`** se omiten `costoPromedio`, `valor`, los totales de valor y `sinCosto` en `existencias` y `sin-movimiento`; y `ventaSinCosto`, `costoUnitario`, `costo`, `margen` y `margenPorcentaje` en `margenes` y `ventas-bajo-margen`.
- **Sin `rep.margen.consultar`** no se abren `margenes` ni `ventas-bajo-margen`: 403, y no aparecen en `GET /rep`, aunque se tenga el permiso de costo.
- **Se omite de verdad.** La clave no viaja en `datos`, `columnas`, `totales` ni `avisos`, tampoco en `null`, y no llega al archivo. La consulta al módulo dueño se hace sin costo (`conCosto: false`), de modo que el dato no sale de él.
- **Sin deducirlo.** El margen se omite junto con el costo porque precio − margen = costo. Tampoco se acepta `orden` por esas columnas, que revelaría el dato por el orden de las filas. Con `rep.margen.consultar` y sin costo se ven solo las columnas de venta (CP-REP-53). Ningún reporte de ventas trae costo, con ningún permiso. **Prueba:** por cada reporte, el JSON, el XLSX y el texto del PDF de un usuario sin costo no contienen esas claves ni el valor conocido del costo, del margen o de la valuación.

#### 4. Exportación
| Operación | Ruta | Respuesta |
|---|---|---|
| Exportar | `GET /rep/{reporte}?…&formato=xlsx` o `pdf` (sin `pagina` ni `tamano`) | 200 con el archivo si cabe en línea; si no, 202 con `Location` y `{ exportacionId, estado: "pendiente" }` |
| Mis exportaciones | `GET /rep/exportaciones?pagina&tamano` | Las del usuario, de la más reciente a la más antigua |
| Estado | `GET /rep/exportaciones/{id}` | `{ id, reporte, titulo, filtros, formato, estado, filas?, solicitadoEn, terminadoEn?, venceEn?, error?: { codigo, mensaje } }` |
| Descargar | `GET /rep/exportaciones/{id}/archivo` | 200 con el archivo; 409 `rep.exportacion.no_lista`; 410 `rep.exportacion.caducada` |
| Exportaciones de la empresa (IT-892) | `GET /rep/administracion/exportaciones?pagina&tamano&desde&hasta&usuario&sucursal&estado&reporte` | `{ datos: [ { id, reporte, titulo, formato, estado, filas?, solicitadoEn, terminadoEn?, venceEn?, solicitoId, sucursalId, alcance } ], pagina, tamano, total }`, de la más reciente a la más antigua |

- **Umbral.** Va en línea si el periodo no pasa de `rep.periodo_maximo_dias` **y** las filas no pasan de `rep.filas_en_linea`. Si excede `rep.filas_maximas_hoja` o `rep.filas_maximas_pdf`, 422 `rep.exportacion.demasiadas_filas` con `filas` y `maximo`: nunca se entrega un archivo cortado.
- **Segundo plano.** `rep_exportacion` agrega a §4: `empresa_id`, `sucursal_id`, `alcance`, `huella`, `con_costo`, `solo_usuario_id`, `iniciado_en`, `intentos`, `filas`, `vence_en`, `error_codigo` y `version`, con índices (`solicito_id`, `solicitado_en`) y (`estado`, `solicitado_en`). Estados: `pendiente` → `procesando` → `lista` o `fallida`; `lista` → `caducada`. Una tarea periódica procesa una a la vez, como las importaciones de CAT. Si el servidor se detiene, la que quedó `procesando` se retoma; tras tres intentos queda `fallida` con su motivo, sin trazas. **Repetir no duplica.** La misma persona con el mismo reporte, filtros y formato recibe la exportación que ya tiene `pendiente` o `procesando`. Más de tres en curso, 422 `rep.exportacion.demasiadas_en_curso`.
- **Permisos.** Los del solicitante se fijan al pedirla (`con_costo`, `solo_usuario_id`). Al procesarla se comprueba que siga activo y, **al descargar, que todavía tenga el permiso del reporte y, si el archivo lleva costo, `cat.costo.consultar`**; si no, 403.
- **Lista del administrador (IT-892, Administración > Exportaciones).** Con `rep.exportaciones.administrar` (solo el Administrador de empresa de origen) se ve la lista de las exportaciones de todas las personas de la empresa de la sesión, solo en las sucursales donde se tiene el permiso; sin él en ninguna, 403 `core.permiso.denegado`, y `sucursal` fuera de esas, 403 `rep.alcance.no_permitido`. Solo metadatos: no devuelve los filtros guardados, el archivo ni el detalle del error, y **no hay descarga** desde ahí (la descarga sigue siendo solo de quien la pidió). Filtros opcionales y validados en el servidor (un valor vacío es «Todos»; uno ilegible, 400): `desde` y `hasta` juntos (`AAAA-MM-DD`, días de la zona de la sucursal de la sesión, a lo más 366), `usuario` (quien la pidió), `sucursal`, `estado` (con la misma regla de caducada que el estado) y `reporte`. Cada consulta queda en la bitácora (`rep_exportacion`, acción `consultadas`) con los filtros y el total, sin filas. Los nombres de personas y sucursales los pone la pantalla. Las rutas del solicitante no cambian.
- **Quién la ve.** Solo quien la pidió y en la misma empresa. Cualquier otra persona, también un administrador, recibe 404. El archivo no se publica por `GET /core/archivos/{id}`. **Caducidad.** A las `rep.exportacion_horas` de terminar se borra el archivo del disco y queda la fila, sin datos. Se vuelve a pedir.
- **Bitácora:** cada exportación y cada descarga, con reporte, filtros, formato y filas, sin contenido (BR-CORE-003). Consultar en pantalla no se registra. **Nombre:** `{reporte}_{codigoSucursal}_{desde}_{hasta}.xlsx`. Respuesta con `Content-Disposition: attachment`, `X-Content-Type-Options: nosniff` y `Cache-Control: no-store`.
- **Hoja de cálculo: `DocumentFormat.OpenXml`** (Microsoft, licencia MIT), con su escritor en flujo. Razones: no tiene dependencias GPL ni licencia por ingresos, corre en Windows y Linux sin componentes del sistema, escribe 200,000 filas sin cargarlas en memoria y trae un validador del formato para las pruebas. Se descarta EPPlus por su licencia comercial, ClosedXML porque arma el libro completo en memoria, y escribir el XML a mano porque ahorra un paquete y deja a nuestro cargo la compatibilidad.
- **Celdas sin fórmulas (PS-44).** El archivo no contiene ningún elemento de fórmula, vínculo externo ni macro. Todo texto va como cadena, con `quotePrefix` en su estilo: un nombre que empiece con `=`, `+`, `-`, `@`, tabulador o retorno se ve tal cual y sigue siendo texto al editar la celda. No se altera el contenido. Los caracteres que XML no admite se quitan. Números y fechas van como número con formato, y las fechas, en hora local de la sucursal. Los códigos son texto, para no perder ceros. **Contenido de los dos formatos:** encabezado con empresa, sucursal, título, periodo, filtros en palabras, quién lo generó y cuándo; columnas en el orden de `columnas`; totales al final, como valores, y avisos. La hoja trae el encabezado fijo y una segunda hoja, «Datos del reporte», con los filtros. **PDF:** PDFsharp y MigraDoc (DEC-154), tamaño carta, horizontal con más de seis columnas, encabezado repetido y «Página n de m». Usa la tipografía ya incluida. PDFsharp admite un solo resolvedor de tipografía por proceso y hoy vive en VEN: se mueve a `Compartido` antes de empezar (T6).

#### 5. Contratos en proceso
Cada módulo publica los suyos en un archivo nuevo, `ConsultasParaReportes.cs`, de su proyecto de contratos, y los implementa sobre sus propias tablas. REP depende de CORE; VEN, INV, POS, FIN y CAT son integraciones opcionales de lectura. Ninguno de esos módulos conoce a REP. Reciben el alcance como dato y **no leen la sesión**, porque también los llama la tarea en segundo plano. REP arma el alcance siempre con la sesión o con la exportación guardada, nunca con lo que envía el cliente.

```csharp
// Core.Contratos
record DiaDelPeriodo(DateOnly Fecha, DateTimeOffset Inicio, DateTimeOffset Fin);               // Fin excluido
record PeriodoDeReporte(DateOnly Desde, DateOnly Hasta, string Zona, IReadOnlyList<DiaDelPeriodo> Dias);
record AlcanceDeReporte(Guid EmpresaId, IReadOnlyList<Guid> SucursalIds, Guid? SoloUsuarioId, bool ConCosto);
record PaginaDeReporte(int Saltar, int Tomar, string? Orden);                                  // Tomar hasta 5,000 al exportar
record FilasDeReporte<TFila, TTotales>(IReadOnlyList<TFila> Filas, int Total, TTotales Totales);
interface IPeriodosDeReporte { Task<PeriodoDeReporte> ResolverAsync(Guid empresaId, Guid sucursalId, DateOnly desde, DateOnly hasta, CancellationToken ct); }
interface IAlcanceDeConsulta { Task<IReadOnlyList<Guid>> SucursalesConPermisoAsync(Guid usuarioId, Guid empresaId, string permiso, CancellationToken ct); }
interface IArchivosGenerados { /* GuardarAsync(flujo, nombre, tipo) → Guid; AbrirAsync(id) → Stream; BorrarContenidoAsync(id) */ }
interface IConsultasAutorizaciones { Task<FilasDeReporte<FilaDeExcepcion, TotalesDeExcepciones>> ExcepcionesAsync(AlcanceDeReporte a, PeriodoDeReporte p, FiltroDeExcepciones f, PaginaDeReporte pag, CancellationToken ct); }
```

Los métodos siguientes reciben `(AlcanceDeReporte, [PeriodoDeReporte], Filtro…, PaginaDeReporte, CancellationToken)` y devuelven `FilasDeReporte<Fila…, Totales…>`. El registro de salida tiene una propiedad por cada columna del punto 2, con importes `decimal`; los de costo son `decimal?` y van nulos con `ConCosto: false`.

| Proyecto e interfaz | Métodos | Registro de salida, además de las columnas |
|---|---|---|
| `Ventas.Contratos.IConsultasVentas` | `VentasAsync` (por día, vendedor, turno, producto, marca o categoría), `DescuentosAsync`, `DescuentosAutorizadosAsync`, `CorreccionesAsync`, `MasVendidosAsync`, `VendedoresAsync`, `MargenesAsync`, `BajoMargenAsync` | `FilaDeVentas(Guid? GrupoId, string? Grupo, DateOnly? Dia, …)`. Por turno devuelve `TurnoId`: VEN no conoce cajas. El filtro por caja llega como lista de turnos |
| `Caja.Contratos.IConsultasCaja` | `CortesAsync`, `CobrosAsync`, `TurnosAsync(alcance, turnoIds)`, `TurnosDeCajaAsync(alcance, cajaId)`, `TurnosAbiertosAsync(alcance, periodo)` | `FilaDeCorte`, `FilaDeCobro`, `TurnoParaReporte(TurnoId, CajaId, CajaNombre, CajeroId, CajeroNombre, Abierto)`. `FiltroDeCobros` lleva `IncluirTurnosAbiertos` y `PagadoTipo?` |
| `Inventarios.Contratos.IConsultasInventario` | `ExistenciasAsync` (con `DateTimeOffset? Corte`), `PorAgotarseAsync`, `SinMovimientoAsync`, `KardexResumidoAsync`, `NegativosAsync`, `ReservasAsync` | Con `ConceptoId` y `AlmacenId`, sin nombres de catálogo |
| `Finanzas.Contratos.IConsultasCartera` | `CarteraAsync(alcance, hoy, filtro, página)` | `FilaDeCartera(Guid ClienteId, string Cliente, …)`; FIN pide el nombre a TER |
| `Catalogo.Contratos.IConsultasCatalogo` | `ClasificacionAsync(empresaId, conceptoIds, ct)`, en lotes de 1,000 | `ClasificacionDeConcepto(ConceptoId, Codigo, Nombre, CategoriaId?, Categoria?, MarcaId?, Marca?, UnidadClave)` |
 **Composición.** REP cruza turno con caja y producto con clasificación, en memoria. En inventario, INV devuelve los saldos del alcance y REP filtra por clasificación, ordena, totaliza y pagina; se mide con 200,000 saldos. Los nombres de personas salen de `IUsuarios`.
- **Índices.** Son migraciones nuevas, en la carpeta del módulo dueño y con el siguiente número libre al integrar; ninguna migración integrada se edita. Antes de crear cada uno se confirma con `EXPLAIN` que hace falta.

| Tabla | Índice | Para |
|---|---|---|
| `pos_pago` | (`empresa_id`, `sucursal_id`, `creado_en`, `forma_pago_id`, `pagado_tipo`, `turno_id`, `importe`, `cambio`) | `cobros` resuelto en el índice; hoy no hay ninguno por fecha |
| `inv_movimiento` | (`sucursal_id`, `concepto_id`, `almacen_id`, `tipo`, `creado_en`) | Última salida y última entrada |
| `fin_documento_cobrar` | (`empresa_id`, `sucursal_id`, `saldo`, `tercero_id`, `vence`) | Cartera abierta sin leer lo saldado |
| `core_autorizacion` | (`empresa_id`, `sucursal_id`, `solicitada_en`, `id`) | `excepciones`; el índice actual empieza por estado |

- **Ya bastan:** los índices por `creado_en` de `ven_documento`, `ven_cancelacion` y `ven_devolucion`; las llaves únicas por documento y línea de sus hijas; `ix_inv_movimiento_kardex` (un acceso por saldo para la existencia a una fecha) y `ix_pos_turno_sucursal_id_abierto_en`. Toda consulta filtra primero el encabezado por empresa, sucursal y fecha, y de ahí baja a las líneas; nunca se recorre `ven_documento_linea` completa ni se aplica una función a `creado_en`. **Medición (NFR-REN-06):** con 1,000,000 de documentos, 3,000,000 de líneas y 1,200,000 pagos repartidos en cuatro años, cada reporte de un mes responde en 10 segundos o menos y en la ficha queda su tiempo. Una exportación larga no debe frenar el cobro (NFR-REN-03).

#### 6. Permisos y pantallas
- **Los declara REP:** `rep.ventas.consultar` y `rep.caja.consultar` (todo lo de la sucursal), `rep.inventario.consultar`, `rep.margen.consultar`, y dos nuevos, `rep.ventas.consultar_propias` y `rep.caja.consultar_propios` (solo lo propio). Los nuevos sustituyen a la marca `P` de la matriz, porque el servidor no distingue un alcance propio dentro de un permiso (T2). `rep.taller.consultar` y `rep.consolidado.consultar` no se declaran en E1. **Ya existen y REP solo los consulta:** `cat.costo.consultar`, `core.bitacora.consultar` y `pos.corte.autorizar_diferencia`.
- `GET /rep` (sesión) responde `{ datos: [ { reporte, titulo, grupo, tiempo: "periodo"|"momento", filtros: [ { clave, titulo, tipo, obligatorio, opciones? } ], agrupaciones?, formatos, admiteEmpresa } ], hoy }`, solo con lo que el usuario puede abrir. `hoy` (`AAAA-MM-DD`) es la fecha local de la sucursal de la sesión: de ella salen el periodo inicial y los atajos, nunca del reloj de la PC.
- **Lista (`/reportes`):** tarjetas por grupo (Ventas, Inventario, Caja y cartera, Márgenes, Control) y un buscador. Sin ninguno disponible: «No tiene reportes asignados. Pídalos a quien administra los usuarios.»
- **Pantalla común (`/reportes/{reporte}`):** una sola pantalla que se arma con `GET /rep` y `columnas`. Arriba, los filtros: periodo con accesos «Hoy», «Ayer», «Esta semana», «Este mes» y «Mes anterior», calculados con la fecha local de la sucursal; agrupación y filtros propios. No consulta hasta «Consultar», salvo al abrir, con el periodo de hoy. Los filtros quedan en la dirección, sin nombres de personas.
- **Tabla:** cifras a la derecha, códigos en monoespaciada, negativos con signo y no solo con color, orden desde el encabezado y desplazamiento horizontal. La **fila de totales queda fija al pie** y dice «Total de los N registros». `redondeo` aparece como renglón «Ajuste por redondeo» solo si no es cero. Los avisos van arriba de la tabla. El folio abre el documento si se tiene su permiso.
- **Exportar:** botón con «Hoja de cálculo» y «PDF». Con 200 se descarga; con 202 se avisa «Se está preparando» y se abre el panel «Mis exportaciones», que consulta cada 5 segundos mientras haya alguna en curso y avisa al terminar en una región `aria-live`.
- **Estados:** esqueleto al cargar; sin datos, «No hay movimientos del 1 al 7 de diciembre. Cambie el periodo o quite filtros.»; periodo excedido, con el botón «Exportar» si `exportable`; módulo deshabilitado; sin conexión con el servidor, conserva los filtros y ofrece reintentar. Cambiar un filtro atenúa los datos viejos hasta consultar. Nunca se muestra una cifra en cero por un error.
- **Teclado:** `Enter` en un filtro consulta; `Esc` cierra el panel; `Tab` recorre filtros, acciones y tabla; en la tabla, flechas para moverse, `Enter` para abrir el documento y `RePág` y `AvPág` para cambiar de página. Encabezados con `aria-sort`. Sin atajos globales nuevos.

**Precisiones al construir (coordinador, 2026-12-03)**
- **Opciones de un filtro de persona, caja, categoría, marca o almacén:** `GET /rep/{reporte}/opciones/{filtro}?desde&hasta&q&pagina&tamano` responde `{ datos: [ { id, nombre } ], … }` con el permiso y el alcance del reporte: solo quien o lo que aparece en ese periodo y que el usuario puede ver. Con alcance propio, solo él. La pantalla nunca pide escribir un identificador.
- **Totales:** la definición de cada reporte en `GET /rep` trae `totales: [ { clave, titulo, tipo } ]`, con los mismos tipos que las columnas, para los que no coinciden con una columna.
- **Entrada del menú:** se muestra si `GET /rep` devuelve al menos un reporte, o si el usuario tiene un permiso que abra alguno, incluido `core.bitacora.consultar` por `excepciones`.
- La semana va de lunes a domingo.

#### 7. Dudas
**Técnicas (las decide el coordinador; se construye con la recomendación)**
- **T1.** §5 dice «documentos confirmados» y DEC-160, que un periodo cerrado no cambie. Filtrar por estado rompe lo segundo. Recomendación: sumar todo documento en su fecha y restar la cancelación en la suya.
- **T2.** La matriz marca `P` (solo lo propio) y el servidor no tiene ese alcance: sembrar `rep.ventas.consultar` al vendedor le abriría las ventas de todos, también en `GET /ven/documentos`. Recomendación: los dos permisos nuevos, ya anotados en `permisos.md`.
- **T3.** Un `GET` que crea una exportación se aparta de las convenciones. Recomendación: conservarlo, como lo aprobó §6, porque repetirlo no duplica y no toca datos del negocio.
- **T4.** FR-REP-002 pide kardex resumido y §5 no lo lista. Recomendación: incluirlo en E1.
- **T5.** `GET /inv/valuacion` corta una fecha en el día UTC y este reporte en el local: con la misma `fecha` pueden diferir. Recomendación: corregir INV para usar la zona de la sucursal, en una iteración aparte.
- **T6.** La tipografía del PDF está en VEN y el resolvedor es uno por proceso. Recomendación: moverla a `Compartido` en una iteración corta, antes de REP.
- **T7.** `core_archivo` no tiene contrato para otros módulos ni borrado. Recomendación: `IArchivosGenerados` en CORE, que borra el contenido y conserva la fila.
- **T8.** Si una devolución parcial debe reducir el descuento otorgado. Recomendación: no; el reporte mide lo que se concedió al vender.
- **T9.** La zona horaria es un dato de la empresa: si se cambiara con datos, los días pasados se recalcularían y podrían no coincidir con `fecha_local`. Recomendación: usar la zona vigente y no permitir cambiarla con ventas registradas.
- **T10.** Sin portal, `alcance=empresa` solo ve las sucursales de esa base. Recomendación: dejarlo en el contrato y no mostrarlo en pantalla hasta V1 (FR-REP-009).
- **T11.** §12 nombra `Pos.Contratos`, pero el proyecto es `Caja.Contratos`; faltan `rep_exportacion` en el diccionario y estas rutas en `catalogo-api.md`. Recomendación: ponerlos al día al cerrar la primera iteración. Con las dos cuentas de base de datos de IT-055, `rep_exportacion` no es de solo inserción.

**De negocio (las confirma el dueño del producto; N1 a N4 cambian cifras de dinero)**
- **N1.** Una venta cancelada otro día, ¿se resta el día que se canceló o desaparece del día en que se vendió? Recomendación: se resta el día que se canceló, igual que una devolución, para que un periodo ya revisado no cambie.
- **N2.** Una devolución, ¿a qué vendedor y caja se le resta? Recomendación: a los que hicieron la venta, aunque otra persona la reciba.
- **N3.** Una pieza devuelta que no regresa al inventario, ¿carga su costo al margen? Recomendación: sí; se devolvió el dinero y la pieza se perdió.
- **N4.** Servicios y productos sin costo registrado, ¿cuentan en el margen? Recomendación: no; se muestran aparte como «venta sin costo» hasta que tengan costo.
- **N5.** ¿A los cuántos días un producto se considera sin movimiento, y se incluyen los recién llegados? Recomendación: que se escriba en cada consulta, sin valor fijo, e incluirlos con su última entrada a la vista para distinguirlos.
- **N6.** ¿La cartera se separa por antigüedad (30, 60 y 90 días)? Recomendación: en E1 solo vencido y por vencer, como está aprobado; los rangos, cuando el negocio los dé.
- **N7.** FR-REP-005 pide margen por «línea». ¿Es la categoría del producto? Recomendación: sí, la categoría.
- **N8.** ¿El vendedor ve sus ventas y el cajero sus cortes y cobros? Recomendación: sí, solo los propios, como propone la matriz; el cajero, sin cifras de su turno abierto.
- **N9.** Qué reportes y cortes usa hoy el cliente (§13, punto 2). Recomendación: pedirle un ejemplo de cada uno sin datos de personas y compararlo con esta lista antes de la demostración; no detiene la construcción.

## 7. Flujos

1. La consulta valida permiso y filtros, pide los datos a la consulta publicada por el módulo dueño y devuelve la página.
2. Si el periodo o el volumen supera el umbral (parámetro), responde 202 y genera el archivo en segundo plano; avisa al terminar.
3. Las columnas de costo y margen se quitan de la respuesta si el usuario no tiene `cat.costo.consultar`.

## 8. Validaciones

- Periodo obligatorio y con un máximo configurable para la consulta en línea.
- El reporte solo incluye la sucursal de la sesión; con alcance de empresa, las sucursales que el usuario cubre.
- Un reporte de un módulo deshabilitado no está disponible.

## 9. Excepciones y recuperación

- Exportación fallida: estado de error con motivo; puede solicitarse de nuevo.
- Reporte lento: se optimiza la consulta publicada del módulo dueño; REP no crea copias de datos en E1 ni E2.

## 10. Seguridad

Solo lectura (BR-REP-001). Las exportaciones son archivos del solicitante. Las hojas de cálculo exportadas no contienen fórmulas ejecutables (PS-44).

## 11. Pruebas

Cada reporte contra el conjunto de datos de demostración con resultado conocido: el total del reporte de ventas coincide con la suma de documentos menos devoluciones; la valuación, con existencia por costo; el corte, con los pagos del turno. Omisión de costos sin permiso. Reporte no disponible con módulo deshabilitado. Reporte operativo de un mes en 10 segundos o menos (NFR-REN-06). Casos CP-REP-50 a 54.

## 12. Plan técnico

| Elemento | Detalle |
|---|---|
| Contratos que REP consume | Una interfaz de consulta por módulo: `Ventas.Contratos.IConsultasVentas`, `Inventarios.Contratos.IConsultasInventario`, `Pos.Contratos.IConsultasCaja`, `Finanzas.Contratos.IConsultasCartera`, `Taller.Contratos.IConsultasTaller`, `Core.Contratos.IConsultasAutorizaciones` |
| Entidades | `Exportacion`; definición declarativa de cada reporte (nombre, filtros, columnas, permiso, módulo requerido) |
| Casos de uso | `ConsultarReporte`, `ExportarReporte`, `GenerarExportacionEnSegundoPlano` |
| Rutas (DEC-067) | grupo `Reportes`, grupo `Exportaciones` |
| Migraciones | `rep_exportacion`; permisos |
| Interfaz | Lista de reportes; pantalla común de filtros, tabla y exportación; panel de indicadores del taller |
| Orden | 1) infraestructura común y exportación; 2) ventas; 3) inventario; 4) caja y cartera; 5) márgenes y excepciones; 6) indicadores de taller (E2) |

## 13. Preguntas abiertas

1. Resuelta (DEC-160): las ventas, por la fecha del documento; las devoluciones, por su propia fecha.
2. Qué reportes usa hoy el cliente de validación y con qué cortes.

## 14. Aprobación

| Aprobador | Fecha | Decisión |
|---|---|---|
| Coordinador, por delegación del dueño del producto | 2026-12-03 | Aprobada para E1 (DEC-160) |

## 15. Estado de implementación (2026-12-05)

Esta sección no cambia alcance, contratos, reglas ni estados de aprobación. Describe lo que se verificó leyendo `origin/main` (`7327850a`): código, migraciones, nombres de pruebas, la matriz de trazabilidad y las auditorías de `docs/hallazgos/2026-12-05-*.md`. No se compiló, no se corrieron pruebas ni se consultó la CI. Los defectos de las auditorías se hallaron por lectura, sin reproducirlos.

**Construido**
- Rutas de `/api/v1/rep` (`src/backend/Modulos/Reportes/Reportes.Api/RutasDeReportes.cs`): lista, reporte, opciones de filtro y exportaciones (lista, estado y archivo); exportación en segundo plano en `ProcesadorDeExportaciones.cs`.
- Dieciocho reportes definidos en `Reportes.Dominio`: `ventas`, `descuentos`, `descuentos-autorizados`, `devoluciones`, `mas-vendidos`, `vendedores`, `existencias`, `por-agotarse`, `sin-movimiento`, `kardex-resumido`, `negativos`, `reservas`, `cortes`, `cobros`, `cartera`, `margenes`, `ventas-bajo-margen` y `excepciones`.
- Márgenes, excepciones y exportación a hoja de cálculo y PDF están en el código (`ReportesDeMargenesDefinidos.cs`; `Pruebas/Integracion/Reportes/ReportesDeMargenesPruebas.cs` y `ReportesExportacionPruebas.cs`).
- REP no tiene tablas de negocio: `database/migrations/rep/0001` (parámetros) y `0002` (exportaciones). Consume `IConsultasVentas`, `IConsultasInventario`, `IConsultasCaja`, `IConsultasCartera`, `IConsultasAutorizaciones` y las de catálogo.
- La cartera separa los saldos iniciales (`saldoDeSaldosIniciales`; IT-277, IT-279).
- Pantallas en `src/frontend/aplicacion/src/app/reportes/`, bandera `rep` encendida en `app/entorno.ts`.

**Pruebas**
- En `Pruebas/Integracion/Reportes/` hay pruebas `AC_REP_001_…` y `AC_IT056_…`. `CP-REP-50` aparece en `app/reportes/reporte.spec.ts`; `CP-REP-51` a `CP-REP-53` no aparecen como identificador, aunque hay pruebas de corte, cobros y omisión de costos, no auditadas contra el texto de esos casos.
- El volumen (`PLATAFORMA_VOLUMEN_REP=1`) no corre en la CI.

**Defectos abiertos al redactar** (`2026-12-05-reportes-crm.md`; en cola)
- Pantalla (IT-308): H-1, cambiar la agrupación con una columna ordenada deja el reporte en 422; H-2, la exportación pierde el orden.
- Servidor (IT-309): H-3, el orden por la columna de persona no ordena; H-4, `cobros` ignora la clave de orden pedida; H-5, el total `saldoAFavor` de `cartera` se cuenta una vez por sucursal con `alcance=empresa` (también H2 de `docs/aceptacion/AUDITORIA-aislamiento-rep-fin-2026-12-05.md`); H-6, `sinCosto` de `existencias` cuenta pares producto y almacén, no productos.

**Limitaciones anotadas en `Modulos/Reportes/LEEME.md`**
- `excepciones` con `alcance=empresa` oculta valores reservados según los permisos de la sucursal de la sesión.
- La exportación con `alcance=empresa` junta las filas en memoria; una caída entre guardar el archivo y cerrar la exportación deja un archivo huérfano en CORE.

**Pendiente o fuera de E1**
- Indicadores de taller (FR-REP-007, FR-TAL-050, `CP-REP-54`, `rep.taller.consultar`, `IConsultasTaller`): E2, no construidos. Consolidado entre sucursales y tablero ejecutivo: V1 (§2).
