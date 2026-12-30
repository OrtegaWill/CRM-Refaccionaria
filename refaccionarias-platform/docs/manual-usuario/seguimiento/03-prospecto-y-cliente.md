# Registrar un prospecto y convertirlo en cliente

## Para qué sirve

Guardar a una persona o negocio interesado que todavía no compra y, cuando ya sea cliente, convertirlo sin capturarlo dos veces.

## Quién lo hace y qué permiso necesita

Vendedor, supervisor o gerente, con **Crear y trabajar oportunidades de venta: avanzar, ganar y perder**. <!-- permiso: crm.oportunidad.administrar --> Con los permisos de seguimiento puede ver la lista, sin crear ni cambiar.

## Antes de empezar

- Tenga el nombre y al menos un teléfono o un correo.

## Pasos

1. Abra **Seguimiento**, seleccione **Más opciones** y luego **Prospectos**.

   ![Lista de prospectos con origen, calificación y estado](imagenes/03-prospectos.png)

2. Seleccione **Nuevo prospecto**.
3. Escriba el **Nombre** y un **Teléfono** o un **Correo**. **Origen** (hasta 80 caracteres), **Calificación** (hasta 40) e **Interés** (hasta 500) son texto libre y opcionales.
4. Seleccione **Guardar**. Verá «Prospecto registrado».
5. Si aparece **Posible duplicado**, ya hay alguien con ese teléfono: seleccione **Abrir el existente** en lugar de crear otro.
6. Para cambiar origen, calificación o interés, abra el prospecto, seleccione **Corregir** y luego **Guardar**.
7. Cuando sea cliente, abra el prospecto, seleccione **Convertir en cliente** y confirme con **Convertir**. Conserva su historia y sus oportunidades.

## Si algo sale mal

| Mensaje exacto | Qué significa | Qué hacer |
|---|---|---|
| «Ya existe un tercero con ese teléfono. Úselo en lugar de duplicarlo.» <!-- error: crm.prospecto.posible_duplicado --> | El teléfono ya está registrado. | Use el registro existente. |
| «El prospecto ya es cliente: no se convierte otra vez.» <!-- error: crm.prospecto.ya_es_cliente --> | Ya se había convertido. | No hace falta repetir. |
| «No existe o no tienes acceso.» | El registro no es un prospecto que usted pueda ver (puede pasar con **Abrir el existente**). | Búsquelo en los clientes o pida apoyo a su supervisor. |

## Relacionado

- [Mover una oportunidad por el embudo](04-oportunidad-y-embudo.md)
- [Referencia: Prospectos](referencia.md#prospectos)
