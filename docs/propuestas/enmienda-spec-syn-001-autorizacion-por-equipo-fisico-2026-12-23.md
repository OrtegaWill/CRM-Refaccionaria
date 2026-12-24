# Enmienda de SPEC-SYN-001 §5 a §9 (DEC-314, ADR-018)

Va **al final** de `refaccionarias-platform/docs/08-specifications/administracion/SPEC-SYN-001-dispositivos.md`, después de la «Enmienda del 2026-12-04», con el estilo de las anteriores. No edita el texto aprobado: lo enmienda. También se agrega ADR-018 a la fila «Decisiones» de la cabecera (l.9).

Lo marcado **[P3]** depende de la respuesta de Ortega a la pregunta P3 de `01-comparacion-con-main.md`. El texto usa la opción A, la recomendada: se conserva `clave_publica`. Lo marcado **[fase 2]** y **[fase 3]** se programa solo en esa fase.

---

**Enmienda DEC-314 (2026-12-23, Ortega; ADR-018): autorización por equipo físico.** Cada equipo se autoriza una vez con un código y queda autorizado hasta que un administrador lo suspenda o lo revoque. La identidad es un certificado guardado en el sistema operativo del equipo; el servidor guarda solo su huella SHA-256. Los equipos activados con la llave en el navegador (ADR-016) siguen entrando igual que hoy hasta la fase 3. En esta enmienda, «método anterior» es el de §5 a §9 aprobado el 2026-11-30 y «método nuevo» es el de abajo.

### §5. Contratos de API (agrega y cambia)

| Operación | Ruta | Permiso | Reemplaza |
|---|---|---|---|
| Activación de PC | `POST /syn/activacion/equipo` `{ codigo, descripcion: { nombre?, sistema }, proteccion: "tpm"\|"software" }` → 201 `{ dispositivoId, sucursal: { id, codigo, nombre }, tipo }`. **La huella se toma del certificado de la conexión TLS**, nunca del cuerpo ni de un encabezado. Sin certificado en la conexión, o con un código inválido, vencido, usado, anulado o con demasiados intentos: el mismo 422 `syn.activacion.no_valida`. Huella ya registrada en otro equipo no revocado: el mismo 422 | Sin sesión | Nueva. `POST /syn/activacion` (JWK) sigue para el método anterior hasta la fase 3 |
| Activación de móvil **[fase 2]** | `POST /syn/activacion/movil` `{ codigo, plataforma: "ios"\|"android" }` → 201 `{ dispositivoId, contrasena, descarga }`. El servidor crea una llave RSA 2048 y su certificado, guarda la huella y entrega una contraseña de un solo uso de al menos 12 caracteres al azar | Sin sesión | Nueva |
| Descarga del móvil **[fase 2]** | `GET /syn/activacion/movil/{ficha}` → el perfil (iOS) o el `.p12` con 3DES (Android). Una sola vez y durante 5 minutos; la segunda vez, o después de 5 minutos, 404 `core.no_existe` | Sin sesión | Nueva |
| Estado del equipo | `GET /syn/equipo` → 200 `{ autorizado: true, dispositivoId, nombre, tipo, sucursal: { id, codigo, nombre } }`, o 200 `{ autorizado: false, motivo }` con `motivo` = `sin-certificado`, `no-reconocida`, `suspendida` o `revocada`. Solo mira la huella de la conexión | Sin sesión | Nueva |
| Editar | `PATCH /syn/dispositivos/{id}` `{ nombre?, tipo?, version }` → 200 con la PC. Pendiente, activa o suspendida. No toca la autorización | `syn.dispositivo.administrar` | Nueva. Amplía «Renombrar» de la enmienda del 2026-12-15 |
| Anular código | `DELETE /syn/dispositivos/{id}/codigo` → 204. Anula el código vigente; sin código vigente, 204 igual | `syn.dispositivo.administrar` | Nueva |
| Generar código | `POST /syn/dispositivos/{id}/codigo` admite PCs `pendiente`, `activa` y `revocada`. A una `suspendida`, 409 `syn.dispositivo.transicion_invalida` | `syn.dispositivo.administrar` | Cambia. Antes solo `pendiente` |
| Revocar | `POST /syn/dispositivos/{id}/revocar` además **cierra las sesiones abiertas del equipo** en la misma transacción. También lo hace la orden `revocarPc` del central | `syn.dispositivo.administrar` | Cambia. Ya no dice «(definitiva)» |
| Sesión | `POST /core/sesiones` y `/renovar`: con un certificado reconocido en la conexión y un equipo activo, **sin** `dispositivo: { id, desafio, firma }`. Si llega `dispositivo` con un equipo de huella, se ignora | Sin sesión | Cambia. El desafío queda solo para el método anterior |
| Identificación en cada petición | La huella del certificado de la conexión. `X-Dispositivo` vale **solo** para equipos sin huella (método anterior). Un equipo con huella identificado solo por `X-Dispositivo`, o por la prueba de posesión del método anterior: 403 `core.sesion.dispositivo_no_autorizado` | — | Cambia |

Precisiones:

- **Una PC en listas y consultas** agrega `proteccion` (`tpm`, `software`, `archivo` o `null`), `metodo` (`equipo` si tiene huella, `navegador` si no) y `codigoVenceEn` (fecha del código vigente o `null`). Nunca viajan la huella completa, el código ni la contraseña del móvil.
- **El 403** conserva `motivo`. Con un certificado que no está registrado en esta sucursal (también el de un equipo de otra sucursal): `no-reconocida`.
- **Orden `altaPc` del central** (enmienda del 2026-12-15): admite también una PC existente `activa` o `revocada` («otro código» o «autorizar de nuevo»). Con una `suspendida`, `syn.dispositivo.transicion_invalida`.
- **Códigos de error nuevos:** ninguno. Se reutilizan los de §5.

### §6. Flujos (agrega)

1. **Autorizar una PC (método nuevo).**
   1. El administrador da de alta el equipo y genera su código; para la primera PC de la sucursal, con `codigo-primera-pc`, sin cambio.
   2. En la PC, con su cuenta de Windows de siempre y sin «Ejecutar como administrador», se ejecuta `autorizar-equipo.ps1 -Direccion <url> -Codigo <8 dígitos>`.
   3. El guion comprueba que la cuenta que lo ejecuta es la dueña del escritorio; si no, se detiene antes de usar el código.
   4. Pide permiso de administrador una vez, en modo preparar, para instalar la confianza en el servidor (lo de `confiar-pc`) y escribir `AutoSelectCertificateForUrls` sin borrar entradas existentes.
   5. Comprueba que la PC ya confía en el servidor. Si se canceló el permiso, se detiene y el código sigue vigente.
   6. Crea en `Cert:\CurrentUser\My` la llave ECDSA P-256 no exportable, en el TPM o, si falla, en el proveedor de software, con `O=Plataforma-Equipos`, uso de cliente y fecha 9999-12-30.
   7. Llama a `POST /syn/activacion/equipo` con ese certificado. Si el servidor rechaza el código, borra el certificado que creó.
   8. Al autorizar de nuevo, quita la llave anterior de la cuenta.
   9. Se cierran las ventanas del navegador y aparece el inicio de sesión.
2. **Al abrir la aplicación** se llama a `GET /syn/equipo`. Autorizado: inicio de sesión sin desafío. No autorizado: el mensaje que corresponde. Sin certificado y con identidad del método anterior en IndexedDB: el flujo de siempre (§6.1 y §6.2 originales).
3. **Autorizar de nuevo.** Sirve para una PC formateada, un teléfono cambiado o un equipo del método anterior.
   1. Se genera un código sobre el mismo equipo (`pendiente`, `activa` o `revocada`).
   2. Al usarlo, el equipo queda `activa` con la huella nueva y conserva `id`, nombre, tipo, caja e historial. La huella anterior deja de entrar y queda en la bitácora.
   3. En un equipo del método anterior, la aplicación borra su llave de IndexedDB cuando `GET /syn/equipo` confirma la huella. **[P3]** La fila conserva `clave_publica`, pero se ignora mientras haya huella.
   4. Si la misma PC aparece varias veces, una por navegador, se autoriza de nuevo una y el administrador revoca las demás.
4. **Revocar** cierra en la misma transacción las sesiones abiertas del equipo (puerto de CORE). Lo capturado en pantalla se conserva (DEC-090).
5. **Teléfono o tableta [fase 2].**
   1. Se instala la confianza de la sucursal y se comprueba su huella. En iPhone, además, Ajustes, General, Información, Ajustes de confianza de certificados.
   2. En Safari (iOS) o Chrome (Android) se abre `/autorizar-equipo` y se escribe el código.
   3. La página muestra la contraseña y descarga el archivo una vez. Se instala, se borra el archivo y se vuelve a abrir el sistema.
6. **Reasignar de sucursal [fase 3].** El equipo debe estar suspendido, sin turno de caja abierto y con su sucursal al corriente con el central. El central lo revoca en la sucursal de origen y, cuando esta confirma, lo da de alta activo en la de destino con la misma huella. Hasta la fase 3 se da de alta en la otra sucursal con un código.

### §7. Validaciones (agrega y cambia)

- **Estados (cambia):** `revocada` deja de ser definitiva. Vuelve a `activa` solo con un código nuevo usado por el equipo. `suspendida` no admite código: primero se reactiva o se revoca.
- **Nombre al autorizar de nuevo una revocada:** si otra PC no revocada de la sucursal ya tiene ese nombre, generar el código responde 422 `syn.dispositivo.nombre_repetido` y hay que renombrar primero.
- **Licencia [P4]:** generar el código de una revocada pide lugar en la licencia, igual que `reactivar` (SPEC-SYN-004 §5.3), sin `repone`.
- **Huella única** entre los equipos no revocados de la base. Un intento con una huella ya vigente en otro equipo cuenta como intento fallido y responde el 422 uniforme.
- **Las dos activaciones** (equipo y móvil) siguen las reglas de código de siempre: 8 dígitos, un uso, 15 minutos, 5 fallos por origen y por código en 15 minutos, y el mismo 422.
- **Tipos de terminal [fase 2]:** se agregan `movil` y `tableta` con todos los módulos (`*`). Lo que la persona puede hacer lo limita su rol.
- **El certificado del equipo no vence** (9999-12-31). No hay vencimiento ni suspensión por inactividad del equipo, ni límite de horas sin internet.

**Datos y reversa (migración `syn/0028`).**

| Tabla | Cambio |
|---|---|
| `syn_dispositivo` | `huella BINARY(32) NULL` |
| `syn_dispositivo` | `proteccion VARCHAR(10) NULL` con CHECK `proteccion IS NULL OR proteccion IN ('tpm','software','archivo')` |
| `syn_dispositivo` | `huella_vigente BINARY(32) GENERATED ALWAYS AS (CASE WHEN estado = 'revocada' THEN NULL ELSE huella END) VIRTUAL`, con índice único `uq_syn_dispositivo_huella_vigente`, el mismo patrón que `nombre_vigente` (`syn/0003`) |
| `syn_dispositivo` | `ck_syn_dispositivo_clave` pasa a: `(estado IN ('activa','suspendida') AND (clave_publica IS NOT NULL OR huella IS NOT NULL) AND activada_en IS NOT NULL) OR (estado = 'pendiente' AND clave_publica IS NULL AND huella IS NULL) OR estado = 'revocada'`, y `proteccion IS NULL` si `huella IS NULL` |
| `syn_tipo_dispositivo` | **[fase 2]** `movil` y `tableta` en su propia migración (siguiente libre) |
| `syn_codigo_activacion` | Sin cambio |

- La migración no borra ni modifica filas.
- **Reversa:** el guion manual `database/reversas/syn/0028_huella_del_equipo.reversa.sql`, fuera de `database/migrations/` para que el arranque no lo corra.
  1. Se niega (`SIGNAL`) si existe una fila `activa` o `suspendida` con `huella` y sin `clave_publica`. Esas PCs se revocan antes desde Administración, y revocar no borra datos.
  2. Copia `id`, `huella` y `proteccion` de las filas con huella a `syn_dispositivo_huella_respaldo`, que se conserva.
  3. Restaura el CHECK original y quita el índice, `huella_vigente`, `proteccion` y `huella`.
  4. Quita la fila de `0028` de `syn_migracion`, la tabla de control del ejecutor.
  - Sin ese paso, la versión anterior no arranca, porque el ejecutor se detiene si falta un guion ya aplicado (`Compartido/Migraciones/EjecutorMigraciones.cs:55`).
  - La reversa va siempre junto con volver a la versión anterior. Con la versión nueva instalada, el arranque aplicaría `0028` otra vez.
  - La otra vuelta atrás, la de siempre, sigue valiendo: restaurar el respaldo tomado antes de actualizar (`database/LEEME.md:19`).
- **[P3, opción B]:** si Ortega elige borrar `clave_publica` al autorizar de nuevo, la huella debe viajar en `syn.pc.actualizada`, como campo opcional de la v1, para que la réplica del central cumpla el mismo CHECK. Eso enmienda también SPEC-SYN-002 y SPEC-SYN-005 §7 fila 2.

### §8. Excepciones y recuperación (agrega)

| Qué pasa | PC con Windows | iPhone y iPad **[fase 2]** | Android **[fase 2]** |
|---|---|---|---|
| Borrar datos del navegador, cerrar, reiniciar | Sigue | Sigue (por probar en fase 0) | Sigue, con un toque para elegir el certificado tras reiniciar |
| Otra cuenta de Windows | No entra: «vuelve a la de siempre» | — | — |
| Formatear, restablecer, quitar el certificado o el perfil, cambiar de equipo, cambiar la tarjeta madre o borrar el TPM | Código nuevo («autorizar de nuevo») | Código nuevo | Código nuevo |
| Cambia la IP o la dirección del servidor | Sigue, si el certificado del servidor cubre la dirección nueva | Igual | Igual |
| Se renueva el certificado del servidor | Sigue | Sigue (por probar en fase 0) | Sigue (por probar en fase 0) |
| Sucursal sin internet | Sigue: se valida contra el servidor de la sucursal | Igual | Igual |
| Sucursal caída, emergencia contra el central | No abre sesión de emergencia hasta la fase 3 | Igual | Igual |

- Los equipos del método anterior conservan §8 original («claves borradas del navegador: nueva activación»). Para ellos, «nueva activación» es «autorizar de nuevo» con el método nuevo.
- **Certificado del servidor:** si el archivo renovado está dañado o no se puede abrir, el servidor sigue con el anterior y lo registra. El aviso amarillo a 30 días (DEC-214) solo aparece si la renovación lleva un mes fallando.

### §9. Seguridad (reemplaza el párrafo para el método nuevo)

- El servidor guarda solo la huella SHA-256 del certificado de cada equipo, nunca el certificado ni la llave.
- La huella se toma **siempre** del certificado de la conexión TLS (`HttpContext.Connection.ClientCertificate`). Una huella en un encabezado o en el cuerpo se ignora. Única excepción **[fase 3]:** el central detrás de Caddy recibe la huella en un encabezado que Caddy sobrescribe siempre, y solo la acepta de su proxy de confianza.
- Kestrel pide el certificado sin exigirlo (`AllowCertificate`) y acepta autofirmados. Quién entra lo decide la huella registrada.
- La huella llega a SYN por un puerto de `Core.Contratos` distinto de `IVerificadorDispositivo`, que no recibe texto del cliente. `X-Dispositivo` nunca basta para abrir sesión (`BastaParaAbrirSesion = false`).
- **[fase 2]** El certificado y la llave de un móvil viven solo en memoria hasta su descarga: nunca en disco, base ni registro. Se usan RSA 2048, `.p12` con 3DES y una contraseña de al menos 12 caracteres al azar.
- Las pruebas generan sus certificados en memoria. En el repositorio no hay llaves, certificados ni datos reales.
- Las rutas sin sesión agregan `POST /syn/activacion/equipo`, `GET /syn/equipo` y, **[fase 2]**, `POST /syn/activacion/movil` y `GET /syn/activacion/movil/{ficha}`.
- La activación, el «autorizar de nuevo» con la huella anterior y la revocación con sus sesiones cerradas quedan en la bitácora.
- Hasta la fase 3, la llave no extraíble en IndexedDB sigue siendo la excepción declarada, solo para los equipos del método anterior.

### Criterios de aceptación de esta enmienda

Cada uno se verifica con una prueba que pasa o falla (filtros en `04-plan-de-iteraciones.md`).

| Caso (documento, «Pruebas que deben pasar») | Resultado esperado | Fase |
|---|---|---|
| CA-314-01 Mismo código usado dos veces a la vez | Un solo equipo autorizado | 1 |
| CA-314-02 Código vencido, usado, anulado o equivocado | El mismo 422 `syn.activacion.no_valida` | 1 |
| CA-314-03 Conexión sin certificado o con uno no registrado | 403 con su `motivo` | 1 |
| CA-314-04 Huella enviada en un encabezado o en el cuerpo | Se ignora: no autoriza ni identifica | 1 |
| CA-314-05 Equipo con huella que solo manda `X-Dispositivo` | 403 | 1 |
| CA-314-06 Suspender o revocar con sesión abierta | 403 en la petición siguiente; al revocar, la sesión queda cerrada en `core_sesion` | 1 |
| CA-314-07 Guion abierto con otra cuenta de Windows | Se detiene antes de usar el código | 1 |
| CA-314-08 Autorizar de nuevo un equipo revocado | Mismo id, caja e historial; la huella anterior ya no entra | 1 |
| CA-314-09 Descargar dos veces el certificado de un móvil | La segunda falla | 2 |
| CA-314-10 Certificado de un equipo de otra sucursal | 403 `no-reconocida` | 1 |
| CA-314-11 Equipo con el método anterior | Sigue entrando (desafío, firma y `X-Dispositivo`) | 1 |
| CA-314-12 Certificado del servidor con menos de 60 días | Se renueva solo, sin reiniciar, y los equipos siguen entrando | 1 |
| CA-314-13 Archivo del certificado nuevo dañado | Sigue el anterior y queda registrado | 1 |

**Mutaciones que deben hacer fallar una prueba (DEC-110):**

| Mutación | La mata |
|---|---|
| M-314-1 No comparar la huella (aceptar cualquier certificado presentado) | CA-314-03 y CA-314-10 |
| M-314-2 No mirar el estado en cada petición (usar el de la sesión o uno en caché) | CA-314-06 |
| M-314-3 Aceptar la huella desde un encabezado o el cuerpo | CA-314-04 |
| M-314-4 No invalidar la huella anterior al autorizar de nuevo | CA-314-08 |

**Siguen pasando sin cambiar su aserción:** las pruebas de activación, posesión y canal del método anterior (lista con rutas en `04-plan-de-iteraciones.md` §3).
