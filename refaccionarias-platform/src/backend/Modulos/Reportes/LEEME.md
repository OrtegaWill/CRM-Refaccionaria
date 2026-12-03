# Módulo REP (reportes operativos) — resumen

SPEC-REP-001 §6.1, IT-056 parte 1 (ventas). Proyectos: `Reportes.Contratos`, `Reportes.Dominio`, `Reportes.Aplicacion`, `Reportes.Api`. Solo lectura (BR-REP-001): sin tablas de negocio; nadie depende de REP.

## Rutas (`/api/v1/rep`)
- `GET /rep` (sesión): reportes que el usuario puede abrir y cuyo módulo dueño está encendido.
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

## Parte 2 (IT-056): inventario, caja y cartera
- **Reportes nuevos** (`GET /rep/{reporte}`): inventario (`rep.inventario.consultar`, módulo `inv`): `existencias` (al momento o `fecha` local), `por-agotarse`, `sin-movimiento` (`dias` 1 a 3,650), `kardex-resumido`, `negativos`, `reservas`. Caja y cartera: `cortes`, `cobros` (`rep.caja.consultar` o `rep.caja.consultar_propios`, módulo `pos`) y `cartera` (`rep.caja.consultar`, módulo `fin`, sin alcance propio). `ventas` suma `agrupar=caja|formaPago` y el filtro `cajaId`.
- **Contratos que usa:** `IConsultasInventario` (INV), `IConsultasCatalogo` (CAT, clasificación en lotes de 1,000), `IConsultasCaja` (POS), `IConsultasCartera` (FIN), además de `IAutorizaciones`, `IFormasDePago`, `IPermisos`, `IZonaDeLaSucursal` y `IPeriodosDeReporte` (CORE). INV, POS y FIN devuelven todas las filas del filtro (sin página) y REP cruza, ordena, totaliza y pagina en memoria (`ComposicionDeReportes`).
- **Costo:** sin `cat.costo.consultar` INV no lee `inv_costo` ni `costo_promedio_resultante`, y REP no pone `costoPromedio`, `valor`, `valorPositivo`, `valorNegativo`, `valorEnTransito` ni `sinCosto` en datos, columnas, totales, orden ni avisos.
- **Valuación a una fecha:** el cierre es el inicio del día local siguiente (`IPeriodosDeReporte`), nunca el día UTC. Con `fecha` no hay `reservado`, `disponible` ni `enTransito`.
- **Corte a ciegas:** `cortes` nunca calcula el esperado en vivo (solo lee el corte vigente: un turno abierto o reabierto sale sin esperado, declarado ni diferencia). `cobros` excluye los pagos de turnos abiertos y avisa `rep.caja.turnos_abiertos_excluidos` salvo con `pos.corte.autorizar_diferencia`. `ventas` por `formaPago` es 422 `rep.ventas.turnos_abiertos` con turnos abiertos en el periodo y sin ese permiso (restar dos reportes daría el efectivo del turno abierto), y exige `rep.caja.consultar`, sin otro filtro ni alcance propio.
- **Por caja:** VEN devuelve por turno y REP agrupa con la caja de cada turno; una corrección va a la caja del documento original. `cajaId` pide a POS todos los turnos de la caja.
- **Índices** (EXPLAIN en `IndicesDeReportesPruebas`): `pos/0005` e `inv/0003`; la cartera no necesita índice propio: usa los de `fin_documento_cobrar` (se comprueba que no recorra la tabla). Cuentas de módulos en `Pruebas/Arquitectura/Cuentas` y excepción de lectura de `inv_movimiento` en `InmutabilidadDeMovimientosPruebas`.
- **Trampa de prueba:** `EscenarioCaja.PagoAsync` fecha el pago con el reloj real; para periodos del reloj del escenario se corrige con SQL (ver `ReportesDeCajaPruebas`).
- **Conjunto completo** (`ConjuntoCompletoDeCajaCarteraEInventarioPruebas`): un solo mundo por la API y los casos de uso (reembolso de una devolución real en otro turno, turno reabierto y vuelto a cortar, abonos por caja con y sin aplicación, traspaso recibido y en tránsito, reservas con consumo, negativo regularizado en parte y por completo) con I3 a I11 y totales a mano. La clase es `partial`: la prueba de volumen está en `VolumenDeReportesDeInventarioCajaCarteraPruebas.cs` (clona filas reales con `information_schema`, omite columnas generadas).
- **Aviso de `por-agotarse`:** INV devuelve los productos (no almacenes) con existencia y sin punto de reorden, REP los clasifica con CAT y cuenta los que pasan los mismos filtros (almacén, concepto, categoría, marca, `q`).
- **Totales entre sucursales (parte 2):** todo importe y conteo de turnos, operaciones, documentos, reservas o pares producto-almacén se suma (`productos` de inventario cuenta pares, no productos distintos). Solo `clientes` de `cartera` es `DeTodo`: un cliente con saldo en dos sucursales cuenta una vez. Prueba: `ConjuntoCompletoEnDosSucursalesPruebas` (mueve filas por SQL; el filtro es por la clase principal `ConjuntoCompletoDeCajaCarteraEInventarioPruebas&FullyQualifiedName~empresa`). Mutación comprobada: sumar `clientes` la hace fallar.
- **Alcance de empresa:** la columna `sucursal` y la suma por sucursal las pone `ConsultarReportes` (parte 1) y valen para estos reportes; la valuación a una `fecha` usa la sucursal que se ejecuta. `hoy` sale de la zona de la sucursal que se ejecuta (`IZonaDeLaSucursal.FechaLocalDeSucursalAsync`).
- **`diasSinSalida`:** nulo si nunca hubo salida; una venta de hoy saca el producto de la lista (está dentro de la ventana), así que 0 no aparece en `sin-movimiento`.
- **Volumen:** umbral de 4 s por reporte con 1,000,000 de movimientos (SPEC: 10 s).
