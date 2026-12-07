# Rutas de lectura con el módulo apagado (D-12, ficha C2)

- **Estado:** propuesta de IT-218, **aprobada por DEC-212 (N-13 A)** el 2026-12-04, tal cual y con P1 a P9. No aprueba pantallas ni enciende `fis`. Plan técnico: `docs/borradores/plan-c2-modulo-apagado.md` (IT-249); cada iteración sigue necesitando su plan aprobado (DEC-032).
- **Base:** BR-CORE-008; `04-architecture/arquitectura-modular.md` §6; SPEC-CORE-002 (enmienda D-12, aprobada con DEC-207, que pide listar las rutas); `02-requirements/permisos.md` §1; SPEC-CRM-001 §11; SPEC-REP-001 (línea 297); DEC-204, DEC-207.
- **Método:** lectura del código, sin compilar ni ejecutar. Se recorrieron las llamadas `MapGet` del servidor, sin contar pruebas: 170. Rutas bajo `refaccionarias-platform/src/backend/`.

## 1. Cómo está hoy

- `refaccionarias-platform/src/backend/Anfitrion.Sucursal/Canal/CanalDePeticionesMiddleware.cs`, paso 5: si el módulo de la ruta está apagado, responde 403 `core.modulo.deshabilitado` a **todo**, lecturas incluidas.
- La arquitectura y la enmienda dicen que las lecturas históricas permanecen. Falta la lista de cuáles.
- CORE y SYN son obligatorios (`.../Modulos/Core/Core.Aplicacion/Transversales/Modulos.cs`): sus 28 rutas no entran en la decisión.
- No se puede apagar un módulo que otro encendido requiere. Por las declaraciones (`.../Modulos/*/*.Contratos/Declaracion*.cs`): apagar CAT o TER obliga a apagar antes casi toda la operación.

## 2. Regla propuesta

1. **Cerrado por omisión.** Solo pasa el GET que lleve una marca explícita en su ruta. No «todo GET pasa». Una ruta nueva nace negada.
2. **Sí:** listas y detalles de lo ya registrado, su historial, sus reimpresiones y descargas, y los nombres que hacen falta para leerlo.
3. **No:** escrituras, plantillas, preparación de una operación nueva, configuración, avisos, indicadores, reportes y AUT.
4. La marca solo salta el paso 5. Dispositivo, sesión, tipo de PC, permiso, límite y aislamiento por empresa y sucursal siguen igual.
5. Los `POST` que solo calculan o revisan quedan negados: `/precios/calcular` (`.../Ventas.Api/RutasDeVentas.cs`), `/devoluciones/calcular` (`.../Ventas.Api/RutasDeCorrecciones.cs`), `/comprobantes/revisar` (`.../Fiscal.Api/RutasDeFiscal.cs`) y `/terceros/buscar-duplicados` (`.../Terceros.Api/RutasDeTerceros.cs`).

## 3. Resumen

| Módulo | GET | Siguen | Se niegan |
|---|---|---|---|
| ven | 11 | 9 | 2 |
| pos | 12 | 5 | 7 |
| inv | 20 | 15 | 5 |
| com | 10 | 9 | 1 |
| fin | 10 | 10 | 0 |
| fis | 21 | 6 | 15 |
| crm | 8 | 5 | 3 |
| ter | 12 | 11 | 1 |
| cat | 19 | 17 | 2 |
| aut | 16 | 0 | 16 |
| rep | 6 | 0 | 6 |
| **Subtotal** | **145** | **87** | **58** |

DEC-212 aprobó 84 rutas «Sí». Las tres `GET /saldos-iniciales*` de FIN se sumaron después por DEC-224 (H-23 A, IT-362); no estaban en el recorrido de 170 de IT-218.

IT-371 (H-40, DEC-232) agregó después tres rutas de INV, las tres negadas con INV apagado y fuera de los conteos de arriba: `GET /verificaciones/ultima`, `POST /verificaciones` y `POST /verificaciones/recalcular`.

## 4. Inventario y propuesta

«Acceso»: el permiso que declara la ruta (nombre de la constante en el código); «sesión»: la ruta pide sesión y, si exige permiso, lo comprueba adentro. «Preg.»: pregunta de la sección 6 de la que depende la fila.

### ven (`/api/v1/ven`)

| GET | Archivo y línea | Acceso | ¿Sigue apagado? | Motivo | Preg. |
|---|---|---|---|---|---|
| `/anticipos` | `refaccionarias-platform/src/backend/Modulos/Ventas/Ventas.Api/RutasDeAnticipos.cs:22` | `AnticipoRecibir` | **Sí** | documento registrado |  |
| `/anticipos/{id:guid}` | `refaccionarias-platform/src/backend/Modulos/Ventas/Ventas.Api/RutasDeAnticipos.cs:23` | `AnticipoRecibir` | **Sí** | documento registrado |  |
| `/devoluciones` | `refaccionarias-platform/src/backend/Modulos/Ventas/Ventas.Api/RutasDeCorrecciones.cs:44` | sesión | **Sí** | documento registrado |  |
| `/devoluciones/{id:guid}` | `refaccionarias-platform/src/backend/Modulos/Ventas/Ventas.Api/RutasDeCorrecciones.cs:45` | sesión | **Sí** | documento registrado |  |
| `/cotizaciones` | `refaccionarias-platform/src/backend/Modulos/Ventas/Ventas.Api/RutasDeCotizaciones.cs:26` | `CotizacionCrear` | **Sí** | documento registrado | P2 |
| `/cotizaciones/{id:guid}` | `refaccionarias-platform/src/backend/Modulos/Ventas/Ventas.Api/RutasDeCotizaciones.cs:27` | `CotizacionCrear` | **Sí** | documento registrado | P2 |
| `/cotizaciones/{id:guid}/pdf` | `refaccionarias-platform/src/backend/Modulos/Ventas/Ventas.Api/RutasDeCotizaciones.cs:28` | `CotizacionCrear` | **Sí** | reimpresión de lo registrado | P3 |
| `/documentos` | `refaccionarias-platform/src/backend/Modulos/Ventas/Ventas.Api/RutasDeVentas.cs:46` | sesión | **Sí** | documento registrado |  |
| `/documentos/{id:guid}` | `refaccionarias-platform/src/backend/Modulos/Ventas/Ventas.Api/RutasDeVentas.cs:47` | sesión | **Sí** | documento registrado |  |
| `/reglas-descuento` | `refaccionarias-platform/src/backend/Modulos/Ventas/Ventas.Api/RutasDeVentas.cs:225` | sesión | No | configuración |  |
| `/reglas-descuento/{id:guid}` | `refaccionarias-platform/src/backend/Modulos/Ventas/Ventas.Api/RutasDeVentas.cs:226` | sesión | No | configuración |  |

### pos (`/api/v1/pos`)

| GET | Archivo y línea | Acceso | ¿Sigue apagado? | Motivo | Preg. |
|---|---|---|---|---|---|
| `/cajas` | `refaccionarias-platform/src/backend/Modulos/Caja/Caja.Api/RutasDeCajas.cs:18` | sesión | No | configuración | P5 |
| `/cajas/{id:guid}` | `refaccionarias-platform/src/backend/Modulos/Caja/Caja.Api/RutasDeCajas.cs:19` | sesión | No | configuración | P5 |
| `/pagos/{pagoId:guid}` | `refaccionarias-platform/src/backend/Modulos/Caja/Caja.Api/RutasDeCobros.cs:26` | `CobroRegistrar` | **Sí** | pago registrado |  |
| `/pendientes-cobro` | `refaccionarias-platform/src/backend/Modulos/Caja/Caja.Api/RutasDeCobros.cs:27` | `CobroRegistrar` | No | preparación de un cobro nuevo |  |
| `/comprobantes/{documentoId:guid}` | `refaccionarias-platform/src/backend/Modulos/Caja/Caja.Api/RutasDeCobros.cs:28` | `CobroRegistrar` | **Sí** | reimpresión; `copia=true` anota en bitácora | P3 |
| `/reembolsos/pagos-reembolsables` | `refaccionarias-platform/src/backend/Modulos/Caja/Caja.Api/RutasDeReembolsos.cs:24` | `CobroRegistrar` | No | preparación de un reembolso |  |
| `/turnos/actual` | `refaccionarias-platform/src/backend/Modulos/Caja/Caja.Api/RutasDeTurnos.cs:23` | sesión | No | operación del día |  |
| `/turnos/{id:guid}` | `refaccionarias-platform/src/backend/Modulos/Caja/Caja.Api/RutasDeTurnos.cs:24` | sesión | **Sí** | turno registrado |  |
| `/turnos` | `refaccionarias-platform/src/backend/Modulos/Caja/Caja.Api/RutasDeTurnos.cs:26` | sesión | **Sí** | turnos registrados |  |
| `/turnos/{id:guid}/movimientos` | `refaccionarias-platform/src/backend/Modulos/Caja/Caja.Api/RutasDeTurnos.cs:28` | sesión | **Sí** | movimientos de caja |  |
| `/ventas-espera` | `refaccionarias-platform/src/backend/Modulos/Caja/Caja.Api/RutasDeVentasEnEspera.cs:19` | sesión | No | trabajo sin registrar |  |
| `/ventas-espera/{id:guid}` | `refaccionarias-platform/src/backend/Modulos/Caja/Caja.Api/RutasDeVentasEnEspera.cs:20` | sesión | No | trabajo sin registrar |  |

### inv (`/api/v1/inv`)

| GET | Archivo y línea | Acceso | ¿Sigue apagado? | Motivo | Preg. |
|---|---|---|---|---|---|
| `/almacenes` | `refaccionarias-platform/src/backend/Modulos/Inventarios/Inventarios.Api/RutasDeAlmacenes.cs:25` | `Consultar` | **Sí** | nombres que usan los registros | P5 |
| `/almacenes/{id:guid}` | `refaccionarias-platform/src/backend/Modulos/Inventarios/Inventarios.Api/RutasDeAlmacenes.cs:26` | `Consultar` | **Sí** | nombres que usan los registros | P5 |
| `/ubicaciones` | `refaccionarias-platform/src/backend/Modulos/Inventarios/Inventarios.Api/RutasDeAlmacenes.cs:31` | `Consultar` | **Sí** | nombres que usan los registros | P5 |
| `/aperturas/plantilla` | `refaccionarias-platform/src/backend/Modulos/Inventarios/Inventarios.Api/RutasDeApertura.cs:23` | `Registrar` | No | plantilla |  |
| `/conteos` | `refaccionarias-platform/src/backend/Modulos/Inventarios/Inventarios.Api/RutasDeConteosYAjustes.cs:23` | sesión | **Sí** | documento registrado |  |
| `/conteos/{id:guid}` | `refaccionarias-platform/src/backend/Modulos/Inventarios/Inventarios.Api/RutasDeConteosYAjustes.cs:24` | sesión | **Sí** | documento registrado |  |
| `/ajustes` | `refaccionarias-platform/src/backend/Modulos/Inventarios/Inventarios.Api/RutasDeConteosYAjustes.cs:31` | sesión | **Sí** | documento registrado |  |
| `/ajustes/{id:guid}` | `refaccionarias-platform/src/backend/Modulos/Inventarios/Inventarios.Api/RutasDeConteosYAjustes.cs:32` | sesión | **Sí** | documento registrado |  |
| `/saldos` | `refaccionarias-platform/src/backend/Modulos/Inventarios/Inventarios.Api/RutasDeExistencias.cs:25` | `Consultar` | **Sí** | existencia al apagar |  |
| `/movimientos` | `refaccionarias-platform/src/backend/Modulos/Inventarios/Inventarios.Api/RutasDeExistencias.cs:26` | `Consultar` | **Sí** | kardex |  |
| `/movimientos/{id:guid}` | `refaccionarias-platform/src/backend/Modulos/Inventarios/Inventarios.Api/RutasDeExistencias.cs:27` | `Consultar` | **Sí** | kardex |  |
| `/reservas` | `refaccionarias-platform/src/backend/Modulos/Inventarios/Inventarios.Api/RutasDeExistencias.cs:31` | `Consultar` | **Sí** | registro |  |
| `/reservas/{id:guid}` | `refaccionarias-platform/src/backend/Modulos/Inventarios/Inventarios.Api/RutasDeExistencias.cs:32` | `Consultar` | **Sí** | registro |  |
| `/negativos` | `refaccionarias-platform/src/backend/Modulos/Inventarios/Inventarios.Api/RutasDeExistencias.cs:35` | `Consultar` | No | control de operación |  |
| `/valuacion` | `refaccionarias-platform/src/backend/Modulos/Inventarios/Inventarios.Api/RutasDeExistencias.cs:36` | sesión | **Sí** | existencia valuada; exige sus permisos | P4 |
| `/traspasos` | `refaccionarias-platform/src/backend/Modulos/Inventarios/Inventarios.Api/RutasDeTraspasosYReposicion.cs:23` | sesión | **Sí** | documento registrado |  |
| `/traspasos/{id:guid}` | `refaccionarias-platform/src/backend/Modulos/Inventarios/Inventarios.Api/RutasDeTraspasosYReposicion.cs:24` | sesión | **Sí** | documento registrado |  |
| `/productos-almacen` | `refaccionarias-platform/src/backend/Modulos/Inventarios/Inventarios.Api/RutasDeTraspasosYReposicion.cs:35` | `MovimientoRegistrar` | No | configuración de mínimos y máximos |  |
| `/resurtido` | `refaccionarias-platform/src/backend/Modulos/Inventarios/Inventarios.Api/RutasDeTraspasosYReposicion.cs:37` | `ExistenciaConsultar` | No | preparación de compra |  |
| `/sin-movimiento` | `refaccionarias-platform/src/backend/Modulos/Inventarios/Inventarios.Api/RutasDeTraspasosYReposicion.cs:38` | `ExistenciaConsultar` | No | análisis de operación | P4 |
| `/verificaciones/ultima` | `refaccionarias-platform/src/backend/Modulos/Inventarios/Inventarios.Api/RutasDeVerificacion.cs:23` | `ExistenciaConsultar` | No | control de operación (IT-371, H-40) |  |

### com (`/api/v1/com`)

| GET | Archivo y línea | Acceso | ¿Sigue apagado? | Motivo | Preg. |
|---|---|---|---|---|---|
| `/productos-proveedor` | `refaccionarias-platform/src/backend/Modulos/Compras/Compras.Api/RutasDeCompras.cs:25` | `CompraRegistrar` | **Sí** | dato capturado; se conserva consultable | P5 |
| `/productos-proveedor/{id:guid}` | `refaccionarias-platform/src/backend/Modulos/Compras/Compras.Api/RutasDeCompras.cs:26` | `CompraRegistrar` | **Sí** | dato capturado; se conserva consultable | P5 |
| `/compras` | `refaccionarias-platform/src/backend/Modulos/Compras/Compras.Api/RutasDeCompras.cs:32` | sesión | **Sí** | documento registrado |  |
| `/compras/{id:guid}` | `refaccionarias-platform/src/backend/Modulos/Compras/Compras.Api/RutasDeCompras.cs:33` | sesión | **Sí** | documento registrado |  |
| `/compras/{id:guid}/recepciones` | `refaccionarias-platform/src/backend/Modulos/Compras/Compras.Api/RutasDeCompras.cs:41` | `RecepcionRegistrar` | **Sí** | documento registrado |  |
| `/recepciones/{id:guid}` | `refaccionarias-platform/src/backend/Modulos/Compras/Compras.Api/RutasDeCompras.cs:42` | `RecepcionRegistrar` | **Sí** | documento registrado |  |
| `/devoluciones` | `refaccionarias-platform/src/backend/Modulos/Compras/Compras.Api/RutasDeCompras.cs:47` | `DevolucionRegistrar` | **Sí** | documento registrado |  |
| `/devoluciones/{id:guid}` | `refaccionarias-platform/src/backend/Modulos/Compras/Compras.Api/RutasDeCompras.cs:48` | `DevolucionRegistrar` | **Sí** | documento registrado |  |
| `/sugerencia-compra` | `refaccionarias-platform/src/backend/Modulos/Compras/Compras.Api/RutasDeCompras.cs:51` | `CompraRegistrar` | No | preparación de compra |  |
| `/costos-historial` | `refaccionarias-platform/src/backend/Modulos/Compras/Compras.Api/RutasDeCompras.cs:54` | sesión | **Sí** | historial |  |

Nota (SC-035, DEC-243 punto 7): las lecturas de requisición y de cotización de proveedor de SPEC-COM-002 (V1-b, posteriores a esta lista) **quedan negadas** con COM apagado y no se agregan a esta lista; la lista aprobada no cambia.

### fin (`/api/v1/fin`)

| GET | Archivo y línea | Acceso | ¿Sigue apagado? | Motivo | Preg. |
|---|---|---|---|---|---|
| `/por-cobrar` | `refaccionarias-platform/src/backend/Modulos/Finanzas/Finanzas.Api/RutasDeConsultas.cs:19` | sesión | **Sí** | cartera registrada |  |
| `/por-cobrar/estado-cuenta/{terceroId:guid}` | `refaccionarias-platform/src/backend/Modulos/Finanzas/Finanzas.Api/RutasDeConsultas.cs:20` | sesión | **Sí** | estado de cuenta |  |
| `/por-cobrar/{id:guid}` | `refaccionarias-platform/src/backend/Modulos/Finanzas/Finanzas.Api/RutasDeConsultas.cs:21` | sesión | **Sí** | documento registrado |  |
| `/abonos` | `refaccionarias-platform/src/backend/Modulos/Finanzas/Finanzas.Api/RutasDeConsultas.cs:23` | sesión | **Sí** | documento registrado |  |
| `/abonos/{id:guid}` | `refaccionarias-platform/src/backend/Modulos/Finanzas/Finanzas.Api/RutasDeConsultas.cs:24` | sesión | **Sí** | documento registrado |  |
| `/saldos-favor` | `refaccionarias-platform/src/backend/Modulos/Finanzas/Finanzas.Api/RutasDeConsultas.cs:26` | sesión | **Sí** | saldo registrado |  |
| `/creditos/{terceroId:guid}` | `refaccionarias-platform/src/backend/Modulos/Finanzas/Finanzas.Api/RutasDeCreditos.cs:19` | `CreditoAdministrar` | **Sí** | línea de crédito registrada | P2 |
| `/saldos-iniciales/plantilla` | `refaccionarias-platform/src/backend/Modulos/Finanzas/Finanzas.Api/RutasDeSaldosIniciales.cs:30` | `Cargar` | **Sí** | plantilla sin datos; incluida por DEC-224 (H-23 A) |  |
| `/saldos-iniciales` | `refaccionarias-platform/src/backend/Modulos/Finanzas/Finanzas.Api/RutasDeSaldosIniciales.cs:32` | `Cargar` | **Sí** | cargas registradas |  |
| `/saldos-iniciales/{id:guid}` | `refaccionarias-platform/src/backend/Modulos/Finanzas/Finanzas.Api/RutasDeSaldosIniciales.cs:33` | `Cargar` | **Sí** | carga registrada |  |

### fis (`/api/v1/fis`)

| GET | Archivo y línea | Acceso | ¿Sigue apagado? | Motivo | Preg. |
|---|---|---|---|---|---|
| `/comprobantes` | `refaccionarias-platform/src/backend/Modulos/Fiscal/Fiscal.Api/RutasDeFiscal.cs:183` | `Consultar` | **Sí** | comprobantes registrados |  |
| `/comprobantes/{id:guid}` | `refaccionarias-platform/src/backend/Modulos/Fiscal/Fiscal.Api/RutasDeFiscal.cs:204` | `Consultar` | **Sí** | comprobante registrado |  |
| `/comprobantes/{id:guid}/xml` | `refaccionarias-platform/src/backend/Modulos/Fiscal/Fiscal.Api/RutasDeFiscal.cs:209` | `Consultar` | **Sí** | descarga del timbrado |  |
| `/comprobantes/{id:guid}/pdf` | `refaccionarias-platform/src/backend/Modulos/Fiscal/Fiscal.Api/RutasDeFiscal.cs:224` | `Consultar` | **Sí** | representación impresa |  |
| `/documentos/{documentoId:guid}` | `refaccionarias-platform/src/backend/Modulos/Fiscal/Fiscal.Api/RutasDeFiscal.cs:239` | `Consultar` | **Sí** | estado fiscal de una venta |  |
| `/globales/propuesta` | `refaccionarias-platform/src/backend/Modulos/Fiscal/Fiscal.Api/RutasDeFiscal.cs:244` | `Global` | No | preparación |  |
| `/globales` | `refaccionarias-platform/src/backend/Modulos/Fiscal/Fiscal.Api/RutasDeFiscal.cs:275` | `Global` | **Sí** | facturas globales registradas |  |
| `/documentos-sin-comprobante` | `refaccionarias-platform/src/backend/Modulos/Fiscal/Fiscal.Api/RutasDeFiscal.cs:286` | `Global` | No | preparación de la global | P6 |
| `/cola` | `refaccionarias-platform/src/backend/Modulos/Fiscal/Fiscal.Api/RutasDeFiscal.cs:298` | `Consultar` | No | operación del timbrado | P6 |
| `/emisor` | `refaccionarias-platform/src/backend/Modulos/Fiscal/Fiscal.Api/RutasDeFiscal.cs:303` | `Emisor` | No | configuración |  |
| `/sucursal` | `refaccionarias-platform/src/backend/Modulos/Fiscal/Fiscal.Api/RutasDeFiscal.cs:312` | `Emisor` | No | configuración |  |
| `/emisor/certificados` | `refaccionarias-platform/src/backend/Modulos/Fiscal/Fiscal.Api/RutasDeFiscal.cs:321` | `Emisor` | No | configuración sensible |  |
| `/preparacion` | `refaccionarias-platform/src/backend/Modulos/Fiscal/Fiscal.Api/RutasDeFiscal.cs:345` | sesión | No | preparación |  |
| `/catalogos` | `refaccionarias-platform/src/backend/Modulos/Fiscal/Fiscal.Api/RutasDeFiscal.cs:361` | sesión | No | catálogos de captura |  |
| `/catalogos/{catalogo}` | `refaccionarias-platform/src/backend/Modulos/Fiscal/Fiscal.Api/RutasDeFiscal.cs:363` | sesión | No | catálogos de captura |  |
| `/claves-concepto` | `refaccionarias-platform/src/backend/Modulos/Fiscal/Fiscal.Api/RutasDeFiscal.cs:373` | `Claves` | No | configuración |  |
| `/claves-concepto/faltantes` | `refaccionarias-platform/src/backend/Modulos/Fiscal/Fiscal.Api/RutasDeFiscal.cs:382` | `Claves` | No | preparación |  |
| `/unidades` | `refaccionarias-platform/src/backend/Modulos/Fiscal/Fiscal.Api/RutasDeFiscal.cs:388` | `Claves` | No | configuración |  |
| `/impuestos` | `refaccionarias-platform/src/backend/Modulos/Fiscal/Fiscal.Api/RutasDeFiscal.cs:397` | `Claves` | No | configuración |  |
| `/formas-pago` | `refaccionarias-platform/src/backend/Modulos/Fiscal/Fiscal.Api/RutasDeFiscal.cs:406` | `Claves` | No | configuración |  |
| `/receptores/{terceroId:guid}` | `refaccionarias-platform/src/backend/Modulos/Fiscal/Fiscal.Api/RutasDeFiscal.cs:415` | `FacturaEmitir` | No | captura de datos fiscales | P6 |

### crm (`/api/v1/crm`)

| GET | Archivo y línea | Acceso | ¿Sigue apagado? | Motivo | Preg. |
|---|---|---|---|---|---|
| `/interacciones` | `refaccionarias-platform/src/backend/Modulos/Crm/Crm.Api/RutasDeCrm.cs:41` | sesión | **Sí** | historial |  |
| `/interacciones/{id:guid}` | `refaccionarias-platform/src/backend/Modulos/Crm/Crm.Api/RutasDeCrm.cs:53` | sesión | **Sí** | historial |  |
| `/tareas` | `refaccionarias-platform/src/backend/Modulos/Crm/Crm.Api/RutasDeCrm.cs:68` | sesión | **Sí** | historial |  |
| `/tareas/{id:guid}` | `refaccionarias-platform/src/backend/Modulos/Crm/Crm.Api/RutasDeCrm.cs:80` | sesión | **Sí** | historial |  |
| `/responsables` | `refaccionarias-platform/src/backend/Modulos/Crm/Crm.Api/RutasDeCrm.cs:101` | `Registrar` | No | sirve para asignar |  |
| `/pendientes` | `refaccionarias-platform/src/backend/Modulos/Crm/Crm.Api/RutasDeCrm.cs:106` | sesión | No | avisos (SPEC-CRM-001 §11 los quita) |  |
| `/seguimiento` | `refaccionarias-platform/src/backend/Modulos/Crm/Crm.Api/RutasDeCrm.cs:109` | sesión | **Sí** | consulta de lo registrado |  |
| `/indicadores` | `refaccionarias-platform/src/backend/Modulos/Crm/Crm.Api/RutasDeCrm.cs:120` | `ActividadConsultarTodas` | No | indicadores, igual que reportes | P4 |

### ter (`/api/v1/ter`)

| GET | Archivo y línea | Acceso | ¿Sigue apagado? | Motivo | Preg. |
|---|---|---|---|---|---|
| `/terceros` | `refaccionarias-platform/src/backend/Modulos/Terceros/Terceros.Api/RutasDeTerceros.cs:27` | `Consultar` | **Sí** | registro conservado | P7 |
| `/terceros/{id:guid}` | `refaccionarias-platform/src/backend/Modulos/Terceros/Terceros.Api/RutasDeTerceros.cs:28` | `Consultar` | **Sí** | registro conservado | P7 |
| `/terceros/{id:guid}/duplicados` | `refaccionarias-platform/src/backend/Modulos/Terceros/Terceros.Api/RutasDeTerceros.cs:49` | `Crear` | No | preparación de alta |  |
| `/terceros/{id:guid}/condiciones` | `refaccionarias-platform/src/backend/Modulos/Terceros/Terceros.Api/RutasDeTerceros.cs:54` | `TerceroCondiciones` | **Sí** | registro conservado | P7 |
| `/terceros/{id:guid}/historial` | `refaccionarias-platform/src/backend/Modulos/Terceros/Terceros.Api/RutasDeTerceros.cs:59` | `Consultar` | **Sí** | vista única | P7 |
| `/clasificaciones` | `refaccionarias-platform/src/backend/Modulos/Terceros/Terceros.Api/RutasDeTerceros.cs:61` | `Consultar` | **Sí** | nombres que usan los registros | P7 |
| `/terceros/{id:guid}/contactos` | `refaccionarias-platform/src/backend/Modulos/Terceros/Terceros.Api/RutasDeTerceros.cs:85` | `Consultar` | **Sí** | registro conservado | P7 |
| `/terceros/{id:guid}/direcciones` | `refaccionarias-platform/src/backend/Modulos/Terceros/Terceros.Api/RutasDeTerceros.cs:113` | `Consultar` | **Sí** | registro conservado | P7 |
| `/unidades` | `refaccionarias-platform/src/backend/Modulos/Terceros/Terceros.Api/RutasDeUnidades.cs:22` | `Consultar` | **Sí** | registro conservado | P7 |
| `/unidades/{id:guid}` | `refaccionarias-platform/src/backend/Modulos/Terceros/Terceros.Api/RutasDeUnidades.cs:23` | `Consultar` | **Sí** | registro conservado | P7 |
| `/unidades/{id:guid}/propietarios` | `refaccionarias-platform/src/backend/Modulos/Terceros/Terceros.Api/RutasDeUnidades.cs:25` | `Consultar` | **Sí** | historial | P7 |
| `/tipos-unidad` | `refaccionarias-platform/src/backend/Modulos/Terceros/Terceros.Api/RutasDeUnidades.cs:49` | `Consultar` | **Sí** | nombres que usan los registros | P7 |

### cat (`/api/v1/cat`)

| GET | Archivo y línea | Acceso | ¿Sigue apagado? | Motivo | Preg. |
|---|---|---|---|---|---|
| `/categorias` | `refaccionarias-platform/src/backend/Modulos/Catalogo/Catalogo.Api/RutasDeClasificaciones.cs:22` | `Consultar` | **Sí** | registro conservado | P7 |
| `/categorias/{id:guid}` | `refaccionarias-platform/src/backend/Modulos/Catalogo/Catalogo.Api/RutasDeClasificaciones.cs:26` | `Consultar` | **Sí** | registro conservado | P7 |
| `/marcas` | `refaccionarias-platform/src/backend/Modulos/Catalogo/Catalogo.Api/RutasDeClasificaciones.cs:33` | `Consultar` | **Sí** | registro conservado | P7 |
| `/marcas/{id:guid}` | `refaccionarias-platform/src/backend/Modulos/Catalogo/Catalogo.Api/RutasDeClasificaciones.cs:37` | `Consultar` | **Sí** | registro conservado | P7 |
| `/unidades` | `refaccionarias-platform/src/backend/Modulos/Catalogo/Catalogo.Api/RutasDeClasificaciones.cs:44` | `Consultar` | **Sí** | registro conservado | P7 |
| `/unidades/{id:guid}` | `refaccionarias-platform/src/backend/Modulos/Catalogo/Catalogo.Api/RutasDeClasificaciones.cs:48` | `Consultar` | **Sí** | registro conservado | P7 |
| `/impuestos` | `refaccionarias-platform/src/backend/Modulos/Catalogo/Catalogo.Api/RutasDeClasificaciones.cs:55` | `Consultar` | **Sí** | registro conservado | P7 |
| `/impuestos/{id:guid}` | `refaccionarias-platform/src/backend/Modulos/Catalogo/Catalogo.Api/RutasDeClasificaciones.cs:59` | `Consultar` | **Sí** | registro conservado | P7 |
| `/conceptos` | `refaccionarias-platform/src/backend/Modulos/Catalogo/Catalogo.Api/RutasDeConceptos.cs:25` | `Consultar` | **Sí** | registro conservado | P7 |
| `/conceptos/{id:guid}` | `refaccionarias-platform/src/backend/Modulos/Catalogo/Catalogo.Api/RutasDeConceptos.cs:26` | `Consultar` | **Sí** | registro conservado | P7 |
| `/conceptos/{id:guid}/historial` | `refaccionarias-platform/src/backend/Modulos/Catalogo/Catalogo.Api/RutasDeConceptos.cs:31` | `Consultar` | **Sí** | registro conservado | P7 |
| `/conceptos/{id:guid}/equivalencias` | `refaccionarias-platform/src/backend/Modulos/Catalogo/Catalogo.Api/RutasDeConceptos.cs:33` | `Consultar` | **Sí** | registro conservado | P7 |
| `/margenes-minimos` | `refaccionarias-platform/src/backend/Modulos/Catalogo/Catalogo.Api/RutasDeConceptos.cs:37` | `CostoConsultar` | No | configuración |  |
| `/importaciones/plantilla` | `refaccionarias-platform/src/backend/Modulos/Catalogo/Catalogo.Api/RutasDeImportaciones.cs:20` | `Administrar` | No | plantilla |  |
| `/importaciones` | `refaccionarias-platform/src/backend/Modulos/Catalogo/Catalogo.Api/RutasDeImportaciones.cs:21` | `Administrar` | **Sí** | historial de cargas | P7 |
| `/importaciones/{id:guid}` | `refaccionarias-platform/src/backend/Modulos/Catalogo/Catalogo.Api/RutasDeImportaciones.cs:23` | `Administrar` | **Sí** | historial de cargas | P7 |
| `/listas-precio` | `refaccionarias-platform/src/backend/Modulos/Catalogo/Catalogo.Api/RutasDePrecios.cs:25` | `Consultar` | **Sí** | registro conservado | P7 |
| `/listas-precio/{id:guid}` | `refaccionarias-platform/src/backend/Modulos/Catalogo/Catalogo.Api/RutasDePrecios.cs:26` | `Consultar` | **Sí** | registro conservado | P7 |
| `/precios` | `refaccionarias-platform/src/backend/Modulos/Catalogo/Catalogo.Api/RutasDePrecios.cs:31` | `Consultar` | **Sí** | registro conservado | P7 |

### aut (`/api/v1/aut`)

| GET | Archivo y línea | Acceso | ¿Sigue apagado? | Motivo | Preg. |
|---|---|---|---|---|---|
| `/aplicaciones` | `refaccionarias-platform/src/backend/Modulos/Automotriz/Automotriz.Api/RutasDeAplicaciones.cs:21` | `Revisar` | No | extensión; no guarda documentos de operación | P8 |
| `/aplicaciones/{id:guid}` | `refaccionarias-platform/src/backend/Modulos/Automotriz/Automotriz.Api/RutasDeAplicaciones.cs:29` | `Revisar` | No | extensión; no guarda documentos de operación | P8 |
| `/busqueda` | `refaccionarias-platform/src/backend/Modulos/Automotriz/Automotriz.Api/RutasDeBusqueda.cs:19` | `Consultar` | No | extensión; no guarda documentos de operación | P8 |
| `/configuraciones/{id:guid}/partes` | `refaccionarias-platform/src/backend/Modulos/Automotriz/Automotriz.Api/RutasDeBusqueda.cs:25` | `Consultar` | No | extensión; no guarda documentos de operación | P8 |
| `/partes/{conceptoId:guid}/ficha` | `refaccionarias-platform/src/backend/Modulos/Automotriz/Automotriz.Api/RutasDeBusqueda.cs:31` | `Consultar` | No | extensión; no guarda documentos de operación | P8 |
| `/vehiculos/marcas` | `refaccionarias-platform/src/backend/Modulos/Automotriz/Automotriz.Api/RutasDeNavegacion.cs:19` | `Consultar` | No | extensión; no guarda documentos de operación | P8 |
| `/vehiculos/modelos` | `refaccionarias-platform/src/backend/Modulos/Automotriz/Automotriz.Api/RutasDeNavegacion.cs:24` | `Consultar` | No | extensión; no guarda documentos de operación | P8 |
| `/vehiculos/configuraciones` | `refaccionarias-platform/src/backend/Modulos/Automotriz/Automotriz.Api/RutasDeNavegacion.cs:29` | `Consultar` | No | extensión; no guarda documentos de operación | P8 |
| `/tipos-parte` | `refaccionarias-platform/src/backend/Modulos/Automotriz/Automotriz.Api/RutasDeNavegacion.cs:34` | `Consultar` | No | extensión; no guarda documentos de operación | P8 |
| `/partes-referencia` | `refaccionarias-platform/src/backend/Modulos/Automotriz/Automotriz.Api/RutasDeNavegacion.cs:39` | `Consultar` | No | extensión; no guarda documentos de operación | P8 |
| `/referencias-cruzadas` | `refaccionarias-platform/src/backend/Modulos/Automotriz/Automotriz.Api/RutasDeReferenciasYVinculos.cs:21` | `Revisar` | No | extensión; no guarda documentos de operación | P8 |
| `/vinculos` | `refaccionarias-platform/src/backend/Modulos/Automotriz/Automotriz.Api/RutasDeReferenciasYVinculos.cs:43` | `Revisar` | No | extensión; no guarda documentos de operación | P8 |
| `/numeros-alternos` | `refaccionarias-platform/src/backend/Modulos/Automotriz/Automotriz.Api/RutasDeReferenciasYVinculos.cs:64` | `Revisar` | No | extensión; no guarda documentos de operación | P8 |
| `/unidades/{unidadId:guid}/vehiculo` | `refaccionarias-platform/src/backend/Modulos/Automotriz/Automotriz.Api/RutasDeVehiculoDeUnidad.cs:21` | `Administrar` | No | extensión; no guarda documentos de operación | P8 |
| `/versiones` | `refaccionarias-platform/src/backend/Modulos/Automotriz/Automotriz.Api/RutasDeVersiones.cs:26` | `Importar` | No | extensión; no guarda documentos de operación | P8 |
| `/versiones/{id:guid}` | `refaccionarias-platform/src/backend/Modulos/Automotriz/Automotriz.Api/RutasDeVersiones.cs:30` | `Importar` | No | extensión; no guarda documentos de operación | P8 |

### rep (`/api/v1/rep`)

| GET | Archivo y línea | Acceso | ¿Sigue apagado? | Motivo | Preg. |
|---|---|---|---|---|---|
| `string.Empty` | `refaccionarias-platform/src/backend/Modulos/Reportes/Reportes.Api/RutasDeReportes.cs:21` | sesión | No | reportes y sus archivos | P9 |
| `/exportaciones` | `refaccionarias-platform/src/backend/Modulos/Reportes/Reportes.Api/RutasDeReportes.cs:23` | sesión | No | reportes y sus archivos | P9 |
| `/exportaciones/{id:guid}` | `refaccionarias-platform/src/backend/Modulos/Reportes/Reportes.Api/RutasDeReportes.cs:24` | sesión | No | reportes y sus archivos | P9 |
| `/exportaciones/{id:guid}/archivo` | `refaccionarias-platform/src/backend/Modulos/Reportes/Reportes.Api/RutasDeReportes.cs:25` | sesión | No | reportes y sus archivos | P9 |
| `/{reporte}` | `refaccionarias-platform/src/backend/Modulos/Reportes/Reportes.Api/RutasDeReportes.cs:26` | sesión | No | reportes y sus archivos | P9 |
| `/{reporte}/opciones/{filtro}` | `refaccionarias-platform/src/backend/Modulos/Reportes/Reportes.Api/RutasDeReportes.cs:27` | sesión | No | reportes y sus archivos | P9 |

### CORE y SYN (obligatorios; no cambian)

| Archivo | GET (línea) |
|---|---|
| `refaccionarias-platform/src/backend/Modulos/Core/Core.Api/CoreModulo.cs` | `/salud` (129) |
| `refaccionarias-platform/src/backend/Modulos/Core/Core.Api/RutasDeEmpresasYSucursales.cs` | `/organizacion` (30), `/empresas` (32), `/empresas/{id:guid}` (33), `/sucursales` (37), `/sucursales/{id:guid}` (38) |
| `refaccionarias-platform/src/backend/Modulos/Core/Core.Api/RutasDeRoles.cs` | `/roles` (30), `/roles/{id:guid}` (31), `/permisos` (35) |
| `refaccionarias-platform/src/backend/Modulos/Core/Core.Api/RutasDeSesion.cs` | `/sesiones/permisos` (64) |
| `refaccionarias-platform/src/backend/Modulos/Core/Core.Api/RutasDeUsuarios.cs` | `/usuarios` (36), `/usuarios/{id:guid}` (37), `/usuarios/{id:guid}/asignaciones` (46) |
| `refaccionarias-platform/src/backend/Modulos/Core/Core.Api/RutasTransversales.cs` | `/autorizaciones` (25), `/autorizaciones/{id:guid}` (26), `/bitacora` (34), `/parametros` (37), `/parametros/{codigo}/opciones` (39), `/tipos-de-motivo` (44), `/catalogos/{nombre}` (45), `/series` (50), `/modulos` (55), `/archivos/{id:guid}` (63), `/archivos` (64), `/respaldos/estado` (67) |
| `refaccionarias-platform/src/backend/Modulos/Sincronizacion/Sincronizacion.Api/RutasDeActivacion.cs` | `/estado` (33) |
| `refaccionarias-platform/src/backend/Modulos/Sincronizacion/Sincronizacion.Api/RutasDeDispositivos.cs` | `/dispositivos` (29), `/dispositivos/{id:guid}` (31) |

## 5. Hallazgos para el plan

| # | Hallazgo | Archivo |
|---|---|---|
| H1 | Varias lecturas propuestas están protegidas por un permiso que también sirve para escribir (`CotizacionCrear`, `AnticipoRecibir`, `CobroRegistrar`, `CompraRegistrar`, `RecepcionRegistrar`, `DevolucionRegistrar`, `CreditoAdministrar`, `Administrar`). `permisos.md` §1 dice que los de escritura «dejan de tener efecto» con el módulo apagado. Hoy eso lo cumple solo el canal; no se vio filtro por módulo en la evaluación de permisos. Si alguien lo agrega ahí, esas lecturas dejarían de funcionar | `refaccionarias-platform/docs/02-requirements/permisos.md`; `refaccionarias-platform/src/backend/Modulos/Core/Core.Aplicacion/PermisosDeLaSesion.cs` |
| H2 | La reimpresión (`copia=true`) escribe en bitácora. Es una lectura con rastro y conviene conservarlo | `refaccionarias-platform/src/backend/Modulos/Caja/Caja.Aplicacion/Comprobantes.cs` |
| H3 | REP tiene dos casos. Con REP apagado, el canal niega sus rutas. Con REP encendido y el módulo de origen apagado, REP niega por su cuenta la consulta, las opciones y las exportaciones. Marcar rutas de VEN o INV no cambia esto | `refaccionarias-platform/src/backend/Modulos/Reportes/Reportes.Aplicacion/ConsultarReportes.cs`, `OpcionesDeFiltros.cs`, `ReportesDeVentas.cs`, `ConsultarExportaciones.cs`, `ProcesarExportaciones.cs` |
| H4 | Hay lógica propia que se comporta distinto con un módulo ausente (`IntegracionOpcional`). La prueba de cada lectura marcada debe correr con el módulo apagado de verdad, no solo comprobar que el canal la deja pasar | `refaccionarias-platform/src/backend/Modulos/{Ventas,Caja,Compras,Automotriz}/*.Aplicacion/IntegracionOpcional.cs` |
| H5 | La marca nueva va junto a `ConPermiso` y `ConSesion`. Una prueba de rutas debe rechazar la marca en algo que no sea `GET` y comparar la lista marcada contra la aprobada | `refaccionarias-platform/src/backend/Compartido/Modulos/AccesoPorRuta.cs` |
| H6 | Las pantallas (menú sin acciones de escribir) no se inventariaron aquí: son una tercera parte de C2, después de aprobar esta lista | `refaccionarias-platform/src/frontend/` |

Reparto sugerido (como en la ficha C2, `docs/borradores/fichas-dec204.md`): primero el canal, la marca y un módulo (VEN); después el resto; al final las pantallas. Mutaciones que deben morir: dejar pasar cualquier método; dejar pasar todo GET; saltar permiso, tipo de PC o aislamiento; marcar una escritura.

## 6. Preguntas para el dueño del producto

| # | Pregunta | Recomendación |
|---|---|---|
| P1 | ¿Cerrado por omisión, con marca ruta por ruta? | Sí |
| P2 | ¿Puede leer lo histórico quien tiene el permiso de la ruta aunque ese permiso también sirva para escribir (H1)? ¿Sin crear permisos nuevos? | Sí; las escrituras siguen negadas por el canal. Se precisa la frase de `permisos.md` al construir |
| P3 | ¿Se permite reimprimir cotizaciones y comprobantes de caja con el módulo apagado? | Sí, con la bitácora de siempre. El documento sale con sus datos guardados; no crea ni revive nada |
| P4 | ¿Existencia valuada, productos sin movimiento e indicadores de CRM? | Solo la existencia valuada (es la foto de lo que quedó); lo demás es análisis de operación y se niega |
| P5 | ¿Almacenes, ubicaciones, cajas y productos por proveedor? | Almacenes, ubicaciones y productos por proveedor sí; cajas no. Si la pantalla de turnos necesita el nombre de la caja, se confirma en el plan y se agrega solo con nueva aprobación |
| P6 | En FIS: ¿cola de timbrado, ventas sin comprobante y datos fiscales del receptor? | No. Solo comprobantes ya registrados y sus descargas. Esto no enciende `fis` |
| P7 | ¿Entran CAT y TER (la propuesta inicial de la ficha C2 no los nombraba)? | Sí, sus registros e historial: la arquitectura dice que los datos se conservan y siguen consultables, para todo módulo |
| P8 | ¿AUT queda sin lecturas con el módulo apagado, aunque la arquitectura habla de todos? | Sí: es catálogo de consulta, no historial de operación. Los datos se conservan |
| P9 | ¿Reportes y exportaciones ya generadas siguen negados, tanto con REP apagado como con el módulo de origen apagado? | Sí, como dice SPEC-REP-001; la historia se consulta en las listas del módulo |

## 7. Texto de aceptación (para copiar)

> Apruebo la lista de rutas de lectura con módulo apagado de `docs/borradores/rutas-lectura-modulo-apagado.md`: las 84 rutas marcadas «Sí» siguen disponibles y las 58 marcadas «No» se niegan, con las recomendaciones de P1 a P9. CORE y SYN no cambian. Las rutas nuevas nacen negadas. Esto no enciende `fis` ni aprueba cambios de pantallas.
