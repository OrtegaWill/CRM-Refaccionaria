# SPEC-SYN-003 — Portal central

| | |
|---|---|
| Módulo | SYN (enlace, estado y versiones) y CORE (organización, acceso y bitácora); las consultas son de cada módulo y las compone REP |
| Entrega | V1 |
| Estado | **Aprobada** el 2026-12-02 por el dueño del producto (DEC-140); **no se programa hasta V1** |
| Depende de | SPEC-SYN-002, SPEC-CORE-001, SPEC-CORE-002, SPEC-CAT-001, SPEC-REP-001 |
| Se relaciona con | SPEC-SYN-004 (licencias) |
| Decisiones | ADR-002, ADR-009, ADR-016; DEC-037, DEC-040, DEC-053, DEC-085, DEC-086 y DEC-138 |

## 1. Objetivo

Que el dueño vea y administre todas sus sucursales desde cualquier lugar, con datos que dicen qué tan recientes son, y que el proveedor de la plataforma administre a sus clientes. Es **lo único del producto que está en internet**, y se diseña como tal.

## 2. Alcance

**Incluye:**
- organizaciones, empresas y sucursales;
- usuarios del portal, roles por alcance y acceso con segundo factor;
- tableros y reportes consolidados y comparativos;
- catálogo, precios y configuración centrales, con borrador y publicación;
- existencia en red;
- estado de las sucursales, cola de revisión y órdenes a una sucursal;
- PCs de cada sucursal: consultar, suspender y revocar;
- auditoría, aislamiento entre organizaciones y operación del servidor.

**No incluye:**
- vender, cobrar, mover inventario o facturar desde el portal. El portal **no opera** una sucursal; el modo emergencia espera su ADR-015 (DEC-093);
- portal para el cliente final, tienda en línea y autofacturación;
- contratar o pagar en línea la licencia;
- correo masivo, mensajería y aplicación nativa;
- el proceso del traspaso entre sucursales (necesita su especificación en INV).

## 3. Requisitos, reglas e historias

| Tipo | Identificadores |
|---|---|
| Requisitos | FR-SYN-012, FR-SYN-015, FR-CORE-020, FR-INV-016, FR-REP-009 (y FR-REP-011 para el tablero) |
| Reglas | BR-REP-001, BR-SYN-005, BR-CORE-001 a 004, BR-CORE-009, BR-AUT-006 |
| No funcionales | NFR-SIN-03; NFR-ESC-03 y 04; NFR-PRO-01 a 03 |
| Historias | US-SYN-013, US-SYN-014, US-INV-021, US-REP-010 |
| Pruebas | PS-54 y los casos de §10 |

## 4. Quién entra

| Persona | Ve | Hace |
|---|---|---|
| **Operador de la plataforma** (proveedor) | Lista de organizaciones, estado técnico, licencias. **No** los datos del negocio de un cliente | Da de alta organizaciones, emite licencias, atiende incidentes. Entra a los datos de un cliente solo con permiso del cliente, por tiempo limitado y a la vista (§8.5) |
| **Dueño o administrador de la organización** | Todas sus empresas | Todo lo de su organización |
| **Administrador de empresa** | Su empresa | Catálogo, precios, configuración y usuarios de su empresa |
| **Dirección (consulta)** | Lo de su alcance | Solo consulta y exporta |
| **Gerente de sucursal** | Su sucursal y la existencia en red | Consulta; suspende PCs de su sucursal |
| **Contador externo** (duda N5) | Lo fiscal y las ventas de una empresa | Solo consulta y exporta |

Los roles y el alcance (organización, empresa o sucursal) son los que ya existen (`permisos.md` §1). Un cajero o un vendedor **no tiene acceso al portal** si nadie se lo da de forma expresa.

## 5. Entidades y modelo de datos

La persona es la misma fila de `core_usuario` en la sucursal y en el portal: así una orden del portal queda en la bitácora de la sucursal con su nombre. **Lo que cambia es la credencial.** La de mostrador vive en cada sucursal y no sale de ahí (SPEC-SYN-002 §10).

| Tabla nueva (solo en el central) | Contenido |
|---|---|
| `core_acceso_portal` | Usuario, correo verificado, resumen de la contraseña del portal, estado, último acceso |
| `core_segundo_factor` | Usuario, tipo (`llave`, `aplicacion`), clave pública o secreto **cifrado con una llave que vive fuera de la base**, nombre, último uso |
| `core_codigo_recuperacion` | Resumen de cada código de un solo uso |
| `core_sesion_portal` | Usuario, resumen del identificador, creación, último uso, vencimiento, dirección y navegador, si ya pasó el segundo factor y cuándo lo repitió |
| `core_invitacion` | Correo, rol y alcance ofrecidos, resumen del código, vencimiento, quién invitó |
| `core_acceso_de_soporte` | Organización, operador, motivo, quién autorizó, desde y hasta, revocado en |
| `core_intento_de_acceso` | Cuenta y origen, resultado, hora: base de los límites |
| `rep_resumen_diario` | Por empresa, sucursal y día local: ventas, devoluciones, cancelaciones, documentos, margen, cobros por forma |

Las demás son de los módulos y de SPEC-SYN-002 §6.

**El contexto cambia.** `SesionActual` (`ContextoOperacion.cs:7`) exige una sucursal y una PC. En el portal no hay PC y una consulta puede cubrir varias sucursales. Se agrega un contexto propio, `SesionDePortal { usuarioId, organizacionId, empresaId, sucursalesPermitidas }`, **sin volver opcionales los campos de la sucursal**: así una ruta de operación no puede correr por error con una sesión del portal.

## 6. Contratos

Ruta base `/api/v1/portal`. Existe solo en el anfitrión central. Convenciones de `catalogo-api.md` §1, salvo la autenticación, que va por cookie (§8.2).

| Operación | Ruta | Permiso |
|---|---|---|
| Entrar, segundo factor, salir | `POST /sesiones`; `POST /sesiones/segundo-factor`; `DELETE /sesiones/actual` | Sin sesión / sesión |
| Mis sesiones y factores | `GET`, `DELETE /yo/sesiones/{id}`; `GET`, `POST`, `DELETE /yo/factores`; `POST /yo/codigos-recuperacion` | Sesión reciente |
| Recuperar acceso | `POST /recuperaciones`; `POST /recuperaciones/confirmar` | Sin sesión; respuesta siempre igual |
| Invitaciones | `GET`, `POST /invitaciones`; `DELETE /{id}`; `POST /invitaciones/aceptar` | `core.usuario.administrar` |
| Organizaciones | `GET`, `POST /organizaciones`; `POST /{id}/suspender`, `/reactivar` | `core.plataforma.administrar` |
| Empresas y sucursales | `GET`, `POST`, `PUT /empresas`, `/sucursales`; `POST /sucursales/{id}/codigo-enlace` `{ modo }`; `POST /sucursales/{id}/suspender-enlace`, `/revocar-enlace` | `core.sucursal.administrar`, `syn.enlace.administrar` |
| Estado de sucursales | `GET /sucursales/estado`; `GET /sucursales/{id}/estado` | `syn.estado.consultar` |
| PCs | `GET /sucursales/{id}/pcs`; `POST /pcs/{id}/suspender`, `/revocar` → 202 con la orden | `syn.dispositivo.administrar` |
| Órdenes | `GET /ordenes?sucursalId&estado`; `DELETE /ordenes/{id}` mientras no se entregue | `syn.enlace.administrar` |
| Revisión | `GET /revisiones?sucursalId&motivo`; `POST /{id}/reintentar`, `/resolver` `{ resolucion, nota }` | `syn.revision.resolver` |
| Altas urgentes | `GET /cat/altas-urgentes`; `POST /cat/altas-urgentes/{id}/adoptar` (corrige nombre, categoría o precio); `POST /cat/altas-urgentes/{id}/unir` `{ sustitutoId, nota }` | `syn.revision.resolver` |
| Datos centrales | Las rutas de CAT, VEN (descuentos) y CORE que ya existen, sobre el borrador | Los mismos permisos de cada módulo |
| Publicar | `GET /versiones?ambito`; `GET /versiones/borrador/diferencias`; `POST /versiones` `{ ambito, nota, huellaDelBorrador }`; `POST /versiones/{n}/restaurar`; `GET /versiones/{n}/sucursales` | `syn.version.publicar` |
| Existencia en red | `GET /existencias?q&conceptoId&sucursalId` | `inv.existencia.consultar` |
| Tableros y reportes | `GET /tableros/{tablero}`; `GET /rep/{reporte}?empresaId&sucursalIds&desde&hasta`; exportación igual que SPEC-REP-001 | El del reporte |
| Auditoría | `GET /auditoria?desde&hasta&usuarioId&accion&sucursalId` | `core.bitacora.consultar` |
| Acceso de soporte | `POST /accesos-soporte` (lo pide el operador); `POST /{id}/autorizar`, `/revocar` (lo hace el cliente) | `core.plataforma.administrar` / administrador de la organización |

**Reglas de las respuestas:**
- `empresaId` y `sucursalIds` son **filtros**, no permisos: se cruzan con lo permitido. Pedir algo ajeno responde 404 `core.no_existe`, igual que si no existiera (PS-54).
- Toda respuesta consolidada trae `frescura: [ { sucursalId, aplicadoHasta, ultimaConexion, estado } ]` (NFR-SIN-03).
- Una orden a la sucursal responde **202**: se cumple cuando la sucursal llame. La pantalla lo dice: «pendiente de que la sucursal se conecte».
- Costos y márgenes se omiten sin `cat.costo.consultar`.
- Publicar con una `huellaDelBorrador` vieja responde 409: alguien cambió algo después de que se revisó.

**Errores propios:** 401 `portal.sesion.requerida`; 401 `portal.acceso.no_valido` (uniforme: correo, contraseña o cuenta inexistente); 403 `portal.segundo_factor.requerido`; 403 `portal.sesion.confirmar` (la acción pide repetir el segundo factor); 429 `portal.acceso.espera` con `Retry-After`; 409 `syn.version.borrador_cambio`; 422 `syn.version.no_publicable` con la lista de faltantes.

## 7. Funciones

### 7.1 Organización, empresas y sucursales
- El operador crea la organización y **invita** a su administrador. Nunca le pone contraseña.
- El administrador crea empresas y sucursales. La sucursal nace `por enlazar` y muestra su código de enlace y las instrucciones del instalador (SPEC-SYN-002 §8.6 y §8.7).
- El portal no deja dos sucursales de la empresa con el mismo prefijo de folio para un tipo de documento.
- Dar de baja una sucursal conserva su historia y corta el enlace. No borra nada.

### 7.2 Tableros
Las fórmulas son las de SPEC-REP-001 §5: el portal **no inventa otra definición** de venta, margen o cartera. Un mismo periodo da el mismo número en la sucursal y en el portal, si está al día.

| Tablero | Contenido |
|---|---|
| Hoy | Venta neta, número de documentos, ticket promedio y cobros por forma, por sucursal, contra el mismo día de la semana anterior |
| Comparativo | Venta, margen y devoluciones por sucursal y periodo |
| Alertas | Sucursales sin conexión, atrasadas o con error; cortes con diferencia; autorizaciones fuera de lo común; productos por agotarse; respaldos fallidos |
| Inventario | Valuación por sucursal, sin movimiento, por agotarse |
| Cartera | Saldo, vencido y excedidos, por cliente y sucursal de origen |

- «Hoy» es el día local de cada sucursal.
- Una sucursal sin datos recientes se muestra **aparte y con su hora**. Nunca se suma como si hubiera vendido cero sin decirlo.
- Los comparativos salen de `rep_resumen_diario`, que se recalcula para el día afectado cuando llega un evento atrasado. Los detalles salen de las tablas de los módulos.

### 7.3 Catálogo, precios y configuración
- Todo cambio va al **borrador** de la empresa. Antes de publicar se ve qué cambia: productos nuevos, precios que suben o bajan y cuánto, y qué se desactiva.
- Publicar pide una nota. Se puede programar la vigencia de los precios para una fecha y hora.
- Un cambio de precio que pase el límite del rol necesita la autorización de otra persona, con las reglas que ya tiene CAT (BR-CORE-004).
- La pantalla muestra qué sucursales ya activaron la versión, cuáles no y por qué.
- Las importaciones de SPEC-CAT-001 funcionan igual, sobre el borrador.
- Los productos que una sucursal dio de alta con la marca «por revisar» (SPEC-SYN-002 N2) llegan a una bandeja: adoptar, corregir o unir.
- Altas urgentes (SPEC-CAT-003 §6 y §8, por delegación DEC-265): la bandeja `GET /cat/altas-urgentes` lista las altas con su código repetido, si lo hay. **Adoptar** corrige nombre, categoría o precio y deja el concepto `adoptado` para la siguiente versión. **Unir** declara el sustituto (`sustituido`, `sustitutoId`) y deja el urgente `unido`.
- Unir **no reescribe ventas** y **no mueve existencia**. La existencia que muestra el portal es la que el central conoce para el concepto urgente, con su fecha. Si hace falta reclasificarla, es un ajuste de INV (SPEC-CAT-003 §8, T-4), no un efecto de unir.
- Una alta urgente no se borra desde el portal ni desde la sucursal (IT-518).

### 7.4 Existencia en red (FR-INV-016)
- En el portal: disponible por sucursal, con su fecha.
- En la sucursal, el vendedor ve lo mismo a partir del flujo de cambios, también sin internet, con la antigüedad a la vista. Es **informativo**: no aparta piezas en otra sucursal.
- El tiempo de entrega entre sucursales es un dato del negocio (parámetro por par de sucursales). Sin dato, no se muestra ninguno (BR-AUT-006).

### 7.5 Estado de las sucursales (FR-SYN-012)

| Estado | Cuándo | Qué se sugiere |
|---|---|---|
| **Al día** | Llamó hace poco y no hay atraso | — |
| **Sin conexión** | No llama desde hace más de `syn.monitoreo.minutos_sin_conexion` | Revisar internet o el servidor. La sucursal puede estar vendiendo con normalidad |
| **Atrasada** | Llama, pero lo aplicado va detrás de lo generado más de lo permitido | Esperar o revisar la velocidad |
| **Con error** | Hueco, operación en revisión, versión rechazada, reloj mal o servidor duplicado | Abrir el detalle |
| **Actualización necesaria** | Su aplicación ya no alcanza la versión mínima | Actualizar con el instalador |

Se ven además: versión, pendientes, espacio en disco, último respaldo correcto, desfase del reloj, versiones activas y PCs. El aviso fuera del portal (correo u otro canal) es la duda N4.

## 8. Seguridad

Aquí no hay red local que proteja. Cada punto de esta sección es requisito, no recomendación.

### 8.1 Contraseña
- Distinta de la de mostrador y con sus propias reglas: larga, sin caracteres obligatorios, comparada con una lista local de contraseñas filtradas y sin cambio forzado por calendario. El mínimo es parámetro (valor de prueba: 12). La regla de 4 a 8 de DEC-085 **no aplica** aquí (DEC-086).
- Se guarda con la misma derivación PBKDF2 del producto, con más iteraciones y una clave adicional fuera de la base.

### 8.2 Sesión
- Identificador aleatorio en cookie `__Host-`, `Secure`, `HttpOnly` y `SameSite=Strict`. Ningún script puede leerlo. En la base solo está su resumen.
- Vence por inactividad y por duración total, ambos parámetros. Cambia de identificador al entrar y al pasar el segundo factor.
- Las escrituras exigen además una marca contra peticiones de otros sitios.
- El usuario ve sus sesiones abiertas y las cierra. Cambiar la contraseña o un factor cierra las demás.

### 8.3 Segundo factor (DEC-086)
- **Obligatorio para todos**, sin excepción ni «recordar este equipo» para siempre.
- Dos opciones: **llave de acceso** (WebAuthn: huella, rostro o PIN del equipo), que es la recomendada porque resiste páginas falsas; y **aplicación de códigos** (TOTP). Sin mensajes SMS: cuestan y se interceptan.
- Un código TOTP se usa una sola vez.
- Diez códigos de recuperación, que se muestran una vez. Quien pierde todo lo recupera otro administrador de su organización. Si era el único, el operador, con comprobación de identidad fuera del sistema, registro y aviso a todos los administradores.
- Las acciones delicadas piden repetir el segundo factor aunque la sesión esté abierta: publicar precios, invitar administradores, revocar una sucursal, exportar datos personales, autorizar a soporte y cambiar factores.

### 8.4 Límites de intentos
- Por cuenta y por origen, con espera creciente. **La cuenta no se bloquea de forma definitiva por intentos ajenos**: si bastaran unos fallos para bloquear al dueño, cualquiera podría dejarlo fuera. Es distinto de la sucursal (DEC-085), donde el atacante tendría que estar en el mostrador.
- La respuesta y el tiempo son iguales exista o no el correo.
- Límites propios para el enlace de sucursales, para las exportaciones y para las rutas sin sesión.
- Un acceso desde un navegador nuevo avisa al usuario.

### 8.5 Aislamiento entre organizaciones
1. La organización sale de la sesión o del enlace, nunca de la petición.
2. Una sola pieza del acceso a datos agrega el filtro. Las consultas con SQL directo pasan por un comando que **exige** el contexto y falla si la consulta no filtra por empresa.
3. Cada ruta del portal tiene una prueba automática con dos organizaciones; una ruta nueva sin esa prueba no pasa la integración continua.
4. Archivos y exportaciones se guardan por organización, con nombres no adivinables, y cada descarga comprueba el permiso.
5. Las cachés llevan la organización en la llave.
6. **Soporte:** el operador no ve los datos de un cliente. Cuando haga falta, pide un acceso con motivo; un administrador del cliente lo autoriza por un tiempo; es solo de lectura; se ve una franja permanente mientras dura, y todo queda en la auditoría **del cliente**.

### 8.6 Auditoría
- Queda: todo acceso, aceptado o rechazado; cambios de factores, usuarios y roles; publicaciones; órdenes; resoluciones; licencias; exportaciones (quién, qué filtros y cuántas filas); y accesos de soporte.
- Solo inserta, como `core_bitacora`. La copia diaria sale del servidor: quien entre a él no puede borrar su rastro.

### 8.7 Servidor
- Puertos públicos: solo 80 (redirige) y 443. La administración, por SSH con llave y desde orígenes permitidos. **MySQL escucha solo dentro del equipo.**
- Un proxy inverso termina TLS, con renovación automática del certificado y alerta antes de que venza. La aplicación corre con un usuario sin privilegios y con límites de memoria.
- Encabezados estrictos: transporte seguro, política de contenido sin scripts en línea ni de otros dominios, sin incrustar en otros sitios y sin referencias externas.
- La cuenta de base de datos de la aplicación no puede cambiar el esquema ni borrar en las tablas de solo inserción.
- Actualizaciones de seguridad del sistema automáticas. Análisis de dependencias en cada integración (ya existe).
- Secretos fuera del repositorio y de la base. Se rotan sin detener el servicio.
- Respaldo diario cifrado fuera del servidor, con restauración probada (SPEC-SYN-002 §12).
- Nada de esto se publica en el repositorio: ni el nombre del servidor, ni su dirección, ni su proveedor de respaldos.
- **Antes de abrirlo a un cliente**, una revisión de seguridad por alguien distinto de quien lo programó.

### 8.8 Si el central cae o lo atacan
Las sucursales siguen vendiendo. Lo no enviado se acumula. Un intruso en el central **no puede** vender, cobrar ni mover inventario en una sucursal, porque no existe esa orden. **Sí podría** publicar precios falsos o suspender PCs. Por eso:
- la sucursal valida la firma de cada versión y guarda las anteriores;
- el administrador local puede volver a la versión anterior y pausar el enlace desde la sucursal, sin permiso del central;
- una versión que cambie más de un porcentaje de los precios espera la confirmación de una persona en la sucursal (parámetro; duda N3);
- las PCs suspendidas por orden se reactivan **desde el portal central** con la orden `reactivarPc` (DEC-280, sustituye al comando local de DEC-101; el comando local sigue existiendo para una sucursal sin enlace).

## 9. Validaciones y excepciones

| Situación | Tratamiento |
|---|---|
| Publicar con productos sin precio, unidad o impuesto | 422 con la lista; se corrige o se excluye |
| Dos personas editan el borrador | `version` por registro (409). Al publicar, la huella protege lo revisado |
| La sucursal rechaza una versión | El portal muestra el motivo. Las demás siguen |
| Orden que la sucursal no recoge | Vence y avisa. No se ejecuta tarde por sorpresa |
| Datos que llegan atrasados | El día se recalcula y la tarjeta indica «actualizado después» |
| Se va el único administrador de la organización | No se puede desactivar ni quitar el rol al último |
| Reporte pesado | Se genera en segundo plano, como en SPEC-REP-001, con un tope por organización |
| Organización suspendida por el operador | Sus usuarios no entran al portal. Sus sucursales siguen operando y enviando; nada se borra (SPEC-SYN-004) |

## 10. Pruebas

| Caso | Dado, cuando, entonces |
|---|---|
| CP-SYN-80 | Dadas dos organizaciones con datos parecidos, cuando un usuario de una recorre todas las rutas con identificadores de la otra, entonces recibe 404 y nunca un dato ajeno |
| CP-SYN-81 | Dada una contraseña correcta sin segundo factor, entonces ninguna ruta de datos responde |
| CP-SYN-82 | Dado un código TOTP ya usado, entonces se rechaza |
| CP-SYN-83 | Dados muchos intentos fallidos desde fuera, cuando el dueño entra desde su equipo habitual con su llave, entonces puede entrar |
| CP-SYN-84 | Dado un correo que no existe, entonces la respuesta y el tiempo son como los de uno que existe |
| CP-SYN-85 | Dada una sucursal sin conexión, cuando se abre el tablero, entonces se ve aparte, con su hora |
| CP-SYN-86 | Dado un mes cerrado y conciliado, entonces la venta neta del portal es igual a la del reporte de la sucursal |
| CP-SYN-87 | Dada una PC suspendida desde el portal, cuando la sucursal llama, entonces la siguiente petición de esa PC se rechaza y queda en las dos bitácoras |
| CP-SYN-88 | Dado un operador sin acceso autorizado, entonces no ve ningún dato del negocio de un cliente |
| CP-SYN-89 | Dada una versión publicada por error, cuando se restaura la anterior, entonces las sucursales activan un número nuevo con el contenido anterior |
| CP-SYN-90 | Dada una versión con firma inválida, entonces la sucursal la rechaza y sigue con la suya |
| CP-SYN-91 | Dada una cuenta sin permiso de costo, entonces ningún tablero, reporte ni exportación trae costo o margen |

Además: prueba de carga con el volumen de NFR-ESC-02 en varias sucursales, accesibilidad y las pruebas de seguridad de `pruebas-seguridad.md` contra el anfitrión central.

**Mutaciones que deben morir:** quitar el filtro de organización; aceptar la sesión sin segundo factor; bloquear la cuenta por intentos ajenos; publicar sin comparar la huella; sumar como cero una sucursal sin datos.

## 11. Plan técnico

| Elemento | Detalle |
|---|---|
| Servidor | `Anfitrion.Central`; canal propio (TLS del proxy, sesión del portal, segundo factor, alcance, permiso, idempotencia, correlación) |
| Contratos | `SesionDePortal`; consultas de REP-001 (`IConsultasVentas` y las demás) con **lista de sucursales** desde su primera versión. Conviene decidirlo al construir REP-001 para no cambiar la firma después |
| Frontend | Aplicación Angular aparte, en el mismo espacio de trabajo, con la biblioteca `ui` y las pantallas de catálogo ya hechas. No comparte el código de sesión de la sucursal: allá el acceso va en memoria y con PC |
| Diseño | `diseno-interfaz.md`. Escritorio y teléfono: el dueño lo abrirá en el teléfono |
| Primera cuenta | Comando del servidor `crear-operador`, que muestra una invitación de un solo uso |
| Correo | Hace falta un servicio de envío para invitaciones y avisos (duda T3) |

**Orden:** 1) acceso, segundo factor, sesión y auditoría; 2) aislamiento y sus pruebas; 3) organizaciones, sucursales y código de enlace; 4) estado de sucursales; 5) tablero «Hoy» y comparativo; 6) reportes consolidados; 7) catálogo, borrador y publicación; 8) existencia en red; 9) órdenes y PCs; 10) revisión; 11) acceso de soporte; 12) revisión de seguridad externa.

**Primera entrega útil:** pasos 1 a 5 con una sucursal. El dueño ve su venta del día en el teléfono sin haber cambiado nada en el mostrador.

## 12. Preguntas abiertas

**Técnicas**
- **T1.** Misma fila de usuario y dos credenciales separadas. Recomendación: sí.
- **T2.** Sesión del portal por cookie y no en memoria como la sucursal. Recomendación: sí; en internet es lo más resistente.
- **T3.** Servicio de correo saliente. Recomendación: un proveedor de envío con dominio propio y, mientras no exista, invitaciones por enlace que el administrador comparte.
- **T4.** Un solo central con varias organizaciones, o un servidor por cliente grande. Recomendación: empezar con uno solo, aislado por datos. El código es el mismo si alguien exige el suyo.
- **T5.** Quitar `uq_core_organizacion_nombre` (`core/0001:18`) en el central. Recomendación: sí.

**De negocio**
- **N1.** ¿Quién va a entrar al portal y qué debe ver cada quién? Recomendación: al inicio, solo el dueño y quien lleva precios.
- **N2.** Los precios, ¿son iguales en todas las sucursales? Recomendación: sí al inicio; precios por sucursal están en V2. Las listas actuales ya permiten una lista por tipo de cliente.
- **N3.** Si alguien publica por error un cambio enorme de precios, ¿quiere que la sucursal pregunte antes de aplicarlo? ¿A partir de qué porcentaje? Recomendación: sí; el porcentaje lo da el negocio.
- **N4.** ¿Cómo quiere enterarse de que una sucursal está fallando: solo al abrir el portal, por correo o por mensaje? Recomendación: correo al inicio.
- **N5.** ¿El contador va a tener su propia entrada? Recomendación: sí, solo consulta.
- **N6.** ¿Acepta que para entrar al portal siempre se pida un segundo paso en el teléfono? Recomendación: sí; con una contraseña sola, quien la robe ve toda la venta del negocio.
- **N7.** Si nos pide ayuda, ¿quiere autorizar cada vez que veamos sus datos? Recomendación: sí, con permiso por horas.
- **N8.** ¿Cuánto tiempo debe guardar el portal la información de un cliente que deja de serlo? Recomendación: un plazo escrito en el contrato, con entrega de su copia antes de borrar; revisarlo con un asesor legal (NFR-PRO-02).

## 13. Aprobación

| Aprobador | Fecha | Decisión |
|---|---|---|
| Dueño del producto | | Pendiente |
