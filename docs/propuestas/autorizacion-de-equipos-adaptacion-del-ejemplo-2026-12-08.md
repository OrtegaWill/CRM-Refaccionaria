# Propuesta: autorización de dispositivos (móvil, PC y otros) adaptando el mecanismo del ejemplo (8-dic-2026, v2)

Estado: **PROPUESTA, sin aprobar y sin desarrollar.** Base: `docs/propuestas/Autorizacion_dispositivos_ejemplo_v1.md`
(ejemplo de Ortega) y `docs/propuestas/autorizacion-de-dispositivos-como-funciona-hoy-2026-12-08.md`.
Cambia SPEC-SYN-001 y ADR-016: lo decide Ortega (DEC-032). No se toca código hasta su aprobación.
**v2:** el acceso es **por dispositivo** (teléfono, tableta, PC u otro), **sin ligarlo a una caja ni a un rol**. Es un CRM:
se controla y se autoriza cada dispositivo, y el rol de la persona decide después qué puede hacer.

## 1. Qué hace el ejemplo (resumen)
App móvil nativa con dos pasos separados: (1) un administrador **vincula una instalación** con un código de un solo uso
(`XXXX-XXXX`, 15 min, guardado como SHA-256 con pista de 4 caracteres); (2) un usuario inicia sesión **desde esa instalación ya
vinculada**. La identidad es un UUID que la app crea en su primer uso, sin MAC ni datos del sistema. El servidor valida en
cada petición que el dispositivo siga activo y no revocado; revocar borra los tokens. Mover un dispositivo a otra tienda exige
que esté revocado y sin eventos pendientes de sincronizar. En el ejemplo el dispositivo se liga a una caja; **aquí no**.

## 2. Por qué no se traslada tal cual
En una app nativa **la app es la instalación**: tiene una sola base local. Nuestro cliente es la **PWA** (el proyecto excluye la
aplicación nativa): el navegador separa el almacenamiento por navegador, perfil y dirección. Copiar el UUID reproduciría lo
que viste (otro navegador o dirección = otra «instalación»). Para que se parezca al ejemplo, **la instalación debe ser la
aplicación instalada en el dispositivo**, no una pestaña cualquiera del navegador.

## 3. Comparación: ejemplo, sistema actual y propuesta
| Aspecto | Ejemplo | Hoy (SYN, IT-018) | Propuesta |
|---|---|---|---|
| Qué se autoriza | Instalación móvil ligada a caja | PC por navegador, perfil y origen | **Dispositivo** (móvil, tableta, PC, otro) de una sucursal, sin caja ni rol |
| Identidad | UUID local, no secreto | Par ECDSA P-256 en IndexedDB | Se conserva el par ECDSA (prueba de posesión) dentro de la **aplicación instalada** del dispositivo |
| Qué es una «instalación» | La app | Un navegador, perfil y origen | **La PWA instalada** (móvil) o **el acceso directo con perfil propio** (PC) |
| Varios clientes en el mismo equipo | No aplica | Cada navegador = otra PC | **Un dispositivo con varias credenciales** (una por navegador o app autorizada) |
| Rol del usuario | Capacidades del rol | Independiente del equipo | **Independiente**: el dispositivo se autoriza una vez; el rol decide qué hace la persona |
| Mover de tienda | Revocado y sin eventos pendientes | No existe | **Reasignar de sucursal** con esas mismas condiciones |
| Último uso y versión | `last_seen_at`, versión | `ultima_actividad_en` | Se añade versión de la app y modelo del equipo declarado |
| Usuario | PIN de 4 dígitos | Contraseña | **Sin cambio** |

## 4. Propuesta
### 4.1 Tipos de dispositivo
`syn_tipo_dispositivo` hoy trae `caja`, `mostrador`, `almacen`, `administracion` y `taller` (lugares de la PC). Se agregan los
tipos de equipo: **`movil`, `tableta`, `pc`, `otro`**. La autorización es la misma para todos; el tipo solo clasifica.
Los tipos actuales se conservan (compatibilidad) y se tratan como «PC con ese uso».

### 4.2 Instalación de la aplicación
- **Móvil o tableta:** se abre la dirección de la sucursal con el navegador, se **instala la PWA** («Añadir a pantalla de
  inicio» o «Instalar aplicación») y se activa **dentro de la PWA instalada**. La PWA instalada es la instalación (como la app
  del ejemplo): cerrar, apagar y volver a entrar no pide nada.
- **PC:** `activar-pc` (junto a `confiar-pc`) crea el acceso directo «Plataforma» que abre Edge o Chrome en modo aplicación con un
  perfil propio y la dirección canónica del servidor. La clave vive en ese perfil.
- En ambos casos se pide almacenamiento persistente y el administrador puede mostrar un **código QR** con la dirección y el
  código (como el código de barras del ejemplo).

### 4.3 Modelo de datos (reutiliza `syn_dispositivo`)
- `syn_dispositivo` sigue siendo **el dispositivo** (nombre, tipo, sucursal, estado). Se añaden `app_version` y `modelo_declarado`;
  `ultima_actividad_en` ya existe.
- Nueva `syn_credencial_dispositivo`: una fila por app o navegador autorizado de ese dispositivo (`dispositivo_id`, clave
  pública, `navegador`, `sistema`, `estado`, `activada_en`, `ultima_actividad_en`, `revocada_en`). La clave pública que hoy vive
  en `syn_dispositivo` migra a esa tabla.
- `syn_codigo_activacion` conserva SHA-256, 15 minutos y un solo uso, y añade `credencial_para_dispositivo_id` (si el código es
  para agregar otra app o navegador a un dispositivo existente) y la pista de 4 caracteres. **Sin `caja_id`.**
- La relación opcional de una PC con una caja del POS (`pos_caja.pc_id`) se mantiene como está; no forma parte de la
  autorización.

### 4.4 Flujos
1. **Autorizar un dispositivo nuevo:** el administrador lo da de alta (nombre, tipo, sucursal) y genera el código; en el
   dispositivo se abre la aplicación instalada y se escribe el código (o se escanea el QR); queda activo con su primera credencial.
2. **Agregar otra app o navegador al mismo dispositivo:** código «para el dispositivo X» desde su ficha; crea una segunda
   credencial del mismo dispositivo, no uno nuevo.
3. **Inicio de sesión:** como hoy: desafío firmado con la clave de la credencial, usuario y contraseña. Se valida credencial,
   dispositivo y sucursal activos. **No se consulta el rol** para autorizar el dispositivo.
4. **Cada petición:** credencial y dispositivo activos; suspender o revocar surte efecto en la petición siguiente.
5. **Reasignar a otra sucursal:** solo con el dispositivo suspendido o revocado y sin eventos pendientes de enviar al central.
6. **Sucursal suspendida:** sus dispositivos no abren sesiones nuevas (ya ocurre con la sucursal suspendida).
7. **Revocar una credencial** (una app o navegador) o **el dispositivo completo** (todas sus credenciales).
8. **Pérdida o robo de un móvil:** revocar el dispositivo corta el acceso en la petición siguiente.

### 4.5 Portal (Administración → Dispositivos)
Lista por sucursal y tipo, estado, última actividad, versión y credenciales con navegador y sistema; acciones: dar de alta,
generar código (con QR), agregar app o navegador, suspender, reactivar, revocar, **reasignar de sucursal** y **historial de
accesos por dispositivo**. Hoy no existen la reasignación, la lista por sucursal ni el historial por dispositivo.

### 4.6 Mensajes de pantalla (sin error genérico)
- Sin credencial: «Este dispositivo no está autorizado en esta aplicación. Instala la aplicación en tu dispositivo y pide al
  administrador un código.»
- Suspendido, revocado y no reconocido: texto propio para cada uno; demasiados intentos (429): su mensaje.

## 5. Se conserva y no aplica
- **Se conserva:** prueba de posesión ECDSA, código solo en SHA-256, `X-Dispositivo` no basta, un dispositivo no opera solo por
  estar en la red, sin MAC, IP, nombre de Windows ni cookies como identidad, la clave privada nunca sale del cliente, todo local.
- **No aplica:** PIN y verificador offline, Sanctum, Flutter y las plataformas nativas.

## 6. Límites y honestidad
- **El dispositivo móvil debe confiar en la autoridad HTTPS de la sucursal** (certificado de la autoridad local): hay que
  instalarla una vez en cada teléfono o tableta, como `confiar-pc` en la PC. Sin eso el navegador móvil no abre el sitio ni
  deja usar criptografía. Es el paso más molesto y se resuelve con la guía y el QR.
- iOS: la PWA instalada tiene un almacenamiento **separado** de Safari; hay que activar dentro de la PWA instalada. iOS y Android
  pueden borrar datos de sitios sin uso: instalada y con almacenamiento persistente el riesgo baja, pero **debe verificarse en
  los equipos reales** antes de prometerlo.
- Abrir la dirección en otro navegador **no** se autoriza solo: la pantalla explica y el administrador agrega ese navegador con un
  código (una vez), no uno por URL.
- Borrar los datos de la app o reinstalarla obliga a una nueva activación (la clave no es exportable).
- Primera versión: Edge y Chrome en PC; Safari (iOS) y Chrome (Android) en móvil. Firefox no.
- Si el servidor cambia de nombre o de IP se vuelve a ejecutar `confiar-pc` y `activar-pc`; en móviles, reinstalar la PWA.
- Fase 2 opcional si se exige identidad por equipo físico: servicio local con DPAPI o TPM (solo PC).

## 7. Plan de iteraciones (si se aprueba)
| It. | Contenido | Agente |
|---|---|---|
| AUT-0 | ADR nuevo y cambios a SPEC-SYN-001 (tipos, credenciales, código sin caja, reglas de §4.4) | coordinador, Opus; decide Ortega |
| AUT-1 | Servidor: migración, credenciales, código, agregar app o navegador, reasignar, pruebas de integración (activación, código usado y vencido, revocado y suspendido, firma inválida, reasignar con eventos pendientes, rol irrelevante) | programador-1; revisor Opus |
| AUT-2 | Instalador: `activar-pc` (acceso directo con perfil propio) y guía de la autoridad en móviles | programador-2; revisor |
| AUT-3 | Frontend: activación, mensajes por motivo, almacenamiento persistente, PWA instalable | programador-2; revisor |
| AUT-4 | Portal: lista por sucursal y tipo, credenciales, QR, reasignar, historial por dispositivo | programador-2; revisor |
| AUT-5 | Verificación manual: laptop de ensayo y un teléfono (guion en §8) | coordinador + Ortega |

## 8. Verificación manual prevista
Instalar la autoridad HTTPS en el teléfono · instalar la PWA · activar con código o QR · cerrar y reabrir · apagar y encender ·
iniciar sesión con distintos roles en el mismo dispositivo · abrir otro navegador (explica, no pide código) · agregar ese
navegador con un código · revocar y suspender desde el portal (403 con mensaje claro) · reactivar · reasignar de sucursal con y
sin eventos pendientes.

## 9. Decisiones de Ortega
1. ¿Se acepta «dispositivo con varias credenciales» y la **app instalada** (PWA en móvil, acceso directo con perfil propio en PC)
   como la instalación?
2. ¿Los tipos nuevos `movil`, `tableta`, `pc`, `otro`, conservando los actuales?
3. ¿Código de 8 dígitos (como hoy) o `XXXX-XXXX` del ejemplo, con QR?
4. ¿Navegadores de la primera versión: Edge y Chrome en PC; Safari (iOS) y Chrome (Android) en móvil?

**Texto de aceptación, listo para copiar:**
> Apruebo la propuesta v2 de autorización de dispositivos (docs/propuestas/autorizacion-de-equipos-adaptacion-del-ejemplo-2026-12-08.md): acceso por dispositivo móvil, tableta, PC u otro, sin caja ni rol; un dispositivo con varias credenciales; la app instalada como instalación; código de [8 dígitos / XXXX-XXXX] con QR; navegadores de la primera versión según §6. Iniciar AUT-0.
