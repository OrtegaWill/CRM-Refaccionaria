# Propuesta: autorización del equipo que no se pierde (22-dic-2026)

**PROPUESTA PENDIENTE DE APROBACIÓN. No se programó nada, no se generó ningún certificado y no se tocó el instalador.**
La línea de autorización de terminales sigue condicionada por DEC-277 (primero se cierra el portal central). Este documento
solo aterriza la funcionalidad pedida por Ortega sobre lo que ya existe. Cambiaría ADR-016 y SPEC-SYN-001 (vigentes: se
decide con DEC-032). Se apoya en `analisis-viabilidad-autorizacion-terminales-2026-12-15.md` (en adelante *el análisis*),
que trae las comprobaciones de código y las fuentes; aquí no se repiten.

Marcas: **[código]** comprobado en el repositorio (ruta en el análisis §2). **[sin verificar]** solo una prueba en equipo
real lo cierra. No se inventan cifras.

## 1. Lo que se pide

Una PC autorizada **sigue autorizada**: aunque se cambie de navegador, se borre el historial o los datos del sitio, se
cierre sesión, se reinicie el equipo o se actualice el navegador. La autorización «vive en la PC», no en el navegador.
Texto de Ortega (DEC-277): **una vez por equipo**, no por cuenta de Windows; el TPM es recomendado, no obligatorio.

Requisitos medibles (cada uno se vuelve una prueba que pasa o falla, §9):

| # | Requisito |
|---|---|
| R1 | Cerrar y abrir el navegador, reiniciar el equipo: sigue autorizada. |
| R2 | **Borrar historial, cookies y datos del sitio: sigue autorizada.** |
| R3 | **Otro navegador del mismo equipo (Edge, Chrome, Firefox): sigue autorizada.** |
| R4 | Otro perfil del navegador, otra cuenta de Windows del mismo equipo: sigue autorizada sin un código nuevo. |
| R5 | Cambia la dirección con que se abre la aplicación (nombre o IP): sigue autorizada. |
| R6 | Una PC suspendida o revocada deja de operar en la petición siguiente (hoy ya es así) y sin conexión al central. |
| R7 | La llave que prueba la identidad **no sale del equipo** y no se puede copiar a otro. |
| R8 | Si la identidad se pierde de verdad (formatear Windows, equipo nuevo), se recupera con un código de un solo uso **sin perder la caja asignada ni el historial** de esa PC. |

Fuera de alcance: móviles (la autorización de móviles tiene otro tratamiento, análisis §4.2-4.3) y reasignar entre
sucursales (CA central, análisis §5.5).

## 2. Por qué hoy se pierde

La identidad de la PC es un par ECDSA P-256 **no extraíble** guardado en **IndexedDB**, que el navegador aísla por
navegador, perfil y origen (ADR-016 punto 4; `claves.ts`, `almacen-identidad.ts`) [código]. Resultado:

| Situación | Hoy |
|---|---|
| Cerrar navegador / reiniciar | Sobrevive |
| Borrar datos del sitio o historial | **Se pierde** (la llave se borra) |
| Otro navegador, perfil o ventana privada | **Se pierde** (otro almacén) |
| Otra dirección de acceso (otro origen) | **Se pierde** |
| Otra cuenta de Windows | **Se pierde** (otro perfil) |
| El navegador desaloja datos por falta de espacio | **Se puede perder**: no hay `navigator.storage.persist()` ni app instalable [código] |

Una llave que vive dentro del navegador **no puede** cumplir R2 ni R3: «borrar el historial» es justamente borrar ese
almacén. La identidad tiene que vivir en el sistema operativo, fuera del navegador.

## 3. Qué ya sirve y se conserva

Código de activación (8 dígitos, 15 min, un uso, hash, límites), desafío de un solo uso, **la sucursal como autoridad**
(valida sin conexión con el central), estados `pendiente/activa/suspendida/revocada`, comprobación de estado **en cada
petición**, órdenes del central, bitácora [código]. La propuesta cambia **dónde vive y cómo se prueba la llave**, no el
proceso de autorización.

## 4. Opciones para que la identidad viva en el equipo

| | A. Certificado de cliente del sistema (por cuenta) | B. **Puente de equipo** (servicio local, recomendada) | C. Solo endurecer el navegador |
|---|---|---|---|
| Idea | La llave nace en el equipo (CNG, no exportable, TPM si hay) y la sucursal emite un certificado `clientAuth`; el navegador lo presenta (mTLS) | Un servicio de Windows guarda la llave en el almacén **del equipo** y firma los desafíos o presenta el certificado en nombre de cualquier navegador y cuenta | `storage.persist()` + app instalable + re-vinculación asistida |
| R2 borrar historial | Sí | Sí | **No** (`persist()` evita el desalojo, no el borrado manual) |
| R3 otro navegador | Edge y Chrome sí; Firefox [sin verificar] | **Sí** | No |
| R4 otra cuenta de Windows | **No**: almacén por cuenta (análisis §4.1) | **Sí** | No |
| R5 otra dirección | Sí | Sí | No |
| Piezas nuevas | CA con `clientAuth`, mTLS opcional en Kestrel, guion `activar-pc.ps1` | Lo de A **más** un servicio residente y su canal con el navegador | Manifiesto, `persist()`, pantalla de re-vinculación |
| Riesgos | El navegador «recuerda» que no había certificado (reinicio); selector de certificado según navegador | Un puerto local que cualquier proceso podría intentar usar (se ata al origen y a la sesión); permiso de «red local» de Chrome [sin verificar]; un programa residente que mantener | No cumple lo pedido |

**Recomendación: B como destino y A como la primera entrega**, porque A y B comparten el 80 % del servidor (CA de
sucursal, credenciales, validación, portal). Orden: C (días, sin riesgo) → A (cubre R1-R3, R5-R8 en el caso de una cuenta de
Windows por caja) → B solo si la prueba de campo confirma que hay **varias cuentas por equipo** o Firefox es necesario
(preguntas 1 y 2 del §10). Si el cliente usa una sola cuenta por caja, A ya cumple lo que se pide y B no se construye.

### 4.1 Cómo funciona B, si hace falta

- El servicio corre con llave de máquina no exportable (TPM si existe; si no, protegida por DPAPI de la máquina). Instalado
  por el mismo guion que autoriza la PC, con permisos de administrador local una sola vez.
- El navegador no habla con el servicio por un puerto abierto a todos: el servicio actúa como **puente local** del nombre de
  la sucursal. La aplicación se abre igual que hoy, el servicio reenvía a la sucursal presentando la identidad del equipo
  por mTLS, y el servidor ve **la misma credencial sea cual sea el navegador o la cuenta**. Se descarta un servicio al que la
  página llame con JavaScript por `localhost` (permisos de red local del navegador, [sin verificar]).
- Cualquiera que use ese equipo queda dentro de la autorización: es el significado de «una vez por equipo». La
  separación entre personas sigue siendo el inicio de sesión de usuario (permisos por rol, ya vigente).
- Condición: la sucursal debe abrirse por un **nombre** (hoy el instalador admite nombre o IP; con IP pura el puente no
  puede suplantar el destino). Es una restricción de instalación a decidir (§10, pregunta 3).

## 5. Modelo de datos y reglas

Se parte del análisis §5.3: la terminal (`syn_dispositivo`, `terminal_id`) se separa de su **credencial**.

- Nueva tabla de credenciales: `terminal_id`, huella, serie, método (`webcrypto`, `cert-windows`, `puente`), protección
  (`tpm` o `software`), vence, estado, fechas. Prefijo de módulo `syn_`.
- Una terminal puede tener varias credenciales (migración y recuperación); **revocar una credencial no revoca la terminal;
  revocar la terminal las revoca todas**. «La revocación es definitiva» (ADR-016 punto 6) se conserva para la terminal.
- **Re-vinculación (R8):** el administrador genera, desde el portal, un código de un uso **ligado a esa terminal**. La PC
  nueva o formateada lo canjea y recibe una credencial nueva bajo el **mismo** `terminal_id`: conserva la caja que guarda
  POS, el historial y el nombre. Hoy equivale a dar de alta otra PC y perder todo eso.
- Las dos formas de identidad conviven (`webcrypto` actual y la nueva): migración gradual PC por PC, sin día de corte.
- `INACTIVA` es una condición calculada (sin actividad N días), no un estado guardado.

## 6. Flujos

**Alta (una vez por equipo).** Administrador genera el código (ya existe) → en el equipo, un guion con permisos de
administrador crea la llave no exportable y envía solo la solicitud de certificado y el código → la sucursal valida el
código, firma el certificado, registra la huella y la protección → el guion lo deja instalado y configura la selección
automática de certificado en Edge y Chrome (política) → entrada normal. Sin internet: todo ocurre contra la sucursal.

**Uso diario.** Abre cualquier navegador → la sucursal ve la credencial → desafío firmado al abrir y renovar sesión
(como hoy) → estado consultado en cada petición. El usuario no ve nada nuevo.

**Revocación o suspensión.** Desde el portal local, efecto en la petición siguiente. Desde el central, es la orden
asíncrona actual (202; se cumple cuando la sucursal llama; con la sucursal desconectada no hay inmediatez, riesgo ya
aceptado en SPEC-SYN-003).

**Pérdida de la identidad** (formatear, equipo nuevo, TPM borrado): no se recupera la llave por diseño (es propiedad, no
defecto); se re-vincula con código (R8). **Perder la llave del navegador** deja de ser un evento que exija alta nueva.

## 7. Seguridad

| Amenaza | Control | Residual |
|---|---|---|
| Copiar la llave a otro equipo | No exportable; TPM cuando exista; el servidor liga huella y equipo | Sin TPM, un malware con control de la sesión puede **usar** la llave, no extraerla |
| Código filtrado | 8 dígitos, 15 min, un uso, límites (hoy) | Entregado a la persona equivocada |
| Cualquier proceso local usa el puente | Atado al origen de la sucursal y a sesión de usuario; solo reenvía al nombre de la sucursal | Malware con permisos de administrador (igual que hoy con la sesión abierta) |
| Compromiso de la CA de sucursal | Llave de CA respaldada con la base, `nameConstraints`; revocar todo y reemitir | **Alto: punto único.** La llave nunca viaja al central (DEC-276) |
| Reloj roto en la sucursal | Tolerancia de fechas y alarma de desfase en el latido | Rechazo general si el reloj es muy malo |
| `.p12` o llave viajando | **No aplica en Windows**: la llave nace en el equipo y solo viaja la solicitud | — |

Nada de certificados, llaves ni credenciales va al central ni al repositorio.

## 8. Impacto sobre lo existente

- **ADR-016** se conserva para la migración y los móviles; un **ADR-017** (enmienda parcial) fija identidad del equipo,
  tabla de credenciales, método y protección.
- **SPEC-SYN-001** §5, §7, §8 (qué sobrevive por plataforma) y casos AUT; **SPEC-SYN-003** (re-vinculación, historial).
- **Instalador (próxima versión, sin regenerar el actual):** CA con `clientAuth` (preguntas 4 y 5 del §10: si hoy la CA
  conserva su llave y si su `nameConstraints` admite certificados de cliente), guion `activar-pc.ps1`, servicio B si se
  elige.
- **Frontend:** `storage.persist()` y aviso «esta PC perdió su autorización: pida un código de re-vinculación».
- **Portal:** generar código de re-vinculación, ver credenciales por PC, historial de accesos (ya listado en DEC-281).

## 9. Criterios de aceptación y pruebas (pasa o falla)

Por plataforma y navegador soportado (la matriz se llena en el laboratorio de la Fase 0 del análisis §9):

1. R1-R5 como casos de campo: entrar, y luego: reiniciar; borrar historial y datos del sitio; abrir otro navegador; otro
   perfil; otra cuenta de Windows; otra dirección. Cada uno: «entra sin código» o «pide código».
2. Una PC revocada se rechaza en la petición siguiente, también sin conexión al central (prueba de integración).
3. La llave no es exportable (prueba en el equipo: el intento de exportar falla) y la huella presentada es la registrada.
4. Re-vinculación: PC formateada + código ligado → misma `terminal_id`, misma caja de POS, historial intacto.
5. Migración: una PC con la identidad actual (`webcrypto`) y otra con certificado conviven en la misma sucursal.
6. Mutaciones (seguridad): quitar la comprobación de huella, quitar el estado por petición, aceptar credencial de otra
   terminal, dejar el código de re-vinculación reutilizable. Cada una debe matar una prueba.
7. Dos cuentas de Windows en el mismo equipo (solo para B): ambas entran con una autorización.

## 10. Decisiones y datos que faltan (de Ortega o del campo)

1. **¿Cuántas cuentas de Windows usa una caja típica del cliente de validación?** Decide A o B.
2. **¿Firefox se usa en las cajas?** Si no, A cubre Edge y Chrome.
3. **¿Se acepta abrir la sucursal solo por nombre** (no por IP pura) en los equipos con puente?
4. Si la CA de sucursal conserva su llave privada tras emitir el certificado del servidor [sin verificar, `comun.ps1`].
5. Si la `nameConstraints` crítica admite certificados de cliente [sin verificar].
6. **Autorizar el laboratorio de la Fase 0** (análisis §9; equipos de prueba, 3 a 5 días; certificados de laboratorio, no
   reales) y reabrir la línea (DEC-277 la tiene en espera hasta cerrar el portal).
7. Tiempo máximo de una orden de revocación vigente y qué hacer tras N horas sin hablar con el central (dato de
   negocio; no se inventa).

## 11. Plan por fases (orientativo, sin iniciar)

| Fase | Contenido | Depende de |
|---|---|---|
| 0 | Laboratorio de persistencia y decisiones §10 | Autorización de Ortega; cierre del portal |
| 1 | C: `storage.persist()`, app instalable, re-vinculación por código ligado a la terminal (servidor + portal) | Fase 0 mínima; no necesita certificados |
| 2 | ADR-017 y SPEC-SYN-001/003 (coordinador con Opus) y aprobación | Fase 0 |
| 3 | A: CA con `clientAuth`, mTLS opcional, tabla de credenciales, migración, pruebas y mutaciones | Fase 2 |
| 4 | Guion `activar-pc.ps1`, política de navegadores, instalador siguiente versión | Fase 3 |
| 5 | B (puente) solo si §10.1 o §10.2 lo exigen | Fase 4 |

La Fase 1 es la única que se puede adelantar sin laboratorio: mejora de inmediato el caso «se borró el historial»
(re-vincular sin perder caja ni historial) aunque aún no evite el borrado.

## 12. Resumen para decidir

- **Con una llave dentro del navegador, borrar el historial siempre la pierde.** Para cumplir lo pedido la identidad debe
  vivir en el sistema operativo.
- **Recomendado:** certificado de cliente del equipo (A) como entrega principal, con **re-vinculación sin pérdida de caja
  ni historial** (Fase 1) desde el primer paso, y el puente de equipo (B) solo si el cliente usa varias cuentas de Windows
  por caja o Firefox.
- Lo que más pesa y todavía no se sabe: cuántas cuentas por caja y si la CA actual puede emitir certificados de cliente.
- Nada de esto se programa hasta que Ortega reabra la línea (DEC-277) y apruebe las decisiones del §10.
