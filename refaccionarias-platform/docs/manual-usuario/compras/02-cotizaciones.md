# Pedir y comparar cotizaciones

## Para qué sirve

Aquí se capturan los precios que le da cada proveedor y se comparan. La pantalla no envía solicitudes al proveedor ni elige por usted.

## Quién lo hace y qué permiso necesita

Normalmente lo hace quien compra. Necesita los dos permisos siguientes:

- «Registrar y consultar compras y productos por proveedor». <!-- permiso: com.compra.registrar -->
- «Consultar y escribir el costo de referencia y consultar el margen mínimo». <!-- permiso: cat.costo.consultar -->

## Antes de empezar

- Tenga a la mano los precios que le dio el proveedor.
- Si la cotización responde a una requisición, esa requisición debe estar registrada.

## Pasos

### Registrar una cotización

1. Abra **Cotizaciones de proveedor** (`/compras/cotizaciones`) y pulse **Registrar cotización**.
2. Elija el **Proveedor**. Si la cotización responde a una requisición, elíjala en **Requisición (opcional)**.
3. Capture, si quiere, **Referencia del proveedor (opcional)**, **Vigente hasta (AAAA-MM-DD, opcional)** y **Plazo de entrega en días (opcional)**, y la **Fecha de la cotización (AAAA-MM-DD)**.
4. En **Productos cotizados**, elija la **Línea de la requisición** o el **Producto**, escriba la **Cantidad** y el **Costo unitario sin IVA**, y pulse **Agregar producto**.
5. Pulse **Registrar cotización**. Aparece «Cotización registrada».

### Comparar

1. Abra **Comparar cotizaciones** (`/compras/comparacion`).
2. En **Comparar**, elija **Por requisición** o **Por producto** y seleccione cuál.
3. Pulse **Comparar**.

La tabla marca **Menor costo** y **Menor plazo**. Las cotizaciones vencidas aparecen aparte, en **Vencidas (sin marca)**. La comparación no crea órdenes: para pedir, vaya a **Órdenes de compra** y elija **Desde una cotización**.

### Descartar una cotización

Ábrala en la lista y pulse **Descartar cotización**. No se pide motivo y aparece «Cotización descartada».

## Si algo sale mal

- «La cotización ya está descartada.»
- «Escribe un número entero de días, desde cero.»
- «No hay cotizaciones para comparar.» Registre al menos una cotización vigente o vencida de lo elegido.

## Relacionado

- [Comprar directo y recibir](README.md)
- [Sugerencia, requisiciones y órdenes de compra](01-sugerencia-requisiciones-y-ordenes.md)
- [Referencia de pantallas](referencia.md)
