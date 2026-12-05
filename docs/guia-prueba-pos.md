# Guía de prueba: caja (POS) en una PC con Windows

Pasos para probar la caja: turno, cobro, crédito, pendientes, abono, movimientos, arqueo, corte, reapertura, reembolso, comprobante, impresión y anticipos. Cada paso sale de SPEC-POS-001 (aprobada el 2026-12-02) y de las pantallas de `src/frontend`. Los textos entre «» que traen archivo entre paréntesis se leyeron en el código del commit `f99e1f3d` (rutas desde `refaccionarias-platform/src/frontend/aplicacion/src/app/`, salvo que digan otra); **leídos, no probados en pantalla**. Lo que depende del equipo o de una decisión del negocio sigue **sin verificar**.

Datos: use solo datos de prueba (clientes, productos y claves ficticios). No capture datos reales de clientes, tarjetas ni montos del negocio.

## Qué versión se necesita (revisado el 2026-12-04)

Paquete a usar: artefacto `paquetes` de la corrida **47478050350** del flujo `instalador` (commit `f99e1f3d`, rama principal; Windows y Linux en verde; **vence el 7 de diciembre de 2026 por la noche**). En GitHub: pestaña **Actions** → corrida → **Artifacts** → `paquetes`. Incluye todo lo anterior y además las correcciones de las pantallas de caja y venta (IT-243 e IT-250), el margen y el costo ocultos en la bitácora y el respaldo previo al reinstalar sobre datos. **No incluye** todavía el límite de espera en cobros ni la pantalla de saldos iniciales: si el servidor se queda sin contestar y la pantalla sigue en «Cobrando…», recárguela y revise Venta o Pendientes antes de volver a cobrar.

**Defecto conocido de este paquete:** la «Fecha:» del comprobante impreso sale en hora UTC (6 horas adelante en el centro de México; desde las 6 p.m. con la fecha del día siguiente). Las pantallas muestran la hora del equipo. Se está corrigiendo; no hace falta anotarlo como hallazgo.

**Otro defecto conocido:** «Revertir abono» no se puede completar desde la pantalla (el servidor rechaza la consulta de los pagos del abono). No lo pruebes en este paquete; se está corrigiendo.

**Banderas en producción** (`entorno.ts`): `anticipos` viene **encendida** desde el pull request 112 (DEC-204). Solo `fis` (facturación) está apagada. La bandera se fija al compilar: un paquete anterior sigue sin anticipos.

**Antes de probar anticipos en una instalación que se actualiza:** agregue `ven.anticipo.autorizar` en **Administración → Roles** a las copias de Administrador, Gerente y Supervisor. Las copias existentes no lo reciben solas.

## Teclas del mostrador (pantalla Venta)

F2 buscar · F3 cliente · F4 consultar precio · F8 en espera · F9 cobrar · Alt+C vender a crédito · Alt+G guardar cotización (con permiso de cotizar) · Alt+U facturar (solo con `fis` encendida y el botón a la vista). Falta probarlas en las cajas reales (DEC-201).

## Antes de empezar

- Sucursal con su servidor encendido y la PC con navegador apuntando a la plataforma. Navegador: Edge o Chrome (`docs/guia-instalacion-windows.md`).
- Caja creada en **Cajas** (sección Caja). Clave de prueba `C1`. Campo «PC asignada» opcional. Sin cajas, la pantalla dice «Da de alta la primera caja de la sucursal para poder abrir turnos».
- Un usuario **Cajero** y un **Administrador** (o gerente) para reabrir.
- Formas de pago: las reales del negocio aún no están dadas (SPEC-POS-001, N2). Use las que existan en el catálogo de formas de pago y anote sus nombres. Se dan de alta en **Administración → Catálogos → Formas de pago**: en «Tipo de forma de pago» elija «Efectivo» o «Electrónico (tarjeta, transferencia)»; la casilla «Pide el folio de aprobación de la terminal» activa el folio (`administracion/catalogos/catalogo-elemento.ts`).
- Equipo: impresora térmica de 58 o 80 mm, lector de códigos y, si lo hay, cajón. Modelos **sin verificar** (N13).

## Pasos

**1. Abrir turno** (Caja → Mi turno, cajero)
- Elija «Caja», escriba «Fondo inicial» (punto decimal, dos decimales; puede ser 0) y pulse **Abrir turno**.
- Resultado esperado: insignia «Turno abierto», la clave y nombre de la caja y el fondo. Mensaje «Elige la caja.» si no eligió una.
- Si no sale: «No tienes permiso para abrir ni cerrar un turno» es permiso del usuario, no un error de la caja.

**2. Venta de mostrador (contado)** (Venta)
- Busque el producto (F2), elija cantidad y pulse **Cobrar** (F9).
- Resultado esperado: se abre «Cobrar» con el total. Escriba el efectivo entregado y pulse Enter.
- Resultado esperado: «Cobro registrado», folio y **Cambio** (solo sale del efectivo). Pulse **Nueva venta**.

**3. Cobro mixto** (Venta, F9)
- Reparta el total en dos formas: efectivo y una electrónica (tarjeta, transferencia u otra). Las formas con la casilla del folio marcada piden «Folio de aprobación (forma)» (`ventas/cobro-dialogo.ts`).
- Resultado esperado: un pago electrónico no puede ser mayor que lo que falta («Un pago con tarjeta, transferencia u otra forma… no puede ser mayor que lo que falta por cobrar.»). Sin folio, aparece «Escribe el folio de aprobación de la terminal.»
- Resultado esperado: el cambio sale solo del efectivo y el electrónico nunca genera cambio.

**4. Venta a crédito** (Venta)
- Sin cliente, «Vender a crédito» está apagado. Con F3 elija un cliente con crédito asignado y pulse **Vender a crédito** (Alt+C).
- Resultado esperado: «Venta a crédito» con folio. No se abre el cobro y no entra dinero a la caja.
- Si el total pasa del crédito disponible no se rechaza de entrada: avisa «El total pasa del crédito disponible: vender a crédito necesita la autorización de otra persona.» (`ventas/venta-mostrador.ts`; el aviso sale si el usuario puede ver la línea de crédito).
- Al pulsar **Vender a crédito** se abre «Se necesita autorización», con la acción «Venta a crédito por encima del crédito disponible» (`autorizacion/presentador.carga.ts`; `src/backend/Modulos/Finanzas/Finanzas.Aplicacion/Credito.cs`). Si no se autoriza: «La venta a crédito se detuvo» y «El importe a crédito excede el disponible o el cliente tiene documentos vencidos. No se registró. Pide la autorización o cobra la venta de contado."

**5. Pendientes de cobro** (Caja → Pendientes de cobro)
- Deje una venta sin cobrar (botón **Dejar pendiente de cobro** en Venta) y búsquela por folio o cliente («Folio o cliente»).
- Resultado esperado: aparece en la lista, de la más antigua a la más reciente, con su saldo. Botón **Cobrar «folio»**.
- Si otra caja ya la cobró: «Ese documento ya lo cobró otra caja». Sin documentos: «No hay documentos pendientes de cobro».

**6. Abono a crédito y reimpresión** (Crédito → Abonos)
- Permisos: `fin.abono.registrar`; registrar, revertir y reimprimir piden además `pos.cobro.registrar`.
- Con turno abierto, pulse **Registrar abono**, capture y pulse **Cobrar abono**; se cobra en el diálogo «Cobrar abono». Resultado esperado: «Abono registrado», folio, importe y una tabla «Documento / Aplicado / Saldo después»; el saldo del cliente baja en lo abonado (`credito/abono-formulario.ts`).
- Reimpresión: en la lista, botón **Reimprimir** del abono. Resultado esperado: se abre «Reimprimir comprobante del abono», con 80 mm por omisión. Toda impresión desde la lista es copia y queda en bitácora.
- Si la impresión falla, el abono sigue registrado.
- En las pantallas de Caja no hay botón para abonar: el abono se cobra desde **Crédito → Abonos** (`credito/abonos.ts`, `ventas/rutas.ts`).

**7. Movimiento de caja** (Mi turno → Registrar movimiento)
- Elija tipo (entrada, salida o retiro; viene en «Retiro»), motivo de la lista e importe mayor que cero. Observaciones opcionales. Pulse **Registrar**.
- Resultado esperado: «Movimiento registrado.» y el movimiento en «Movimientos de caja».
- Una salida o retiro mayor que el efectivo esperado se rechaza sin mostrar cuánto hay: «Esa salida es mayor que el efectivo disponible en la caja.» (`src/frontend/bibliotecas/nucleo/pos/pos.mensajes.ts`). Los motivos del negocio **sin verificar** (N7).

**8. Arqueo a ciegas** (Mi turno → Arqueo)
- Declare lo contado por forma de pago. Puede hacerlo varias veces.
- Resultado esperado: el cajero **no** ve el esperado ni lo cobrado por forma. El turno sigue abierto.

**9. Corte** (Mi turno → Cerrar turno (corte))
- Declare por forma de pago y pulse **Cerrar turno**. Para cortar el turno de otro cajero (Caja → Turnos → **Cerrar turno**) es obligatorio el campo «Motivo del corte (obligatorio)» (`ventas/turnos.ts`, `ventas/turno-dialogos.ts`).
- Resultado esperado: el turno queda cerrado. Ahora sí se ven el esperado y la diferencia.
- Diferencia distinta de cero: la tolerancia no tiene valor sembrado (N1), así que toda diferencia pide autorización, salvo que quien corta tenga `pos.corte.autorizar_diferencia` con límite suficiente (`src/backend/Modulos/Caja/Caja.Aplicacion/Cortes.cs`).
- Un cajero sin ese permiso ve «Se necesita autorización»: «Otra persona debe autorizar esta operación. La solicitud queda en su bandeja; cuando la autorice, vuelve a guardar con los mismos datos y la operación termina.» Pulse **Esperar a otra persona**; el corte muestra «Otra persona debe autorizar este corte. Cuando lo autorice, vuelve a cerrar con los mismos datos.» (`autorizacion/dialogo-autorizacion.ts`, `ventas/turno-dialogos.ts`).
- La otra persona entra en **Administración → Autorizaciones**, abre la solicitud, escribe el motivo y pulsa **Aprobar** (`administracion/autorizaciones/autorizacion-detalle.ts`). El cajero vuelve a pulsar **Cerrar turno** sin cambiar lo declarado.
- Pendientes de cobro del mismo cajero dan una advertencia, no bloquean.
- Si hay un cobro sin confirmar: «Hay un cobro sin confirmar» y no se cierra el turno.

**10. Reapertura** (Caja → Turnos, solo Administrador o gerente)
- En un turno cerrado, pulse **Reabrir**, escriba el motivo y confirme con **Reabrir turno** (`ventas/turnos.ts`).
- Resultado esperado: «Turno reabierto». El corte anterior queda anulado (no se borra); al terminar hay que hacer un corte nuevo. Solo el último turno cerrado de la caja.
- Un cajero sin permiso no ve la acción.

**11. Reembolso** (Ventas → Documentos → abrir la venta → **Devolver**)
- Capture la cantidad y el destino de la pieza, en «Qué se hace con el dinero» elija «Reembolso», escoja el motivo y pulse **Registrar la devolución**. La sección «Reembolso en caja» aparece sola y dice «El dinero se devuelve en la misma forma de pago con la que se cobró.» (`ventas/devolucion-panel.ts`).
- Resultado esperado: el reembolso sale como pago negativo del turno de quien atiende. Un reembolso en efectivo no puede exceder el efectivo esperado: «No hay efectivo suficiente en tu caja para este reembolso. Pide a un supervisor que registre una entrada de caja y repite.» (`src/frontend/bibliotecas/nucleo/ventas/devoluciones.mensajes.ts`).
- Requiere autorización: antes de registrar se lee «Antes de registrar se pedirá» y «Otra persona debe autorizar la devolución de (importe).»; después se abre «Se necesita autorización». Al terminar: «Devolución registrada» (`ventas/devolucion-panel.ts`).
- Después, en el detalle de la venta: **Ver comprobante de reembolso**; si quedó una operación anterior por recuperar, **Ver el reembolso anterior**. Una segunda devolución imprime los reembolsos anteriores sin marca de copia (pendiente conocido).
- Sin espacio en el navegador no se envía el cobro ni la devolución de dinero (el aviso empieza con «No se envió nada:»; `src/frontend/bibliotecas/nucleo/comun/operacion-con-diario.ts`).

**12. Comprobante, 58 y 80 mm** (tras cobrar: Imprimir comprobante; o Reimprimir comprobante)
- «Ancho del papel» viene en **80 mm**; 58 mm queda como opción. Botones **Imprimir** y **Cerrar**.
- Resultado esperado: vista previa con el ancho elegido, folio, líneas, pagos, cambio, cajero y caja. No aparece costo ni margen.
- Reimpresión: lleva la marca «*** COPIA ***» (`ventas/impresion.ts`) y queda en bitácora.
- Si la impresión falla, la venta ya está registrada y no se revierte.

**13. Impresora de tickets**
- La impresión sale por el diálogo de impresión del navegador (marco oculto). Elija la térmica en Windows.
- Resultado esperado: el ticket sale con el ancho de papel elegido, sin márgenes, en letra monoespaciada.
- Impresión directa sin diálogo: **fuera** en E1 (`impresion.ts`).

**14. Lector de códigos**
- Escanee un código en el campo «Buscar producto» de Venta. El lector escribe como teclado y envía Enter.
- Resultado esperado: el producto entra al ticket. Varios códigos seguidos quedan en «Códigos leídos» sin perderse.
- Modelo, modo del lector (teclado) y configuración **sin verificar**.

**15. Cajón de dinero**
- **Sin verificar** (depende del equipo). El programa no manda nada al cajón (`ventas/impresion.ts`): queda fuera hasta conocer el equipo (N13). No se prueba en E1 salvo que el coordinador lo indique.

## Anticipos

**Requiere un paquete construido con la bandera encendida** (ver «Qué versión se necesita»). Si no aparece **Ventas → Anticipos**, revise el paquete y los permisos de la copia de rol.

Permisos: `ven.anticipo.recibir` para ver, recibir, aplicar y solicitar la devolución (roles de origen: Administrador de empresa, Gerente, Supervisor y Cajero). Recibir, devolver en dinero, imprimir y reimprimir piden además `pos.cobro.registrar`. Autorizar una devolución es `ven.anticipo.autorizar` (de origen, Administrador de empresa, Gerente y Supervisor; no puede autorizar quien la solicita, salvo que la empresa lo haya activado). Se necesita un turno abierto para mover dinero y un cliente de prueba identificado.

**A1. Recibir** (Ventas → Anticipos → **Recibir anticipo**)
- **Elegir cliente**, escriba «Importe del anticipo» (mayor que cero, con punto decimal), observaciones opcionales, y **Continuar al cobro**. Cobre en «Cobrar el anticipo».
- Resultado esperado: el anticipo aparece en la lista con folio, cliente, importe, saldo, estado «Vigente» y fecha.
- Sin turno: «No tienes un turno abierto. Ábrelo en Caja.»
- Si queda un anticipo sin confirmar, no deja recibir otro y bloquea el corte. Consulte o repita el mismo envío; no lo capture de nuevo.

**A2. Consultar e historial**
- En la lista, filtre por «Folio» o marque «Solo con saldo». Pulse **Ver**.
- Resultado esperado: cliente, Importe, Aplicado, Devuelto, Saldo y los movimientos (Aplicación, Aplicación revertida, Devolución) con fecha e importe.
- Historial en la ficha del cliente: secciones «Ventas y devoluciones» y «Anticipos», cada una según permiso.

**A3. Comprobante del anticipo**
- Imprima al terminar el cobro; después, **Ver** → **Reimprimir comprobante**.
- Resultado esperado: «COMPROBANTE DE ANTICIPO» con folio, fecha, cliente, cajero y caja del cobro, importe y pagos; 80 mm por omisión. Solo la primera impresión tras registrar no es copia; las demás quedan en bitácora.

**A4. Aplicar al vender**
- En **Venta**, elija el cliente (F3), agregue productos y pulse **Cobrar con anticipo**. El documento queda pendiente y se abre «Anticipos para (folio)».
- Elija «Anticipo», ajuste «Importe a aplicar» y pulse **Aplicar anticipo**. Después **Cobrar (resto)**, o **Dejar pendiente de cobro**. Si no queda nada por cobrar, **Listo**.
- Desde **Caja → Pendientes de cobro**, al pulsar Cobrar se ofrecen primero los anticipos con saldo del cliente.
- Resultado esperado: bajan el saldo del anticipo y lo que falta por cobrar; solo se cobra el resto. No se puede aplicar más que el saldo del anticipo ni que lo que falta.
- Si no se sabe si se aplicó: **Reintentar con los mismos datos** o **Consultar si ya se registró**.

**A5. Devolver** (Ventas → Anticipos → **Ver**, con saldo mayor que cero)
- «Cómo se devuelve»: **En dinero** (solo con `pos.cobro.registrar`) o **A saldo a favor**. Escriba «Importe a devolver», elija «Motivo de la devolución» y, si lo pide, la referencia del reembolso. Pulse **Devolver**.
- Se abre «Se necesita autorización», con la acción «Devolver un anticipo en dinero» o «Devolver un anticipo como saldo a favor», los datos Anticipo, Cliente e Importe, y los campos «Acceso del autorizador», «Contraseña del autorizador» y «Motivo (obligatorio)»; botones **Autorizar**, **Esperar a otra persona** y **Cancelar** (`autorizacion/dialogo-autorizacion.ts`; `src/backend/Modulos/Ventas/Ventas.Aplicacion/Anticipos.cs`). Si no hay motivos dados de alta, la pantalla lo avisa y no deja devolver.
- Resultado esperado: «Devolución registrada» y baja el saldo. Con dinero, **Imprimir comprobante de reembolso**; después, **Reimprimir comprobante de reembolso** (lista todos los reembolsos del anticipo).
- En dinero no se puede devolver más de lo pagado en caja por ese anticipo, ni con un turno de un día anterior.

## Correcciones nuevas de esta versión (probar aparte)

Salen del guion del acta `docs/aceptacion/OLA-POS-2-2026-12-04.md`; la demostración no se ha ejecutado todavía.

- **C1. Foco.** En Venta el cursor ya está en la búsqueda; al quitar una pieza del ticket vuelve ahí.
- **C2. Cantidad mal escrita.** Escriba `2,5` en la cantidad: «Cobrar», F9, pendiente, crédito, cotización y espera se bloquean, y F9 dice por qué.
- **C3. Servidor detenido.** Detenga el servicio de la sucursal: «Cobrar», F9, Pendientes y el diálogo no cobran. Vuelva a encenderlo.
- **C4. Respuesta perdida en Pendientes.** Cobre un documento con la red cortada y cierre el diálogo: la página lo nombra, ofrece repetir, consultar o cancelar, y no deja cobrar otro. Al repetir queda registrado. Imprima dos veces: original y luego copia.
- **C5. Devolución.** Sin los pagos cargados no deja registrar el reembolso; Esc con cantidades capturadas pregunta antes de cerrar.
- **C6. Arqueo.** Esc con datos capturados pregunta antes de cerrar.
- **C7. Corte.** Corte con la red cortada: la pantalla consulta el turno y muestra cómo quedó.
- **Limitación conocida:** tras recargar la pantalla, o entre Venta y Pendientes, una reimpresión puede salir otra vez como original.

## Al terminar

- Anote, por paso, «pasa», «falla» o «sin verificar», con el texto exacto de cualquier mensaje.
- Un corte con diferencia, un reembolso, una reapertura o una reimpresión quedan en bitácora: revise que aparezcan con el usuario correcto.
