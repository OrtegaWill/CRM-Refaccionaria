# Referencia de pantallas: reportes y exportaciones

## Lista de reportes

### Ruta y cómo se llega

Menú **Reportes**, dirección `/reportes`.

### Qué muestra

Los reportes que usted puede abrir, en tarjetas agrupadas: **Ventas**, **Inventario**, **Compras**, **Por pagar**, **Caja y cartera**, **Márgenes**, **Control** y **CRM**. Cada tarjeta trae el nombre y si el reporte es **Por periodo** o **Al momento**.

### Botones y opciones

| Botón u opción         | Qué hace                          | Cuándo se usa                                                                                     | Permiso            | Si falla                          |
| ---------------------- | --------------------------------- | ------------------------------------------------------------------------------------------------- | ------------------ | --------------------------------- |
| **Buscar un reporte**  | Filtra las tarjetas por el nombre | Cuando la lista es larga                                                                          | El de cada reporte | Muestra "Ningún reporte coincide" |
| Tarjeta de un reporte  | Abre el reporte                   | Para consultarlo                                                                                  | El de cada reporte | "Este reporte no está disponible" |
| **Quitar la búsqueda** | Borra lo escrito en el buscador   | Cuando ningún reporte coincide                                                                    | El de cada reporte | No aplica                         |
| **Volver al inicio**   | Regresa al Inicio                 | Cuando no tiene reportes: "No tiene reportes asignados. Pídalos a quien administra los usuarios." | Ninguno adicional  | No aplica                         |
| **Reintentar**         | Vuelve a pedir la lista           | Cuando la lista no cargó                                                                          | El de cada reporte | Muestra el motivo                 |

### Campos y filtros

**Buscar un reporte**: opcional, parte del nombre del reporte.

### Atajos de teclado

No tiene atajos propios; use Tab para moverse y Enter para abrir una tarjeta.

Desde el Inicio también se llega a **Cartera por cliente** y a **Por agotarse** con sus indicadores y avisos.

## Un reporte

### Ruta y cómo se llega

Dirección `/reportes/:reporte`, donde el final cambia con cada reporte (la lista de abajo da la dirección de cada uno). Se llega desde la tarjeta del reporte. La dirección guarda los filtros consultados.

### Qué muestra

El nombre del reporte, los botones, los filtros, la tabla con sus totales y, debajo del formulario, "Importes en" con la moneda y la fecha y hora en que se generó.

### Botones y opciones

| Botón u opción                                       | Qué hace                                                                                                  | Cuándo se usa                                                                               | Permiso                                                                                                                                                                                                    | Si falla                                                                                                                              |
| ---------------------------------------------------- | --------------------------------------------------------------------------------------------------------- | ------------------------------------------------------------------------------------------- | ---------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- | ------------------------------------------------------------------------------------------------------------------------------------- |
| **Todos los reportes**                               | Regresa a la lista                                                                                        | Para cambiar de reporte                                                                     | Ninguno adicional                                                                                                                                                                                          | No aplica                                                                                                                             |
| **Exportar: Hoja de cálculo**                        | Genera una hoja de cálculo con los filtros actuales                                                       | Para trabajar las cifras                                                                    | El del reporte                                                                                                                                                                                             | «El reporte tiene demasiadas filas para un archivo. Acote el periodo o los filtros.» <!-- error: rep.exportacion.demasiadas_filas --> |
| **Exportar: PDF**                                    | Genera un PDF con los filtros actuales                                                                    | Para imprimir o compartir                                                                   | El del reporte                                                                                                                                                                                             | «Ya tiene varias exportaciones en curso. Espere a que terminen.» <!-- error: rep.exportacion.demasiadas_en_curso -->                  |
| **Mis exportaciones**                                | Abre el panel con sus archivos                                                                            | Para descargar lo pedido                                                                    | El del reporte                                                                                                                                                                                             | Muestra el motivo y **Reintentar**                                                                                                    |
| **Hoy**                                              | Pone el periodo de hoy                                                                                    | Reportes por periodo                                                                        | El del reporte                                                                                                                                                                                             | No aplica                                                                                                                             |
| **Ayer**                                             | Pone el día anterior                                                                                      | Reportes por periodo                                                                        | El del reporte                                                                                                                                                                                             | No aplica                                                                                                                             |
| **Esta semana**                                      | De lunes a hoy                                                                                            | Reportes por periodo                                                                        | El del reporte                                                                                                                                                                                             | No aplica                                                                                                                             |
| **Este mes**                                         | Del día 1 a hoy                                                                                           | Reportes por periodo                                                                        | El del reporte                                                                                                                                                                                             | No aplica                                                                                                                             |
| **Mes anterior**                                     | El mes anterior completo                                                                                  | Reportes por periodo                                                                        | El del reporte                                                                                                                                                                                             | No aplica                                                                                                                             |
| **Consultar**                                        | Trae los datos con los filtros                                                                            | Después de cambiar filtros                                                                  | El del reporte                                                                                                                                                                                             | «Revise los filtros: alguno no es válido para este reporte.» <!-- error: core.datos_invalidos -->                                     |
| **Quitar filtros**                                   | Deja los filtros en «Todos» y consulta; conserva periodo, fecha de corte, agrupación y tipo de antigüedad | Aparece cuando hay algún filtro puesto                                                      | El del reporte                                                                                                                                                                                             | El mismo que **Consultar**                                                                                                            |
| **Consultar de nuevo**                               | Repite la consulta                                                                                        | Cuando no hay datos                                                                         | El del reporte                                                                                                                                                                                             | El mismo que **Consultar**                                                                                                            |
| **Exportar** (dentro del aviso)                      | Genera la hoja de cálculo                                                                                 | Cuando el periodo es demasiado largo para la pantalla y cabe en un archivo                  | El del reporte                                                                                                                                                                                             | El mismo que **Exportar: Hoja de cálculo**                                                                                            |
| **Reintentar**                                       | Vuelve a pedir los datos                                                                                  | Después de un error                                                                         | El del reporte                                                                                                                                                                                             | Muestra el motivo                                                                                                                     |
| **Ver mis reportes**                                 | Regresa a la lista                                                                                        | Con "Este reporte no está disponible" (sin permiso o módulo deshabilitado)                  | Ninguno adicional                                                                                                                                                                                          | No aplica                                                                                                                             |
| Encabezado de columna                                | Ordena de menor a mayor, de mayor a menor o quita el orden (▲ ▼)                                          | Para buscar los valores extremos                                                            | El del reporte                                                                                                                                                                                             | «Revise los filtros: alguno no es válido para este reporte.» <!-- error: core.datos_invalidos -->                                     |
| Folio                                                | Abre el documento                                                                                         | Solo en Descuentos y precios autorizados, Devoluciones y cancelaciones y Ventas bajo margen | Calcular y confirmar ventas, aplicar saldo a favor y recuperar ventas en espera <!-- permiso: ven.venta.crear --> o Consultar los reportes de ventas de la sucursal <!-- permiso: rep.ventas.consultar --> | Sin el permiso, el folio no es un enlace                                                                                              |
| **Primero**, **Anterior**, **Siguiente**, **Último** | Cambian de página (50 registros por página)                                                               | Con más de una página                                                                       | El del reporte                                                                                                                                                                                             | Muestra el motivo                                                                                                                     |

### Campos y filtros

- Los campos con asterisco son obligatorios. Si falta alguno, ve "Falta:" seguido de sus nombres.
- Las fechas se escriben como AAAA-MM-DD o se eligen en el calendario. Si una está mal, ve un aviso que pide una fecha AAAA-MM-DD; si la final es anterior, «La fecha final es anterior a la inicial.» <!-- error: rep.periodo.invertido -->
- Las listas de personas, cajas, almacenes, marcas, categorías, productos o clientes tienen **Todos** y permiten escribir para buscar.
- Los campos de texto que no son listas (**Buscar**, **Forma de pago** de Cobros y **Tipo de concepto**) se escriben a mano.
- Con un permiso de "solo lo propio", el filtro **Vendedor** o **Cajero** no aparece: ve únicamente lo suyo.
- Las columnas y totales de costo, valor y margen solo aparecen con el permiso Consultar y escribir el costo de referencia y consultar el margen mínimo. <!-- permiso: cat.costo.consultar -->
- Cuando aparece la fila "Ajuste por redondeo", es la diferencia de centavos entre la suma de las filas y el total.

### Atajos de teclado

| Tecla                              | Qué hace                                                                         |
| ---------------------------------- | -------------------------------------------------------------------------------- |
| Tab                                | Entra y sale de la tabla (las filas son una sola parada)                         |
| Flecha arriba y abajo              | Cambian de fila                                                                  |
| Inicio y Fin                       | Van a la primera y a la última fila de la página                                 |
| Enter                              | Abre el documento de la fila, en los reportes que lo permiten y si tiene permiso |
| RePág y AvPág                      | Página anterior y siguiente                                                      |
| En las listas: flechas, Enter, Esc | Mueven, eligen y cierran                                                         |

### Grupo Ventas

Permiso: Consultar los reportes de ventas de la sucursal <!-- permiso: rep.ventas.consultar --> o Consultar los reportes de ventas propias (solo las del usuario). <!-- permiso: rep.ventas.consultar_propias --> Todos son por periodo.

#### Ventas por periodo (`/reportes/ventas`)

- **Para qué sirve:** ver la venta, lo cancelado y lo devuelto en el periodo.
- **Filtros:** Desde*, Hasta*, Agrupar por (Día, Vendedor, Producto, Marca, Categoría, Caja, Forma de pago), Vendedor, Caja, Cliente, Producto, Marca, Categoría.
- **Columnas:** la de la agrupación, Documentos, Venta bruta, Cancelado, Devuelto, Venta neta, Impuestos, Venta neta sin impuesto. Agrupado por forma de pago: Forma de pago y Cobrado neto, con una fila "Sin movimiento de caja" para lo que no se cobró en caja en el periodo.
- **Agrupar por forma de pago** pide además Consultar los reportes de caja y cartera de la sucursal, <!-- permiso: rep.caja.consultar --> no admite otros filtros, y con turnos abiertos solo se consulta con Autorizar la diferencia de un corte y ver el efectivo esperado de un turno abierto. <!-- permiso: pos.corte.autorizar_diferencia -->

#### Descuentos (`/reportes/descuentos`)

- **Para qué sirve:** cuánto se descontó por tipo de descuento.
- **Filtros:** Desde*, Hasta*, Vendedor.
- **Columnas:** Tipo de descuento, Líneas, Otorgado, Cancelado, Neto.

#### Descuentos y precios autorizados (`/reportes/descuentos-autorizados`)

- **Para qué sirve:** revisar las partidas con descuento o precio autorizado.
- **Filtros:** Desde*, Hasta*, Vendedor, Autorizador, Excepción (Descuento, Precio).
- **Columnas:** Fecha, Folio, Cliente, Vendedor, Código, Descripción, Cantidad, Excepción, Precio de lista, Precio aplicado, Descuento %, Descuento, Autorizador, Heredada, Cancelada después.

#### Devoluciones y cancelaciones (`/reportes/devoluciones`)

- **Para qué sirve:** ver qué se canceló o devolvió, por cuánto y por qué.
- **Filtros:** Desde*, Hasta*, Tipo (Cancelación, Devolución), Vendedor, Motivo, Autorizador.
- **Columnas:** Fecha, Tipo, Folio, Folio de la venta, Fecha de la venta, Cliente, Vendedor, Importe, Reembolsado, A saldo a favor, Sin dinero, Motivo, Autorizador, Autorizador del plazo, Registro.

#### Más vendidos (`/reportes/mas-vendidos`)

- **Para qué sirve:** ver los productos con más venta.
- **Filtros:** Desde*, Hasta*, Ordenar por (Importe, Cantidad), Marca, Categoría, Tipo de concepto (se escribe: `producto`, `servicio` o `concepto`; vacío incluye todos).
- **Columnas:** Lugar, Código, Descripción, Marca, Categoría, Unidad, Cantidad neta, Venta neta, Documentos.

#### Rendimiento de vendedores (`/reportes/vendedores`)

- **Para qué sirve:** comparar la venta, los descuentos y las devoluciones por vendedor.
- **Filtros:** Desde*, Hasta*, Vendedor.
- **Columnas:** Vendedor, Documentos, Venta bruta, Cancelado, Devuelto, Venta neta, Descuento, Descuento promedio %, Devoluciones, % devuelto.

### Grupo Inventario

Permiso: Consultar los reportes de inventario. <!-- permiso: rep.inventario.consultar --> Los primeros seis comparten los filtros Almacén, Tipo de almacén (Vendible, No vendible), Producto, Categoría, Marca y Buscar, y las columnas Almacén, Código, Producto, Categoría, Marca y Unidad.

#### Existencias y valuación (`/reportes/existencias`)

- **Para qué sirve:** ver cuánto hay y cuánto vale, hoy o al cierre de una fecha.
- **Filtros:** Al cierre de, Incluir saldos en cero y los comunes.
- **Columnas:** las comunes, Existencia, Reservado, Disponible, En tránsito, Costo promedio, Valor, Negativa. Con **Al cierre de** no se muestran Reservado, Disponible ni En tránsito. La fecha no puede ser futura.

#### Por agotarse (`/reportes/por-agotarse`)

- **Para qué sirve:** ver los productos en su punto de reorden.
- **Filtros:** los comunes.
- **Columnas:** las comunes, Existencia, Disponible, En tránsito, Mínimo, Punto de reorden, Máximo, Sugerido.
- Puede mostrar un aviso con el número de productos con existencia sin punto de reorden, que no aparecen en la tabla.

#### Sin movimiento (`/reportes/sin-movimiento`)

- **Para qué sirve:** ver productos con existencia que no han salido.
- **Filtros:** Días sin salida* (de 1 a 3,650) y los comunes.
- **Columnas:** las comunes, Existencia, Última salida, Última entrada, Días sin salida, Valor.

#### Kardex resumido (`/reportes/kardex-resumido`)

- **Para qué sirve:** ver el saldo inicial, las entradas, las salidas y el final del periodo.
- **Filtros:** Desde*, Hasta* y los comunes.
- **Columnas:** las comunes, Inicial, Entradas, Salidas, Final.

#### Existencias negativas pendientes (`/reportes/negativos`)

- **Para qué sirve:** dar seguimiento a lo vendido o surtido sin existencia.
- **Filtros:** los comunes.
- **Columnas:** las comunes, Fecha, Cantidad, Regularizada, Pendiente, Autorizador, Existencia actual.

#### Reservas activas (`/reportes/reservas`)

- **Para qué sirve:** ver lo apartado que aún no sale.
- **Filtros:** los comunes.
- **Columnas:** las comunes, Fecha, Origen, Documento de origen, Cantidad, Consumida, Pendiente, Vigente hasta, Vencida, Creada por.

### Grupo Compras

Permiso: Consultar los reportes de compras. <!-- permiso: rep.compras.consultar --> Los importes aparecen solo con el permiso de costo.

#### Compras por proveedor (`/reportes/compras-proveedor`)

- **Para qué sirve:** ver lo recibido y lo devuelto a cada proveedor.
- **Filtros:** Desde*, Hasta*, Buscar.
- **Columnas:** Proveedor, Almacén, Código, Producto, Categoría, Marca, Unidad, Cantidad recibida, Cantidad devuelta, Cantidad neta, Recibido, Devuelto, Compra neta.

#### Pendientes de recibir (`/reportes/pendientes-recibir`)

- **Para qué sirve:** ver lo ordenado que aún no llega.
- **Filtros:** Buscar.
- **Columnas:** Orden, Proveedor, Almacén, Código, Producto, Categoría, Marca, Unidad, Ordenada, Recibida, Pendiente, Fecha esperada, Días de atraso.

#### Requisiciones y órdenes abiertas (`/reportes/ordenes-abiertas`)

- **Para qué sirve:** ver lo que sigue abierto y desde cuándo.
- **Filtros:** Tipo (se ve como "Requisicion" y "Orden").
- **Columnas:** Tipo, Folio, Estado, Proveedor, Creado, Antigüedad (días), Importe.

### Grupo Por pagar

Permiso: Consultar por pagar y la antigüedad de saldos. <!-- permiso: rep.pagar.consultar -->

#### Por pagar por proveedor (`/reportes/por-pagar`)

- **Para qué sirve:** ver cuánto se debe a cada proveedor y cuánto está vencido.
- **Filtros:** Solo vencidos.
- **Columnas:** Proveedor, Documentos, Saldo, Por vencer, Vencido, Días máximo vencido, Saldo a favor.

#### Antigüedad de saldos (`/reportes/antiguedad`)

- **Para qué sirve:** ver los saldos repartidos por días de vencido.
- **Filtros:** Tipo (Por pagar, Por cobrar) y Fecha de corte, que no puede ser futura y con la que se cuentan los días de vencido; los saldos son los actuales. **Por cobrar** solo se ofrece con Consultar los reportes de caja y cartera de la sucursal. <!-- permiso: rep.caja.consultar -->
- **Columnas:** Proveedor o Cliente, Por vencer, una por cada rango de días configurado, Vencido fuera de rangos, Saldo.
- Sin rangos configurados: «Aún no hay rangos de antigüedad configurados.» <!-- error: rep.antiguedad.sin_rangos -->

### Grupo Caja y cartera

Permiso: Consultar los reportes de caja y cartera de la sucursal; <!-- permiso: rep.caja.consultar --> para cortes y cobros basta Consultar los reportes de caja propios (solo los turnos del usuario). <!-- permiso: rep.caja.consultar_propios -->

#### Cortes de caja (`/reportes/cortes`)

- **Para qué sirve:** revisar los turnos, lo esperado, lo declarado y la diferencia.
- **Filtros:** Desde*, Hasta*, Caja, Cajero, Solo con diferencia.
- **Columnas:** Caja, Cajero, Estado, Abierto en, Cerrado en, Fondo inicial, Esperado, Declarado, Diferencia, Tolerancia, Autorizador, Cortado por, Motivo, Declaraciones, Reaperturas.

#### Cobros por forma de pago (`/reportes/cobros`)

- **Para qué sirve:** ver lo cobrado y devuelto en caja.
- **Filtros:** Desde*, Hasta*, Agrupar por (Forma de pago, Día, Caja, Cajero, Turno), Forma de pago (se escribe la **Clave** de la forma de pago, tal como aparece en **Administración**, **Catálogos**, **Formas de pago**, respetando mayúsculas y minúsculas; vacío incluye todas), Caja, Cajero.
- **Columnas:** la de la agrupación (Turno agrega Abierto en), Operaciones, Cobrado, Devuelto, Neto, De ventas, De abonos, Cambio entregado.
- Sin Autorizar la diferencia de un corte y ver el efectivo esperado de un turno abierto, <!-- permiso: pos.corte.autorizar_diferencia --> no se incluyen los pagos de turnos abiertos y un aviso dice cuántos.

#### Cartera por cliente (`/reportes/cartera`)

- **Para qué sirve:** ver cuánto debe cada cliente. Requiere Consultar los reportes de caja y cartera de la sucursal. <!-- permiso: rep.caja.consultar -->
- **Filtros:** Cliente, Solo vencidos.
- **Columnas:** Cliente, Documentos, Saldo, De saldos iniciales, Por vencer, Vencido, Días máximo vencido, Límite de crédito, Saldo a favor.

### Grupo Márgenes

Permiso: Consultar los reportes de márgenes. <!-- permiso: rep.margen.consultar --> Por periodo.

#### Márgenes (`/reportes/margenes`)

- **Para qué sirve:** comparar la venta sin impuesto con su costo.
- **Filtros:** Desde*, Hasta*, Agrupar por (Producto, Marca, Categoría), Vendedor, Marca, Categoría.
- **Columnas:** la de la agrupación, Cantidad neta (solo por producto), Venta sin impuesto, Venta sin costo, Costo, Margen, Margen %.

#### Ventas bajo margen (`/reportes/ventas-bajo-margen`)

- **Para qué sirve:** revisar las partidas vendidas por debajo del margen mínimo.
- **Filtros:** Desde*, Hasta*, Vendedor, Autorizador.
- **Columnas:** Fecha, Folio, Cliente, Vendedor, Código, Descripción, Cantidad, Precio sin impuesto, Venta sin impuesto, Costo unitario, Costo, Margen, Margen %, Autorizador, Cancelada después.

### Grupo Control

#### Excepciones y autorizaciones (`/reportes/excepciones`)

- **Para qué sirve:** revisar las solicitudes de autorización y cómo se resolvieron.
- **Permiso:** Consultar la bitácora. <!-- permiso: core.bitacora.consultar -->
- **Filtros:** Desde*, Hasta*, Acción, Estado (Pendiente, Aprobada, Rechazada, Vencida, Usada), Solicitante, Autorizador, Solo autoautorizadas.
- **Columnas:** Solicitada, Acción, Descripción, Valor solicitado, Unidad, Motivo, Solicitante, Autorizador, Estado, Resuelta, Nota de resolución, Autoautorizada.

### Grupo CRM

Permiso: Consultar los indicadores de CRM. <!-- permiso: rep.crm.consultar --> Los tres son al momento.

#### Oportunidades por etapa (`/reportes/crm-oportunidades`)

- **Para qué sirve:** ver cuántas oportunidades hay en cada etapa y su importe estimado.
- **Filtros:** ninguno.
- **Columnas:** Orden, Etapa, Moneda, Oportunidades, Importe estimado. Si hay otra moneda, un aviso dice que el total solo suma la moneda de la empresa.

#### Clientes sin compra (`/reportes/crm-sin-compra`)

- **Para qué sirve:** encontrar clientes que dejaron de comprar.
- **Filtros:** Días sin compra* (de 1 a 3,650).
- **Columnas:** Cliente, Última compra, Días sin compra, Folio, Importe de la última compra, Moneda.

#### Actividades por vencer (`/reportes/crm-por-vencer`)

- **Para qué sirve:** ver las actividades próximas por responsable.
- **Filtros:** Próximos días* (de 1 a 3,650).
- **Columnas:** Responsable, Actividades, Vencen hoy, Próximo vencimiento.

## Mis exportaciones (panel)

### Ruta y cómo se llega

No tiene dirección propia: es un panel que se abre con **Mis exportaciones** en un reporte, o solo cuando un archivo queda en preparación.

### Qué muestra

Sus exportaciones, de la más reciente a la más antigua (20 como máximo): reporte, formato, fecha en que se pidió, filas, fecha en que vence (cuando está Lista) y estado (**En espera**, **Preparándose**, **Lista**, **Falló**, **Caducó**). Una caducada dice "El archivo caducó. Vuelva a pedirlo desde el reporte." Sin exportaciones dice "Todavía no tienes exportaciones".

### Botones y opciones

| Botón u opción        | Qué hace                        | Cuándo se usa               | Permiso                                             | Si falla                                                                        |
| --------------------- | ------------------------------- | --------------------------- | --------------------------------------------------- | ------------------------------------------------------------------------------- |
| **Descargar**         | Guarda el archivo               | Cuando está **Lista**       | El del reporte; si lleva costo, también el de costo | «El archivo caducó. Vuelva a pedirlo.» <!-- error: rep.exportacion.caducada --> |
| **Ir a los reportes** | Cierra el panel y abre la lista | Cuando no hay exportaciones | El del reporte                                      | No aplica                                                                       |
| **Reintentar**        | Vuelve a leer la lista          | Después de un error         | El del reporte                                      | Muestra el motivo                                                               |
| **Cerrar** (X)        | Cierra el panel                 | Al terminar                 | Ninguno adicional                                   | No aplica                                                                       |

### Campos y filtros

No tiene.

### Atajos de teclado

Esc cierra el panel.

## Exportaciones de la empresa

### Ruta y cómo se llega

**Administración**, **Más opciones**, **Exportaciones**: `/administracion/exportaciones`.

### Qué muestra

Las exportaciones de todas las personas de la empresa, en las sucursales donde usted tiene el permiso. Si no se puede obtener el nombre de una persona o sucursal, dice "Usuario no disponible" o "Sucursal no disponible". Solo se ven: el archivo lo descarga quien lo pidió. Abre con los últimos 31 días. Columnas: Solicitada, Usuario, Sucursal, Reporte, Formato, Estado, Vence.

### Botones y opciones

| Botón u opción                                       | Qué hace                                                                     | Cuándo se usa                                                   | Permiso                                                                                                                             | Si falla                           |
| ---------------------------------------------------- | ---------------------------------------------------------------------------- | --------------------------------------------------------------- | ----------------------------------------------------------------------------------------------------------------------------------- | ---------------------------------- |
| **Consultar**                                        | Aplica los filtros                                                           | Después de cambiarlos                                           | Ver las exportaciones de reportes de toda la empresa (solo la lista, sin descargar) <!-- permiso: rep.exportaciones.administrar --> | Muestra el motivo y **Reintentar** |
| **Quitar filtros**                                   | Borra todos los filtros, también las fechas, y consulta                      | Aparece cuando hay alguno puesto                                | El mismo                                                                                                                            | Muestra el motivo                  |
| **Ver 50 filas** (interruptor, encendido al entrar)  | Encendido muestra 50 filas por página; apagado, las que caben en la pantalla | Para ver más o menos filas de una vez                           | El mismo                                                                                                                            | No aplica                          |
| **Consultar de nuevo**                               | Repite la consulta                                                           | Con "No hay exportaciones con esos filtros"                     | El mismo                                                                                                                            | Muestra el motivo                  |
| **Reintentar**                                       | Vuelve a leer la lista                                                       | Después de un error                                             | El mismo                                                                                                                            | Muestra el motivo                  |
| **Primero**, **Anterior**, **Siguiente**, **Último** | Cambian de página                                                            | Con más de una página                                           | El mismo                                                                                                                            | Muestra el motivo                  |
| **Volver al inicio**                                 | Regresa al Inicio                                                            | Con "No tiene permiso para ver las exportaciones de la empresa" | Ninguno adicional                                                                                                                   | No aplica                          |

### Campos y filtros

- **Desde (AAAA-MM-DD)** y **Hasta (AAAA-MM-DD)**: las dos o ninguna, con 366 días como máximo. Vacías, se ven todas. Si falta una: "Escriba también esta fecha, o borre las dos." Si pasa del máximo: "El periodo pasa de 366 días. Acórtelo o borre las dos fechas." Si una fecha no es válida: "Escribe una fecha real como AAAA-MM-DD o elígela en el calendario." Si **Hasta** es anterior: "«Hasta» no puede ser antes de «Desde». Corrija una de las dos."
- **Usuario** (permite escribir para buscar), **Sucursal**, **Estado** y **Reporte** (permite buscar): con **Todos** o **Todas** no filtran.

### Atajos de teclado

Con el cursor en **Desde** o **Hasta**, Enter consulta. En las listas: flechas, Enter y Esc (Enter elige la opción).
