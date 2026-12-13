# Guía de prueba: facturación (FIS) contra el simulador

Pasos para probar configuración, factura de una venta, cola y avisos, factura global, nota de crédito por devolución, cancelar o sustituir, descartar y verificar, más el guion de demostración de la condición C4. Sale de SPEC-FIS-001, `Modulos/Fiscal/LEEME.md` y las pantallas de `src/frontend`. La guía se armó leyendo el código: **no se recorrió en pantalla**. Lo no comprobado va marcado **sin verificar**.

**El simulador no timbra nada ante el SAT.** Ningún comprobante de esta guía tiene validez fiscal. Use solo datos inventados: nunca un certificado, RFC, nombre o dato fiscal real. Use una base de datos desechable.

## Qué se necesita (revisado el 2026-12-04, `main` con los pull requests 103 y 104)

| Requisito | Detalle |
|---|---|
| Código | `main` para todos los pasos. Lo pendiente de integrar está al final |
| Paquete de Windows | **No sirve.** El simulador solo se compila en `Debug` y el paquete es `Release`. Se prueba desde el código fuente (`src/backend/LEEME.md`) |
| Servidor | `dotnet run --project Anfitrion.Sucursal` (Debug) con `ASPNETCORE_ENVIRONMENT=Development` o `Pruebas` |
| Bandera `fis` | Apagada en `entorno.ts` y en `entorno.desarrollo.ts`. Para probar, ponga `fis: true` en `aplicacion/src/app/entorno.desarrollo.ts` solo en su copia y **no lo suba**. Arranque la aplicación en configuración de desarrollo (`ng serve`; comando exacto **sin verificar**) |
| Otras banderas | `venPos`, `devoluciones` y `core002` (pantalla Parámetros): ya vienen encendidas |
| Llave maestra | Variable `Plataforma__Secretos__ArchivoDeLlave`. En Linux, archivo de 32 bytes al azar con permisos 600. En Windows exige un `.dpapi` como el del instalador: en desarrollo, **sin verificar** |
| Catálogos del SAT | ZIP generado con `herramientas-ci/catalogos-sat <catCFDI.xls> <salida.zip>` a partir del archivo público del SAT; se carga con el comando `cargar-catalogos-fiscales <zip>` del anfitrión o con `Plataforma__Fiscal__CatalogosZip` al arrancar |
| Certificado de prueba | Autofirmado, ver abajo |
| Moneda | La empresa debe estar en `MXN` |
| Series | En **Administración → Series de folios**, la sucursal necesita `fis.ingreso`, `fis.global` y `fis.egreso` (letras F, G y H). Si falta alguna, dela de alta |
| Datos | Producto con precio, impuesto y existencia; cliente ficticio; caja y turno (ver `guia-prueba-pos.md`) |

Permisos (roles de origen): `fis.emisor.administrar` (Administrador); `fis.clave.administrar` y `fis.global.emitir` (Administrador, Administrativo); `fis.factura.emitir` y `fis.comprobante.consultar` (también Gerente, Supervisor, Vendedor y Cajero); `fis.factura.cancelar` (Administrador, Gerente con límite, Administrativo).

### Certificado de prueba (Linux, openssl)

```bash
openssl req -x509 -newkey rsa:2048 -sha256 -days 365 -nodes -set_serial 0x3030303031303030303030303030303030303031 -subj "/CN=EMPRESA INVENTADA/x500UniqueIdentifier=AAA010101AAA" -keyout llave.pem -out cert.pem
openssl x509 -in cert.pem -outform DER -out inventado.cer
openssl pkcs8 -topk8 -v2 aes-256-cbc -v2prf hmacWithSHA256 -in llave.pem -outform DER -out inventado.key -passout pass:solo-prueba
```

El RFC del certificado debe ser el mismo que capture en el emisor. Los comandos generan los archivos; que la aplicación los acepte está **sin verificar**. Genérelos fuera del repositorio.

## Pasos

**1. Configuración** (Administración → Configuración fiscal)
- **Emisor:** RFC `AAA010101AAA`, «Nombre o razón social», «Régimen fiscal», «Ambiente» (la pantalla solo admite pruebas o producción: elija pruebas) y **Guardar emisor**. En «Lugar de expedición de esta sucursal», «Código postal» y «Zona horaria», **Guardar lugar de expedición**.
- **Poner el simulador:** no se puede elegir en pantalla ni por parámetro. En la base desechable de desarrollo ejecute `UPDATE fis_emisor SET ambiente = 'simulado', proveedor = 'simulado';`. Si después vuelve a guardar el emisor, el ambiente regresa a pruebas: el simulador no timbra y la cola se detiene. Repita el `UPDATE` y reanude (paso 3).
- **Certificados:** **Cargar certificado** con `inventado.cer`, `inventado.key` y la contraseña, marque «Confirmo que es un certificado de sello digital y no una e.firma».
- **Claves**, **Unidades**, **Impuestos** y **Formas de pago:** asigne claves del SAT a las categorías o conceptos de prueba y relacione unidades, impuestos y formas de pago. Los valores que elija son de prueba, no una decisión del contador.
- **Parámetros** (Administración → Parámetros):

| Parámetro | Valor de origen | Para probar |
|---|---|---|
| `fis.global_periodicidad` | vacío (sin global) | `diaria` o `mensual` (paso 4) |
| `fis.egreso_tipo_relacion` | vacío | `01` o `03` (paso 5) |
| `fis.egreso_uso_cfdi` | vacío | una clave vigente de `c_UsoCFDI` (paso 5) |
| `fis.egreso_forma_pago` | vacío | `factura` (paso 5) |
| `fis.facturar_credito` | `false` | `true` solo para facturar ventas a crédito |
| `fis.ajuste_centavos_maximo` | vacío (no ajusta) | déjelo vacío salvo que un descuadre de centavos lo pida |
| `fis.alerta_cola_horas` | 12 | sin cambio |
| `fis.certificado_alerta_dias` | 60 | sin cambio |
| `fis.global_maximo_documentos` | 1000 | sin cambio |
| `fis.global_automatica` | `false` | sin efecto: no hay emisión automática |

- La pantalla marca «Simulado: sin validez fiscal».
- Resultado esperado: «La configuración está completa.» Si no, «Todavía no se puede facturar» lista lo que falta (emisor, lugar de expedición, certificado o llave maestra, proveedor, catálogos, formas de pago, impuestos).

**2. Facturar una venta**
- Venda a un cliente identificado y cóbrela. En la ventana del cobro o en **Ventas → Documentos**, abra la venta y pulse **Facturar** (venta confirmada, sin devolución total, pagada o a crédito).
- Si salen «Faltan los datos fiscales del cliente»: **Capturar datos fiscales**, o **Irá a la global** (la venta no se bloquea).
- Con datos, sale la vista previa (conceptos, «Subtotal», «Descuento», «Impuestos», «Total de la factura») y, si algo lo impide, «Hay algo que impide facturar». **Editar datos fiscales** permite corregir. Elija «Uso del CFDI» y, si la pide, «Forma de pago (elige una)». Pulse **Facturar**.
- Resultado esperado: el comprobante entra a la cola («En cola») y se timbra solo en segundos («Timbrada», «Sin validez fiscal»). **Ver factura** muestra el detalle, con **Descargar XML** y **Descargar PDF** (el PDF dice «SIN VALIDEZ FISCAL» y no trae código QR).
- Lista: **Ventas → Facturas**, con filtros por folio, venta, RFC, nombre o folio fiscal, tipo, estado, fechas y «Solo las que requieren atención».
- La misma venta no se factura dos veces: «Esta venta ya tiene comprobante: no se generó otro.»
- Facturar a un receptor distinto del cliente de la venta no está disponible.
- Si no hay respuesta: **Consultar si quedó registrada** o **Repetir el mismo envío**; no cambie los datos.
- En la ficha del cliente (**Clientes → Terceros → Historial**) la sección «Facturas» lista sus comprobantes.

**3. Cola y avisos** (Administración → Cola y pendientes)
- Resultado esperado: «Cola de timbrado» con lo que está sin terminar; sin pendientes, «Al día». Botón **Actualizar**.
- Avisos posibles: cola atrasada (más de `fis.alerta_cola_horas`), comprobantes que requieren atención, cola detenida, certificado por vencer y plazo de la global. Ninguno impide vender ni facturar.
- Cola detenida, a propósito y solo en la base desechable: `UPDATE fis_emisor SET cola_detenida = 1, cola_motivo = 'Detenida a proposito para la prueba';`. Resultado esperado: «La cola está detenida» con ese motivo. Pulse **Reanudar** (`fis.emisor.administrar`).
- No la provoque guardando el emisor en «Pruebas» para facturar: ese comprobante queda con ambiente de pruebas, el simulador nunca lo timbra y al reanudar la cola se vuelve a detener. Si le pasa, restituya el simulador con el `UPDATE` del paso 1, descarte ese comprobante (paso 7) y reanude.
- «Ventas sin comprobante» (`fis.global.emitir`): «Desde» y «Hasta», **Buscar ventas**. Cada venta dice por qué no entraría o «Entraría a la global.», y tiene **Facturar** (`fis.factura.emitir`).
- Rechazos, caídas de red y respuestas perdidas del proveedor **no se pueden provocar a mano**: los guiones del simulador solo los usan las pruebas automáticas.

**4. Factura global** (Administración → Factura global)
- Deje ventas cobradas sin facturar. Escriba «Desde» y «Hasta» y pulse **Ver propuesta** (si hay un aviso de periodo pendiente, **Revisar del … al …** lo llena).
- Resultado esperado: «Periodicidad», «Ventas que entran», «Total», «Comprobantes» y «Ventas excluidas» con su motivo.
- El periodo debe haber terminado. Con ventas de hoy dice «El periodo aún no termina: todavía no se puede emitir.» Pruebe al día siguiente (`diaria`) o al cerrar el mes (`mensual`).
- Pulse **Emitir factura global**. Resultado esperado: «La global quedó en cola.» y sus partes; aparece en «Globales emitidas» y se timbra sola.
- Una venta incluida en la global no admite factura individual. Las ventas que aparezcan después en un periodo ya emitido no se pueden amparar todavía.

**5. Nota de crédito por devolución**
- Con los tres parámetros `fis.egreso_*` capturados, en **Ventas → Documentos** abra una venta con factura o global **timbrada** y pulse **Devolver** (parcial o total; pide autorización).
- Resultado esperado: sin botón fiscal alguno, en uno o dos minutos nace un comprobante «Nota de crédito» (serie H) relacionado con la factura. Véalo en **Ventas → Facturas** (tipo «Nota de crédito») y en el detalle, sección «Relacionados».
- Si falta algún parámetro, no se emite nada y la devolución espera. Una factura con forma de pago `99` también espera. Una devolución de importe 0.00 no genera egreso.
- Un egreso rechazado no se reintenta solo ni tiene pantalla para reintentarlo.

**6. Cancelar y sustituir** (`fis.factura.cancelar`, comprobante «Timbrada»)
- Abra el comprobante. **Cancelar comprobante:** elija el «Motivo», «02 · Con errores, sin relación» o «03 · La operación no se llevó a cabo» (el 03 solo en facturas de ingreso), escriba «Por qué se cancela» y pulse **Pedir la cancelación**.
- Resultado esperado: «La cancelación quedó pedida.», «Cancelación en proceso» y la cola la termina («Cancelada»). La venta no se cancela.
- Con notas de crédito vivas, primero se atienden: la pantalla las lista. Si el total pasa del límite del rol, pide autorización.
- Mientras la factura siga viva, cancelar la venta se rechaza: «La venta está en la factura … Cancele antes la factura o registre una devolución.»
- **Corregir y sustituir** (solo ingreso): corrija antes los datos fiscales del cliente, elija «Uso del CFDI», la forma de pago si la pide, escriba «Qué se corrige» y pulse **Sustituir**.
- Resultado esperado: «Sustituto … registrado» y **Ver el sustituto**; el original sigue vigente hasta que el sustituto se timbra y entonces se pide su cancelación (motivo 01).
- No reinicie el servidor entre timbrar y cancelar: el simulador guarda en memoria y se espera que tras reiniciar no reconozca el folio (**sin verificar**).

**7. Descartar de la cola** (`fis.factura.emitir`)
- Solo se ofrece en un comprobante «En cola» que no se está enviando. Detenga la cola (paso 3), facture una venta y abra el comprobante.
- **Descartar de la cola**, escriba «Por qué se descarta», **Descartar**.
- Resultado esperado: «El comprobante se descartó y la venta quedó libre.», estado «Descartada»; la venta admite **Facturar** otra vez. Reanude la cola.

**8. Verificar con el proveedor** (`fis.factura.cancelar`)
- Solo se ofrece cuando el envío está por confirmarse. Para provocarlo (**sin verificar** a mano; sale de leer el código): detenga la cola, facture una venta y reinicie el servidor sin reanudar.
- Abra el comprobante: **Verificar con el proveedor**, **Consultar al proveedor**.
- Resultado esperado: «Se consultó al proveedor. El comprobante quedó: En cola.» (el simulador no lo tiene). Reanude: pasa a «Timbrada».
- **Resolver a mano** aparece solo en un comprobante «Por confirmar» que además «Requiere atención»: **no se puede provocar a mano**. Pide «Qué se comprobó» («Sí se timbró: tengo el folio fiscal», con «Folio fiscal», o «No se timbró: comprobé en el portal que no existe»), «Qué se comprobó y dónde» y **Guardar la resolución**.

## Guion de demostración (condición C4 del acta de FIS)

Guion de unos 5 minutos de `aceptacion/OLA-FIS-2026-12-04.md`, con datos inventados y contra el simulador. **No se ha corrido completo.** El recorrido automático (`node herramientas/recorrido/recorrido.mjs facturacion`, desde `src/frontend`) es anterior y solo cubre facturar una venta y el cliente sin datos fiscales; no cubre la global, el egreso, cancelar, sustituir, descartar, verificar ni la cola. El acta pide correrlo contra un servidor Release, pero el simulador solo existe en `Debug`.

**Preparación (no cuenta en los 5 minutos)**
- El día anterior: pasos 1 y la configuración de parámetros (`fis.global_periodicidad` = `diaria`, los tres `fis.egreso_*` con valores de prueba) y dos ventas cobradas sin facturar.
- El día de la demostración: turno abierto, un cliente ficticio con datos fiscales y otro sin ellos, existencia suficiente y una consola de MySQL sobre la base desechable.
- Sentencias: **detener** `UPDATE fis_emisor SET cola_detenida = 1, cola_motivo = 'Demostracion: sin salida al proveedor';` y reanudar siempre con el botón **Reanudar** de **Cola y pendientes**.

| # | Qué se hace | Debe verse | Paso |
|---|---|---|---|
| 1 | Venta A de contado, cliente con datos: **Facturar**, revisar la vista previa, **Facturar**, **Ver factura**, **Descargar PDF** y **Descargar XML** | «Timbrada», «Sin validez fiscal»; los dos archivos | 2 |
| 2 | Venta B, cliente sin datos: **Facturar**, **Irá a la global**; **Cola y pendientes → Buscar ventas** de hoy | «Faltan los datos fiscales del cliente»; la venta aparece sin comprobante y entraría a la global | 2, 3 |
| 3 | **Factura global** de ayer: **Ver propuesta**, **Emitir factura global** | Incluidas más excluidas igual a las ventas del periodo (compare con **Ventas → Documentos**); «La global quedó en cola.» y luego «Timbrada» | 4 |
| 4 | **Devolver** una pieza de la venta A | A los uno o dos minutos, «Nota de crédito» relacionada | 5 |
| 5a | Venta C: facturar y, ya timbrada, **Corregir y sustituir** | Sustituto timbrado; el original termina «Cancelada» | 6 |
| 5b | Venta D: facturar, ya timbrada **detener**; **Cancelar comprobante** con motivo 02; intentar **Cancelar la venta**; **Reanudar**; cancelar la venta | «Cancelación en proceso»; la venta se rechaza mientras no hay acuse; al reanudar, «Cancelada» y la venta ya se cancela | 6 |
| 6 | Cola «sin red»: **detener**, facturar las ventas E, F y G, mostrar la cola, **Reanudar** | Las tres «En cola» con el aviso «La cola está detenida»; salen en orden al reanudar | 3 |
| 7 | Descartar: **detener**, facturar la venta H, **Descartar de la cola**, **Reanudar**, facturarla de nuevo | «Descartada» y luego un comprobante nuevo «Timbrada» | 7 |
| 8 | Verificar, **al final** porque exige reiniciar: **detener**, facturar la venta I, reiniciar el servidor, **Verificar con el proveedor**, **Reanudar** | «Se consultó al proveedor…» y luego «Timbrada» | 8 |

El punto 6 **imita** la falta de red deteniendo la cola: no corta ninguna conexión (el simulador vive dentro del servidor). La prueba de que sin red las facturas salen en orden al volver es la automática `CP_FIS_65` (veinte facturas). Dígalo así al mostrarlo.

## Lo que NO funciona sin PAC ni valores del contador

| Falta | Efecto |
|---|---|
| PAC elegido (no está elegido) | No hay timbrado real, ni credenciales del proveedor, ni cancelación ante el SAT. Los textos de rechazo son genéricos. Elegir «pruebas» o «producción» no conecta con nadie |
| Claves de producto y unidad, correspondencias de impuestos y formas de pago | Sin capturarlas no se factura; los valores reales los valida el contador (`cuestionario-contador.md`) |
| Periodicidad de la global | Vacía: no hay global |
| Datos de la nota de crédito (F13) | Vacíos: no se emite ningún egreso |
| Reglas por definir (F5, F6, F15) | Ventas tardías de un periodo ya emitido, casos de egreso sobre global y receptor distinto del cliente |
| Sin construir | Emisión automática de la global, envío por correo, código QR, motivo de cancelación 04, descarga del acuse de cancelación, reintento de un egreso rechazado o descartado |

## Pendiente de integrar (no está en `main`)

En la rama `iter/tanda-e1d-2026-12-04` (sin integrar; incluye `iter/tanda-e1c-2026-12-04`, pull request 105 en borrador):

| Iteración | Qué cambia al probar |
|---|---|
| IT-143 (E1C y E1D) | Los dos RFC genéricos se pueden repetir en terceros sin aviso de duplicado |
| IT-148 (E1D) | La vista previa se recalcula al cambiar «Uso del CFDI» o la forma de pago; botón **Datos fiscales** en la ficha del cliente (**Clientes → Terceros**), con `fis` encendida y `fis.factura.emitir` |
| IT-149 (E1D) | `verificar-datos` revisa los folios de los comprobantes contra su serie |

## Sandbox de CFDI Express (IT-590, 2026-12-13)

Verificación directa contra el sandbox, sin el servidor de la plataforma (el convertidor aún no arma una solicitud válida; ver abajo). Llave `sk_test_` leída por ruta desde un script local que nunca la imprime ni la pasa como argumento; nada de la respuesta entra al repositorio.

| Paso | Resultado |
|---|---|
| Conexión `GET /v1/invoices?limit=1` | 200, sobre `{object, data, has_more}` |
| Emisor | Ya hay uno dado de alta en el sandbox: el de pruebas público del SAT (persona física), CSD activo y registrado con el PAC; manifiesto de los dos PAC «pending» (no impidió timbrar en sandbox). **No es el emisor real** del negocio: para timbrar con él hace falta su alta y su CSD (D-15, CO-35) |
| Vista previa con la forma actual de `ConvertidorDeSolicitud` | 400 `validation_error`: faltan `merchantId`, `formaPago`, `usoCfdi`, `receiver` y, por concepto, `productCode`, `unitCode`, `description` (CE-13) |
| Factura de ingreso (receptor de pruebas del SAT) | 201 `stamped`, `livemode: false`; XML por liga sin Bearer, un timbre, `NoCertificado` del emisor, `Serie` y `Folio` los enviados, `LugarExpedicion` = CP del emisor |
| Misma `Idempotency-Key` y mismo cuerpo | 201 con `Idempotency-Replayed: true`, mismo folio (R1 confirmado) |
| Factura global (`XAXX010101000`, «PUBLICO EN GENERAL», régimen 616, `S01`, `informacionGlobal`) | 201 `stamped`; nodo `InformacionGlobal` en el XML |
| Nota de crédito `POST /v1/credit_notes` con `relatedInvoiceId` | 201 `stamped`, `kind: credit_note`, XML tipo `E` con `CfdiRelacionados` 01 a la factura; receptor tomado de la factura; el recurso trae `cfdiRelacionados: null` aunque el XML sí los lleva |
| Cancelar motivo 02 | 202 con `status: cancelled` y `cancellation.status: accepted` al instante, con `acuseUrl` (15 min) y `chargedCentavos` |
| Repetir la cancelación con la misma clave | **400 `validation_error` sin mensaje**, no repetición idempotente (contradice R6 tras cancelar) |
| Sustituir: nueva con `cfdiRelacionados` 04 y cancelar la original motivo 01 con `folioSustitucion` | 201 y 202 `cancelled`/`accepted` |
| Listado `?serie&q=` | `q` busca texto: `q=1` devolvió cinco; hay que filtrar exacto. `?uuid=` devuelve uno |
| Redondeo por vista previa (3 casos, 6 decimales, tasas 0 y 0.16) | Subtotal y total iguales al cálculo por concepto; regla del punto medio aún sin caso decisivo (CP-FIS-126 parcial) |

**Defectos de producto (para ficha propia, no se corrigieron):**
1. `ConvertidorDeSolicitud` no escribe `merchantId`, `formaPago`, `metodoPago`, `usoCfdi`, `receiver`, `serie`, `folio`, `productCode`, `unitCode`, `description` ni `informacionGlobal`/`cfdiRelacionados`: toda solicitud de la plataforma sale con 400.
2. El recurso trae `folio` **numérico interno** (secuencia de la cuenta) y el folio enviado en `folioText`; `RecursoDelProveedor` lee `folio`, así que la comparación de serie y folio (§6.2.1, §6.4) no coincidirá.
3. Nota de crédito: ruta propia `/v1/credit_notes` (hoy sigue `sellado`, FX8).
4. Clasificar el 400 de una cancelación repetida: hoy sería `Rechazada`; la cola ya consulta antes, pero conviene tratarlo.

**Falta configurar:** `merchantId` del emisor por empresa (no existe en `fis_emisor` ni en la configuración); el emisor real y su CSD en el proveedor; la llave en `fis_credencial` (el adaptador aún la lee del archivo).

## Al terminar

- Anote por paso «pasa», «falla» o «sin verificar», con el texto exacto de cada mensaje.
- Regrese `fis` a `false` y confirme que no quedó en ningún cambio por subir.
- Deseche la base: con comprobantes simulados, el servidor **no arranca** fuera de `Development` y `Pruebas`.
