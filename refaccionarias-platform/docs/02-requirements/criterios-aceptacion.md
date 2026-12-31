# Criterios de aceptación

Fase 2 — 2026-11-29 — Estado del documento: borrador para aprobación

Criterios en Gherkin para las reglas y flujos que deciden si las Entregas 1 y 2 se aceptan. Cada escenario tiene identificador `AC-MOD-nn` y cita el requisito y la regla que verifica. Las historias de usuario (`07-backlog`) y los casos de prueba (`09-testing/casos-prueba.md`) los referencian; no se repiten allí.

Los valores concretos (porcentajes, plazos, importes) son datos de ejemplo para que el escenario sea ejecutable; no son decisiones de negocio.

## 1. Núcleo y dispositivos

```gherkin
# AC-CORE-01 — FR-CORE-018, BR-CORE-001, BR-CORE-002
Escenario: Un usuario no ve datos de otra sucursal
  Dado un usuario asignado solo a la sucursal "Centro"
  Y una venta registrada en la sucursal "Norte"
  Cuando el usuario consulta esa venta por su identificador
  Entonces el sistema responde que no existe
  Y la bitácora no registra una consulta exitosa

# AC-CORE-02 — FR-CORE-018, BR-CORE-002
Escenario: La sucursal se toma de la sesión
  Dado un cajero con sesión en la sucursal "Centro"
  Cuando envía una venta indicando en los datos la sucursal "Norte"
  Entonces la venta se registra en "Centro" o se rechaza
  Y nunca se registra en "Norte"

# AC-CORE-03 — FR-CORE-009, BR-CORE-004, BR-CORE-011
Escenario: Autorización de una excepción por otro usuario
  Dado un vendedor con límite de descuento manual de 5 %
  Y un supervisor con permiso de autorizar descuentos hasta 15 %
  Cuando el vendedor aplica 10 % a una línea y el supervisor lo autoriza con sus credenciales
  Entonces la línea queda con 10 %
  Y se registra solicitante, autorizador, motivo, fecha y hora

# AC-CORE-04 — BR-CORE-011
Escenario: Nadie autoriza su propia excepción
  Dado un supervisor que captura una venta con un descuento sobre su límite manual
  Y el parámetro de autoautorización apagado
  Cuando intenta autorizarla con sus propias credenciales
  Entonces el sistema la rechaza e indica que se requiere otro autorizador

# AC-CORE-05 — FR-CORE-010, BR-CORE-003, BR-CORE-012
Escenario: La acción sensible queda en bitácora
  Cuando un administrador cambia el precio de un producto de 100.00 a 120.00
  Entonces la bitácora contiene usuario, terminal, fecha y hora, entidad, valor anterior 100.00 y valor nuevo 120.00
  Y no existe ninguna operación disponible para modificar o borrar ese registro

# AC-CORE-06 — FR-CORE-013, BR-CORE-006
Escenario: Folios consecutivos con ventas simultáneas
  Dadas 50 ventas confirmadas al mismo tiempo desde 5 terminales de la misma sucursal y serie
  Entonces los 50 folios son distintos y consecutivos

# AC-CORE-07 — FR-CORE-014, BR-CORE-008
Escenario: No se habilita un módulo sin sus dependencias
  Dada una empresa sin el módulo de ventas habilitado
  Cuando el administrador intenta habilitar el módulo de taller con cobro integrado
  Entonces el sistema lo impide y lista las dependencias faltantes

# AC-CORE-08 — FR-CORE-015, BR-CORE-008
Escenario: Deshabilitar un módulo no borra datos
  Dada una sucursal con órdenes de servicio entregadas
  Cuando el administrador deshabilita el módulo de taller
  Entonces no se pueden abrir órdenes nuevas
  Y las órdenes anteriores siguen visibles en la ficha del cliente
  Y los documentos de venta originados en ellas no cambian

# AC-SYN-01 — FR-SYN-003, BR-SYN-001
Escenario: Terminal no autorizada
  Dado un usuario válido en un equipo sin enrolar
  Cuando intenta iniciar una venta
  Entonces el sistema lo rechaza por terminal no autorizada

# AC-SYN-02 — FR-SYN-002, BR-SYN-002
Escenario: El código de enrolamiento vence y es de un solo uso
  Dado un código de enrolamiento generado hace 16 minutos
  Cuando una terminal intenta usarlo
  Entonces el enrolamiento se rechaza
  Y un código ya usado tampoco se acepta

# AC-SYN-03 — FR-SYN-002, NFR-DIS-01
Escenario: Enrolar sin internet
  Dada una sucursal sin conexión a internet
  Cuando el administrador genera un código en el servidor de la sucursal y la terminal lo captura
  Entonces la terminal queda activa

# AC-CORE-09 — FR-CORE-006, BR-CORE-001
Escenario: El administrador consulta el historial de accesos de un usuario
  Dado un usuario que entró una vez y falló otra con contraseña equivocada
  Cuando un administrador de la empresa consulta su historial
  Entonces ve los dos registros, el más reciente primero, con resultado, motivo, sucursal, terminal y hora
  Y no ve ninguna contraseña ni token

# AC-CORE-10 — FR-CORE-017, FR-CORE-022
Escenario: Una tarea vencida llega a la bandeja una sola vez
  Dada una tarea de CRM que vence y cuyo responsable tiene la aplicación abierta
  Cuando la tarea programada de recordatorios se ejecuta dos veces el mismo día
  Entonces el responsable ve un solo aviso en su bandeja
  Y el contador de no leídos aumenta en uno

# AC-CORE-11 — FR-CORE-017, BR-CORE-002
Escenario: Un aviso a un rol lo ven todos los del rol y se marca leído por separado
  Dado un aviso dirigido a un rol de una sucursal y dos usuarios activos con ese rol en ella
  Cuando uno de ellos lo marca como leído
  Entonces para ese usuario deja de contar como no leído
  Y el otro usuario lo sigue viendo como no leído
  Y un usuario de otra sucursal no lo ve
```

## 2. Terceros y catálogo

```gherkin
# AC-TER-01 — FR-TER-001, FR-TER-008, BR-TER-001
Escenario: Un proveedor que también es cliente no se duplica
  Dado un tercero con rol de proveedor e identificador fiscal "ABC010101AB1"
  Cuando un vendedor intenta dar de alta un cliente con el mismo identificador fiscal
  Entonces el sistema muestra el tercero existente
  Y permite agregarle el rol de cliente sin crear otra ficha

# AC-TER-02 — FR-TER-012, BR-TER-004
Escenario: La unidad conserva su historial al cambiar de propietario
  Dada una unidad con 3 órdenes de servicio a nombre del cliente A
  Cuando se registra el cambio de propietario al cliente B
  Entonces el expediente de la unidad muestra las 3 órdenes
  Y la lista de unidades activas del cliente A ya no la incluye

# AC-CAT-01 — FR-CAT-009, BR-CAT-002
Escenario: El cambio de precio no altera lo ya emitido
  Dada una cotización vigente con un producto a 100.00
  Y una venta de ayer del mismo producto a 100.00
  Cuando el precio de lista cambia a 120.00
  Entonces la cotización sigue en 100.00 hasta vencer
  Y la venta de ayer muestra 100.00
  Y una venta nueva toma 120.00

# AC-CAT-02 — FR-CAT-013, BR-CAT-001
Escenario: La importación con errores no aplica nada
  Dado un archivo de 100 productos con 2 códigos repetidos
  Cuando se importa
  Entonces no se crea ningún producto
  Y el reporte indica las 2 filas con error

# AC-AUT-01 — FR-AUT-007, BR-AUT-003
Esquema del escenario: Búsqueda por número normalizado
  Dado un producto con número de parte "DDNC9911"
  Cuando el vendedor busca "<texto>"
  Entonces el producto aparece en los resultados
  Ejemplos:
    | texto      |
    | DDNC-9911  |
    | ddnc 9911  |
    | DDNC9911   |

# AC-AUT-02 — FR-AUT-006, BR-AUT-001
Escenario: La compatibilidad no se infiere del nombre
  Dado un producto llamado "Muelle trasero modelo X" sin aplicaciones registradas
  Cuando el vendedor navega al vehículo "modelo X" y pide muelles traseros
  Entonces el producto no aparece como compatible

# AC-AUT-03 — FR-AUT-009, BR-AUT-002
Escenario: Motor obligatorio
  Dado un tipo de parte que depende del motor
  Cuando el vendedor eligió marca, modelo y año pero no motor
  Entonces el sistema pide el motor antes de listar partes

# AC-AUT-04 — FR-AUT-003, BR-AUT-005
Escenario: Una versión parcial del catálogo no se activa
  Dada la versión 3 del catálogo activa
  Cuando la importación de la versión 4 se interrumpe a la mitad
  Entonces la versión 3 sigue activa y completa
  Y reimportar la versión 4 no duplica registros
```

## 3. Inventarios y compras

```gherkin
# AC-INV-01 — FR-INV-002, BR-INV-001
Escenario: Un movimiento no se edita
  Dado un movimiento de entrada de 10 piezas registrado por error
  Cuando el almacenista lo corrige
  Entonces existe un movimiento compensatorio de salida de 10 que referencia al original
  Y el movimiento original no cambió

# AC-INV-02 — FR-INV-004, BR-INV-002, NFR-INT-03
Escenario: El saldo coincide con los movimientos
  Dada cualquier secuencia de entradas, salidas, reservas y traspasos
  Cuando se ejecuta la verificación de saldos
  Entonces el saldo de cada producto y almacén es igual a la suma de sus movimientos

# AC-INV-03 — FR-INV-006, BR-INV-004
Escenario: La reserva reduce el disponible, no la existencia
  Dado un producto con existencia 10 y sin reservas
  Cuando un documento reserva 4
  Entonces la existencia es 10, lo reservado 4 y lo disponible 6

# AC-INV-04 — NFR-INT-05, FR-VEN-005
Escenario: Dos terminales venden la última pieza
  Dado un producto con disponible 1 y la venta en negativo apagada
  Cuando dos terminales confirman a la vez una venta de 1 pieza
  Entonces una venta se confirma y la otra recibe aviso de faltante
  Y la existencia final es 0

# AC-INV-05 — FR-INV-017, BR-INV-009, NFR-INT-02
Escenario: La misma solicitud no descuenta dos veces
  Dada una venta confirmada que generó una salida de 2 piezas
  Cuando la terminal reenvía la misma confirmación con la misma clave
  Entonces el sistema devuelve la venta ya registrada
  Y sigue existiendo una sola salida de 2 piezas

# AC-INV-06 — FR-INV-014, BR-INV-006
Escenario: Venta en negativo apagada por defecto
  Dada una sucursal con el parámetro de venta en negativo apagado
  Cuando un vendedor intenta vender 1 pieza de un producto con disponible 0
  Entonces el sistema no ofrece autorizar la salida

# AC-INV-07 — FR-INV-009, BR-INV-005
Escenario: Diferencia de conteo con autorización
  Dado un conteo que encuentra 8 piezas donde el sistema tiene 10
  Cuando el supervisor autoriza la diferencia
  Entonces se genera un ajuste de −2 con folio y referencia al conteo
  Y quien contó no pudo ser quien autorizó

# AC-INV-08 — FR-INV-013, BR-INV-007
Escenario: Mercancía en tránsito
  Dado un traspaso enviado de 5 piezas del almacén A al B
  Cuando aún no se recibe en B
  Entonces la existencia de A bajó 5, el disponible de B no cambió y hay 5 en tránsito hacia B

# AC-INV-09 — FR-INV-012, BR-INV-008
Escenario: Costo promedio ponderado
  Dado un producto con existencia 10 a costo promedio 100.00
  Cuando se reciben 10 piezas a 120.00
  Entonces el costo promedio es 110.00
  Y el costo registrado en las ventas anteriores no cambia

# AC-INV-10 — FR-INV-009, BR-INV-005
Escenario: Una venta después de contar no es un sobrante
  Dado un conteo abierto de un producto con existencia 10
  Y se capturan 10 piezas
  Cuando se venden 2 y después se cierra el conteo
  Entonces la diferencia de la línea es 0
  Y la existencia sigue en 8

# AC-INV-11 — FR-INV-005, BR-INV-001, BR-INV-002
Escenario: Una diferencia de saldo se ve y se reconcilia sin tocar movimientos
  Dado un producto cuyos movimientos suman 10 y cuyo saldo guardado, alterado por la prueba, dice 12
  Cuando se ejecuta la verificación
  Entonces la pantalla muestra la diferencia: guardado 12, según movimientos 10
  Cuando un usuario con permiso la recalcula con un motivo
  Entonces el saldo queda en 10 y los movimientos no cambiaron
  Y la bitácora guarda quién, cuándo, el motivo, 12 y 10

# AC-INV-12 — FR-INV-013, BR-INV-001, BR-INV-007
Escenario: Traspaso entre sucursales de extremo a extremo
  Dados 5 piezas de un producto en la sucursal A y ninguna en la sucursal B, de la misma empresa
  Cuando A autoriza y envía un traspaso de 5 piezas hacia B, el central lo relaya y B recibe las 5
  Entonces A tiene 0, B tiene 5 y no queda nada en tránsito
  Y la salida de A y la entrada de B llevan el mismo folio de traspaso
  Y recibir dos veces el mismo evento no duplica la entrada

# AC-INV-13 — FR-INV-013, BR-INV-007, BR-INV-008
Escenario: Lo enviado se conserva entre origen, tránsito y destino
  Dado un traspaso enviado de 10 piezas del que el destino ha recibido 6 en buen estado y 1 dañada
  Cuando se suman el saldo del origen, lo que sigue en tránsito y el saldo del destino
  Entonces el total es el mismo que antes de enviar, con la pieza dañada y la que falta como diferencia
  Y la entrada en el destino se hizo al costo con que salió del origen

# AC-INV-14 — FR-INV-016
Escenario: La existencia en red muestra la fecha de cada sucursal
  Dado un producto con existencia en dos sucursales, una con su dato de hace unos minutos y otra con su dato del día anterior
  Cuando un vendedor consulta la existencia en red
  Entonces cada sucursal aparece con su fecha de corte
  Y la respuesta no trae costos ni la existencia de la sucursal propia

# AC-COM-01 — FR-COM-003, BR-COM-002
Escenario: Recepción parcial
  Dada una compra de 20 piezas
  Cuando se reciben 12
  Entonces entran 12 a existencia y la compra queda con 8 pendientes
  Y recibir 9 más requiere autorización
```

### 3.1 Ola V1-b: requisición, orden, documento del proveedor y cuentas por pagar (SC-030, DEC-238)

SPEC-COM-002 y SPEC-FIN-002. Los importes son de ejemplo, no datos del negocio; el límite del rol y la tolerancia son datos pendientes del negocio (AC-V1B-04, 05, 10 usan valores de ejemplo). Cada criterio se comprueba con una prueba que pasa o falla.

```gherkin
# AC-V1B-01 — FR-COM-006
Dado un almacenista con com.requisicion.registrar
Cuando registra una requisición de 10 piezas del concepto A
Entonces queda con folio de la serie com.requisicion, estado "registrada", pendiente 10
Y la respuesta no trae ningún campo de costo

# AC-V1B-02 — FR-COM-006
Dada una requisición de 10 piezas de A
Cuando una orden cita 6 de esa línea y otra orden cita 4
Entonces la requisición pasa a "enAtencion" tras la primera y a "atendida" tras la segunda
Y si se cancela la segunda orden vuelve a "enAtencion" con pendiente 4

# AC-V1B-03 — FR-COM-007
Dadas tres cotizaciones vigentes de A: P1 a 100.0000 en 5 días, P2 a 95.0000 en 9 días, P3 vencida a 90.0000
Cuando el comprador consulta la comparación de A
Entonces P2 está marcado como menor costo y P1 como menor plazo
Y P3 aparece como vencida y sin marca
Y el sistema no crea ninguna orden

# AC-V1B-04 — BR-COM-004
Dado un gerente con límite 5,000.00 en com.compra.autorizar
Cuando confirma una orden de 4,800.00 sin impuestos
Entonces la orden queda "autorizada" sin solicitud de autorización y la bitácora lo registra

# AC-V1B-05 — BR-COM-004, BR-CORE-004, BR-CORE-011
Dado un comprador sin límite
Cuando confirma una orden de 4,800.00
Entonces recibe 428 con accion "com.compra.autorizar", valorSolicitado 4800.00 y limiteUsuario 0
Y la orden sigue en "borrador"
Y el mismo comprador no puede aprobar la solicitud
Y al reenviar con la autorización aprobada por el administrador la orden queda "autorizada"

# AC-V1B-06 — RP-COM-02
Dada una orden "autorizada"
Cuando el comprador cambia una cantidad
Entonces vuelve a "borrador" sin autorización
Y reenviar confirmar con la autorización anterior responde 422 core.autorizacion.no_valida

# AC-V1B-07 — FR-COM-008
Dada una orden "autorizada" de 10 piezas de A a 100.0000
Cuando se envía
Entonces queda "enviada" y en la misma transacción nace una compra "registrada" con orden_id y las mismas líneas
Y la sugerencia de compra de A cuenta 10 como pendiente de recibir

# AC-V1B-08 — BR-COM-002, BR-COM-005 (sin cambio)
Dada la compra de una orden enviada de 10 piezas
Cuando el almacén recibe 6
Entonces la orden muestra estadoRecepcion "parcial" y pendiente 4
Y la existencia y el costo promedio cambian como en AC-INV-09
Y recibir 5 más pide la autorización de recibir de más de SPEC-COM-001

# AC-V1B-09 — FR-FIN-007, RP-COM-04
Dadas dos recepciones del proveedor P con importeRecibido 600.00 y 400.00 y FIN habilitado
Cuando el administrativo registra la factura F-1 con subtotal 1,000.00, impuestos 160.00 y vence en 30 días
Entonces nace un documento por pagar de 1,160.00, saldo 1,160.00, con ese vencimiento
Y una segunda factura que cite cualquiera de esas recepciones responde 422 com.documento_proveedor.origen_ya_documentado

# AC-V1B-10 — RP-COM-05 (tolerancia sin valor = 0)
Dada una recepción con importeRecibido 1,000.00
Cuando la factura trae subtotal 1,010.00
Entonces responde 428 con accion "com.documento_proveedor.autorizar_diferencia" y valorSolicitado 10.00
Y no se crea documento por pagar hasta reenviar con la autorización

# AC-V1B-11 — BR-FIN-004
Dado un documento por pagar
Cuando se intenta PUT, PATCH o DELETE sobre él o enviar "saldo" en cualquier cuerpo
Entonces responde 405 o 422 y el saldo no cambia

# AC-V1B-12 — DN-19
Cuando el administrativo fija fechaProgramada a un documento
Entonces aparece en GET /fin/por-pagar?programadoHasta=<esa fecha> y su saldo no cambia

# AC-V1B-13 — BR-FIN-003
Dados documentos de P por 500.00 (vence antes) y 300.00
Cuando se registra un pago de 600.00 sin aplicaciones
Entonces los saldos quedan 0.00 y 200.00 y el primero "saldado"

# AC-V1B-14 — UC-FIN-03
Dado que P debe 800.00 en total
Cuando se registra un pago de 900.00
Entonces responde 422 fin.pago_proveedor.excede_adeudo con adeudo 800.00 y no se guarda nada

# AC-V1B-15 — concurrencia y RP-FIN-04
Dado un documento con saldo 500.00
Cuando dos pagos explícitos de 400.00 al mismo documento llegan a la vez
Entonces uno queda y el otro responde 422 fin.pago_proveedor.excede_saldo; el saldo final es 100.00
Y revertir el pago que quedó exige autorización de otra persona y deja el saldo en 500.00

# AC-V1B-16 — FR-FIN-008, DN-14
Dada una devolución con nota de crédito capturada por 116.00
Cuando el administrativo aplica 116.00 a un documento con saldo 1,160.00
Entonces el documento queda en 1,044.00 y el saldo a favor en 0.00

# AC-V1B-17 — estado de cuenta
Entonces el estado de cuenta de P muestra cargo 1,160.00, saldo a favor 116.00 y saldo final 1,044.00
Y la suma de documentos menos aplicaciones es igual al saldo final

# AC-V1B-18 — DN-17
Dada una plantilla con dos partidas de P
Cuando se simula y se aplica
Entonces nacen dos documentos por pagar con origen de carga inicial y la carga se puede revertir sin pagos
```

## 4. Ventas, caja y finanzas

```gherkin
# AC-VEN-01 — FR-VEN-007, BR-VEN-004 (reescrito para E1: DEC-204, SC-021)
Escenario: Solo se aplica el mayor descuento
  Dado un cliente con 8 % de descuento vigente
  Y un vendedor con permiso de descuento manual
  Cuando captura un descuento manual de 12 % en la línea, con la autorización que exija su límite
  Entonces la línea tiene un solo descuento de 12 % de tipo manual
  Y los dos porcentajes no se suman
  Cuando en su lugar captura un descuento manual de 5 %
  Entonces la línea tiene un solo descuento de 8 % de tipo cliente

# AC-VEN-02 — FR-VEN-007, BR-VEN-005
Escenario: Descuento de cliente fuera de vigencia
  Dado un cliente cuyo descuento venció ayer
  Cuando se le vende hoy
  Entonces la línea no lleva descuento de cliente

# AC-VEN-03 — FR-VEN-008, BR-VEN-006
Escenario: Precio bajo el margen mínimo
  Dado un producto con costo 80.00 y margen mínimo de 20 %
  Cuando el vendedor captura un precio de 90.00
  Entonces el sistema pide autorización con motivo
  Y sin autorización la línea no se confirma

# AC-VEN-04 — FR-VEN-005, BR-VEN-008, NFR-INT-01
Escenario: La venta se confirma completa o no se confirma
  Dada una venta de 3 líneas en proceso de confirmación
  Cuando ocurre una falla después de registrar el pago y antes de la última salida de inventario
  Entonces no existe venta, pago ni movimiento alguno de esa operación

# AC-VEN-05 — FR-VEN-004, BR-VEN-007
Escenario: La venta guarda copia de los datos
  Dada una venta de un producto llamado "Muelle delantero 3 hojas"
  Cuando después se renombra el producto
  Entonces la venta y su reimpresión conservan el nombre original

# AC-VEN-06 — FR-VEN-002, BR-VEN-002
Escenario: Cotización convertida sin recaptura
  Dada una cotización vigente de 4 líneas
  Cuando el vendedor la convierte en venta
  Entonces la venta tiene las mismas 4 líneas con los mismos precios y descuentos
  Y la cotización queda como convertida con referencia a la venta

# AC-VEN-07 — FR-VEN-006, BR-VEN-003
Escenario: Faltante sin decidir
  Dada una venta con una línea de 5 piezas y disponible 3
  Cuando el cajero intenta cobrar
  Entonces el sistema exige decidir: vender 3, quitar la línea u otra opción habilitada

# AC-VEN-08 — FR-VEN-009, BR-VEN-009
Escenario: Cancelación con reversa
  Dada una venta confirmada de 2 piezas pagada en efectivo
  Cuando el supervisor autoriza su cancelación con motivo
  Entonces existe una entrada de 2 piezas que referencia la salida original
  Y existe la devolución del pago en el turno actual
  Y la venta conserva su folio con estado cancelada

# AC-VEN-09 — FR-VEN-010, BR-VEN-013
Escenario: No se devuelve más de lo vendido
  Dada una venta de 4 piezas con 3 ya devueltas
  Cuando se intenta devolver 2
  Entonces el sistema lo rechaza e indica que solo queda 1 por devolver

# AC-VEN-10 — FR-VEN-014, BR-VEN-011
Escenario: Línea surtida por su origen
  Dado un documento de venta con una línea marcada como surtida por su documento de origen
  Cuando se confirma y se cobra
  Entonces no se genera ningún movimiento de inventario por esa línea

# AC-POS-01 — FR-POS-001, BR-POS-001
Escenario: Sin turno no se cobra
  Dado un cajero sin turno abierto
  Cuando intenta cobrar una venta
  Entonces el sistema le pide abrir turno

# AC-POS-02 — FR-POS-007, BR-POS-003
Escenario: Corte con diferencia
  Dado un turno con efectivo esperado de 5,000.00
  Cuando el cajero declara 4,950.00
  Entonces el corte registra una diferencia de −50.00
  Y si supera la tolerancia requiere autorización para cerrar

# AC-POS-03 — FR-POS-004, BR-POS-002
Escenario: Pago con tarjeta sin referencia
  Cuando el cajero registra un pago con tarjeta sin capturar la referencia de aprobación
  Entonces el pago no se confirma

# AC-POS-04 — FR-POS-004, US-POS-002 (cambio; antes AC-POS-03 en la historia, DEC-194)
Escenario: Pago en efectivo con cambio
  Dado un total de 1,814.24
  Cuando el cajero registra un pago en efectivo de 2,000.00
  Entonces el cambio es 185.76

# AC-FIN-01 — FR-FIN-002, BR-FIN-002
Escenario: Crédito excedido
  Dado un cliente con límite 10,000.00 y saldo 9,500.00
  Cuando se intenta una venta a crédito de 1,000.00
  Entonces el sistema la detiene y pide autorización o pago de contado

# AC-FIN-02 — FR-FIN-001, BR-FIN-001
Escenario: Crédito compartido en la empresa
  Dado un cliente con límite 10,000.00 en la empresa
  Y un saldo de 6,000.00 generado en la sucursal "Centro"
  Cuando compra a crédito en la sucursal "Norte"
  Entonces su crédito disponible es 4,000.00

# AC-FIN-03 — FR-FIN-004, BR-FIN-003
Escenario: Abono aplicado a documentos
  Dado un cliente con dos documentos por cobrar de 500.00 y 300.00
  Cuando abona 600.00 y lo aplica al primero y parte al segundo
  Entonces los saldos quedan en 0.00 y 200.00

# AC-FIS-01 — FR-FIS-004, BR-FIS-002
Escenario: Un documento se factura una sola vez
  Dada una venta ya facturada
  Cuando se solicita facturarla de nuevo o se reintenta el timbrado
  Entonces el sistema devuelve la factura existente y no emite otra

*Nota a AC-FIS-01 (2026-12-30):* sin cambio de comportamiento; la elegibilidad del descuento por liquidación de crédito (SPEC-FIN-001 §15) depende de este estado: una venta ya facturada, individualmente o en una factura global timbrada, o con solicitud pendiente, no recibe descuento (DEC-349, IT-1348, contrato C7). La facturación sigue siendo por documento; no se introduce facturación parcial.

# AC-FIS-02 — FR-FIS-005, BR-FIS-001
Escenario: Sin datos fiscales la venta no se detiene
  Dado un cliente sin datos fiscales válidos
  Cuando compra y paga
  Entonces la venta se confirma
  Y queda incluida en la factura global del periodo

# AC-FIS-03 — FR-FIS-008, BR-FIS-004
Escenario: Timbrado sin conexión
  Dada una sucursal sin internet
  Cuando se solicita la factura de una venta
  Entonces la solicitud queda en la cola de timbrado
  Y al volver la conexión se timbra una sola vez, en orden
```

## 5. CRM

```gherkin
# AC-CRM-01 — FR-CRM-002, BR-CRM-002
Escenario: Una tarea necesita responsable y fecha
  Cuando un vendedor crea una tarea sin fecha compromiso
  Entonces el sistema no la guarda

# AC-CRM-02 — FR-CRM-005
Escenario: Cotizaciones por vencer
  Dado un vendedor con una cotización que vence mañana y sin seguimiento registrado
  Cuando abre su lista de seguimiento
  Entonces la cotización aparece marcada como por vencer

# AC-CRM-03 — FR-CRM-001, D-15 §3.2 B
Escenario: El CRM funciona sin inventarios
  Dada una empresa con los módulos de terceros y CRM habilitados y sin inventarios
  Cuando un usuario registra una interacción y una tarea sobre un cliente
  Entonces ambas se guardan y se consultan sin error

# AC-CRM-04 — FR-CRM-009, BR-CRM-001
Escenario: El prospecto convertido conserva su historia
  Dado un prospecto con interacciones y una oportunidad abierta
  Cuando un vendedor lo convierte en cliente
  Entonces el mismo tercero agrega el rol de cliente y no se crea otra ficha
  Y las interacciones y la oportunidad siguen enlazadas a él

# AC-CRM-05 — FR-CRM-010, BR-CRM-003
Escenario: Perder una oportunidad exige motivo
  Dada una oportunidad abierta
  Cuando un vendedor la marca como perdida sin motivo
  Entonces el sistema no la guarda como perdida y responde con el error de motivo requerido

# AC-CRM-06 — FR-CRM-011, FR-CRM-010
Escenario: El embudo suma por etapa
  Dadas tres oportunidades abiertas en una etapa, dos con moneda MXN y una con otra moneda
  Cuando el gerente abre el embudo
  Entonces la etapa muestra el conteo y los totales por moneda, sin convertir entre monedas

# AC-CRM-07 — FR-CRM-012
Escenario: Un segmento devuelve los terceros esperados
  Dado un segmento guardado con criterios de clasificación y zona
  Cuando el gerente consulta sus terceros
  Entonces la lista trae solo los terceros de la empresa que cumplen ambos criterios

# AC-CRM-08 — FR-CRM-003, FR-CORE-017
Escenario: Aviso por bandeja al vencer una tarea
  Dada una tarea con fecha compromiso que vence hoy y un responsable asignado
  Cuando se ejecuta la revisión diaria de tareas
  Entonces el responsable recibe un aviso en su bandeja una sola vez por esa tarea y fecha
```

## 6. Taller

```gherkin
# AC-TAL-01 — FR-TAL-004, BR-TAL-020
Escenario: Recepción con datos mínimos
  Dado un asesor que captura cliente, unidad, motivo de ingreso y lectura de uso
  Cuando confirma la recepción
  Entonces se abre una orden con folio en estado "Recibida"
  Y quedan registrados fecha, hora y quien recibe

# AC-TAL-02 — FR-TAL-005, BR-TAL-020
Escenario: Campo obligatorio configurado
  Dado un tipo de unidad que exige lectura de uso
  Cuando el asesor intenta abrir la orden sin capturarla
  Entonces el sistema no abre la orden e indica el campo faltante

# AC-TAL-03 — FR-TAL-011, BR-TAL-002
Escenario: Transición no permitida
  Dada una orden en estado "Recibida"
  Cuando un usuario intenta pasarla a "Lista para entrega"
  Entonces el sistema lo rechaza

# AC-TAL-04 — FR-TAL-020, BR-TAL-004
Escenario: Evidencia de la autorización
  Dado un presupuesto versión 2 con 3 líneas
  Cuando el asesor registra que el cliente autorizó por teléfono las líneas 1 y 2
  Entonces la autorización guarda quién autorizó, fecha y hora, medio "teléfono", versión 2 y las líneas 1 y 2
  Y la línea 3 queda como no autorizada

# AC-TAL-05 — FR-TAL-031, BR-TAL-006
Escenario: Reserva al autorizar
  Dada una refacción con existencia 5 y sin reservas
  Y una línea de presupuesto por 2 piezas de esa refacción
  Cuando el cliente autoriza la línea
  Entonces la existencia sigue en 5, lo reservado es 2 y lo disponible 3

# AC-TAL-06 — FR-TAL-032, BR-TAL-003
Escenario: No se surte lo no autorizado
  Dada una línea de refacción sin autorizar
  Cuando el almacenista intenta entregarla al técnico
  Entonces el sistema lo rechaza

# AC-TAL-07 — FR-TAL-032, BR-TAL-007
Escenario: La salida ocurre al entregar al técnico
  Dada una línea autorizada con 2 piezas reservadas y existencia 5
  Cuando el almacenista entrega las 2 piezas al técnico
  Entonces existe una salida por consumo de 2 referida a la línea de la orden
  Y la existencia es 3 y lo reservado 0

# AC-TAL-08 — FR-TAL-032, BR-TAL-008
Escenario: No se entrega más de lo autorizado
  Dada una línea autorizada por 2 piezas con 2 ya entregadas
  Cuando se intenta entregar 1 más
  Entonces el sistema lo rechaza e indica que requiere una nueva autorización

# AC-TAL-09 — FR-TAL-033, BR-TAL-009
Escenario: Devolución de sobrante
  Dada una línea con 2 piezas entregadas
  Cuando el técnico devuelve 1 y el almacenista la recibe
  Entonces existe una entrada de 1 que referencia la salida original
  Y la cantidad consumida de la línea es 1

# AC-TAL-10 — FR-TAL-041, FR-POS-011, BR-TAL-010
Escenario: El cobro de la orden no descuenta inventario
  Dada una orden terminada que consumió 2 piezas de una refacción con existencia actual 3
  Cuando se genera el documento comercial y se cobra en caja
  Entonces la existencia sigue en 3
  Y los únicos movimientos de esa refacción ligados a la orden son la salida por consumo y, si la hubo, la devolución

# AC-TAL-11 — FR-TAL-040, BR-TAL-011
Escenario: No se cierra con pendientes
  Dada una orden con una reserva viva y una actividad sin terminar
  Cuando se solicita el cierre técnico
  Entonces el sistema no cierra
  Y lista las dos condiciones pendientes

# AC-TAL-12 — FR-TAL-041, BR-TAL-012
Escenario: El documento comercial no se duplica
  Dada una orden con cierre técnico y documento comercial generado
  Cuando se vuelve a solicitar la generación
  Entonces el sistema devuelve el documento existente

# AC-TAL-13 — FR-TAL-041, BR-TAL-019
Escenario: Se cobra lo consumido neto y la mano de obra realizada
  Dada una orden con 2 piezas autorizadas, 2 entregadas y 1 devuelta
  Y una línea de mano de obra realizada
  Cuando se genera el documento comercial
  Entonces contiene 1 pieza y la línea de mano de obra
  Y la línea de la orden muestra presupuestado 2, autorizado 2, consumido 1 y cobrado 1

# AC-TAL-14 — FR-TAL-042, BR-TAL-013
Escenario: Entrega sin pago
  Dada una orden lista para entrega con documento sin pagar y cliente sin crédito
  Cuando el asesor intenta registrar la entrega
  Entonces el sistema lo impide salvo autorización expresa de entrega con saldo

# AC-TAL-15 — FR-TAL-029, BR-TAL-014
Escenario: Mano de obra bajo el precio mínimo
  Dado un servicio con precio de catálogo 500.00 y precio mínimo 400.00
  Cuando el asesor captura 350.00
  Entonces el sistema pide autorización con motivo

# AC-TAL-16 — FR-TAL-029, BR-TAL-014
Escenario: El mismo servicio dos veces
  Cuando el asesor agrega dos veces el servicio "Cambio de hoja" al presupuesto
  Entonces el presupuesto tiene dos líneas separadas, cada una con su técnico

# AC-TAL-17 — FR-TAL-022, BR-TAL-005
Escenario: Trabajo adicional
  Dada una orden en proceso
  Cuando el técnico registra un hallazgo nuevo que requiere una refacción
  Entonces la refacción no puede surtirse hasta que exista un presupuesto complementario autorizado

# AC-TAL-18 — FR-TAL-039, BR-TAL-018
Escenario: Control de calidad independiente
  Dada una orden ejecutada por el técnico Juan
  Y el parámetro de revisión independiente encendido
  Cuando Juan intenta aprobar el control de calidad
  Entonces el sistema lo impide

# AC-TAL-19 — FR-TAL-014, BR-TAL-017
Escenario: Cancelación con reservas
  Dada una orden autorizada con 2 piezas reservadas y nada entregado
  Cuando se cancela con motivo (y con autorización, si quien cancela no puede hacerlo por sí mismo)
  Entonces las reservas se liberan y el disponible vuelve a su valor anterior

# AC-TAL-20 — FR-TAL-043, BR-TAL-015
Escenario: La garantía nace en la entrega
  Dada una línea de mano de obra con garantía de 30 días
  Cuando la unidad se entrega el día 1 del mes
  Entonces la garantía aparece activa hasta el día 31
  Y se ve en el expediente de la unidad

# AC-TAL-21 — FR-TAL-045
Escenario: Tablero del taller
  Dadas órdenes en distintos estados
  Cuando el jefe de taller abre el tablero
  Entonces ve una columna por estado abierto con folio, unidad, cliente, técnico, bahía y fecha prometida
  Y las órdenes con fecha prometida vencida están resaltadas

# AC-TAL-22 — FR-TAL-010, FR-TAL-016
Escenario: El expediente incluye lo recomendado y no autorizado
  Dada una orden entregada con un trabajo recomendado que el cliente no autorizó
  Cuando se consulta el expediente de la unidad
  Entonces la recomendación aparece como pendiente
```

## 7. Cobertura

73 escenarios de E1 y E2, más los 18 de la ola V1-b (§3.1). Cubren las reglas de mayor riesgo de E1 y E2. Las reglas sin escenario aquí se verifican con los casos adicionales de las historias o con pruebas unitarias de regla; `09-testing/casos-prueba.md` §3 lista regla por regla cómo queda cubierta y cuáles siguen sin prueba definida.
