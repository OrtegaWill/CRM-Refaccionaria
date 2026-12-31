# Dar de alta una caja

## Para qué sirve

Para que se puedan abrir turnos.

## Quién lo hace y qué permiso necesita

El administrador, con **Administrar empresas y sucursales**. <!-- permiso: core.sucursal.administrar -->

## Antes de empezar

- Si la PC tendrá su propia caja, tenga a la mano su identificador.

## Pasos

1. Abra **Caja**, **Cajas** (`/caja/cajas`).

   ![Lista de cajas](imagenes/10-cajas.png)

2. Seleccione **Nueva caja** o **Editar**.
3. Escriba **Clave** (no se cambia después), **Nombre** y, opcionalmente, **PC asignada (identificador, opcional)**. Al editar puede marcar o quitar **Activa**.
4. Seleccione **Guardar**.

## Si algo sale mal

| Mensaje exacto | Qué significa | Qué hacer |
|---|---|---|
| «Escriba la clave de la caja.», «Escriba el nombre de la caja.» | Falta un dato. | Complételo. |
| «Ya existe una caja con esa clave en esta sucursal.» <!-- error: pos.caja.clave_repetida --> | Clave repetida. | Use otra. |
| «Esa PC ya está asignada a otra caja.» <!-- error: pos.caja.dispositivo_ya_asignado --> | PC ocupada. | Quítela de la otra caja. |
| «Esa PC no es de esta sucursal o está revocada.» <!-- error: pos.caja.dispositivo_invalido --> | Identificador no válido. | Revise. |
| «La caja tiene un turno abierto: no se puede cambiar ni desactivar.» <!-- error: pos.caja.con_turno_abierto --> | Hay turno. | Haga el corte primero. |

## Relacionado

- [Abrir el turno](01-abrir-turno.md)
