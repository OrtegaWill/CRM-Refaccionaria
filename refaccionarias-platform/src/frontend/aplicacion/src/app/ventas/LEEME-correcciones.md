# Cancelar, devolver y reembolsar (IT-042 parte 1)

- Pantallas: `cancelacion-panel.ts`, `devolucion-panel.ts`; se abren desde el detalle de un documento (`documentos.ts`) con `ven.venta.cancelar` y `ven.devolucion.registrar`. Todo detrás de `venPos`.
- Servidor: `DevolucionesServicio` (`@nucleo/ventas`): calcular, registrar, cancelar, `pagos-reembolsables`, `reembolsar`, `consultarPago`.
- La pantalla nunca calcula el importe: lo da `/ven/devoluciones/calcular` y `reembolsable` de cada pago (`reembolsos.ts` solo asigna).
- Respuesta perdida: `OperacionDeDinero` (extiende `nucleo/comun/operacion-con-diario.ts`, la misma base que compras) con el diario propio `ven.diario-de-dinero` (`nucleo/ventas/diario-de-dinero.ts`, solo identificadores). La espera de `pestanaLista()` vive en la base.
- Trampas: `recuperar()` va en `ngOnInit` (el `input` no existe en el constructor); `ui-segmentado` no tiene `deshabilitado`; cotizaciones y saldo a favor son la parte 2.

# Cotizaciones y saldo a favor (IT-042 parte 2)

- Lista y detalle: `cotizaciones.ts` (ruta `/ventas/cotizaciones`, `ven.cotizacion.crear` o `consultar_todas`). Sin `consultar_todas` la lista no manda `creadaPor` (el servidor ya limita) y lo dice. Perder usa los motivos de tipo `perdidaCotizacion`; sin motivos lo dice y no deja enviar.
- Guardar, corregir y convertir se hacen **en el mostrador** (`/venta?cotizacion=<id>` convierte, `?editarCotizacion=<id>` corrige): el ticket vive ahí. `CarritoDeVenta.origen` dice si es conversión o edición; una conversión manda `cotizacionId` y `cotizacionLineaId` al calcular y vender (los precios firmes los calcula el servidor; ninguno de la cotización entra al ticket) y sus líneas no se ajustan a mano. Una edición no se cobra.
- Antes de convertir: `cotizacion-flujo.ts` (`prepararConversion`) lee la cotización, pide la preparación y compara con los precios de hoy; `aviso-conversion.ts` dice vencida, precios cambiados y faltantes y la persona decide. Vencida = estado `vencida`, fecha pasada o 422 `ven.cotizacion.vencida`; solo se ofrece traerla como venta nueva a precios de hoy.
- Saldo a favor: `saldo-favor-dialogo.ts`, desde «Pendientes de cobro». Lo disponible sale de `/fin/saldos-favor` (`fin.abono.registrar`; sin ese permiso se dice y lo valida el servidor). No pasa por caja ni genera cambio. Respuesta perdida: `EnvioCongelado` repite el mismo envío (misma clave y `aplicacionId`); al reabrir el diálogo se vuelve a leer el documento (versión y saldo vigentes), así que una aplicación hecha se ve y no puede repetirse con la versión vieja. No usa el diario local (no hay consulta de «¿se aplicó?» ni cuerpo recuperable).
- Trampas: `ui-segmentado` admite 2 a 4 opciones (el estado usa `ui-selector`); en pruebas la dirección se fija sobre `ActivatedRoute.snapshot` de `TestBed.inject`, no con un proveedor.
