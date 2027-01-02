# SPEC-SYN-002 — Sincronización entre sucursal y central

| | |
|---|---|
| Módulo | SYN (cada módulo aplica y exporta sus propios datos por contrato) |
| Entrega | V1. Lo de §13 se corrige **antes**, en E1 |
| Estado | **Aprobada** el 2026-12-02 por el dueño del producto (DEC-140); **no se programa hasta V1** |
| Depende de | SPEC-CORE-001, SPEC-CORE-002, SPEC-SYN-001, SPEC-INS-001 |
| La usan | SPEC-SYN-003 (portal central), SPEC-SYN-004 (licencias) |
| Decisiones | ADR-002, ADR-004, ADR-009, ADR-011, ADR-012, ADR-014, ADR-016; DEC-037, DEC-040, DEC-093, DEC-096 y DEC-138 |

## 1. Objetivo

Que lo que ocurre en cada sucursal llegue al central una sola vez, completo y en orden, y que el catálogo, los precios y la configuración bajen sin que la sucursal deje de vender ni un minuto, con o sin internet.

## 2. Alcance

**Incluye:**
- enlace de una sucursal con el central (identidad del servidor, alta, suspensión y cambio de equipo);
- envío de la bandeja de salida; recepción idempotente; orden y huecos; aplicación en el central;
- cola de revisión y conflictos;
- dueño de cada dato y paso de la propiedad al activar el central;
- versiones completas de catálogo, precios y configuración; flujo de cambios hacia la sucursal (terceros, saldos, existencia en red);
- línea base (la historia de E1) y carga inicial de una sucursal nueva;
- versiones de evento y de esquema; restauración de un respaldo; conciliación diaria; monitoreo;
- recursos del central.

**No incluye:**
- las pantallas y el acceso del portal (SPEC-SYN-003) ni las licencias (SPEC-SYN-004);
- el modo emergencia: lo cubren ADR-015 (Aceptado, DEC-243) y SPEC-SYN-005. Este diseño no lo impide (§9.4);
- el traspaso entre sucursales: aquí viajan sus eventos; su proceso necesita una especificación propia de INV, porque hoy origen y destino son de la misma sucursal;
- el crédito consolidado: aquí viajan los cargos y abonos; las reglas son de FIN en V1;
- la operación sin servidor de sucursal (V2);
- las fotografías del taller: bajo demanda, más adelante.

## 3. Requisitos, reglas e historias

| Tipo | Identificadores |
|---|---|
| Requisitos | FR-SYN-007 a 012; FR-CORE-020; habilita FR-INV-016 y FR-REP-009 |
| Reglas | BR-SYN-004, 005 y 007; BR-CORE-001, 002, 003, 007 y 009 |
| No funcionales | NFR-SIN-01 a 03; NFR-ESC-02 a 04; NFR-ACT-02 |
| Historias | US-SYN-010 a 013 |
| Casos de uso | UC-SYN-02, UC-SYN-03 |
| Pruebas | PS-53, PS-55; los casos de §11 |

## 4. Principios del diseño

1. **La sucursal siempre llama.** El central nunca abre una conexión hacia la sucursal. Lo que el central quiere pedir espera como **orden** hasta la siguiente llamada.
2. **La venta no espera a la red.** Ninguna operación de mostrador llama al central dentro de su transacción.
3. **Se sincronizan hechos, no tablas** (BR-SYN-007). La única lectura de tablas es la línea base: una vez, en un solo sentido y con corte exacto.
4. **Recibido no es aplicado.** El central confirma cuando ya guardó el evento en disco. Aplicarlo es otro paso, con su propio avance.
5. **El hecho manda.** Una venta que ya ocurrió se acepta, aunque contradiga al central. El problema se anota y lo resuelve una persona.
6. **El central copia, no recalcula.** Guarda el importe, el costo y la existencia resultante que calculó la sucursal.
7. **Todo dato consolidado dice hasta cuándo está al día** (NFR-SIN-03).

## 5. Dueño de cada dato

Afina `arquitectura-sincronizacion.md` §2 con lo ya construido. «Dueño» es quien puede modificar; los demás tienen copia.

| Dato | Dueño con central activo | Cómo viaja |
|---|---|---|
| Documentos de VEN, POS, COM, FIN, FIS y TAL; movimientos, reservas, conteos, ajustes y traspasos de INV | La sucursal que los hizo | Evento, sucursal → central |
| Autorizaciones de excepciones | La sucursal | Evento |
| Almacenes, ubicaciones, mínimos y máximos, cajas, series de folio, PCs, parámetros de sucursal | La sucursal | Evento informativo |
| Organización, empresa, sucursales | Central | Versión |
| Conceptos, clasificaciones, unidades, impuestos, listas, precios, márgenes, equivalencias, reglas de descuento | Central (empresa) | Versión |
| Roles, permisos por rol, parámetros de empresa y de organización, catálogos generales (motivos, formas de pago) | Central | Versión |
| Usuarios: identidad, estado y roles | Central | Versión |
| Usuarios: **contraseña de mostrador**, intentos y bloqueo | **La sucursal. Nunca sale de ella** (§10) | No viaja |
| Catálogo automotriz de referencia | Central (plataforma) | Versión propia, por diferencias |
| Terceros, contactos, direcciones y unidades | Empresa; la sucursal puede crear y editar | Evento en ambos sentidos |
| Condiciones comerciales y línea de crédito | Central | Evento central → sucursal |
| Saldo de crédito consolidado | Central (lo calcula) | Flujo de cambios |
| Existencia de otras sucursales | Cada sucursal | Flujo de cambios, con fecha |
| Bitácora local | La sucursal | No viaja completa; viajan las autorizaciones y lo que cada evento declara |

**Mientras haya una sola sucursal sin central,** ella es dueña de todo. La propiedad pasa una sola vez, en el alta (§8.6).

**Escritura cerrada.** Con el central activo, las rutas de la sucursal que modifican un dato del central responden 409 `syn.dato.lo_administra_el_central`. La lectura no cambia.

**Alta urgente en mostrador** (duda N2). Propuesta: la sucursal puede **crear** un producto y su precio cuando llega mercancía que no está en el catálogo, pero no editar los del central. Nace con la marca «por revisar», se vende de inmediato y sube como evento. El central lo adopta o lo une con uno que ya exista.

## 6. Entidades y modelo de datos

Nombres provisionales; se confirman al escribir el modelo físico. `syn_bandeja_entrada`, `syn_revision`, `syn_version_recibida` y `syn_estado_sucursal` ya están en `catalogo-tablas.md`.

| Tabla | Vive en | Contenido |
|---|---|---|
| `syn_bandeja_contador` (existe) | Sucursal | Agrega `epoca` (§8.9) |
| `syn_bandeja_salida` (existe) | Sucursal | Agrega `operacion_id` (**ahora**, §13) y `epoca` (V1) |
| `syn_enlace` | Sucursal | Dirección del central, identificador del enlace, huella de la clave propia, época, `recibido_hasta`, `purgable_hasta`, cursor del flujo de cambios, última llamada correcta, estado |
| `syn_sucursal_enlace` | Central | Sucursal, clave pública del servidor, época vigente, estado (`porEnlazar`, `activo`, `suspendido`, `revocado`), quién la dio de alta |
| `syn_bandeja_entrada` | Ambos | `id` del evento (llave primaria), sucursal de origen, época, secuencia, operación, tipo, versión, cuerpo, resumen SHA-256, recibido, aplicado, estado (`recibido`, `aplicado`, `enEspera`, `enRevision`, `descartado`). Llave única: sucursal, época y secuencia |
| `syn_revision` | Central | Operación, motivo, intentos, resolución, quién, cuándo y nota |
| `syn_version_publicada` | Central | Ámbito, empresa, número, autor, fecha, nota, versión mínima de la aplicación, tamaño, resumen, firma y `huella_borrador` (SHA-256, 32 bytes; nula en las versiones anteriores a DEC-282; §8.5) |
| `syn_version_recibida` | Sucursal | Ámbito, número, estado (`descargando`, `validada`, `en_espera`, `activa`, `rechazada`; `en_espera` es la versión validada que aguarda la confirmación de una persona, §8.5), motivo, activada en |
| `syn_cambio` | Central | Flujo de cambios por sucursal destino: cursor, tipo, versión, cuerpo |
| `syn_orden` | Central | Sucursal, tipo, cuerpo, quién la pidió, vence, estado, resultado |
| `syn_estado_sucursal` | Central | Última llamada, versión, `recibido_hasta`, `aplicado_hasta`, pendientes, versiones activas, disco, respaldo, desfase del reloj |
| `syn_conciliacion` | Central | Sucursal, día, módulo, totales de la sucursal, totales del central, diferencia, estado |

En el central, las tablas de negocio son **las mismas** de la sucursal (ADR-002) y tienen datos de varias organizaciones. Efectos que hay que resolver al construir:

| Construido hoy | Qué pasa en el central | Solución en V1 |
|---|---|---|
| `uq_core_organizacion_nombre` (`core/0001:18`) | Dos clientes con el mismo nombre chocan | Quitar la llave única en todas las bases (una sucursal tiene una sola organización); el identificador es quien distingue |
| `uq_inv_movimiento_secuencia` es un autoincremento | El número de la sucursal no se puede conservar | El central asigna el suyo al aplicar en orden. El kardex se lee por sucursal y almacén, y el orden se mantiene |
| `creado_por` es llave foránea a `core_usuario` en casi todas las tablas | Un evento de un usuario que el central no conoce no entra | Los usuarios llegan antes: en la línea base y después como versión |
| `prefijo` de la serie nace vacío (`core/0005:270`) y es único solo en su sucursal | Dos sucursales pueden emitir el mismo folio visible, contra `arquitectura-multiempresa.md` §6 | El central rechaza publicar dos sucursales de la empresa con el mismo prefijo para un tipo de documento |
| `core_modulo_habilitado` es por empresa | No se puede habilitar un módulo en una sucursal y en otra no (`arquitectura-modular.md` §6 dice que sí) | Agregar el nivel de sucursal cuando la licencia lo necesite (SPEC-SYN-004) |
| La zona horaria es de la empresa, no de la sucursal | Dos sucursales en zonas distintas cortan el día a la misma hora | Agregar la zona a la sucursal, con la de la empresa por omisión |

## 7. Contratos

### 7.1 Rutas del enlace (las sirve el central; las llama el servidor de la sucursal)

HTTPS, JSON comprimido con gzip, ruta base `/api/v1/syn/enlace`. Errores con el formato de `catalogo-api.md`.

| Operación | Ruta | Cuerpo y respuesta |
|---|---|---|
| Enlazar | `POST /alta` | `{ codigo, clavePublica (JWK P-256), version, identidad: { organizacionId, empresaId, sucursalId } \| null }` → 201 `{ enlaceId, organizacionId, empresaId, sucursalId, modo: "adoptar"\|"nueva", epoca }`. Código de un solo uso y con vencimiento; error uniforme 422 `syn.enlace.alta_no_valida`. Vida del código de enlace: 15 minutos, como parámetro técnico revisable. Intentos: la misma regla de la activación de PC (DEC-094, DEC-212): 5 en 15 minutos por origen y por código, 15 minutos de espera, 422 uniforme |
| Desafío y acceso | `POST /desafios`, `POST /accesos` | El mismo mecanismo de ADR-016 entre servidores: 32 bytes de un solo uso, firmados con ECDSA P-256 → token opaco de vida corta |
| Latido | `POST /latido` | `{ epoca, version, secuenciaActual, pendientes, versiones: [ { ambito, numero } ], reloj, disco, respaldo }` → `{ horaCentral, recibidoHasta, aplicadoHasta, purgableHasta, versionesDisponibles, hayCambios, ordenes, licencia }` |
| Enviar eventos | `POST /eventos` | `{ epoca, desde, eventos: [ sobre ] }` → 200 `{ recibidoHasta, aplicadoHasta, purgableHasta }` |
| Bajar cambios | `GET /cambios?desde&limite` | `{ cambios: [ sobre ], siguiente }` |
| Versiones | `GET /versiones/{ambito}/{numero}`; `GET …/partes/{n}` | Índice con resúmenes y firma; partes que se pueden reanudar |
| Línea base | `POST /linea-base`, `PUT /linea-base/{id}/partes/{n}`, `POST /linea-base/{id}/cerrar` | Subida por partes con resumen; al cerrar se comparan los totales |
| Órdenes | `POST /ordenes/{id}/resultado` | `{ estado, detalle }` |
| Conciliación | `POST /conciliaciones` | `{ dia, modulos: [ { modulo, totales } ] }` → `{ diferencias }` |

**Identidad en el alta (DEC-293, IT-727a).** `identidad` es la de la base local de la sucursal (nula si no tiene organización). Con código `adoptar` el central exige que sea igual a la del enlace; con `nueva`, nula, igual, o parcial (`organizacionId` y `empresaId` nulos, solo `sucursalId`: la fila de su sucursal aún no llegó) con la misma sucursal del enlace. Si no se cumple responde 422 `syn.enlace.identidad_no_coincide` (solo después de validar el código; con un código inválido sigue el 422 uniforme `alta_no_valida`), no consume el código, cuenta el intento para el límite de 5 en 15 minutos y lo anota en la bitácora con las dos identidades. La sucursal vuelve a comparar la respuesta con su base y, si difiere, no guarda el enlace ni la llave. La adopción de identificadores se hace antes del alta, con la ficha de adopción (§8.6 paso 1); el alta solo comprueba que coincidan. Una sucursal adoptada cuya línea base no se ha aceptado solo admite códigos `adoptar`: pedir `nueva` responde 409 `core.adopcion.linea_base_pendiente`.

**Sobre del evento.** Es el de `catalogo-api.md` §7 más `epoca` y `operacionId`:

```json
{ "id": "…", "tipo": "ven.documento.confirmado", "version": 1,
  "organizacionId": "…", "empresaId": "…", "sucursalId": "…",
  "dispositivoId": "…", "usuarioId": "…", "operacionId": "…",
  "epoca": 1, "secuencia": 48213, "ocurrio": "2026-12-15T16:32:07.123Z", "datos": { } }
```

La organización no está en la bandeja: la agrega el despachador a partir de la empresa. La hora va en tiempo universal; la fecha local del negocio viaja dentro de `datos` cuando importa (ventas, cortes), porque la zona puede cambiar después.

**Errores de `POST /eventos`:**

| Código | Cuándo | Qué hace la sucursal |
|---|---|---|
| 401 | Token vencido | Pide otro y repite |
| 403 `syn.enlace.suspendido` o `.revocado` | El administrador cortó el enlace | Deja de enviar, sigue vendiendo y avisa al administrador |
| 403 `syn.enlace.identidad_distinta` | Un evento trae otra organización, empresa o sucursal | Se rechaza el lote completo y suena la alerta (PS-55). Mientras no exista el sistema de avisos (V1-c), la alerta es un renglón de bitácora con tipo propio y una marca en `syn_estado_sucursal`; el aviso visible llega con V1-c |
| 409 `syn.lote.hueco` con `recibidoHasta` | `desde` es mayor que lo recibido más uno | Reenvía desde `recibidoHasta + 1` |
| 409 `syn.lote.epoca` con `epocaVigente` | La época no es la vigente | Procedimiento de restauración (§8.9) |
| 409 `syn.lote.secuencia_usada` | La misma secuencia llega con otro evento | Se detiene el envío y suena la alerta: hay dos servidores o una restauración sin declarar |
| 413 | El lote pesa más que el tope | Parte el lote a la mitad |
| 422 `syn.version.no_soportada` con `versionMinima` | La aplicación de la sucursal es muy vieja | Deja de enviar y conserva todo hasta actualizarse |
| 429 o 503 con `Retry-After` | El central está ocupado | Espera ese tiempo |

### 7.2 Contratos en proceso (los define CORE; cada módulo los implementa)

SYN no conoce las tablas de nadie. Cada módulo aporta lo suyo y sigue dependiendo solo de CORE.

| Contrato | Lo implementa | Para qué |
|---|---|---|
| `IAplicadorDeEvento` `{ Tipos, Versiones, Claves(sobre), AplicarAsync(sobre) }` | El módulo dueño del evento | Escribir en el central lo que dice el evento. Corre en la transacción que abre SYN. `Claves(sobre)` devuelve los documentos o registros que toca la operación (§8.3 punto 5). `AplicarAsync` devuelve `Aplicado`, `Falta(ref)` (referencia aún no recibida), `OtraEmpresa(ref)` (referencia de otra empresa) o `Error` (§8.3 punto 6) |
| `IConversorDeEvento` `{ Tipo, DeVersion, Convertir }` | El módulo dueño | Llevar un cuerpo viejo a la versión actual |
| `ISeccionDeVersion` `{ Ambito, ExportarAsync, ValidarAsync, ActivarAsync }` | CORE, CAT, AUT y VEN (descuentos) | Publicar y activar versiones |
| `IExportadorDeLineaBase` `{ Modulo, ExportarAsync, CargarAsync(parte), TotalesAsync(desde, hasta) }` | Todos | Línea base y conciliación. `ExportarAsync` es el lado de la sucursal; `CargarAsync(parte)` es el lado del central y carga una parte de la línea base; `TotalesAsync(desde, hasta)` da los totales del módulo para el día o rango que se concilia |
| `IOrdenDelCentral` `{ Tipo, EjecutarAsync }` | SYN y CORE | Ejecutar lo que pidió el portal |

En el central, las aplicaciones de eventos no publican eventos nuevos en la bandeja: no hay eco.

**Nota de implementación (IT-406, DEC-240).** Las firmas congeladas en `Core.Contratos/Sincronizacion.cs` precisan dos puntos:
`IExportadorDeLineaBase.ExportarAsync(empresaId, sucursalId)` y `TotalesAsync(sucursalId, desde, hasta)` nombran la sucursal,
porque el central guarda varias; y `ISeccionDeVersion.ValidarAsync(parte)` devuelve la lista de motivos por los que la parte no
se puede activar (vacía si el bloque es válido). La «parte» de la tabla se llama `BloqueDeVersion` y `BloqueDeLineaBase` en el código (parámetro `bloque`), porque «parte» es palabra del giro y no puede aparecer en CORE (regla 2).

**AC-SYN-03 precisado (IT-406, DEC-240).** El criterio «enrolar sin internet» (SPEC-SYN-001) sigue exigiendo que el alta y la
activación de PC no usen red. El enlace con el central usa HTTPS por definición (§7.1), así que la prueba admite `System.Net.Http`
solo en `Plataforma.Sincronizacion.Infraestructura` y solo en los tipos del cliente del enlace; Aplicación y Dominio no referencian
tipos de red (el cliente traduce la falla a `CentralNoDisponibleException`), y los casos de uso de la activación de PC no dependen
del cliente del enlace.

### 7.3 Contenido mínimo de los eventos

**Regla del evento completo.** Un evento de un hecho lleva **todas las filas que ese hecho insertó o cambió**, con sus valores de copia. El central debe poder escribir esas filas sin preguntar nada. Si un dato está en el diccionario como «copia», va en el evento.

- Un evento de **documento** lleva cabecera y líneas.
- Un evento de **maestro** lleva el registro completo después del cambio y su `version`.
- Un evento de **cambio de estado** lleva el estado nuevo, quién, cuándo, el motivo y la autorización.
- **Nunca** lleva contraseñas, tokens, llaves, certificados ni números de tarjeta.
- Los importes van con dos decimales y las cantidades y costos con cuatro. La columna JSON de MySQL guarda los decimales como coma flotante: medido el 2026-12-02, 14 dígitos se conservan exactos y `12345678901234567.89` no. Nuestros tipos (`DECIMAL(14,x)`) caben. Además MySQL reordena las claves: el resumen SHA-256 se calcula sobre el cuerpo leído de la base.

La lista de qué le falta a cada evento de hoy está en §13.

## 8. Flujos

### 8.1 Envío

1. Una tarea del servidor despierta cada `syn.envio.intervalo_segundos`, y también cuando hay eventos nuevos. Una sola tarea por servidor.
2. Lee los eventos desde `recibido_hasta + 1`, en orden, hasta el tope de cantidad o de bytes. **Nunca parte una operación**, salvo que sola exceda el tope.
3. Envía el lote. Si la respuesta llega, guarda `recibido_hasta` y marca `enviado`. Si se pierde, reenvía lo mismo: el central reconoce los repetidos.
4. Ante una falla, espera cada vez más, con un tope y una variación al azar, para que todas las sucursales no regresen a la vez.
5. El latido va aparte y sigue aunque no haya nada que enviar.

**Purga.** Solo se borra un evento **enviado**, más viejo que `syn.bandeja.dias_de_conservacion` **y** con secuencia menor o igual a `purgable_hasta`. Ese número lo da el central: es lo que ya está en su último respaldo externo verificado. Mientras el central no declare un respaldo verificado, `purgableHasta` vale 0 y nada se purga. Así, si el central se pierde y se restaura un respaldo viejo, las sucursales todavía tienen lo que falta y lo reenvían solas.

### 8.2 Recepción

1. Autentica el enlace. Comprueba que organización, empresa y sucursal de **cada** evento sean las del enlace.
2. Compara `desde` con lo recibido: si hay hueco, responde 409 y no guarda nada.
3. Inserta en `syn_bandeja_entrada` en una transacción. Un `id` repetido con el mismo resumen se confirma sin tocar nada (BR-SYN-004). Un `id` repetido con otro contenido es una alerta.
4. Responde. Aplicar ocurre después.

La secuencia de la sucursal no tiene huecos por construcción (una operación que se revierte no consume número). Por eso **un hueco siempre significa pérdida** y nunca se salta solo.

### 8.3 Aplicación

1. Un aplicador por sucursal, en orden de secuencia. Varias sucursales se aplican en paralelo.
2. La unidad es la **operación**: todos los eventos con el mismo `operacionId` se aplican en una transacción. Así nunca se ve en el tablero una venta sin su pago.
3. Cada evento pasa por sus conversores de versión y después por el aplicador de su módulo. Aplicar dos veces no cambia nada: las llaves son los identificadores globales.
4. Si falta un dato que otro evento traerá, la operación queda `enEspera` y se reintenta al aplicar las siguientes. Si pasan `syn.aplicacion.horas_en_espera` o falla por otra razón, va a `enRevision`.
5. Una operación detenida **detiene solo a las que tocan el mismo documento o el mismo registro**. Las demás siguen.
6. El aplicador comprueba que todo identificador citado en el cuerpo pertenezca a la misma empresa. Un identificador de otra organización es revisión y alerta, aunque exista.

### 8.4 Cola de revisión

| Motivo | Qué puede hacer la persona |
|---|---|
| Falta una referencia que no llegó | Reintentar; pedir a la sucursal que reenvíe ese registro (orden `reenviarRegistro`) |
| Folio u otra llave de negocio repetida | Ver los dos documentos; aceptar el segundo con una marca visible; nunca borrar |
| Error al aplicar | Reintentar después de actualizar el central |
| Identificador de otra organización | Solo el operador de la plataforma; es un incidente |

Toda resolución pide nota y queda en bitácora (FR-SYN-009). «Descartar» existe solo para eventos informativos, nunca para dinero, inventario o documentos.

### 8.5 Versiones completas (BR-CORE-009)

**Ámbitos.** Dos, para no inventar combinaciones imposibles:
- `empresa`: configuración, usuarios, roles, catálogo, precios y descuentos, **con un solo número**. Un precio nunca llega antes que su producto.
- `automotriz`: el catálogo de referencia, por diferencias, con su propio número.

**Publicar.** Quien administra edita en el portal un borrador y lo publica con una nota. Publicar crea una versión numerada e inmutable. Deshacer es publicar una nueva igual a la anterior: el número nunca baja.

**Bajar y activar:**
1. El latido avisa que hay una versión nueva. La sucursal descarga el índice y las partes que cambiaron; si se corta, sigue donde iba.
2. Verifica los resúmenes y la firma. Carga en tablas de paso. Valida referencias, llaves y que su aplicación alcance la versión mínima.
3. Activa **en una sola transacción**, que solo toca las filas distintas. Las ventas en curso terminan con el precio con que empezaron: cada línea guarda su copia (BR-VEN-007).
4. Si algo falla, queda `rechazada` con su motivo, avisa al central y **sigue la versión anterior**.

**Precio que cambia el mismo día en todas las sucursales.** El precio ya tiene vigencia (`vigente_desde`). Se publica con anticipación, y cada sucursal lo estrena a la hora indicada aunque ese día no tenga internet.

**Borrador y huella (DEC-282).**
- **Dónde vive el borrador.** El borrador de un ámbito son las filas de la empresa en las tablas del central (las mismas de la sucursal, ADR-002). Editarlo es escribir esas tablas con las reglas de cada módulo; no existe una tabla de borrador. Mientras haya enlace, la sucursal no las escribe (409 `syn.dato.lo_administra_el_central`), salvo el alta urgente (SPEC-CAT-003).
- **`huellaDelBorrador`.** SHA-256, en hexadecimal, de la cadena `ambito` + `\n` + por cada bloque, en el orden de registro de las secciones, `ambitoDelBloque:resumenHexDelContenido\n`. Los bloques son los que produce la exportación en ese momento (JSON canónico). No lleva número, autor ni fecha: dos personas que ven el mismo borrador ven la misma huella. Se guarda en `syn_version_publicada.huella_borrador`.
- **Diferencias.** La base de comparación es la última versión publicada del ámbito. Cada sección puede declarar cómo compararse (contrato opcional `IDiferenciasDeSeccion`; CAT lo implementa); las que no lo declaran se comparan por `id` en altas, cambios y bajas.
- **Publicar compara y numera en una sola lectura.** En la misma transacción se exporta, se calcula la huella sobre esa lectura y se compara con la pedida. Si difiere, 409 `syn.version.borrador_cambio` y no se consume número. Si hay faltantes, 422 `syn.version.no_publicable`. Se firma y se guarda todo en esa transacción.
- **Idempotencia.** Si la huella pedida es igual a la `huella_borrador` de la última versión publicada del ámbito, responde 200 con esa versión y no crea otra.
- **Restaurar** crea una versión nueva con el contenido de otra; no cambia el borrador. Las diferencias siguientes muestran lo que se deshizo.
- **La política y el precio viajan juntos.** La política de precios por sucursal (SPEC-CAT-002) va en el mismo bloque de CAT que los precios de empresa: un precio nunca llega sin su política. El precio de sucursal no viaja en la versión: es dato de la sucursal (DV2-10). Al activar, los precios de sucursal que queden fuera del nuevo rango dejan de aplicarse y se listan (DV2-12); no se borran.

**Aplicar o diferir en la sucursal (N3, DEC-284).**
- Tras validar, la sucursal calcula **por su cuenta** la proporción de precios de empresa vigentes (concepto por lista) cuyo importe cambia frente a su versión activa. No confía en ningún dato que mande el central.
- Si la proporción pasa el parámetro **de la sucursal** `syn.version.confirmar_si_cambian_pct`, la versión queda `en_espera`. Se sigue vendiendo con la versión anterior y el latido informa la espera en un campo opcional nuevo, `enEspera` (no sube la versión del contrato).
- Una persona con el permiso local `syn.version.confirmar` la **confirma** o la **rechaza** con motivo (`POST /api/v1/syn/versiones/{ambito}/{numero}/confirmar` y `.../rechazar`). Confirmada, se activa como cualquier versión; rechazada, queda `rechazada` con su motivo y sigue la anterior.
- Si llega una versión más nueva, reemplaza a la que espera y se evalúa de nuevo contra la **activa**: la comparación es siempre acumulada.
- El parámetro es dato de la sucursal y **no viaja en la versión**: si viajara, un intruso en el central podría subirlo en la misma publicación. Nace **sin valor**; sin valor, se aplica sin pedir confirmación y la pantalla de estado de la sucursal muestra «umbral sin capturar». Las pruebas usan un valor marcado «de prueba». **Dato pendiente (solo Ortega):** el valor del umbral y si se mide por proporción de precios que cambian o por magnitud de una baja (DEC-284).

**Imágenes del catálogo:** van por su resumen SHA-256, en descargas aparte que no detienen la activación.

### 8.6 Activar el central en la sucursal que ya opera («adoptar»)

La historia de E1 **no** se reconstruye con los eventos: los publicados hasta hoy no llevan lo necesario y se purgan a los 90 días. Sube como **línea base**, desde las tablas, que sí la tienen completa.

1. **La identidad nace de la sucursal** (DEC-348, SC-041).
   a. La sucursal emite su **ficha de adopción** (`ficha-de-adopcion`): organización, empresa y sucursal con sus identificadores y datos, y un resumen SHA-256 que detecta copias dañadas. No lleva secretos y no cambia nada.
   b. En el central, `invitar-administrador --ficha` crea la organización con ese identificador e invita a su administrador.
   c. En el portal, «Adoptar sucursal existente» crea la empresa y la sucursal con los identificadores de la ficha. No crea series de folio: llegan con la línea base. Nunca cambia un identificador ni un registro que ya exista.
   d. Se genera el código de enlace con modo `adoptar`.

   Se adopta **una sola** sucursal por organización, y la organización no debe tener otra empresa ni sucursal; las demás entran después como `nueva` (§8.7). Si el central ya tiene al cliente con otro identificador, se reinstala el central: borra todo sin vuelta atrás y se confirma por escrito el día que se haga; si la organización del cliente aún no existe en él, no hace falta. La ficha no caduca: las diferencias las corrige la línea base. Si los datos difieren, valen los de la sucursal: el portal los muestra en solo lectura, y no admite otra sucursal en esa empresa, hasta que se acepte la línea base (paso 5).
2. La sucursal cierra la edición de datos de empresa (catálogo, precios, roles). **La venta sigue abierta.**
3. Abre una lectura consistente y anota el **corte**: la última secuencia confirmada en esa misma lectura. Todo lo de secuencia menor o igual está en la línea base; lo demás va por eventos.
4. Cada módulo exporta sus tablas en partes. Se sube con reanudación y con límite de velocidad, para no ahogar el internet del negocio. El límite nace sin tope (DEC-348).
5. El central carga y compara totales por módulo: documentos, importes, existencias, saldos y pagos. Si algo no cuadra, no se activa y se puede repetir.
6. El administrador confirma. El central publica la versión 1 con esos datos, la sucursal la activa y la propiedad cambia. Empieza el envío desde corte + 1.

Antes del paso 6 todo se puede abandonar sin efectos en la sucursal.

### 8.7 Sucursal nueva («nueva», FR-SYN-011)

1. En el portal se da de alta la sucursal y se genera el código de enlace.
2. El instalador recibe el código en lugar de los datos del negocio. **No corre `primera-configuracion`**: esa orden crea una organización y una empresa nuevas, que después no se pueden unir.
3. Descarga las versiones activas y los terceros de la empresa. Puede tardar y se puede reanudar.
4. El administrador fija las contraseñas de mostrador, activa las PCs y carga la existencia inicial. La sucursal opera.

**No hay camino automático para unir dos sucursales que nacieron por separado**: sus productos y clientes tienen identificadores distintos. Mientras no exista el central, no se instala una segunda sucursal que después deba consolidarse. Si el negocio la necesita antes, es una duda (N1), no una decisión del instalador.

### 8.8 Flujo de cambios hacia la sucursal

Lo que no es versión baja por un cursor, con el mismo sobre y la misma idempotencia:

| Cambio | Contenido |
|---|---|
| Tercero creado, editado o fusionado en otro lado | El registro completo |
| Condiciones comerciales y línea de crédito | El registro completo |
| Saldo consolidado de un cliente | Saldo, vencido, fecha de cálculo y hasta cuándo está al día cada sucursal |
| Existencia en red | Producto, sucursal, disponible y fecha. Solo lo que cambió. Sin costos |
| Traspaso | Los eventos del origen, para el destino (`inv.traspaso.enviado`, `inv.traspaso.cerrado`), y los del destino, para el origen (`inv.traspaso.recibido`). Las solicitudes entre sucursales (`inv.solicitud_red.*`) viajan en ambos sentidos |

Con internet caído, la sucursal muestra lo último que recibió **con su fecha** (`arquitectura-local-first.md` §3).

### 8.9 Restaurar un respaldo

**En la sucursal.** El respaldo es diario (DEC-121): al restaurar, el servidor olvida hasta un día y vuelve a usar secuencias y folios que ya usó. El central, en cambio, sí tiene lo perdido.

1. El guion de restauración sube la **época** en uno. Una época marca «desde aquí el servidor empezó de nuevo».
2. Al llamar al central, la época nueva cierra la anterior. El servidor viejo, si alguien lo enciende, recibe 409 `syn.lote.epoca` y no puede mezclar sus datos.
3. El central devuelve **lo que la sucursal perdió**: los eventos posteriores al respaldo. La sucursal los aplica con los mismos aplicadores del central y recupera sus ventas, pagos, existencias y folios. La pérdida real baja de un día a lo que no alcanzó a enviarse.
4. Sin internet, abre con **salto de folios** para no repetir los ya impresos, y recupera después. El salto deja un hueco registrado y **autorizado antes de hacerse** (BR-CORE-004, DEC-346): el comando propone los folios por saltar, una persona de la sucursal con `syn.salto_folios.solicitar` pide la firma, otra con `syn.salto_folios.firmar` la da, y el comando solo salta exactamente lo firmado. Sin firma no se aplica nada. No hay firma posterior ni desde el central.

**Límite conocido (DEC-348):** la venta no se bloquea entre la restauración y el salto. En ese lapso los folios nuevos pueden repetir los ya impresos, y una operación recuperada cuyo folio ya tomó una venta nueva queda en revisión. Se mitiga con un aviso en la pantalla «Saltos de folios» y con la bitácora del salto.

**En el central.** Al restaurar, `recibidoHasta` regresa a un número menor. Las sucursales reenvían desde ahí, porque la purga respetó `purgable_hasta`.

**Enmienda DEC-304 (2026-12-23, Ortega):** la restauración recupera la información completa de los registros originales (observaciones, precio manual, regla de descuento, huella original y todos los campos de cada módulo), no solo importes y folios. Mecanismo (opción A): los eventos de VEN, POS, INV y CAT llevan `filas` completas (como COM, FIN, CRM, TAL y FIS, §7.3), cada módulo implementa un restaurador del dueño del dato (`IRestauradorDeEvento`: copia sus filas por id, no publica, no registra cambios hacia otras sucursales, no escribe la copia de otra sucursal) y SYN ordena y aplica con transacción por operación y sin eco; `IFolios` avanza la serie hasta el máximo recuperado. Criterio de aceptación: una prueba de ida y vuelta por módulo (operar, respaldar, operar más, restaurar, recuperar, aplicar) deja la base idéntica fila por fila y la conciliación de §8.10 cuadra. El respaldo local por sucursal (incrementales, copia diaria, almacenamiento externo, retención, pruebas de restauración) es complementario y queda sujeto a una propuesta técnica y económica.

### 8.10 Conciliación diaria

Cada noche la sucursal envía los totales del día local cerrado: número e importe de ventas, cancelaciones y devoluciones; pagos por forma; movimientos por tipo; y existencia total por almacén. El central los compara con lo aplicado. Una diferencia sin eventos pendientes es una alerta. Es la prueba continua de «cero perdidas, cero duplicadas» (NFR-SIN-02).

**Cómo se apaga (SC-039):** la alerta de conciliación se apaga sola cuando todos los días conciliados de la sucursal cuadran, también el que falló; que cuadre solo el siguiente no basta. El día en alerta se repite una vez cada 24 horas. Apagarla deja un renglón de bitácora. Las demás alertas no las tapa ni las apaga la conciliación.

## 9. Conflictos, versiones y excepciones

### 9.1 Conflictos

| Conflicto | Resolución |
|---|---|
| El mismo cliente creado en dos sucursales | Se aceptan los dos y se marcan como posible duplicado. Una persona fusiona (FR-TER-008) |
| Cliente editado en dos lados | Por campo: en condiciones y crédito gana el central; en datos de contacto, la edición más reciente según la hora corregida con el desfase del reloj. Las dos ediciones quedan en bitácora |
| Edición hecha sobre una versión vieja del registro | El evento trae `versionAnterior`; si no coincide, se resuelve por campo y, si los dos cambiaron el mismo, va a revisión |
| Venta a crédito que pasa del límite por saldo atrasado | Se acepta y se reporta como excedida (duda N3) |
| Venta de un producto que el central desactivó | Se acepta: la venta ocurrió |
| Dos sucursales dan de alta el mismo producto | Se aceptan con marca «por revisar»; se unen declarando el sustituto. Nunca se reescriben las ventas |
| Documento con folio repetido en la misma sucursal | Revisión: es señal de una restauración sin declarar |

### 9.2 Versiones de evento y de esquema

- El central se actualiza **antes** que las sucursales (`estrategia-migraciones.md` §5).
- Agregar un campo opcional no cambia la versión del evento. Quitar, renombrar o cambiar el significado, sí, y trae su conversor en el mismo cambio.
- Compromiso mínimo: la versión actual y la anterior (NFR-ACT-02). Propuesta: **conservar todos los conversores**. Cuestan poco y una sucursal que estuvo meses apagada puede ponerse al día.
- Una prueba de contrato guarda un ejemplo literal de cada versión de cada evento y comprueba que se sigue aplicando.
- Cada versión de datos dice la aplicación mínima. La sucursal atrasada sigue con la versión anterior y aparece como «actualización necesaria».

### 9.3 Otras excepciones

| Situación | Tratamiento |
|---|---|
| Días o semanas sin internet | Todo se acumula. No hay tope de días: lo no enviado nunca se purga |
| Disco de la sucursal casi lleno por la bandeja | Alerta al 85 % (NFR-OBS-03). No se borra lo no enviado |
| Reloj de la sucursal mal | El latido mide el desfase. Si pasa de `syn.reloj.desfase_maximo_segundos`, avisa en los dos lados. Los eventos se aceptan con su hora y la marca de desfase |
| El mismo servidor copiado en dos equipos | Se detecta por época o por secuencia usada. El enlace se detiene hasta que una persona decida cuál es el bueno |
| Corte a media activación de una versión | La transacción se revierte; al arrancar, reintenta |
| Cambio del dominio del central | Orden del central con la dirección nueva, firmada; la sucursal la prueba antes de adoptarla |

### 9.4 Lo que este diseño deja listo para el modo emergencia

Identificadores globales, eventos completos, clave pública de las PCs en el central y épocas. El ADR-015 (Aceptado, DEC-243; SC-036) dice que el central abre una **época de emergencia** de la sucursal (punto 3), con su propia serie de folios (punto 5) y una orden nueva `suspenderVenta` en la lista cerrada de §10, y define la conciliación al volver (punto 9) con el patrón de §8.9 y §8.10. El diseño de ese modo está en SPEC-SYN-005; aquí no se diseña más.

## 10. Seguridad

- **Identidad del servidor:** par de claves ECDSA P-256 generado en la sucursal al enlazar. La clave privada se guarda como los demás secretos del instalador (SPEC-INS-001 §6). El central solo guarda la pública. Robar la base del central no permite suplantar a una sucursal.
- **TLS obligatorio** y con certificado válido: público, según el sistema operativo; o, con un central en red local, emitido por la autoridad que se guardó con `confiar-central`, que entonces es la única que cuenta (DEC-342). Un archivo de autoridad dañado detiene el enlace. La sucursal rechaza un certificado inválido: no hay opción para ignorarlo.
- **La contraseña de mostrador no sale de la sucursal.** Es de 4 a 8 caracteres (DEC-085): quien robara sus resúmenes del central las adivinaría en minutos. El central distribuye a la persona, su estado y sus roles. En cada sucursal un administrador le genera su contraseña temporal. El portal usa otra credencial (SPEC-SYN-003).
- **Órdenes permitidas:** lista cerrada (suspender o revocar una PC, reenviar un registro, pedir línea base, cambiar la dirección del central, subir diagnóstico sin datos personales; en V2, `suspenderVenta` de ADR-015, SC-036, y `reanudarVenta`, que la levanta al cerrar la conciliación, DEC-278; y `reactivarPc`, DEC-280; y, para administrar las PCs desde el portal, `altaPc`, `renombrarPc` y `reasignarPc`, DEC-281 y DEC-283). No existe una orden que ejecute texto, SQL o archivos: ninguna lleva texto libre más allá de `nombre`.
- **Órdenes de PC (SPEC-SYN-003 §6).**
  - `altaPc { dispositivoId, nombre, tipo, resumen, venceEn }`: comprueba primero el tope de licencia (`ILicencias`, SPEC-SYN-004); registra la PC `pendiente` con el id dado y guarda el código a partir de `resumen` (SHA-256 hexadecimal; el código en claro no viaja nunca), con `venceEn` como vencimiento. Si la PC ya existe `pendiente`, anula los códigos vigentes y guarda el nuevo; si existe en otro estado, `transicion_invalida`. Rechazos: `nombre_repetido`, `tipo_no_valido`, `codigo_repetido`, `core.licencia.tope_alcanzado`. Publica `syn.pc.actualizada`.
  - `renombrarPc { dispositivoId, nombre }`: aplica a PC pendiente, activa o suspendida; nombre único entre las no revocadas.
  - `reactivarPc { dispositivoId }`: solo desde `suspendida`.
  - `reasignarPc { dispositivoId, cajaId|null }`: la ejecuta POS (`IOrdenDelCentral` en su módulo, sin que POS dependa de SYN). En una transacción quita la PC de su caja anterior y la pone en la nueva. Rechaza si la PC no está activa, si alguna de las dos cajas tiene turno abierto (BR-POS-005), o si la caja destino ya tiene PC (`pos.caja.dispositivo_ya_asignado`; no hay intercambio implícito). Una caja de otra sucursal se trata como `core.no_existe`. Emite `pos.caja.actualizada`.
- **Orden de ejecución.** La sucursal ejecuta las órdenes por orden de emisión: cada una lleva `emitidaEn` y se ordena por ese campo, no por la hora de recepción (las de un mismo latido llegan juntas).
- **El central reutiliza una orden pendiente igual solo si es la última pendiente de esa PC.** Si no, suspender, reactivar y volver a suspender dejaría la PC activa contra la última intención.
- **El `resumen` no se expone.** `GET /ordenes` y la bitácora de la sucursal ocultan `resumen`; tras ejecutarse o vencer se borra del cuerpo en `syn_orden` y en `syn_orden_recibida`. Cada orden queda en la bitácora de la sucursal con quién la pidió.
- **Datos personales y fiscales:** suben los de clientes porque el central consolida. Viajan cifrados y el respaldo del central va cifrado. Los certificados fiscales y las credenciales del PAC **no suben**.
- **Límites:** tamaño del lote, del cuerpo descomprimido y de llamadas por enlace. Un lote que se infla más de lo permitido se corta.
- **Permisos:** `syn.enlace.administrar`, `syn.revision.resolver`, `syn.version.publicar` y `syn.estado.consultar`. Al inicio solo los trae el Administrador de empresa, con alcance de empresa (`permisos.md`). `syn.version.confirmar` (local de la sucursal; DEC-284) confirma o rechaza una versión en espera; qué rol lo trae: `permisos.md`.
- **Estado del enlace en `/syn/estado`:** el campo `central` vale `no-configurado`, `enlazado`, `sin-conexion`, `suspendido` o `revocado` (`catalogo-api.md`).

## 11. Pruebas

Los casos llevan numeración propuesta; se pasan a `casos-prueba.md` al aprobar.

| Caso | Dado, cuando, entonces |
|---|---|
| CP-SYN-60 | Dadas 72 horas sin red con operación simulada de varias PCs, cuando vuelve la red con cortes al azar, entonces los totales del central son iguales y no hay repetidos (NFR-SIN-02) |
| CP-SYN-61 | Dado un lote confirmado cuya respuesta se perdió, cuando se reenvía, entonces nada cambia |
| CP-SYN-62 | Dado un lote que empieza después del siguiente esperado, entonces 409 con `recibidoHasta` y no se guarda nada |
| CP-SYN-63 | Dada una venta con tres líneas y pago, cuando el central se apaga a media aplicación, entonces se ve completa o no se ve |
| CP-SYN-64 | Dado un evento en revisión, cuando llegan ventas de otros documentos, entonces se aplican |
| CP-SYN-65 | Dado un evento con un producto de otra organización, entonces va a revisión, suena la alerta y no se escribe nada |
| CP-SYN-66 | Dada una descarga de versión cortada a la mitad, entonces la sucursal vende con la versión anterior y la descarga continúa donde iba |
| CP-SYN-67 | Dado un precio publicado para mañana y la sucursal sin internet mañana, entonces cobra el precio nuevo desde esa hora |
| CP-SYN-68 | Dada una sucursal restaurada de un respaldo de ayer, cuando enlaza, entonces recupera las ventas de hoy y no repite folios |
| CP-SYN-69 | Dado el servidor viejo encendido después de restaurar en otro equipo, entonces el central lo rechaza |
| CP-SYN-70 | Dado el central restaurado de un respaldo de ayer, entonces las sucursales reenvían lo de hoy solas |
| CP-SYN-71 | Dada la línea base tomada con ventas en curso, entonces ninguna venta falta ni se cuenta dos veces alrededor del corte |
| CP-SYN-72 | Dado un evento de cada versión publicada, entonces el central actual lo aplica |
| CP-SYN-73 | Dados eventos sin enviar más viejos que la conservación, cuando corre la purga, entonces siguen ahí |

**Mutaciones que deben morir** (DEC-110): purgar sin mirar el estado; confirmar antes de guardar; saltar un hueco; no comparar la empresa de las referencias; activar una versión por partes; aplicar sin agrupar por operación.

## 12. Recursos del central

Restricción: un servidor virtual de HostGator, con Linux, .NET 10 y MySQL 8.4. Debe ser **virtual con acceso de administrador**, no hospedaje compartido. En producción, distinto del que usan los agentes de desarrollo (DEC-138).

**Medido el 2026-12-02** (contenedor de MySQL 8.4 con 128 MB de caché, esquema real, 20 000 ventas sintéticas de tres líneas: tres movimientos, documento confirmado, documento pagado y un pago, es decir, seis eventos por venta):

| Medida | Con los cuerpos de hoy | Con los eventos completos de §13 |
|---|---|---|
| Espacio en `syn_bandeja_salida`, con índices | 4.6 KB por venta | 9.5 KB por venta |
| Lote de 500 eventos, solo cuerpos | 161 KB; 18 KB con gzip | 408 KB; 23 KB con gzip (texto sintético repetitivo: en la realidad comprimirá menos) |
| Insertar 120 000 eventos en lotes de 500 | 6.3 s | 7.8 s |

La última fila es solo escribir en una tabla, sin comprobar llaves foráneas ni aplicar: es un techo, no la velocidad del central. Aplicar es más lento y **no está medido**.

**Estimado** (sin medir; se confirma con la prueba de carga antes de producción):

| Etapa | Servidor | Base del cálculo |
|---|---|---|
| Mínimo, 1 a 3 sucursales | 2 núcleos, 4 GB, 80 GB de disco sólido | .NET y MySQL en el mismo equipo. A razón de 25 KB por venta en el central (bandeja, tablas de negocio e índices), 100 000 ventas son 2.5 GB |
| 4 a 10 sucursales, o la primera organización adicional | 4 núcleos, 8 GB, 160 GB | Más caché para los tableros |
| Hasta 50 sucursales (NFR-ESC-03) | 8 núcleos, 16 GB, con la base en otro servidor | Aislar la aplicación de eventos de las consultas del portal |

**Red.** Con un latido por minuto, 50 sucursales son menos de una petición por segundo. La carga está en la línea base y en el catálogo, no en el día a día.

**Cuándo crecer:** por señales, no por número de clientes. Cualquiera de estas, sostenida una semana: el atraso de aplicación pasa de 5 minutos en hora de trabajo (NFR-SIN-01); el disco llega al 70 %; el servidor usa memoria de intercambio; el procesador pasa del 60 % en hora pico; un tablero tarda más que la meta de su reporte.

**Respaldo del central:** diario, cifrado y **fuera de ese servidor**, con restauración probada. La copia que ofrezca el proveedor no cuenta como la única.

**Parámetros** (valores de prueba, revisables; ninguno es dato del negocio): intervalo de envío y de latido, 60 s; lote, 500 eventos o 1 MB; token del enlace, 1 hora; horas en espera, 24; conservación de enviados, 90 días; desfase del reloj, 120 s.

## 13. Lo que se corrige antes, en E1

Revisión de lo construido: `main` en `d4b6927` e INV en `iter/IT-031-inv-servidor`. Rutas relativas a `refaccionarias-platform/`.

**La historia de E1 no se pierde** gracias a la línea base, que lee las tablas. Lo que sigue se corrige ahora por dos razones: lo de §13.1 falla **hoy** en una sucursal sola, y lo de §13.2 cuesta casi nada mientras VEN, POS, FIN y COM no existen.

### 13.1 En el mecanismo

| # | Problema | Dónde | Corrección |
|---|---|---|---|
| 1 | **Interbloqueo en el mostrador.** El evento toma el contador de la sucursal en cuanto se publica y lo retiene hasta confirmar. INV publica en medio de la operación, **antes** de que el llamador tome crédito y folio. Una venta con piezas toma el contador y luego el folio; una venta solo de servicios toma el folio y luego el contador. MySQL mata a una de las dos (error 1213) y nadie la reintenta. Reproducido el 2026-12-02 con SQL sobre el esquema real, en el orden de bloqueo del código (no con la aplicación), en dos casos: ese, y reservar dos líneas contra una salida de la segunda. Además, todas las cajas hacen fila desde el primer movimiento | `BandejaDeSalida.cs:70`; `Libro.cs:346`; orden de bloqueo de `SPEC-VEN-001…md:149`, que pone los eventos al final | `PublicarAsync` valida y **acumula en memoria**. La operación escribe todos los eventos **al final**, justo antes de confirmar (`ConexionOperacion.cs:70`, antes de `CommitAsync`). El contador siempre es el último bloqueo. `IEventos.PublicarAsync` deja de devolver la secuencia (`Transversales.cs:21`); ningún módulo del producto la usa |
| 2 | **La purga borra lo no enviado.** Borra por fecha, sin mirar `estado`. Con el central activo, una sucursal con más de 90 días sin enlace perdería ventas | `BandejaDeSalida.cs:109`; DEC-096 | Agregar `AND estado = 'enviado'`. Sin central, no se purga: son de 4.6 a 9.5 KB por venta (§12). Es lo que ya dice `modelo-fisico.md:149` para los enviados. Cambia DEC-096 |
| 3 | **No se sabe qué eventos son de la misma operación.** Una venta produce seis o más y el central no puede aplicarlos juntos | `syn/0002:15`; `Transversales.cs:12` | Columna `operacion_id`, la misma para toda la transacción. La pone la operación, no el módulo |
| 4 | Ninguna operación se reintenta ante un interbloqueo | `ConexionOperacion.cs:49` | Aun con el punto 1, reintentar la operación completa un número acotado de veces cuando el error es 1213 y la ruta es idempotente. Decisión técnica del coordinador |

### 13.2 En los contratos que todavía no se programan

| Evento | Qué le falta para consolidar | Dónde |
|---|---|---|
| `ven.documento.confirmado` | **Las líneas.** Hoy lleva solo el total: el central no sabría qué se vendió, quién, con qué descuento ni con qué margen. Agregar `clienteNombre`, `vendedorId`, `clase`, `subtotal`, `descuentoTotal`, `impuestos`, `preciosConImpuesto`, importes por tipo de cobertura, `fechaLocal`, `version` y `lineas` con todas las columnas de copia del diccionario §9, sus impuestos, sus autorizaciones, `costoUnitario`, `almacenId`, y la categoría y la marca del producto al vender. Campo opcional `autorizacionCreditoId`, sin subir la versión del evento (por construir en IT-551; DEC-265) | `SPEC-VEN-001…md:185` |
| `ven.documento.pagado` | Los componentes del saldo (`importePagado`, anticipos, saldo a favor, devuelto) y `version`. **Falta un evento cuando un pago parcial baja el saldo**: el central tendría que recalcularlo a partir de los pagos de POS, contra el principio 6. Campo opcional `autorizacionCreditoId`, sin subir la versión del evento (por construir en IT-551; DEC-265) | `SPEC-VEN-001…md:186` |
| `ven.documento.cancelado`, `ven.devolucion.registrada` | `version` y saldos del documento después; en la devolución, `motivoId` y `movimientoId` por línea. Campo opcional `observaciones` en los dos, sin subir la versión del evento (por construir en IT-551; DEC-265). En `ven.devolucion.registrada`, además, `aSaldoPendiente`, `aSaldoFavorAplicado`, `aAnticipos` y `saldoFavorId` (lo que guarda `ven_devolucion` y no viajaba): **obligatorios** para el central; un cuerpo sin ellos no cuadra (`importe` = suma del desglose) y va a revisión. Se agregan sin subir la versión porque no hay sucursal en producción (IT-551; decisión del coordinador por DEC-265) | `SPEC-VEN-003…md:156` y `:157` |
| `ven.cotizacion.creada` | Las líneas. **Falta `ven.cotizacion.actualizada`**: sin él, la cotización del central se queda en la primera versión | `SPEC-VEN-002…md:75` y `:126` |
| `pos.turno.cerrado` | Los renglones por forma de pago (declarado, esperado, diferencia), fondo, tolerancia y autorización | `SPEC-POS-001…md:98` |
| POS: movimiento de caja, reapertura y arqueo | **No tienen evento.** Sin retiros ni reaperturas, la caja de una sucursal no cuadra en el portal. Crear `pos.movimiento.registrado`, `pos.turno.reabierto` y `pos.arqueo.registrado` | `SPEC-POS-001…md:150` y `:158` |
| `pos.pago.registrado` | `referencia`, `compensaAId` en el devuelto y la clave del tipo de forma | `SPEC-POS-001…md:117` |
| FIN: documento por cobrar, línea de crédito y saldo a favor | **No tienen evento.** El crédito es uno en toda la empresa (BR-FIN-001) y el central no podría calcularlo. Crear `fin.documento_cobrar.registrado` (con `vence`), `fin.aplicacion.registrada` (toda fila del libro de aplicaciones, también por devolución o cancelación), `fin.saldo_favor.movido` y `fin.linea_credito.actualizada` | `SPEC-FIN-001…md:142` a `:144` |
| `com.compra.registrada`, `com.recepcion.registrada` | `costoUnitario` e importes por línea, almacén, `movimientoId`, lo autorizado y el tipo | `SPEC-COM-001…md:78` y `:95` |
| COM: cancelar, cerrar y corregir | **No tienen evento:** la compra cancelada seguiría viva en el portal. Crear `com.compra.cancelada`, `com.compra.cerrada` y `com.recepcion.corregida` | `SPEC-COM-001…md:116` y `:133` |

`catalogo-api.md:376` y `:378` afirman lo contrario en varios de estos puntos y se corrigen junto con las especificaciones.

### 13.3 En los módulos ya construidos

| Prioridad | Evento | Qué falta | Dónde |
|---|---|---|---|
| **Ahora,** con INV todavía en revisión | `inv.movimiento.registrado` | `costoUnitario`, `costoPromedioResultante`, `autorizacionId`, `motivoId`, `observaciones` y `creadoEn`. El central no podría valuar el inventario. La nota «ningún valor lleva costos» (`Comun.cs:25`) vale para la bitácora, no para el evento: el central necesita el costo y lo protege por permiso | `Libro.cs:346` |
| **Ahora** | `inv.traspaso.*`, `inv.ajuste.autorizado`, `inv.conteo.*` | Las líneas. `inv.traspaso.enviado` no dice qué se envió: no sirve para un traspaso entre sucursales. Tampoco hay evento al solicitar, autorizar o rechazar un traspaso, al solicitar o rechazar un ajuste, ni al cancelar un conteo. Se agregan a `inv.traspaso.*` (SC-033): `sucursalDestinoId`, `solicitudId`, `cantidadEnviada` y `costoEnvio` por línea, y `operacion_id` y `version` en `enviado`, `recibido` y `cerrado`; y se crean `inv.solicitud_red.registrada`, `.cancelada`, `.rechazada` e `inv.existencia.publicada` (por concepto cambiado, sin costos; frecuencia y tamaño: SPEC-INV-003 T5). Para el consolidado de SPEC-REP-002 (paso 5) siguen vigentes las filas de §13.2 de `ven.*`, `pos.*`, `fin.*` y `com.*`; por verificar al planear V1-b: eventos para requisiciones y órdenes abiertas y para devoluciones a proveedor, que §13.2 no menciona | `Traspasos.cs:389`, `:521` y `:620`; `Ajustes.cs:370`; `Conteos.cs:499`, `:683` y `:697` |
| **Ahora** | Almacenes, ubicaciones y mínimos | **No tienen evento** y son de la sucursal. El movimiento apunta al almacén con llave foránea: un almacén creado después del alta detendría todos sus movimientos en el central. `SPEC-INV-001…md:62` dice que no se crean; se cambia | `Almacenes.cs`; `Reposicion.cs` |
| Al tocar TER | `ter.tercero.*` | El registro completo, con contactos, direcciones y condiciones, y `versionAnterior`. Es el único maestro que viaja en ambos sentidos. Hoy lleva siete campos | `Terceros.cs:629` |
| Al tocar TER | `ter.unidad.*` | Crear una unidad publica solo el propietario; editarla o darla de baja no publica nada | `Unidades.cs:390` y `:471` |
| Al tocar CORE | Autorizaciones | `core.autorizacion.resuelta`: el reporte de excepciones del dueño depende de él | `Core.Aplicacion` (sin eventos) |
| V1 | CORE (usuarios, roles, parámetros, sucursales, series) y SYN (PCs) | No publican nada. No urge: entran en la línea base y después son del central. `06-modules/sincronizacion/README.md:41` dice que SYN publica sus eventos y el código no lo hace | — |
| V1 | `cat.*` | Llevan un resumen de seis campos. No urge: el catálogo pasa a ser del central. Solo importa si se acepta el alta urgente en sucursal (N2) | `Conceptos.cs:496` |

Los cuerpos de INV y TER se completan **sin subir la versión del evento**: nadie los consume todavía y no hay ninguna sucursal en producción. Después de la primera instalación real, todo cambio sube de versión.

## 14. Plan técnico

| Elemento | Detalle |
|---|---|
| Servidor | `Anfitrion.Central` (previsto en `arquitectura-modular.md` §8): mismos módulos, sin rutas de escritura de operación, con las rutas del enlace |
| SYN | `EnviarEventos`, `RecibirLote`, `AplicarOperaciones`, `PublicarVersion`, `ActivarVersion`, `TomarLineaBase`, `EnlazarSucursal`, `EjecutarOrdenes`, `ConciliarDia`, `CalcularEstado` |
| Contratos en CORE | Los de §7.2 |
| Instalador | `--unirse <código>`; subir la época al restaurar; paquete del central para Linux |
| Pruebas | Arnés con un central y varias sucursales en proceso, red con fallas simuladas y reloj controlado |

**Orden:**
1. *(E1, ya)* §13.1.
2. *(E1, con cada módulo)* §13.2 y §13.3.
3. Enlace, latido y monitoreo mínimo.
4. Envío, recepción y aplicación de VEN, POS e INV.
5. Línea base y conciliación. Con esto el dueño ya ve su primera sucursal.
6. Versiones y cambio de propiedad.
7. Sucursal nueva.
8. Flujo de cambios: terceros, saldo y existencia en red.
9. Restauración con época y recuperación.
10. Prueba de 72 horas y de carga.

## 15. Preguntas abiertas

**Técnicas** (con recomendación; las decide el coordinador)
- **T1.** Historia de E1 por línea base y no por eventos. Recomendación: sí. Ajusta ADR-009, cuya consecuencia «activar el central no requiere migrar datos» (línea 25) deja de sostenerse solo con la bandeja. Requiere un ADR nuevo que lo complemente.
- **T2.** Escribir los eventos al final de la operación (§13.1.1). Recomendación: sí, antes de programar VEN y POS.
- **T3.** Un solo número de versión para configuración, catálogo y precios. Recomendación: sí.
- **T4.** Entrega de eventos a los módulos de la misma sucursal (CRM, FIS y TAL escuchan; `arquitectura-modular.md` §7). Hoy no existe el mecanismo. Recomendación: leer la misma bandeja con un cursor por módulo; la purga respeta también esos cursores.
- **T5.** Conservar todos los conversores de evento. Recomendación: sí.
- **T6.** Zona horaria por sucursal. **Cerrada y construida** (IT-476, servidor y `core/0021`, PR 313; IT-480, pantalla, PR 316). La sucursal puede tener zona propia y, si no, hereda la de la empresa; editar sin zona quita la propia (D2 de IT-476); el cambio de zona efectiva se bloquea de forma conservadora por la operación fechada de la empresa (D3 de IT-476); hoy ninguna sucursal opera en otra zona, así que no se captura ninguna (D1; DEC-256 (4)).

**De negocio** (para Ortega y el cliente)
- **N1.** ¿Va a abrir otra sucursal antes de que exista el portal? Si sí, hay que avisar ya: dos sucursales instaladas por separado no se pueden juntar después sin un trabajo manual grande. Recomendación: esperar, o adelantar la parte de sincronización.
- **N2.** Llega una pieza que no está en el catálogo y no hay internet, ¿la sucursal la puede dar de alta y venderla? Recomendación: sí, marcada «por revisar»; solo crear, no cambiar precios que puso la oficina.
- **N3.** Un cliente con crédito compra en dos sucursales el mismo día y sin internet pasa su límite, ¿se le vende? Recomendación: sí, hasta un margen que fije el negocio; después, con autorización.
- **N4.** ¿Los vendedores de una sucursal pueden ver cuánta existencia hay en otra? Recomendación: sí la cantidad, no el costo.
- **N5.** Si se descompone el servidor y se regresa al respaldo de ayer sin internet, ¿está bien brincar números de ticket para no repetirlos? Recomendación: sí, dejando registro. Pasa también hoy, sin central.
- **N6.** ¿Qué tan al día quiere ver las ventas en el portal? Recomendación: cinco minutos cuando hay internet (NFR-SIN-01).

## 16. Aprobación

| Aprobador | Fecha | Decisión |
|---|---|---|
| Dueño del producto (Ortega) | 2026-12-02 | Aprobada, DEC-140 |
| Dueño del producto (Ortega) | 2026-12-29 | Enmienda DEC-342 (§10, certificado de un central en red local) |
| Dueño del producto (Ortega) | 2026-12-30 | Enmienda DEC-346 y DEC-348 (§8.9, firma previa del salto de folios y límite conocido; SC-040) |
| Dueño del producto (Ortega) | 2026-12-30 | Enmienda DEC-348 (§7.1 y §8.6, adopción de la sucursal que ya opera; SC-041) |
| Coordinador (delegación DEC-265) | 2026-12-15 | Enmienda DEC-282/DEC-284 (por delegación DEC-265) y DEC-280/DEC-281/DEC-283 (órdenes de PC) |


**Enmienda DEC-308 (2026-12-23, Ortega):** tras restaurar, cada serie de folios avanza al máximo recuperado más 100 (configurable); los saltados se registran como «no usados por restauración»; el salto corre solo y el gerente lo autoriza con registro (el central si no hay gerente). **Precisada por DEC-346 (2026-12-30, SC-040):** el salto ya no corre solo ni lo firma el central; la firma es previa y la da una persona de la sucursal distinta de quien la solicita, aunque la empresa permita la autoautorización.


**Enmienda DEC-310 (2026-12-23, Ortega):** la restauración de la sucursal excluye el módulo fiscal (datos del receptor, certificados y documentos fiscales) hasta que el contador valide su tratamiento; los certificados nunca se copian ni reasignan en una restauración.

**Enmienda DEC-300 D3 (2026-12-23, Ortega; P-23):** se admiten, con esta enmienda explícita a `05-data-model/modelo-logico.md` §8 (la tabla de relaciones entre módulos), las llaves foráneas que hoy la prueba de fronteras no lista, para que el modelo lógico y las migraciones digan lo mismo. Son cuatro, en este orden de la lista `PI-IT777` de `docs/pendientes-por-construir.md`: `inv_movimiento.motivo_id` → `core_motivo`; `crm_oportunidad.motivo_cierre_id` → `core_motivo`; `crm_interaccion.contacto_id` → `ter_contacto`; `rep_exportacion.archivo_id` → `core_archivo`. Además INV declara `core` como dependencia obligatoria (DEC-155) para que las rutas de almacenes y ubicaciones declaren el permiso `core.sucursal.administrar` en la propia ruta. **Siguen sin llave, con su motivo:** `inv_saldo.ultimo_movimiento_id` (referencia circular saldo-movimiento) y las columnas `autorizacion_id` de `inv_movimiento`, `inv_ajuste` e `inv_negativo_pendiente` (`core_autorizacion` no llega al central, IT-777); los orígenes genéricos y los identificadores opacos de otra sucursal de INV (`inv_movimiento.origen_id` y `origen_linea_id`, `inv_reserva.origen_id` y `origen_linea_id`, `inv_solicitud_red.traspaso_id`, `inv_solicitud_red_recibida.traspaso_id` y `almacen_destino_id`, `inv_traspaso.solicitud_id`, `inv_traspaso_entrante.solicitud_id` y `ajuste_origen_id`) conservan su excepción vigente. **Hallazgo (se reporta, no se decide aquí):** DEC-300 dice que las cuatro llaves «ya existen y están probadas», pero ninguna migración las declara hoy (la columna existe, la llave no) y las cuatro aparecen como excepción en `LlavesForaneasDeclaradasPruebas`; falta una ficha de migración que las declare y las retire de esa lista; en INV solo la primera es suya. Esta enmienda modifica solo el texto de la especificación: la tabla de §8 de `modelo-logico.md` se actualiza en esa ficha.

**Enmienda DEC-292 (a) (2026-12-23, Ortega; sobre DEC-283 O3, DEC-284 N3 y §8.5):** el parámetro de la sucursal `syn.version.confirmar_si_cambian_pct` nace con el valor **15 %** (DEC-292 punto 1): hasta hoy nacía sin valor. **Recomendación del coordinador por delegación (DEC-265), no decidida por Ortega:** sembrarlo con una migración de SYN que inserte el valor por sucursal (y por defecto para las que se den de alta después), de modo que el administrador pueda cambiarlo y una sucursal sin fila siga aplicando «como hoy, con aviso». Alternativa descartada por ahora: valor en código. **Pendiente de Ortega:** confirmar el mecanismo de siembra. Requiere ficha propia (`docs/pendientes-por-construir.md`). La purga a 12 meses del historial de accesos (DEC-292 punto 2) no se toca aquí.
