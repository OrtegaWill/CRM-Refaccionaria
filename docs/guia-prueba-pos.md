# Guía de prueba: caja (POS) en una PC con Windows

Pasos para probar la caja: turno, cobro, crédito, pendientes, abono, movimientos, arqueo, corte, reapertura, reembolso, comprobante e impresión. Cada paso sale de SPEC-POS-001 (aprobada el 2026-12-02) y de las pantallas de `src/frontend`. Lo que no se encontró en el expediente ni en el código va marcado **sin verificar**: no se da por bueno hasta confirmarlo en pantalla.

Datos: use solo datos de prueba (clientes, productos y claves ficticios). No capture datos reales de clientes, tarjetas ni montos del negocio.

## Antes de empezar

- Sucursal con su servidor encendido y la PC con navegador apuntando a la plataforma. Navegador: **sin verificar** cuál es el recomendado.
- Caja creada en **Cajas** (sección Caja). Clave de prueba `C1`. Campo «PC asignada» opcional. Sin cajas, la pantalla dice «Da de alta la primera caja de la sucursal para poder abrir turnos».
- Un usuario **Cajero** y un **Administrador** (o gerente) para reabrir.
- Formas de pago: las reales del negocio aún no están dadas (SPEC-POS-001, N2). Use las que existan en el catálogo de formas de pago y anote sus nombres. Efectivo y electrónica deben estar marcadas como tales: **sin verificar** cómo se marca cada una en pantalla.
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
- Reparta el total en dos formas: efectivo y una electrónica (tarjeta, transferencia u otra). Cada forma que no es efectivo pide «Folio de aprobación (forma)».
- Resultado esperado: un pago electrónico no puede ser mayor que lo que falta («Un pago con tarjeta, transferencia u otra forma… no puede ser mayor que lo que falta por cobrar.»). Sin folio, aparece «Escribe el folio de aprobación de la terminal.»
- Resultado esperado: el cambio sale solo del efectivo y el electrónico nunca genera cambio.

**4. Venta a crédito** (Venta)
- Sin cliente, «Vender a crédito» está apagado. Con F3 elija un cliente con crédito asignado y pulse **Vender a crédito** (Alt+C).
- Resultado esperado: «Venta a crédito» con folio. No se abre el cobro y no entra dinero a la caja.
- Si el total pasa del crédito disponible, el sistema lo rechaza. El texto exacto **sin verificar**.

**5. Pendientes de cobro** (Caja → Pendientes de cobro)
- Deje una venta sin cobrar (acción «Dejar pendiente» en Venta; texto del botón **sin verificar**) y búsquela por folio o cliente («Folio o cliente»).
- Resultado esperado: aparece en la lista, de la más antigua a la más reciente, con su saldo. Botón **Cobrar «folio»**.
- Si otra caja ya la cobró: «Ese documento ya lo cobró otra caja». Sin documentos: «No hay documentos pendientes de cobro».

**6. Abono a crédito**
- Pantalla existente: **Crédito → Abonos**. Cobrar un abono desde caja (`fin.abono` en POS) **sin verificar** (SPEC-POS-001, T9 y SPEC-FIN-001 §5.1 pendientes).
- Resultado esperado si se prueba: el saldo del cliente baja en el importe abonado. **Sin verificar** en pantalla.

**7. Movimiento de caja** (Mi turno → Registrar movimiento)
- Elija tipo (entrada, salida o retiro), motivo de la lista e importe mayor que cero. Observaciones opcionales.
- Resultado esperado: «Movimiento registrado.» y el movimiento en «Movimientos de caja».
- Una salida o retiro mayor que el efectivo esperado se rechaza sin mostrar cuánto hay. Texto **sin verificar**. Los motivos del negocio **sin verificar** (N7).

**8. Arqueo a ciegas** (Mi turno → Arqueo)
- Declare lo contado por forma de pago. Puede hacerlo varias veces.
- Resultado esperado: el cajero **no** ve el esperado ni lo cobrado por forma. El turno sigue abierto.

**9. Corte** (Mi turno → Cerrar turno (corte))
- Declare por forma de pago y confirme. El corte es obligatorio solo si el turno es de otro cajero (campo «Motivo del corte»).
- Resultado esperado: el turno queda cerrado. Ahora sí se ven el esperado y la diferencia.
- Diferencia distinta de cero: la tolerancia no tiene valor sembrado (N1), así que toda diferencia pide autorización de quien tiene el permiso. Texto y flujo de autorización **sin verificar**.
- Pendientes de cobro del mismo cajero dan una advertencia, no bloquean.
- Si hay un cobro sin confirmar: «Hay un cobro sin confirmar» y no se cierra el turno.

**10. Reapertura** (Caja → Turnos, solo Administrador o gerente)
- En un turno cerrado, pulse **Reabrir turno**, escriba el motivo y confirme.
- Resultado esperado: «Turno reabierto». El corte anterior queda anulado (no se borra); al terminar hay que hacer un corte nuevo. Solo el último turno cerrado de la caja.
- Un cajero sin permiso no ve la acción.

**11. Reembolso** (devolución de una venta, sección «Reembolso en caja»)
- Haga una devolución de una venta cobrada y elija «Reembolso en caja».
- Resultado esperado: el reembolso sale como pago negativo del turno de quien atiende. Un reembolso en efectivo no puede exceder el efectivo esperado. Requiere autorización.
- Detalle del flujo y textos **sin verificar**: el contrato está pendiente en SPEC-VEN-003 §5.1.

**12. Comprobante, 58 y 80 mm** (tras cobrar: Imprimir comprobante; o Reimprimir comprobante)
- Elija «Ancho del papel»: 58 mm o 80 mm.
- Resultado esperado: vista previa con el ancho elegido, folio, líneas, pagos, cambio, cajero y caja. No aparece costo ni margen.
- Reimpresión: lleva marca de copia (texto de la marca **sin verificar**) y queda en bitácora.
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
- **Sin verificar.** No hay integración en el código; el cajón queda fuera hasta conocer el equipo (N13). No se prueba en E1 salvo que el coordinador lo indique.

## Al terminar

- Anote, por paso, «pasa», «falla» o «sin verificar», con el texto exacto de cualquier mensaje.
- Un corte con diferencia, un reembolso o una reapertura quedan en bitácora: revise que aparezcan con el usuario correcto.
