# Análisis de la propuesta v2 de autorización de dispositivos (8-dic-2026)

Solo lectura. Se analiza `docs/propuestas/autorizacion_dispositivos_v2.md` (Ortega) contra el código de `origin/main` a4feac35.
También se leyeron el ejemplo v1, el diagnóstico «cómo funciona hoy», la adaptación v2 del coordinador, la propuesta de
certificado, SPEC-SYN-001, ADR-016, SYN, CORE (sesión y canal), `pos_caja` y el frontend. No se tocó código.
Rutas: `B/` = `refaccionarias-platform/src/backend/`, `F/` = `refaccionarias-platform/src/frontend/`, `M/` = `refaccionarias-platform/database/migrations/`.
Desde c353f1b7 (la base del diagnóstico) no cambió ningún archivo de SYN, del canal, de la sesión ni del frontend de dispositivos: lo que describe el diagnóstico sigue siendo cierto.
Nota: el repositorio tiene dos copias idénticas de la propuesta: `autorizacion_dispositivos_v2` (sin extensión) y la `.md`.

## Lo esencial, en tres líneas
1. Hoy, en el servidor, **cada fila de `syn_dispositivo` ya es una «terminal» dada de alta por el administrador** (nombre, tipo, sucursal), y su código ya va ligado a esa fila. Lo que falta no es «ligar el código a una terminal». Falta que **una terminal tenga varias instalaciones** (navegadores o apps), y hoy cada navegador nuevo crea otra PC.
2. Con el nivel 1 (la clave en el navegador), **el requisito original (1) se cumple al reiniciar y al cambiar de IP, pero no al cambiar de navegador**. Ningún cambio de base de datos lo arregla: para eso la identidad tiene que vivir fuera del navegador.
3. La propuesta choca en cinco puntos con reglas aprobadas (ver D-6). Lo demás se puede hacer en unas 6 a 8 iteraciones.

## (A) Qué pide la propuesta, en lenguaje llano
1. Conservar los dos candados, persona (usuario y contraseña) y dispositivo (firma ECDSA P-256), sin cambiarlos por un UUID ni por un PIN.
2. Usar `terminal_id` en lugar de `caja_id`. Una terminal es el puesto o dispositivo autorizado, no la caja abierta.
3. Que todo dispositivo activado quede ligado a una sucursal **y a una terminal activa**.
4. Agregar a `syn_dispositivo` estos campos: `installation_id` (UUID v7 que crea el navegador), `terminal_id`, `plataforma`, `ultima_version_app` y `revocado_en`.
5. Crear la tabla `syn_autorizacion_vinculo`: código ligado a una terminal, guardado como SHA-256, con pista de los últimos 4 caracteres, creador, vencimiento, uso, revocación y el dispositivo que lo usó.
6. Conservar el código de 8 dígitos, de un solo uso y 15 minutos. El panel lo muestra una sola vez (también como código de barras). En la lista de códigos vigentes solo aparece la pista.
7. Activación: una transacción con bloqueo de fila, 422 **con motivo** y un límite de unos 10 intentos por minuto por IP.
8. Si la instalación ya pertenece a otra terminal, moverla solo con guardas: revocada, sin caja abierta y sin pendientes.
9. Inicio de sesión igual que hoy, más: verificar que la terminal esté activa y sea de la sucursal, y comparar `installation_id`.
10. Error 403 con motivo y 429 con su propio mensaje en la pantalla.
11. Conservar la política de bloqueo de IT-015 (15 minutos, y al tercer bloqueo, liberación por un administrador).
12. En cada petición, verificar también la terminal, con un mensaje uniforme: «El dispositivo ya no está autorizado».
13. Al revocar, cerrar las sesiones activas del dispositivo, además del 403.
14. Al desactivar una terminal, revocar sus dispositivos y cerrar sus sesiones.
15. Cerrar sesión no revoca el dispositivo.
16. Poder autorizar otra vez un dispositivo revocado si su terminal está activa.
17. Poder revocar la PC propia si se confirma explícitamente.
18. Cambiar de sucursal o de terminal con guardas en el servidor y en el cliente, y borrar los datos locales.
19. En Administración: editar nombre y tipo, listar por sucursal, historial por PC y códigos vigentes con revocación.
20. Fase 0: explicar en pantalla que la autorización es por navegador, perfil y dirección; pedir `navigator.storage.persist()`; fijar una dirección canónica por sucursal.
21. Fuera de alcance: DPAPI/TPM, certificado y verificador de PIN sin conexión.
22. Exige pruebas de integración (§8) y una verificación manual en la laptop de ensayo.

## (B) Propuesta frente al código actual
| Tema | Qué dice la propuesta | Qué hay en el código | Veredicto |
|---|---|---|---|
| Código ligado a terminal | Falta, «es el cambio central» | `syn_codigo_activacion.pc_id` apunta a la PC ya registrada (`M/syn/0001…sql:100-118`). El alta va antes que el código (`B/…/CasosDeUsoDeDispositivos.cs:12-52`) | **Ya existe**, si la terminal es la fila de PC |
| Varias instalaciones por terminal | No lo dice así: pone `installation_id` único en `syn_dispositivo` | Hay una sola `clave_publica` por fila (`M/syn/0001…sql:66`). Activar exige el estado `pendiente` (`B/…/CasosDeUsoDeActivacion.cs:135`) | **Falta**, y es lo que de verdad hace falta |
| Transacción, bloqueo y límite | Por agregar: 10 por minuto por IP | `FOR UPDATE` de código y PC (`CasosDeUsoDeActivacion.cs:128,134`) y candados por origen y por código (`:84-95`). Hay espera de 15 minutos tras 5 fallos en 15 minutos (`:10-29`) | **Ya existe y es más estricto.** No hay que bajarlo |
| 422 con motivo | Pedido | 422 uniforme `syn.activacion.no_valida` (SPEC-SYN-001:43,63; DEC-094) | **Contradice** una regla aprobada |
| Sucursal inactiva | 422 | Se rechaza si la sucursal no acepta operaciones (`CasosDeUsoDeActivacion.cs:140-144`) | Ya existe |
| Navegador, sistema, nombre | `plataforma` y `navegador` nuevos | Ya hay `nombre_declarado`, `navegador` y `sistema` (`M/syn/0001…sql:67-69`). El cliente los envía (`B/…/RutasDeActivacion.cs:115-117`) | Ya existe. Falta `version_app` |
| `revocado_en` | Agregar | No hay columna. La bitácora `pc` anota revocar con su fecha y usuario (`B/…/ReglasDeBitacoraDeSincronizacion.cs:12-37`) | Opcional |
| Reactivar un dispositivo revocado | Permitido | Revocar es definitivo: se activa como otra PC (ADR-016 p.6, SPEC-SYN-001:87). El código solo se genera para PC pendientes (`CasosDeUsoDeDispositivos.cs:125`) | **Contradice** una regla aprobada |
| Revocar la PC propia | Con confirmación | Prohibido (`CasosDeUsoDeDispositivos.cs:177`, DEC-091) | **Contradice** una regla aprobada |
| Cerrar sesiones al revocar | Pedido | Revocar solo cambia el estado (`:228-236`). `core_sesion` es de CORE (`M/core/0002…sql:98-118`). El canal da 403 en la petición siguiente (`B/Anfitrion.Sucursal/Canal/CanalDePeticionesMiddleware.cs:76-80`) y renovar exige la firma, así que en la práctica la sesión ya no sirve | Falta, como orden. Requiere un puerto de CORE |
| Verificar la terminal en cada petición | Hacerlo explícito | El canal ya verifica dispositivo activo, que sea el de la sesión, la sucursal (`:76-94`) **y que el tipo admita el módulo** (`:119-124`, BR-SYN-003) | Ya existe. La propuesta no menciona el filtro por tipo |
| Listar por sucursal | Falta | La lista y las acciones usan la sucursal de la sesión (`CasosDeUsoDeDispositivos.cs:74,104,171`) | Falta (filtro con alcance de empresa) |
| Editar nombre o tipo | Falta | No hay ruta (`B/…/RutasDeDispositivos.cs:29-38`) | Falta |
| Historial por PC | Falta | Las altas y los cambios de estado ya quedan en la bitácora `pc`. Los inicios y rechazos están en `core_sesion.dispositivo_id`, pero solo se consultan por usuario (`B/Modulos/Core/Core.Api/RutasDeUsuarios.cs:46`) | Falta la consulta. Requiere un puerto o una ruta de CORE |
| Caja abierta y pendientes para mover | Guardas en el servidor y en el cliente | `pos_caja.pc_id` apunta de la caja a la PC (`M/pos/0001…sql:13,23`) y se valida al abrir turno (`B/Modulos/Caja/Caja.Aplicacion/Turnos.cs:43-56`). La PWA no guarda ventas ni catálogo: IndexedDB solo guarda la identidad (`F/bibliotecas/nucleo/dispositivo/almacen-identidad.ts:52-56`). La bandeja de salida es por sucursal, no por PC | La guarda de caja requiere un puerto que implemente POS. El borrado local **no aplica** |
| Mensaje del 429 | Mensaje propio | `clasificar` convierte el 429 en «servidor», un texto genérico (`F/bibliotecas/nucleo/sesion/sesion.servicio.ts:616-622`), aunque el texto propio existe (`syn.mensajes.ts:6`) | Falta (cambio chico) |
| Almacenamiento persistente | Pedirlo | No se llama a `storage.persist()` en ningún lugar | Falta |
| PWA instalable (móvil) | No lo trata | **No hay manifiesto ni service worker.** `F/aplicacion/public` solo tiene `favicon.ico` | Falta, y hace falta para los móviles |
| Tipos de dispositivo | Sin cambio | Hay cinco tipos fijos (`M/syn/0001`) y el frontend los tiene en una unión cerrada (`almacen-identidad.ts:4`) | Falta, si se agregan `movil` y `tableta` |
| Instalador | No lo trata | Existe `confiar-pc.ps1`. No existe `activar-pc.ps1`. La guía dice: «Las tabletas y teléfonos no se cubren aquí» (`refaccionarias-platform/instalador/LEEME.md:104`) | Falta para los móviles |

## (C) Cómo se realizaría (si Ortega decide «terminal = dispositivo con varias instalaciones», la opción recomendada en D-1)
Reglas comunes:
- SYN no lee `core_sesion` ni `pos_turno`. Las consultas a otros módulos van por puertos definidos en `Core.Contratos` (mismo patrón que `IDispositivoDeLaSucursal` e `IImpedimentoSuspension`).
- La migración libre es **syn/0015**: syn/0014 y el `LEEME.md` de SYN están en la rama abierta IT-430. Hay que esperar su fusión o coordinar la reserva.
- Los trabajos de seguridad son complejos: integración .NET, revisor Sonnet y segunda revisión con Opus (DEC-170).

| It. | Contenido | Archivos reservados (principales) | Clase / revisor | Orden |
|---|---|---|---|---|
| AUT-0 | ADR-017, que enmienda ADR-016, y SPEC-SYN-001 v2 con las decisiones de D. Texto de aceptación | `docs/…/adr/ADR-017-*.md`, SPEC-SYN-001, registro de decisiones | Coordinador con Opus; **decide Ortega** | 1.º (bloquea lo demás) |
| AUT-1 | Fase 0: textos de activación (navegador, perfil, dirección canónica), motivo del 403, 429 propio, `storage.persist()` | `F/app/activar-pc/*`, `F/app/inicio-sesion/*`, `F/bibliotecas/nucleo/sesion/sesion.servicio.ts`, `F/bibliotecas/nucleo/dispositivo/{dispositivo.servicio,syn.mensajes}.ts` | Simple con pruebas de frontend; Sonnet | **Se puede empezar ya**: no cambia ninguna regla |
| AUT-2 | Contratos: `PruebaDePosesion` con `InstalacionId`; `ICierreDeSesionesDeDispositivo` y `IAccesosPorDispositivo` (los implementa CORE); `IImpedimentoDeDispositivo` (lo implementa POS) | `B/Modulos/Core/Core.Contratos/Dispositivos.cs` y su archivo nuevo | Compleja (contrato); Sonnet | 2.º. Contrato congelado antes de paralelizar |
| AUT-3 | SYN servidor, en `syn/0015`: tabla `syn_instalacion` (dispositivo, clave pública, navegador, sistema, versión, estado, fechas), a la que pasa la clave de cada PC ya activada sin reactivarla. `syn_codigo_activacion` agrega `instalacion_para` (el código puede agregar otra instalación a una PC activa). Desafío y posesión por instalación. Revocar una instalación o el dispositivo entero. Edición de nombre y tipo. Lista por sucursal. Códigos vigentes. Tipos `movil` y `tableta` | `B/Modulos/Sincronizacion/**`, `M/syn/0015_*`, `B/Pruebas/Integracion/Sincronizacion/**` | Compleja, seguridad: **revisor Sonnet y segunda revisión Opus** | 3.º, en paralelo con AUT-4 |
| AUT-4 | CORE: cerrar las sesiones de un dispositivo en la misma transacción que la revocación (ADR-014 D2) y consulta de accesos por dispositivo | `B/Modulos/Core/Core.Aplicacion/*Sesion*`, una ruta en `Core.Api`, `B/Pruebas/Integracion/Core/**` (archivo nuevo) | Compleja, seguridad: Sonnet y Opus | 3.º, en paralelo |
| AUT-5 | Reasignar a otra sucursal: suspendida o revocada, sin turno abierto (puerto que implementa POS), con bitácora | `B/Modulos/Caja/**` (solo el implementador), el caso de uso en SYN después de AUT-3 | Compleja; Sonnet | 4.º |
| AUT-6 | Frontend: activar «otra instalación de este dispositivo», manifiesto de la PWA (y service worker si se decide), tipos nuevos, portal (instalaciones, códigos vigentes, QR, historial, editar, reasignar) | `F/bibliotecas/nucleo/dispositivo/**`, `F/app/activar-pc/*`, `F/app/administracion/pcs/**`, `F/aplicacion/public/*`, `angular.json` | Compleja; Sonnet | 4.º, en paralelo con AUT-5 |
| AUT-7 | Instalador (opcional, D-2): `activar-pc.ps1` con acceso directo en modo aplicación y perfil propio; guía para la autoridad HTTPS en iOS y Android | `refaccionarias-platform/instalador/windows/*`, `instalador/LEEME.md` | Simple; Sonnet | En paralelo desde el 3.º |
| AUT-8 | Verificación manual: laptop y un teléfono real | Ninguno | Coordinador y Ortega | Al final |

**Pruebas de integración exigidas (AUT-3, AUT-4 y AUT-5):**
- El código se usa una sola vez y dos consumos a la vez no producen dos instalaciones.
- El código vencido, usado o de una PC no activa recibe el 422 uniforme.
- El código para agregar instalación solo sirve para su dispositivo.
- La firma hecha con la clave de otra instalación, o de una instalación revocada en un dispositivo activo, recibe 403.
- Revocar el dispositivo revoca todas sus instalaciones y cierra sus sesiones (con `core_sesion` en estado `cerrada`).
- Revocar una instalación deja vivas las demás.
- Las PC ya activadas siguen entrando después de la migración, sin código.
- Mover un dispositivo con turno abierto se rechaza.
- El rol no interviene en la autorización.
- Siguen pasando `PosesionYCanalPruebas.cs` y `ActivacionPruebas.cs`.

**Mutaciones que deben morir:**
- quitar la verificación de estado de la instalación;
- omitir el cierre de sesiones;
- aceptar un código ligado a otro dispositivo.

## (D) Contradicciones y decisiones para Ortega
**D-1. ¿Qué es una «terminal»?**
- (a) Una tabla nueva `syn_terminal`, con N dispositivos. Agrega un nivel que hoy cumple `syn_dispositivo` y cuesta 1 o 2 iteraciones más.
- (b) `pos_caja`. Contradice lo que dijo Ortega («por dispositivo, sin caja»). Además, las PC de almacén y de administración no tienen caja y quedarían sin acceso.
- (c) **El propio dispositivo** (la fila de `syn_dispositivo`), con varias instalaciones hijas. Recomendada: es lo que ya existe, coincide con «acceso por dispositivo, sin importar el rol» y evita que un navegador nuevo cree otra PC.
- Con (c), `installation_id` lo genera el servidor (el id de la instalación). Un UUID del cliente no agrega seguridad: la firma ya prueba quién es.

**D-2. Requisito (1), con honestidad:**
- Reiniciar o apagar: **se cumple** (si el sitio no está en ventana privada ni con borrado de datos; `persist()` reduce ese riesgo).
- Cambio de IP de la PC: **se cumple** (el servidor no usa la IP como identidad).
- Cambio de IP del servidor: se cumple **solo si se opera por nombre** (la dirección canónica). Por IP, cambia el origen.
- Cambiar de navegador: **no se cumple con el nivel 1**. Con (c), se pide un código una sola vez por navegador, pero sigue siendo el mismo dispositivo.

Opciones reales para cumplirlo:
- Varias credenciales por dispositivo. Es barata. No evita el código; solo evita los duplicados.
- App instalada (acceso directo de Edge o Chrome en modo aplicación con perfil propio, y PWA en el móvil). Es barata y evita en la práctica abrir «otro navegador», pero si alguien lo hace igual se pide el código.
- Certificado de cliente en el almacén de Windows. Edge y Chrome lo comparten, así que cubre el cambio de navegador. Contras: no está aprobado; el usuario ve la ventana de elegir certificado; Firefox no lo comparte; el certificado se puede exportar sin TPM; en móvil es difícil.
- Servicio local con DPAPI o TPM. Es lo único que identifica la máquina física. Contras: hay que instalar software en cada PC, solo sirve en Windows, no está aprobado y son unas 3 o más iteraciones.

**D-3. Móviles y tabletas:**
- Cada equipo debe confiar en la autoridad HTTPS local. Sin eso, el navegador no tiene contexto seguro y WebCrypto no funciona (`dispositivo.servicio.ts:140`). Pasos:
  - iOS: instalar el perfil y activar la confianza completa.
  - Android: instalar un certificado de usuario.
  - El instalador no cubre teléfonos ni tabletas.
- Hoy no hay manifiesto: Android no puede «instalar» la app.
- En iOS, la app agregada a la pantalla de inicio tiene un almacenamiento separado de Safari: hay que activar dentro de ella.
- iOS y Android pueden borrar los datos de sitios que no se usan. Hay que verificarlo en equipos reales antes de prometerlo.
- Por cada tipo nuevo hay que decidir qué módulos admite (BR-SYN-003 filtra por tipo en el canal).
- No se verificó si las pantallas, pensadas para teclado completo, sirven en un teléfono.

**D-4. PC ya activadas.**
- Con (c): la migración pasa su clave a la primera instalación y **nadie repite la activación**.
- Con (a) o (b): hay que crear terminales automáticamente o fijar un periodo de gracia. Si no, todas las PC dejan de operar.

**D-5. Seguridad:**
- (i) Una **pista de 4 caracteres en un código de 8 dígitos deja solo 10,000 combinaciones**. En el ejemplo el código era alfanumérico (36^4, unos 1.7 millones restantes). Recomendación: sin pista, o con 2 dígitos, y mostrar la terminal y la hora.
- (ii) Un SHA-256 sin clave de un código de 8 dígitos se invierte en segundos si se filtra la base. Lo mitigan los 15 minutos de vigencia y el uso único. Endurecerlo con HMAC y una clave de servidor guardada en un archivo, como la del enlace, es opcional.
- (iii) Mantener el límite actual (5 fallos en 15 minutos por origen y por código). El límite de 10 por minuto del ejemplo es más débil.
- (iv) Las sesiones viven en `core_sesion` (CORE). Cerrarlas al revocar exige un puerto de CORE dentro de la misma transacción. Hoy ya quedan inútiles en la petición siguiente.

**D-6. Choques con lo aprobado.** Ortega decide si se enmiendan:
- 422 con motivo frente al uniforme (DEC-094);
- reactivar un dispositivo revocado frente a «revocar es definitivo» (ADR-016 p.6);
- revocar la PC propia con confirmación frente a DEC-091;
- 10 intentos por minuto frente a 5 en 15 minutos;
- borrar datos locales al mover: no aplica, porque la PWA no los guarda.

**D-7. La propuesta no menciona** que el **tipo** del dispositivo limita los módulos (canal, paso 6). «Sin importar el rol» se mantiene, pero el tipo sigue filtrando. ¿Se conserva ese filtro?

**D-8. Costo estimado:**
- Opción (c) sin certificado: 6 iteraciones de código (AUT-1 a AUT-6), más AUT-0 y la verificación manual. AUT-7 es opcional.
- Opción (a): de 1 a 2 iteraciones más.
- Servicio local o certificado: 3 o más iteraciones aparte, con su propio ADR.
