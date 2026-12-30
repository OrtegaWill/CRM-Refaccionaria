# Consultar y reimprimir un documento de venta

## Para qué sirve

Para buscar una venta, revisarla y entregar de nuevo su comprobante.

## Quién lo hace y qué permiso necesita

Quien vende, con **Calcular y confirmar ventas, aplicar saldo a favor y recuperar ventas en espera**, <!-- permiso: ven.venta.crear --> o quien tiene **Consultar los reportes de ventas de la sucursal**. <!-- permiso: rep.ventas.consultar --> Reimprimir pide **Cobrar documentos, registrar reembolsos y reimprimir comprobantes**. <!-- permiso: pos.cobro.registrar -->

## Antes de empezar

- Tenga a la mano el folio o la fecha.

## Pasos

1. Abra **Ventas**, pestaña **Documentos** (`/ventas/documentos`).

   ![Lista de documentos de venta](imagenes/08-documentos-lista.png)

2. Filtre por **Folio**, **Estado** (**Todos**, **Confirmados**, **Cancelados**), **Desde (AAAA-MM-DD)**, **Hasta (AAAA-MM-DD)**, los periodos **Hoy**, **Ayer**, **Esta semana** y **Este mes**, o **Solo pendientes de cobro**.
3. Seleccione **Ver** en la fila.

   ![Detalle de un documento de venta](imagenes/09-documento-detalle.png)

4. Revise folio, cliente, unidad, vendedor, fecha, líneas y totales.
5. Seleccione **Reimprimir comprobante**. Elija el **Ancho del papel** (**Ticket 80 mm**, **Tamaño Carta** o **58 mm**) y seleccione **Imprimir**.

**Devolver** y **Cancelar la venta** se explican en el capítulo de cancelaciones y devoluciones.

## Si algo sale mal

| Mensaje exacto | Qué significa | Qué hacer |
|---|---|---|
| «No tienes permiso para consultar las ventas» | Falta permiso. | Pídalo. |
| «No hay documentos con esos filtros» | No hay coincidencias. | Cambie los filtros. |
| «No se pudo imprimir. La venta ya está registrada: reintenta o reimprime desde Ventas.» | Falló la impresora. | Reintente; no repita la venta. |

## Relacionado

- [Vender en mostrador](01-vender.md)
