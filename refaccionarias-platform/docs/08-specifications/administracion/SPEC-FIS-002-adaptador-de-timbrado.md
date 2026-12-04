# SPEC-FIS-002 — Adaptador del proveedor de timbrado

| | |
|---|---|
| Módulo | FIS |
| Entrega | E1 (iteración H de SPEC-FIS-001 §6.1 punto 19) |
| Estado | **Borrador, pendiente de aprobación.** No se programa hasta aprobarla (DEC-032) y hasta cerrar las preguntas marcadas **bloquea** en §12 |
| Depende de | SPEC-FIS-001 (aprobada para construir sin PAC, DEC-167), iteraciones D a G ya hechas contra el simulador |
| Decisiones | ADR-013; DEC-167; DEC-189 (proveedor: CFDI Express; sitio y custodia del certificado, por confirmar); DEC-204 (D-07 y D-15); DEC-098; DEC-126 y DEC-128 |

> **Lo que esta especificación no hace.** No describe la API de CFDI Express: rutas, nombres de campos, códigos de error, formatos, límites y precios **no se escriben aquí hasta confirmarlos** con su documentación vigente y el contrato (§12). Donde hace falta un dato del proveedor, el texto dice «según CE-n» y remite a la pregunta. No se carga ningún certificado (D-15). La bandera `fis` sigue apagada. Repositorio público: ninguna credencial, URL privada, RFC, nombre ni importe real.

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
| Criterios de aceptación | AC-FIS-01, 03; CP-FIS-100 a 115 (§10) |

## 4. Entidades y modelo de datos

No hay tablas nuevas. Un cambio aditivo, migración **`fis/0007`**:

| Tabla | Cambio | Por qué |
|---|---|---|
| `fis_comprobante_xml` | Agregar `'solicitud'` a la verificación de `tipo` | En el modo «sella el proveedor» lo que se envía no es un XML sellado sino el cuerpo de la solicitud. Se guarda una vez, con su SHA-256, igual que hoy el `sellado`, para que un reenvío mande **los mismos bytes** (T-H2) |

Se usan como están:
- `fis_credencial` (`proveedor = 'cfdiexpress'`, por ambiente), cifrada como la llave (SPEC-FIS-001 §6.1 punto 14).
- `fis_certificado` **sin llave**: en este modo solo guarda el certificado público, con `llave_cifrada`, `nonce` y `etiqueta` nulos (ya admitidos). Sirve para `certificado_id`, `certificado_numero`, la vigencia y la verificación del timbrado. **No se carga mientras CO-35 no tenga respuesta** (D-15).
- `fis_emisor.proveedor` y `fis_emisor.ambiente` (`pruebas` o `produccion`).

## 5. Contratos

### 5.1 Puerto

`IProveedorTimbrado` (SPEC-FIS-001 §6.1 punto 8, `Fiscal.Aplicacion/Proveedores/PuertoDelProveedor.cs`) no cambia de operaciones. Dos cambios aditivos:

```csharp
// CapacidadesDeProveedor gana una propiedad (D-07). El simulador la declara configurable, falsa por omisión.
public sealed record CapacidadesDeProveedor(
    bool SellaElEmisor, bool ConsultaPorReferencia, int TamanoMaximoXml, bool ConsultaReceptor,
    bool RechazoDefinitivo);   // verdadero solo si el proveedor documenta que un rechazo nunca se timbra después

// SolicitudDeTimbrado: en modo «sella el proveedor» los bytes son los de la solicitud guardada (tipo 'solicitud'),
// y la clave de idempotencia es la referencia más el número de armado (§6.2).
```

Capacidades del adaptador `cfdiexpress` mientras §12 no diga otra cosa:

| Capacidad | Valor | Fuente |
|---|---|---|
| `SellaElEmisor` | `false` | DEC-189: sella el proveedor con el certificado que se le carga. Si CE-2 confirma que acepta XML ya sellado, pasa a `true` (§6.6) |
| `ConsultaPorReferencia` | `false` | DEC-189: no documenta búsqueda por referencia propia. `BuscarAsync` responde `NoAdmitido` (CE-6) |
| `TamanoMaximoXml` | Sin valor hasta CE-12 | Mientras, rige `fis.global_maximo_documentos` |
| `ConsultaReceptor` | `false` | No se usa en E1 |
| `RechazoDefinitivo` | `false` | Hasta que CE-8 lo confirme por escrito (D-07) |

### 5.2 Credenciales

| Ruta (base `/api/v1/fis`) | Cuerpo | Respuesta | Permiso |
|---|---|---|---|
| `PUT /emisor/proveedor` | `{ proveedor: "cfdiexpress", ambiente, credencial: { … }, version? }` | 200 `{ proveedor, ambiente, configurada: true, actualizadaEn, version }` | `fis.emisor.administrar` |
| `POST /emisor/proveedor/probar` | `{ ambiente }` | 200 `{ resultado: "correcta" \| "cuentaDetenida" \| "noSeSabe", mensaje }` | `fis.emisor.administrar` |

- La forma de `credencial` (qué campos lleva) la fija CE-3. El servidor la guarda como un bloque opaco cifrado con `AdministrarCredenciales` (ya existe); **nunca la devuelve**: `GET /emisor` solo dice `configurada` y la fecha.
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

Sin la dirección del ambiente del emisor, `GET /preparacion` trae el faltante `proveedor` y facturar responde `fis.proveedor.no_configurado`. El instalador las escribe; no entran al repositorio con valores.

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

### 6.2 Envío y clave de idempotencia

- Cada envío lleva la clave de idempotencia del proveedor (DEC-189: la tiene) con el valor `{referencia}-{armado_numero}` (referencia de 32 hexadecimales, SPEC-FIS-001 §6.1 punto 8). Si CE-5 impone otro formato, se deriva de los mismos dos datos de forma determinista y se documenta aquí.
- Un reenvío del mismo armado manda **los mismos bytes con la misma clave**. Un armado nuevo (volver a fechar) lleva clave nueva; por eso solo se arma de nuevo cuando consta que el anterior no se timbró (SPEC-FIS-001 §6.1 punto 8, «Resolver `porConfirmar`», paso 3).
- **Supuesto que sostiene todo el diseño (CE-5, bloquea):** repetir una clave ya timbrada devuelve el mismo resultado sin timbrar otra vez, durante al menos 80 horas (las 72 de la regla 2.7.2.9 más margen; mejor sin vencimiento). Si la vigencia es menor o el proveedor no lo garantiza, el adaptador no se enciende: un corte largo podría producir dos timbres de la misma venta.
- Llamada por `ProveedorProtegido` (30 segundos, todo lo no reconocido es `NoSeSabe`). Las credenciales se leen descifradas para cada llamada y se limpian después (T-H1).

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

- La tabla «código del proveedor → resultado y categoría» se escribe con CE-8 contestada, como enmienda de esta sección. Mientras no exista, **todo es `NoSeSabe`** y el adaptador no pasa la certificación.
- Cada código de rechazo lleva su texto «qué pasó» y «qué hacer» para la pantalla (SPEC-FIS-001 §6.1 punto 17); el original queda en el detalle plegado y en `fis_bitacora`.
- El adaptador no registra cuerpos de petición ni de respuesta en el registro técnico: llevan datos fiscales de clientes. Solo código HTTP, duración y SHA-256.

### 6.4 Verificación de lo recibido (sella el proveedor)

Precisa SPEC-FIS-001 §6.1 punto 8, «Verificación de lo recibido», para `SellaElEmisor = false`. Antes de guardar como `timbrado`:

1. XML sin DTD ni entidades externas, válido contra el esquema (S2), con un solo timbre y folio fiscal con formato válido.
2. Coinciden con lo guardado en la solicitud: RFC del emisor y del receptor, serie y folio, fecha (CE-7), lugar de expedición, tipo, moneda, subtotal, descuento, impuestos, total, número de conceptos y el importe de cada uno, y los folios fiscales relacionados.
3. `NoCertificado` es el del certificado público activo registrado en `fis_certificado`.
4. El sello del emisor verifica con ese certificado público sobre la cadena original del XML recibido.

Si algo no coincide: se guarda como `noReconocido`, el comprobante queda `porConfirmar` con `requiereAtencion` y no se reintenta solo (como hoy). Un timbrado que no cuadra con la venta **no se acepta** aunque el SAT lo tenga: se resuelve a mano con `POST /comprobantes/{id}/resolver` y, si procede, cancelación.

### 6.5 Recuperación sin búsqueda por referencia

Con `ConsultaPorReferencia = false` rige lo ya construido (SPEC-FIS-001 §6.1 punto 8):

- `porConfirmar` → `BuscarAsync` responde `NoAdmitido` → se reenvían los mismos bytes con la misma clave al mismo proveedor (el del comprobante, nunca el configurado hoy). Si ya estaba, contesta `YaTimbrado` o el mismo `Timbrado`.
- Volver a armar solo si todos los envíos fueron `NoEnviado` o `NoDisponible`. La prueba de «dos `NoExiste`» no existe con este proveedor.
- Si la respuesta a la clave repetida no trae el XML, `DescargarAsync` por folio fiscal (CE-9). Si tampoco se puede, `requiereAtencion`.

### 6.6 Si el proveedor acepta XML ya sellado

Si CE-2 confirma que CFDI Express recibe el XML sellado por el emisor y lo timbra sin volver a sellar, y el negocio y el contador lo prefieren (CO-35), el adaptador declara `SellaElEmisor = true`: la solicitud es la de hoy (`sellado`), el certificado se guarda con llave cifrada en la sucursal y la verificación compara el sello. §6.1 y §6.4 dejan de aplicarse y la migración `fis/0007` no hace falta. **Recomendación:** preferir este modo si existe; la llave no sale del negocio y el XML queda fijo desde la solicitud (SPEC-FIS-001, T2).

### 6.7 Cancelación, estado y descarga

`CancelarAsync`, `ConsultarEstadoAsync` y `DescargarAsync` traducen igual que §6.3, con los resultados de SPEC-FIS-001 §6.1 punto 8. El orden de la sustitución (timbrar el sustituto, después cancelar con motivo 01) lo sigue poniendo FIS, no el proveedor. Qué ofrece el proveedor para cada una es CE-10; si alguna no existe, el resultado es `NoSeSabe` y el caso lo atiende una persona, nunca se da por hecho.

### 6.8 Rechazo por fecha después de un envío incierto (D-07, DEC-204)

Cambia SPEC-FIS-001 §6.1 punto 8 (precisión PD5). Hoy, gastado el único nuevo armado por fecha, el segundo rechazo por fecha pasa a `rechazado` y libera la venta.

**Regla.** Un `Rechazado` con categoría `Fecha` que ya no admite otro armado pasa a `rechazado` y libera el documento **solo si**:
1. el adaptador declara `RechazoDefinitivo = true` (el proveedor documenta por escrito que una solicitud rechazada nunca se timbra después), **y**
2. en el historial del comprobante no hay un envío con resultado `NoSeSabe`, `porConfirmar` o `yaTimbrado` sin XML, de cualquier armado, que no esté resuelto por la prueba de no timbrado.

Si no se cumplen las dos: queda `porConfirmar` con `requiereAtencion` y motivo «Rechazo por fecha después de un envío incierto: confirme en el portal del proveedor o del SAT». No se reintenta solo. Se resuelve con `POST /comprobantes/{id}/resolver` (la única puerta manual). La venta sigue amparada mientras tanto: no entra a la global ni se puede facturar de nuevo.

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
| Respuesta que no se entiende | `NoSeSabe` → `porConfirmar` → reenvío con la misma clave |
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

**Certificación** [CONT]: los casos del contador (CO-29) en el ambiente de pruebas del proveedor, con datos ficticios y el certificado de prueba que indique el proveedor (CE-4), en una PC fuera de la CI. Resultado en el acta, sin XML ni datos en el repositorio (lista de liberación §7.2).

**Mutaciones que deben morir** (DEC-110)
1. Clasificar como `NoEnviado` una falla posterior a abrir la conexión.
2. Clasificar un código desconocido como `Rechazado` o `NoDisponible`.
3. Generar la clave de idempotencia con algo distinto de referencia y número de armado (por ejemplo, al azar o con la hora).
4. Reenviar un armado con bytes recalculados en lugar de los guardados.
5. Aceptar un timbrado sin comparar total, receptor, folio o número de certificado.
6. Liberar la venta en el segundo rechazo por fecha con un envío incierto previo, o con `RechazoDefinitivo = false`.
7. Escribir la credencial o el cuerpo de la petición en el registro técnico o la bitácora.
8. Tomar la dirección del proveedor de una constante en lugar de la configuración.

## 11. Plan técnico

| Elemento | Detalle |
|---|---|
| Proyecto | `Modulos/Fiscal/Fiscal.CfdiExpress` **nuevo**, referenciado por `Fiscal.Api`; ningún tipo del proveedor sale de él (T-H3) |
| Clases | `ProveedorCfdiExpress : IProveedorTimbrado`; `ConvertidorDeSolicitud` (puro); `ClasificadorDeRespuestas` (puro); `VerificadorDeTimbradoAjeno` (puro, §6.4); `OpcionesCfdiExpress` |
| Cambios en FIS | `CapacidadesDeProveedor` (§5.1); `SolicitarComprobante` y rearmado con la rama «sella el proveedor»; `ProcesadorDeCola` con la regla de §6.8; verificación de §6.4; rutas de §5.2; textos de rechazo; `ProveedorSimulado` con `RechazoDefinitivo` configurable y el modo «sella el proveedor» |
| Migración | `fis/0007_solicitud_al_proveedor.sql` (§4) |
| Registro | `FiscalModulo` registra el adaptador siempre; sin dirección ni credencial responde `fis.proveedor.no_configurado` |
| Archivos compartidos | `Plataforma.sln`, `Directory.Packages.props` (si hace falta un paquete: ninguno previsto, se usa `HttpClient`) y la migración: un solo programador (regla de exclusividad 6) |
| Pantalla | Configuración fiscal: sección «Proveedor de timbrado» con ambiente, credencial (campos de CE-3), «Probar» y estado; sin mostrar nunca el contenido. Iteración aparte, después del servidor |
| Clasificación | **Compleja** (DEC-104: CFDI, dinero, concurrencia). Integración .NET obligatoria, revisor y segunda revisión con Opus (DEC-170) |
| Orden | 1) preguntas bloqueantes de §12; 2) enmienda con el mapeo y la tabla de códigos; 3) servidor; 4) pantalla; 5) certificación |

## 12. Preguntas abiertas

**Al proveedor (CE).** Se contestan con la documentación vigente y el contrato, por escrito; la respuesta se resume aquí sin datos privados. **Bloquea** = no se programa sin ella.

| # | Pregunta | Bloquea | Por qué |
|---|---|---|---|
| CE-1 | ¿Cuál es el sitio oficial y la documentación vigente (versión de la API)? DEC-189 lo deja por confirmar | Sí | Todo lo demás se confirma contra ella |
| CE-2 | ¿Acepta XML ya sellado por el emisor, o solo datos que sella él? | Sí | Decide el modo (§6.1 o §6.6) y dónde vive la llave |
| CE-3 | ¿Qué forma tiene la credencial (llave de API, usuario y contraseña, token), por ambiente? ¿Cómo se rota y quién administra la cuenta? | Sí | Campos de §5.2 |
| CE-4 | Direcciones de pruebas y producción; ¿qué RFC y certificado de prueba usa su ambiente de pruebas? | Sí | §5.3 y certificación |
| CE-5 | Clave de idempotencia: formato y longitud; **vigencia** (¿al menos 80 horas?); ¿qué devuelve al repetirla tras timbrar (mismo resultado con XML)?; ¿rechaza la misma clave con otro cuerpo? | Sí | Sin esto no hay garantía de un solo timbre (§6.2) |
| CE-6 | ¿Hay alguna consulta por clave de idempotencia o por serie y folio? | No | Activaría `ConsultaPorReferencia` y la prueba de «dos `NoExiste`» |
| CE-7 | ¿La fecha del comprobante la pone el emisor en la solicitud o el proveedor al recibirla? ¿Qué hace con una solicitud de más de 72 horas? | Sí | Verificación §6.4 y nuevo armado |
| CE-8 | Catálogo de respuestas: ¿cómo distingue «no procesada», rechazo de datos, credencial inválida, sin timbres y suspendida? ¿Documenta que un rechazo es definitivo (D-07)? | Sí | Tabla de §6.3 y `RechazoDefinitivo` |
| CE-9 | ¿Devuelve el XML timbrado completo? ¿Permite descargar XML y acuse por folio fiscal? | Sí | Guardado y recuperación |
| CE-10 | Cancelación: ¿motivo y folio sustituto, acuse, aceptación del receptor y consulta de estado? | Sí para F | §6.7 |
| CE-11 | ¿Con qué PAC timbra? ¿Siempre el mismo, o puede cambiarlo sin aviso? | Sí | La regla «el mismo PAC no certifica dos veces» (SPEC-FIS-001 §6.1 punto 2, regla 3) solo protege si es el mismo |
| CE-12 | Límites: tamaño, conceptos por comprobante (global) y peticiones por minuto | No | Partir la global (T8) |
| CE-13 | Mapeo de cada campo; ¿respeta los importes enviados o los recalcula?; ¿admite relaciones, información global y egresos? | Sí | §6.1; cuadre BR-CAT-006 |
| CE-14 | Contrato, costo por timbre, soporte, salida de comprobantes al cambiar de proveedor y tratamiento de datos personales | No para programar; sí para encender | Lo decide el negocio; fuera del repositorio |

**Al contador y al negocio** (ya en `docs/cuestionario-contador.md`): CO-28 (el proveedor es aceptable y está en regla), CO-35 (aceptar que el proveedor tenga el certificado y selle; quién lo carga) y CO-29 (casos de certificación). Sin CO-35 no se carga ningún certificado (D-15).

**Técnicas** (las resuelve el coordinador, DEC-076 A)
- **T-H1.** Cómo recibe el adaptador la credencial sin cambiar las firmas del puerto. Recomendación: un lector interno de credenciales por empresa y ambiente, con la empresa tomada del `ContextoDeAuditoria` que ya llena el procesador; se descifra por llamada y se limpia.
- **T-H2.** Guardar el cuerpo de la solicitud como `tipo = 'solicitud'` (migración `fis/0007`) o regenerarlo al enviar. Recomendación: guardarlo; regenerar arriesga bytes distintos con la misma clave.
- **T-H3.** Proyecto propio o carpeta dentro de `Fiscal.Aplicacion`. Recomendación: proyecto propio; aísla los tipos del proveedor y una prueba de arquitectura lo vigila.
- **T-H4.** Al aprobar: agregar esta especificación al índice `08-specifications/README.md` y reflejar D-07 en SPEC-FIS-001 §6.1 punto 8 (enmienda), fuera de este archivo.

## 13. Aprobación

| Aprobador | Fecha | Decisión |
|---|---|---|
| Dueño del producto | Pendiente | Aprobar el diseño; las CE bloqueantes se contestan antes de programar |
| Contador del cliente | Pendiente | CO-28, CO-29 y CO-35 antes de encender |
