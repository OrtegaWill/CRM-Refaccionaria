<!-- capitulo: despues -->

# Traspasos entre sucursales y existencia en otras sucursales

## Para qué sirve

Aquí se pide mercancía a otra sucursal de la empresa, se envía mercancía a otra sucursal, se recibe lo que otra sucursal mandó, se da seguimiento a cada envío hasta cerrarlo y se consulta qué tienen las demás sucursales. Todo se hace desde el menú **Existencias**, en estas pestañas:

| Pestaña | Para qué |
|---|---|
| **Solicitudes a sucursales** | Pedir mercancía a otra sucursal y atender lo que otra sucursal le pide. |
| **Traspasos a sucursal** | Preparar, autorizar, enviar e imprimir un traspaso a otra sucursal. |
| **Traspasos por recibir** | Registrar lo que llegó de otra sucursal, en buen estado o dañado. |
| **Seguimiento de traspasos a sucursal** | Enviar lo autorizado en la cantidad que sí sale y cerrar el traspaso con su diferencia. |
| **Existencia en otras sucursales** | Saber qué sucursales tienen un producto y qué tan reciente es el dato. |

El detalle de cada botón, campo y mensaje está en la [referencia por pantalla](referencia.md).

Lo que hay que saber antes de usar estas pantallas:

- **Cada documento es de la sucursal que lo hizo.** La solicitud es de la sucursal que pide; el traspaso es de la sucursal que envía; la recepción es de la sucursal que recibe. La otra sucursal ve una copia que no puede cambiar: por eso una solicitud que le hicieron se **rechaza** (no se cancela) y un traspaso que llegó se **recibe** (no se edita). Ninguna sucursal escribe en los documentos de otra.
- **La información viaja por el central**, el sistema que une a las sucursales de la empresa. Una solicitud, un envío o una recepción llegan a la otra sucursal cuando el central se los entrega. Una sucursal sin enlace con el central, o suspendida, no envía ni recibe traspasos; los que ya iban en camino siguen en tránsito hasta que se reanude.
- **La existencia de otras sucursales es informativa.** No aparta piezas ni promete nada: es lo último que cada sucursal informó, con su fecha.
- **Autorizar no aparta.** La mercancía sale del almacén de origen solo al enviar.
- **Lo que viene en camino no cuenta como disponible** en la sucursal que lo espera hasta que se recibe.
- **Un traspaso enviado no se cancela.** Si la mercancía no llega o se regresa, se registra como diferencia al cerrar o con un traspaso de regreso, que es otro documento.
- El traspaso entre almacenes de una misma sucursal es otro capítulo: [Traspasar mercancía entre almacenes](../conteos-y-ajustes/02-traspasos.md).

## Quién lo hace y qué permiso necesita

Lo hacen el encargado de la sucursal, el almacenista y quien autoriza los traspasos. Cada permiso aparece con este nombre en **Administración > Roles** (los tres de traspaso dicen «entre almacenes», pero son los mismos que piden los traspasos entre sucursales):

| Para | Permiso |
|---|---|
| Ver **Solicitudes a sucursales** y **Traspasos a sucursal** | Cualquiera de los tres permisos de traspaso de esta tabla. |
| Pedir mercancía, cancelar una solicitud propia, crear y enviar un traspaso, atender una solicitud recibida | **Solicitar y enviar traspasos entre almacenes** <!-- permiso: inv.traspaso.solicitar --> |
| Rechazar una solicitud recibida, autorizar o rechazar un traspaso, cerrar un traspaso a sucursal | **Autorizar o rechazar traspasos entre almacenes** <!-- permiso: inv.traspaso.autorizar --> |
| Ver **Traspasos por recibir** y registrar lo que llegó | **Recibir y cerrar traspasos entre almacenes** <!-- permiso: inv.traspaso.recibir --> |
| Ver **Seguimiento de traspasos a sucursal** | **Solicitar y enviar traspasos entre almacenes** o **Autorizar o rechazar traspasos entre almacenes** |
| Ver **Existencia en otras sucursales** | **Consultar existencias, kardex, reservas, almacenes, negativos, resurtido y productos sin movimiento** <!-- permiso: inv.existencia.consultar --> |
| Ver la cantidad exacta de otras sucursales (sin él, solo «Hay» o «No reporta existencia») | **Ver la cantidad exacta que otras sucursales dicen tener (sin él, solo «hay» o «no hay»)** <!-- permiso: inv.existencia.consultar_red_cantidad --> |
| Buscar y elegir productos | **Consultar el catálogo de conceptos y sus clasificaciones** <!-- permiso: cat.producto.consultar --> |
| Ver el costo de envío al recibir | **Consultar y escribir el costo de referencia y consultar el margen mínimo** <!-- permiso: cat.costo.consultar --> |

## Antes de empezar

- La sucursal debe estar enlazada con el central y la empresa debe tener otra sucursal activa. Si no hay ninguna, al elegir la sucursal aparece «No hay otras sucursales.»
- La sucursal que pide y la que envía deben tener almacenes dados de alta: vea [Almacenes y ubicaciones](../existencias/07-almacenes.md).
- Para saber cuánto hay en su propia sucursal use **Existencias** (vea [Existencias, almacenes, mínimos y resurtido](../existencias/README.md)); **Existencia en otras sucursales** no muestra la suya.

## Pasos

Un traspaso entre sucursales sigue este orden:

1. La sucursal que necesita la mercancía la pide: [Pedir mercancía a otra sucursal](01-pedir-mercancia-a-otra-sucursal.md). Pedir es opcional: la sucursal que envía también puede crear el traspaso sin solicitud.
2. La sucursal que tiene la mercancía crea el traspaso, lo autoriza, lo envía e imprime la hoja de envío: [Enviar un traspaso a otra sucursal](02-enviar-un-traspaso-a-otra-sucursal.md).
3. La sucursal que la espera registra lo que llegó: [Recibir un traspaso](03-recibir-un-traspaso.md).
4. La sucursal que envió da seguimiento y cierra el traspaso: [Dar seguimiento y cerrar un traspaso](04-dar-seguimiento-y-cerrar-un-traspaso.md).
5. En cualquier momento, cualquiera con permiso puede [consultar la existencia en otras sucursales](05-consultar-la-existencia-en-otras-sucursales.md).

Una solicitud pasa por **Solicitada**, **Atendida**, **Rechazada** o **Cancelada**. Un traspaso, en la sucursal que envía, pasa por **Solicitado**, **Autorizado** o **Rechazado**, **Enviado**, **Recibido parcial**, **Recibido** y **Cerrado**; en la sucursal que recibe se ve como **Por recibir**, **Recibido parcial**, **Recibido** y **Cerrado**.

## Si algo sale mal

| Mensaje exacto | Qué significa | Qué hacer |
|---|---|---|
| «La sucursal elegida no es válida: debe ser otra sucursal activa de su empresa.» <!-- error: inv.traspaso.sucursal_no_valida --> | Eligió una sucursal que ya no está activa, que es de otra empresa o que es la suya. | Elija otra sucursal de la lista. |
| «El envío todavía no llega a esta sucursal. Espere a que se sincronice e inténtelo de nuevo.» <!-- error: inv.traspaso.aun_no_llega --> | La mercancía llegó antes que la información del envío. No se puede recibir lo que la sucursal todavía no conoce. | Vuelva a intentar cuando el traspaso aparezca en **Traspasos por recibir**. |
| «Esta acción no es válida en el estado actual del traspaso.» <!-- error: inv.traspaso.transicion_invalida --> | Otra persona cambió el traspaso. | Cierre la ventana; la lista se vuelve a leer. Revise el estado. |

## Relacionado

- [Referencia por pantalla](referencia.md)
- [Traspasar mercancía entre almacenes](../conteos-y-ajustes/02-traspasos.md)
- [Ajustes y mermas](../conteos-y-ajustes/01-ajustes-y-mermas.md), donde se autoriza el ajuste de un traspaso cerrado con diferencia.
- [Existencias, almacenes, mínimos y resurtido](../existencias/README.md)
