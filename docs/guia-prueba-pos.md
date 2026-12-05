# Guía de prueba: caja (POS) en una PC con Windows

Pasos para probar la caja: turno, cobro, crédito, pendientes, abono, movimientos, arqueo, corte, reapertura, reembolso, comprobante, impresión y anticipos. Cada paso sale de SPEC-POS-001 (aprobada el 2026-12-02) y de las pantallas de `src/frontend`. Los textos entre «» que traen archivo entre paréntesis se leyeron en el código; los pasos 1 a 15 y A1 a A5, en el commit `f99e1f3d`, y lo nuevo de este paquete, en `b72ef2e7` (rutas desde `refaccionarias-platform/src/frontend/aplicacion/src/app/`, salvo que digan otra); **leídos, no probados en pantalla**. Lo que depende del equipo o de una decisión del negocio sigue **sin verificar**.

Datos: use solo datos de prueba (clientes, productos y claves ficticios). No capture datos reales de clientes, tarjetas ni montos del negocio.

## Qué versión se necesita (revisado el 2026-12-05)

Paquete a usar: artefacto `paquetes` de la corrida **47508831639** del flujo `instalador` (commit `b72ef2e7`, rama principal, terminada con éxito; **vence el 8 de diciembre de 2026 a las 4:22 a.m.**, hora del centro de México). En GitHub: pestaña **Actions** → corrida → **Artifacts** → `paquetes`. Al revisar, la corrida de un commit posterior (`c8702452`, corrida 47516494396) seguía en cola: no se usa hasta que termine en verde.

**Incluye, desde `f99e1f3d`:**

| Área | Corrección | Fichas |
|---|---|---|
| Caja y venta | Límite de 30 s y comprobación de si el envío quedó registrado; la hora del comprobante es la del equipo; lo recuperado de un abono o reversa ya no se presenta como venta | IT-267, 273, 278, 284 |
| Fechas | Estado de cuenta, vigencias por día, vigencia de cotización y filtro «hasta» del kárdex | IT-280, 282 |
| Crédito | Reversa de abono desde la pantalla, con límite de espera y avisos; saldos iniciales (pantalla, cartera, abono, reportes); repetir la reversa de una carga se reconoce | IT-263, 277, 281, 283, 285, 288, 290 |
| Compras | Dañadas y último costo; aviso previo de exceso con dañadas; almacén en la autorización de recibir de más | IT-259, 271, 279 |
| Consulta con módulo apagado | Lectura histórica (POS, FIN, CRM, INV, FIS, TER, CAT y otros) | IT-252, 260, 261, 262 |

También entran en ese tramo cambios fuera de esta guía (aviso de certificado por vencer, instalador, volumen de facturación, archivo de entidades de empresa y activación automotriz: IT-268, 270, 286, 287, 257). Las demás fichas entre IT-267 e IT-290 son documentos o pruebas. Detalle de lo revisado y sus condiciones: `docs/aceptacion/OLA-POS-NOCHE-2026-12-05.md`.

**No incluye:**

- **Integrado a la rama principal después de `b72ef2e7`:** búsqueda con Enter en reglas de descuento (IT-291), «En espera» con cantidad mal escrita y versión del abono (IT-294), cliente de una búsqueda vieja y arqueo trabado (IT-296), doble «Agregar» y aviso de compra ya registrada (IT-297), compras en pantalla (IT-299) e instalador y respaldo (IT-300). IT-306 es de la CI.
- **En pull request abierto:** compras en el servidor (IT-298, PR 174), cotización que se da por guardada y estado de cuenta de otro cliente (IT-313, PR 175), recorridos de la CI (IT-316, PR 176), conteo y escáner en inventario (IT-312, PR 177), reportes (IT-308, PR 178), catálogo y terceros (IT-315, PR 179), CRM (IT-310, PR 180) y compatibilidad automotriz (IT-303, PR 181).
- **Con ficha, sin integrar y sin pull request al revisar:** IT-302, 304, 305, 309 y 317 a 321. IT-292 e IT-293 son pendientes anotados, sin integrar.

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
- Para revertir un abono, ver C10.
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

## Correcciones (probar aparte)

C1 a C7 salen del guion del acta `docs/aceptacion/OLA-POS-2-2026-12-04.md` (ver también `OLA-POS-2-demo-2026-12-04.md`). Aquí no se da ninguna por probada en su equipo.

- **C1. Foco.** En Venta el cursor ya está en la búsqueda; al quitar una pieza del ticket vuelve ahí.
- **C2. Cantidad mal escrita.** Escriba `2,5` en la cantidad: «Cobrar», F9, pendiente, crédito y cotización se bloquean, y F9 dice por qué. En este paquete «En espera» todavía se ve habilitado (corregido después, IT-294).
- **C3. Servidor detenido.** Detenga el servicio de la sucursal: «Cobrar», F9, Pendientes y el diálogo no cobran. Vuelva a encenderlo.
- **C4. Respuesta perdida en Pendientes.** Cobre un documento con la red cortada y cierre el diálogo: la página lo nombra, ofrece repetir, consultar o cancelar, y no deja cobrar otro. Al repetir queda registrado. Imprima dos veces: original y luego copia.
- **C5. Devolución.** Sin los pagos cargados no deja registrar el reembolso; Esc con cantidades capturadas pregunta antes de cerrar.
- **C6. Arqueo.** Esc con datos capturados pregunta antes de cerrar.
- **C7. Corte.** Corte con la red cortada: la pantalla consulta el turno y muestra cómo quedó.
- **Limitación conocida:** tras recargar la pantalla, o entre Venta y Pendientes, una reimpresión puede salir otra vez como original.

### Correcciones que entran con `b72ef2e7`

Textos leídos del código de ese commit; use datos ficticios.

- **C8. Hora y fechas.** Cobre e imprima: «Fecha:» coincide con el reloj de la PC, también después de las 6 p.m. En **Crédito → Estado de cuenta** las fechas son las del día del equipo. Cree una regla de descuento (y, si aplica, una condición de cliente) con «hasta» de hoy: hoy debe aplicar todo el día. En el kárdex, el filtro «hasta» de hoy incluye todo el día. Las reglas guardadas antes conservan su hora.
- **C9. Sin respuesta del servidor (caja y venta).** Corte la red justo al cobrar: a los 30 s avisa que no se sabe si quedó registrado; no lo capture de nuevo. Recupere la red y recargue. Resultado esperado en Venta: «El cobro anterior sí quedó registrado (folio …). No se cobró de nuevo.» o «El cobro anterior no quedó registrado. Captura la venta de nuevo.», y una sola venta en Documentos. Repita con un cobro desde Pendientes y con un movimiento de caja.
- **C10. Reversa de abono** (Crédito → Abonos → **Revertir**). Necesita un motivo dado de alta en **Administración → Catálogos → Motivos**; sin él: «Todavía no hay motivos de reversa configurados…». Elija «Motivo de la reversa» y pulse **Revertir abono**; autorice si lo pide. Resultado esperado: «Abono revertido», «Documento reabierto con saldo …» y un solo pago negativo.
- **C11. Reversa sin respuesta.** Corte la red al enviar la reversa: «No sabemos si la reversa quedó registrada». Tras recargar, Abonos avisa «Hay una reversa de abono de la que no se sabe si quedó registrada…»; pulse **Consultar si la reversa quedó registrada** o abra **Revertir** en ese abono. Resultado esperado: dice si quedó; si no, «La reversa anterior no quedó registrada: no se devolvió dinero. Puedes revertir el abono.» Nunca dos reversas.
- **C12. Saldos iniciales** (Crédito → Saldos iniciales; permiso `fin.saldo_inicial.cargar`). Con un archivo ficticio: **Descargar plantilla**, capture «Fecha de corte (AAAA-MM-DD)», elija el .csv, **Simular**, escriba los «Totales de control» y **Aplicar**. Resultado esperado: «Saldos aplicados»; los saldos aparecen en la cartera, marcados «Saldo inicial», y se pueden abonar. Revertir una partida o **Revertir la carga** pide motivo y autorización.
- **C13. Recepción con dañadas** (Compras; solo si lo dañado va a almacén no vendible). Capture buenas más dañadas por encima de lo comprado: aparece «Excede lo comprado en …: pedirá autorización.» En este paquete la pantalla no deja elegir almacén (ver defectos abiertos).

## Defectos abiertos en este paquete

Anote si los ve, pero ya están registrados. Los de `docs/hallazgos/2026-12-05-*.md` salen de lectura de código y no se reprodujeron en ejecución; los de las actas se observaron con datos ficticios.

**Cuidado al probar (dinero o inventario):**

- **Conteo:** con búsqueda o más de 100 líneas, «Autorizar diferencias» puede ajustar líneas no vistas o descartar las de otras páginas (IT-312, abierta). Pruebe solo con conteos chicos y sin búsqueda.
- **Cotización:** si se pierde la respuesta, se cambia el ticket y se guarda otra vez, puede decir «Cotización guardada» sin el cambio y vaciar el ticket; además admite doble envío (IT-313, abierta).
- **Segunda pestaña:** permite registrar otro abono del mismo cliente con el primero sin respuesta, sin aviso en el formulario (visto en vivo; IT-320). En Venta avisa, pero deja cobrar. Use una sola pestaña. Cerrada la pestaña que envió, la otra puede decir hasta 3 minutos que el cobro está en curso allá.
- **Traspaso:** cerrar uno recibido completo falla y se queda en «recibido» (IT-304).
- **Importación de catálogo:** `12,50` se guarda como 1250; importar un código de barras borra los demás del producto (IT-302). Compatibilidad: un paquete puede dejar una aplicación sin motor (IT-303, abierta).

**Pantallas de caja, venta y crédito:**

- Enter en «Buscar cliente» puede elegir un cliente de una búsqueda anterior; un arqueo corregido tras respuesta perdida queda trabado (corregidos después, IT-296).
- Regla de descuento: código y Enter inmediato deja la lista vacía (visto en vivo; corregido después, IT-291).
- Estado de cuenta: al cambiar de cliente puede quedar o llegar el del anterior (IT-313).
- Tras una respuesta de autorización perdida, puede quedar «No hay conexión con el servidor» junto al resultado (visto en vivo).

**Compras:**

- Recepción sin selector de almacén; la corrección muestra la cantidad original sin restar correcciones previas; tras un conflicto de versión, reabrir la corrección repite la versión vieja; «hasta» del historial de costos excluye ese día; doble «Agregar» duplica el producto; «ya estaba registrada» puede no avisar (corregidos después: IT-297 e IT-299).
- Consultar una corrección con respuesta perdida dice «no registrada» aunque se haya guardado: revise las existencias antes de repetirla (IT-298 e IT-299).
- En el servidor (IT-298, abierta): lo dañado no usa el único almacén no vendible; un importe demasiado grande termina en error; el tope al corregir dañadas informa cifras de lo vendible; la bitácora no guarda el cambio de fecha del documento ni de observaciones. No hay pantalla para editar una compra.

**Inventario, catálogo, terceros y reportes:**

- Escáner en conteo pierde una lectura mientras resuelve la anterior; respuesta vieja pisa la búsqueda; doble «Agregar» duplica líneas en ajuste y traspaso; el formulario de mínimos puede borrar lo escrito (IT-312).
- Reservas: reducir hasta lo consumido no publica el evento, y repetir un consumo con otros datos responde éxito sin consumir (IT-304).
- Selector de producto: tras buscar de nuevo se ve vacío pero conserva el anterior; la importación puede quedarse en «Procesando» o mostrar el resultado de otro archivo; condiciones de tercero sin «Reintentar» (IT-315).
- Catálogo y compatibilidad: la búsqueda de mostrador no usa la descripción; con texto y vehículo sin motor no avisa; ofrece sustitutos inactivos; la simulación aprueba filas que al aplicar fallan; dos ediciones pueden formar un ciclo de sustitutos; el historial filtra después de paginar; referencias con ceros (IT-302 e IT-303).
- Reportes y CRM: ordenar y cambiar agrupación o exportar tiene fallas; ordenar por persona o forma de pago no ordena; el total de saldo a favor de toda la empresa se duplica; «sinCosto» cuenta saldos; «sin responsable activo» lista de más (IT-308, 309, 310).
- Pendiente de decisión: la consulta de bitácora no se acota por sucursal (`docs/aceptacion/AUDITORIA-aislamiento-rep-fin-2026-12-05.md`); «moneda en uso» mira todas las empresas de la base (`docs/hallazgos/2026-12-05-aislamiento.md`).

**Instalador (corregidos después, IT-300):** un respaldo previo cortado queda truncado (en Windows, además, el servicio detenido); si la versión restaurada no verifica, el servicio sigue en marcha; el respaldo diario corre con una actualización sin resolver; en Windows, un registro del servicio a medias no se completa al repetir. Si una actualización falla, no capture sobre ese servidor y avise.

**Sin probar en vivo:** impresora real y papel, caducidad real de la clave del servidor (las 24 h solo se simularon) y aprobar desde la bandeja una reversa que quedó en espera (`docs/aceptacion/POS-vivo-pendientes-2026-12-05.md`). Sin el motivo de reversa dado de alta no se puede revertir (dato del negocio).

## Al terminar

- Anote, por paso, «pasa», «falla» o «sin verificar», con el texto exacto de cualquier mensaje.
- Un corte con diferencia, un reembolso, una reapertura o una reimpresión quedan en bitácora: revise que aparezcan con el usuario correcto.

## Cambios posteriores a este paquete

Corte al 2026-12-05, cerca de las 7:30 a.m.: paquete de la corrida **47508831639** (commit `b72ef2e7`) contra la rama principal en `993cdc7e`. Sale del historial de git, los pull requests y las fichas de `docs/iteraciones/`; **no se probó en pantalla**. Para el estado de cada cambio, esta sección sustituye a lo que dicen arriba «No incluye» y «Defectos abiertos». **Nada de lo siguiente viene en el paquete:** al probarlo, los defectos se siguen viendo.

### Ya integrado en la rama principal

| Dónde | Cómo se notará en un paquete que ya lo traiga | Fichas |
|---|---|---|
| Venta | Con la cantidad mal escrita, «En espera» también se bloquea. Si una cotización ya existía con otro contenido, no dice «Cotización guardada»: conserva el ticket y avisa. No deja guardarla dos veces a la vez | IT-294, 313 |
| Cliente, arqueo y crédito | Enter en «Buscar cliente» no elige un resultado viejo; un arqueo corregido tras una respuesta perdida ya no se traba; el estado de cuenta no deja el del cliente anterior | IT-296, 313 |
| Descuentos | Escribir el código y pulsar Enter de inmediato lista la pieza | IT-291 |
| Compras | Doble «Agregar» no duplica; «ya estaba registrada» avisa; correcciones y su historial corregidos; lo dañado usa el único almacén no vendible; un importe demasiado grande se rechaza con aviso; la bitácora guarda fecha del documento y observaciones | IT-297 a 299 |
| Inventario | Autorizar un conteo con búsqueda o muchas líneas ya no toca ni descarta líneas sin querer; el escáner no pierde lecturas; sin líneas duplicadas por doble «Agregar»; mínimos no borra lo escrito; un traspaso recibido completo se puede cerrar; reservas corregidas | IT-304, 312 |
| Catálogo y terceros | El selector de producto muestra lo que tiene elegido; la importación permite consultar el avance y no cambiar de archivo durante el envío; condiciones de tercero ofrece «Reintentar» | IT-315 |
| Compatibilidad automotriz | Un paquete no deja aplicaciones sin motor donde se exige; corregidos el aviso con vehículo sin motor, los sustitutos inactivos y las referencias con ceros | IT-303 |
| Reportes y CRM | Cambiar la agrupación o exportar respeta el orden sin dejar error sin salida; «Sin responsable activo» solo aparece en tareas abiertas | IT-308, 310 |
| Instalador y respaldo | Un respaldo cortado no queda como bueno; si la versión restaurada no responde, el servicio queda detenido; correcciones para repetir tras un fallo | IT-300 |

También se integraron documentos y ajustes de las comprobaciones automáticas, que no cambian lo que se ve al probar.

### Pendiente de integrar (no cuente con ello)

Estar en esta lista no significa que esté terminado ni revisado. No hay fecha comprometida.

**Con pull request abierto:**

| PR | De qué trata | Ficha |
|---|---|---|
| 183 | La consulta tras un envío autorizado sin respuesta puede decir «no registrado» | IT-332 |
| 184 | Recorridos automáticos de venta solo con teclado y de «sin respuesta» | IT-305 |
| 185 | Dos reversas simultáneas de saldos iniciales | IT-293 |

**Con rama `iter/*` sin integrar y sin pull request:**

| Dónde | De qué trata | Fichas |
|---|---|---|
| Caja y venta | Escáner, venta en espera y diálogos del mostrador; recuperar un cobro al cerrar su pestaña sin esperar 3 minutos y sin que dos pestañas lo tomen; aviso en abonos desde otra pestaña; releer la pantalla al cerrar corte, reversa o abono; Enter en el corte; sesión vencida o cerrada con envíos pendientes; texto de cotización ya creada | IT-320, 325, 328, 329, 337, 340, 347, 348 |
| Inventario, compras y precios | Errores sin aviso, Enter, lecturas y diálogos que se cierran a medio envío; cerrar sesión con un cambio masivo sin respuesta | IT-324, 330, 331, 346 |
| Catálogo y compatibilidad | Importación (`12,50`, códigos de barras, simulación, historial); búsqueda por descripción y ciclo de sustitutos; «Aplicar» tras simular en segundo plano; reanudar una versión incompleta | IT-302, 321, 334, 341 |
| Reportes y CRM | Totales y columnas del servidor de reportes; historial del tercero lento con mucho volumen; indicadores con cambio de contraseña pendiente | IT-309, 318, 326 |
| Administración y general | Archivos por empresa o sucursal; pendientes pedidos con cambio de contraseña y ficha de parte que se desplaza de lado; diálogos y listas de CRM, crédito y usuarios; mensajes de error; aviso reintentable cuando dos operaciones chocan | IT-292, 319, 335, 338, 339, 345 |
| Solo pruebas | Criterios de aceptación de la primera entrega | IT-322, 327, 336 |

**Con ficha, sin cambios confirmados en una rama:** IT-317 (diagnóstico de la corrida de volumen; su corrección se sigue en IT-318), IT-342 (convertir cotización con una sola lista de precios; lanzada), IT-343 (precio contra costo sin impuesto), IT-344 (hora de los reportes exportados) e IT-349 (almacén según el destino de la pieza devuelta).
