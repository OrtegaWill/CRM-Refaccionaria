# Conteos, ajustes, mermas y traspasos entre almacenes

## Para qué sirve

Para que la existencia del sistema coincida con lo que hay en los anaqueles y para mover mercancía entre los almacenes de la sucursal.

Las tareas de este capítulo:

- Hacer un conteo físico y cerrarlo (esta página)
- [Registrar un ajuste o una merma y autorizarlo](01-ajustes-y-mermas.md)
- [Traspasar mercancía entre almacenes](02-traspasos.md)

## Quién lo hace y qué permiso necesita

Cuenta quien tiene **Abrir, capturar, cerrar y cancelar conteos físicos**. <!-- permiso: inv.conteo.ejecutar --> Autoriza las diferencias quien tiene **Autorizar ajustes, mermas y diferencias de conteo, hasta el límite del rol**. <!-- permiso: inv.ajuste.autorizar --> Quien contó no puede autorizar las diferencias de su propio conteo.

## Antes de empezar

- Para agregar productos sueltos a un conteo necesita además **Consultar el catálogo de conceptos y sus clasificaciones**. <!-- permiso: cat.producto.consultar -->
- Un producto no puede estar en dos conteos abiertos del mismo almacén.

## Pasos

1. Entre a **Existencias**, pestaña **Conteos** (`/existencias/conteos`), y seleccione **Abrir conteo**.

   ![Lista de conteos](imagenes/01-conteos-lista.png)

2. Elija el **Almacén** y el **Tipo de conteo**: **Completo (todo lo que tiene saldo)** o **Cíclico (productos o ubicación elegidos)**. Puede limitarlo a una **Ubicación**. En un conteo cíclico, elija cada producto en **Agregar producto al conteo** y seleccione **Agregar producto**.

   ![Cuadro para abrir un conteo](imagenes/02-conteo-abrir.png)

3. Seleccione **Abrir conteo**. Se abre la ficha del conteo.
4. Cuente a ciegas: mientras el conteo está abierto no se muestra la existencia esperada. En **Código de barras o código del producto** escanee o escriba el código y presione **Enter**. Cada lectura suma una pieza. Si escribe una **Cantidad contada (opcional)**, reemplaza el total de ese producto.
5. Revise **Por guardar**. Puede corregir el **Total a guardar** o quitar una línea con **Quitar**.
6. Seleccione **Guardar captura**. Cuente cada producto completo y guárdelo de una vez: sus movimientos se descuentan solo hasta el momento en que guarda.
7. Cuando termine, seleccione **Cerrar conteo** y confírmelo. Se calculan las diferencias, tomando en cuenta lo vendido o recibido entre la apertura y la captura. Lo que no contó queda **Sin contar**; no se toma como cero.
8. Quien autoriza abre el conteo cerrado, revisa **Existencia al abrir**, **Movimientos hasta la captura** y **Diferencia**, desmarca las que no acepta y selecciona **Autorizar diferencias**. Puede escribir un motivo. Se genera un ajuste con las diferencias marcadas; las demás se descartan sin ajuste.

Para anular un conteo abierto o cerrado, seleccione **Cancelar conteo** y escriba el motivo. No cambia el inventario.

## Si algo sale mal

| Mensaje exacto | Qué significa | Qué hacer |
|---|---|---|
| «Elija el almacén.» | Falta el almacén. | Elíjalo. |
| «Un conteo cíclico necesita productos o una ubicación.» | No indicó qué contar. | Agregue productos o elija una ubicación. |
| «El alcance elegido no tiene ningún producto con existencia.» <!-- error: inv.conteo.alcance_vacio --> | No hay qué contar. | Elija otro alcance. |
| «Un producto ya está en otro conteo abierto de este almacén.» <!-- error: inv.conteo.producto_en_otro_conteo --> | Hay otro conteo pendiente. | Termine, autorice o cancele el otro. |
| «Escanee o escriba un código.» | El campo está vacío. | Lea el código. |
| «No se encontró ese código. Revise el código o escanéelo de nuevo.» | El código no corresponde. | Vuelva a leerlo. |
| «Escriba una cantidad válida; el cero también se escribe.» | Cantidad no válida. | Corríjala. |
| «No se puede cerrar un conteo sin ninguna captura.» <!-- error: inv.conteo.sin_capturas --> | No ha guardado nada. | Capture y guarde. |
| «El conteo no se cerró: hay productos capturados sin registro de hasta qué movimientos se contaron. Vuelva a capturarlos o cancele el conteo.» <!-- error: inv.conteo.recaptura_requerida --> | Falta recontar algunos. | Cuente otra vez la cantidad total de cada uno y guarde. |
| «Quien contó no puede autorizar las diferencias de su propio conteo.» <!-- error: inv.conteo.autorizacion_del_contador --> | Usted contó. | Pida a otra persona que autorice. |
| «Otro conteo ya ajustó productos de este después de su apertura. Autorice sin esas líneas, o cancele y vuelva a contar.» <!-- error: inv.conteo.ajuste_posterior --> | Otro conteo se adelantó. | Desmarque las líneas señaladas. |
| «No hay ninguna diferencia marcada para autorizar en todo el conteo.» | Desmarcó todo. | Marque alguna o cancele. |

Si aparece «No sabemos si se guardó la última captura. Reintente: se vuelve a enviar exactamente lo mismo.», seleccione **Reintentar** antes de seguir. Si la otra persona guardó mientras usted contaba, revise los totales; donde haya conflicto, confirme con **Reemplazar por** y la cantidad.

## Relacionado

- [Referencia por pantalla](referencia.md)
- Capítulo «Existencias, almacenes, mínimos y resurtido»
