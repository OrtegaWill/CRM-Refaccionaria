# Cotizaciones en pantalla (SPEC-VEN-002; IT-042, IT-133)

- **Rutas:** la lista y el detalle (`cotizaciones.ts`) y el mostrador (`venta-mostrador.ts`) en modo cotización
  (`/venta?cotizacion=` convierte, `/venta?editarCotizacion=` corrige). Bandera `cotizaciones`.
- **Usa:** `CotizacionesServicio`, `VentasServicio` (calcular) y, para la unidad, `TercerosServicio`
  (`GET /ter/unidades?clienteId&estado=activa` y `GET /ter/unidades/{id}`; permiso `ter.tercero.consultar`).
- **Unidad del cliente** (`unidad-de-cotizacion.ts`, duda T9): opcional y genérica. Al crear viaja solo si se eligió; al
  corregir solo si cambió (`null` la quita). Cambiar de cliente la quita. Un ticket en espera no la conserva.
- **Pendiente:** la obligación de BR-AUT-008 (búsqueda por vehículo) no tiene hoy un flujo que lleve el vehículo al
  mostrador.
