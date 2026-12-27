# Acta de cotejo de las rutas de dinero e inventario (IT-1046)

Fecha: 2026-12-27. Revisión sin código (seguridad y contratos). Base: `origin/main` (3679206d8). Los PR 809 (IT-918, catálogo) y 814 (IT-991, `permisos.md`) seguían **abiertos**: se cotejó contra el texto de `main` y, donde importa, se anota qué cambian (ver «Versión cotejada»). Módulos: COM, VEN, POS (Caja), FIN, INV.

## Resultado

**PASA CON HALLAZGOS: cero de gravedad alta, 5 de gravedad media y 4 de baja.** Ninguna ruta de dinero o inventario pide solo sesión sin que el caso de uso o el manejador exija un permiso: las 51 rutas con `ConSesion` de los cinco módulos se revisaron una por una (anexo B) y todas comprueban permiso o alcance por dentro. Las 122 restantes declaran `ConPermiso` y coinciden con la fila del catálogo (excepto los DIF de abajo). Una ruta más (`GET /inv/existencias` del portal) no lleva marcas de acceso y se cubre aparte (H-9).

## Hallazgos altos

Ninguno. Prueba de que el hueco no existe: el guion marcó sin declaración de acceso una sola ruta de los cinco módulos (`GET /existencias` del portal, que autentica con `ISesionDePortalActual`, fila en la sección «Portal central» del catálogo, no en la de INV).

## Cuenta por módulo (rutas del código contra filas del catálogo §10)

| Módulo | Rutas en el código | Filas del catálogo | Diferencia |
|---|---|---|---|
| COM | 43 | 43 | 0 |
| VEN | 26 | 26 | 0 |
| POS | 24 | 24 | 0 |
| FIN | 26 | 26 | 0 |
| INV | 55 | 54 | +1: `GET /existencias` (portal, `RutasDeExistenciaDelPortal.cs:20`) está en la tabla «Portal central» (`catalogo-api.md`, fila `GET /existencias?empresaId…`), no en la de INV; no es hueco |
| **Total** | **174** | **173 + 1 en portal** | 0 rutas sin fila |

Rutas con `.Idempotente()`: COM 23, VEN 11, POS 12, FIN 9, INV 28 = 83; las 83 coinciden con la columna «Idem.». Con `LecturaHistorica`: 48. Con `SuspendibleEnEmergencia`: 9, todas en VEN (6) y POS (3) (documentos, devoluciones, anticipos, cobros, ventas y reembolsos). El catálogo no tiene columna para estas dos marcas: solo se listan del código (anexo A), no se pueden marcar «=».

## Método y control

1. Guion temporal (fuera del repositorio, no se entrega) que lee de cada `Map*` de `Modulos/{Compras,Ventas,Caja,Finanzas,Inventarios}/*.Api/Rutas*.cs` el método, la ruta, el permiso de `ConPermiso` (resuelve constantes de `Permisos*` y alias locales) y las marcas, y lo compara con las filas de su módulo en §10 de `catalogo-api.md` (método + ruta normalizada + permiso + idempotencia). Resultado: 174 contra 173 + 1; **cinco** filas con diferencia en el anexo A (cuatro de permiso: H-1 en dos filas, H-2 y H-3; y la del portal, H-9) y ninguna de idempotencia. Las demás filas de F-A (hasta las once de H-1 a H-4) salen de la revisión del punto 3 (H-4: filas de solo «sesión» cuyo permiso real está en la ruta o el caso de uso), no del guion.
2. Control: en una copia temporal del catálogo se quitó la fila `POST /compras/{id}/cerrar`. El guion dio COM 43 contra 42 y listó `COM RutasDeCompras.cs:38 POST /compras/{id:guid}/cerrar … DIF fila ausente`. El control pasa.
3. Se revisó el caso de uso de cada ruta de solo sesión (anexo B), los permisos secundarios (`TieneAsync` y `autorizaciones.ExigirAsync`) y los códigos de `Errores*.cs`. Sin pruebas ni compilación (no hacen falta).

## Versión cotejada

`main` 3679206d8. PR 809 (532dafd0e) solo cambia filas de VEN `/ven/documentos` (filtro `unidadId`), REP, portal y errores del portal/SYN: **no resuelve ni agrava** ningún DIF de abajo. PR 814 agrega a `permisos.md` los siete permisos que H-5 cita como ausentes de `permisos.md`; con él fusionado, H-5 se reduce a la parte del catálogo (seis permisos).

## Hallazgos (DIF) y fichas propuestas

| # | Gravedad | Hallazgo | Evidencia | Ficha propuesta |
|---|---|---|---|---|
| H-1 | Media | `POST/PUT /ven/reglas-descuento` (dinero: descuentos): la fila dice «sesión … la ruta no lo exige»; el código ya exige `ConPermiso(cat.precio.administrar)` más el filtro del central. El catálogo subestima el control (dirección segura). | `RutasDeVentas.cs:235-236`, filtro en `:248`; fila de §10 VEN `reglas-descuento` | F-A: corregir las dos filas (documento) |
| H-2 | Media | `POST /inv/traspasos/{id}/cerrar`: la fila dice `inv.traspaso.recibir`; el código pide solo sesión y el caso de uso exige `recibir` (entre almacenes) o `autorizar` (hacia otra sucursal), 403 si no tiene ninguno. | `RutasDeTraspasosYReposicion.cs:33`; `Traspasos.cs:670-676` | F-A: fila «sesión; el caso de uso pide `inv.traspaso.recibir` o `inv.traspaso.autorizar`» y prueba de contrato que cubra los dos caminos (hoy no se verificó si existe) |
| H-3 | Media | `GET /ven/consumos-por-unidad`: la fila muestra `rep.ventas.consultar` como permiso de la ruta; el código es `ConSesion` y la ruta lo comprueba por dentro. | `RutasDeConsumos.cs:21,23-26` | F-A: «sesión; la ruta pide `rep.ventas.consultar`» |
| H-4 | Media | Ocho rutas explícitas (más el comodín `GET /pos/turnos*`, cuatro GET en el código) que dicen solo «sesión» ocultan el permiso real: `GET /ven/documentos` y `/{id}` (`rep.ventas.consultar` o `ven.venta.crear`, `RutasDeVentas.cs:116-118,145-147`), `GET /ven/devoluciones` y `/{id}` (`ven.devolucion.registrar` o `rep.ventas.consultar`, `RutasDeCorrecciones.cs:174`), `POST /ven/precios/calcular` (`ven.venta.crear` o `ven.cotizacion.crear`, `RutasDeVentas.cs:57`), `GET /inv/valuacion` (`cat.costo.consultar`, `Consultas.cs:73,292`), `GET /pos/ventas-espera` y `/{id}` (`ven.venta.crear`, `VentasEnEspera.cs:32`), `GET /pos/turnos*` (alcance propio o `pos.corte.autorizar_diferencia`/`realizar`, `AccesoATurnos.cs:31,38`). Ninguna es hueco de seguridad. | los citados | F-A: reescribir esas filas al estilo de las que sí lo dicen (FIN, COM) |
| H-5 | Media | Seis permisos del código ausentes de `catalogo-api.md` (se exigen en el caso de uso, no en la ruta): `com.compra.autorizar` (`Ordenes.cs:741`), `fin.credito.autorizar_excedente` (`Credito.cs:57`), `ven.cotizacion.consultar_todas` (`CotizacionDeOrigen.cs:56`), `ven.descuento.manual` (`CalcularPrecios.cs:150`), `ven.precio.modificar` (`CalcularPrecios.cs:155`) y `ven.margen.autorizar`/`ven.precio.autorizar` (`Sincronizacion/AplicadorDeVentas.cs:120-121`, aplicador de sincronización). Están en `permisos.md`. Además, siete permisos que el catálogo sí cita faltan en `permisos.md` (`com.documento_proveedor.registrar`, `com.documento_proveedor.autorizar_diferencia`, `com.requisicion.registrar`, `fin.cxp.consultar`, `fin.cxp.autorizar_reversa`, `fin.saldo_inicial.cargar`, `fin.saldo_inicial.autorizar_reversa`): los resuelve el PR 814. | archivos citados | F-B: citar los seis en las filas de §10 (`Permiso` de la ruta que dispara la autorización o el 403 de campo) |
| H-6 | Baja | Códigos de error de `Errores*.cs` ausentes de la fila de su módulo en §11 (sí están en otra parte del catálogo): VEN `ven.unidad.requerida`, `ven.unidad.inactiva`, `ven.unidad.no_es_del_cliente`; INV `inv.traspaso.sucursal_no_valida`, `inv.traspaso.aun_no_llega`, `inv.recepcion.ya_registrada`; POS `pos.movimiento.autorizar_retiro` (es un literal de permiso/autorización usado como código) y `syn.dispositivo.transicion_invalida` (código de SYN dentro de `Errores` de Caja). `core.permiso.denegado` falta en las cinco filas por ser genérico. COM y FIN: sin faltantes propios. | `Errores*.cs` de cada módulo | F-C: completar la fila de §11 por módulo y revisar los dos literales de POS |
| H-7 | Baja | El catálogo no tiene columna para `LecturaHistorica` ni `SuspendibleEnEmergencia`; hoy no hay forma de cotejar esas marcas contra el contrato. | §10 | F-D: columna de marcas en §10 o prueba de arquitectura que las compare con el código (ya existen `CuentasDe*.cs` para la cuenta) |
| H-8 | Baja | `GET /com/recepciones` (lista sin documento) es `ConSesion`; el permiso (`com.documento_proveedor.registrar` o `fin.cxp.administrar`, `DocumentosProveedor.cs:86`) sale del caso de uso y la fila lo cita bien. Se deja anotado como confirmado, no DIF. | `RutasDeDocumentosProveedor.cs:29` | ninguna |
| H-9 | Baja | `GET /existencias` del portal no declara `ConPermiso/ConSesion/SinSesion`; la autenticación de portal está en el manejador. Fila correcta en «Portal central» (`inv.existencia.consultar` por sucursal). Fuera del núcleo de dinero, pero conviene una prueba que confirme el 401 sin sesión de portal. | `RutasDeExistenciaDelPortal.cs:20` | F-E: prueba de arquitectura que exija una declaración de acceso (o lista blanca explícita) en toda ruta |

Recuento por gravedad: **0 alta, 5 media (H-1 a H-5), 4 baja (H-6 a H-9)**; H-8 es confirmación.

## Fichas propuestas

- **F-A (documento, catalogo-api §10):** corregir H-1, H-2, H-3 y H-4 (once filas). Reserva: `catalogo-api.md`, tras IT-918.
- **F-B (documento):** citar los permisos de H-5 en el catálogo.
- **F-C (documento):** completar §11 por módulo (H-6).
- **F-D (prueba o documento):** columna o prueba de marcas (H-7).
- **F-E (prueba de arquitectura):** toda ruta declara acceso explícito (H-9).

## Anexo A: tabla ruta por ruta (174)

Marcas: `Idem` idempotente, `LH` lectura histórica, `SE` suspendible en emergencia. «=» permiso e idempotencia coinciden con la fila del catálogo §10.

| # | Mód. | Archivo:línea | Método | Ruta | Permiso en código | Marcas | Cat. |
|---|---|---|---|---|---|---|---|
| 1 | COM | RutasDeCompras.cs:25 | GET | `/productos-proveedor` | `com.compra.registrar` | LH | = |
| 2 | COM | RutasDeCompras.cs:26 | GET | `/productos-proveedor/{id:guid}` | `com.compra.registrar` | LH | = |
| 3 | COM | RutasDeCompras.cs:28 | POST | `/productos-proveedor` | `com.compra.registrar` | Idem | = |
| 4 | COM | RutasDeCompras.cs:29 | PUT | `/productos-proveedor/{id:guid}` | `com.compra.registrar` | Idem | = |
| 5 | COM | RutasDeCompras.cs:32 | GET | `/compras` | sesión (el caso de uso decide) | LH | = |
| 6 | COM | RutasDeCompras.cs:33 | GET | `/compras/{id:guid}` | sesión (el caso de uso decide) | LH | = |
| 7 | COM | RutasDeCompras.cs:35 | POST | `/compras` | `com.compra.registrar` | Idem | = |
| 8 | COM | RutasDeCompras.cs:36 | PUT | `/compras/{id:guid}` | `com.compra.registrar` | Idem | = |
| 9 | COM | RutasDeCompras.cs:37 | POST | `/compras/{id:guid}/cancelar` | `com.compra.registrar` | Idem | = |
| 10 | COM | RutasDeCompras.cs:38 | POST | `/compras/{id:guid}/cerrar` | `com.compra.registrar` | Idem | = |
| 11 | COM | RutasDeCompras.cs:40 | POST | `/compras/{id:guid}/recepciones` | `com.recepcion.registrar` | Idem | = |
| 12 | COM | RutasDeCompras.cs:41 | GET | `/compras/{id:guid}/recepciones` | `com.recepcion.registrar` | LH | = |
| 13 | COM | RutasDeCompras.cs:42 | GET | `/recepciones/{id:guid}` | `com.recepcion.registrar` | LH | = |
| 14 | COM | RutasDeCompras.cs:44 | POST | `/recepciones/{id:guid}/corregir` | `com.recepcion.registrar` | Idem | = |
| 15 | COM | RutasDeCompras.cs:46 | POST | `/devoluciones` | `com.devolucion.registrar` | Idem | = |
| 16 | COM | RutasDeCompras.cs:47 | GET | `/devoluciones` | `com.devolucion.registrar` | LH | = |
| 17 | COM | RutasDeCompras.cs:48 | GET | `/devoluciones/{id:guid}` | `com.devolucion.registrar` | LH | = |
| 18 | COM | RutasDeCompras.cs:51 | GET | `/sugerencia-compra` | `com.compra.registrar` | - | = |
| 19 | COM | RutasDeCompras.cs:54 | GET | `/costos-historial` | sesión (el caso de uso decide) | LH | = |
| 20 | COM | RutasDeCotizaciones.cs:25 | GET | `/cotizaciones-proveedor` | `com.compra.registrar` | - | = |
| 21 | COM | RutasDeCotizaciones.cs:26 | GET | `/cotizaciones-proveedor/comparacion` | `com.compra.registrar` | - | = |
| 22 | COM | RutasDeCotizaciones.cs:27 | GET | `/cotizaciones-proveedor/{id:guid}` | `com.compra.registrar` | - | = |
| 23 | COM | RutasDeCotizaciones.cs:29 | POST | `/cotizaciones-proveedor` | `com.compra.registrar` | Idem | = |
| 24 | COM | RutasDeCotizaciones.cs:30 | POST | `/cotizaciones-proveedor/{id:guid}/descartar` | `com.compra.registrar` | Idem | = |
| 25 | COM | RutasDeDocumentosProveedor.cs:24 | GET | `/documentos-proveedor` | sesión (el caso de uso decide) | - | = |
| 26 | COM | RutasDeDocumentosProveedor.cs:25 | GET | `/documentos-proveedor/{id:guid}` | sesión (el caso de uso decide) | - | = |
| 27 | COM | RutasDeDocumentosProveedor.cs:27 | POST | `/documentos-proveedor` | `com.documento_proveedor.registrar` | Idem | = |
| 28 | COM | RutasDeDocumentosProveedor.cs:28 | POST | `/documentos-proveedor/{id:guid}/cancelar` | `com.documento_proveedor.registrar` | Idem | = |
| 29 | COM | RutasDeDocumentosProveedor.cs:29 | GET | `/recepciones` | sesión (el caso de uso decide) | - | = |
| 30 | COM | RutasDeOrdenes.cs:25 | GET | `/ordenes` | `com.compra.registrar` | - | = |
| 31 | COM | RutasDeOrdenes.cs:26 | GET | `/ordenes/{id:guid}` | `com.compra.registrar` | - | = |
| 32 | COM | RutasDeOrdenes.cs:28 | POST | `/ordenes` | `com.compra.registrar` | Idem | = |
| 33 | COM | RutasDeOrdenes.cs:29 | PUT | `/ordenes/{id:guid}` | `com.compra.registrar` | Idem | = |
| 34 | COM | RutasDeOrdenes.cs:30 | POST | `/ordenes/{id:guid}/confirmar` | `com.compra.registrar` | Idem | = |
| 35 | COM | RutasDeOrdenes.cs:31 | POST | `/ordenes/{id:guid}/enviar` | `com.compra.registrar` | Idem | = |
| 36 | COM | RutasDeOrdenes.cs:32 | POST | `/ordenes/{id:guid}/cancelar` | `com.compra.registrar` | Idem | = |
| 37 | COM | RutasDeOrdenes.cs:33 | POST | `/ordenes/{id:guid}/cerrar` | `com.compra.registrar` | Idem | = |
| 38 | COM | RutasDeRequisiciones.cs:25 | GET | `/requisiciones` | sesión (el caso de uso decide) | - | = |
| 39 | COM | RutasDeRequisiciones.cs:26 | GET | `/requisiciones/{id:guid}` | sesión (el caso de uso decide) | - | = |
| 40 | COM | RutasDeRequisiciones.cs:28 | POST | `/requisiciones` | `com.requisicion.registrar` | Idem | = |
| 41 | COM | RutasDeRequisiciones.cs:29 | PUT | `/requisiciones/{id:guid}` | `com.requisicion.registrar` | Idem | = |
| 42 | COM | RutasDeRequisiciones.cs:30 | POST | `/requisiciones/{id:guid}/cancelar` | `com.requisicion.registrar` | Idem | = |
| 43 | COM | RutasDeRequisiciones.cs:31 | POST | `/requisiciones/{id:guid}/rechazar` | `com.compra.registrar` | Idem | = |
| 44 | VEN | RutasDeAnticipos.cs:23 | GET | `/anticipos` | `ven.anticipo.recibir` | LH | = |
| 45 | VEN | RutasDeAnticipos.cs:24 | GET | `/anticipos/{id:guid}` | `ven.anticipo.recibir` | LH | = |
| 46 | VEN | RutasDeAnticipos.cs:25 | POST | `/anticipos/{id:guid}/aplicar` | `ven.anticipo.recibir` | Idem SE | = |
| 47 | VEN | RutasDeAnticipos.cs:26 | POST | `/anticipos/{id:guid}/devolver` | `ven.anticipo.recibir` | Idem SE | = |
| 48 | VEN | RutasDeConsumos.cs:21 | GET | `/consumos-por-unidad` | sesión (el caso de uso decide) | - | DIF |
| 49 | VEN | RutasDeCorrecciones.cs:41 | POST | `/documentos/{id:guid}/cancelar` | `ven.venta.cancelar` | Idem SE | = |
| 50 | VEN | RutasDeCorrecciones.cs:42 | POST | `/documentos/{id:guid}/aplicar-saldo-favor` | `ven.venta.crear` | Idem SE | = |
| 51 | VEN | RutasDeCorrecciones.cs:43 | POST | `/devoluciones/calcular` | `ven.devolucion.registrar` | - | = |
| 52 | VEN | RutasDeCorrecciones.cs:44 | POST | `/devoluciones` | `ven.devolucion.registrar` | Idem SE | = |
| 53 | VEN | RutasDeCorrecciones.cs:45 | GET | `/devoluciones` | sesión (el caso de uso decide) | LH | = |
| 54 | VEN | RutasDeCorrecciones.cs:46 | GET | `/devoluciones/{id:guid}` | sesión (el caso de uso decide) | LH | = |
| 55 | VEN | RutasDeCotizaciones.cs:25 | POST | `/cotizaciones` | `ven.cotizacion.crear` | Idem | = |
| 56 | VEN | RutasDeCotizaciones.cs:26 | GET | `/cotizaciones` | `ven.cotizacion.crear` | LH | = |
| 57 | VEN | RutasDeCotizaciones.cs:27 | GET | `/cotizaciones/{id:guid}` | `ven.cotizacion.crear` | LH | = |
| 58 | VEN | RutasDeCotizaciones.cs:28 | GET | `/cotizaciones/{id:guid}/pdf` | `ven.cotizacion.crear` | LH | = |
| 59 | VEN | RutasDeCotizaciones.cs:29 | PUT | `/cotizaciones/{id:guid}` | `ven.cotizacion.crear` | Idem | = |
| 60 | VEN | RutasDeCotizaciones.cs:30 | POST | `/cotizaciones/{id:guid}/convertir` | `ven.venta.crear` | - | = |
| 61 | VEN | RutasDeCotizaciones.cs:31 | POST | `/cotizaciones/{id:guid}/perder` | `ven.cotizacion.crear` | Idem | = |
| 62 | VEN | RutasDeVentas.cs:45 | POST | `/precios/calcular` | sesión (el caso de uso decide) | - | = |
| 63 | VEN | RutasDeVentas.cs:46 | POST | `/documentos` | `ven.venta.crear` | Idem SE | = |
| 64 | VEN | RutasDeVentas.cs:47 | GET | `/documentos` | sesión (el caso de uso decide) | LH | = |
| 65 | VEN | RutasDeVentas.cs:48 | GET | `/documentos/{id:guid}` | sesión (el caso de uso decide) | LH | = |
| 66 | VEN | RutasDeVentas.cs:233 | GET | `/reglas-descuento` | sesión (el caso de uso decide) | - | = |
| 67 | VEN | RutasDeVentas.cs:234 | GET | `/reglas-descuento/{id:guid}` | sesión (el caso de uso decide) | - | = |
| 68 | VEN | RutasDeVentas.cs:235 | POST | `/reglas-descuento` | `cat.precio.administrar` | Idem | DIF |
| 69 | VEN | RutasDeVentas.cs:236 | PUT | `/reglas-descuento/{id:guid}` | `cat.precio.administrar` | Idem | DIF |
| 70 | POS | RutasDeCajas.cs:18 | GET | `/cajas` | sesión (el caso de uso decide) | - | = |
| 71 | POS | RutasDeCajas.cs:19 | GET | `/cajas/{id:guid}` | sesión (el caso de uso decide) | - | = |
| 72 | POS | RutasDeCajas.cs:21 | POST | `/cajas` | sesión (el caso de uso decide) | Idem | = |
| 73 | POS | RutasDeCajas.cs:22 | PUT | `/cajas/{id:guid}` | sesión (el caso de uso decide) | Idem | = |
| 74 | POS | RutasDeCobros.cs:25 | POST | `/ventas` | `pos.cobro.registrar` | Idem SE | = |
| 75 | POS | RutasDeCobros.cs:26 | POST | `/cobros` | `pos.cobro.registrar` | Idem SE | = |
| 76 | POS | RutasDeCobros.cs:27 | GET | `/pagos/{pagoId:guid}` | `pos.cobro.registrar` | LH | = |
| 77 | POS | RutasDeCobros.cs:28 | GET | `/pendientes-cobro` | `pos.cobro.registrar` | - | = |
| 78 | POS | RutasDeCobros.cs:29 | GET | `/comprobantes/{documentoId:guid}` | `pos.cobro.registrar` | LH | = |
| 79 | POS | RutasDeReembolsos.cs:24 | GET | `/reembolsos/pagos-reembolsables` | `pos.cobro.registrar` | - | = |
| 80 | POS | RutasDeReembolsos.cs:25 | POST | `/reembolsos` | `pos.cobro.registrar` | Idem SE | = |
| 81 | POS | RutasDeTurnos.cs:22 | POST | `/turnos` | `pos.turno.abrir` | Idem | = |
| 82 | POS | RutasDeTurnos.cs:23 | GET | `/turnos/actual` | sesión (el caso de uso decide) | - | = |
| 83 | POS | RutasDeTurnos.cs:24 | GET | `/turnos/{id:guid}` | sesión (el caso de uso decide) | LH | = |
| 84 | POS | RutasDeTurnos.cs:26 | GET | `/turnos` | sesión (el caso de uso decide) | LH | = |
| 85 | POS | RutasDeTurnos.cs:27 | POST | `/turnos/{id:guid}/movimientos` | `pos.movimiento.registrar` | Idem | = |
| 86 | POS | RutasDeTurnos.cs:28 | GET | `/turnos/{id:guid}/movimientos` | sesión (el caso de uso decide) | LH | = |
| 87 | POS | RutasDeTurnos.cs:29 | POST | `/turnos/{id:guid}/arqueo` | `pos.corte.realizar` | Idem | = |
| 88 | POS | RutasDeTurnos.cs:30 | POST | `/turnos/{id:guid}/corte` | `pos.corte.realizar` | Idem | = |
| 89 | POS | RutasDeTurnos.cs:31 | POST | `/turnos/{id:guid}/reabrir` | `pos.turno.reabrir` | Idem | = |
| 90 | POS | RutasDeVentasEnEspera.cs:19 | POST | `/ventas-espera` | `ven.venta.crear` | Idem | = |
| 91 | POS | RutasDeVentasEnEspera.cs:20 | GET | `/ventas-espera` | sesión (el caso de uso decide) | - | = |
| 92 | POS | RutasDeVentasEnEspera.cs:21 | GET | `/ventas-espera/{id:guid}` | sesión (el caso de uso decide) | - | = |
| 93 | POS | RutasDeVentasEnEspera.cs:23 | DELETE | `/ventas-espera/{id:guid}` | `ven.venta.crear` | Idem | = |
| 94 | FIN | RutasDeConsultas.cs:19 | GET | `/por-cobrar` | sesión (el caso de uso decide) | LH | = |
| 95 | FIN | RutasDeConsultas.cs:20 | GET | `/por-cobrar/estado-cuenta/{terceroId:guid}` | sesión (el caso de uso decide) | LH | = |
| 96 | FIN | RutasDeConsultas.cs:21 | GET | `/por-cobrar/{id:guid}` | sesión (el caso de uso decide) | LH | = |
| 97 | FIN | RutasDeConsultas.cs:23 | GET | `/abonos` | sesión (el caso de uso decide) | LH | = |
| 98 | FIN | RutasDeConsultas.cs:24 | GET | `/abonos/{id:guid}` | sesión (el caso de uso decide) | LH | = |
| 99 | FIN | RutasDeConsultas.cs:26 | GET | `/saldos-favor` | sesión (el caso de uso decide) | LH | = |
| 100 | FIN | RutasDeCreditos.cs:19 | GET | `/creditos/{terceroId:guid}` | `fin.credito.administrar` | LH | = |
| 101 | FIN | RutasDeCreditos.cs:21 | PUT | `/creditos/{terceroId:guid}` | `fin.credito.administrar` | Idem | = |
| 102 | FIN | RutasDePagosProveedor.cs:24 | POST | `/pagos-proveedor` | `fin.cxp.administrar` | Idem | = |
| 103 | FIN | RutasDePagosProveedor.cs:25 | GET | `/pagos-proveedor` | `fin.cxp.administrar` | - | = |
| 104 | FIN | RutasDePagosProveedor.cs:26 | GET | `/pagos-proveedor/{id:guid}` | `fin.cxp.administrar` | - | = |
| 105 | FIN | RutasDePagosProveedor.cs:28 | POST | `/pagos-proveedor/{id:guid}/revertir` | `fin.cxp.administrar` | Idem | = |
| 106 | FIN | RutasDePorPagar.cs:22 | GET | `/por-pagar` | sesión (el caso de uso decide) | - | = |
| 107 | FIN | RutasDePorPagar.cs:23 | GET | `/por-pagar/{id:guid}` | sesión (el caso de uso decide) | - | = |
| 108 | FIN | RutasDePorPagar.cs:25 | GET | `/por-pagar/estado-cuenta/{proveedorId:guid}` | sesión (el caso de uso decide) | - | = |
| 109 | FIN | RutasDePorPagar.cs:26 | PUT | `/por-pagar/{id:guid}/programacion` | `fin.cxp.administrar` | Idem | = |
| 110 | FIN | RutasDeSaldosFavorProveedor.cs:24 | GET | `/saldos-favor-proveedor` | sesión (el caso de uso decide) | - | = |
| 111 | FIN | RutasDeSaldosFavorProveedor.cs:25 | GET | `/saldos-favor-proveedor/{id:guid}` | sesión (el caso de uso decide) | - | = |
| 112 | FIN | RutasDeSaldosFavorProveedor.cs:27 | POST | `/saldos-favor-proveedor/aplicar` | `fin.cxp.administrar` | Idem | = |
| 113 | FIN | RutasDeSaldosFavorProveedor.cs:28 | POST | `/saldos-favor-proveedor/aplicaciones/{id:guid}/revertir` | `fin.cxp.administrar` | Idem | = |
| 114 | FIN | RutasDeSaldosIniciales.cs:30 | GET | `/saldos-iniciales/plantilla` | `fin.saldo_inicial.cargar` | LH | = |
| 115 | FIN | RutasDeSaldosIniciales.cs:31 | POST | `/saldos-iniciales` | `fin.saldo_inicial.cargar` | Idem | = |
| 116 | FIN | RutasDeSaldosIniciales.cs:32 | GET | `/saldos-iniciales` | `fin.saldo_inicial.cargar` | LH | = |
| 117 | FIN | RutasDeSaldosIniciales.cs:33 | GET | `/saldos-iniciales/{id:guid}` | `fin.saldo_inicial.cargar` | LH | = |
| 118 | FIN | RutasDeSaldosIniciales.cs:35 | POST | `/saldos-iniciales/{id:guid}/revertir` | `fin.saldo_inicial.cargar` | Idem | = |
| 119 | FIN | RutasDeSaldosIniciales.cs:37 | POST | `/saldos-iniciales/partidas/{partidaId:guid}/revertir` | `fin.saldo_inicial.cargar` | Idem | = |
| 120 | INV | RutasDeAlmacenes.cs:25 | GET | `/almacenes` | `inv.existencia.consultar` | LH | = |
| 121 | INV | RutasDeAlmacenes.cs:26 | GET | `/almacenes/{id:guid}` | `inv.existencia.consultar` | LH | = |
| 122 | INV | RutasDeAlmacenes.cs:28 | POST | `/almacenes` | sesión (el caso de uso decide) | Idem | = |
| 123 | INV | RutasDeAlmacenes.cs:29 | PUT | `/almacenes/{id:guid}` | sesión (el caso de uso decide) | Idem | = |
| 124 | INV | RutasDeAlmacenes.cs:31 | GET | `/ubicaciones` | `inv.existencia.consultar` | LH | = |
| 125 | INV | RutasDeAlmacenes.cs:32 | POST | `/ubicaciones` | sesión (el caso de uso decide) | Idem | = |
| 126 | INV | RutasDeAlmacenes.cs:33 | PUT | `/ubicaciones/{id:guid}` | sesión (el caso de uso decide) | Idem | = |
| 127 | INV | RutasDeApertura.cs:22 | POST | `/aperturas` | `inv.movimiento.registrar` | Idem | = |
| 128 | INV | RutasDeApertura.cs:23 | GET | `/aperturas/plantilla` | `inv.movimiento.registrar` | - | = |
| 129 | INV | RutasDeConteosYAjustes.cs:23 | GET | `/conteos` | sesión (el caso de uso decide) | LH | = |
| 130 | INV | RutasDeConteosYAjustes.cs:24 | GET | `/conteos/{id:guid}` | sesión (el caso de uso decide) | LH | = |
| 131 | INV | RutasDeConteosYAjustes.cs:25 | POST | `/conteos` | `inv.conteo.ejecutar` | Idem | = |
| 132 | INV | RutasDeConteosYAjustes.cs:26 | POST | `/conteos/{id:guid}/capturar` | `inv.conteo.ejecutar` | Idem | = |
| 133 | INV | RutasDeConteosYAjustes.cs:27 | POST | `/conteos/{id:guid}/cerrar` | `inv.conteo.ejecutar` | Idem | = |
| 134 | INV | RutasDeConteosYAjustes.cs:28 | POST | `/conteos/{id:guid}/cancelar` | `inv.conteo.ejecutar` | Idem | = |
| 135 | INV | RutasDeConteosYAjustes.cs:29 | POST | `/conteos/{id:guid}/autorizar` | `inv.ajuste.autorizar` | Idem | = |
| 136 | INV | RutasDeConteosYAjustes.cs:31 | GET | `/ajustes` | sesión (el caso de uso decide) | LH | = |
| 137 | INV | RutasDeConteosYAjustes.cs:32 | GET | `/ajustes/{id:guid}` | sesión (el caso de uso decide) | LH | = |
| 138 | INV | RutasDeConteosYAjustes.cs:34 | POST | `/ajustes` | `inv.ajuste.solicitar` | Idem | = |
| 139 | INV | RutasDeConteosYAjustes.cs:35 | POST | `/ajustes/{id:guid}/autorizar` | `inv.ajuste.autorizar` | Idem | = |
| 140 | INV | RutasDeConteosYAjustes.cs:36 | POST | `/ajustes/{id:guid}/rechazar` | `inv.ajuste.autorizar` | Idem | = |
| 141 | INV | RutasDeExistenciaDelPortal.cs:20 | GET | `/existencias` | (portal) | - | DIF |
| 142 | INV | RutasDeExistenciaRed.cs:19 | GET | `/existencia-red` | `inv.existencia.consultar` | - | = |
| 143 | INV | RutasDeExistencias.cs:25 | GET | `/saldos` | `inv.existencia.consultar` | LH | = |
| 144 | INV | RutasDeExistencias.cs:26 | GET | `/movimientos` | `inv.existencia.consultar` | LH | = |
| 145 | INV | RutasDeExistencias.cs:27 | GET | `/movimientos/{id:guid}` | `inv.existencia.consultar` | LH | = |
| 146 | INV | RutasDeExistencias.cs:29 | POST | `/movimientos` | `inv.movimiento.registrar` | Idem | = |
| 147 | INV | RutasDeExistencias.cs:31 | GET | `/reservas` | `inv.existencia.consultar` | LH | = |
| 148 | INV | RutasDeExistencias.cs:32 | GET | `/reservas/{id:guid}` | `inv.existencia.consultar` | LH | = |
| 149 | INV | RutasDeExistencias.cs:34 | POST | `/reservas/{id:guid}/liberar` | `inv.reserva.liberar` | Idem | = |
| 150 | INV | RutasDeExistencias.cs:35 | GET | `/negativos` | `inv.existencia.consultar` | - | = |
| 151 | INV | RutasDeExistencias.cs:36 | GET | `/valuacion` | sesión (el caso de uso decide) | LH | = |
| 152 | INV | RutasDeSolicitudesRed.cs:23 | GET | `/solicitudes-red` | sesión (el caso de uso decide) | - | = |
| 153 | INV | RutasDeSolicitudesRed.cs:24 | POST | `/solicitudes-red` | `inv.traspaso.solicitar` | Idem | = |
| 154 | INV | RutasDeSolicitudesRed.cs:25 | POST | `/solicitudes-red/{id:guid}/cancelar` | `inv.traspaso.solicitar` | Idem | = |
| 155 | INV | RutasDeSolicitudesRed.cs:27 | POST | `/solicitudes-red/{id:guid}/rechazar` | `inv.traspaso.autorizar` | Idem | = |
| 156 | INV | RutasDeSucursalesRed.cs:17 | GET | `/sucursales-red` | sesión (el caso de uso decide) | - | = |
| 157 | INV | RutasDeTraspasosEntrantes.cs:18 | GET | `/traspasos-entrantes` | `inv.traspaso.recibir` | - | = |
| 158 | INV | RutasDeTraspasosEntrantes.cs:19 | GET | `/traspasos-entrantes/{id:guid}` | `inv.traspaso.recibir` | - | = |
| 159 | INV | RutasDeTraspasosEntrantes.cs:21 | POST | `/traspasos-entrantes/{id:guid}/recibir` | `inv.traspaso.recibir` | Idem | = |
| 160 | INV | RutasDeTraspasosYReposicion.cs:23 | GET | `/traspasos` | sesión (el caso de uso decide) | LH | = |
| 161 | INV | RutasDeTraspasosYReposicion.cs:24 | GET | `/traspasos/{id:guid}` | sesión (el caso de uso decide) | LH | = |
| 162 | INV | RutasDeTraspasosYReposicion.cs:26 | POST | `/traspasos` | `inv.traspaso.solicitar` | Idem | = |
| 163 | INV | RutasDeTraspasosYReposicion.cs:27 | POST | `/traspasos/{id:guid}/autorizar` | `inv.traspaso.autorizar` | Idem | = |
| 164 | INV | RutasDeTraspasosYReposicion.cs:29 | POST | `/traspasos/{id:guid}/rechazar` | `inv.traspaso.autorizar` | Idem | = |
| 165 | INV | RutasDeTraspasosYReposicion.cs:31 | POST | `/traspasos/{id:guid}/enviar` | `inv.traspaso.solicitar` | Idem | = |
| 166 | INV | RutasDeTraspasosYReposicion.cs:32 | POST | `/traspasos/{id:guid}/recibir` | `inv.traspaso.recibir` | Idem | = |
| 167 | INV | RutasDeTraspasosYReposicion.cs:33 | POST | `/traspasos/{id:guid}/cerrar` | sesión (el caso de uso decide) | Idem | DIF |
| 168 | INV | RutasDeTraspasosYReposicion.cs:35 | GET | `/productos-almacen` | `inv.movimiento.registrar` | - | = |
| 169 | INV | RutasDeTraspasosYReposicion.cs:36 | PUT | `/productos-almacen` | `inv.movimiento.registrar` | Idem | = |
| 170 | INV | RutasDeTraspasosYReposicion.cs:37 | GET | `/resurtido` | `inv.existencia.consultar` | - | = |
| 171 | INV | RutasDeTraspasosYReposicion.cs:38 | GET | `/sin-movimiento` | `inv.existencia.consultar` | - | = |
| 172 | INV | RutasDeVerificacion.cs:23 | GET | `/verificaciones/ultima` | `inv.existencia.consultar` | - | = |
| 173 | INV | RutasDeVerificacion.cs:25 | POST | `/verificaciones` | `inv.saldo.recalcular` | Idem | = |
| 174 | INV | RutasDeVerificacion.cs:28 | POST | `/verificaciones/recalcular` | `inv.saldo.recalcular` | Idem | = |

## Anexo B: rutas de solo sesión y dónde se exige el permiso

COM: `GET /compras`, `/compras/{id}` (`Compras.cs:87`: `com.compra.registrar` o `com.recepcion.registrar`); `/costos-historial` (`CostosHistorial.cs:27`: `cat.costo.consultar`); `/documentos-proveedor*` y `/recepciones` (`DocumentosProveedor.cs:86`); `/requisiciones*` (`Requisiciones.cs:53`). VEN: `documentos`, `devoluciones`, `precios/calcular`, `consumos-por-unidad`, `reglas-descuento` GET (`RutasDeVentas.cs:260`) como en H-1 a H-4. POS: `cajas` (`Cajas.cs:34,79,149`), `turnos*` (alcance, `AccesoATurnos.cs`), `ventas-espera*` (`VentasEnEspera.cs:32`). FIN: `por-cobrar*` (`Consultas.cs:67-72,100,135,154`), `abonos*`, `saldos-favor` (`Consultas.cs:214,235,263`), `por-pagar*` y `saldos-favor-proveedor*` (`ConsultasPorPagar.cs:32`). INV: `almacenes` y `ubicaciones` POST/PUT (`Almacenes.cs:87,135,246,333`), `conteos*` (`Conteos.cs:77`), `ajustes*` (`Ajustes.cs:57`), `valuacion` (`Consultas.cs:292`), `solicitudes-red` (`SolicitudesRed.cs:54`), `sucursales-red` (`SucursalesRed.cs:19`), `traspasos` GET (`Traspasos.cs:69`) y `traspasos/{id}/cerrar` (`Traspasos.cs:670`). Resultado: las 51 rutas exigen permiso o alcance en el caso de uso o el manejador.

## Autorizaciones registradas (`ExigirAsync`)

Caso de uso con autorización (BR-CORE-004) en: recepciones (`com.recepcion.autorizar`), documentos de proveedor (`com.documento_proveedor.autorizar_diferencia`), órdenes de compra (`com.compra.autorizar`) y corte de caja (`pos.corte.autorizar_diferencia`). Las rutas correspondientes están en el catálogo con la respuesta 428; H-5 anota la parte de permisos.
