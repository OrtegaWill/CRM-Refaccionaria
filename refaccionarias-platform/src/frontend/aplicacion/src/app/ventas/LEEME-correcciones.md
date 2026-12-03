# Cancelar, devolver y reembolsar (IT-042 parte 1)

- Pantallas: `cancelacion-panel.ts`, `devolucion-panel.ts`; se abren desde el detalle de un documento (`documentos.ts`) con `ven.venta.cancelar` y `ven.devolucion.registrar`. Todo detrás de `venPos`.
- Servidor: `DevolucionesServicio` (`@nucleo/ventas`): calcular, registrar, cancelar, `pagos-reembolsables`, `reembolsar`, `consultarPago`.
- La pantalla nunca calcula el importe: lo da `/ven/devoluciones/calcular` y `reembolsable` de cada pago (`reembolsos.ts` solo asigna).
- Respuesta perdida: `OperacionDeDinero` (extiende `nucleo/comun/operacion-con-diario.ts`, la misma base que compras) con el diario propio `ven.diario-de-dinero` (`nucleo/ventas/diario-de-dinero.ts`, solo identificadores). La espera de `pestanaLista()` vive en la base.
- Trampas: `recuperar()` va en `ngOnInit` (el `input` no existe en el constructor); `ui-segmentado` no tiene `deshabilitado`; cotizaciones y saldo a favor son la parte 2.
