# Guía de prueba: facturación (FIS) contra el simulador

Pasos para probar configuración, factura de una venta, cola y avisos, factura global, nota de crédito por devolución y cancelar o sustituir. Sale de SPEC-FIS-001, `Modulos/Fiscal/LEEME.md` y las pantallas de `src/frontend`. La guía se armó leyendo el código: **no se recorrió en pantalla**. Lo no comprobado va marcado **sin verificar**.

**El simulador no timbra nada ante el SAT.** Ningún comprobante de esta guía tiene validez fiscal. Use solo datos inventados: nunca un certificado, RFC, nombre o dato fiscal real. Use una base de datos desechable.

## Qué se necesita (revisado el 2026-12-04)

| Requisito | Detalle |
|---|---|
| Código | `main` para los pasos 1 a 5. El paso 6 está **pendiente de integrar** (pull request 102) |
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
- **Certificados:** **Cargar certificado** con `inventado.cer`, `inventado.key` y la contraseña, marcado como de sello.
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

- Resultado esperado: «La configuración está completa.» Si no, «Todavía no se puede facturar» lista lo que falta (emisor, lugar de expedición, certificado o llave maestra, proveedor, catálogos, formas de pago, impuestos).

**2. Facturar una venta**
- Venda a un cliente identificado y cóbrela. En la ventana del cobro o en el detalle de la venta, pulse **Facturar** (venta confirmada, sin devolución total, pagada o a crédito).
- Si salen «Faltan los datos fiscales del cliente», captúrelos. Elija «Uso del CFDI» y, si la pide, «Forma de pago (elige una)». Pulse **Facturar**.
- Resultado esperado: el comprobante entra a la cola y se timbra solo en segundos. **Ver factura** muestra el detalle, con **Descargar XML** y **Descargar PDF** (el PDF dice «SIN VALIDEZ FISCAL» y no trae código QR).
- Lista: **Ventas → Facturas**, con filtros por folio, venta, RFC, nombre o folio fiscal, tipo, estado y fechas.
- La misma venta no se factura dos veces: «Esta venta ya tiene comprobante: no se generó otro.»
- Facturar a un receptor distinto del cliente de la venta no está disponible.
- Si no hay respuesta: **Consultar si quedó registrada** o **Repetir el mismo envío**; no cambie los datos.

**3. Cola y avisos** (Administración → Cola y pendientes)
- Resultado esperado: «Cola de timbrado» con lo que está sin terminar; sin pendientes, «Al día». Botón **Actualizar**.
- Avisos posibles: cola atrasada (más de `fis.alerta_cola_horas`), comprobantes que requieren atención, cola detenida, certificado por vencer y plazo de la global. Ninguno impide vender.
- Cola detenida: provóquela guardando el emisor en pruebas (paso 1) y facturando. Resultado esperado: «La cola está detenida». Corrija con el `UPDATE` y pulse **Reanudar** (`fis.emisor.administrar`).
- «Ventas sin comprobante» (`fis.global.emitir`): fechas Desde y Hasta, **Buscar ventas**. Cada venta dice por qué no entraría o «Entraría a la global.»
- Rechazos, caídas de red y respuestas perdidas **no se pueden provocar a mano**: los guiones del simulador solo los usan las pruebas automáticas. Resolver un comprobante por confirmar (`POST /comprobantes/{id}/resolver`) no tiene pantalla.

**4. Factura global** (Administración → Factura global)
- Deje ventas cobradas sin facturar. Escriba Desde y Hasta y pulse **Ver propuesta**.
- Resultado esperado: periodicidad, ventas que entran, total, comprobantes y las excluidas con su motivo.
- El periodo debe haber terminado. Con ventas de hoy dice «El periodo aún no termina: todavía no se puede emitir.» Pruebe al día siguiente (`diaria`) o al cerrar el mes (`mensual`).
- Pulse **Emitir factura global**. Resultado esperado: «La global quedó en cola.» y sus partes; aparece en «Globales emitidas» y se timbra sola.
- Una venta incluida en la global no admite factura individual. Las ventas que aparezcan después en un periodo ya emitido no se pueden amparar todavía.

**5. Nota de crédito por devolución**
- Con los tres parámetros `fis.egreso_*` capturados, haga una devolución (parcial o total) de una venta con factura o global **timbrada**.
- Resultado esperado: sin botón alguno, en uno o dos minutos nace un comprobante de egreso (serie H) relacionado con la factura. Véalo en **Ventas → Facturas** (tipo egreso) y en el detalle, sección «Relacionados».
- Si falta algún parámetro, no se emite nada y la devolución espera. Una factura con forma de pago `99` también espera. Una devolución de importe 0.00 no genera egreso.
- Un egreso rechazado no se reintenta solo ni tiene pantalla para reintentarlo.

**6. Cancelar y sustituir (pendiente de integrar: pull request 102, IT-119 e IT-121)**
- No está en `main`. Se prueba solo con la rama del pull request 102, o después de integrarlo. Requiere `fis.factura.cancelar` y un comprobante timbrado.
- Abra el comprobante. **Cancelar comprobante:** elija el motivo, «02 · Con errores, sin relación» o «03 · La operación no se llevó a cabo» (el 03 solo en facturas de ingreso), escriba «Por qué se cancela» y envíe (texto del botón **sin verificar**).
- Resultado esperado: pasa a cancelación en proceso y la cola la termina. La venta no se cancela.
- Con notas de crédito vivas, primero se atienden: la pantalla las lista. Si el total pasa del límite del rol, pide autorización.
- **Corregir y sustituir** (solo ingreso): corrija antes los datos fiscales del cliente, elija «Uso del CFDI», forma de pago si la pide y «Qué se corrige».
- Resultado esperado: se registra el sustituto; el original sigue vigente hasta que el sustituto se timbra y entonces se pide su cancelación con motivo 01.
- Pruebe sin reiniciar el servidor entre timbrar y cancelar: el simulador guarda en memoria y, tras reiniciar, se espera que no reconozca el folio (**sin verificar**).
- Faltan: motivo 04, descartar, verificar y descargar el acuse. El plazo legal solo avisa.

## Lo que NO funciona sin PAC ni valores del contador

| Falta | Efecto |
|---|---|
| PAC elegido (no está elegido) | No hay timbrado real, ni credenciales del proveedor, ni cancelación ante el SAT. Los textos de rechazo son genéricos. Elegir «pruebas» o «producción» no conecta con nadie |
| Claves de producto y unidad, correspondencias de impuestos y formas de pago | Sin capturarlas no se factura; los valores reales los valida el contador (`cuestionario-contador.md`) |
| Periodicidad de la global | Vacía: no hay global |
| Datos de la nota de crédito (F13) | Vacíos: no se emite ningún egreso |
| Reglas por definir (F5, F6, F15) | Ventas tardías de un periodo ya emitido, casos de egreso sobre global y receptor distinto del cliente |
| Sin construir | Emisión automática de la global, envío por correo, código QR, «Facturar» desde ventas sin comprobante, vista previa |

## Al terminar

- Anote por paso «pasa», «falla» o «sin verificar», con el texto exacto de cada mensaje.
- Regrese `fis` a `false` y confirme que no quedó en ningún cambio por subir.
- Deseche la base: con comprobantes simulados, el servidor **no arranca** fuera de `Development` y `Pruebas`.
