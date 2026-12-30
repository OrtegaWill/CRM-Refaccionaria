# Facturación

## Para qué sirve

Factura las ventas de mostrador, junta las que nadie pidió en la factura global, da seguimiento a la cola de timbrado y cancela o sustituye comprobantes. Vender no depende de facturar: si falta algo, la venta sigue y la factura se atiende después.

La facturación aparece en los menús solo cuando está habilitada en su instalación. El detalle de cada botón, campo y mensaje está en la [referencia por pantalla](referencia.md).

## Quién lo hace y qué permiso necesita

Los nombres son los que se ven en **Administración**, apartado de roles.

| Para | Permiso |
|---|---|
| Facturar ventas y capturar datos fiscales del cliente | Facturar una venta y capturar los datos fiscales del receptor <!-- permiso: fis.factura.emitir --> |
| Ver y descargar comprobantes, y la cola | Consultar y descargar comprobantes fiscales <!-- permiso: fis.comprobante.consultar --> |
| Cancelar o sustituir | Cancelar o sustituir una factura, hasta el límite por importe del rol <!-- permiso: fis.factura.cancelar --> |
| Emitir la factura global | Emitir la factura global del periodo <!-- permiso: fis.global.emitir --> |
| Configurar emisor, certificado y proveedor | Administrar el emisor, el certificado de sello y las credenciales del proveedor <!-- permiso: fis.emisor.administrar --> |
| Configurar claves y correspondencias | Administrar las claves del SAT por concepto y categoría y las correspondencias de unidades, impuestos y formas de pago <!-- permiso: fis.clave.administrar --> |

## Antes de empezar

- La configuración fiscal debe estar completa (`/administracion/fiscal`).
- Para facturar a un cliente necesita sus datos fiscales, tomados de su constancia de situación fiscal: RFC, nombre o razón social, régimen fiscal y código postal.
- La venta debe estar confirmada, no devuelta por completo, y cobrada (o vendida a crédito, si su negocio factura ventas a crédito).

## Pasos

### Facturar una venta a un cliente

1. Después de cobrar, o al abrir la venta, oprima **Facturar** (**Alt+U**).

   ![Cuadro para facturar una venta](imagenes/01-facturar-venta.png)

2. Revise **Venta**, **Total de la venta** y los datos fiscales del cliente. Si faltan, oprima **Capturar datos fiscales**, llene el formulario y oprima **Guardar datos fiscales**.

   ![Datos fiscales del cliente](imagenes/02-datos-del-cliente.png)

3. Si la venta fue a público en general y alguien pide factura, busque en **Buscar a quien pide la factura** y oprima **Elegir**.
4. Revise la vista previa con los conceptos y el total.
5. Elija el **Uso del CFDI** y, si se pide, la forma de pago.
6. Oprima **Facturar**.
7. Verá el comprobante. Puede aparecer **En cola**: se timbra solo y usted puede seguir vendiendo. Cuando tenga folio fiscal, podrá **Descargar XML** y **Descargar PDF**.

   ![Comprobante emitido](imagenes/03-factura-emitida.png)

### Venta sin datos fiscales

No tiene que hacer nada: oprima **Irá a la global**. La venta se incluye en la factura global del periodo.

### Factura consolidada: varias ventas de un cliente en una factura

1. Entre en **Ventas**, **Más opciones**, **Factura consolidada** (`/ventas/factura-consolidada`).
2. Busque y elija al cliente.
3. Escriba **Desde** y **Hasta** y oprima **Consultar**.
4. Marque las ventas que van en la factura, hasta 100.
5. Elija el **Uso del CFDI** y oprima **Emitir factura consolidada**; confirme con **Emitir**.

### Emitir la factura global

1. Entre en **Administración**, **Factura global** (`/administracion/factura-global`).

   ![Propuesta de la factura global](imagenes/04-factura-global.png)

2. Escriba **Desde** y **Hasta**, o use el periodo pendiente que propone el aviso, y oprima **Ver propuesta**.
3. Revise **Ventas que entran**, **Total**, **Comprobantes** y las ventas excluidas con su motivo.
4. Con el periodo ya terminado, oprima **Emitir factura global**. Las partes quedan en cola y se timbran solas.

### Atender la cola y los pendientes

1. Entre en **Administración**, **Cola y pendientes** (`/administracion/cola-fiscal`).

   ![Cola de timbrado](imagenes/05-cola-y-pendientes.png)

2. Lea los avisos de arriba y la columna **Por qué** de cada renglón.
3. Si ve **La cola está detenida**, corrija la causa indicada y oprima **Reanudar**.
4. Oprima **Ver** en un comprobante que requiere atención y use la opción que aparezca: **Verificar con el proveedor**, **Resolver a mano** o **Descartar de la cola**.
5. En **Ventas sin comprobante**, escriba el periodo, oprima **Buscar ventas** y use **Facturar** en las que lo necesiten.

### Cancelar o sustituir una factura

Cancelar la factura no cancela la venta. Una venta con factura vigente no se puede cancelar.

1. En **Ventas**, **Facturas** (`/ventas/facturas`), oprima **Ver**.
2. Para anular, oprima **Cancelar comprobante**; para corregir datos, **Corregir y sustituir**.

   ![Cancelar o sustituir un comprobante](imagenes/06-cancelar-sustituir.png)

3. Al cancelar, elija el motivo, escriba **Por qué se cancela** y oprima **Pedir la cancelación**. Al sustituir, revise receptor y **Uso del CFDI**, escriba **Qué se corrige** y oprima **Sustituir**.
4. Si el importe pasa del límite de su rol, se pide autorización: la da otra persona con permiso.
5. La factura sigue vigente ante el SAT hasta que se confirme la cancelación.

Un comprobante que ampara varias ventas no se sustituye: cancélelo y vuelva a facturar.

### Configurar los datos fiscales de la sucursal

1. Entre en **Administración**, **Configuración fiscal** (`/administracion/fiscal`).

   ![Configuración fiscal](imagenes/07-configuracion-fiscal.png)

2. En **Emisor**, capture RFC, nombre, régimen y ambiente (el que le indique quien administra la instalación), y oprima **Guardar emisor**. Capture el código postal y la zona horaria y oprima **Guardar lugar de expedición**.
3. En **Certificados**, oprima **Cargar certificado**, elija los archivos `.cer` y `.key`, escriba la contraseña, confirme que es un certificado de sello y oprima **Cargar certificado**.
4. En **Proveedor de timbrado**, escriba la llave que le entregó el proveedor, oprima **Guardar llave** y después **Probar**.
5. En **Claves**, **Unidades**, **Impuestos** y **Formas de pago**, asigne las equivalencias del SAT con su contador.
6. Cuando aparezca «La configuración está completa.», ya puede facturar.

## Si algo sale mal

| Mensaje exacto | Qué significa | Qué hacer |
|---|---|---|
| «El cliente no tiene datos fiscales válidos. La venta no se bloquea: irá a la factura global (BR-FIS-001).» <!-- error: BR-FIS-001 --> | Faltan datos o no son válidos. | Capture los datos del cliente o deje la venta para la global. |
| «Esta venta ya está amparada por otro comprobante: se factura una sola vez (BR-FIS-002).» <!-- error: BR-FIS-002 --> | La venta ya se facturó. | Abra el comprobante existente. |
| «La venta está cancelada: no se puede facturar.» <!-- error: fis.documento.cancelado --> | No se factura una venta cancelada. | Verifique la venta. |
| «La venta aún no está cobrada por completo: primero se cobra.» <!-- error: fis.documento.pendiente_de_cobro --> | Falta cobrar. | Cobre y después facture. |
| «Faltan claves del SAT validadas y vigentes. La venta no se detiene (BR-FIS-005).» <!-- error: BR-FIS-005 --> | Falta una clave. | Avise a quien administra las claves. |
| «No hay certificado de sello disponible o falta la llave maestra de la instalación. Se puede vender, pero no facturar.» <!-- error: fis.certificado.no_disponible --> | No hay certificado activo. | Avise al administrador. |
| «No está definida la periodicidad de la factura global: no se emite hasta que el contador la confirme.» <!-- error: fis.global.sin_periodicidad --> | Falta un dato del negocio. | Consulte a su contador. |
| «El periodo aún no termina: la global se emite con el periodo cerrado.» <!-- error: fis.global.periodo_abierto --> | El periodo sigue abierto. | Emita al terminar el periodo. |

### Si no llega la respuesta

Cuando vea **No llegó la respuesta**, no cambie los datos ni vuelva a capturar: oprima **Repetir el mismo envío** o **Consultar si quedó registrada**. No se factura dos veces.

## Relacionado

- [Referencia por pantalla](referencia.md)
- Capítulos de venta de mostrador, cancelaciones y devoluciones, y administración.
