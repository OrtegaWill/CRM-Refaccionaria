# Módulo VEN (ventas) — resumen

SPEC-VEN-001 y SPEC-VEN-002 (cotizaciones, IT-047 parte 1; el PDF, el historial del cliente y el volumen son la parte 2). Prefijo de tablas `ven_`. Proyectos: `Ventas.Contratos`, `Ventas.Dominio`, `Ventas.Aplicacion`, `Ventas.Api`.

## Rutas (`/api/v1/ven`)
- `POST /precios/calcular` (sesión) · `POST /documentos` (`ven.venta.crear`, idempotente) · `GET /documentos`, `GET /documentos/{id}`.
- `GET|POST /reglas-descuento`, `GET|PUT /reglas-descuento/{id}` (descuentos por regla).
- Cotizaciones: `POST|GET /cotizaciones`, `GET|PUT /cotizaciones/{id}` (`ven.cotizacion.crear`; ver todas con `ven.cotizacion.consultar_todas`, una ajena sin él es 404), `POST /cotizaciones/{id}/convertir` (`ven.venta.crear`, preparación sin efecto, sin idempotencia), `POST /cotizaciones/{id}/perder`. Sin `DELETE` (405). La venta de una cotización es `POST /ven/documentos` (o POS) con `cotizacionId` y `cotizacionLineaId` por línea.

## Contratos
- Ofrece: `IConfirmacionVentas` (lo usa POS), `IConsultaDeDocumentos`, `IPagosDeDocumento`, eventos `ven.documento.confirmado` y `.pagado`.
- Usa: `IMovimientosPorDocumento` (INV, salidas), `ICredito` (FIN, opcional), `IFolios`, `IAutorizaciones`, `IParametros`, `IEventos`, `IBitacora`, `IZonaDeLaSucursal`, `ISucursales` y `IUnidades` (PDF).

## Tablas
`ven_documento`, `ven_documento_linea`, `ven_documento_linea_impuesto`, `ven_documento_linea_autorizacion`, `ven_documento_pago_aplicado`, `ven_regla_descuento`; ven/0002: `ven_cotizacion`, `ven_cotizacion_linea`, `ven_cotizacion_linea_impuesto`, `ven_cotizacion_linea_autorizacion`. Las conversiones no tienen tabla: son los `ven_documento` con `origen_tipo = 'ven.cotizacion'` (y `ven_documento_linea.origen_linea_id`). Parámetros: `ven.cotizacion_vigencia_dias` (texto vacío = sin configurar; entero de 1 a 3650) y `ven.cotizacion_publico_general`.

## Orden de bloqueos en la confirmación
**Cotización de origen (`FOR UPDATE`, antes que todo y antes de comprobar si el documento ya existe)** -> autorizaciones -> INV (todas las salidas en una llamada; costo y saldo por identificador) -> FIN (documento por cobrar) -> folio (casi al final) -> `ven_documento` y líneas -> bitácora y eventos.

## Trampas
- `ConfirmarVenta` nunca abre transacción: participa de la de quien recibe la petición (ruta, filtro de idempotencia o caja).
- **Sin SAVEPOINT.** Si otra petición confirmó el mismo `documentoId` mientras esta trabajaba (llave repetida del documento, falla de INV por existencia o falla/`.ya_registrado` de FIN) y el gemelo ya está confirmado, se lanza `OperacionGanadaPorOtraException` (Compartido/Datos). Aborta todo, la bandeja de eventos incluida, y el dueño externo repite con `ReintentoDeOperacion` (tope 3); la comprobación inicial devuelve la misma venta o 409. Sin gemelo confirmado sale el error original. Una llave repetida cualquiera NO se reintenta.
- Quien llame desde otra transacción (caja) debe usar `ReintentoDeOperacion`; si no, la excepción sube sin repetirse.
- Las pruebas de ocultar costo no deben buscar textos cortos como «50» en JSON: caben en un UUID. Usa valores inconfundibles (47.31, 73.17).
- La respuesta sale de lo guardado (`consulta.ConfirmadaAsync`), igual al repetir.

## Cotizaciones (IT-047)
- **Un solo cálculo:** cotizar, convertir (preparar) y confirmar usan `CalcularPrecios.PrepararAsync`. Cotizar lo llama con `paraCotizar` (admite prospecto, no exige almacén ni bloquea por cliente bloqueado). Una línea que viene de una cotización vigente lleva `LineaFirme` (lista, precio de lista, descuento, impuestos copiados): se recalcula con esos datos y sin excepciones; la copia de la línea es la cotizada.
- **Confirmar con `cotizacionId`:** `CotizacionDeOrigen.CargarAsync(bloquear: true)` primero; después la comprobación del documento ya existente (mismo contenido, misma venta; otro, 409), estado (`convertida`/`perdida` 409; `vencida` o fecha pasada 422, aunque la tarea no haya corrido), cliente (omitido o el de la cotización), líneas y cantidades (`cantidad_excede` con lo pendiente). Solo al final, ya guardada la venta y en su misma transacción, suma `cantidad_convertida`, pasa a `convertida` si todo se vendió y publica `ven.cotizacion.convertida` después de `ven.documento.confirmado`.
- **Autorización heredada:** las de la cotización se copian a la línea de venta con `heredada = 1`, sin consumir otra. Solo vale con cliente, precio y descuento cotizados (por construcción: la línea no admite precio ni descuento propio y el cliente debe coincidir). Una línea sin `cotizacionLineaId` es nueva y pide su autorización normal. La huella de la autorización al cotizar usa el documento `ven.cotizacion_linea`, el `cotizacionId` y el cliente (DEC-147).
- **Bloqueos de escritura de cotización:** editar, perder y vencer toman `FOR UPDATE` de la fila y deciden después (estado, conversiones, versión). Editar reemplaza las líneas completas (borra y reinserta).
- **Vencimiento:** `VencerCotizaciones` (tarea `ven.cotizaciones.vencer`, `TareaDeVencimientoDeCotizaciones`, cada 1440 minutos). Corre sin sesión: busca las sucursales con candidatas y vence cada una con su fecha local (`IZonaDeLaSucursal.FechaLocalDeSucursalAsync`), sin margen. La zona es dato de la empresa.
- **PDF** (`GET /cotizaciones/{id}/pdf`, `ven.cotizacion.crear`, misma visibilidad que la consulta): `ImprimirCotizacion` arma `DatosDelPdf` del objeto guardado y `GeneradorDePdfDeCotizacion` (PDFsharp y MigraDoc 6, DEC-154) lo convierte. La tipografía (Liberation Sans, OFL, carpeta `Fuentes/`) va como recurso: sin fuentes del sistema, igual en Windows y Linux. El encabezado del negocio sale de `IEncabezadoDelNegocio` (punto único; hoy `EncabezadoSinConfigurar`, sin nombre ni identificador fiscal: PENDIENTE de conectar a `IDatosDelComprobante` de CORE cuando IT-045 llegue a main). Lo no configurado se omite; el pie queda vacío (duda N6).
- **Historial del cliente:** `HistorialDeCotizaciones` (`ISeccionHistorialTercero`, módulo `ven`, permiso `ven.cotizacion.crear`; solo las propias sin `consultar_todas`; empresa y sucursal de la sesión).
- **Crear:** repetir `cotizacionId` con el mismo contenido (huella) devuelve la misma cotización; con otro, 409 `ven.cotizacion.ya_creada`. Dos a la vez: la perdedora lanza `OperacionGanadaPorOtraException` (sin folio ni autorización consumidos) y su ruta la repite.
- **Trampas:** los motivos de pérdida se validan con `IMotivos.ExisteActivoDeTipoAsync(..., "perdidaCotizacion")`. Un parámetro `entero` de CORE no admite vacío por omisión: la vigencia es `texto`. No buscar números cortos como texto en JSON de respuesta (usar 47.31 de costo en las pruebas).
