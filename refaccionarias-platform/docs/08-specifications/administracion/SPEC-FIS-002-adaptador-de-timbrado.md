# SPEC-FIS-002 — Adaptador del proveedor de timbrado

| | |
|---|---|
| Módulo | FIS |
| Entrega | E1 (iteración H de SPEC-FIS-001 §6.1 punto 19) |
| Estado | **Aprobada como diseño (Ortega, DEC-244, 2026-12-06).** Se construye contra un servidor falso con el contrato real (FX1, FX2, FX3, FX5, FX7); FX4 cierra con CE-13; la factura global espera CE-15 y la cancelación real, CE-10; la bandera `fis` sigue apagada. Siguen «pendiente de dato» las marcadas **bloquea** en §12 |
| Depende de | SPEC-FIS-001 (aprobada para construir sin PAC, DEC-167), iteraciones D a G ya hechas contra el simulador |
| Decisiones | ADR-013; DEC-167; DEC-189 (proveedor: CFDI Express; sitio y custodia del certificado, por confirmar); DEC-204 (D-07 y D-15); DEC-098; DEC-126 y DEC-128 |

> **Lo que esta especificación no hace.** No describe la API de CFDI Express más allá de lo confirmado: rutas, nombres de campos, códigos de error, formatos y límites **se escriben aquí solo si constan por escrito** (documentación vigente o respuestas del proveedor del 2026-12-06); los precios nunca. Donde hace falta un dato del proveedor, el texto dice «según CE-n» y remite a la pregunta. No se carga ningún certificado (D-15). La bandera `fis` sigue apagada. Repositorio público: ninguna credencial, URL privada, RFC, nombre ni importe real.

> **Actualización IT-207 (2026-12-04).** Se contrastó con la documentación pública (API v1.60.0, sin probar contra su ambiente de pruebas). Fuentes, citas y huecos: `docs/borradores/cfdi-express-respuestas.md`. Lo marcado «publicado» se certifica antes de darse por cierto. **Sigue en Borrador.**

> **Actualización 2026-12-06 (respuestas escritas del proveedor).** Lo que el proveedor confirmó por escrito se marca **«confirmado (R n)»** y se escribe aquí: rutas, códigos y límites técnicos, sin precios, contactos ni RFC (detalle y citas: `docs/borradores/cfdi-express-respuestas.md` §6). Lo que sigue sin respuesta se marca **«pendiente de dato»**. Cambios de fondo: la clave de idempotencia dura **72 h** y no 80 (§6.2.1, procedimiento de consulta antes de reenviar); no hay descuento por concepto (§6.1.1, precio neto); 429 es «no procesada» y 500 no lo es (§6.3); límites (§6.9); cancelación (§6.7); casos CP-FIS-116 a 131 (§10). Plan de construcción contra el simulador: `docs/propuestas/fis/`. **Sigue en Borrador**; la aprobación la decide Ortega (o el coordinador si Ortega lo delega expresamente; DEC-243 punto 12 la excluye de la delegación vigente).

## 1. Objetivo

Conectar la cola de timbrado de FIS con el proveedor elegido (DEC-189) por medio de un adaptador que implemente `IProveedorTimbrado`, sin cambiar las reglas de SPEC-FIS-001: un documento se factura una sola vez (BR-FIS-002), la venta nunca espera al proveedor (BR-FIS-001, ADR-013) y la cola recupera sin duplicar (BR-FIS-004).

## 2. Alcance

**Incluye**
- El adaptador `cfdiexpress` (clave interna del proveedor en `fis_comprobante.proveedor`) con las seis operaciones del puerto.
- El modo **«sella el proveedor»** que describe DEC-189, y lo que cambia en la solicitud, la verificación y la recuperación.
- Las credenciales del proveedor: captura, guardado cifrado y prueba (rutas ya previstas en SPEC-FIS-001 §6.1 punto 6, marcadas [PAC]).
- La traducción de cada respuesta del proveedor a los resultados del puerto y de cada rechazo a «qué pasó» y «qué hacer».
- La regla de D-07: un rechazo por fecha después de un envío incierto no libera la venta mientras no conste que el rechazo es definitivo.
- Las pruebas del adaptador sin red y la certificación en el ambiente de pruebas del proveedor.

**No incluye**
- Cargar, recibir, transportar o guardar el certificado de sello digital del negocio en el proveedor. Ni el sistema ni el equipo del proyecto lo hacen (D-15, CO-27, CO-35).
- Encender `fis` con un cliente: lo decide el dueño del producto con el contador al cerrar §12, la certificación y la lista de liberación §7.
- Proveedor de respaldo, correo (iteración I), complemento de pago (iteración J), representación impresa del proveedor (el PDF sigue saliendo de nuestro XML timbrado, SPEC-FIS-001 §6.1 punto 16).

## 3. Requisitos, reglas e historias

| Tipo | Identificadores |
|---|---|
| Requisitos | FR-FIS-003, 004, 005, 006, 007, 008 |
| Reglas | BR-FIS-002, BR-FIS-004, BR-FIS-005; BR-CAT-006; BR-CORE-003 |
| Historias | US-FIS-002, 003, 005 |
| Criterios de aceptación | AC-FIS-01, 03; CP-FIS-100 a 131 (§10) |

## 4. Entidades y modelo de datos

No hay tablas nuevas. Cambios aditivos, migración **`fis/0007`**:

| Tabla | Cambio | Por qué |
|---|---|---|
| `fis_comprobante_xml` | Agregar `'solicitud'` a la verificación de `tipo` | En el modo «sella el proveedor» lo que se envía no es un XML sellado sino el cuerpo de la solicitud. Se guarda una vez, con su SHA-256, igual que hoy el `sellado`, para que un reenvío mande **los mismos bytes** (T-H2) |
| `fis_comprobante` | Agregar `proveedor_documento_id VARCHAR(64) NULL` (propuesta, T-H5) | El id del recurso en el proveedor, guardado en cuanto llega (201, 202, recurso fallido o encontrado por búsqueda). Con él se consulta antes de reenviar y se cancela (§6.2.1, §6.7). Largo: pendiente de dato (se fija con el sandbox) |
| `fis_cola` | Agregar `clave_primer_envio_en DATETIME(3) NULL` (propuesta, T-H5) | Hora del primer envío con la clave vigente de esa operación. Se limpia al rearmar (clave nueva). Mide la vigencia de 72 h (§6.2.1) |

Se usan como están:
- `fis_credencial` (`proveedor = 'cfdiexpress'`, por ambiente), cifrada como la llave (SPEC-FIS-001 §6.1 punto 14).
- `fis_certificado` **sin llave**: en este modo solo guarda el certificado público, con `llave_cifrada`, `nonce` y `etiqueta` nulos (ya admitidos). Sirve para `certificado_id`, `certificado_numero`, la vigencia y la verificación del timbrado. **No se carga mientras CO-35 no tenga respuesta** (D-15).
- `fis_emisor.proveedor` y `fis_emisor.ambiente` (`pruebas` o `produccion`).

## 5. Contratos

### 5.1 Puerto

`IProveedorTimbrado` (SPEC-FIS-001 §6.1 punto 8, `Fiscal.Aplicacion/Proveedores/PuertoDelProveedor.cs`) no cambia de operaciones. Cambios aditivos (dos propiedades de capacidad y la solicitud):

```csharp
// CapacidadesDeProveedor gana una propiedad (D-07). El simulador la declara configurable, falsa por omisión.
public sealed record CapacidadesDeProveedor(
    bool SellaElEmisor, bool ConsultaPorReferencia, int TamanoMaximoXml, bool ConsultaReceptor,
    bool RechazoDefinitivo,    // verdadero solo si el proveedor documenta que un rechazo nunca se timbra después
    bool DescuentoPorConcepto); // propuesta 2026-12-06: falso con CFDI Express (R5); el armado usa precio neto (§6.1.1)

// SolicitudDeTimbrado: en modo «sella el proveedor» los bytes son los de la solicitud guardada (tipo 'solicitud'),
// y la clave de idempotencia es la referencia más el número de armado (§6.2).
```

Capacidades del adaptador `cfdiexpress` mientras §12 no diga otra cosa:

| Capacidad | Valor | Fuente |
|---|---|---|
| `SellaElEmisor` | `false` | Publicado (CE-2): sella el proveedor con el certificado que se le carga; su API no tiene ruta para timbrar un XML ya sellado |
| `ConsultaPorReferencia` | `false` | Confirmado (R4): el listado filtra por serie, `q` (folio) y estado, pagina de 100 en 100, y «que no aparezca … no basta para afirmar que no se timbró». Sirve para **encontrar**, nunca para probar un no timbrado. `BuscarAsync` responde `NoAdmitido`; la búsqueda por serie y folio la usa el procedimiento de §6.2.1 dentro del adaptador |
| `TamanoMaximoXml` | Sin valor | Confirmado (R9): hasta **1,000 conceptos** por factura. Cuerpo de 1 MB: publicado, pendiente de dato por escrito. Rige `fis.global_maximo_documentos`, que no puede pasar de 1,000 (menos si CE-15 obliga a un concepto por venta y tasa) |
| `ConsultaReceptor` | `false` | No se usa en E1 (existe `POST /v1/receivers/validate`, R8) |
| `RechazoDefinitivo` | `false` | R2 dice que 400 y 422 `sat_rejected` «indican que esa solicitud no se timbró», no que no se timbrará después. Sigue `false` hasta que Ortega decida si esa frase basta (D-07; dudas DF-03) |
| `DescuentoPorConcepto` | `false` | Confirmado (R5): «No hay un campo de descuento por concepto». Precio neto (§6.1.1) |

### 5.2 Credenciales

| Ruta (base `/api/v1/fis`) | Cuerpo | Respuesta | Permiso |
|---|---|---|---|
| `PUT /emisor/proveedor` | `{ proveedor: "cfdiexpress", ambiente, credencial: { … }, version? }` | 200 `{ proveedor, ambiente, configurada: true, actualizadaEn, version }` | `fis.emisor.administrar` |
| `POST /emisor/proveedor/probar` | `{ ambiente }` | 200 `{ resultado: "correcta" \| "cuentaDetenida" \| "noSeSabe", mensaje }` | `fis.emisor.administrar` |

- Confirmado (R7): `credencial` lleva una sola llave secreta de API, `{ llaveApi }`, que se envía como `Authorization: Bearer`; prefijo `sk_test_` en pruebas y `sk_live_` en producción, y «cada modo tiene su saldo, sus emisores y sus documentos». Un prefijo que no corresponde al ambiente se rechaza con 422 `fis.proveedor.credencial_incompleta`. **No se envía `x-account-id`**: con llave de API basta el Bearer (R7; se comprueba en sandbox).
- Rotación (R7: las llaves se crean y revocan en el tablero del proveedor): el administrador crea la llave nueva, la guarda con `PUT /emisor/proveedor`, la prueba y después revoca la anterior. Los envíos en curso con la llave anterior se resuelven con la nueva: la clave de idempotencia es de la cuenta y el modo, no de la llave (publicado, F1; pendiente de dato por escrito). Caducidad y llaves con permisos limitados: pendiente de dato.
- `ProbarAsync` (propuesta, se certifica): una lectura sin efecto, `GET /v1/invoices?limit=1`, que comprueba autenticación y que `livemode` corresponda al ambiente. 401 o 403 → `cuentaDetenida`; cualquier otra falla → `noSeSabe`. El servidor la guarda como un bloque opaco cifrado con `AdministrarCredenciales` (ya existe); **nunca la devuelve**: `GET /emisor` solo dice `configurada` y la fecha.
- `ambiente` admite `pruebas` y `produccion` (`AmbientesFiscales.EsElegible`). Cada ambiente tiene su credencial.
- `probar` llama a `ProbarAsync`, sin timbrar, y deja bitácora (`fis_bitacora`, operación `probar`, sin contenido de la credencial).
- Errores: 422 `fis.proveedor.no_admitido` (otra clave de proveedor); 422 `fis.proveedor.credencial_incompleta` (faltan campos de CE-3); 422 `fis.certificado.no_disponible` si falta el archivo de llave maestra (C3).
- Bitácora de CORE: guardar y probar, con proveedor y ambiente (BR-CORE-003).

### 5.3 Configuración del servidor

Ninguna URL ni credencial va en el código (skill `cfdi-40` §10, punto 8). Las direcciones de cada ambiente van en configuración:

| Clave | Contenido |
|---|---|
| `Plataforma:Fiscal:CfdiExpress:Pruebas:Url` | Dirección base del ambiente de pruebas (CE-4) |
| `Plataforma:Fiscal:CfdiExpress:Produccion:Url` | Dirección base de producción (CE-4) |
| `Plataforma:Fiscal:CfdiExpress:VigenciaClaveHoras` | Vigencia de la clave de idempotencia en el proveedor: 72 (R1). Sin valor, el adaptador no arranca el envío (`fis.proveedor.no_configurado`) |
| `Plataforma:Fiscal:CfdiExpress:MargenVigenciaMinutos` | Margen antes de dar la clave por vencida (§6.2.1). Pendiente de dato: lo fija el coordinador en el plan técnico |

Sin la dirección del ambiente del emisor, `GET /preparacion` trae el faltante `proveedor` y facturar responde `fis.proveedor.no_configurado`. El instalador las escribe; no entran al repositorio con valores.

Publicado (CE-4): la dirección base es **la misma** en los dos ambientes y el modo lo define la llave. Por eso el adaptador verifica el prefijo de la llave y que el campo `livemode` de cada respuesta corresponda al ambiente; si no corresponde, el resultado es `noReconocido` con atención.

## 6. Flujos

### 6.1 Solicitud en modo «sella el proveedor»

Cambia el paso de sellado de SPEC-FIS-001 §6.1 punto 8, «Solicitud». Todo lo demás de esa transacción sigue igual.

1. Valida, copia, pide folio y arma el comprobante con el armado puro de la iteración B (cuadre, ajuste y validador incluidos). **El total y cada importe salen de nuestro armado**, no del proveedor.
2. No sella. Exige el certificado público activo (sin llave) y vigente en la fecha del comprobante; si no lo hay, 422 `fis.certificado.no_disponible`.
3. El adaptador convierte el comprobante armado en el cuerpo de la solicitud del proveedor (`ConvertidorDeSolicitud`, función pura, sin red). Se guarda en `fis_comprobante_xml` con `tipo = 'solicitud'`, `numero = armado_numero`, y su SHA-256.
4. Cola, bitácora y eventos, como hoy. No necesita internet.

El mapeo campo por campo se escribe cuando CE-13 esté contestada, como **tabla de este documento** (enmienda) y como pruebas de contrato con literales propios (L4). Condiciones que el mapeo debe cumplir, o el adaptador no se construye:

- Se envían los importes ya calculados (seis decimales en conceptos, dos en totales) y el proveedor **no los recalcula**; si los recalcula, el total timbrado debe ser idéntico al nuestro o el resultado es `noReconocido` (§6.4).
- Se envían serie y folio internos, fecha y lugar de expedición, relaciones (`CfdiRelacionados`) e información global, tal como los armó FIS.
- Ningún dato que el proveedor necesite se deduce dentro del adaptador: si falta, es una pregunta, no un valor por omisión (DEC-098).

**Hueco confirmado (CE-13, bloquea).** Confirmado (R5): la solicitud lleva cantidades, precios y tasas; el proveedor **calcula** importes e impuestos y **no hay campo de descuento por concepto** (solo `cartDiscount`, que «se prorratea entre los conceptos»). La primera condición de arriba se sustituye por: **el total que calcula el proveedor debe ser exactamente el de nuestro armado**, comprobado con la vista previa antes del primer envío (§6.1.2) y en la verificación (§6.4). El adaptador manda siempre `pricesIncludeTax`, `lineDecimals` y `fecha` de forma explícita.

**Mapeo campo por campo (enmienda IT-592, 2026-12-13; esquema público `InvoiceCreate` y `CreditNoteCreate` del proveedor, comprobado en el sandbox en IT-590).** Pruebas de contrato: `ConvertidorDeSolicitudPruebas`.

| Dato del armado | Campo | Nota |
|---|---|---|
| Emisor | `merchantId` | Id del emisor en el proveedor, por empresa y ambiente (`fis_credencial.emisor_en_proveedor`, `PUT /emisor/proveedor` campo `emisorEnProveedor`). Lugar de expedición: el CP del emisor registrado (no se envía) |
| Serie, folio, fecha | `serie`, `folio`, `fecha` | El recurso devuelve el folio enviado en `folioText`; `folio` es la secuencia interna del proveedor |
| Forma, método, uso | `formaPago`, `metodoPago`, `usoCfdi` | La nota de crédito no lleva `metodoPago` |
| Receptor | `receiver.rfc`, `name`, `zip`, `regimenFiscal` | |
| Concepto | `productCode`, `unitCode`, `unit`, `description`, `noIdentificacion`, `quantity`, `unitPrice` | `unitPrice` neto a 6 decimales; una tasa por impuesto (`ivaRate`, `ivaExempt`, `iepsRate`) |
| Sustitución | `cfdiRelacionados {tipoRelacion: "04", uuids}` | |
| Global | `informacionGlobal {periodicidad, meses, anio}` | `anio` entero |
| Egreso | `POST /v1/credit_notes` con `relatedUuid` y `tipoRelacion` | Un solo comprobante relacionado; se consulta y cancela por `v1/invoices/{id}` |

Falta cualquier dato: 422 `fis.solicitud.falta_dato`; lo que el proveedor no puede expresar (descuento por concepto, dos tasas del mismo impuesto en un concepto): `fis.solicitud.sin_soporte`. Una cancelación repetida con la misma clave responde 400 en el sandbox (no repite): el adaptador consulta el estado y, si ya consta cancelado, toma el acuse.

#### 6.1.1 Descuento por línea, decimales y centavos

BR-VEN-004 (un descuento por línea, el mayor, nunca se suman) lo resuelve VEN: cada línea guarda ya **un solo** descuento y su base neta a seis decimales (BR-VEN-007). FIS no vuelve a elegir ni a sumar descuentos. Traducción propuesta (opción A del borrador §6.3.3):

| Campo del proveedor | Valor | Por qué |
|---|---|---|
| `unitPrice` | `redondear6(base ÷ cantidad)` de la línea, **sin impuesto** | Precio neto: el descuento ya está dentro. No se suma ni se reparte nada |
| `pricesIncludeTax` | `false`, siempre explícito | Evita que el proveedor desglose el impuesto por su cuenta |
| `lineDecimals` | `6` en factura y nota de crédito; `2` en la global | DEC-142: nada a centavos por línea; la global ya se arma a centavos (SPEC-FIS-001 §6.1 punto 10) |
| `cartDiscount` | **Nunca** | Su prorrateo (regla sin publicar) cambia la base de cada línea y, con varias tasas, el total |
| Concepto negativo | **Imposible** | `quantity` y `unitPrice` deben ser mayores que cero (R5) |

Consecuencias:
- **El armado cambia con este proveedor:** con la capacidad nueva `DescuentoPorConcepto = false` (propuesta, aditiva a §5.1), el armado guarda cada concepto con `descuento = 0` e `importe = base`, y el comprobante con `descuento = 0`; la verificación de §6.4 compara contra eso. El simulador declara la capacidad configurable para probar los dos modos.
- **El XML no lleva `Descuento`** y cada `Importe` es la base neta. Choca con la recomendación de F18 de SPEC-FIS-001 («mostrar el descuento»). Si el contador o el cliente exigen verlo en el CFDI, este adaptador no lo puede expresar hoy: pendiente de dato (dudas DF-04 y pregunta al proveedor).
- **Ajuste de centavos.** Sigue el ajuste de SPEC-FIS-001 §6.1 punto 10 con el tope `fis.ajuste_centavos_maximo` [CONT], pero **solo el paso 2** (mover la base de una línea, expresado como `unitPrice`): el paso 1 necesita un descuento por concepto. **Tolerancia (DEC-245, B5; sustituye a «no se agrega tolerancia nueva»):** el total del comprobante es el de la venta, con una tolerancia de $0.01 por comprobante (`fis.tolerancia_centavos` = 1, migración `fis/0008`, IT-424); fuera de ella no se timbra, y la venta nunca se bloquea (BR-FIS-001, BR-CAT-006). La proporción de ventas que el paso 2 solo no puede cuadrar **no se conoce**: antes de aprobar se mide con una simulación sin red del mismo volumen que la de SPEC-FIS-001 (pendiente de dato).
- **Regla de redondeo del proveedor por concepto** (mitad hacia arriba, al par o truncado): pendiente de dato. El convertidor la reproduce como función pura y se certifica contra `POST /v1/invoices/preview` en sandbox; mientras no esté certificada, el convertidor no se da por terminado.
- **Nota de crédito por devolución** (E1): va sin descuento y desde el importe a centavos (SPEC-FIS-001), con `lineDecimals` 6. Compatible. La bonificación posterior, que R5 expresa como concepto por el monto acreditado, queda fuera de E1.
- **Global con varias tasas (CE-15, bloquea la global).** El proveedor recibe una tasa de IVA por concepto (`ivaRate`, `ivaExempt`, `iepsRate`). Una venta con 16 % y 0 % o exentas no cabe en un concepto. Pendiente de dato: si se expresa con un concepto por venta y tasa, y cómo cuadra el impuesto que calcula el proveedor con el que cobró VEN.

#### 6.1.2 Vista previa antes del primer envío

Antes del **primer** envío de cada armado, el adaptador llama `POST /v1/invoices/preview` con los mismos bytes guardados (confirmado R8: valida sin timbrar) y compara subtotal, impuestos por tasa y total con el armado. Si difieren: `noReconocido` con atención, **sin timbrar ni gastar saldo**. Si la vista previa falla o no responde, **no se envía**: el resultado es `NoEnviado` (la vista previa no timbra, así que no hay envío incierto) y la cola reintenta con su espera. Una vez aceptada la vista previa de un armado, los reenvíos de ese armado no la repiten. Si la vista previa necesita clave de idempotencia y si cuenta contra el límite de 300 por minuto: pendiente de dato (se asume que cuenta).

**Fecha (CE-7, publicado).** Se envía en hora de Ciudad de México; en el XML queda en la hora local del lugar de expedición. Admite hasta 70 horas atrás y ajusta una fecha que quede a menos de 5 minutos de su momento de timbrado menos 5 minutos: el armado tiene que contemplar ese margen o la verificación de §6.4 fallará.

### 6.2 Envío y clave de idempotencia

- Cada envío lleva el encabezado `Idempotency-Key` (publicado: obligatorio, 1 a 255 caracteres) con el valor `{referencia}-{armado_numero}` (referencia de 32 hexadecimales, SPEC-FIS-001 §6.1 punto 8).
- Un reenvío del mismo armado manda **los mismos bytes con la misma clave**. Un armado nuevo (volver a fechar) lleva clave nueva; por eso solo se arma de nuevo cuando consta que el anterior no se timbró (SPEC-FIS-001 §6.1 punto 8, «Resolver `porConfirmar`», paso 3).
- **Supuesto original (CE-5):** repetir una clave ya timbrada devuelve el mismo resultado sin timbrar otra vez durante al menos 80 horas. Confirmado (R1): con la misma clave y el mismo cuerpo, si la petición ya se resolvió, devuelve la respuesta original con `Idempotency-Replayed: true` «y no gastamos otro timbre»; en proceso, 409 `request_in_flight`; otro cuerpo, 422 `idempotency_key_reuse`. **Vigencia: 72 horas** («estamos evaluando ampliar»). No alcanza las 80: rige el procedimiento de §6.2.1, que no depende de la vigencia para evitar el doble timbre. Desde cuándo cuentan las 72 h (primera o última petición): pendiente de dato; se toma la primera, que es lo conservador.
- Dos PAC (confirmado, R3): un reintento con la misma clave puede completarse con el otro PAC. La única protección contra dos folios fiscales es la clave y no reintentar con `needsReconciliation`. La regla «el mismo PAC no certifica dos veces» (SPEC-FIS-001 §6.1 punto 2) no protege con este proveedor.
- Llamada por `ProveedorProtegido` (30 segundos, todo lo no reconocido es `NoSeSabe`). Las credenciales se leen descifradas para cada llamada y se limpian después (T-H1).

#### 6.2.1 Consulta antes de reenviar (vigencia de 72 h)

Lo recomienda el propio proveedor (R1, R4). Vale para timbrar y para cancelar. Sea `t0` = `fis_cola.clave_primer_envio_en` y `V` = `Plataforma:Fiscal:CfdiExpress:VigenciaClaveHoras` (72, dato del proveedor; si lo amplía, se cambia la configuración) menos el margen técnico `Plataforma:Fiscal:CfdiExpress:MargenVigenciaMinutos` (valor: lo fija el coordinador en el plan técnico; pendiente de dato).

1. **Al recibir** 201, 202, 409 con recurso, un recurso fallido o una coincidencia de búsqueda, se guarda `proveedor_documento_id` en la misma transacción que anota el resultado.
2. **Con `proveedor_documento_id`**, ningún reintento hace `POST`: se consulta `GET /v1/invoices/{id}` y se traduce el estado:

| Estado del recurso | Resultado |
|---|---|
| `stamped` | Descargar el XML (`files.xmlUrl`, liga de 15 min; si venció, consultar otra vez) y verificar (§6.4): `Timbrado` |
| `stamping` | `NoSeSabe`; se vuelve a consultar con espera creciente (un `POST` daría 409) |
| `stamp_failed` | `Rechazado(failure.code, failure.detail, categoría)` |
| `needsReconciliation: true` (en cualquier estado) | `NoSeSabe`; **nunca `POST`**; consulta con espera creciente; aviso a las `fis.alerta_cola_horas`. Cuándo se resuelve: pendiente de dato |
| 404 o recurso de otra cuenta, otro modo o con otra serie y folio | `noReconocido` con atención |

3. **Sin id y `ahora < t0 + V`**: reenvío de los mismos bytes con la misma clave (lo de §6.5).
4. **Sin id y `ahora ≥ t0 + V`**: **no se reenvía.** Se busca `GET /v1/invoices?serie={serie}&q={folio}`, sin `status`, con `limit=100` y **todas las páginas** hasta agotar el listado, y se conservan solo las coincidencias exactas de serie, folio, RFC del receptor y total con lo guardado.
   - Una coincidencia: se guarda su id y se sigue el paso 2.
   - Ninguna: **no prueba que no se timbró** (R4). `porConfirmar` con `requiereAtencion`, motivo «La clave del proveedor venció sin confirmar el timbrado: confirme en el portal del proveedor o del SAT». No se rearma; se resuelve con `POST /comprobantes/{id}/resolver`.
   - Dos o más: `requiereAtencion`, motivo «posible duplicado en el proveedor»; no se rearma.
   - Si la búsqueda falla a media paginación: `NoSeSabe` y se repite completa después; una búsqueda incompleta nunca cuenta como «ninguna».
5. **Rearmar** (fecha nueva, clave nueva, `clave_primer_envio_en` en nulo) solo cuando **todos** los envíos del armado fueron `NoEnviado` o `NoDisponible` (SPEC-FIS-001 §6.1 punto 8). Un 429 cuenta como `NoDisponible`; un 500, un 503 o un rechazo por fecha después de un envío incierto, no (§6.8).

Por qué basta 72 h con esto: un reenvío ciego tras vencer la clave llevaría una fecha de más de 70 h y el proveedor lo rechazaría por fecha (CE-7); el peligro era tomar ese rechazo o una lista vacía como «no se timbró» y rearmar. El procedimiento cambia ese caso por atención manual. Costo: los cortes de más de 72 h con respuesta perdida y sin id piden a una persona. **La aceptación de este procedimiento en lugar de las 80 h la decide Ortega** (dudas DF-01).

### 6.3 Traducción de respuestas

El adaptador clasifica por **hechos verificables**, nunca por el texto del mensaje.

| Hecho | Resultado del puerto |
|---|---|
| Falla de resolución de nombre, conexión rechazada o sin ruta **antes de abrir la conexión** | `NoEnviado` |
| Cualquier falla después de abrir la conexión (corte, tiempo agotado, TLS interrumpido), respuesta ilegible, código no listado en la tabla confirmada | `NoSeSabe` |
| Respuesta que el proveedor documenta como «no procesada, reintente» | `NoDisponible` (CE-8) |
| Respuesta que documenta credencial inválida, cuenta sin saldo de timbres o suspendida | `CuentaDetenida` (CE-8) |
| Respuesta que documenta rechazo de los datos del comprobante | `Rechazado(codigo, mensaje, categoria)`; la categoría sale de la tabla de CE-8; un código de rechazo sin categoría conocida es `Otra` |
| Respuesta completa con XML timbrado | `Timbrado(xml)` |
| Respuesta a una clave repetida que ya se timbró | `YaTimbrado(uuid?, xml?)` |

**Respuestas confirmadas por escrito (CE-8, R1, R2, R6; a certificar en sandbox).**

| Respuesta del proveedor | Resultado | Fuente |
|---|---|---|
| 201 con `status: "stamped"` | `Timbrado` solo después de descargar el XML (`files.xmlUrl`) y verificarlo (§6.4); mientras no esté listo, `NoSeSabe` | R1 |
| 201 con `Idempotency-Replayed: true` | `YaTimbrado(uuid, xml)` tras descargar; no gastó otro timbre | R1 |
| 202 con `status: "stamping"` | `NoSeSabe`; se guarda `proveedor_documento_id` y se consulta por id (§6.2.1) | R1 |
| 400 `validation_error` | `Rechazado`; con `subcode` `fecha_out_of_range`, categoría `Fecha`. «Esa solicitud no se timbró» | R2 |
| 422 `sat_rejected` | `Rechazado`; categoría según el código SAT del detalle (tabla de categorías: pendiente de dato) | R2 |
| 401 `unauthorized`, 403 `forbidden` (incluye `x-account-id` de una cuenta ajena), 402 `insufficient_credits` o `monthly_limit_reached` | `CuentaDetenida`. Código de cuenta suspendida: pendiente de dato | R7; F2 |
| 429 `rate_limited` con `Retry-After` | **`NoDisponible`**: «no procesa la petición». El siguiente intento no antes de `Retry-After` | R2, R9 |
| 409 `request_in_flight` | `NoSeSabe`; consulta por id si lo hay; nunca rearma | R1 |
| 422 `idempotency_key_reuse` | `NoSeSabe` con atención: nuestros bytes cambiaron (defecto); nunca rearma | R1 |
| 500 `internal_error` | `NoSeSabe`: «no debe tomarse … como garantía de que no hubo intento»; misma clave o consulta por id | R2 |
| 503 `pac_unavailable` o `billing_unavailable` | `NoSeSabe`; reintento con la misma clave. No dice «no procesada»: no autoriza rearmar | R1, R2 |
| Recurso con `needsReconciliation: true` | `NoSeSabe`; sin `POST`; consulta por id (§6.2.1) | R2 |

- La tabla se fija como enmienda de esta sección después de la certificación. Lo que no esté en ella **es `NoSeSabe`**.
- Cada código de rechazo lleva su texto «qué pasó» y «qué hacer» para la pantalla (SPEC-FIS-001 §6.1 punto 17); el original queda en el detalle plegado y en `fis_bitacora`.
- El adaptador no registra cuerpos de petición ni de respuesta en el registro técnico: llevan datos fiscales de clientes. Solo código HTTP, duración y SHA-256.

### 6.4 Verificación de lo recibido (sella el proveedor)

Precisa SPEC-FIS-001 §6.1 punto 8, «Verificación de lo recibido», para `SellaElEmisor = false`. Antes de guardar como `timbrado`:

1. XML sin DTD ni entidades externas, válido contra el esquema (S2), con un solo timbre y folio fiscal con formato válido.
2. Coinciden con lo guardado en la solicitud: RFC del emisor y del receptor, serie y folio, fecha (CE-7), lugar de expedición, tipo, moneda, subtotal, descuento, impuestos, total, número de conceptos y el importe de cada uno, y los folios fiscales relacionados.
3. `NoCertificado` es el del certificado público activo registrado en `fis_certificado`.
4. El sello del emisor verifica con ese certificado público sobre la cadena original del XML recibido.

5. El timbre puede venir de cualquiera de los dos PAC del proveedor (R3): la verificación **no fija** en el código el RFC ni el certificado del PAC certificador; los guarda tal como vienen. Si se quiere restringir a una lista, la lista va en configuración (pendiente de dato, CO-28).
6. `livemode` del recurso corresponde al ambiente del emisor (§5.3).

La fecha se compara convirtiendo la enviada (Ciudad de México) a la hora del lugar de expedición (§6.1). La respuesta no trae el XML: se descarga de una liga firmada que vence en 15 minutos; si venció, se vuelve a consultar el recurso (CE-9).

Si algo no coincide: se guarda como `noReconocido`, el comprobante queda `porConfirmar` con `requiereAtencion` y no se reintenta solo (como hoy). Un timbrado que no cuadra con la venta **no se acepta** aunque el SAT lo tenga: se resuelve a mano con `POST /comprobantes/{id}/resolver` y, si procede, cancelación.

### 6.5 Recuperación sin búsqueda por referencia

Con `ConsultaPorReferencia = false` rige lo ya construido (SPEC-FIS-001 §6.1 punto 8):

- `porConfirmar` → `BuscarAsync` responde `NoAdmitido` → el adaptador aplica §6.2.1 al mismo proveedor (el del comprobante, nunca el configurado hoy): con id, consulta; sin id y dentro de la vigencia, reenvía los mismos bytes con la misma clave (si ya estaba, contesta `YaTimbrado` o el mismo `Timbrado`); fuera de la vigencia, busca por serie y folio y, si no lo encuentra, pide atención.
- Volver a armar solo si todos los envíos fueron `NoEnviado` o `NoDisponible`. La prueba de «dos `NoExiste`» no existe con este proveedor (confirmado, R4).
- El XML nunca viene dentro de la respuesta: `DescargarAsync` lee el recurso por id (o, sin id, por folio fiscal con `GET /v1/invoices?uuid=`) y baja `files.xmlUrl` (R10: XML, PDF, ZIP y acuses se vuelven a pedir con `GET /v1/invoices/{id}`, ligas de 15 minutos). Si tampoco se puede, `requiereAtencion`.
- **Copia propia** (recomendada por el proveedor, R10): el XML timbrado se guarda en `fis_comprobante_xml` al verificarlo, y el acuse de cancelación en cuanto se descarga. El proveedor conserva lo emitido 5 años al terminar la cuenta; nuestra copia es la que manda.

### 6.6 Si el proveedor acepta XML ya sellado

Si CE-2 confirma que CFDI Express recibe el XML sellado por el emisor y lo timbra sin volver a sellar, y el negocio y el contador lo prefieren (CO-35), el adaptador declara `SellaElEmisor = true`: la solicitud es la de hoy (`sellado`), el certificado se guarda con llave cifrada en la sucursal y la verificación compara el sello. §6.1 y §6.4 dejan de aplicarse y la migración `fis/0007` no hace falta. **Recomendación:** preferir este modo si existe; la llave no sale del negocio y el XML queda fijo desde la solicitud (SPEC-FIS-001, T2).

**Estado (IT-207):** su API publicada no ofrece este modo. La sección queda solo por si el proveedor responde otra cosa por escrito.

### 6.7 Cancelación, estado y descarga

`CancelarAsync`, `ConsultarEstadoAsync` y `DescargarAsync` traducen igual que §6.3, con los resultados de SPEC-FIS-001 §6.1 punto 8. El orden de la sustitución (timbrar el sustituto, después cancelar con motivo 01) lo sigue poniendo FIS, no el proveedor. Qué ofrece el proveedor para cada una es CE-10; si alguna no existe, el resultado es `NoSeSabe` y el caso lo atiende una persona, nunca se da por hecho.

Publicado (F6) y confirmado (R6): `POST /v1/invoices/{id}/cancel` con `motivo` 01 a 04 y `folioSustitucion` (con 01, la sustituta timbrada en el mismo proveedor con relación 04). Exige `Idempotency-Key` y **cada cancelación consume un timbre** (R6, RP). Repetir con la misma clave y el mismo cuerpo «no debe cobrar otro timbre».

| Respuesta | Resultado de `CancelarAsync` |
|---|---|
| 202 y recurso `cancelled` (el SAT respondió 201 o 202) | `Cancelado(acuse)` tras descargar `cancellation.acuseUrl` (15 min; si venció, consultar otra vez) |
| 202 y recurso `cancel_pending` | `EnProceso`; se consulta por id con espera creciente |
| 422 `sat_rejected` con `satStatus` y, si viene, `satMessage` | `Rechazada(satStatus, satMessage)` |
| 409, 500, 503, falla después de abrir la conexión | `NoSeSabe`; consulta por id antes de reenviar (§6.2.1, con la clave de cancelación) |
| 429 | `NoDisponible`, respetando `Retry-After` |
| 401, 402, 403 | `CuentaDetenida` |
| CFDI con relacionados que impiden cancelar | `NoCancelable` si el proveedor lo informa así; cómo lo informa: pendiente de dato. Mientras tanto, `Rechazada` con el `satStatus` |

- **Clave de cancelación:** `{referencia}-c{n}`, con `n` el número de solicitud de cancelación del comprobante. Se reenvía la misma mientras la anterior no tenga respuesta definitiva (`Cancelado` o `Rechazada`); una clave nueva solo tras una respuesta definitiva, porque **cada clave nueva cuesta un timbre**. Si una cancelación rechazada también consume timbre: pendiente de dato.
- La cancelación necesita `proveedor_documento_id`; si falta, se obtiene por `GET /v1/invoices?uuid=` antes de enviar.
- `ConsultarEstadoAsync` lee `GET /v1/invoices/{id}`: `stamped` → `Vigente`; `cancel_pending` → `CancelacionEnProceso`; `cancelled` → `Cancelado` (el campo con la fecha de cancelación: pendiente de dato).
- **Pendiente de dato (bloquea encender la cancelación real, no programar):** cómo se informa la aceptación o el rechazo del receptor y cuánto dura `cancel_pending`; consulta del estado ante el SAT. Mientras tanto, un `cancel_pending` que no cambia pasa a atención a las `fis.alerta_cola_horas`.

### 6.8 Rechazo por fecha después de un envío incierto (D-07, DEC-204)

Cambia SPEC-FIS-001 §6.1 punto 8 (precisión PD5). Hoy, gastado el único nuevo armado por fecha, el segundo rechazo por fecha pasa a `rechazado` y libera la venta.

**Regla.** Un `Rechazado` con categoría `Fecha` que ya no admite otro armado pasa a `rechazado` y libera el documento **solo si**:
1. el adaptador declara `RechazoDefinitivo = true` (el proveedor documenta por escrito que una solicitud rechazada nunca se timbra después), **y**
2. en el historial del comprobante no hay un envío con resultado `NoSeSabe`, `porConfirmar` o `yaTimbrado` sin XML, de cualquier armado, que no esté resuelto por la prueba de no timbrado.

Si no se cumplen las dos: queda `porConfirmar` con `requiereAtencion` y motivo «Rechazo por fecha después de un envío incierto: confirme en el portal del proveedor o del SAT». No se reintenta solo. Se resuelve con `POST /comprobantes/{id}/resolver` (la única puerta manual). La venta sigue amparada mientras tanto: no entra a la global ni se puede facturar de nuevo.

### 6.9 Límites, saldo y contrato

- **Conceptos:** hasta 1,000 por factura (confirmado, R9). La solicitud que pase de ahí no se arma (422 con el faltante); la global se parte según `fis.global_maximo_documentos`, que no puede valer más de 1,000 (T8 de SPEC-FIS-001).
- **Peticiones:** 300 por minuto **por llave**, ajustable por cuenta (R9). La llave es de la empresa y el ambiente: si varias sucursales la usan, comparten el presupuesto. El procesador no adelanta un intento antes del `Retry-After` recibido; la vista previa, las consultas y la paginación de §6.2.1 cuentan contra el mismo presupuesto.
- **Saldo:** prepagado y sin vencimiento (RP). Cada timbre y cada cancelación lo consumen; el costo por timbre se define **fuera del repositorio** (DEC-128). Sin saldo: 402 → `CuentaDetenida`; la cola se detiene y nada pasa a `rechazado`. Con `needsReconciliation`, el saldo de ese documento queda reservado (R2).
- **Sin nivel de servicio garantizado** salvo acuerdo escrito (R10). No cambia el diseño: la venta nunca espera al proveedor (ADR-013) y la cola acumula sin duplicar.
- **Sandbox:** gratis e ilimitado con `sk_test_` (R8). No sirve para provocar falta de saldo, 409, 500, 503 ni `needsReconciliation`: esos casos se prueban con el simulador (§10).

## 7. Validaciones

- `PUT /emisor` no admite `proveedor = 'cfdiexpress'` con `ambiente = 'produccion'` mientras el servidor no tenga la dirección de producción y la credencial de producción guardada y probada.
- Facturar en modo «sella el proveedor» exige certificado público activo y vigente; en modo «sella el emisor», además la llave (como hoy).
- La solicitud no se arma si el comprobante tiene algo que el mapeo de CE-13 no sabe expresar: 422 con el código del faltante, nunca un valor inventado.

## 8. Excepciones y recuperación

| Situación | Qué pasa |
|---|---|
| Sin internet | `NoEnviado`; la cola espera sin límite de intentos (SPEC-FIS-001) |
| Proveedor caído o lento | `NoDisponible` o `NoSeSabe`; espera creciente; aviso a las `fis.alerta_cola_horas` |
| Credencial inválida, sin timbres o suspendida | `CuentaDetenida`: se detiene la cola de la empresa; nada pasa a `rechazado`; «Reanudar» después de corregir |
| Respuesta que no se entiende | `NoSeSabe` → `porConfirmar` → consulta antes de reenviar (§6.2.1) |
| Límite de peticiones (429) | `NoDisponible`; el siguiente intento no antes de `Retry-After` |
| Falla ambigua del proveedor (`needsReconciliation`) | `NoSeSabe`; sin `POST`; consulta por id; aviso a las `fis.alerta_cola_horas` |
| Clave vencida (más de 72 h desde el primer envío) sin id | Búsqueda por serie y folio; si no aparece, atención manual; nunca se rearma solo |
| Vista previa con otro total | `noReconocido` con atención, sin timbrar ni gastar saldo (§6.1.2) |
| Timbrado que no coincide | `noReconocido`, `requiereAtencion` |
| El proveedor cambia su API | El adaptador falla hacia `NoSeSabe` y la cola se acumula sin duplicar; se corrige el adaptador. La venta no se entera |
| Cambio de proveedor | Los comprobantes ya enviados siguen con su `proveedor`; los nuevos usan el configurado. Un adaptador retirado deja sus `porConfirmar` en atención (ya construido: `proveedor_no_disponible`) |

## 9. Seguridad

- **Certificado de sello digital:** nadie del equipo del proyecto lo recibe, ve ni carga. En modo «sella el proveedor», lo carga el negocio directamente en el servicio del proveedor, con su contador, **después** de contestar CO-35. El sistema nunca transmite `.key` ni contraseña al proveedor.
- **Credencial del proveedor:** cifrada con AES-256-GCM y la llave maestra de C3; en memoria solo durante la llamada; nunca en respuestas, eventos, bitácoras, registro técnico, `core_idempotencia`, sincronización ni mensajes de error (CP-FIS-75).
- **Transporte:** solo HTTPS con validación normal del certificado del servidor; sin excepciones de validación configurables en producción.
- **Datos que salen:** solo los del comprobante. El aviso de privacidad del negocio debe cubrir que los datos fiscales del cliente van al proveedor y al PAC (CE-14, lo decide el negocio).
- **Repositorio público:** ninguna credencial, dirección privada, RFC, certificado ni XML real en código, pruebas, CI, fichas ni pull requests (DEC-126, DEC-128). Las credenciales del ambiente de pruebas tampoco: se capturan a mano en la PC de certificación.
- **Red en la CI:** ninguna prueba llama al proveedor. Las pruebas usan un servidor HTTP falso dentro del proceso.

## 10. Pruebas

**Unitarias** (sin red): convertidor de solicitud contra casos fijos escritos a mano; clasificador de respuestas, uno por fila de §6.3, con literales propios; cualquier código desconocido es `NoSeSabe`; clave de idempotencia determinista; verificación de §6.4, un caso por campo que no coincide.

**Integración** con un servidor HTTP falso en proceso que imita el comportamiento documentado (no la API inventada: sus respuestas se escriben cuando CE-8 y CE-13 estén contestadas):

| Caso | Se comprueba |
|---|---|
| CP-FIS-100 | Timbra una factura: XML verificado, `timbrado`, un timbre en el falso |
| CP-FIS-101 | El falso timbra y corta la respuesta: `porConfirmar`; el reenvío con la misma clave recupera el mismo folio fiscal; un timbre |
| CP-FIS-102 | Proceso muerto entre enviar y anotar: al volver, reenvío con la misma clave; un timbre |
| CP-FIS-103 | Base restaurada antes del timbre: el reenvío con la misma clave no timbra otra vez |
| CP-FIS-104 | 80 horas sin red y ningún envío: armado nuevo con clave nueva; un timbre |
| CP-FIS-105 | Envío incierto y luego más de 70 horas: no se arma de nuevo; `requiereAtencion` |
| CP-FIS-106 | D-07: segundo rechazo por fecha con un envío incierto previo y `RechazoDefinitivo = false`: `porConfirmar` con atención; la venta sigue amparada y no entra a la global |
| CP-FIS-107 | D-07: lo mismo con `RechazoDefinitivo = true` y sin envío incierto: `rechazado` y libera |
| CP-FIS-108 | Cuenta sin timbres, credencial inválida y suspendida: cola detenida, nada rechazado |
| CP-FIS-109 | Timbrado con otro total, otro receptor, otro folio u otro número de certificado: `noReconocido` |
| CP-FIS-110 | Conexión rechazada antes de abrir: `NoEnviado`; corte después de abrir: `NoSeSabe` |
| CP-FIS-111 | Credencial: `PUT` y `probar` no devuelven ni registran su contenido en ninguna salida (amplía CP-FIS-75) |
| CP-FIS-112 | Sin dirección del ambiente en configuración: arranca, `/preparacion` trae `proveedor`, facturar responde `fis.proveedor.no_configurado` |
| CP-FIS-113 | Cancelación con aceptación, rechazo, silencio y respuesta perdida contra el falso: una solicitud efectiva |
| CP-FIS-114 | Aislamiento: la credencial de una empresa no se usa para otra |
| CP-FIS-115 | El paquete `Release` contiene el adaptador y no el simulador; con `fis` apagado nada llama al proveedor |

**Casos nuevos (2026-12-06), contra un servidor HTTP falso que reproduce los códigos y encabezados confirmados** (R1 a R10). Cada uno cuenta los timbres y las cancelaciones cobradas en el falso:

| Caso | Se comprueba |
|---|---|
| CP-FIS-116 | 429 con `Retry-After`: `NoDisponible`; el siguiente intento no ocurre antes de ese plazo; si todos los envíos del armado fueron 429 o `NoEnviado`, se admite rearmar |
| CP-FIS-117 | 202 `stamping` y luego `stamped`: se guarda el id; ningún `POST` más; la consulta por id lo recupera; un timbre |
| CP-FIS-118 | Respuesta perdida y reenvío dentro de la vigencia: 201 con `Idempotency-Replayed: true`, mismo folio fiscal; un timbre |
| CP-FIS-119 | 409 `request_in_flight`: `NoSeSabe`; no rearma; al resolverse, un timbre |
| CP-FIS-120 | 422 `idempotency_key_reuse`: `NoSeSabe` con atención; cero timbres nuevos; no rearma |
| CP-FIS-121 | 500 y 503: `NoSeSabe`; reenvío con la misma clave; nunca un armado nuevo |
| CP-FIS-122 | `needsReconciliation: true`: ningún `POST`; consulta por id con espera creciente; atención a las `fis.alerta_cola_horas`; al resolverse en `stamped`, un timbre |
| CP-FIS-123 | Clave vencida (vigencia configurable en el falso), respuesta perdida, sin id, con más de 100 documentos y el buscado en la segunda página o después: no hay `POST`; la búsqueda pagina hasta encontrarlo; un timbre |
| CP-FIS-124 | Lo mismo sin que el documento aparezca: `requiereAtencion`; no rearma; cero timbres nuevos. Con dos coincidencias: atención por posible duplicado. Con la paginación cortada a la mitad: `NoSeSabe`, nunca «ninguna» |
| CP-FIS-125 | Reintento completado por el «otro PAC» del falso: el XML verifica aunque cambie el certificador; un timbre |
| CP-FIS-126 | Venta con descuentos distintos por línea (ejemplos 1 y 3 de SPEC-FIS-001 §6.1 punto 10): la solicitud lleva precio neto, `pricesIncludeTax: false`, `lineDecimals: 6`, sin `cartDiscount`; el total del falso es el de la venta. Importes esperados escritos a mano (L4). **El resultado por concepto queda pendiente de dato** hasta conocer la regla de redondeo del proveedor |
| CP-FIS-127 | Vista previa con un total distinto: `noReconocido` con atención; cero timbres. Vista previa sin respuesta: `NoEnviado`, cero timbres |
| CP-FIS-128 | Solicitud de más de 1,000 conceptos: no se arma; la global se parte en `fis.global_maximo_documentos` |
| CP-FIS-129 | Cancelación: 202 `cancelled` → `Cancelado` con acuse guardado; 202 `cancel_pending` → `EnProceso`; 422 `sat_rejected` → `Rechazada` con `satStatus`; repetir con la misma clave no cobra otra cancelación; una clave nueva solo después de una respuesta definitiva |
| CP-FIS-130 | `livemode` que no corresponde al ambiente, o recurso de otra serie y folio al consultar por id: `noReconocido` |
| CP-FIS-131 | Liga de descarga vencida (15 min): se vuelve a consultar el recurso y se descarga; sin XML, atención |

**Certificación** [CONT]: los casos del contador (CO-29) en el ambiente de pruebas del proveedor, con datos ficticios, el emisor y el certificado de prueba públicos del SAT que el proveedor sugiere (R8), en una PC fuera de la CI. La cuenta de sandbox y su llave `sk_test_` las crea solo Ortega; ningún agente crea cuentas ni llaves. Incluye el cuadre de CP-FIS-126 contra `POST /v1/invoices/preview` (regla de redondeo) y la global con varias tasas (CE-15). Resultado en el acta, sin XML ni datos en el repositorio (lista de liberación §7.2).

**Mutaciones que deben morir** (DEC-110)
1. Clasificar como `NoEnviado` una falla posterior a abrir la conexión.
2. Clasificar un código desconocido como `Rechazado` o `NoDisponible`.
3. Generar la clave de idempotencia con algo distinto de referencia y número de armado (por ejemplo, al azar o con la hora).
4. Reenviar un armado con bytes recalculados en lugar de los guardados.
5. Aceptar un timbrado sin comparar total, receptor, folio o número de certificado.
6. Liberar la venta en el segundo rechazo por fecha con un envío incierto previo, o con `RechazoDefinitivo = false`.
7. Escribir la credencial o el cuerpo de la petición en el registro técnico o la bitácora.
8. Tomar la dirección del proveedor de una constante en lugar de la configuración.
9. Clasificar 500 o 503 como `NoDisponible` (autorizaría rearmar), o 429 como `NoSeSabe`.
10. Hacer `POST` cuando ya hay `proveedor_documento_id`, o con `needsReconciliation`.
11. Reenviar con `POST` después de vencida la clave, o tomar una búsqueda vacía o incompleta como «no se timbró».
12. Ignorar `Retry-After`.
13. Mandar `cartDiscount`, sumar descuentos o mandar `lineDecimals` 2 en una factura individual.
14. Usar una clave de cancelación nueva antes de una respuesta definitiva.

## 11. Plan técnico

| Elemento | Detalle |
|---|---|
| Proyecto | `Modulos/Fiscal/Fiscal.CfdiExpress` **nuevo**, referenciado por `Fiscal.Api`; ningún tipo del proveedor sale de él (T-H3) |
| Clases | `ProveedorCfdiExpress : IProveedorTimbrado`; `ConvertidorDeSolicitud` (puro, precio neto §6.1.1); `ClasificadorDeRespuestas` (puro); `ConsultaAntesDeReenviar` (§6.2.1; decide consulta, reenvío, búsqueda o atención, puro con reloj inyectado); `BuscadorPorSerieYFolio` (paginación completa); `VerificadorDeTimbradoAjeno` (puro, §6.4); `OpcionesCfdiExpress` |
| Cambios en FIS | `CapacidadesDeProveedor` (§5.1); `SolicitarComprobante` y rearmado con la rama «sella el proveedor»; `ProcesadorDeCola` con la regla de §6.8; verificación de §6.4; rutas de §5.2; textos de rechazo; `ProveedorSimulado` con `RechazoDefinitivo` configurable y el modo «sella el proveedor» |
| Migración | `fis/0007_solicitud_al_proveedor.sql` (§4) |
| Registro | `FiscalModulo` registra el adaptador siempre; sin dirección ni credencial responde `fis.proveedor.no_configurado` |
| Archivos compartidos | `Plataforma.sln`, `Directory.Packages.props` (si hace falta un paquete: ninguno previsto, se usa `HttpClient`) y la migración: un solo programador (regla de exclusividad 6) |
| Pantalla | Configuración fiscal: sección «Proveedor de timbrado» con ambiente, credencial (campos de CE-3), «Probar» y estado; sin mostrar nunca el contenido. Iteración aparte, después del servidor |
| Clasificación | **Compleja** (DEC-104: CFDI, dinero, concurrencia). Integración .NET obligatoria, revisor y segunda revisión con Opus (DEC-170) |
| Orden | Propuesta en `docs/propuestas/fis/iteraciones-propuestas.md`: lo que no depende de dato se puede construir contra un simulador con el contrato confirmado una vez aprobada esta especificación; el convertidor de importes, la global y la cancelación real esperan CE-13, CE-15 y CE-10; la certificación espera la cuenta de sandbox |

## 12. Preguntas abiertas

**Al proveedor (CE).** Se contestan con la documentación vigente y el contrato, por escrito; la respuesta se resume aquí sin datos privados. **Bloquea** = no se programa sin ella.

| # | Pregunta | Bloquea | Por qué |
|---|---|---|---|
| CE-1 | **Respondida** (IT-207): sitio, documentación y OpenAPI; API v1.60.0 | No | Falta solo la política de cambios |
| CE-2 | **Respondida** por la API publicada: sella el proveedor; no hay ruta para XML sellado | No | §6.1; la llave va al proveedor (CO-35) |
| CE-3 | Parcial (2026-12-06): Bearer, crear y revocar llaves en el tablero, sin `x-account-id` con llave de API (R7). Pendiente de dato: caducidad y permisos limitados | No | §5.2 |
| CE-4 | **Respondida** (R8): sandbox gratis e ilimitado, emisor y CSD de prueba por la API, vista previa y validación de receptor. Los errores que el sandbox no provoca se prueban con el simulador | No | Certificación |
| CE-5 | Parcial (R1): repetición, 409 y 422 confirmados; **vigencia 72 h**, no 80. Pendiente de dato: si las 72 h cuentan desde la primera o la última petición | **Sí, hasta que Ortega acepte §6.2.1** (o el proveedor amplíe a 80 h) | §6.2, §6.2.1 |
| CE-6 | **Respondida en negativo** (R4): el listado sin `status` incluye todos los estados, pagina de 100 en 100, y una lista vacía **no** prueba que no se timbró | No | `ConsultaPorReferencia = false`; la búsqueda solo sirve para encontrar (§6.2.1) |
| CE-7 | **Respondida:** la fecha la pone el emisor, hasta 70 horas atrás; fuera de rango, 400 `fecha_out_of_range` (§6.1) | No | Se comprueba en la certificación |
| CE-8 | Parcial (R2): 429 no procesada; 500 y 503 no garantizan nada; `needsReconciliation` se consulta por id. Pendiente de dato: código de cuenta suspendida, cuándo se resuelve `needsReconciliation`, si un rechazo es definitivo (D-07) | No para programar (`RechazoDefinitivo = false`) | §6.3, §6.8 |
| CE-9 | **Respondida:** XML, PDF y acuses por id, ligas de 15 minutos; conservación de 5 años; copia propia recomendada (R10) | No | §6.5 |
| CE-10 | Parcial (R6): ruta, idempotencia, un timbre por cancelación, 202 `cancelled` con acuse, 422 `sat_rejected` con `satStatus`. Pendiente de dato: aceptación del receptor y fin de `cancel_pending`, timbre de una cancelación rechazada, relacionados, consulta ante el SAT | No para programar contra el simulador; **sí para encender la cancelación real** | §6.7 |
| CE-11 | **Respondida** (R3): dos PAC; un reintento con la misma clave puede ir al otro; la protección es la clave y no reintentar con `needsReconciliation` | No | §6.2, §6.4 punto 5 |
| CE-12 | **Respondida** (R9): 1,000 conceptos; 300 peticiones por minuto por llave, ajustable. El cuerpo de 1 MB sigue solo publicado | No | §6.9 |
| CE-13 | Parcial (R5): sin descuento por concepto; `cartDiscount` prorrateado; `lineDecimals` 2 o 6; totales a 2. Pendiente de dato: regla de redondeo por concepto y criterio de prorrateo | **Sí** | §6.1.1; cuadre BR-CAT-006 |
| CE-14 | Parcial (R10, RP): sin nivel de servicio salvo acuerdo escrito; saldo prepagado sin vencimiento; costo fuera del repositorio | No para programar; sí para encender | Lo decide el negocio; fuera del repositorio |
| CE-15 | **Nueva** (2026-12-06): ¿cómo se expresa en la global una venta con varias tasas o exentos, si el concepto lleva una sola `ivaRate`? ¿Cómo cuadra el impuesto calculado por el proveedor con el cobrado? | **Sí para la global** | §6.1.1; SPEC-FIS-001 §6.1 punto 10 |

**Al contador y al negocio** (ya en `docs/cuestionario-contador.md`): CO-28 (el proveedor es aceptable y está en regla), CO-35 (aceptar que el proveedor tenga el certificado y selle; quién lo carga) y CO-29 (casos de certificación). Sin CO-35 no se carga ningún certificado (D-15).

**Técnicas** (las resuelve el coordinador, DEC-076 A)
- **T-H1.** Cómo recibe el adaptador la credencial sin cambiar las firmas del puerto. Recomendación: un lector interno de credenciales por empresa y ambiente, con la empresa tomada del `ContextoDeAuditoria` que ya llena el procesador; se descifra por llamada y se limpia.
- **T-H2.** Guardar el cuerpo de la solicitud como `tipo = 'solicitud'` (migración `fis/0007`) o regenerarlo al enviar. Recomendación: guardarlo; regenerar arriesga bytes distintos con la misma clave.
- **T-H3.** Proyecto propio o carpeta dentro de `Fiscal.Aplicacion`. Recomendación: proyecto propio; aísla los tipos del proveedor y una prueba de arquitectura lo vigila.
- **T-H4.** Al aprobar: agregar esta especificación al índice `08-specifications/README.md` y reflejar D-07 en SPEC-FIS-001 §6.1 punto 8 (enmienda), fuera de este archivo.
- **T-H5.** Respuesta 202 `stamping` (confirmada, R1; puede durar horas con un certificado recién estrenado): dónde se guarda el identificador del proveedor. **Propuesta (2026-12-06):** `fis_comprobante.proveedor_documento_id` y `fis_cola.clave_primer_envio_en` en `fis/0007` (§4); la consulta la hace el adaptador dentro de `TimbrarAsync` y `CancelarAsync` (§6.2.1), sin cambiar las operaciones del puerto. Para eso el adaptador necesita leer y anotar el id: se pasa en la solicitud y vuelve en el resultado como dato opaco (cambio aditivo del puerto que decide el coordinador en el plan técnico).
- **T-H6.** Margen técnico de la vigencia (`MargenVigenciaMinutos`, §6.2.1). Recomendación: al menos la duración máxima de una llamada (30 s de `ProveedorProtegido`) más la diferencia tolerada entre relojes; el número lo fija el coordinador.
- **T-H7.** Vista previa antes del primer envío (§6.1.2): se recomienda; cuesta una petición por armado contra el límite de 300 por minuto.

## 13. Aprobación

| Aprobador | Fecha | Decisión |
|---|---|---|
| Dueño del producto | Pendiente | Aprobar el diseño; las CE bloqueantes se contestan antes de programar |
| Contador del cliente | Pendiente | CO-28, CO-29 y CO-35 antes de encender |
