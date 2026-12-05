# Auditoría por lectura: anticipos y reversa de abonos (FIN, POS, VEN) — 2026-12-05

Sobre `main`, sin compilar ni correr pruebas. Cifras ficticias. No repite `docs/hallazgos/`.
Rutas relativas a `refaccionarias-platform/src/backend/Modulos/`.

## A1 (alta, dinero): revertir un abono revive la deuda de mercancía ya devuelta y deja vivo el saldo a favor

**Dónde**
- `Ventas/Ventas.Aplicacion/DevolverVenta.cs:554-560`: en venta a crédito, lo devuelto que excede el adeudo (`porAbonos`) se suma a `reparto.Caja`.
- `Ventas/Ventas.Aplicacion/DevolverVenta.cs:232-258`: FIN solo reduce `reparto.Credito`; el excedente se registra como saldo a favor con origen = la devolución. En el libro de FIN no queda ninguna fila por ese excedente ni liga con el documento por cobrar.
- `Finanzas/Finanzas.Aplicacion/Abonos.cs` (`RevertirAsync`: cálculo de `vigentes` y `porCancelacion`, y ciclo que inserta las reversas): reabre toda aplicación vigente. Solo retira saldo a favor del excedente del propio abono y el de una **cancelación** (origen `fin.documento_cobrar`); el de una **devolución** no se mira.
- `Caja/Caja.Aplicacion/Reembolsos.cs` (rama `esAbono`): entrega el dinero sin consultar devoluciones.

**Escenario**
1. Venta a crédito de 500.00; abono de 500.00 en caja. Saldo del documento: 0.
2. Devolución total con resolución saldo a favor: `reparto.Credito` = 0, `porAbonos` = 500. Nace saldo a favor de 500.00.
3. Reversa del abono (autorizada): salen 500.00 de caja y el documento vuelve a deber 500.00.

Resultado: el cliente debe 500.00 por mercancía que ya regresó (puede vencer y bloquearle el crédito) y además conserva 500.00 de saldo a favor. La venta ya está devuelta por completo, así que ninguna devolución puede bajar esa deuda. Si el saldo a favor ya se gastó, la reversa tampoco se rechaza, a diferencia del caso de cancelación (`fin.abono` con saldo a favor usado). Parcial: venta 500, abono 300, devolución 500 → 200 bajan deuda y 300 van a favor; revertir el abono revive 300.

Reglas: BR-FIN-003 y BR-FIN-004; BR-VEN-010/013; SPEC-FIN-001 §5.1 («Reversa de un abono») describe el retiro de saldo a favor para el excedente y la cancelación, y no dice qué pasa tras una devolución.

**Corrección mínima** (confirmar la regla con el coordinador)
- Rechazar la reversa, antes de pedir autorización y de escribir, si algún documento del abono tiene devolución cuyo excedente salió como saldo a favor. Para que FIN lo sepa sin leer tablas de VEN, VEN debe declararle ese excedente en la misma transacción de la devolución (método nuevo en `ICredito` que guarde documento por cobrar, devolución e importe).
- Alternativa más completa: en la reversa, retirar ese saldo a favor (si no se ha usado; si no, rechazar) y asentar una fila `devolucion` por el mismo importe sobre el documento reabierto, de modo que no reviva deuda por lo devuelto. En ese caso hay que decidir cuánto efectivo se entrega: la reversa hoy es total.

**Prueba que debe morir hoy** (integración, `Pruebas/Integracion/Finanzas/AbonosPruebas.cs`)
Venta a crédito 500 → abono 500 → devolución total a saldo a favor → `POST /pos/reembolsos` `tipo: "abono"` con autorización. Exigir: o se rechaza sin pagos negativos ni cambios, o el documento queda con saldo 0 y el saldo a favor de la devolución con saldo 0. Nunca deuda 500 junto con favor 500. Segundo caso: igual, con el saldo a favor ya aplicado a otra venta → rechazo.

## Revisado sin defecto demostrable
- Anticipos, alta y devolución (`Ventas/Ventas.Aplicacion/Anticipos.cs`, `Caja/Caja.Aplicacion/Anticipos.cs`, `Reembolsos.cs`): turno antes que anticipo, fila `FOR UPDATE` con transacción `ReadCommitted` (`Compartido/Datos/ConexionOperacion.cs:109`), tope por saldo y por pago, identificadores únicos, versión, dos decimales.
- Aplicación y regreso de anticipos: documento y anticipo bloqueados; no pasa del saldo de ninguno; el regreso cuadra contra lo vivo o lanza.
- Reembolso con turno de la venta cerrado: sale del turno abierto de quien atiende; el efectivo se topa con ese turno.
- Abono: sin documentos repetidos, tope por saldo con línea y documentos bloqueados; reversa repetida no entrega dinero dos veces.

No se releyeron completos `CancelarVenta.cs` ni las pantallas.
