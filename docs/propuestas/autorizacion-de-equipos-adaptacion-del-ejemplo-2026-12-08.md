# Propuesta: autorización de equipos adaptando el mecanismo del POS de abarrotes (8-dic-2026)

Estado: **PROPUESTA, sin aprobar y sin desarrollar.** Base: `docs/propuestas/Autorizacion_dispositivos_ejemplo_v1.md`
(ejemplo de Ortega) y `docs/propuestas/autorizacion-de-dispositivos-como-funciona-hoy-2026-12-08.md`.
Cambia SPEC-SYN-001 y ADR-016: lo decide Ortega (DEC-032). No se toca código hasta su aprobación.

## 1. Qué hace el ejemplo (resumen)
App móvil nativa con dos pasos separados: (1) un administrador **vincula una instalación a una caja** con un código de un
solo uso (`XXXX-XXXX`, 15 min, guardado como SHA-256 con pista de 4 caracteres, ligado a tienda y caja); (2) un usuario inicia
sesión con PIN **desde esa instalación ya vinculada**. La identidad es un UUID que la app crea en su primer uso
(`installationId`), guardado en su base local; no usa MAC ni datos del sistema. El servidor valida en cada petición que el
dispositivo siga activo, no revocado, con caja y tienda activas. Revocar o desactivar la caja borra los tokens. Mover un
dispositivo a otra caja exige que esté revocado, sin caja abierta y sin eventos pendientes de sincronizar.

## 2. Por qué el ejemplo funciona allí y no se traslada tal cual
En una app nativa, **la app es la instalación**: su base local es una sola, sin importar cómo se abra. Nuestro cliente es un
**navegador**: el mismo almacenamiento queda separado por navegador, perfil y dirección. Por eso, copiar el UUID local reproduce
el comportamiento que Ortega observó (otro navegador o dirección = otra «instalación»). Ningún cliente web puede, por sí
solo, saber que dos navegadores están en la misma computadora física; hace falta que **la instalación sea algo concreto de
esa PC**, como en el ejemplo la app. Es la adaptación que se propone.

## 3. Comparación: ejemplo, sistema actual y propuesta
| Aspecto | Ejemplo (móvil) | Hoy (SYN, IT-018) | Propuesta |
|---|---|---|---|
| Identidad | UUID local, no secreto | Par ECDSA P-256 en IndexedDB del navegador | Se conserva el par ECDSA (prueba de posesión, mejor que un UUID) dentro de **la instalación del POS** |
| Qué es una «instalación» | La app | Un navegador, perfil y origen | **La aplicación POS de esa PC** (acceso directo con perfil propio; ver §4) |
| Vínculo a caja | El código ya trae la caja | La PC tiene tipo y la caja la liga por `pc_id` | **El código trae la caja** (o tipo) y la liga al activar |
| Un equipo físico, varios clientes | No aplica | Cada navegador = otra PC registrada | **Una PC con varias credenciales** (una por navegador autorizado) |
| Mover a otra caja | Revocado, sin caja abierta, sin eventos pendientes | No existe | Igual (§5.4) |
| Desactivar caja | Revoca sus dispositivos y tokens | No existe | Igual |
| Anti fuerza bruta del código | 10 intentos por minuto | Límite existente | Se mantiene y se mide por origen |
| Último uso y versión | `last_seen_at`, versión | `ultima_actividad_en` | Se añade versión de la app |
| Usuario | PIN de 4 dígitos | Contraseña | **Sin cambio** (contraseña) |

## 4. Propuesta
### 4.1 Instalación del POS en la PC
`activar-pc` (script del instalador, junto a `confiar-pc`) crea el acceso directo **«Plataforma POS»** que abre Edge o Chrome
en modo aplicación con un **perfil propio y fijo** y con la **dirección canónica** del servidor de la sucursal. La clave de la
PC vive en ese perfil y se pide almacenamiento persistente. Resultado:
- cerrar y reabrir, apagar y encender, o cambiar de navegador de uso diario → **no vuelve a pedir autorización**, porque se
  abre siempre el mismo perfil de la aplicación;
- cambiar la dirección con la que se llega al servidor → **no afecta**, porque el acceso directo lo resuelve el instalador (la
  dirección canónica se actualiza al ejecutar de nuevo `confiar-pc`/`activar-pc`, no la teclea la persona);
- abrir el sistema escribiendo la URL en **otro navegador** → no se pide código ahí: la pantalla dice «Esta computadora usa la
  aplicación *Plataforma POS*. Ábrela desde su acceso directo», y solo si el administrador lo autoriza se agrega ese
  navegador (§4.3).

### 4.2 Modelo de datos (reutiliza `syn_dispositivo`; sin tablas inventadas)
- `syn_dispositivo` sigue siendo **la PC** (nombre, tipo, sucursal, estado, `pos_caja.pc_id`). Se añaden `app_version` y
  `ultima_actividad_en` ya existe.
- Nueva `syn_credencial_dispositivo`: una fila por navegador o perfil autorizado de esa PC (`dispositivo_id`, clave pública,
  `navegador`, `sistema`, `estado`, `activada_en`, `ultima_actividad_en`, `revocada_en`). La clave pública que hoy vive en
  `syn_dispositivo` migra a esta tabla.
- `syn_codigo_activacion` añade `caja_id` (o `tipo`), `credencial_para_dispositivo_id` (si el código es para agregar un
  navegador a una PC existente) y se conserva `hash` SHA-256, vencimiento de 15 minutos y un solo uso.

### 4.3 Flujos
1. **Autorizar una PC nueva:** el administrador elige la caja (o tipo) y genera el código; en la PC se ejecuta `activar-pc`
   y se escribe el código; la app crea su par de claves, el servidor guarda la clave pública como primera credencial de la
   PC y la liga a la caja.
2. **Agregar otro navegador a la misma PC:** el administrador genera un código «para la PC *X*» desde su ficha; en el otro
   navegador se escribe el código y se crea **una segunda credencial de la misma PC** (no una PC nueva).
3. **Inicio de sesión:** como hoy (desafío firmado con la clave de la credencial + usuario y contraseña); el servidor
   valida que la credencial, la PC, la caja y la sucursal estén activas.
4. **Cada petición:** se comprueba credencial y PC activas; suspender o revocar surte efecto en la petición siguiente.
5. **Mover a otra caja:** solo con la PC suspendida o revocada, la caja sin turno abierto y sin eventos pendientes de enviar
   al central (envío de SYN sin pendientes).
6. **Desactivar una caja:** suspende o revoca las PC de esa caja y cierra sus sesiones.
7. **Revocar una credencial** (un navegador) o **la PC completa** (todas sus credenciales).

### 4.4 Portal (Administración → PCs)
Lista por sucursal (con filtro), caja asignada, estado, última actividad y versión; credenciales por PC con navegador y
sistema; acciones: generar código (PC nueva o agregar navegador), suspender, reactivar, revocar PC o una credencial,
**reasignar a otra caja** y **historial de accesos por PC**. Las dos últimas hoy no existen.

### 4.5 Mensajes de pantalla (sin error genérico)
- Sin credencial en este navegador: «Esta computadora usa la aplicación Plataforma POS. Ábrela desde su acceso directo. Si es
  otra computadora o navegador, pide al administrador un código.»
- Suspendida: «Esta computadora está suspendida. Contacta al administrador.» · Revocada y no reconocida: texto propio.
- Demasiados intentos (429): su mensaje propio.

## 5. Reglas que se conservan y las que no aplican
- **Se conservan:** la prueba de posesión ECDSA (el UUID del ejemplo no es secreto), el código solo en SHA-256, `X-Dispositivo`
  no basta, una PC no opera solo por estar en la red, no se usa MAC, IP, nombre de Windows ni cookies como identidad, la
  clave privada nunca sale del cliente, todo local y sin Internet.
- **No aplican:** PIN y verificador offline de PIN, tokens Sanctum de Laravel (nuestro token ya lo emite CORE), Flutter,
  plataformas iOS y Android. Las tabletas y teléfonos usarían el mismo mecanismo con su propio perfil de aplicación; su
  alcance se define aparte.

## 6. Límites y honestidad
- **No se puede** que cualquier navegador y cualquier URL reconozcan la PC sin hacer nada, **sin instalar algo en la PC**.
  La propuesta instala el acceso directo con perfil propio (poco intrusivo) y hace que **la persona use ese acceso directo**.
- Cada navegador adicional que se quiera usar necesita **un** código del administrador (una vez), no uno por URL.
- Borrar el perfil de la aplicación o reinstalar Windows obliga a una nueva activación (la clave es no exportable).
- Firefox y otros navegadores: solo Edge y Chrome en la primera versión.
- Si el servidor cambia de nombre o de IP, hay que volver a ejecutar `confiar-pc` y `activar-pc` (lo hace el instalador).
- Fase 2 opcional: servicio local con DPAPI o TPM si se exige identidad por equipo físico más allá del perfil.

## 7. Plan de iteraciones (si se aprueba)
| It. | Contenido | Agente |
|---|---|---|
| AUT-0 | ADR nuevo y cambios a SPEC-SYN-001 (credenciales, código con caja, reglas de §4.3) | coordinador, Opus; decide Ortega |
| AUT-1 | Servidor: migración, credenciales, código con caja, agregar navegador, mover y desactivar caja, pruebas de integración (activación, código usado y vencido, revocada y suspendida, firma inválida, mover con caja abierta, caja desactivada) | programador-1; revisor Opus |
| AUT-2 | Instalador: `activar-pc` con acceso directo, perfil propio y dirección canónica | programador-2; revisor |
| AUT-3 | Frontend: pantalla de activación y mensajes por motivo, almacenamiento persistente | programador-2; revisor |
| AUT-4 | Portal: lista por sucursal, credenciales, reasignar caja, historial por PC | programador-2; revisor |
| AUT-5 | Verificación manual en la laptop de ensayo (guion en §8) | coordinador + Ortega |

## 8. Verificación manual prevista
Activar una vez con código · cerrar y reabrir · reiniciar la PC · entrar por el acceso directo · abrir otro navegador (debe
explicar, no pedir código) · agregar ese navegador con un código para la PC · revocar y suspender desde el portal (403 con
mensaje claro) · reactivar · reasignar a otra caja (con y sin caja abierta) · desactivar una caja.

## 9. Decisiones de Ortega
1. ¿Se acepta el modelo «una PC con varias credenciales» y el acceso directo con perfil propio como instalación del POS?
2. ¿Solo Edge y Chrome en la primera versión?
3. ¿Qué tipo de código: de 8 dígitos (como hoy) o `XXXX-XXXX` del ejemplo?
4. Tabletas y teléfonos: ¿dentro de esta iteración o aparte?

**Texto de aceptación, listo para copiar:**
> Apruebo la propuesta de autorización de equipos adaptada del ejemplo (docs/propuestas/autorizacion-de-equipos-adaptacion-del-ejemplo-2026-12-08.md): modelo de una PC con varias credenciales, acceso directo con perfil propio, código ligado a la caja, solo Edge y Chrome, código de [8 dígitos / XXXX-XXXX]. Iniciar AUT-0.
