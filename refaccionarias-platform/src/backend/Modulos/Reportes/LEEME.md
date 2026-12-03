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
