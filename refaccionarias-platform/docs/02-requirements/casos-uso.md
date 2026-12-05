# Casos de uso

Fase 2 — 2026-11-29 — Estado del documento: borrador para aprobación

Cada caso de uso reúne el flujo de uno o varios requisitos funcionales. Los casos que sostienen los dos flujos que el MVP debe validar [D-15 §8] se describen completos (sección 1 y 2). Los demás se describen en forma tabular (sección 3) con su flujo principal, sus alternativos y sus excepciones y recuperación.

Convención: **FA** = flujo alternativo; **EX** = excepción; **RE** = recuperación ante falla.

## 1. Flujo comercial (Entrega 1)

### UC-AUT-01 Identificar la parte

- **Actor**: vendedor (ACT-05). **Requisitos**: FR-AUT-005, 007–010; FR-CAT-016; FR-INV-004.
- **Precondiciones**: sesión iniciada en terminal autorizada; catálogo con versión activa.
- **Flujo principal**: 1) El vendedor escribe un número de parte, un texto o lee un código de barras. 2) El sistema normaliza y busca en códigos, números alternos y referencias cruzadas. 3) Muestra resultados con existencia disponible y precio según la lista del cliente en contexto. 4) El vendedor abre la ficha y ve aplicaciones, alternativas y sustituto vigente. 5) Pasa la parte a una cotización o a una venta.
- **FA1 Por vehículo**: el vendedor elige marca, modelo, año y motor, y navega hasta el tipo de parte; el vehículo queda en contexto y prioriza los resultados siguientes.
- **FA2 Varias coincidencias**: el sistema pide desambiguar por marca o por vehículo.
- **FA3 Sin existencia local**: muestra alternativas con existencia; con red de sucursales activa (V1) muestra otras sucursales.
- **EX1 Sin resultados**: ofrece buscar por vehículo, por texto más amplio o registrar la solicitud como pedido especial (V1).
- **EX2 Aplicación sin revisar**: la muestra con la marca "verificar".
- **Resultado**: parte comercial identificada con existencia y precio.

### UC-VEN-01 Vender en mostrador

- **Actores**: vendedor (ACT-05), cajero (ACT-06). **Requisitos**: FR-POS-002, 003; FR-VEN-004 a 007, 016; FR-CAT-016.
- **Precondiciones**: turno de caja abierto para cobrar (BR-POS-001); módulo de ventas activo.
- **Flujo principal**: 1) Se inicia una venta; por defecto, cliente público en general. 2) Se agregan líneas por búsqueda o lector. 3) El sistema pone precio de lista y el mayor descuento aplicable. 4) Se identifica al cliente si procede; los precios se recalculan con su lista. 5) El sistema valida existencia de cada línea. 6) Se pasa a cobro (UC-POS-02). 7) Al confirmar, en una sola operación: se asigna folio, se guardan las copias de datos, se registran pagos y se generan las salidas de inventario. 8) Se emite el comprobante.
- **FA1 Venta en espera**: se guarda sin folio ni efecto en inventario y se recupera después.
- **FA2 Desde cotización**: se carga la cotización vigente con sus precios (UC-VEN-02).
- **FA3 Faltante**: el sistema obliga a decidir por línea: vender lo disponible, quitar la línea o, con parámetro y permiso, autorizar la salida sin existencia (UC-INV-06).
- **FA4 A crédito**: el sistema valida la línea de crédito; si no alcanza o hay saldo vencido, requiere autorización (UC-FIN-01).
- **FA5 Vendedor y cajero separados**: el vendedor deja el documento pendiente de cobro; el cajero lo toma de la lista.
- **EX1 Precio o descuento fuera de política**: UC-VEN-03.
- **EX2 Otra terminal vendió la última pieza**: la confirmación falla solo en esa línea y regresa a FA3.
- **RE1 Se pierde la conexión con el servidor al confirmar**: la terminal reintenta con la misma clave de idempotencia; si la venta ya se había confirmado, recibe la misma respuesta y no se duplica.
- **RE2 Falla la impresora**: la venta queda confirmada; el comprobante se reimprime después.
- **Resultado**: venta confirmada con folio, inventario actualizado, pago registrado, evento en la bandeja de salida.

### UC-POS-02 Cobrar

- **Actor**: cajero. **Requisitos**: FR-POS-004, 005, 011, 012.
- **Flujo principal**: 1) El cajero abre el documento por cobrar (venta en curso, documento pendiente, documento de una orden de servicio, abono o anticipo). 2) Elige una o varias formas de pago y captura importes. 3) En efectivo, el sistema calcula el cambio. 4) En pago electrónico, captura la referencia de la terminal bancaria. 5) Confirma; se registra el cobro en el turno y se emite el comprobante.
- **FA1 Pago mixto**: varias formas hasta cubrir el total.
- **FA2 Aplicar anticipo o saldo a favor**: se descuenta del total por cobrar.
- **EX1 Pago electrónico rechazado**: no se registra; se elige otra forma.
- **EX2 Importe insuficiente**: no permite confirmar, salvo venta a crédito por el resto.
- **Resultado**: documento pagado o con saldo a crédito.

### UC-VEN-02 Cotizar y dar seguimiento

- **Actor**: vendedor. **Requisitos**: FR-VEN-001 a 003; FR-CRM-005.
- **Flujo principal**: 1) El vendedor arma la cotización para un cliente identificado o un prospecto. 2) El sistema asigna folio y vigencia según parámetro. 3) Se imprime o envía. 4) Dentro de la vigencia, el vendedor la convierte en venta con los mismos precios.
- **FA1 Conversión parcial**: se venden algunas líneas; el resto sigue abierto.
- **FA2 Seguimiento**: la cotización aparece en la lista de abiertas del vendedor; registra interacciones.
- **FA3 Desde una búsqueda por vehículo** (con la extensión automotriz; BR-AUT-008): la cotización registra el vehículo de la búsqueda (DEC-204, SC-022; pendiente de construir).
- **EX1 Vencida**: pasa a vencida automáticamente; para vender se recotiza con precios actuales.
- **EX2 Sin existencia al convertir**: aplica el manejo de faltantes de UC-VEN-01.
- **EX3 Perdida**: el vendedor la cierra con motivo.

### UC-VEN-03 Autorizar una excepción de precio

- **Actores**: vendedor o cajero; supervisor o gerente. **Requisitos**: FR-VEN-008; FR-CORE-009.
- **Flujo principal**: 1) El usuario captura un descuento mayor a su límite, un precio manual o un precio bajo el margen mínimo. 2) El sistema detiene la línea y pide motivo. 3) Un autorizador con permiso y límite suficiente aprueba con sus credenciales en la misma terminal o desde su sesión. 4) La línea guarda tipo, porcentaje, monto y autorizador.
- **EX1 El autorizador rechaza**: la línea vuelve al precio permitido.
- **EX2 El autorizador es el mismo solicitante**: se rechaza, salvo parámetro de empresa (BR-CORE-011).
- **EX3 Excede también el límite del autorizador**: requiere un nivel superior.

### UC-VEN-05 Devolver o cambiar

- **Actores**: cajero, supervisor. **Requisitos**: FR-VEN-010; FR-FIN-012; FR-FIS-006.
- **Flujo principal**: 1) Se busca la venta por folio. 2) Se eligen líneas y cantidades. 3) El sistema valida plazo y cantidades. 4) El supervisor autoriza. 5) Se registra la devolución: entrada a inventario si el producto regresa en condición de venta, y reembolso o saldo a favor.
- **FA1 Cambio**: el saldo a favor se aplica a una venta nueva en el mismo acto.
- **FA2 Producto dañado**: entra a un almacén o condición de no vendible, o no entra, según motivo.
- **EX1 Fuera de plazo**: requiere autorización de nivel superior.
- **EX2 Venta facturada**: se genera la nota de crédito (UC-FIS-03).
- **Pendiente**: reglas finas de la política (DP-20).

### UC-COM-01 Comprar y recibir

- **Actores**: comprador, almacenista. **Requisitos**: FR-COM-001 a 003; FR-INV-002, 012.
- **Flujo principal**: 1) El comprador registra la compra con proveedor y líneas. 2) Al llegar la mercancía, el almacenista captura lo recibido contra la compra. 3) El sistema genera las entradas, actualiza el costo promedio y el historial de costo por proveedor.
- **FA1 Recepción parcial**: queda pendiente de entrega.
- **FA2 Producto nuevo**: se da de alta desde la compra con permiso.
- **EX1 Llega más de lo comprado**: requiere autorización.
- **EX2 Llega dañado**: se registra como diferencia; no entra a existencia vendible.
- **RE1 Recepción capturada con error**: se corrige con movimiento compensatorio referenciado, no editando.

## 2. Flujo de taller (Entrega 2)

Los dieciocho pasos de D-15 §8 quedan cubiertos por UC-TER-01, UC-TER-05 y UC-TAL-01 a UC-TAL-10.

### UC-TAL-02 Recibir la unidad y abrir la orden

- **Actor**: asesor de servicio (ACT-10). **Requisitos**: FR-TAL-004 a 009.
- **Precondiciones**: módulo de taller activo en la sucursal.
- **Flujo principal**: 1) El asesor identifica al cliente y la unidad; ve el expediente. 2) Captura motivo de ingreso y síntomas. 3) Llena la ficha de ingreso y la lista de verificación del tipo de unidad. 4) Registra pertenencias, daños visibles y fotografías. 5) El cliente firma o acepta. 6) El sistema abre la orden con folio en estado Recibida y emite el comprobante.
- **FA1 Desde cita**: los datos de la cita se cargan.
- **FA2 Cliente o unidad nuevos**: se registran en el momento (UC-TER-01, UC-TER-05).
- **FA3 Unidad sin placa o sin número de serie**: se identifica con un identificador interno y descripción.
- **EX1 Falta un campo obligatorio**: no abre la orden e indica cuál.
- **EX2 La unidad ya tiene una orden abierta**: avisa y pide confirmar.
- **EX3 El cliente no firma**: el asesor registra el motivo; la orden se abre con la marca "sin aceptación".
- **RE1 Se interrumpe la captura**: el borrador se conserva.

### UC-TAL-03 Diagnosticar

- **Actores**: mecánico, jefe de taller. **Requisitos**: FR-TAL-015, 016.
- **Flujo principal**: 1) El jefe asigna el diagnóstico. 2) La orden pasa a En diagnóstico. 3) El mecánico registra hallazgos con gravedad y fotografías. 4) Marca cada hallazgo como trabajo necesario o recomendación.
- **FA1 Sin hallazgos**: se documenta y la orden pasa a presupuesto solo con lo solicitado.
- **EX1 Requiere desarmar para diagnosticar**: se presupuesta y autoriza primero el diagnóstico.

### UC-TAL-04 Presupuestar y obtener la autorización

- **Actores**: asesor, cliente. **Requisitos**: FR-TAL-018 a 020, 023, 029.
- **Flujo principal**: 1) El asesor arma el presupuesto con mano de obra y refacciones, viendo existencia y precio. 2) Lo envía o presenta; la orden pasa a Presupuestada. 3) El cliente autoriza todo. 4) El asesor registra la evidencia. 5) La orden pasa a Autorizada y el sistema reserva las refacciones autorizadas.
- **FA1 Autorización parcial**: solo las líneas autorizadas se reservan y se ejecutan; las rechazadas quedan como recomendación.
- **FA2 Cambios tras el envío**: se crea una versión nueva; la autorización siempre se refiere a una versión.
- **EX1 Rechazo total**: la orden pasa a Rechazada; si la política lo indica, se genera el cargo por diagnóstico; continúa en UC-TAL-09 para cobrar y entregar.
- **EX2 Presupuesto vencido**: debe actualizarse antes de autorizar.
- **EX3 Mano de obra bajo el precio mínimo**: requiere autorización interna.
- **EX4 Sin existencia de una refacción autorizada**: la línea queda pendiente de surtir (UC-TAL-06 EX1).

### UC-TAL-05 Programar y asignar

- **Actor**: jefe de taller. **Requisitos**: FR-TAL-025 a 027.
- **Flujo principal**: 1) El jefe asigna técnico responsable y bahía. 2) Define fecha prometida. 3) La orden pasa a En proceso cuando el técnico inicia la primera actividad.
- **FA1 Varios técnicos**: se asignan por actividad.
- **FA2 Reasignación**: queda registrada con motivo.
- **EX1 Bahía ocupada**: avisa; en V1 lo impide si es incompatible.

### UC-TAL-06 Surtir refacciones

- **Actores**: mecánico, almacenista; jefe de taller (devoluciones). **Requisitos**: FR-TAL-030 a 035; FR-INV-006, 019.
- **Precondiciones**: línea autorizada (BR-TAL-003).
- **Flujo principal**: 1) El técnico o el asesor solicita el surtido. 2) El almacenista ve la solicitud con las reservas. 3) Entrega las piezas y lo registra con el técnico que recibe. 4) El sistema genera la salida por consumo referida a la línea y consume la reserva.
- **FA1 Entrega parcial**: el resto sigue reservado.
- **FA2 Devolución de sobrante**: el técnico devuelve; el almacenista o el jefe de taller registra la entrada referida a la salida (DEC-209, D12).
- **FA3 Sustitución**: se sustituye lo pendiente (lo ya entregado se devuelve antes o se queda y se cobra; SPEC-TAL-003 §6.3, DEC-182), se cambia la línea y, si cuesta más o no es equivalente registrada, se pide nueva autorización al cliente (una equivalente registrada que cuesta igual o menos hereda la autorización; DEC-209, D13).
- **EX1 Sin existencia**: la orden pasa a En espera de refacción; al llegar la pieza se reserva y regresa a En proceso.
- **EX2 Intento de entregar más de lo autorizado**: se rechaza (BR-TAL-008).
- **EX3 Se registra dos veces la misma entrega**: el sistema reconoce la clave y no duplica.
- **RE1 Entrega registrada por error**: se corrige con devolución referenciada.
- **Resultado**: consumo registrado una sola vez, trazable a la línea de la orden.

### UC-TAL-07 Ejecutar el trabajo

- **Actor**: mecánico. **Requisitos**: FR-TAL-037, 038.
- **Flujo principal**: 1) El técnico inicia una actividad. 2) Registra observaciones y evidencia. 3) La termina; el sistema calcula el tiempo real.
- **FA1 Pausa**: por espera de refacción o cambio de prioridad.
- **EX1 Hallazgo nuevo**: UC-TAL-11.
- **EX2 Incidencia**: se registra y aparece en las alertas del tablero (DEC-209, D17).

### UC-TAL-08 Controlar la calidad

- **Actor**: jefe de taller. **Requisitos**: FR-TAL-039.
- **Flujo principal**: 1) Con todas las actividades terminadas, la orden pasa a En control de calidad. 2) El jefe aplica la lista de verificación y registra pruebas. 3) Aprueba.
- **EX1 No pasa**: regresa a En proceso con motivo; el retrabajo queda registrado.
- **EX2 Quien revisa es quien ejecutó**: se impide salvo parámetro (BR-TAL-018).

### UC-TAL-09 Cerrar técnicamente y generar el documento comercial

- **Actores**: jefe de taller, asesor o gerente (DEC-209, D15); sistema. **Requisitos**: FR-TAL-040, 041; FR-VEN-014, 015.
- **Flujo principal**: 1) El usuario solicita el cierre técnico. 2) El sistema verifica las condiciones (BR-TAL-011). 3) El sistema genera el documento de venta: mano de obra realizada, refacciones consumidas netas marcadas como surtidas por taller y conceptos; aplica anticipos. 4) En la misma transacción la orden pasa a Terminada y a Lista para entrega. 5) La orden aparece así en el tablero (en E2, sin aviso al asesor; SC-026).
- **FA1 Consumo sin cobro**: cada línea consumida y no cobrada se clasifica como garantía, cortesía o cargo interno.
- **FA2 Orden rechazada**: el documento contiene solo el cargo por diagnóstico, si aplica; si no hay nada que cobrar, no se genera documento.
- **EX1 Condiciones incumplidas**: no cierra y lista lo que falta (reservas vivas, piezas sin devolver, actividades abiertas, calidad sin aprobar).
- **EX2 Se solicita el cierre dos veces**: el documento comercial no se duplica (BR-TAL-012).
- **RE1 Falla al generar el documento**: nada cambia: la orden sigue En control de calidad, sin documento, y el usuario vuelve a solicitar el cierre (SC-026).

### UC-TAL-10 Cobrar y entregar la unidad

- **Actores**: cajero, asesor, cliente. **Requisitos**: FR-POS-011; FR-TAL-042, 043; FR-FIS-011.
- **Flujo principal**: 1) El cajero cobra el documento de la orden (UC-POS-02) sin efecto en inventario. 2) El asesor registra lectura de uso de salida y fotografías. 3) El cliente firma o acepta la entrega. 4) El sistema registra las garantías y pasa la orden a Entregada. 5) El expediente de la unidad y el historial del cliente quedan actualizados.
- **FA1 A crédito**: con línea de crédito disponible, queda saldo por cobrar.
- **FA2 Factura**: se emite desde el documento.
- **EX1 Sin pago ni crédito**: no permite entregar salvo autorización expresa de entrega con saldo.
- **EX2 El cliente no recoge**: la orden permanece en Lista para entrega y aparece con alerta en el tablero.

### UC-TAL-11 Agregar un trabajo adicional

- **Actores**: mecánico, asesor, cliente. **Requisitos**: FR-TAL-022.
- **Flujo principal**: 1) El técnico registra el hallazgo con evidencia. 2) El asesor elabora el presupuesto complementario. 3) El cliente autoriza. 4) Las líneas nuevas se reservan y se ejecutan.
- **EX1 El cliente rechaza**: queda como recomendación; el trabajo original continúa.
- **Nota**: mientras se espera la autorización, el trabajo ya autorizado puede continuar; la orden muestra la marca "complementario pendiente".

### UC-TAL-12 Cancelar una orden

- **Actores**: asesor, jefe de taller. **Requisitos**: FR-TAL-014.
- **Flujo principal**: 1) Se solicita la cancelación con motivo; el jefe de taller cancela y quien atiende lo hace con autorización (DEC-209, D5). 2) El sistema libera reservas. 3) Si hubo consumo, exige devolver las piezas o declararlas con su clasificación. 4) Si hay anticipo con saldo, primero se devuelve en caja; hasta entonces la orden no se cancela (DEC-209, D6). 5) La orden pasa a Cancelada.
- **EX1 Trabajo ya ejecutado**: no se cancela; se cierra y se cobra lo realizado.

## 3. Casos de uso en forma tabular

### 3.1 Núcleo y dispositivos

| UC | Nombre | Actor | Flujo principal | Alternativos | Excepciones y recuperación |
|---|---|---|---|---|---|
| UC-CORE-01 | Dar de alta empresa y sucursal | ACT-01 | Registra organización, empresa y sucursal; asigna series de folios y módulos | Suspender o dar de baja una sucursal | Baja con turnos abiertos u operaciones pendientes: se impide |
| UC-CORE-02 | Administrar usuarios, roles y permisos | ACT-02 | Crea usuario, asigna roles con alcance y límites | Copiar un rol semilla; bloquear usuario | Quitar el último administrador de la empresa: se impide |
| UC-CORE-03 | Iniciar sesión | Todos | Usuario y contraseña en terminal autorizada; elige sucursal si tiene varias | Reingreso rápido tras bloqueo de pantalla | Intentos fallidos: bloqueo temporal. Terminal no autorizada: rechazo |
| UC-CORE-04 | Autorizar una excepción | ACT-03, ACT-04 | El sistema solicita autorización; el autorizador aprueba con credenciales | Aprobación desde otra terminal | Rechazo; autoautorización impedida; límite insuficiente |
| UC-CORE-05 | Consultar la bitácora | ACT-02 | Filtra por usuario, entidad, acción y fecha | Exportar | Sin permiso: acceso denegado |
| UC-CORE-06 | Configurar parámetros, catálogos y folios | ACT-02 | Edita valores por nivel | Excepción por sucursal | Valor fuera de rango: se rechaza. Cambio de nivel organización sin alcance de organización: se rechaza (DEC-204, SC-022; pendiente de construir) |
| UC-CORE-07 | Habilitar o deshabilitar un módulo | ACT-01 | Elige módulo y alcance; el sistema valida dependencias | Deshabilitar: valida que no haya procesos abiertos del módulo | Dependencia faltante: lista cuáles. Procesos abiertos: lista cuáles |
| UC-CORE-08 | Adjuntar archivos y recibir avisos | Todos | Adjunta archivo a una entidad; consulta su bandeja de avisos (V1; DEC-209, D17) | Tomar fotografía desde el dispositivo | Archivo demasiado grande o de tipo no permitido: se rechaza. Sin espacio: alerta al administrador |
| UC-CORE-09 | Respaldar y restaurar | ACT-17 | El respaldo corre programado; el administrador ve su estado | Respaldo manual antes de actualizar | Respaldo fallido: alerta. Restauración: procedimiento documentado, con verificación de saldos al terminar |
| UC-SYN-01 | Enrolar y bloquear una terminal | ACT-17, ACT-02 | Genera código; la terminal lo captura; queda activa | Bloquear por pérdida; reactivar | Código vencido o usado: se rechaza |
| UC-SYN-02 | Sincronizar operaciones (V1) | ACT-16 | Envía eventos pendientes; el central confirma | Reintento tras corte | Evento que no puede aplicarse: cola de revisión; el administrador resuelve con auditoría |
| UC-SYN-03 | Distribuir catálogo y configuración (V1) | ACT-16 | La sucursal descarga la versión completa y la activa | Carga inicial de una sucursal nueva | Descarga incompleta: la versión anterior sigue activa |

### 3.2 Terceros y catálogo

| UC | Nombre | Actor | Flujo principal | Alternativos | Excepciones y recuperación |
|---|---|---|---|---|---|
| UC-TER-01 | Registrar un tercero | ACT-05, ACT-09, ACT-10 | Captura datos mínimos; el sistema busca duplicados; guarda con rol | Alta rápida en mostrador con nombre y teléfono; agregar rol a un tercero existente | Posible duplicado: muestra coincidencias y pide confirmar |
| UC-TER-02 | Definir condiciones comerciales | ACT-09 | Asigna lista de precios, descuento con vigencia y tope, condiciones de proveedor | Bloquear o inactivar | Vigencia inválida: se rechaza |
| UC-TER-03 | Fusionar duplicados (V1) | ACT-09 | Elige ficha que permanece; el sistema reasigna las referencias | Vista previa | Ambas con crédito activo: exige resolver antes |
| UC-TER-04 | Consultar la vista única | ACT-05, ACT-10 | Abre la ficha y ve operaciones e interacciones | Filtrar por tipo y fecha | Módulo deshabilitado: su sección se muestra en solo lectura (confirmado, DEC-204, SC-022; pendiente de construir) |
| UC-TER-05 | Registrar una unidad y cambiar su propietario | ACT-05, ACT-10 | Captura tipo, identificadores y, con AUT, la configuración vehicular | Cambio de propietario conservando historial | Identificador repetido: muestra la unidad existente |
| UC-CAT-01 | Mantener productos y servicios | ACT-02, ACT-08 | Captura datos, códigos, clasificación | Descontinuar; marcar sustituto | Código repetido: se rechaza |
| UC-CAT-02 | Mantener precios, descuentos y márgenes | ACT-02 | Captura precio por lista con vigencia | Cambio masivo por porcentaje | Precio bajo costo: advertencia y confirmación |
| UC-CAT-03 | Importar productos | ACT-17 | Carga archivo; valida; muestra errores; aplica | Simulación sin aplicar | Errores: no aplica nada y entrega reporte por fila |
| UC-AUT-02 | Importar y mantener el catálogo automotriz | ACT-17, ACT-02 | Carga el paquete; valida; activa la versión completa | Revisión humana de aplicaciones marcadas | Paquete incompleto: la versión anterior sigue activa |

### 3.3 Inventarios y compras

| UC | Nombre | Actor | Flujo principal | Alternativos | Excepciones y recuperación |
|---|---|---|---|---|---|
| UC-INV-01 | Configurar almacenes y ubicaciones | ACT-02 | Define almacenes y ubicaciones; asigna ubicación a productos | — | Inactivar almacén con existencia: se impide |
| UC-INV-02 | Consultar existencia y registrar movimientos | ACT-07 | Consulta saldo; registra entrada o salida manual con documento y motivo | Kardex | Solicitud repetida: devuelve el movimiento existente. Saldo inconsistente: alerta y reconciliación |
| UC-INV-03 | Reservar y liberar | ACT-16, ACT-07 | Un documento reserva; al surtirse o vencer, se libera | Liberación manual con permiso | Reserva mayor al disponible: se rechaza o queda pendiente según el documento |
| UC-INV-04 | Contar y ajustar | ACT-07, ACT-04 | Conteo ciego; comparación; autorización; ajuste con folio | Conteo cíclico; merma individual | Quien contó intenta autorizar: se impide. Movimientos entre la apertura y la captura de la línea: se informan y se descuentan; los posteriores no cambian la diferencia |
| UC-INV-05 | Traspasar | ACT-07, ACT-03 | Solicitud, autorización, envío (salida), recepción (entrada), cierre | Recepción parcial; daño en tránsito | Diferencia en recepción: queda registrada para resolver |
| UC-INV-06 | Autorizar y regularizar existencia negativa | ACT-03 | Con parámetro activo, autoriza la salida; el negativo queda en lista; la entrada posterior lo regulariza | — | Parámetro apagado: no se ofrece la opción |
| UC-COM-02 | Devolver a proveedor | ACT-08, ACT-07 | Elige recepción y cantidades; genera salida y saldo a favor | — | Cantidad mayor a lo recibido o sin existencia: se rechaza |
| UC-COM-03 | Requisición, cotización y orden de compra (V1) | ACT-08, ACT-03 | Requisición; cotizaciones; comparación; orden; autorización | Orden directa sin requisición | Monto sobre el límite: requiere autorización |

### 3.4 Ventas, caja, finanzas y fiscal

| UC | Nombre | Actor | Flujo principal | Alternativos | Excepciones y recuperación |
|---|---|---|---|---|---|
| UC-VEN-04 | Cancelar una venta | ACT-06, ACT-04 | Solicita con motivo; el supervisor autoriza; se revierten inventario y pagos | — | Turno ya cerrado: el reembolso se registra en el turno actual. Venta facturada: exige cancelar o emitir nota de crédito primero |
| UC-VEN-06 | Pedido y apartado (V1) | ACT-05 | Registra pedido o apartado; reserva lo disponible; avisa al completar; entrega | Anticipo; surtido parcial | Vencimiento: libera y aplica la política del anticipo |
| UC-VEN-07 | Recibir, aplicar y devolver un anticipo | ACT-06, ACT-04 | Recibe el anticipo ligado al cliente y al documento de origen; al cobrar se aplica | Devolución con autorización | Aplicar más que el saldo del anticipo: se rechaza |
| UC-POS-01 | Abrir turno | ACT-06 | Elige caja; declara fondo inicial | — | Caja con turno abierto: se impide |
| UC-POS-03 | Movimientos, arqueo y corte | ACT-06, ACT-04 | Registra retiros y entradas; al cierre declara el conteo; el sistema compara | Arqueo intermedio; reapertura autorizada | Diferencia sobre tolerancia: requiere autorización. Documentos pendientes de cobro: avisa |
| UC-FIN-01 | Otorgar y controlar crédito | ACT-09, ACT-03 | Asigna límite y plazo; el sistema valida en cada venta a crédito | Excepción autorizada | Saldo vencido: bloqueo |
| UC-FIN-02 | Cobrar a crédito y registrar abonos | ACT-06, ACT-09 | La venta genera el documento por cobrar; el abono se aplica a documentos | Aplicar saldo a favor | Abono mayor al saldo: se rechaza o queda como saldo a favor |
| UC-FIN-03 | Cuentas por pagar (V1) | ACT-09 | La compra genera el documento por pagar; se programa y aplica el pago | Aplicar saldo a favor del proveedor | Pago mayor al saldo: se rechaza |
| UC-FIS-01 | Facturar una venta | ACT-06, ACT-09 | Valida datos fiscales; envía al PAC; guarda y entrega PDF y XML | Sin conexión: a la cola de timbrado | Rechazo del PAC: muestra el motivo; la venta no cambia. Reintento: no duplica |
| UC-FIS-02 | Emitir factura global | ACT-09 | Elige periodo; el sistema reúne ventas no facturadas; timbra | — | Venta facturada después de incluirse: se impide |
| UC-FIS-03 | Nota de crédito y cancelación | ACT-09 | Emite el egreso relacionado o cancela con motivo | Sustitución | Cancelación pendiente de aceptación: estado visible |
| UC-REP-01 | Consultar y exportar reportes | ACT-03, ACT-13 | Elige reporte y filtros; consulta; exporta | Generación en segundo plano | Sin permiso sobre costos: el reporte omite costo y margen |

### 3.5 CRM y taller (complementarios)

| UC | Nombre | Actor | Flujo principal | Alternativos | Excepciones y recuperación |
|---|---|---|---|---|---|
| UC-CRM-01 | Registrar interacción y dar seguimiento a una tarea | ACT-05, ACT-10 | Registra la interacción; crea tarea con fecha; el sistema recuerda; la cierra con resultado | Reasignar | Tarea vencida: aparece en vencidas del responsable y de su gerente |
| UC-CRM-02 | Dar seguimiento a cotizaciones y presupuestos | ACT-05, ACT-10 | Revisa su lista de abiertos; contacta; registra resultado | Crear tarea de seguimiento | Documento vencido: sugiere recotizar |
| UC-CRM-03 | Prospecto, oportunidad y embudo (V1) | ACT-05, ACT-03 | Registra prospecto; abre oportunidad; avanza etapas; gana o pierde | Convertir prospecto en cliente | Perder sin motivo: se impide |
| UC-TAL-01 | Agendar, reprogramar y cancelar una cita | ACT-10 | Registra cita; la ve en el calendario; la convierte en recepción | Reprogramar; cancelar con motivo | Cliente no se presenta: la cita se marca y puede generar tarea de seguimiento |
| UC-TAL-13 | Atender una garantía (V1) | ACT-10, ACT-11 | Localiza la orden original; valida vigencia; abre orden de garantía ligada; clasifica el costo | Garantía del proveedor de la pieza | Fuera de vigencia: se atiende como orden normal o con autorización |
| UC-TAL-14 | Consultar el expediente de la unidad | ACT-10, ACT-11 | Busca la unidad; revisa historial, garantías activas y recomendaciones | — | Unidad duplicada: se reporta para fusión |
| UC-TAL-15 | Usar el tablero del taller | ACT-11, ACT-10 | Ve las órdenes por estado; abre una; actúa | Filtrar por técnico, bahía o retraso | — |

## 4. Resumen

66 casos de uso: 18 descritos completos y 48 en forma tabular. Todos los requisitos con columna UC en los catálogos apuntan a un caso de este documento.
