# CFDI Express: respuestas a CE-1 a CE-14 (IT-207)

Borrador de trabajo. Fuentes públicas leídas el 2026-12-04, sin cuenta, sin credenciales y sin ejecutar ni instalar nada. Nada aquí está probado contra el ambiente de pruebas: es lo que el proveedor **publica**, no un compromiso de contrato.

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

Resumen: **respondidas 4** (CE-1, 2, 7, 9), **parciales 10** (CE-3, 4, 5, 6, 8, 10, 11, 12, 13, 14), **sin respuesta 0**. Dentro de las parciales, la vigencia de la clave (CE-5), el carácter definitivo del rechazo (CE-8) y la conducta entre los dos PAC (CE-11) no tienen ningún dato.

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
