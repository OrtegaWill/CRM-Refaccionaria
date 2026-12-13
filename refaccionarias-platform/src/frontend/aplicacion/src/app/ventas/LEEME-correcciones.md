# Cancelar, devolver y reembolsar (IT-042 parte 1)

- Pantallas: `cancelacion-panel.ts`, `devolucion-panel.ts`; se abren desde el detalle de un documento (`documentos.ts`) con `ven.venta.cancelar` y `ven.devolucion.registrar`. Todo detrás de `venPos`.
- Servidor: `DevolucionesServicio` (`@nucleo/ventas`): calcular, registrar, cancelar, `pagos-reembolsables`, `reembolsar`, `consultarPago`.
- La pantalla nunca calcula el importe: lo da `/ven/devoluciones/calcular` y `reembolsable` de cada pago (`reembolsos.ts` solo asigna).
- Respuesta perdida: `OperacionDeDinero` (extiende `nucleo/comun/operacion-con-diario.ts`, la misma base que compras) con el diario propio `ven.diario-de-dinero` (`nucleo/ventas/diario-de-dinero.ts`, solo identificadores). La espera de `pestanaLista()` vive en la base.
- Trampas: `recuperar()` va en `ngOnInit` (el `input` no existe en el constructor); `ui-segmentado` no tiene `deshabilitado`; cotizaciones y saldo a favor son la parte 2.

# Cotizaciones y saldo a favor (IT-042 parte 2)

- Lista y detalle: `cotizaciones.ts` (ruta `/ventas/cotizaciones`, `ven.cotizacion.crear` o `consultar_todas`). Sin `consultar_todas` la lista no manda `creadaPor` (el servidor ya limita) y lo dice. Perder usa los motivos de tipo `perdidaCotizacion`; sin motivos lo dice y no deja enviar.
- Guardar, corregir y convertir se hacen **en el mostrador** (`/venta?cotizacion=<id>` convierte, `?editarCotizacion=<id>` corrige): el ticket vive ahí. `CarritoDeVenta.origen` dice si es conversión o edición; una conversión manda `cotizacionId` y `cotizacionLineaId` al calcular y vender (los precios firmes los calcula el servidor; ninguno de la cotización entra al ticket) y sus líneas no se ajustan a mano. Una edición no se cobra.
- Antes de convertir: `cotizacion-flujo.ts` (`prepararConversion`) lee la cotización, pide la preparación y compara con los precios de hoy; `aviso-conversion.ts` dice vencida, precios cambiados y faltantes y la persona decide. Vencida = estado `vencida`, fecha pasada o 422 `ven.cotizacion.vencida`; solo se ofrece traerla como venta nueva a precios de hoy. «Fecha pasada» se mide con el día de la sucursal (zona de su contexto de sesión, IT-565), no con el del aparato; sin zona no se juzga la fecha aquí y decide el servidor (422).
- Saldo a favor: `saldo-favor-dialogo.ts`, desde «Pendientes de cobro». Lo disponible sale de `/fin/saldos-favor` (`fin.abono.registrar`; sin ese permiso se dice y lo valida el servidor). No pasa por caja ni genera cambio. Respuesta perdida: `EnvioCongelado` repite el mismo envío (misma clave y `aplicacionId`); al reabrir el diálogo se vuelve a leer el documento (versión y saldo vigentes), así que una aplicación hecha se ve y no puede repetirse con la versión vieja. No usa el diario local (no hay consulta de «¿se aplicó?» ni cuerpo recuperable).
- Trampas: `ui-segmentado` admite 2 a 4 opciones (el estado usa `ui-selector`); en pruebas la dirección se fija sobre `ActivatedRoute.snapshot` de `TestBed.inject`, no con un proveedor.

## IT-166: teclas de cotizar y facturar, y reembolso ya consultado (DEC-201)

- `Alt+G` (mostrador) guarda la cotización: se registra solo con permiso de cotizar y hace lo que el botón.
- `Alt+U` factura: lo registra `fiscal/estado-fiscal.ts` mientras su botón está a la vista, con alcance `dialogo` (el botón vive en el diálogo de cobro y en el panel del documento) y solo atiende si ese panel o diálogo es el de arriba. Si el botón llega a una pantalla sin superposición, hay que cambiar el alcance.
- «Ver el reembolso anterior»: tras consultar y cerrar sin imprimir lo cubre `ReembolsosPorVer` (IT-123) con «Ver comprobante de reembolso»; vive en memoria, atado a la sesión: se vacía al cerrarla (bloquear o reautenticarse lo conserva) y se pierde al recargar. Cada componente que lo usa lo declara en `providers`, para que una respuesta tardía de una sesión cerrada no se anote en la siguiente. Los paneles de cancelar y devolver también anotan, si salió dinero de caja, cuando el envío o el reintento responde bien o contesta «ya registrado»; sin respuesta, o con rechazo, no se anota. Se anota al llegar la respuesta aunque el panel ya esté cerrado.

## IT-164: teclas del mostrador y menores de caja

- `F4` consulta precio (`venta-mostrador-precio.ts`): muestra lo que calcula `ven/precios/calcular` para una pieza; no toca el ticket. Las teclas de cotizar y facturar llegaron en IT-166.
- Sin persona en sesión, lo que mueve dinero no sale (`AVISO_SIN_SESION`). En `OperacionConDiario` lo pide cada adaptador con `exigeDiario`; quien agregue una operación de dinero debe declararlo.
- Reabrir turno: ante red, servidor o versión se relee el turno; si ya está abierto con una reapertura más, se da por hecho.

## IT-184: respuesta tardía en el cobro (`cobro.ts`)

- `ControladorDeCobro.descartar()` cambia de vuelta: lo que respondan después el envío, `consultar`, `recuperar`, `consultarSinConfirmar` o la repetición de un anticipo no toca fase, folio, apartados ni diario. La entrada queda a nombre de quien la envió. Mismo patrón que `OperacionConDiario`; `recuperar` además ignora entradas de otra persona.
- Mientras un envío de esta pestaña no responde, un 404 de su documento es «desconocido», aunque lo pregunte otro controlador.
- Cada envío que sale lleva su propio latido, que `descartar()` no detiene y que termina con la respuesta.
- Trampa: quien recorra el diario llamando a `recuperar` en un ciclo debe cortar el ciclo al destruirse la pantalla; el controlador no distingue «pantalla destruida» de «sesión nueva».
