# Dar seguimiento a cotizaciones

## Para qué sirve

Revisar las cotizaciones abiertas, por vencer y vencidas, saber cuándo fue la última vez que se habló con el cliente y anotar el nuevo contacto.

## Quién lo hace y qué permiso necesita

Vendedor, supervisor o gerente. Necesita **Registrar interacciones y trabajar las tareas propias de seguimiento** <!-- permiso: crm.actividad.registrar --> (con solo **Ver las tareas de toda la sucursal y los indicadores de seguimiento** <!-- permiso: crm.actividad.consultar_todas --> puede ver la lista, sin anotar). Para que aparezcan las cotizaciones necesita además **Crear, corregir y cerrar cotizaciones; calcular precios para cotizar** <!-- permiso: ven.cotizacion.crear -->. Para ver las de otros vendedores hacen falta el permiso de toda la sucursal de seguimiento y **Ver las cotizaciones de todos los vendedores de la sucursal** <!-- permiso: ven.cotizacion.consultar_todas -->.

## Antes de empezar

- Debe haber cotizaciones registradas. Cuántos días antes de vencer se consideran «por vencer» y cuántos días sigue en la lista una vencida los fija el administrador en los parámetros del sistema.

## Pasos

1. Abra **Seguimiento** y seleccione **Por seguir**.

   ![Lista por seguir con las cotizaciones, su vigencia y el último seguimiento](imagenes/02-por-seguir.png)

2. Elija **Abiertos**, **Por vencer**, **Vencidos** o **Todos**. Si hay más de un tipo de documento, elíjalo en **Documento**; **Todos** los junta.
3. Si usted ve a toda la sucursal, filtre por vendedor en **Responsable**.
4. En la cotización que va a atender, seleccione **Registrar seguimiento** (también doble clic o **Enter** en la fila).
5. Elija el **Tipo** (**Nota**, **Llamada**, **Visita**, **Mensaje** o **Queja**) y, si aplica, el **Contacto**. Deje **Cuándo** vacío para que sea ahora.
6. Escriba **Qué se habló**. No anote números de tarjeta, contraseñas ni datos de salud.
7. Si debe volver a llamar, marque **Dejar una tarea** y llene el asunto, la fecha y, si quiere, el responsable.
8. Seleccione **Guardar**. Verá «Seguimiento registrado» o «Seguimiento y tarea registrados».
9. Para convertir, perder o rehacer la cotización, seleccione **Abrir cotización**: desde Seguimiento no se cambian los documentos.

También puede registrar seguimiento desde la ficha del cliente, en la pestaña **Seguimiento**, con el botón **Registrar**.

## Si algo sale mal

| Mensaje exacto | Qué significa | Qué hacer |
|---|---|---|
| «El documento relacionado no es válido.» <!-- error: crm.relacionado.no_valido --> | La cotización ya no está disponible para usted o es de otro cliente. | Vuelva a la lista y elíjala de nuevo. |
| «El contacto no existe, está inactivo o es de otro cliente.» <!-- error: crm.contacto.no_valido --> | El contacto elegido no sirve. | Elija otro o deje sin contacto. |
| «Revise los datos: alguno no es válido.» <!-- error: core.datos_invalidos --> | Un dato no se acepta, como una hora futura en **Cuándo**. | Revise los campos. |

## Relacionado

- [Atender mis tareas del día](01-atender-mis-tareas.md)
- [Referencia: Por seguir](referencia.md#por-seguir)
