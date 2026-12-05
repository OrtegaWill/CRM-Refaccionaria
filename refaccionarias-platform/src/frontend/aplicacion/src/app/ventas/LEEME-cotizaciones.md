# Cotizaciones en pantalla (SPEC-VEN-002; IT-042, IT-133)

- **Rutas:** la lista y el detalle (`cotizaciones.ts`) y el mostrador (`venta-mostrador.ts`) en modo cotización
  (`/venta?cotizacion=` convierte, `/venta?editarCotizacion=` corrige). Bandera `cotizaciones`.
- **Usa:** `CotizacionesServicio`, `VentasServicio` (calcular) y, para la unidad, `TercerosServicio`
  (`GET /ter/unidades?clienteId&estado=activa` y `GET /ter/unidades/{id}`; permiso `ter.tercero.consultar`).
- **Unidad del cliente** (`unidad-de-cotizacion.ts`, duda T9): opcional y genérica. Al crear viaja solo si se eligió; al
  corregir solo si cambió (`null` la quita). Cambiar de cliente la quita. Un ticket en espera no la conserva.
- **Contexto de la búsqueda** (SPEC-VEN-002 §14.5, IT-208): genérico `{ tipo, id, texto }`; la venta no lo interpreta.
  Llega por `EntradaDeTicket` (`@nucleo/ventas`, en memoria: se borra al salir la sesión o entrar otra persona y el cierre
  de sesión pregunta), que se toma al abrir `/venta` sin `cotizacion`, `editarCotizacion` ni `recuperar` y se conserva si
  no se puede cargar. Viaja solo al crear o corregir la cotización (al corregir, solo si cambió); nunca en `calcular` ni en
  la venta. El que llegó por la entrada se descarta al quitar la última de sus líneas. En espera no se guarda: se confirma.
- **Trampa:** `CapturaServicio` es global; con la entrada llena, otras pantallas que preguntan al salir también preguntan.
