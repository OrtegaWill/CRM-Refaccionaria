# Hoja de dudas de negocio — Ola V1-b (BORRADOR)

Para el dueño del producto. Cada duda trae opciones y una recomendación. Ninguna está decidida: los
borradores de especificación siguen la recomendación y la marcan con su número (DN-nn). Los valores
concretos (montos, plazos, roles) los da el negocio; aquí no se inventa ninguno.

Las dudas marcadas **(diseño)** cambian contratos o tablas: deben contestarse antes de aprobar la
especificación. Las marcadas **(dato)** solo fijan valores de configuración y pueden llegar después.

## A. Requisición, cotización y orden

**DN-01 (diseño). ¿El negocio va a usar requisiciones y órdenes, o seguirá con la compra directa?**
- A) Solo orden de compra (sin requisición ni cotizaciones).
- B) Requisición, cotizaciones y orden, opcionales cada una; la compra directa de E1 sigue igual.
- C) Todo obligatorio: no hay orden sin requisición ni compra sin orden.
- **Recomendación: B.** UC-COM-03 tiene como flujo alterno «orden directa sin requisición» y SPEC-COM-001
  N1 dejó que el contrato admita los dos modos. Obligar el ciclo completo frena el mostrador.

**DN-02 (diseño + dato). ¿Desde qué monto una orden necesita autorización y quién la da? (BR-COM-004, DP-26)**
- A) Toda orden se autoriza por otra persona.
- B) Monto límite por rol: hasta su límite, quien la confirma no pide autorización; arriba, la autoriza
  alguien con límite suficiente (`com.compra.autorizar`: administrador «A», gerente «L» en `permisos.md`).
- C) Un solo monto por sucursal, igual para todos.
- **Recomendación: B**, que es lo que dice BR-COM-004 («monto del rol»). **Sin límite capturado, toda
  orden pide autorización** (no se inventa un monto). Pendiente del negocio: el límite de cada rol y si
  el comprador tiene alguno.

**DN-03 (diseño). El monto que se compara con el límite, ¿con o sin impuestos?**
- A) Sin impuestos (costo de compra, como la compra de E1).
- B) Con impuestos.
- **Recomendación: A.** Los costos de compra se capturan sin IVA (SPEC-COM-001 N4, aceptada con DEC-133);
  calcular impuestos en COM metería reglas fiscales en un módulo general (regla dura 2).

**DN-04 (diseño). Requisición: ¿quién la pide y necesita aprobarse antes de que la vea el comprador?**
- A) La pide almacenista o gerente; el comprador la atiende o la rechaza con motivo; sin aprobación previa.
- B) Además, el gerente la aprueba antes de que llegue al comprador.
- **Recomendación: A.** FR-COM-006 pide «estado y seguimiento», no aprobación; el control de dinero
  ya está en la orden (BR-COM-004). Actores de FR-COM-006: ACT-07 almacenista y ACT-03 gerente.

**DN-05 (diseño). Cotizaciones de proveedor: ¿obligatorias? ¿cuántas?**
- A) Opcionales, sin mínimo.
- B) Mínimo N cotizaciones arriba de cierto monto.
- **Recomendación: A.** Ninguna fuente pide mínimo. El sistema compara costo y plazo (FR-COM-007) y el
  comprador elige; no elige el sistema.

**DN-06 (dato). ¿Cómo se manda la orden al proveedor?**
- A) Impresa o descargada (PDF del navegador); el envío lo hace la persona.
- B) Correo desde el sistema.
- **Recomendación: A**, igual que las facturas de E1 (DEC-194: el correo queda para después).
  «Enviar» en el sistema solo marca la orden como enviada.

**DN-07 (dato). Motivos de cancelación de orden, de rechazo y cancelación de requisición.**
- **Recomendación:** que los dé el negocio; ninguno se siembra (como SPEC-COM-001 N5).

**DN-08 (diseño). Una orden enviada con piezas que el proveedor ya no surte.**
- A) Se cierra a mano con motivo (como `POST /com/compras/{id}/cerrar` de E1).
- B) Se cierra sola después de N días.
- **Recomendación: A.** Ya existe para la compra; nada en las fuentes habla de vigencia.

## B. Documento del proveedor y cuentas por pagar

**DN-09 (diseño). ¿De dónde nace lo que se debe al proveedor?**
- A) Automático de cada recepción, por lo recibido a costo de compra.
- B) De la factura (o remisión) del proveedor, que el administrativo captura y liga a una o varias recepciones.
- C) De la orden o compra al enviarla, antes de recibir.
- **Recomendación: B.** El proceso fuente es «documento de proveedor → pago programado y aplicado»
  (`procesos-generales.md`, D-01 §7.9) y «factura del proveedor distinta de lo recibido: V1, en cuentas por
  pagar» (`procesos-compras.md` §7). A deja fuera los impuestos y las diferencias de la factura; C crea
  deuda por lo que no ha llegado.

**DN-10 (diseño). Impuestos en lo que se debe.**
- A) Se captura del documento del proveedor: subtotal e impuestos tal como vienen; el sistema no los calcula.
- B) El sistema calcula los impuestos con las tasas del catálogo.
- **Recomendación: A.** El adeudo es lo que dice el documento; el subtotal se compara contra lo recibido.
  Calcularlos sería lógica fiscal en COM o FIN (regla dura 2).

**DN-11 (diseño + dato). Diferencia entre el documento del proveedor y lo recibido.**
- A) Tolerancia cero: toda diferencia del subtotal contra lo recibido pide autorización con motivo.
- B) Tolerancia en importe o porcentaje por sucursal; arriba, autorización.
- C) Se registra la diferencia y no se pide nada.
- **Recomendación: B con valor vacío = 0** (equivale a A hasta que el negocio dé la tolerancia). Es el
  mismo trato que la tolerancia de recepción (SPEC-COM-001 N3). Pendiente: quién autoriza.

**DN-12 (diseño). ¿Una recepción puede repartirse en dos facturas?**
- A) No: una recepción va completa en un solo documento del proveedor; un documento puede juntar varias.
- B) Sí, por línea y cantidad.
- **Recomendación: A** para V1-b. B obliga a llevar lo facturado por línea; puede agregarse después.

**DN-13 (diseño + dato). Plazo de pago (vencimiento).**
La condición del proveedor en TER es texto libre (`condicionesPago`), sin días.
- A) El vencimiento se captura en cada documento del proveedor, tal como lo trae.
- B) Se agrega a las condiciones del proveedor un plazo en días (cambio a TER) y el vencimiento se calcula.
- C) B como valor propuesto, editable en cada documento.
- **Recomendación: A en V1-b** (no toca TER) y C como solicitud de cambio posterior si el negocio la pide.

**DN-14 (diseño). Saldo a favor por devolución a proveedor (FR-FIN-008).**
- A) Nace automático al registrar la devolución, por el importe a costo de compra sin impuestos
  (el `importeAFavor` informativo de E1).
- B) Nace cuando el administrativo captura la nota de crédito del proveedor y la liga a la devolución,
  con subtotal e impuestos como vienen, y la misma tolerancia que DN-11.
- **Recomendación: B.** Mantiene el mismo criterio que la factura (DN-09, DN-10). Pendiente: ¿el saldo a
  favor se aplica a mano al pagar (recomendado) o solo contra la siguiente factura?

**DN-15 (diseño). Devoluciones a proveedor registradas en E1, antes de esta ola.**
- **Recomendación:** no se convierten solas; si el negocio quiere ese saldo, se captura su nota de crédito
  (DN-14 B) o va en la carga inicial (DN-17).

**DN-16 (diseño). Notas de crédito o bonificaciones del proveedor sin devolución física.**
- A) Fuera de V1-b.
- B) Documento del proveedor tipo «nota de crédito» sin devolución, con autorización.
- **Recomendación: A.** No tiene fuente; es una puerta para bajar deuda sin respaldo.

**DN-17 (diseño). Saldos iniciales con proveedores al arrancar.**
- **Recomendación:** carga con plantilla, igual que la cartera de clientes (SPEC-FIN-001 §14, DEC-207),
  en una iteración propia al final de la ola. Sin ella, la deuda vieja no aparece en el sistema.

## C. Pagos a proveedores

**DN-18 (diseño + dato). ¿De dónde sale el dinero de un pago?**
- A) Registro administrativo: fecha, forma, referencia e importe; sin cuenta de tesorería (llega con FR-FIN-009).
- B) Tesorería dentro de V1-b (cuentas de banco y caja general).
- C) Retiro de la caja del turno.
- **Recomendación: A.** El título de la ola no incluye tesorería; C mezcla caja de mostrador con pagos
  administrativos. Pendiente: catálogo de formas de pago a proveedor (por ejemplo transferencia, cheque,
  efectivo); no se siembra ninguna.

**DN-19 (diseño). «Programar» pagos (FR-FIN-008).**
- A) Fecha programada por documento y una lista de vencimientos y programados; no mueve dinero.
- B) Programa de pagos con aprobación propia.
- **Recomendación: A.** Ninguna fuente pide aprobar el programa.

**DN-20 (diseño). ¿Un pago necesita autorización?**
- A) No: basta el permiso `fin.cxp.administrar` (administrador y administrativo en `permisos.md`).
- B) Arriba de un monto, autorización de otra persona.
- **Recomendación: A** para pagar; **la reversa de un pago sí con autorización de otra persona**, como la
  reversa de abono (SPEC-FIN-001). Pago mayor que el saldo: se rechaza (UC-FIN-03).

**DN-21 (diseño). Anticipos a proveedor (pagar antes de tener factura).**
- **Recomendación:** fuera de V1-b; un pago siempre se aplica a documentos.

**DN-22 (diseño). Varias sucursales.**
- **Recomendación:** cada documento y pago es de la sucursal donde se registra; en V1-b solo se pagan
  documentos de la sucursal de la sesión. El pago centralizado y la vista consolidada, después de V1-a.

**DN-23 (dato). Moneda.**
- **Recomendación:** solo MXN, como E1 (DEC-116). Comprar en otra moneda es otra iteración.

## D. Fuera de la ola (confirmar)

**DN-24.** Costos adicionales (fletes) FR-COM-005, compra centralizada FR-COM-011, compra dirigida
FR-COM-013, tesorería y conciliación FR-FIN-009 y 010. **Recomendación:** fuera de V1-b; la centralizada
depende de la bodega central y de V1-a (BR-COM-001), la dirigida del taller.

**DN-25 (dato). Permisos por rol.** Qué roles llevan cada permiso nuevo y con qué límite (lista en los
borradores, §9 de cada uno). **Recomendación:** como en la tabla propuesta; el administrador de empresa
todos; los límites, vacíos hasta que el negocio los dé.

---

## Texto para aceptar (si se aceptan todas las recomendaciones)

> Acepto las recomendaciones de la hoja de dudas de negocio de la ola V1-b (docs/propuestas/v1b/dudas-negocio.md) en los puntos DN-01 a DN-25. Los montos, límites, tolerancias, motivos y formas de pago quedan pendientes como datos del negocio. Regístralo como decisión. No apruebo con esto las especificaciones ni ninguna ola.
