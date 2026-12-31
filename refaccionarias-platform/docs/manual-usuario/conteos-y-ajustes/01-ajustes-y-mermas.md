# Registrar un ajuste o una merma y autorizarlo

## Para qué sirve

Un ajuste corrige la existencia con movimientos nuevos; no se edita ni se borra nada. Una merma es mercancía perdida o dañada: solo sale. La corrección ocurre cuando alguien la autoriza.

## Quién lo hace y qué permiso necesita

Solicita quien tiene **Solicitar ajustes y mermas**. <!-- permiso: inv.ajuste.solicitar --> Autoriza o rechaza quien tiene **Autorizar ajustes, mermas y diferencias de conteo, hasta el límite del rol**. <!-- permiso: inv.ajuste.autorizar -->

## Antes de empezar

- Debe haber motivos dados de alta.
- Para elegir productos se necesita consultar el catálogo. <!-- permiso: cat.producto.consultar -->

## Pasos

1. Entre a **Existencias**, pestaña **Ajustes y mermas** (`/existencias/ajustes`), y seleccione **Solicitar ajuste**.

   ![Lista de ajustes y mermas](imagenes/05-ajustes-lista.png)

2. Elija la **Clase**: **Ajuste (entrada o salida)** o **Merma (solo salida)**. Elija **Almacén** y **Motivo**; las **Observaciones** son opcionales.
3. Elija el **Producto**, en un ajuste el **Sentido** (Entrada o Salida) y la **Cantidad**. En una entrada, quien puede ver costos puede escribir el **Costo unitario (opcional)**.
4. Seleccione **Agregar línea** (o presione **Enter** en la cantidad). Repita por cada producto.

   ![Formulario para solicitar un ajuste](imagenes/06-ajuste-solicitar.png)

5. Seleccione **Solicitar ajuste**. Aparece el folio con la palabra «solicitado».
6. Quien autoriza abre el ajuste desde la lista, revisa las líneas y selecciona **Autorizar** (puede escribir un motivo) o **Rechazar** (motivo obligatorio). Al autorizar se genera un movimiento por cada línea. Si pasa de su límite, aparece **Se necesita autorización**: otra persona escribe **Acceso del autorizador** y **Contraseña del autorizador** y selecciona **Autorizar**.

   ![Ajuste listo para autorizar](imagenes/07-ajuste-autorizar.png)

### Si no hubo respuesta

Si aparece **No sabemos si quedó registrada**, no la capture de nuevo. Seleccione **Reintentar con los mismos datos** o **Consultar si ya se registró**.

## Si algo sale mal

| Mensaje exacto | Qué significa | Qué hacer |
|---|---|---|
| «Elija el producto.» | Falta el producto. | Elíjalo. |
| «La cantidad debe ser mayor que cero.» | Cantidad no válida. | Corríjala. |
| «Elija el almacén.» | Falta el almacén. | Elíjalo. |
| «Elija un motivo.» | Falta el motivo. | Elíjalo. |
| «Agregue al menos una línea.» <!-- error: inv.ajuste.sin_lineas --> | No hay productos. | Agregue uno. |
| «Hay un producto elegido sin agregar: agréguelo o quítelo antes de solicitar.» | Quedó un producto a medias. | Agréguelo o seleccione **Quitar el producto elegido**. |
| «Ese ajuste ya estaba registrado y no se duplicó. Revíselo en la lista: si lo que usted capturó es distinto, haga una solicitud nueva.» <!-- error: inv.ajuste.ya_registrado --> | Ya había entrado. | Revise la lista. |
| «No hay existencia disponible suficiente y la sucursal no permite existencia negativa.» <!-- error: BR-INV-006 --> | La salida no alcanza. | Revise la cantidad. |
| «La autorización no es válida o venció. Vuelva a intentarlo.» <!-- error: core.autorizacion.no_valida --> | No se pudo usar la autorización. | Pídala otra vez. |
| «Quien solicitó el ajuste no puede autorizarlo.» <!-- error: inv.ajuste.autoautorizacion_no_permitida --> | Usted lo pidió. | Pida a otra persona. |
| «Para rechazar un ajuste escriba el motivo.» <!-- error: inv.ajuste.motivo_requerido --> | Falta el motivo. | Escríbalo. |
| «Esta acción no es válida en el estado actual del ajuste.» <!-- error: inv.ajuste.transicion_invalida --> | Ya se decidió. | Revise su estado. |
| «Después del cierre llegó una recepción que no está conciliada con el ajuste. No se puede autorizar: la salida es rechazar el ajuste y conciliar la diferencia.» <!-- error: inv.ajuste.recepcion_posterior_sin_conciliar --> | Llegó mercancía después. | Rechace y concilie. |

## Relacionado

- [Conteos](README.md)
- [Referencia: Ajustes y mermas](referencia.md#ajustes-y-mermas)
