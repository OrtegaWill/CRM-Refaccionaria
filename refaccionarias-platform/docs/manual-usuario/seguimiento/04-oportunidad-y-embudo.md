# Mover una oportunidad por el embudo

## Para qué sirve

Llevar cada posible venta por sus etapas hasta ganarla o perderla, con su monto estimado, y ver el total por etapa en el embudo.

## Quién lo hace y qué permiso necesita

Vendedor, supervisor o gerente, con **Crear y trabajar oportunidades de venta: avanzar, ganar y perder**. <!-- permiso: crm.oportunidad.administrar --> Cada persona ve las que tiene a cargo; con **Ver las tareas de toda la sucursal y los indicadores de seguimiento** <!-- permiso: crm.actividad.consultar_todas --> ve las de toda la sucursal. Para elegir al cliente necesita **Consultar terceros, contactos, direcciones y unidades**. <!-- permiso: ter.tercero.consultar -->

## Antes de empezar

- El administrador debe haber dado de alta las etapas: al menos una de tipo **Abierta**, una **Ganada** y una **Perdida** (vea [Segmentos, etapas, equipo e indicadores](05-gerente.md)).
- Para perder una oportunidad debe haber motivos de pérdida. Los da de alta quien tiene **Editar parámetros y catálogos generales** <!-- permiso: core.parametro.editar -->, en los catálogos de Administración, tipo **Pérdida de oportunidad**.

## Pasos

1. Abra **Seguimiento** y seleccione **Oportunidades**.

   ![Lista de oportunidades abiertas con etapa, monto y fecha esperada](imagenes/04-oportunidades.png)

2. Seleccione **Nueva oportunidad**. Busque al **Cliente** y escriba el **Título**, el **Monto estimado** y la **Moneda (tres letras)**, como MXN. La **Fecha esperada** y la **Probabilidad** son opcionales; si deja la probabilidad vacía se usa la de la etapa. Seleccione **Guardar**.
3. Abra la oportunidad. Con **Avanzar** elija la **Etapa nueva** y confirme con **Avanzar**.
4. Con **Corregir** cambie título, monto, moneda, fecha o probabilidad y seleccione **Guardar cambios**.
5. Cuando se concrete, seleccione **Ganar** y confirme. No crea una venta ni una cotización y ya no se puede reabrir: registre la venta aparte.
6. Si no se concreta, seleccione **Perder**, elija el **Motivo de la pérdida** y seleccione **Perder oportunidad**.
7. Seleccione **Embudo** para ver, por etapa, cuántas oportunidades abiertas hay, su monto estimado y el ponderado.

   ![Embudo con una tarjeta por etapa y sus totales por moneda](imagenes/05-embudo.png)

El ponderado es una estimación (monto por probabilidad), no un ingreso comprometido. Las monedas no se suman entre sí.

**Ganar con cotización** pide el identificador interno de la cotización (36 caracteres), no el folio. Si no lo tiene, use **Ganar**.

## Si algo sale mal

| Mensaje exacto | Qué significa | Qué hacer |
|---|---|---|
| «La oportunidad ya está cerrada y no admite más cambios; se crea otra.» <!-- error: crm.oportunidad.transicion_invalida --> | Ya está ganada o perdida. | Cree una nueva si hace falta. |
| «Elija el motivo para perder la oportunidad.» <!-- error: crm.oportunidad.motivo_requerido --> | Falta el motivo. | Elija uno. |
| «Revise los datos: alguno no es válido.» <!-- error: core.datos_invalidos --> | Puede ser una fecha esperada anterior a hoy, o que falten etapas activas de ese tipo. | Revise la fecha; si persiste, pida al administrador que revise las etapas. |
| «No hay motivos de pérdida configurados. Pida a quien administra el catálogo que los dé de alta.» | No hay motivos. | Pídalos al administrador. |

## Relacionado

- [Registrar un prospecto y convertirlo en cliente](03-prospecto-y-cliente.md)
- [Referencia: Oportunidades](referencia.md#oportunidades)
