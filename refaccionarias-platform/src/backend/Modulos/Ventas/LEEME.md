# Módulo VEN (ventas) — resumen

SPEC-VEN-001. Prefijo de tablas `ven_`. Proyectos: `Ventas.Contratos`, `Ventas.Dominio`, `Ventas.Aplicacion`, `Ventas.Api`.

## Rutas (`/api/v1/ven`)
- `POST /precios/calcular` (sesión) · `POST /documentos` (`ven.venta.crear`, idempotente) · `GET /documentos`, `GET /documentos/{id}`.
- `GET|POST /reglas-descuento`, `GET|PUT /reglas-descuento/{id}` (descuentos por regla).

## Contratos
- Ofrece: `IConfirmacionVentas` (lo usa POS), `IConsultaDeDocumentos`, `IPagosDeDocumento`, eventos `ven.documento.confirmado` y `.pagado`.
- Usa: `IMovimientosPorDocumento` (INV, salidas), `ICredito` (FIN, opcional), `IFolios`, `IAutorizaciones`, `IParametros`, `IEventos`, `IBitacora`, `IZonaDeLaSucursal`.

## Tablas
`ven_documento`, `ven_documento_linea`, `ven_documento_linea_impuesto`, `ven_documento_linea_autorizacion`, `ven_documento_pago_aplicado`, `ven_regla_descuento`.

## Orden de bloqueos en la confirmación
Autorizaciones -> INV (todas las salidas en una llamada; costo y saldo por identificador) -> FIN (documento por cobrar) -> folio (casi al final) -> `ven_documento` y líneas -> bitácora y eventos.

## Trampas
- `ConfirmarVenta` nunca abre transacción: participa de la de quien recibe la petición (ruta, filtro de idempotencia o caja).
- **Sin SAVEPOINT.** Si otra petición confirmó el mismo `documentoId` mientras esta trabajaba (llave repetida del documento, falla de INV por existencia o falla/`.ya_registrado` de FIN) y el gemelo ya está confirmado, se lanza `OperacionGanadaPorOtraException` (Compartido/Datos). Aborta todo, la bandeja de eventos incluida, y el dueño externo repite con `ReintentoDeOperacion` (tope 3); la comprobación inicial devuelve la misma venta o 409. Sin gemelo confirmado sale el error original. Una llave repetida cualquiera NO se reintenta.
- Quien llame desde otra transacción (caja) debe usar `ReintentoDeOperacion`; si no, la excepción sube sin repetirse.
- Las pruebas de ocultar costo no deben buscar textos cortos como «50» en JSON: caben en un UUID. Usa valores inconfundibles (47.31, 73.17).
- La respuesta sale de lo guardado (`consulta.ConfirmadaAsync`), igual al repetir.
