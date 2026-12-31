# Cargar saldos iniciales

## Para qué sirve

Pasa al sistema lo que los clientes deben o tienen a favor en el sistema anterior, un renglón por documento. Primero se simula (no se escribe nada) y al aplicar se aplica todo o nada.

## Quién lo hace y qué permiso necesita

Quien tenga el permiso Cargar saldos iniciales de cartera, consultarlos y pedir su reversa.

## Antes de empezar

- Los clientes deben existir en el sistema, con la misma clave que se usó al importarlos.
- Tenga del sistema anterior los totales por cobrar y a favor a la fecha de corte.

## Pasos

1. En **Crédito**, elija **Saldos iniciales** (`/credito/saldos-iniciales`).
2. Oprima **Descargar plantilla** y llénela. La plantilla se llama `plantilla-saldos-iniciales.csv`.
3. Guárdela solo como **.csv** (hasta 5,000 filas y 5 MB). No la guarde como libro de Excel. En Excel: Archivo, Guardar como, «CSV UTF-8 (delimitado por comas)».
4. Escriba la **Fecha de corte (AAAA-MM-DD)** y elija el **Archivo de la plantilla (.csv)**.
5. Oprima **Simular** y revise el resultado: filas correctas, con error y con advertencia, y los totales. Corrija los errores en el archivo y simule otra vez.

   ![Carga de saldos iniciales con su simulación](imagenes/06-saldos-iniciales.png)

6. En **Totales de control**, escriba el **Total por cobrar del sistema anterior**, el **Total a favor del sistema anterior (0 si no hay)** y, si su reporte los da, el número de cargos y de saldos a favor. El sistema no los rellena.
7. Oprima **Aplicar**. Aparece **Saldos aplicados**.

### Columnas de la plantilla

| Columna | Qué lleva |
|---|---|
| `cliente` | Clave externa del cliente, la misma de la importación |
| `tipo` | «cargo» (lo que debe) o «favor» (saldo a su favor) |
| `referencia` | Folio del documento en el sistema anterior, hasta 40 |
| `fecha_documento` | AAAA-MM-DD, la original. Obligatoria en cargo; vacía en favor |
| `vence` | AAAA-MM-DD, el vencimiento original. Obligatorio en cargo; vacío en favor |
| `saldo` | Pendiente a la fecha de corte, mayor que cero, punto decimal, dos decimales |
| `observaciones` | Opcional, hasta 200. Sin datos fiscales ni personales |

### Revisar y revertir una carga

1. En **Cargas de saldos iniciales** filtre por **Estado de la carga**, **Desde** y **Hasta**.
2. Haga doble clic o **Enter** en una carga para ver sus totales, el resumen por cliente, los errores, las advertencias y las partidas.
3. Para corregir, oprima **Revertir la carga** (toda) o **Revertir** en una partida. Elija el **Motivo de la reversa** y confirme con **Revertir**. Se necesita que otra persona con permiso de Autorizar la reversa de saldos iniciales la autorice.

Solo se revierte si nadie aplicó nada sobre esos saldos. Los motivos de reversa los da de alta el administrador; sin ellos no se revierte.

## Si algo sale mal

| Mensaje exacto | Qué significa | Qué hacer |
|---|---|---|
| «Escriba la fecha de corte como AAAA-MM-DD.» | Fecha mal escrita | Corríjala |
| «La fecha de corte no puede ser posterior a hoy.» | Fecha futura | Use una de hoy o anterior |
| «El archivo no es válido: revise el formato, los encabezados y las columnas.» | No respeta la plantilla | Vuelva a la plantilla |
| «El archivo es demasiado grande: hasta 5,000 filas y 5 MB. Divídalo en varios.» | Archivo muy grande | Divídalo |
| «El archivo tiene filas con error. No se escribió ninguna partida.» | Hay errores por fila | Corrija y simule otra vez |
| «Antes de aplicar hay que simular este archivo.» | No se simuló | Oprima **Simular** |
| «La simulación ya no sirve para este archivo y esta fecha de corte. Simule otra vez.» | Cambió el archivo o la fecha | Simule otra vez |
| «Escriba los totales de control del sistema anterior.» | Faltan totales | Escríbalos |
| «Los totales de control no coinciden con la suma del archivo. No se escribió nada.» | No cuadra | Revise el archivo y los totales; la pantalla muestra ambos |
| «No hay un cliente de la empresa con esa clave.» <!-- error: fin.saldo_inicial.cliente_no_encontrado --> | Clave desconocida | Corrija la clave |
| «La fecha del documento es posterior a la fecha de corte.» <!-- error: fin.saldo_inicial.fecha_posterior_al_corte --> | Fecha mal puesta | Corríjala |
| «El vencimiento es anterior a la fecha del documento.» <!-- error: fin.saldo_inicial.vence_anterior --> | Vencimiento mal puesto | Corríjalo |
| «La misma referencia de este cliente y tipo ya está antes en el archivo.» <!-- error: fin.saldo_inicial.referencia_repetida --> | Renglón repetido | Quítelo |
| «Esa partida ya está cargada. Para corregirla, reviértala primero.» <!-- error: fin.saldo_inicial.ya_cargado --> | Ya existe | Revierta antes |
| «Ya se aplicó algo sobre estos saldos. Primero revierta esos abonos o aplicaciones.» | Hay abonos sobre ellos | Revierta lo que la pantalla lista en «Revierta antes» |
| «Eso ya no se puede revertir: la carga no está aplicada o la partida ya estaba revertida.» | Ya no procede | Revise el estado |
| «No sabemos si se aplicó. Reintente: se vuelve a enviar exactamente lo mismo.» | Se perdió la respuesta | Oprima **Reintentar** |

## Relacionado

- [Ver lo que se debe y el estado de cuenta](05-estado-de-cuenta-y-por-cobrar.md)
- [Referencia: Saldos iniciales](referencia.md#saldos-iniciales)
