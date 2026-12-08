# Cómo funciona hoy la autorización de dispositivos (PC) — 8-dic-2026

Documento descriptivo del comportamiento **actual** (nivel 1, IT-018, SPEC-SYN-001, ADR-016). No propone
cambios: la redacción de cómo debe funcionar queda pendiente de Ortega. Evidencia: diagnóstico de solo lectura
sobre `origin/main` c353f1b7 (rama local `rev/diag-pc`) y `src/backend/LEEME.md` §«Terminales autorizadas».
Rutas: `F/` = `refaccionarias-platform/src/frontend/`, `B/` = `refaccionarias-platform/src/backend/`.

## 1. Resumen
- Hay **dos candados** distintos para entrar: la **persona** (usuario y contraseña) y la **computadora**
  (una PC registrada y activa). Una computadora no opera solo por estar en la red de la sucursal.
- La identidad de la computadora **no es la máquina**: es un par de claves criptográficas que el **navegador**
  genera y guarda en su almacenamiento propio (IndexedDB). Por eso la identidad es de **un navegador, un perfil
  y una dirección (origen)**.
- Consecuencia que observaste: **cambiar de navegador vuelve a pedir el código**, y también cambiar la dirección
  (`https://localhost` frente a `https://11.254.29.90`). Es el comportamiento especificado, no un fallo del servidor.

## 2. Piezas
| Pieza | Dónde vive | Qué guarda |
|---|---|---|
| Clave privada de la PC (ECDSA P-256, no extraíble) | IndexedDB del navegador: base `plataforma-pc`, tienda `identidad`, clave `pc` (`almacen-identidad.ts`) | Nunca sale del navegador ni va al servidor |
| Clave pública y estado de la PC | Servidor, tabla `syn_dispositivo` | JWK público, sucursal, tipo, estado (`pendiente`, `activa`, `suspendida`, `revocada`), última actividad |
| Código de activación | Se muestra una vez al administrador | Solo su resumen SHA-256; 8 dígitos, 15 minutos, un solo uso |
| Desafío de inicio de sesión | Servidor | 32 bytes aleatorios; solo su resumen SHA-256; un uso, 60 segundos |
| Identificador de la PC (`X-Dispositivo`) | Navegador, en cada petición | No es secreto: por sí solo no abre sesión |

## 3. Paso a paso
### 3.1 Registrar y activar una PC (una vez por navegador)
1. Un administrador da de alta la PC en Administración → PCs (nombre, tipo, sucursal) y genera el código de
   8 dígitos. Para la primera PC de una sucursal existe el comando `codigo-primera-pc`.
2. En la computadora se abre el sistema. La app lee su IndexedDB (`dispositivo.servicio.ts:149-164`); si **no hay
   identidad**, muestra «Activar esta computadora».
3. La persona escribe el código. El navegador genera el par de claves, y `POST /api/v1/syn/activacion` envía el
   código y la **clave pública**. El servidor valida (vigente, no usado, no vencido), guarda la clave pública y
   pasa la PC a `activa`.
4. La clave privada y el identificador quedan guardados en IndexedDB de **ese navegador y ese origen**.

### 3.2 Cada inicio de sesión (prueba de posesión)
1. El navegador pide un desafío (`POST /syn/desafios`, sin sesión).
2. Firma el texto del desafío con la clave privada (ECDSA P-256, SHA-256, formato P1363, base64url).
3. `POST /core/sesiones` lleva usuario, contraseña y `dispositivo: { id, desafio, firma }`. El servidor verifica
   la firma con la clave pública y que la PC esté `activa`.
4. Cualquier falla es `403 core.sesion.dispositivo_no_autorizado`, con `motivo` (`suspendida`, `revocada` o
   `no-reconocida`) cuando la PC está registrada. Usuario o contraseña incorrectos son 401.

### 3.3 Cada petición con sesión
El canal comprueba que el `X-Dispositivo` sea el de la sesión y que la PC siga `activa`. Una PC suspendida o
revocada recibe 403 **en la petición siguiente**. La última actividad se anota como máximo cada 5 minutos.

### 3.4 Administración
Existe: listar (filtros por estado y tipo), alta, generar código, suspender, reactivar, revocar, última actividad y
protección contra revocar la PC propia (`RutasDeDispositivos.cs:29-37`; pantalla `administracion/pcs`).
No existe todavía: reasignar tipo o nombre, listar por sucursal (la lista es la de la sesión) ni historial de
accesos **por PC** (hoy solo por usuario).

## 4. Por qué vuelve a pedir el código
| Situación | ¿Pide código? | Por qué |
|---|---|---|
| Cerrar y reabrir el navegador, apagar y encender | No | IndexedDB sobrevive (salvo ventana privada, «borrar datos al cerrar», limpiar datos del sitio o desalojo por falta de disco; la app no pide almacenamiento persistente) |
| **Cambiar de navegador** (Edge ↔ Chrome) o de perfil | **Sí** | Cada navegador y perfil tiene su propio IndexedDB; no ven la identidad del otro. SPEC-SYN-001:91 lo prevé |
| **Cambiar de URL/IP** (`localhost` ↔ `11.254.29.90`) | **Sí** | Son orígenes distintos y el navegador aísla IndexedDB por origen. El servidor no filtra por Host ni Origin: el rechazo no viene de él |
| Cambiar de IP del servidor | Sí | Es otro origen |
| Borrar datos del sitio | Sí | Se pierde la clave privada |

Efecto colateral: activar desde la segunda dirección o el segundo navegador crea **otra PC registrada** para la
misma laptop; el administrador la verá como un equipo más.

## 5. Qué dice hoy la pantalla
- Activación: un mensaje genérico (`activar-pc.html:12-15`); **no explica** que el navegador, el perfil o la
  dirección son distintos ni cuál es la dirección habitual.
- Inicio de sesión: 403 sin motivo → texto genérico; `suspendida` tiene mensaje propio; `revocada` y
  `no-reconocida` ofrecen «Activar de nuevo». El 429 (demasiados desafíos) cae en el mensaje genérico aunque el texto
  existe.

## 6. Seguridad: lo que sí garantiza
- Una PC sin activar **no opera**, aunque esté en la red: no tiene identificador firmado, el inicio de sesión da 403
  y toda ruta con sesión exige PC activa (pruebas en `PosesionYCanalPruebas.cs`).
- La clave privada no está en el servidor; el código y los desafíos no están en claro.
- La terminal de desarrollo con token fijo solo existe en `Development` y `Pruebas`.
- No se usa MAC, IP, nombre de Windows ni cookies como identidad.

## 7. Límite de fondo
El sistema identifica **una instalación de navegador**, no la **máquina física**. Cualquier cosa que viva dentro
del navegador (IndexedDB, cookies, localStorage) es por navegador, perfil y origen. Para que una PC se autorice una
sola vez para todos los navegadores y direcciones, la identidad tendría que guardarse **fuera del navegador**.
La propuesta del certificado de cliente y la fase 2 (servicio local con DPAPI/TPM) fueron presentadas y **no
aprobadas**; Ortega redactará cómo debe funcionar.

## 8. Dato por verificar
La IP `11.254.29.90` no es de un rango local privado: el certificado HTTPS de la instalación solo la cubre si se
dio en `-Direccion` al instalar (`instalar.ps1`). No se verificó en la laptop de ensayo.
