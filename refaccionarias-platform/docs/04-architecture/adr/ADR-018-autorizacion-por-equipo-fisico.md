# ADR-018: Equipo autorizado por certificado del sistema operativo y huella en el servidor

- **Estado**: Propuesto (lo aprueba Ortega). Borrador del coordinador sobre DEC-314.
- **Fecha**: 2026-12-23
- **Origen**: DEC-314, que aprueba el diseño y las decisiones 1 a 4 de `docs/propuestas/propuesta-unica-autorizacion-por-equipo-fisico-2026-12-23.md` y levanta la pausa de DEC-301 solo para esta propuesta. Antecedentes: DEC-277 (una vez por equipo), DEC-301 (la autorización pertenece al dispositivo físico), DEC-085 (3) (la terminal no caduca; se revoca y se enrola de nuevo con código), DEC-090, DEC-091, DEC-212 (N-03 y N-04), DEC-214, ADR-015, ADR-016.

Enmienda los puntos 1, 2, 4 y 6 de ADR-016 y sustituye DEC-212 N-04. Lo demás de ADR-016 se mantiene: la validación continua (punto 3), las PCs en la base de la sucursal (5), PC y caja (7), el portal (8), la primera PC (9) y la conexión segura con confianza acotada (10, enmienda N-03). Hasta que termine la fase 3, ADR-016 sigue vigente completo para los equipos que todavía usan la llave en el navegador.

## Contexto

ADR-016 guarda la identidad de la PC en el navegador: un par ECDSA P-256 no extraíble en IndexedDB y un desafío firmado al abrir y al renovar la sesión. Esa identidad se pierde al borrar los datos del sitio, al usar otro navegador o perfil y en una ventana privada (ADR-016, Consecuencias; SPEC-SYN-001 §8). No cumple «una vez por equipo» (DEC-277) ni «la autorización pertenece al dispositivo físico» (DEC-301), y no sirve para teléfonos.

El documento de DEC-314 propone que cada equipo tenga su propio certificado, guardado en el sistema operativo (Windows, iOS o Android), y que el servidor guarde solo su huella SHA-256. La conexión TLS ya comprueba en cada conexión que el equipo tiene la llave privada. Ya se probó en un servidor de ensayo con Linux y .NET 10 (documento, l.301). Falta probar Windows, los navegadores y los teléfonos: es la fase 0, que hace Ortega.

## Decisión

1. **Identidad del equipo.** Cada equipo tiene un certificado propio, sin autoridad que lo firme, con fecha de vencimiento estándar de «no vence» (9999-12-31, RFC 5280 §4.1.2.5).
   - **PC con Windows:** la llave nace en la PC, en el almacén de la cuenta de Windows que siempre usa esa PC (`Cert:\CurrentUser\My`). No es exportable. Va en el TPM si la PC lo tiene (Microsoft Platform Crypto Provider) y, si no, en el proveedor de software. Se registra la protección: `tpm` o `software`.
   - **Teléfono o tableta (fase 2):** la llave RSA de 2048 bits nace en el servidor de la sucursal. Se entrega una sola vez en un `.p12` con cifrado 3DES, dentro de un perfil en iOS y como archivo en Android, con una contraseña de un solo uso de al menos 12 caracteres al azar. Vive solo en memoria hasta la descarga, durante 5 minutos como máximo, y nunca va a disco, a la base ni al registro. Protección: `archivo`.
   - **Servidor:** guarda solo la huella SHA-256 del certificado (`syn_dispositivo.huella`, 32 bytes) y la protección. Nunca guarda el certificado ni la llave.
   - No se usan como identidad la MAC, la IP, el nombre de Windows ni las cookies.
2. **Activación (enmienda del punto 1 de ADR-016).** Mismo código de siempre: 8 dígitos, un uso, 15 minutos, 5 intentos fallidos en 15 minutos por origen y por código, y el mismo 422 en todos los casos. La PC lo usa con `POST /syn/activacion/equipo` desde el guion `autorizar-equipo.ps1`. **La huella se toma del certificado de la conexión TLS, nunca del cuerpo ni de un encabezado.** El código sirve sobre un equipo `pendiente`, `activo` o `revocado` («autorizar de nuevo»). Al usarlo, la identidad anterior deja de servir y la huella anterior queda en la bitácora.
3. **Prueba de posesión (enmienda del punto 2).** La hace la conexión TLS: Kestrel pide el certificado (`ClientCertificateMode.AllowCertificate`) y acepta autofirmados. Quién entra lo decide la huella registrada, no una autoridad. Con un certificado reconocido, `POST /core/sesiones` y `/renovar` no piden desafío ni firma. Sin certificado se puede ver la pantalla de activación y siguen entrando los equipos del método anterior.
4. **Puerto de reconocimiento por huella.** La huella la calcula solo el anfitrión, a partir de `HttpContext.Connection.ClientCertificate`, y llega a SYN por un puerto de `Core.Contratos` **distinto** de `IVerificadorDispositivo`. Ese puerto no recibe ningún texto del cliente. `IVerificadorDispositivo` (`X-Dispositivo`) conserva `BastaParaAbrirSesion = false` en producción. Así un equipo con huella nunca se acepta solo por `X-Dispositivo`, y `X-Dispositivo` nunca basta para abrir sesión. *(El documento decía «el puerto ya existe; solo hay que pasarle la huella»; se separa para que la regla quede en la forma del contrato y no en una comprobación. Pregunta P1 de la comparación.)*
5. **Validación continua (punto 3, sin cambio de fondo).** En cada petición el canal busca el equipo por la huella de la conexión y mira su estado en ese momento. Suspendido o revocado: 403 en la petición siguiente, con `motivo`. Certificado no registrado en esta sucursal: 403 `no-reconocida`. Un equipo con huella que llega solo con `X-Dispositivo`, o con la prueba de posesión del método anterior, recibe 403.
6. **Persistencia (enmienda del punto 4).** La identidad vive en el almacén del sistema operativo y no en el navegador: sobrevive al borrado de datos del sitio y, en la PC, sirve a Edge y Chrome en la misma cuenta de Windows. El guion escribe la política `AutoSelectCertificateForUrls` de Edge y Chrome para la dirección de la sucursal, con filtro por `O=Plataforma-Equipos`, sin borrar las entradas que ya existan. Mientras dure la convivencia, el navegador conserva la excepción de IndexedDB de ADR-016 solo para los equipos del método anterior. Al autorizar de nuevo uno de esos equipos, la aplicación borra su llave de IndexedDB.
7. **Estados (enmienda del punto 6).**
   - **Suspender** sigue siendo reversible, sin código.
   - **Revocar** corta en la petición siguiente y **cierra las sesiones del equipo** en la misma transacción, por un puerto de CORE que SYN llama. Ya no es definitivo: el equipo revocado vuelve con «autorizar de nuevo», con un código nuevo, y conserva su `id` (`terminal_id`), nombre, caja e historial (DEC-314, decisión 2). Un equipo suspendido primero se reactiva o se revoca.
   - Sigue prohibido suspender o revocar el equipo desde el que se opera (DEC-091).
8. **Sin vencimiento del equipo ni límite sin conexión.** El certificado del equipo no vence y no hay permiso de 72 horas sin conexión (DEC-314, decisión 3): el equipo se valida contra el servidor de la sucursal, con o sin internet.
9. **Certificado del servidor (sustituye DEC-212, N-04).**
   - Una tarea diaria del sistema, que corre como SYSTEM o root igual que el respaldo, emite un certificado nuevo de 730 días con la misma autoridad local cuando al vigente le quedan menos de 60. iPhone rechaza más de 825 días.
   - El servicio web nunca lee la llave de la autoridad.
   - Kestrel elige el certificado en cada conexión (`ServerCertificateSelector`) y carga el archivo nuevo al detectarlo, sin reiniciar. Si no se puede abrir, sigue con el anterior y lo registra.
   - La vigencia que publica `GET /core/respaldos/estado` es la del certificado en uso.
   - Se conserva el aviso amarillo a 30 días (DEC-214).
   - Autoridad local: en instalaciones nuevas, sin vencimiento solo si la fase 0 confirma que iPhone, Android y Windows la aceptan; si no, 10 años. Las instalaciones existentes conservan la suya.
10. **«Una vez por equipo» (DEC-277).** Se cumple porque cada PC usa siempre una sola cuenta de Windows (Ortega, 2026-12-23). Lo que se da de alta, se suspende y se revoca es la PC. Otra cuenta de Windows en la misma PC no entra. Si esa cuenta se borra o se decide usar otra, se autoriza de nuevo con un código y la PC conserva su registro. No hay agente local ni llave compartida entre cuentas.
11. **Convivencia y retiro.** Los dos métodos conviven hasta la fase 3. Ninguna PC ya activada deja de entrar durante el cambio. La activación en el navegador (`POST /syn/activacion`, `/syn/desafios`, IndexedDB) se retira solo cuando no quede ningún equipo con el método anterior y Ortega lo apruebe.
12. **Emergencia y cambio de sucursal (fase 3).** En el central, la huella la pide Caddy y la pasa al servidor en un encabezado que **Caddy sobrescribe siempre**. Es la única excepción a «la huella sale de la conexión TLS», y solo vale para el central detrás de su proxy de confianza. Hasta entonces, un equipo con huella no abre sesión de emergencia. Reasignar de sucursal conserva la huella y requiere el equipo suspendido, sin turno de caja abierto y la sucursal de origen al corriente con el central. Se enmiendan ADR-015 punto 6 y SPEC-SYN-005 §7 en esa fase.

## Alternativas consideradas

| Alternativa | Por qué no |
|---|---|
| Seguir con la llave en IndexedDB (ADR-016) | Se pierde al borrar datos del sitio o cambiar de navegador; no es «una vez por equipo» ni sirve a los teléfonos |
| Certificado firmado por la autoridad de la sucursal | Otra llave que cuidar; impide cambiar de sucursal con la misma identidad; la huella basta |
| Servicio residente en Windows (`POS.DeviceAgent`) | Más piezas; no existe en el repositorio; el certificado del sistema logra lo mismo |
| Llave compartida entre cuentas de Windows | Innecesaria: cada PC usa siempre la misma cuenta (decisión 10) |
| App nativa con Secure Enclave o Keystore | Excluida (CLAUDE.md, «Qué NO construir»; DEC-314 decisión 1) |
| Pasar la huella por `IVerificadorDispositivo` como texto | Un cliente podría mandarla en `X-Dispositivo`; se separa el puerto (decisión 4) |
| Renovar el certificado del servidor a mano (DEC-212 N-04, opción B) | Si nadie corre el instalador, el certificado vence y los equipos dejan de entrar; DEC-314 decisión 4 |
| PIN, vencimiento del equipo, doble aprobación, QR, atestación | Fuera por el documento («Qué se dejó fuera») y por DEC-314 |

## Consecuencias

- **Robo de la base:** quien la robe no suplanta ningún equipo. La huella no es secreta; sin la llave privada no se negocia TLS.
- **Teléfonos (fase 2):** la protección es menor que en la PC, porque la llave viaja una vez en un archivo. Si se sospecha una copia, se autoriza de nuevo y la anterior deja de servir. En iPhone y iPad solo Safari; en Android solo Chrome, con un toque para elegir el certificado tras cada reinicio (DEC-314, decisión 1).
- **PC sin TPM:** la llave es no exportable, pero alguien con acceso a esa cuenta y herramientas especiales podría copiarla.
- **Formatear, restablecer o cambiar de equipo** siempre pide código: la llave no se recupera ni se copia.
- **Revocar desde el portal central** espera a que la sucursal esté en línea; desde la sucursal es inmediato.
- **Datos:** `syn/0028` solo agrega columnas e índices y relaja el CHECK `ck_syn_dispositivo_clave`. No borra nada y tiene guion de reversa (enmienda de SPEC-SYN-001, apartado «Datos y reversa» en §7).
- **Pruebas:** usan Kestrel real con certificados efímeros generados en memoria. Ningún certificado, llave ni dato real entra al repositorio.
- **Firefox y Linux** quedan fuera de la primera versión. **Mac como puesto de trabajo cliente: incluida por DEC-316** (ficha IT-861 después de que la PC con Windows pase la fase 0; no como servidor).
- **Cambios en el código:** el canal y el inicio de sesión aceptan la huella; el dominio admite «autorizar de nuevo»; revocar cierra sesiones; el instalador agrega la tarea de renovación y `autorizar-equipo.ps1`; la aplicación consulta `GET /syn/equipo` al abrir.

## Enmiendas que este ADR registra

| Documento | Texto que cambia | Texto nuevo |
|---|---|---|
| ADR-016, punto 1 (Activación) | «La PC genera con WebCrypto un par… lo guarda en IndexedDB» | Decisión 2 de este ADR; el texto anterior vale solo para equipos del método anterior hasta la fase 3 |
| ADR-016, punto 2 (Prueba de posesión) | «el servidor entrega un desafío… la PC lo firma» | Decisión 3: la prueba la hace TLS; el desafío queda solo para el método anterior |
| ADR-016, punto 4 (Persistencia) | «La clave privada vive en IndexedDB» | Decisión 6 |
| ADR-016, punto 6 (Estados) | «Revocar es definitivo… activarla de nuevo, con un código y un par de claves nuevos» | Decisión 7: revocar cierra sesiones y el equipo vuelve con «autorizar de nuevo», con el mismo id |
| DEC-212, N-04 | «procedimiento escrito y aviso antes del vencimiento (sin tarea automática)» | Decisión 9: renovación automática diaria; se conserva el aviso de DEC-214 |
| `instalador/LEEME.md`, «Vigencia y renovación del certificado del servidor» (l.162-181) | «No hay tarea programada que lo renueve (DEC-212, N-04, opción B)…» | «Una tarea diaria (SYSTEM o root) emite un certificado nuevo de 730 días cuando al vigente le quedan menos de 60. El servicio lo toma sin reiniciar. El aviso amarillo a 30 días (DEC-214) solo aparece si la renovación lleva un mes fallando: revise el registro de la tarea.» Se cambian también los mensajes finales de `instalar.ps1:1222-1223` e `instalar.sh:1132-1133` |
| DEC-277 (1) | «una vez por equipo (no por cuenta de Windows)» | Decisión 10: se cumple porque cada PC usa una sola cuenta de Windows |

Para aprobarse: Ortega responde P1 a P4 de `01-comparacion-con-main.md`. Su respuesta a P3 fija la decisión 7 (si la clave pública se conserva o se borra al autorizar de nuevo) y si la huella viaja al central desde la fase 1.
