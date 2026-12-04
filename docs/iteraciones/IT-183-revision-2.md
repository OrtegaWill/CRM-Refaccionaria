# IT-183 — Segunda revisión (DEC-170, facturación)

**Revisor:** segunda revisión con Opus, 2026-12-04. Solo lectura del diff `b486f661..e79691f6` (sin compilar ni correr pruebas).

## Veredicto: PASA (con observaciones; A-P3 a decisión del coordinador)

- Exclusividad: PASA. Los 15 archivos del diff están en la reserva de la ficha.
- Doble facturación: PASA. `ExistenteAsync` (`SolicitarComprobante.cs:363-395`): mismo `comprobanteId` u otro, con otro receptor, da 409 `BR-FIS-002` o `ya_registrado`, nunca `yaExistia` ni un segundo comprobante; la llave `ampara_activo` sigue siendo la barrera. Prueba de concurrencia con dos receptores (`FacturarAQuienLaPidePruebas.cs:171`).
- Factura a quien no corresponde: PASA. `ReceptorDelDocumentoAsync` (`SolicitarComprobante.cs:401-416`) acepta otro receptor solo si el cliente de la venta es el público en general. En venta nominal da 422, y el elegido no puede ser el propio público. Se usa igual en `revisar` (`RevisarComprobante.cs:94`), en `POST` (`:174`) y en el sustituto (`SustitutoEnTransaccionAsync`, mismo camino).
- Datos de otro tercero o de otra empresa: PASA. `ITerceros.ObtenerAsync(empresaId, …)` y `fis_receptor` se filtran por `empresa_id`. Un tercero de otra empresa o inexistente da 404 (`FacturarAQuienLaPidePruebas.cs:153-158`). `versionReceptor` se compara contra el elegido (`:189`). `receptor_tercero_id` guarda al elegido (`:291`).
- Global: PASA. `SeleccionDeGlobal.Motivo` excluye por `amparados` (por documento), sin importar el receptor: la venta al público facturada a un tercero no entra a la global.
- Sustitución: PASA. Sin `receptorTerceroId` conserva el receptor del original (`SustituirComprobante.cs:125-127`). Si la lectura fallara, cae al público sin datos y da 422 `BR-FIS-001`, no factura a otro. La nota de crédito toma el receptor del comprobante (`EmisionDeNotasDeCredito.cs:290`), y la prueba lo afirma (`FacturarAQuienLaPidePruebas.cs:276`).
- Observación (no bloquea): el elegido no se valida por `Estado` ni por rol (un tercero inactivo o solo proveedor se acepta). Cumple A-P2 («las mismas validaciones fiscales de hoy»). Si se quiere exigir `activo`, va en la iteración de A-P3.

## A-P3: datos fiscales en el «público en general»

- **Gravedad: media.** No es una regresión de IT-183: ya pasaba antes. Como `PUT /fis/receptores` rechaza el RFC genérico (`Receptores.cs:50`), cualquier dato guardado en el público es por fuerza un RFC ajeno. Desde ese momento, toda factura de una venta al público sin receptor elegido se timbra a ese RFC: es la factura a quien no corresponde. Esto contradice el sentido de BR-FIS-001. Hacen falta el permiso de receptores y un error humano, que la pantalla facilita: sin `ter.tercero.consultar` ofrece capturar los datos del público. No hay doble facturación, pero sí un CFDI a un tercero equivocado, que obliga a cancelar.
- **Recomendación:** una iteración corta (FIS, sin regla nueva).
  1. `PUT /receptores/{id}` responde 422 si `ITerceros` dice `EsPublicoGeneral`.
  2. Como defensa en profundidad, `ReceptorDelDocumentoAsync`/`revisar` tratan al público como «sin datos» aunque tenga una fila en `fis_receptor`.
  3. Se busca, sin borrar, si ya existen filas así.
  4. La prueba `A_P3_…` (`FacturarAQuienLaPidePruebas.cs:282`) se invierte a 422.

  Conviene hacerla antes de encender `fis`.
