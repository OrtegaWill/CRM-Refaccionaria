# Cotización vencida o perdida

## Para qué sirve

Para saber qué se puede hacer cuando pasó la fecha o el cliente no compró.

## Quién lo hace y qué permiso necesita

El vendedor, con **Crear, corregir y cerrar cotizaciones; calcular precios para cotizar**. <!-- permiso: ven.cotizacion.crear --> Traerla como venta pide el permiso de vender. <!-- permiso: ven.venta.crear -->

## Antes de empezar

- Los motivos de pérdida deben estar dados de alta.

## Pasos

1. Una cotización **Vencida** ya no se convierte con sus precios. Ábrala, seleccione **Convertir en venta**: aparece **La cotización venció**.

   ![Aviso de cotización vencida](imagenes/04-cotizacion-vencida.png)

2. Seleccione **Traer con precios de hoy** para armar una venta nueva, o **Cancelar**.
3. Si el cliente no compró, abra la cotización, seleccione **Marcar como perdida**, elija el **Motivo por el que se pierde**, escriba el **Comentario (opcional, hasta 300 letras)** y seleccione otra vez **Marcar como perdida**. **No marcarla** regresa.

Una cotización **Perdida** o **Convertida** ya no se cambia ni se convierte.

## Si algo sale mal

| Mensaje exacto | Qué significa | Qué hacer |
|---|---|---|
| «Elija el motivo por el que se pierde la cotización.» <!-- error: ven.cotizacion.motivo_requerido --> | Falta el motivo. | Elíjalo. |
| «Todavía no hay motivos configurados para esto. Pida al administrador que los dé de alta en Administración, Catálogos, Motivos.» | No hay motivos. | Avise al administrador. |

## Relacionado

- [Convertir en venta](02-convertir.md)
