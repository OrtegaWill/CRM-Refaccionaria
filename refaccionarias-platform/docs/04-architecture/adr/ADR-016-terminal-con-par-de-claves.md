# ADR-016: Terminal autorizada por par de claves, con validación continua

- **Estado**: Aceptado el 2026-11-30 por el dueño del producto, que también actúa como responsable técnico (DEC-094 y DEC-095)
- **Fecha**: 2026-11-30
- **Origen**: proceso de autorización de una PC descrito por el dueño del producto (DEC-094); DEC-085 (la terminal no caduca, se revoca y se reenrola por código); DEC-090 (una terminal revocada no descarta lo capturado); DEC-091 (sin autobloqueo); DEC-093 (modo emergencia).

Sustituye, en ADR-010, la credencial del dispositivo (el «token de dispositivo»). Lo demás de ADR-010 se mantiene: la doble identidad por petición, el enrolamiento por código en el servidor de la sucursal y los permisos consultados en cada petición.

## Contexto

ADR-010 identifica la terminal con un token largo que el servidor emite al enrolar. La terminal lo guarda y lo envía en cada petición. Quien copia ese token suplanta a la terminal. Además, el navegador tendría que guardarlo en un almacenamiento legible por cualquier script de la página, contra la regla de IT-012 de no guardar tokens en el navegador. La «huella del equipo» que pide el enrolamiento no se puede obtener desde un navegador.

El dueño del producto describió otro proceso: la PC genera su propio par de claves; la API guarda solo la clave pública; en cada inicio la PC demuestra que tiene la privada; la autorización persiste al cerrar el navegador y nunca se opera con una autorización revocada.

## Decisión

1. **Activación.** Un administrador genera un código de activación: 8 dígitos, un solo uso, 15 minutos, con bitácora. En la PC nueva se captura el código. La PC genera con WebCrypto un par de claves ECDSA P-256 cuya clave privada **no es extraíble**, y la guarda en IndexedDB. Envía al servidor de la sucursal el código, la clave pública y datos descriptivos (nombre, navegador y sistema). El servidor valida el código, registra la PC con su clave pública y su sucursal y tipo, y la deja activa. La «huella del equipo» desaparece.
2. **Prueba de posesión.** Al iniciar sesión y al renovarla, el servidor entrega un desafío aleatorio de un solo uso y vida corta. La PC lo firma con su clave privada y el servidor verifica la firma con la clave pública registrada. La sesión de usuario queda atada a esa PC.
3. **Validación continua.** En cada petición, el canal de peticiones comprueba que la PC de la sesión siga **activa**. Una PC suspendida o revocada se rechaza en la petición siguiente; según DEC-090, la aplicación conserva lo capturado y muestra el aviso de terminal no autorizada.
4. **Persistencia.** La clave privada vive en IndexedDB y sobrevive al cierre del navegador. Es el único material de identidad que guarda el navegador, y no se puede leer ni exportar. La herramienta de almacenamiento del frontend lo admite como única excepción declarada.
5. **Dónde viven las PCs.** En la base de datos de cada sucursal (tablas de SYN), administradas solo por la API. El servidor no guarda ningún secreto de la PC, solo su clave pública.
6. **Estados.** Hay dos acciones distintas:
   - **Suspender** es reversible: se reactiva sin una nueva activación.
   - **Revocar** es definitivo, para una PC robada o dada de baja. Para volver a usar esa PC hay que activarla de nuevo, con un código y un par de claves nuevos.

   Nadie puede suspender ni revocar la PC desde la que opera (DEC-091).
7. **PC y caja.** SYN guarda la PC, su sucursal y su tipo. La relación de una PC con una caja la guarda el módulo POS (POS → SYN), porque el núcleo no depende de POS. «Reasignar una PC a otra caja» es una operación de POS.
8. **Portal.** En E1, el portal administrativo es la administración del propio servidor de la sucursal. Desde ahí se puede:
   - autorizar una PC;
   - suspenderla, reactivarla y revocarla;
   - consultar las PCs por sucursal y su historial de accesos.

   El historial completo necesita la bitácora de SPEC-CORE-002; hasta entonces se muestra la última actividad. En V1, el portal central hace lo mismo a través de la sincronización.
9. **Primera PC.** Un comando en el servidor de la sucursal genera el código de activación de la primera PC, y sirve también para recuperarse si se revocan todas. Queda en bitácora. Funciona en Windows y en Linux, sin red.
10. **Conexión segura.** WebCrypto solo funciona en un contexto seguro. El servidor de la sucursal sirve la aplicación por HTTPS con un certificado local, y cada PC debe confiar en ese certificado. El instalador lo resuelve para Windows y para Linux.

   **Enmienda DEC-212 (N-03, 2026-12-04):** la confianza que se pide a cada PC se limita a la sucursal. La autoridad local lleva una restricción de nombres crítica: solo los nombres con que se abre la aplicación, `localhost`, las IP de los rangos locales y las IP dadas fuera de ellos (detalle en SPEC-INS-001 §2). Un certificado que esa autoridad emita para otro sitio no vale en las PCs. Cambiar de nombre exige una autoridad nueva y repetir la confianza en cada PC; por eso se aplica antes de la primera instalación real. Las autoridades ya creadas no se reemplazan solas: el instalador avisa y se reemplazan a mano con su opción.

## Alternativas consideradas

| Alternativa | Por qué no |
|---|---|
| Token de terminal (ADR-010) | Copiarlo basta para suplantar la PC, y se guarda legible en el navegador. |
| Validar la terminal solo al abrir el POS | Una PC revocada seguiría operando hasta cerrar el POS (contra el punto 7 del proceso). |
| Firmar cada petición | Costo en cada petición sin ganancia sobre la sesión atada a la PC más la comprobación de estado. |
| Ed25519 | Su soporte en WebCrypto es más reciente que el de ECDSA P-256; se puede revisar más adelante. |

## Consecuencias

- **Robo de la base de datos:** quien la robe no puede suplantar ninguna PC, porque el servidor solo guarda claves públicas.
- **Modo emergencia (DEC-093):** la clave pública se puede replicar al central sin riesgo, y el central podrá reconocer a la misma PC. Se detalla en el ADR-015.
- **Reactivar por el navegador:** si se borran los datos del sitio, o se usa otro navegador, otro perfil o una ventana privada, la PC se activa de nuevo.
- **Malware en la PC:** un malware con control total puede usar la clave mientras el navegador esté abierto, pero no puede extraerla.
- **Requisito de instalación:** HTTPS en la red local con un certificado de confianza en cada PC.
- **Confianza acotada (DEC-212, N-03):** las PCs confían en la autoridad local solo para los nombres y rangos locales de su sucursal. Efecto en instalaciones existentes: su autoridad sigue sin restricción hasta que se renueva con la opción del instalador, y renovarla obliga a correr otra vez `confiar-pc` en cada PC; hasta entonces esas PCs no abren la aplicación con confianza.
- **Cambios en el código:**
  - la terminal de desarrollo de IT-005 y el encabezado `X-Dispositivo` se sustituyen por la prueba de posesión;
  - en desarrollo, una PC de prueba se activa con el comando del punto 9.
