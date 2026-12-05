# Auditoría por lectura: devoluciones, saldo a favor y garantías (2026-12-05)

Contra SPEC-VEN-003 §5.1 y las reglas BR, sobre `main`. Solo lectura: no se compiló ni se corrió nada. Rutas bajo `refaccionarias-platform/src/`.

## D-1 (alta, inventario): el destino de la pieza no se compara con el tipo del almacén

- **Dónde:** `backend/Modulos/Ventas/Ventas.Aplicacion/DevolverVenta.cs:500-507`. Del almacén de regreso solo se revisa `Activo`, aunque `AlmacenConsultado` trae `Vendible` (`backend/Modulos/Inventarios/Inventarios.Contratos/Almacenes.cs:4`). `CompensarAsync` tampoco revisa el tipo (`Inventarios.Aplicacion/ContratosEnProceso.cs:135-235`).
- **Especificación:** `vendible` admite un `almacenId` **vendible**; `noVendible` regresa a un almacén de tipo `noVendible` (el indicado, el del parámetro o el único).
- **Escenario:** `POST /ven/devoluciones` con `destino: "noVendible"` y el `almacenId` de un almacén de venta (o `ven.almacen_no_vendible` apuntando a uno). Responde 201, la devolución queda registrada como `noVendible` y la pieza dañada entra a existencia que se puede vender. A la inversa, `destino: "vendible"` con un almacén `noVendible` deja una pieza buena bloqueada para venta y el registro dice `vendible`.
- **Corrección mínima:** en ese mismo punto, leer el almacén de regreso y rechazar con 422 `ven.devolucion.destino_no_valido` (campo `lineas[i].almacenId`) si `Vendible != (destino == Vendible)`.
- **Prueba:** integración en `CorreccionesPruebas`: las dos combinaciones cruzadas, con `almacenId` explícito y con el parámetro mal apuntado, responden 422 en `calcular` y en registrar, sin filas en `ven_devolucion` ni movimientos nuevos. Mutación que debe morir: quitar la comparación.

## D-2 (media, pantalla): no se puede indicar el almacén de regreso

- **Dónde:** `frontend/aplicacion/src/app/ventas/devolucion-panel.ts:572-575` (cálculo) y `:804-808`, en `devolver()` (envío): cada línea lleva solo `lineaId`, `cantidad` y `destino`; el panel no tiene selector de almacén, aunque el tipo admite `almacenId`.
- **Escenario:** a) sucursal sin `ven.almacen_no_vendible` y con dos almacenes no vendibles: elegir «No vendible» da `ven.almacen.no_definido`, que pide indicar uno en la línea, y no hay dónde. b) Se desactivó el almacén de salida: «Regresa a la venta» pide «indica en la línea otro almacén activo» (`ErroresVentas.cs`, `AlmacenDeRegresoInactivo`) y tampoco se puede. En el mostrador solo queda `noReingresa`, que deja el inventario descuadrado, o esperar a quien cambie la configuración.
- **Corrección mínima:** al recibir `ven.almacen.no_definido`, mostrar en la línea señalada un selector con los almacenes activos del tipo que corresponde al destino y mandar `almacenId` en el cálculo y en el envío (con y sin caja). Hacerlo junto con D-1.
- **Prueba:** de componente: el cálculo responde `ven.almacen.no_definido` en `lineas[0]`; aparece el selector; al elegir, las peticiones de cálculo, `registrarDevolucion` y `reembolsar` llevan `almacenId`.

## D-3 (baja, pantalla): a un servicio se le ofrecen destinos que el servidor rechaza

- **Dónde:** `frontend/aplicacion/src/app/ventas/devolucion-panel.ts:672-675`: solo `surtidaPorOrigen` limita las opciones.
- **Especificación:** una línea surtida por origen **o de un concepto sin existencias** solo admite `noReingresa` (el servidor lo aplica en `DevolverVenta.cs:490-493`).
- **Escenario:** devolver un servicio: se ofrecen «Regresa a la venta» y «No vendible»; al elegirlos el cálculo falla con 422 y desaparece el importe de toda la devolución.
- **Corrección mínima:** devolver `SOLO_NO_REINGRESA` también cuando la línea no tiene `almacenId` (revisar que los datos de prueba de líneas con existencias lo traigan).
- **Prueba:** de componente: línea sin `almacenId` ofrece una sola opción; con `almacenId`, las tres.

## Revisado sin defecto demostrable

Tope por cantidad ya devuelta y bloqueo del documento; importes, base e impuestos desde la copia de la línea, con cierre al centavo; reparto saldo pendiente, crédito, caja, saldo a favor y anticipos; reembolso en la forma y orden de cobro y con tope por pago; cancelación con devoluciones previas, plazo y estados; aplicación de saldo a favor (estado, saldo, cliente y repetición).

## Sin cubrir

- **Garantías:** SPEC-VEN-003 no las incluye y no se encontró código de garantías en ventas; las de taller (SPEC-TAL-004) no se auditaron aquí.
- No verificado: que la cantidad devuelta respete la fracción de la unidad (el panel y `DevolverVenta.cs:433` validan cuatro decimales; no se confirmó dónde valida la venta la unidad).
- No se auditaron anticipos ni la reversa de abonos.
