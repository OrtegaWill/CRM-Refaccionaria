# CFDI Express: respuestas a CE-1 a CE-14 (IT-207)

Borrador de trabajo. **Actualizado el 2026-12-06 con las respuestas escritas del proveedor (§6).** Fuentes públicas leídas el 2026-12-04, sin cuenta, sin credenciales y sin ejecutar ni instalar nada. Nada aquí está probado contra el ambiente de pruebas: es lo que el proveedor **publica**, no un compromiso de contrato.

## 0. Fuentes

| Clave | Fuente |
|---|---|
| F1 | https://cfdi.express/api |
| F2 | https://cfdi.express/docs/api/llms.txt (índice y notas por versión) |
| F3 | https://api.cfdi.express/openapi.json (OpenAPI 3.1.0; `info.version` dice `0.0.1`) |
| F4 | https://cfdi.express/docs/api/timbrar-factura/llms.txt |
| F5 | https://cfdi.express/docs/api/obtener-factura/llms.txt y `listar-facturas/llms.txt` |
| F6 | https://cfdi.express/docs/api/cancelar-factura/llms.txt |
| F7 | https://cfdi.express/docs/api/subir-csd/llms.txt |
| F8 | https://cfdi.express/terminos-del-servicio |
| F9 | https://cfdi.express/politicas-de-privacidad |
| F10 | https://cfdi.express/changelog (última entrada vista: v1.60.0, 26 nov 2026; solo se buscó por términos) |
| S1 | https://github.com/CFDI-Express/skills, `skills/cfdi-express-api/SKILL.md`, commit `9be3326` (17 nov 2026) |

No se leyeron completas todas las guías por ruta. La página de preguntas frecuentes no entregó texto legible.

## 1. Tabla CE-1 a CE-14

| CE | Estado | Lo confirmado (fuente y cita corta) | Lo que falta |
|---|---|---|---|
| CE-1 sitio y documentación | **Respondida** | Sitio dado por el dueño; base `https://api.cfdi.express`, rutas `/v1` (F2: «URL base: https://api.cfdi.express»). Contrato en F3. Versión publicada v1.60.0 (F10) | La versión no sale de F3 (`0.0.1`); no se vio política de cambios de la API |
| CE-2 XML sellado o datos | **Respondida** (por la API publicada) | Sella él. F8: «prepara, sella y envía tus comprobantes a un PAC»; F8: usa el CSD «con el único fin de sellar»; F7 sube `.cer`, `.key` y contraseña. En F3 no hay ruta que reciba un XML sellado para timbrarlo (`/v1/invoices/import` es para CFDI ya timbrados) | Nada publicado sobre timbrar XML sellado. F8 y F9 mencionan un «modo Flow» con PAC propio; no consta que aplique a la API |
| CE-3 credencial | **Parcial** | Una llave secreta por modo: `Authorization: Bearer sk_test_…` / `sk_live_…` (F2). S1: «server-side only». Cuenta compartida con dueño y miembros (F2). F8: avisar «para revocar y reemplazar las credenciales» | Rotación (autoservicio, convivencia de dos llaves, caducidad), permisos por llave. F2 menciona un encabezado `x-account-id`; S1 dice que las integraciones «need no extra header». Quién administra la cuenta lo decide el negocio |
| CE-4 ambientes y pruebas | **Parcial** | **Misma dirección base**; el modo lo define la llave. F2: «`sk_test_` timbra contra el sandbox del PAC sin costo». Los recursos traen `livemode`. Los ejemplos usan el CSD de pruebas `CSD_EKU9003173C9` (F7) | Cómo se obtiene o si viene precargado el emisor y certificado de prueba; si el sandbox permite provocar cada error |
| CE-5 idempotencia | **Parcial. Sigue bloqueando** | `Idempotency-Key` obligatorio, 1 a 255 caracteres (F3, F4). Repetir devuelve la respuesta original con `Idempotency-Replayed: true`; concurrente 409 `request_in_flight`; otro cuerpo 422 `idempotency_key_reuse` (F2). F1: «persistente por cuenta y modo». 503: «Reintenta con la misma llave de idempotencia» (F4) | **Vigencia** (no se encontró plazo ni «sin vencimiento»); qué devuelve la repetición tras un 202, un 4xx, un 500 o una falla ambigua; si «otro cuerpo» compara bytes o contenido |
| CE-6 consulta por clave o serie y folio | **Parcial** | `GET /v1/invoices` filtra por `serie`, `uuid`, `status`, fechas de creación y `q` («RFC o razón social, UUID, or folio as stamped») (F3). F3 en `folio`: el folio interno «remains the PAC reconciliation key» | No hay filtro por clave de idempotencia; no consta unicidad de serie y folio ni que una lista vacía pruebe que no se timbró |
| CE-7 fecha | **Respondida** | La pone el emisor en `fecha` (opcional), hora de Ciudad de México; en el XML queda en la hora local del lugar de expedición. F4: «hasta 70 horas atrás»; no futura; fuera de rango 400 `validation_error`, `subcode` `fecha_out_of_range`. Sin `fecha`, pone la hora de timbrado menos 5 minutos; una fecha enviada a menos de 5 minutos de ese momento «la ajusta a ese margen» | Nada para programar; comprobarlo en pruebas |
| CE-8 catálogo de respuestas | **Parcial. Sigue bloqueando** | `problem+json` con `code`: 400 `validation_error`, 401 `unauthorized`, 403 `forbidden`, 402 `insufficient_credits` y `monthly_limit_reached`, 409 `request_in_flight`, 422 `idempotency_key_reuse` y `sat_rejected`, 429 `rate_limited`, 503 `pac_unavailable` y `billing_unavailable` (F2). S1 agrega `pdf_unavailable` y `internal_error` 500. Un recurso fallido trae `failure: { code, detail }` (F5). F4: ante falla ambigua con el PAC «nunca reintentamos a ciegas», marca `needsReconciliation: true` | Cuáles garantizan «no procesada»; código de cuenta suspendida; **si un rechazo es definitivo (D-07)**; cómo y cuándo se resuelve `needsReconciliation` (no figura en el esquema `Invoice` de F3); dónde viene el código SAT en un rechazo de timbrado |
| CE-9 XML y acuse | **Respondida** | La respuesta no trae el XML: trae `files.xmlUrl` cuando `files.status` es `ready`, firmada por 15 minutos (F4). Por folio fiscal: `GET /v1/invoices?uuid=` y luego `GET /v1/invoices/{id}` (F3). Acuse en `cancellation.acuseUrl` (F6). F9: XML y acuses se conservan 5 años | Dominios de descarga (el ejemplo usa `files.cfdi.express`); que el XML descargado sea el íntegro con timbre se comprueba en pruebas |
| CE-10 cancelación | **Parcial. Bloquea F** | `POST /v1/invoices/{id}/cancel` con `motivo` 01 a 04 y `folioSustitucion`; con 01 la sustituta debe estar timbrada ahí con relación 04 (F6). «La cancelación consume un timbre». 202 con `status` y acuse; estados `cancel_pending` y `cancelled` (F3, F6). 422 `sat_rejected` con `satStatus`; «Solo 201 y 202 cuentan como cancelación» | Aceptación o rechazo del receptor y su plazo; cómo se resuelve `cancel_pending`; consulta de estado ante el SAT; qué pasa si se pierde la respuesta |
| CE-11 PAC | **Parcial. Sigue bloqueando** | F8: «No somos un PAC». En la API: Digital Factura (autorización 58354) y Sifei (autorización 58355), a través de SW Sapien, que «no es el PAC que los certifica» (F8, F9). F3 tiene un manifiesto por cada uno (regla 2.7.2.7) y dice «Stamping never waits for the manifest» | **Son dos.** No se publica cuál certifica cada comprobante, si cambia entre reintentos ni si la protección contra doble certificación vale entre ambos |
| CE-12 límites | **Parcial** | 300 peticiones por minuto por llave, 429 con `Retry-After`; cuerpo de 1 MB (F2). Conceptos: **F2 y F3 dicen 1,000; F8 dice 500** | Cuál de los dos rige |
| CE-13 mapeo de campos | **Parcial. Sigue bloqueando** | Esquema en F3 (`InvoiceCreate`, `CreditNoteCreate`): ver §2. Admite `informacionGlobal`, `cfdiRelacionados` (04 y 07), notas de crédito (01, 03, 07), `serie`, `folio`, `fecha`, `noIdentificacion`, `lineDecimals` 6 | **No hay descuento por línea** (solo `cartDiscount` global) ni campo de importes o impuestos: el motor del proveedor los calcula. Ver §2 |
| CE-14 contrato y datos | **Parcial** | Saldo prepagado; precio de lista público (F2, no se copia aquí); sin SLA salvo acuerdo escrito, límite de responsabilidad, el proveedor actúa como encargado de los datos de clientes (F8); subencargados, plazos de conservación y borrado del CSD (F9); contacto `hola@cfdi.express` | Contrato firmado, nivel de servicio y soporte, entrega masiva de comprobantes al salir. Decide el negocio, fuera del repositorio |

Resumen al 2026-12-04 (solo fuentes públicas): respondidas 4 (CE-1, 2, 7, 9), parciales 10, sin respuesta 0.

**Resumen al 2026-12-06 (con las respuestas escritas del proveedor, §6):** **respondidas 8** (CE-1, 2, 4, 6, 7, 9, 11, 12), **parciales 6** (CE-3, 5, 8, 10, 13, 14), **sin respuesta 0**, y **una pregunta nueva** (CE-15, factura global con varias tasas). **Siguen bloqueando:** CE-5 (la clave dura **72 h**, no las 80 h que pide el diseño; se propone un procedimiento de consulta antes de reenviar que Ortega debe aceptar), CE-13 (no hay descuento por concepto; se propone precio neto por concepto, pendiente de certificar el redondeo del proveedor), CE-15 (global) y CE-10 solo para encender la cancelación real. La tabla de arriba queda como historia; el estado vigente es el de §6.2.

## 2. Mapeo (CE-13): lo publicado y los huecos

| Dato nuestro | Campo publicado (F3, F4) | Observación |
|---|---|---|
| Emisor | `merchantId` | Alta previa del emisor y su CSD en el proveedor |
| Receptor | `receiver.rfc`, `name`, `zip`, `regimenFiscal`; `usoCfdi` | Rechaza razón social con régimen de capital |
| Pago | `metodoPago`, `formaPago` | |
| Serie, folio, fecha | `serie` (1 a 25), `folio`, `fecha` | El folio numérico interno del proveedor se sigue asignando |
| Lugar de expedición | No se envía: es el `zip` del emisor registrado | Una sola dirección de expedición por emisor; un RFC es único por cuenta y modo |
| Concepto | `productCode`, `unitCode`, `unit`, `description`, `noIdentificacion`, `quantity`, `unitPrice` | Cantidad y precio mayores que cero |
| Impuestos | `ivaRate` (0, 0.08, 0.16), `ivaExempt`, `taxable`, `iepsRate`, retenciones | Se envían tasas, no importes |
| Precio con impuesto | `pricesIncludeTax` | F4: `true` por omisión; hay que mandarlo siempre |
| Decimales | `lineDecimals` 2 o 6 | Por omisión 2; totales siempre a 2 |
| Descuento | `cartDiscount` «a prorratear» | **No existe descuento por concepto**; la nota de crédito tampoco tiene `cartDiscount` |
| Global | `informacionGlobal` (`periodicidad`, `meses`, `anio`) | |
| Relaciones y egreso | `cfdiRelacionados`; `POST /v1/credit_notes` | |

La condición de SPEC-FIS-002 §6.1 («el proveedor no recalcula») **no se cumple tal como está escrita**: recalcula. Queda por demostrar en pruebas que, con `lineDecimals` 6 y `pricesIncludeTax` explícito, el XML resulta idéntico a nuestro armado, y resolver el descuento por línea. Existe `POST /v1/invoices/preview` (mismo cuerpo, sin timbrar, devuelve totales y el CFDI sin sellar), útil para la certificación.

## 3. Otros hallazgos

1. **DEC-189 dice «no documenta búsqueda por referencia propia».** Hay listado filtrable por serie, folio impreso y UUID (CE-6). No cambia el diseño mientras no se confirme que sirve para probar un no timbrado. El coordinador decide si anota la precisión en el registro.
2. **202 `stamping`:** bajo carga, o hasta 1 o 2 horas con un CSD recién estrenado en ciertas zonas (F3). SPEC-FIS-002 no lo tenía.
3. **Misma URL para pruebas y producción:** una llave `sk_live_` capturada en «pruebas» emitiría CFDI reales. El adaptador debe validar el prefijo y `livemode`.
4. **Manifiesto (regla 2.7.2.7):** el proveedor ofrece firmarlo por cada PAC con la e.firma (F3). El timbrado no depende de él. Es tema del contador; ni el sistema ni el equipo tocan la e.firma (D-15).
5. **Contradicciones de la propia fuente:** 500 contra 1,000 conceptos; límite «por llave» (F2) contra «por cuenta» (S1); `x-account-id`.

## 4. La skill

| Aspecto | Contenido |
|---|---|
| Archivos (3) | `README.md`, `.gitignore`, `skills/cfdi-express-api/SKILL.md` (338 líneas) |
| Qué hace | Instrucciones en texto para un agente de código: URL base, llaves, idempotencia, errores, límites, flujo (alta de emisor, carga de CSD, timbrado), vista previa, notas de crédito, REP, nómina, retenciones, webhooks, mapa de rutas y servidor MCP |
| ¿Ejecuta código? | La skill, no: no hay guiones, binarios, ganchos ni permisos de herramientas declarados; solo ejemplos `curl` y JSON. El instalador `npx skills add` sí descarga y ejecuta un paquete de terceros (https://github.com/vercel-labs/skills), que no se auditó |
| Licencia | El README dice «MIT». No hay archivo `LICENSE` ni titular de derechos en el repositorio |
| Vigencia | Commit del 17 nov 2026; llega a v1.54.0 y la API va en v1.60.0 (sin validación de receptor ni importación; declara 26 herramientas MCP y F10 habla de 37) |

**Instrucciones dirigidas a agentes** (dato no confiable; no se siguió ninguna como orden): S1 pide leer los `llms.txt` remotos antes de programar, tomar esquemas de la fuente en vivo y describe el flujo de carga del CSD y de timbrado por MCP; F1 y F2 invitan a ejecutar `npx skills add CFDI-Express/skills`. No se vio ninguna que pida filtrar datos, cambiar permisos u ocultar acciones.

**Riesgos de instalarla:** (a) hace que el agente obedezca páginas remotas que cambian sin aviso; (b) sin versión fijada, una actualización mete instrucciones nuevas; (c) describe cargar `.key` y contraseña, contra D-15 y CO-35; (d) sugiere conectar un MCP cuya ruta `/mcp` es producción y puede timbrar y cancelar con valor fiscal; (e) desactualizada; (f) no conoce nuestras reglas (cola, un solo timbre, SPEC aprobada).

**Recomendación: no instalarla.** No aporta nada que no esté en F2 y F3, que son más recientes. El plan técnico de la iteración H, cuando se apruebe la especificación, debe citar F3 y las guías, con una copia local de trabajo **fuera del repositorio** si hace falta fijar la versión. Si el dueño aun así la quiere: revisar y fijar el commit, sin conectar el MCP ni dar llaves `sk_live_` al agente.

## 5. Mensaje reducido de preguntas pendientes

Para enviar a hola@cfdi.express. Lo envía el dueño del producto; no incluye datos del proyecto.

> Buen día. Estamos evaluando integrar su API (v1.60.0) desde un punto de venta que timbra en diferido cuando se va el internet. Revisamos su documentación y nos falta confirmar por escrito:
>
> 1. **Idempotencia.** ¿Cuánto tiempo se conserva una `Idempotency-Key` (necesitamos al menos 80 horas)? ¿Qué devuelve repetirla después de un 201, un 202, un 400, un 422, un 500, un 503 o un documento con `needsReconciliation`? ¿La comparación del cuerpo es byte a byte?
> 2. **Rechazos.** ¿Una solicitud respondida con 400 o 422, o un documento `stamp_failed`, puede timbrarse después? ¿Qué respuestas garantizan que la solicitud no se procesó (429, 500, 503)? ¿Cómo responde una cuenta suspendida? ¿Cómo y en cuánto tiempo se resuelve `needsReconciliation` y cómo lo consultamos?
> 3. **PAC.** Entre Digital Factura y Sifei, ¿cómo se elige? ¿Un reintento puede ir al otro? ¿Qué impide que un mismo comprobante reciba dos folios fiscales?
> 4. **Búsqueda.** ¿`GET /v1/invoices` con `serie` y `q` devuelve también los documentos en `stamping`, fallidos o en reconciliación? Si no aparece nada, ¿podemos asegurar que no se timbró?
> 5. **Importes.** ¿Admiten `Descuento` por concepto? Si no, ¿cómo recomiendan expresarlo? ¿Cuál es la regla de redondeo con `lineDecimals` 6? ¿La nota de crédito admite descuento? ¿Cuántos decimales aceptan `quantity` y `unitPrice`?
> 6. **Cancelación.** ¿Cómo se informa la aceptación o el rechazo del receptor? ¿Cuándo termina `cancel_pending`? ¿Ofrecen consulta del estado ante el SAT? ¿Repetir la cancelación con la misma clave es seguro?
> 7. **Credenciales.** ¿Podemos rotar la llave nosotros, con dos activas a la vez? ¿Caduca? ¿Hay llaves con permisos limitados? ¿Se necesita `x-account-id` con una llave de API?
> 8. **Pruebas.** ¿Qué emisor y CSD de prueba usamos en el sandbox y cómo provocamos rechazos, falta de saldo y fallas del PAC?
> 9. **Límites.** ¿Son 500 o 1,000 conceptos por factura? ¿El límite de peticiones es por llave o por cuenta?
> 10. **Contrato.** ¿Hay nivel de servicio y soporte por escrito? ¿Cómo se entregan todos los XML y acuses si cambiamos de proveedor?

**Para el contador y el negocio** (sin cambio de fondo): CO-28, CO-29 y CO-35. Dato nuevo para CO-28 y CO-35: los dos PAC nombrados arriba y el manifiesto de la regla 2.7.2.7, que se firma con la e.firma.

## 6. Respuestas del proveedor (2026-12-06)

### 6.1 Fuente

El proveedor contestó por escrito las diez preguntas de §5. El dueño del producto entregó el texto el 2026-12-06; el archivo **queda fuera del repositorio** porque trae datos de contacto. Aquí se citan solo hechos técnicos y códigos, con la clave **R1 a R10** (el número de la pregunta de §5) y **RP** para el párrafo final de precio. No se copian correos, teléfonos, ligas de agenda, nombres de personas, RFC de los PAC ni el precio. Sigue sin probarse en el sandbox: es lo que el proveedor **afirma por escrito**, que pesa más que lo publicado (§0) pero no sustituye la certificación.

### 6.2 Estado vigente de CE-1 a CE-14

| CE | Antes | Ahora | Lo que dice el proveedor (cita corta) | Lo que sigue abierto |
|---|---|---|---|---|
| CE-1 sitio | Respondida | **Respondida** | Sin cambio | Política de cambios de la API |
| CE-2 quién sella | Respondida | **Respondida** | R8: se registra el emisor con `POST /v1/merchants` y su CSD con `POST /v1/merchants/{id}/csd`. Confirma que sella él | Nada técnico; CO-35 es del negocio y el contador |
| CE-3 credencial | Parcial | **Parcial (ya no bloquea)** | R7: llaves que se crean y revocan en el tablero del proveedor; `Authorization: Bearer`; `sk_test_` sandbox, `sk_live_` producción, «cada modo tiene su saldo, sus emisores y sus documentos»; `x-account-id` indica el espacio de trabajo y da 403 a quien no es miembro; «una integración que ya usa API key sigue autenticándose con el Bearer» | Caducidad de la llave y llaves con permisos limitados: sin respuesta. Que dos llaves convivan durante la rotación se deduce de «crear y revocar»; se comprueba en sandbox |
| CE-4 ambientes y pruebas | Parcial | **Respondida** | R8: sandbox «gratis e ilimitado» con `sk_test_`; emisor y CSD de prueba se registran por la API; sugiere el RFC de pruebas que publica el SAT; rechazos de validación sin timbrar con `POST /v1/invoices/preview` y de receptor con `POST /v1/receivers/validate` | No dice cómo provocar 402, 409, 500, 503 ni `needsReconciliation` en sandbox: eso se cubre con **nuestro simulador** (§6.4). Sandbox ilimitado: no se puede probar «sin saldo» ahí |
| CE-5 idempotencia | Parcial, bloquea | **Parcial. Sigue bloqueando** (decisión) | R1: obligatoria, 1 a 255 caracteres; mismo cuerpo y ya resuelta → «la respuesta original con `Idempotency-Replayed: true` y no gastamos otro timbre»; en proceso → 409 `request_in_flight`; otro cuerpo → 422 `idempotency_key_reuse`; 202 deja `status: "stamping"` y se consulta con `GET /v1/invoices/{id}`; 503 `pac_unavailable` «se reintenta con la misma llave». **«Hoy conservamos cada llave 72 horas»**, «estamos evaluando ampliar»; pasado ese plazo, «consultar primero `GET /v1/invoices/{id}` … o buscar con `GET /v1/invoices` por serie antes de volver a enviar» | **72 h < 80 h** (§6.3.1). Si «mismo cuerpo» se compara byte a byte: sin respuesta (no importa: siempre mandamos los mismos bytes). Desde cuándo cuentan las 72 h (primera petición o la última): sin respuesta |
| CE-6 búsqueda | Parcial | **Respondida (en negativo)** | R4: filtros `serie`, `q` y `status` (`stamping`, `stamped`, `stamp_failed`, `cancel_pending`, `cancelled`); sin `status` no se recorta; `limit` máximo 100, por omisión 10; «que no aparezca en la primera página no basta para afirmar que no se timbró. La forma segura … repetir con la misma Idempotency-Key o consultar `GET /v1/invoices/{id}`» | Una lista vacía **no** prueba que no se timbró. `ConsultaPorReferencia` sigue `false`. Sirve para **encontrar** un documento, no para descartarlo |
| CE-7 fecha | Respondida | **Respondida** | Sin cambio | — |
| CE-8 respuestas | Parcial, bloquea | **Parcial (ya no bloquea programar)** | R2: 400 `validation_error` y 422 `sat_rejected` «indican que esa solicitud no se timbró», con el código SAT en el detalle; `stamp_failed` trae `failure.code` y `failure.detail`; **429 `rate_limited` «no procesa la petición»** y trae `Retry-After`; 503 se reintenta con la misma llave; **500 `internal_error` «no debe tomarse por sí solo como garantía de que no hubo intento»**; falla ambigua con el PAC → `needsReconciliation: true` y «el saldo reservado hasta resolverlo», se consulta por id | Cómo y en cuánto tiempo se resuelve `needsReconciliation`. Código de cuenta suspendida. «Esa solicitud no se timbró» no dice «nunca se timbrará después» (D-07): ver §6.3.5 |
| CE-9 XML y acuse | Respondida | **Respondida** | R10: XML, PDF, ZIP y acuses se vuelven a pedir con `GET /v1/invoices/{id}`, ligas firmadas de 15 minutos; al terminar la cuenta conservan lo emitido 5 años; recomiendan que guardemos copia del XML y del PDF | Nada: ya guardamos el XML timbrado (`fis_comprobante_xml`) y el PDF sale de él |
| CE-10 cancelación | Parcial, bloquea F | **Parcial. Sigue bloqueando la cancelación real** | R6: `POST /v1/invoices/{id}/cancel` exige `Idempotency-Key` y **consume un timbre**; si el SAT acepta (códigos 201 o 202) la API responde 202 y el recurso queda `cancelled` con `cancellation.acuseUrl` (15 min); si la rechaza, 422 `sat_rejected` con `satStatus` y, a veces, `satMessage`; repetir con la misma llave y cuerpo «no debe cobrar otro timbre». RP: «cada cancelación consume un timbre». Motivos 01 a 04 ya publicados (F6) | Aceptación o rechazo del receptor y cuándo termina `cancel_pending` (R6 no lo menciona); si una cancelación **rechazada** consume timbre; consulta del estado ante el SAT; cómo se informa que un CFDI no es cancelable por tener relacionados |
| CE-11 PAC | Parcial, bloquea | **Respondida** | R3: timbran con dos PAC (Digital Factura y Sifei) «para que el timbrado no se detenga»; «un reintento con la misma Idempotency-Key puede completarse con el otro PAC»; «la protección contra dos folios por el mismo comprobante es la Idempotency-Key, y no reintentar a ciegas cuando hay `needsReconciliation`» | Nada que preguntar; la consecuencia es de diseño: **toda la protección descansa en la clave**, y por eso CE-5 pesa más (§6.3.1). La regla «el mismo PAC no certifica dos veces» de SPEC-FIS-001 no protege aquí |
| CE-12 límites | Parcial | **Respondida** | R9: **1,000 conceptos** por factura (resuelve 500 contra 1,000); **300 peticiones por minuto por llave**, presupuesto propio de cada llave, ajustable por cuenta; al excederlo 429 con `Retry-After` | El cuerpo de 1 MB sigue siendo dato publicado (F2), no confirmado por escrito |
| CE-13 mapeo | Parcial, bloquea | **Parcial. Sigue bloqueando** | R5: «No hay un campo de descuento por concepto»; descuento global en `cartDiscount`, «se prorratea entre los conceptos»; `lineDecimals` 6 (por omisión 2) pone a 6 decimales `ValorUnitario`, `Importe` y la base e importe de impuestos por concepto; `SubTotal`, `Total` y totales de impuestos «siempre se redondean a 2»; la nota de crédito expresa un descuento posterior como concepto y acepta `lineDecimals` 2 o 6; `quantity` y `unitPrice` «mayor a cero» | La regla de redondeo del proveedor por concepto (mitad hacia arriba, al par, truncar) y cómo prorratea `cartDiscount`: sin respuesta. Ver §6.3.3 |
| CE-14 contrato | Parcial | **Parcial (no bloquea programar; sí encender)** | R10: «no hay un SLA garantizado, salvo que lo acordemos por escrito»; soporte por correo, mensajería y llamada (datos fuera del repositorio); conservación 5 años. RP: **saldo prepagado que no vence**, con paquetes | Contrato firmado y costo por timbre: los decide el negocio **fuera del repositorio** (DEC-128). Entrega masiva al cambiar de proveedor: solo «se piden otra vez» uno por uno |

**Pregunta nueva CE-15 (bloquea la global).** El esquema recibe una tasa de IVA por concepto (`ivaRate`, más `ivaExempt` e `iepsRate`) y calcula él los impuestos. SPEC-FIS-001 §6.1 punto 10 arma la global con **un concepto por venta** y los centavos repartidos entre las tasas de esa venta. Una venta con 16 % y 0 % (o exentas) no cabe en un concepto con una sola tasa, y el impuesto que calcula el proveedor (`base × tasa`, redondeado a su modo) puede diferir en un centavo del que cobró VEN. Hay que preguntar cómo expresar una venta con varias tasas en la global (¿un concepto por venta y tasa?) y certificar el cuadre; si es un concepto por venta y tasa, el tope de 1,000 conceptos se alcanza antes.

### 6.3 Contradicciones y huecos

#### 6.3.1 La clave dura 72 h y el diseño pedía 80 h

SPEC-FIS-002 §6.2 pedía al menos 80 h (las 72 de la regla 2.7.2.9 más margen). El proveedor da 72 y «evalúa ampliar». **Qué cambia de verdad:** reenviar los mismos bytes después de vencida la clave casi nunca timbra dos veces, porque esa solicitud lleva una fecha de hace más de 72 h y el proveedor la rechaza por fecha (CE-7: admite hasta 70 h atrás); el peligro real es **interpretar ese rechazo o una lista vacía como «no se timbró» y volver a armar con clave nueva**. Por eso el procedimiento no depende de que la clave dure 80 h, sino de no reenviar ni rearmar a ciegas:

1. **Guardar el id del proveedor** en cuanto llegue (201, 202, recurso fallido o encontrado en la búsqueda) y la hora del **primer envío** de la clave vigente.
2. **Con id:** antes de cualquier reenvío se consulta `GET /v1/invoices/{id}`; nunca se vuelve a hacer `POST`. `stamped` → descargar y verificar; `stamping` → esperar; `stamp_failed` → rechazo con `failure.code`; `needsReconciliation` → esperar y consultar, nunca reenviar.
3. **Sin id y dentro de la vigencia** (primer envío + 72 h − un margen técnico): reenviar los mismos bytes con la misma clave (R1, R4: «la forma segura»).
4. **Sin id y fuera de la vigencia:** no reenviar. Buscar con `GET /v1/invoices?serie=…&q=…` (folio), sin `status`, **recorriendo todas las páginas** (`limit` 100), y quedarse solo con coincidencias exactas de serie, folio, RFC del receptor y total. Una → se trata como en el paso 2. Ninguna o varias → **atención manual**, sin rearmar: una lista vacía no prueba nada (R4).
5. **Rearmar** (fecha nueva, clave nueva) sigue permitido solo cuando todos los envíos del armado fueron `NoEnviado` o `NoDisponible` (SPEC-FIS-001 §6.1 punto 8).

Costo: los cortes de más de 72 h con respuesta perdida y sin id terminan en atención manual en lugar de resolverse solos. No hay riesgo nuevo de doble timbre. **Recomendación:** aceptar 72 h con este procedimiento y seguir pidiendo al proveedor 80 h o más. Lo decide Ortega (dudas, DF-01). El margen técnico lo fija el coordinador en el plan técnico; no se inventa aquí.

#### 6.3.2 Dos PAC y falla ambigua

Un reintento con la misma clave puede terminar en el otro PAC (R3). La protección es la clave más `needsReconciliation`: mientras el recurso lo traiga, el saldo queda reservado y **no se reintenta** (R2). En nuestro puerto, `needsReconciliation` es `NoSeSabe` sin `POST` nuevo, consulta por id con espera creciente y aviso a las `fis.alerta_cola_horas`. Cuánto tarda en resolverse: sin respuesta. La verificación del timbre no debe fijar el RFC del PAC certificador en el código.

#### 6.3.3 Descuento por línea contra `cartDiscount`

BR-VEN-004 (DEC-008): **un descuento por línea, el mayor, nunca se suman**. VEN ya eligió ese único descuento y guardó la base neta de cada línea a seis decimales (BR-VEN-007). El proveedor solo admite un descuento global prorrateado. Opciones:

| Opción | Qué se manda | Efecto | Veredicto |
|---|---|---|---|
| A. **Precio neto por concepto** | `unitPrice = base ÷ cantidad` a 6 decimales, `pricesIncludeTax: false`, `lineDecimals: 6`, sin `cartDiscount` | Cada concepto lleva la base que guardó VEN y los impuestos se calculan sobre ella. No se suma ni se reparte ningún descuento: BR-VEN-004 se respeta. El XML **no muestra** el descuento (choca con la recomendación de F18 de SPEC-FIS-001: «mostrarlo») | **Recomendada**, sujeta a F18 y a certificar el redondeo |
| B. `cartDiscount` | Precio de lista por concepto y la suma de descuentos como global | El proveedor reparte el descuento con su propio criterio (sin publicar): la base de cada línea cambia, los impuestos por tasa cambian y, con varias tasas, el total puede no ser el del ticket. El descuento de cada línea en el XML no es el que dio el mostrador | **No.** Solo coincidiría si todas las líneas tuvieran el mismo porcentaje |
| C. Concepto negativo | Un concepto «descuento» en negativo | Imposible: `quantity` y `unitPrice` deben ser mayores que cero (R5) y el CFDI no admite importes negativos | Descartada |
| D. Pedir campo por concepto | — | Pregunta al proveedor | Se pregunta (§6.5); no se espera |

**Centavos con la opción A.** Es el mismo problema que SPEC-FIS-001 §6.1 punto 10 ya midió (el CFDI redondea subtotal e impuestos por separado; antes del ajuste, hasta 2 centavos con una a tres tasas gravadas y hasta 3 con cuatro o más), con dos diferencias: (a) desaparece el paso 1 del ajuste (mover importe y descuento juntos), porque no hay descuento; queda solo el paso 2 (mover la base de una línea), ahora expresado como `unitPrice`, que con cantidades fraccionarias tiene menos puntos donde caer; y (b) quien calcula importes e impuestos es el proveedor, con una regla de redondeo **sin publicar**. Por eso: no se agrega ninguna tolerancia nueva; el total timbrado debe ser **exactamente** el de la venta; el tope del ajuste sigue siendo `fis.ajuste_centavos_maximo` [CONT]; y antes de aprobar hace falta (1) una simulación sin red del ajuste solo con el paso 2, con el mismo volumen que la de SPEC-FIS-001 (el porcentaje de ventas sin solución no se conoce aún), y (2) certificar en sandbox con `POST /v1/invoices/preview` que el cálculo del proveedor coincide con el nuestro, caso por caso. Lo que no cuadre no se timbra (BR-CAT-006).

**`lineDecimals`:** 6 en factura y nota de crédito (DEC-142: nada se lleva a centavos por línea); 2 en la global, que ya se arma a centavos. **Nota de crédito:** la de devolución de E1 va sin descuento (SPEC-FIS-001), compatible; la bonificación posterior queda fuera de E1.

#### 6.3.4 429, 503 y 500

| Respuesta | Qué dice el proveedor | Resultado del puerto |
|---|---|---|
| 429 `rate_limited` | «no procesa la petición», trae `Retry-After` | `NoDisponible`; el siguiente intento no antes de `Retry-After` |
| 503 `pac_unavailable` | reintentar con la misma llave | `NoSeSabe` (no dice «no procesada»); reenvío con la misma clave |
| 500 `internal_error` | no garantiza que no hubo intento | `NoSeSabe`; reenvío con la misma clave o consulta por id |

#### 6.3.5 ¿Un rechazo es definitivo? (D-07)

R2 dice que 400 y 422 `sat_rejected` «indican que esa solicitud no se timbró», y R1 que repetir la clave devuelve la respuesta original. No dice que esa solicitud **no se pueda timbrar después**. `RechazoDefinitivo` sigue `false` hasta que Ortega decida si esa frase basta (dudas, DF-03).

#### 6.3.6 Límites, contrato y costo

- 1,000 conceptos: `fis.global_maximo_documentos` no puede pasar de 1,000 (menos si la global es por venta y tasa, CE-15). 300 por minuto **por llave**: si varias sucursales usan la llave de la empresa, comparten ese presupuesto.
- Sin SLA: coincide con el diseño (la venta nunca espera al proveedor, ADR-013).
- Saldo prepagado sin vencimiento; cada timbre y cada cancelación lo consumen; el costo se define **fuera del repositorio**. Un 402 `insufficient_credits` detiene la cola (`CuentaDetenida`), nada se rechaza.
- Conservación de 5 años en el proveedor al terminar la cuenta; la copia que manda es la nuestra (XML timbrado, PDF de nuestro XML y acuse de cancelación descargado en los 15 minutos de la liga).

### 6.4 Qué se puede construir ya y qué no

Contra un simulador que reproduzca los códigos y encabezados confirmados (201/202 `stamping`, `Idempotency-Replayed`, 409, 422 `idempotency_key_reuse` y `sat_rejected`, 429 con `Retry-After`, 500, 503, `needsReconciliation`, vigencia de clave configurable, dos PAC, búsqueda paginada): el adaptador, el clasificador, la consulta antes de reenviar y la cancelación. No se puede cerrar sin dato: el convertidor de importes (regla de redondeo del proveedor, CE-13), la global (CE-15) y la cancelación con aceptación del receptor (CE-10). Plan en `docs/propuestas/fis/iteraciones-propuestas.md`; dudas en `docs/propuestas/fis/dudas.md`.

### 6.5 Segundo mensaje al proveedor (borrador)

Lo envía el dueño del producto si lo decide; sin datos del proyecto.

> Gracias por las respuestas. Nos quedan estas dudas: (1) ¿Las 72 h de la `Idempotency-Key` cuentan desde la primera petición o desde la última? ¿Hay fecha para ampliarlas a 80 h o más? (2) ¿Cómo y en cuánto tiempo se resuelve un documento con `needsReconciliation`? (3) Una solicitud rechazada con 400 o 422, ¿puede timbrarse después por cualquier vía? (4) ¿Qué regla de redondeo usan por concepto con `lineDecimals` 6 (mitad hacia arriba, al par, truncado) y cómo prorratean `cartDiscount`? (5) ¿Planean un descuento por concepto? (6) En la factura global, ¿cómo se expresa una venta con conceptos a 16 %, 0 % y exentos? (7) Cancelación: ¿cómo se informa la aceptación o el rechazo del receptor y cuánto dura `cancel_pending`? ¿Una cancelación rechazada consume timbre? ¿Cómo responden si el CFDI tiene relacionados? (8) ¿Qué código devuelve una cuenta suspendida? (9) ¿Las llaves caducan? ¿Hay llaves con permisos limitados? (10) ¿El límite de 1 MB por cuerpo sigue vigente?
