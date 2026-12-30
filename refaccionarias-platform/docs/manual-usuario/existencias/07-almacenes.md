# Almacenes y ubicaciones

## Para qué sirve

Para dar de alta los almacenes de la sucursal y señalar dentro de ellos dónde se guarda la mercancía.

## Quién lo hace y qué permiso necesita

Para consultar: existencias. <!-- permiso: inv.existencia.consultar --> Para crear y cambiar: **Administrar empresas y sucursales**. <!-- permiso: core.sucursal.administrar -->

## Antes de empezar

- Decida las claves. La clave de un almacén no se cambia después.

## Pasos

1. Entre a **Existencias**, pestaña **Almacenes** (`/existencias/almacenes`).

   ![Lista de almacenes](imagenes/12-almacenes-lista.png)

2. Seleccione **Nuevo almacén**. Escriba **Clave** y **Nombre** y elija el **Tipo**: **Vendible** o **No vendible (dañados y devoluciones)**.
3. Seleccione **Crear almacén**.
4. Para cambiarlo, seleccione **Editar**. Puede cambiar el nombre, el tipo y la casilla **Activo**. Seleccione **Guardar cambios**.
5. Seleccione **Ubicaciones** para ver o agregar lugares. En **Nueva ubicación** elija la **Ubicación superior** (vacía si es de primer nivel), el **Nivel** (Zona, Pasillo, Anaquel, Nivel o Posición), la **Clave de la ubicación** y el **Nombre de la ubicación**, y seleccione **Agregar ubicación**.

   ![Ubicaciones de un almacén](imagenes/13-almacen-ubicaciones.png)

Un almacén no vendible no vende, no surte órdenes ni aparta piezas; la mercancía se mueve con ajuste, merma, traspaso o devolución al proveedor.

## Si algo sale mal

| Mensaje exacto | Qué significa | Qué hacer |
|---|---|---|
| «Ya existe un almacén con esa clave en esta sucursal.» <!-- error: inv.almacen.clave_repetida --> | Clave usada. | Escriba otra. |
| «No se puede desactivar: el almacén tiene existencia, reservas o mercancía en tránsito.» <!-- error: inv.almacen.con_existencia --> | Todavía tiene mercancía o apartados. | Vacíelo primero. |
| «El almacén tiene existencias negativas por regularizar. Regularícelas antes de desactivarlo.» <!-- error: inv.almacen.con_negativos_pendientes --> | Hay negativos pendientes. | Regularícelos. |
| «Ya existe una ubicación con esa clave dentro del mismo nivel superior.» <!-- error: inv.ubicacion.clave_repetida --> | Clave usada. | Escriba otra. |
| «El nivel debe ser el siguiente al de la ubicación superior.» <!-- error: inv.ubicacion.nivel_no_valido --> | El nivel no corresponde. | Elija el nivel siguiente. |

## Relacionado

- [Existencias](README.md)
- [Referencia: Almacenes](referencia.md#almacenes)
