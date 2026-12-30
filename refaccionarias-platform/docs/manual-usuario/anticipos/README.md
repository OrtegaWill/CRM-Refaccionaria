# Anticipos

## Para qué sirve

Recibe en caja dinero que un cliente deja por adelantado, lo aplica después a una venta y, si el cliente desiste, se lo devuelve. Un anticipo no es una venta: no descuenta inventario y no tiene folio de venta.

El detalle de cada botón, campo y mensaje está en la [referencia por pantalla](referencia.md).

## Quién lo hace y qué permiso necesita

Los nombres son los que se ven en **Administración**, apartado de roles.

| Para | Permiso |
|---|---|
| Ver, recibir, aplicar y pedir la devolución de anticipos | Recibir, aplicar y solicitar la devolución de anticipos <!-- permiso: ven.anticipo.recibir --> |
| Cobrar el anticipo y devolverlo en dinero | Cobrar documentos, registrar reembolsos y reimprimir comprobantes <!-- permiso: pos.cobro.registrar --> |
| Autorizar la devolución de un anticipo | Autorizar la devolución de un anticipo <!-- permiso: ven.anticipo.autorizar --> |

Quien pide la devolución no puede autorizarla: la autoriza otra persona.

## Antes de empezar

- El cliente debe estar dado de alta. No se reciben anticipos del público en general.
- Para recibir dinero o devolverlo en dinero, tenga su turno de caja abierto y que sea de hoy (`/caja/turno`).
- Para devolver, debe haber motivos del tipo **Devolución de anticipo** en **Administración**, **Catálogos**, **Motivos** (`/administracion/catalogos`).

## Pasos

### Recibir un anticipo de un cliente

1. Elija **Ventas**, abra **Más opciones** y elija **Anticipos** (`/ventas/anticipos`).
2. Oprima **Recibir anticipo**.

   ![Formulario para recibir un anticipo](imagenes/02-anticipo-nuevo.png)

3. Oprima **Elegir cliente** y búsquelo.
4. Escriba el **Importe del anticipo**, con punto decimal, y si quiere **Observaciones**.
5. Oprima **Continuar al cobro**.
6. En **Cobrar el anticipo** escriba cuánto entrega el cliente en cada forma de pago. Si no escribe nada, **Enter** cobra el total en efectivo exacto. Si entrega de más en efectivo, verá el **Cambio**. Con tarjeta o transferencia escriba el folio de aprobación.
7. Oprima el botón de cobro, que dice **Cobrar** (con el importe o el cambio cuando corresponde).
8. En **Cobro registrado** oprima **Imprimir comprobante** y después **Listo**.

### Aplicar el anticipo a una venta

Desde la venta:

1. En **Venta** (`/venta`), capture los productos y elija al cliente.
2. Oprima **con anticipo**, junto a **Cobrar**. La venta queda registrada como pendiente de cobro y se abre **Anticipos para** y el folio.

   ![Cuadro para aplicar el anticipo a la venta](imagenes/03-anticipo-aplicar.png)

3. Elija el **Anticipo**. Se propone en **Importe a aplicar** lo más que se puede; cámbielo si hace falta.
4. Oprima **Aplicar anticipo** (o **Enter**). Verá lo que se aplicó y lo que queda **Por cobrar**.
5. Para cobrar el resto, oprima **Cobrar** con el importe. Si el anticipo cubrió todo, oprima **Listo**. Para dejarlo pendiente, **Dejar pendiente de cobro**.

Desde pendientes: en **Caja**, **Pendientes de cobro** (`/caja/pendientes`), al cobrar un documento de un cliente con anticipos con saldo se abre el mismo cuadro antes del cobro.

Aplicar un anticipo no mueve dinero de la caja.

### Devolver un anticipo

1. En **Anticipos**, oprima **Ver** en el renglón.

   ![Detalle de un anticipo con su saldo](imagenes/04-anticipo-detalle.png)

2. En **Cómo se devuelve** elija **En dinero** o **A saldo a favor**.
3. Escriba el **Importe a devolver**. Puede ser una parte: lo demás sigue como saldo del anticipo.
4. Elija el **Motivo de la devolución** y, si quiere, escriba **Observaciones**.
5. En dinero, revise cuánto sale por cada forma de pago: sale en la misma forma en que se cobró. Si se pide, escriba la **Referencia del reembolso**.
6. Oprima **Devolver**.
7. La persona que autoriza completa **Se necesita autorización** y oprime **Autorizar**.
8. Verá **Devolución registrada**. Si hubo dinero, oprima **Imprimir comprobante de reembolso** y entregue el dinero. Luego **Cerrar**.

Si la venta a la que se aplicó el anticipo se cancela o se devuelve, el importe regresa al saldo del anticipo; no sale dinero por él.

## Si algo sale mal

| Mensaje exacto | Qué significa | Qué hacer |
|---|---|---|
| «Un anticipo es de un cliente identificado, no del público en general.» <!-- error: ven.anticipo.cliente_no_identificado --> | Falta un cliente válido. | Elija un cliente. |
| «El anticipo no tiene tanto saldo.» <!-- error: ven.anticipo.saldo_insuficiente --> | El importe pasa del saldo. | Baje el importe. |
| «El anticipo es de otro origen y no se aplica a este documento.» <!-- error: ven.anticipo.origen_distinto --> | El anticipo está ligado a otro origen. | Aplique otro anticipo. |
| «El importe es mayor que lo que falta por cobrar.» <!-- error: ven.documento.pago_excede_saldo --> | El importe pasa de lo que se debe. | Baje el importe. |
| «No hay un turno abierto. Abra su turno en Caja para cobrar.» <!-- error: BR-POS-001 --> | No hay turno. | Abra su turno en `/caja/turno`. |
| «Su turno es de un día anterior. Haga el corte y abra uno nuevo antes de cobrar.» <!-- error: pos.turno.de_dia_anterior --> | El turno es de otro día. | Haga el corte y abra uno nuevo. |
| «Hay un anticipo sin confirmar. No recibas otro hasta saber si ese quedó registrado.» | Un anticipo anterior quedó sin respuesta. | Consulte o reintente ese primero. |

### Si no llega la respuesta

- Al recibir: **No sabemos si el anticipo quedó registrado**. No vuelva a cobrar: reintente con los mismos datos o consulte.
- Al aplicar: **No sabemos si se aplicó**. Oprima **Reintentar con los mismos datos** o **Consultar si ya se registró**.
- Al devolver: **No sabemos si la devolución quedó registrada**. No la capture de nuevo.

## Relacionado

- [Referencia por pantalla](referencia.md)
- Capítulos de venta de mostrador, de caja y de cancelaciones y devoluciones.
