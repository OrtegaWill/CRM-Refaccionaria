# Reportes y exportaciones

## Para qué sirve

Consultar las cifras de la sucursal (ventas, inventario, compras, caja, márgenes, cuentas por pagar, seguimiento y autorizaciones), filtrarlas por periodo u otros datos y guardarlas en una hoja de cálculo o en un PDF. Los reportes solo se consultan: no crean, cambian ni cancelan ningún documento.

El detalle de cada pantalla, botón, filtro y columna está en la [referencia de pantallas](referencia.md).

## Quién lo hace y qué permiso necesita

Normalmente la gerencia, la supervisión y la administración; el personal de ventas y de caja puede ver solo lo propio. Cada grupo de reportes pide su permiso, con el nombre que se ve en **Administración > Roles**:

| Para ver | Permiso |
|---|---|
| Ventas de toda la sucursal | Consultar los reportes de ventas de la sucursal <!-- permiso: rep.ventas.consultar --> |
| Solo sus propias ventas | Consultar los reportes de ventas propias (solo las del usuario) <!-- permiso: rep.ventas.consultar_propias --> |
| Inventario | Consultar los reportes de inventario <!-- permiso: rep.inventario.consultar --> |
| Márgenes | Consultar los reportes de márgenes <!-- permiso: rep.margen.consultar --> |
| Caja y cartera de toda la sucursal | Consultar los reportes de caja y cartera de la sucursal <!-- permiso: rep.caja.consultar --> |
| Solo sus propios turnos | Consultar los reportes de caja propios (solo los turnos del usuario) <!-- permiso: rep.caja.consultar_propios --> |
| Compras | Consultar los reportes de compras <!-- permiso: rep.compras.consultar --> |
| Cuentas por pagar y antigüedad de saldos | Consultar por pagar y la antigüedad de saldos <!-- permiso: rep.pagar.consultar --> |
| Indicadores de seguimiento (CRM) | Consultar los indicadores de CRM <!-- permiso: rep.crm.consultar --> |
| Excepciones y autorizaciones | Consultar la bitácora <!-- permiso: core.bitacora.consultar --> |

- Las columnas de costo, valor y margen solo aparecen con el permiso Consultar y escribir el costo de referencia y consultar el margen mínimo. <!-- permiso: cat.costo.consultar -->
- Si su único permiso de reportes es Consultar los indicadores de CRM, la pantalla lo regresa al Inicio: necesita además alguno de los otros permisos de la tabla (salvo el de CRM). <!-- permiso: rep.crm.consultar -->
- Un reporte cuyo módulo está deshabilitado no aparece en la lista.

## Antes de empezar

- Tener iniciada su sesión y alguno de los permisos anteriores.
- Los reportes muestran los datos de la sucursal en la que trabaja.
- La fecha de «hoy» y los periodos rápidos salen de la fecha de la sucursal, no del reloj de su computadora. Se toma al abrir el reporte.

## Pasos

### Consultar un reporte por periodo y filtros

1. Abra **Reportes** en el menú.

   ![Lista de reportes agrupados, con el buscador](imagenes/01-lista-de-reportes.png)

2. Si no encuentra el reporte, escriba parte de su nombre en **Buscar un reporte**.
3. Seleccione la tarjeta del reporte. Cada tarjeta indica si es **Por periodo** o **Al momento**.
4. Un reporte por periodo se consulta al abrirlo con el periodo de hoy (los que tienen un campo obligatorio con asterisco, como los días, esperan a que lo llene). Para otro periodo, use **Hoy**, **Ayer**, **Esta semana**, **Este mes** o **Mes anterior**, o escriba las fechas en **Desde** y **Hasta**.

   ![Reporte con sus filtros y el botón Consultar](imagenes/02-reporte-con-filtros.png)

5. Ajuste los demás filtros que necesite y seleccione **Consultar**. Si cambia un filtro, la tabla se ve atenuada con el aviso "Cambió un filtro: los datos de abajo son del filtro anterior. Pulse «Consultar»."
6. Para ordenar, seleccione el encabezado de una columna: la primera vez ordena de menor a mayor, la segunda de mayor a menor y la tercera quita el orden. Algunas columnas no se pueden ordenar (ver «Si algo sale mal»).
7. En **Descuentos y precios autorizados**, **Devoluciones y cancelaciones** y **Ventas bajo margen** puede abrir el documento de una fila: seleccione el folio, haga doble clic en la fila o presione Enter sobre ella. Necesita el permiso Calcular y confirmar ventas, aplicar saldo a favor y recuperar ventas en espera, <!-- permiso: ven.venta.crear --> o el permiso Consultar los reportes de ventas de la sucursal. <!-- permiso: rep.ventas.consultar -->
8. Si el reporte tiene más de 50 registros, avance con **Primero**, **Anterior**, **Siguiente** y **Último**.

Los totales del pie son de todo el resultado, no solo de la página que ve. Con **Quitar filtros** vuelve a consultar sin filtros y conserva el periodo, la fecha de corte, la agrupación y el tipo de antigüedad.

### Exportar un reporte y descargarlo

1. Con el reporte abierto, ponga el periodo y los filtros que quiere. Se exporta lo que está en los filtros en ese momento, aunque todavía no haya seleccionado **Consultar**.
2. Seleccione **Exportar: Hoja de cálculo** o **Exportar: PDF**.

   ![Botones de exportación de un reporte](imagenes/04-exportar.png)

3. Si el archivo es chico, se descarga de inmediato y ve el aviso "Se descargó" seguido del nombre del archivo.
4. Si el periodo pasa de 93 días o el reporte de 5,000 filas (valores de fábrica), ve el aviso «Se está preparando. Lo encuentra en «Mis exportaciones».» y se abre ese panel.
5. En **Mis exportaciones**, cuando el estado sea **Lista**, seleccione **Descargar**.

   ![Panel Mis exportaciones con el estado de cada archivo](imagenes/05-mis-exportaciones.png)

El panel se actualiza cada 5 segundos mientras haya un archivo en preparación y muestra las 20 más recientes. Se conservan como máximo 20 archivos listos por persona: al terminar otro, caduca el más antiguo. El archivo se conserva 72 horas (valor de fábrica); después hay que pedirlo de nuevo desde el reporte. Puede tener hasta 3 exportaciones en preparación a la vez. Solo usted ve y descarga sus archivos.

La administración puede ver la lista de las exportaciones de todas las personas en **Administración > Exportaciones** (dirección `/administracion/exportaciones`), sin descargarlas. Necesita el permiso Ver las exportaciones de reportes de toda la empresa (solo la lista, sin descargar). <!-- permiso: rep.exportaciones.administrar -->

### Reporte sin datos o periodo demasiado largo: qué hacer

1. Si no hay datos, ve "No hay movimientos del" seguido del periodo, o "No hay registros con estos filtros." Cambie el periodo o quite filtros y seleccione **Consultar de nuevo**.

   ![Reporte sin datos con el botón Consultar de nuevo](imagenes/03-reporte-sin-datos.png)

2. En pantalla se consultan hasta 93 días (valor de fábrica). Si pide más, ve «El periodo es demasiado largo para consultarlo en pantalla. Acórtelo.» <!-- error: rep.periodo.excede_maximo -->
3. Acorte el periodo, o seleccione **Exportar** dentro del aviso: aparece cuando el periodo todavía cabe en un archivo (hasta 1,100 días de fábrica) y genera la hoja de cálculo.

### Excepciones (bitácora) desde Reportes

1. Abra **Reportes** y, en el grupo **Control**, seleccione **Excepciones y autorizaciones**.
2. Elija el periodo y, si lo necesita, **Acción**, **Estado**, **Solicitante**, **Autorizador** o **Solo autoautorizadas**.
3. Seleccione **Consultar**. Cada fila es una solicitud de autorización con quién la pidió, quién la resolvió, cuándo y con qué resultado.

Este reporte necesita el permiso Consultar la bitácora. <!-- permiso: core.bitacora.consultar -->

## Si algo sale mal

| Mensaje exacto | Qué significa | Qué hacer |
|---|---|---|
| «El periodo es demasiado largo para consultarlo en pantalla. Acórtelo.» <!-- error: rep.periodo.excede_maximo --> | El periodo pasa del máximo en pantalla | Acórtelo o expórtelo |
| «La fecha final es anterior a la inicial.» <!-- error: rep.periodo.invertido --> | Las fechas están al revés | Corrija **Desde** o **Hasta** |
| «Falta una de las fechas del periodo.» <!-- error: rep.periodo.requerido --> | Falta **Desde** o **Hasta** | Escriba las dos fechas |
| «La consulta tardó demasiado. Acote el periodo o exporte el reporte.» <!-- error: rep.consulta.demasiado_amplia --> | La consulta pasó del tiempo máximo | Acorte el periodo o exporte |
| «Revise los filtros: alguno no es válido para este reporte.» <!-- error: core.datos_invalidos --> | Un filtro o el orden elegido no sirve para este reporte. Sucede al ordenar por una columna de personas, por **Caja**, por **Importe de la última compra**, por **Descripción**, **Valor solicitado** o **Unidad** en Excepciones, o por un rango de días en Antigüedad | Si fue al ordenar, la tabla desaparece: seleccione **Todos los reportes** y abra de nuevo el reporte. Si no, corrija el filtro |
| «Una fecha o un número del filtro no se entiende. Revíselos.» <!-- error: core.peticion_mal_formada --> | Fecha o número mal escrito | Escriba la fecha como AAAA-MM-DD y solo dígitos en los números |
| «No tiene permiso para este reporte o para lo que usted pidió.» <!-- error: core.permiso.denegado --> | Falta un permiso | Pida el permiso a quien administra los usuarios |
| «El módulo de este reporte no está habilitado.» <!-- error: core.modulo.deshabilitado --> | La sucursal no usa ese módulo | Avise a quien administra el sistema |
| «El reporte, el filtro o la exportación no existe.» <!-- error: core.no_existe --> | Lo que pidió ya no existe | Regrese a la lista de reportes |
| «El filtro contiene más de una moneda y no se suman monedas.» <!-- error: rep.moneda.mezclada --> | Hay importes en monedas distintas | Cambie el filtro |
| «Hay un turno abierto en el periodo: este desglose se consulta después del corte.» <!-- error: rep.ventas.turnos_abiertos --> | Al agrupar ventas por forma de pago hay un turno sin cortar | Consulte después del corte o elija otro periodo |
| «Aún no hay rangos de antigüedad configurados.» <!-- error: rep.antiguedad.sin_rangos --> | No se han definido los rangos de días | Pida a quien administra el sistema que los configure |
| «El reporte tiene demasiadas filas para un archivo. Acote el periodo o los filtros.» <!-- error: rep.exportacion.demasiadas_filas --> | El archivo pasaría del máximo: 200,000 filas en hoja de cálculo o 5,000 en PDF, de fábrica | Acorte el periodo, filtre o use la hoja de cálculo |
| «Ya tiene varias exportaciones en curso. Espere a que terminen.» <!-- error: rep.exportacion.demasiadas_en_curso --> | Ya hay 3 en preparación | Espere a que termine alguna |
| «El archivo todavía se está preparando.» <!-- error: rep.exportacion.no_lista --> | Aún no está listo | Espere y vuelva a intentar |
| «El archivo caducó. Vuelva a pedirlo.» <!-- error: rep.exportacion.caducada --> | Pasó el plazo de conservación | Expórtelo de nuevo desde el reporte |
| «El servidor estaba ocupado y no pudo terminar: vuelva a intentarlo.» <!-- error: core.operacion.reintentable --> | El servidor estaba ocupado | Seleccione **Reintentar** |

En **Mis exportaciones**, un archivo con estado **Falló** muestra el motivo:

| Mensaje exacto | Qué hacer |
|---|---|
| «El reporte tiene más filas de las que admite una exportación.» | Acorte el periodo o filtre |
| «El módulo de este reporte no está habilitado.» <!-- error: core.modulo.deshabilitado --> | Avise a quien administra el sistema |
| «La persona que pidió la exportación ya no está activa.» <!-- error: rep.exportacion.usuario_inactivo --> | Pídala con un usuario activo |
| «La persona perdió el permiso o la sucursal del reporte antes de generarlo.» <!-- error: rep.exportacion.permiso_perdido --> | Revise sus permisos |
| «No se pudo generar el archivo después de varios intentos.» <!-- error: rep.exportacion.intentos_agotados --> | Pídalo de nuevo; si se repite, avise a soporte |
| «No se pudo generar el archivo.» | Pídalo de nuevo; si se repite, avise a soporte |

## Relacionado

- [Referencia de pantallas](referencia.md)
