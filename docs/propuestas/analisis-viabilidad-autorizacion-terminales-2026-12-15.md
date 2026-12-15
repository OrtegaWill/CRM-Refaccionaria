# Análisis de viabilidad: autorización persistente de terminales (15-dic-2026)

**PROPUESTA PENDIENTE DE APROBACIÓN. No se programó nada, no se generó ningún certificado y no se tocó el instalador.**
Evalúa `Propuesta_consolidada_autorizacion_terminales_REFAX.md` y `docs/prototipo_admin_terminales/`. Cambiaría
ADR-016 y SPEC-SYN-001 (ambos vigentes: lo decide Ortega, DEC-032). Antecedentes:
`equipo-autorizado-una-sola-vez-2026-12-13.md` (opción C) y `autorizacion-de-pc-por-certificado-2026-12-07.md`.

Cómo leerlo: **[código]** = comprobado en el repositorio (ruta:línea). **[fuente]** = documentación de terceros leída hoy,
con enlace; no sustituye una prueba. **[sin verificar]** = hipótesis que solo una prueba en equipo real puede cerrar.

## 1. Dictamen

**Viable por fases y con el alcance recortado. No viable tal como está escrito el requisito «cualquier navegador, cualquier
cuenta, todas las plataformas».**

| Plataforma | ¿Se autoriza una vez y sirve en otro navegador? | Condición |
|---|---|---|
| Windows, Edge y Chrome | **Sí**, con un certificado de cliente | **Por cuenta de Windows**, no por equipo (§4.1) |
| Windows, Firefox | Probable | Ajuste de Firefox; sin verificar |
| Android | **Parcial**: navegadores basados en Chrome | Instalación manual del certificado y selector al entrar; no se puede automatizar sin MDM |
| iPhone y iPad | **Solo Safari, probable** | La PWA de la pantalla de inicio y Chrome/Firefox para iOS: sin demostrar, probablemente no |

Hallazgos que deciden:

1. **Un certificado de cliente que vea el navegador vive en el almacén del *usuario* de Windows.** Chrome y Edge no leen el
   almacén del equipo [fuente: <https://jpassing.com/2021/09/27/do-browsers-use-client-certificates-to-authenticate-the-user-the-device-or-both/>;
   código de Chromium `net/ssl/client_cert_store_win.cc` abre solo el almacén «MY» del usuario]. Por tanto «todas las
   cuentas del equipo con una sola autorización» (AUT-010) **no se logra con certificados de navegador**, sin
   exportar la llave (que anula la protección).
2. **En Android, Chrome solo auto-selecciona certificados que él mismo aprovisionó**, no los instalados en el sistema
   [fuente: <https://chromeenterprise.google/policies/auto-select-certificate-for-urls/>]: el usuario verá un selector.
3. **En iOS todos los navegadores son WebKit** y el soporte de certificados de cliente fuera de Safari, y dentro de una
   app web instalada, no está documentado de forma fiable [fuente: foros de Apple, informes antiguos]. Es lo primero que
   hay que probar.
4. **Hoy no existe nada de esto en el código**: ni mTLS, ni certificados de cliente, ni TPM, ni `navigator.storage.persist`
   (§2).
5. Los criterios de la propuesta que **sí** se cumplen sin certificados: alta, código de un uso, suspender, revocar,
   historial, offline con la sucursal como autoridad (§2).

## 2. Qué hace el código hoy (verificado)

| Tema | Hoy | Dónde |
|---|---|---|
| Identidad de la PC | Par ECDSA P-256 **no extraíble** en WebCrypto, guardado en **IndexedDB**, clave por **origen** del navegador | `bibliotecas/nucleo/dispositivo/claves.ts:8-9,35-43`; `almacen-identidad.ts:48-60` |
| Alcance de la identidad | Se pierde al borrar datos del sitio, cambiar de navegador, perfil, ventana privada o **dirección** | ADR-016 «Consecuencias»; SPEC-SYN-001 §8 |
| Almacenamiento persistente | **No existe** `navigator.storage.persist()`; la PWA no es instalable (sin manifiesto) | grep sin resultados; `aplicacion/public/sw.js` |
| Código de activación | 8 dígitos, 15 min, un uso, `RandomNumberGenerator`, solo se guarda SHA-256; 5 intentos por origen/15 min y candado por código | `CodigoActivacion.cs:12-52`; `CasosDeUsoDeActivacion.cs:13-16,58-96` |
| Prueba de posesión | Desafío de 32 bytes, 60 s, un uso, consumido **antes** de verificar la firma; ECDSA P-256 sobre el texto del desafío | `Desafio.cs:12-13`; `CasosDeUsoDeActivacion.cs:232-259`; `ClavePublica.cs:9-12,90-107` |
| Dónde se exige | Al abrir y renovar sesión (`POST /core/sesiones`); el encabezado `X-Dispositivo` es el id, **no un secreto**; el estado se consulta **en cada petición** | `CanalDePeticionesMiddleware.cs:28,77-81,98`; `VerificadorDeDispositivo.cs:9-16` |
| Estados | `pendiente`, `activa`, `suspendida`, `revocada` (definitiva) | `Dispositivo.cs:55-115`; migración `syn/0001:90` |
| Autoridad | **La sucursal** (BD local); el central recibe `syn.pc.actualizada` y manda órdenes `suspenderPc`/`revocarPc` que se cumplen **cuando la sucursal llama** (202, vencen) | `PcsEnElCentral.cs:43-144`; `CambiosYOrdenesEnLaSucursal.cs:442-455`; SPEC-SYN-003 l.104,225 |
| Lista de revocación | **No existe**; solo estado en `syn_dispositivo` y órdenes | informe de código |
| Emergencia | El central verifica la firma con la clave pública replicada y niega la sesión si hay orden pendiente (IT-626) | `IdentidadDeEmergencia.cs:15-45` |
| HTTPS | Kestrel con certificado de servidor de una **autoridad local** (10 años, `nameConstraints` crítica); `confiar-pc.ps1` solo agrega su `.crt` a `LocalMachine\Root` | `ServidorWeb.cs:21-46`; `confiar-pc.ps1:17-34`; `comun.ps1:513-560` |
| Tipos de PC | `caja`, `mostrador`, `almacen`, `administracion`, `taller`. **No hay tipos móvil ni tableta** | migración `syn/0001:38-43` |
| Relación PC–caja | La guarda **POS** (`pos_caja.pc_id`, único por sucursal); reasignar es operación de POS | ADR-016 punto 7; `pos/0001:7-37` |
| Portal central | Listar PC por sucursal, suspender, revocar, órdenes (ver/cancelar); pantalla IT-678 | `RutasDePcsYOrdenesDelPortal.cs:32-40` |

Faltan hoy y la propuesta pide: reactivar y reasignar desde el portal, historial de accesos por PC, alta desde el portal,
renovación de credencial, estado `INACTIVA`, CA con clientAuth, credencial separada de la terminal.

## 3. Requisitos de la propuesta frente al código

| Requisito | Estado | Observación |
|---|---|---|
| Identidad criptográfica, clave no exportable | Parcial | Existe, pero **dentro del navegador** (la propuesta lo declara inaceptable en §5.2) |
| Independiente de navegador/perfil/datos/dirección | **No** | Es el objetivo |
| `terminal_id` estable, separado de la asignación | Parcial | `syn_dispositivo.id` es a la vez PC y credencial; reasignar caja ya conserva el id |
| Código 8 dígitos / 15 min | **Sí** | Adecuado: 10⁸ combinaciones, 5 intentos por origen y candado por código. Se conserva |
| Estados y transiciones | Parcial | `INACTIVA` mejor como **condición calculada** (sin actividad N días), no estado |
| Revocación efectiva | **Sí en la sucursal**; central → sucursal con latencia | Ver §6. No se puede prometer inmediatez con la sucursal caída |
| Validación local con sucursal desconectada | **Sí** | La sucursal ya es la autoridad (ADR-016 punto 5) |
| Auditoría | Parcial | Falta historial consultable por PC |
| Migración gradual | Viable | Los dos mecanismos conviven; basta un campo «método de identidad» |
| CA central común | **No existe** | Ver §5 |

## 4. Persistencia por plataforma (lo que debe comprobarse primero)

### 4.1 Windows

- **Certificado + llave CNG no exportable**: el script (`activar-pc.ps1`) crea la llave (proveedor de software o
  *Microsoft Platform Crypto Provider* si hay TPM), envía solo la solicitud (CSR) y el código; la sucursal firma un
  certificado `clientAuth`. La llave nunca sale del equipo.
- **Almacén del usuario, no del equipo**: Chrome/Edge solo ven `CurrentUser\My` [fuente arriba]. Un certificado en
  `LocalMachine\My` sirve a servicios, no a estos navegadores. Consecuencia: **cada cuenta de Windows necesita su propio
  certificado**. Opciones:
  1. **Una credencial por cuenta de Windows, bajo el mismo `terminal_id`** (el administrador autoriza la terminal una vez y
     cada cuenta corre el guion; el servidor liga N credenciales a una terminal con un tope). *Recomendada.*
  2. Importar el mismo PFX en cada cuenta: exige llave exportable. **Rechazada.**
  3. **Agente local** (servicio de Windows con llave de máquina que firma desafíos y atiende a la página por localhost): sirve
     a todos los navegadores y cuentas, pero añade un programa residente, un puerto local que cualquier proceso puede
     intentar usar (hay que atarlo al origen) y permisos de red local del navegador [sin verificar]. Solo si el negocio
     exige de verdad varias cuentas por equipo.
- **Navegadores**: Edge/Chrome sí. Firefox usa su almacén; desde la versión 75 puede leer el del sistema con
  `security.osclientcerts.autoload` [fuente: <https://blog.mozilla.org/security/2020/04/14/expanding-client-certificates-in-firefox-75/>]
  [sin verificar el valor por omisión ni con llaves del TPM].
- **TPM**: recomendable, **no obligatorio** (muchas cajas viejas no lo tienen). Sin TPM la llave queda protegida por DPAPI del
  usuario (no exportable), con riesgo residual de copia del perfil. Registrar en la terminal el «método de protección»
  (`tpm` o `software`) y permitir exigir `tpm` por política.
- **Kestrel**: `ClientCertificateMode.AllowCertificate` pide el certificado en el saludo TLS (TLS 1.3 no admite pedirlo
  después en HTTP/2). Una PC sin certificado entra igual y el servidor decide. El navegador **recuerda** la ausencia: tras
  enrolar hay que reiniciar el navegador o limpiar el estado SSL [sin verificar en la práctica].
- **Reinstalar Windows o cambiar de equipo**: código nuevo y terminal nueva (no se puede recuperar una llave no exportable).
  Eso es una propiedad, no un defecto.

### 4.2 Android

- Se instala un certificado de usuario en el *KeyChain* del sistema (Ajustes; exige bloqueo de pantalla; Android avisa
  «red supervisada»). Chrome y otros navegadores Chromium lo ofrecen en un **selector** por app; el sistema pide autorizar
  cada navegador la primera vez [fuente: <https://issues.chromium.org/issues/41149968>].
- **Cambiar de navegador**: sirve a los que usen el KeyChain (Chrome, Edge, Samsung Internet [sin verificar]); **Firefox
  Android: sin evidencia**. Borrar datos del navegador **no** borra el certificado.
- **Auto-selección sin selector**: solo con MDM o aprovisionamiento de Chrome. Sin eso, un toque de selección por sesión.
- El archivo `.p12` viaja al teléfono (la llave nace en el servidor, no en el equipo): es la única parte en que la llave
  se transporta. Mitigación: un solo uso, vida corta, cifrado con el código, y se borra. Con MDM/SCEP la llave nace en
  el teléfono.

### 4.3 iPhone y iPad

- Se instala con un **perfil** (`.mobileconfig`) con el certificado de cliente y la autoridad de la sucursal; hay que
  **confiar manualmente** en la autoridad (Ajustes → General → Información → Ajustes de confianza) [fuente:
  <https://support.apple.com/guide/deployment/depb5eff8914>].
- **Safari** usa las identidades del llavero: sirve entre pestañas y perfiles de Safari y sobrevive a borrar datos del
  sitio. **Chrome y Firefox para iOS**: usan WKWebView, que históricamente solo atendía el desafío si la app lo programa
  [fuente: <https://developer.apple.com/forums/thread/696591>]; **asumir que no** hasta probar.
- **PWA de la pantalla de inicio**: hay informes de que pide el certificado en cada apertura o falla; **sin
  verificar en iOS actuales**. Es el caso más importante porque el uso de mostrador en tableta suele ser la PWA.
- Sin certificado, la alternativa ya recomendada (opción C): PWA con almacenamiento persistente; la exención del límite
  de 7 días aplica a las apps de la pantalla de inicio [fuente: <https://progressivewebapps.com/platforms/ios-safari/>]
  y `persist()` se concede por heurística. **No cambia de navegador.**

### 4.4 Matriz de compatibilidad (a llenar con las pruebas del §9)

| Sistema | Navegador | Otro navegador | Borrar datos | Otra cuenta | Otra dirección | Estado |
|---|---|---|---|---|---|---|
| Windows 11 | Edge | Chrome | sí sirve | **no** (por cuenta) | sí | esperado |
| Windows 11 | Firefox | — | sí sirve | no | sí | sin verificar |
| Android 13–15 | Chrome | Edge/Samsung | sí sirve | n/a | sí | esperado parcial |
| Android | Firefox | — | — | — | — | sin evidencia |
| iOS/iPadOS 17–18 | Safari | otra pestaña/perfil | sí sirve | n/a | sí | sin verificar |
| iOS/iPadOS | PWA inicio | Safari | — | n/a | — | **riesgo alto** |
| iOS/iPadOS | Chrome/Firefox | — | — | n/a | — | probablemente no |

## 5. Arquitectura recomendada

**Por fases y por plataforma, conservando lo que ya funciona.**

1. **Se queda:** código de 8 dígitos, desafío de un solo uso, sucursal como autoridad, órdenes del central, estados.
2. **Se agrega (Windows):** certificado de cliente por cuenta de Windows emitido por la **autoridad de la sucursal** (la
   que ya crea el instalador), validación mTLS en la sucursal y, en cada petición, comparación de la huella con
   `syn_dispositivo`/`syn_credencial`. La firma ECDSA de WebCrypto se conserva como método alterno (migración, móviles).
3. **Modelo de datos (propuesta):** `syn_dispositivo` sigue siendo la terminal (`terminal_id`); nueva tabla de **credenciales**
   (huella, serie, método `webcrypto|cert-windows|cert-movil`, protección `tpm|software`, vence, estado). Revocar una
   credencial no revoca la terminal; revocar la terminal revoca todas. Así *reautorizar* tras revocación es una credencial
   nueva y el historial se conserva sin romper «la revocación es definitiva».
4. **Móviles:** opción C (PWA instalada + almacenamiento persistente) como base; certificado solo si la prueba del §9 demuestra
   que Safari/Chrome lo sostienen y el negocio acepta la fricción.
5. **CA:** mantener **una CA por sucursal** (puede emitir sin internet). La CA central común solo hace falta para **reasignar
   entre sucursales** sin reenrolar; se pospone. Si llega, es una raíz de empresa con intermedias por sucursal. **La llave de
   la CA es un secreto de primer nivel**: debe respaldarse junto con la base y nunca viajar al central (criterio de DEC-276).
6. **Servicio de Windows: no.** Se descarta salvo que se exijan varias cuentas por equipo con una sola autorización.
7. **Dominios:** el certificado de cliente no depende del nombre; lo que sí depende es que el servidor sea confiable por
   cada dirección (SAN del certificado del servidor, ya cubierto por `--direccion`). Una IP nueva exige regenerar el
   certificado del servidor, no el del cliente.

Flujo recomendado de alta en Windows: administrador genera código (ya existe) → persona corre `activar-pc.ps1` con el código →
llave CNG no exportable → CSR → la sucursal valida el código, firma, registra huella → el script instala el certificado en
`CurrentUser\My` y la política de auto-selección de Edge/Chrome → entrada normal.

## 6. Operación sin conexión y revocación

- Sucursal sola: valida contra su BD, sin depender del central. **Ya es así [código]**.
- Revocar **en la sucursal** (portal local) es efectivo en la petición siguiente. Revocar **desde el central** es una orden
  (202) que la sucursal ejecuta cuando llama; vence si no llega. **Con la sucursal desconectada no hay garantía de
  inmediatez**: es un riesgo aceptado, ya declarado en SPEC-SYN-003 l.212.
- Falta decidir (Ortega): tiempo máximo de orden vigente y si, tras N horas sin hablar con el central, la sucursal limita
  operaciones sensibles. No se inventan cifras.
- Relojes: los certificados validan fechas; una sucursal con reloj roto rechazaría todo. Control: tolerancia y alarma de
  desfase en el latido.

## 7. Amenazas (resumen)

| Amenaza | Control | Residual |
|---|---|---|
| Robo/copia de la llave | No exportable; TPM cuando exista | Sin TPM, malware con la sesión del usuario puede *usar* la llave |
| Código adivinado o filtrado | 8 dígitos, 15 min, un uso, límites y candado (hoy) | Código entregado a la persona equivocada |
| PC revocada sigue operando | Estado por petición en la sucursal | Latencia desde el central; sucursal desconectada |
| Cuenta de Windows ajena | Certificado por cuenta | Quien use la sesión de otra persona hereda su certificado |
| Reasignación fraudulenta | Permiso, motivo, segundo factor, historial; sin ventas abiertas | — |
| Compromiso de la CA de sucursal | Llave de CA respaldada y protegida; nameConstraints; revocar todo y reemitir | Alto: es el punto único |
| `.p12` interceptado (móvil) | Un uso, vida corta, cifrado | Ventana corta de exposición |
| Datos sensibles en logs/pantalla | Solo huella y serie; nunca llave | — |

## 8. Prototipo: qué se toma y cómo

El HTML es una demostración visual sin API. **Se aprovecha el flujo, no el aspecto.**

| Se toma (con los componentes y tokens del Design System) | No se toma |
|---|---|
| Tarjetas de totales (activas, pendientes, suspendidas, revocadas) | Barra lateral oscura propia y marca «CENTRAL» (el portal ya tiene su marco) |
| Filtros: búsqueda, sucursal, tipo, estado + «Limpiar» | Colores y fuente propios (`#315eea`, `#111b31`, Inter), sombras y radios de 16 px |
| Tabla + detalle con identificador, método de identidad, huella, última actividad | Textos «Entorno de demostración» y datos de ejemplo |
| Acciones por estado: suspender, reactivar, revocar, reasignar, historial | Estado `INACTIVA` como valor guardado (será un filtro calculado) |
| Línea de tiempo del historial | Alta con estado `PENDIENTE` creada en el central (ver abajo) |
| Diálogo del código con vigencia (cuenta atrás) | Botón «Renovar credencial» hasta que exista el mecanismo |

Tokens del proyecto (`diseno-interfaz.md` §3.1) en lugar de los del prototipo: fondo `--bg #F4F5F7`, paneles `--surface #FFFFFF`,
borde `--border #E2E5EA`, texto `--text #111418`, acción `--primary #1F4FD1`, éxito `--ok #13703A`/`--ok-soft`, aviso
`--warn #8F4C00`/`--warn-soft`, peligro `--danger #B42318`/`--danger-soft`, foco `--focus`, con modo oscuro, teclado completo y
foco visible. La pantalla vive en el portal Angular junto a «PCs y órdenes» (IT-678); no es una página aparte.

**Conflicto de fondo con el prototipo:** el prototipo crea la terminal y muestra el código **en el central**. En el código la PC
y su código viven **en la BD de la sucursal**; el central solo manda órdenes asíncronas (202). Generar un código desde el
central implicaría una orden nueva `generarCodigoPc` y esperar a que la sucursal llame; con la sucursal caída no hay código. Opciones:
(a) el alta sigue en la sucursal y el central solo ve y ordena (recomendada); (b) orden nueva con espera visible.

## 9. Plan de pruebas técnicas de persistencia (Fase 0, antes de diseñar nada más)

Un laboratorio **separado del repositorio y de datos reales**: una CA de prueba, un servidor de prueba con Kestrel en modo
`AllowCertificate` y una página que muestre «huella presentada». **Requiere autorización de Ortega** para ejecutarse (la
propuesta prohíbe generar certificados reales sin ella; estos son de laboratorio).

Casos por equipo (resultado: pasa/falla/parcial y evidencia):
1. Entrar, cerrar el navegador, abrirlo. 2. Borrar cookies, caché y datos del sitio. 3. Otro navegador. 4. Otro perfil.
5. Otra dirección (nombre, IP, otro nombre). 6. Reiniciar el equipo. 7. Windows: **otra cuenta del mismo equipo**.
8. Windows: con y sin TPM. 9. iOS: 7 días sin usar y tras reiniciar. 10. PWA instalada: abrirla, cerrarla, reiniciar.
11. Revocar y comprobar el rechazo. 12. Reemplazar el navegador por una versión nueva.

Equipos mínimos: 1 PC Windows 11 con TPM y 1 sin TPM, con 2 cuentas, Edge/Chrome/Firefox; 1 Android 13+ (Chrome, Edge,
Samsung Internet, Firefox); 1 iPhone y 1 iPad con iOS/iPadOS 17 o 18 (Safari, PWA de inicio, Chrome, Firefox). **Duración
estimada: 3 a 5 días con los equipos a la mano.** Criterio de salida: matriz del §4.4 llena.

## 10. Riesgos principales

| Riesgo | Prob. | Impacto | Respuesta |
|---|---|---|---|
| iOS no sostiene el certificado en la PWA | Alta | Alto | Mantener opción C en iOS |
| Varias cuentas de Windows por equipo son comunes | Media | Alto | Credencial por cuenta; agente local solo si es indispensable |
| Selector de certificado cada sesión en Android | Alta | Medio | Aceptarlo o MDM |
| Pérdida de la llave de la CA de sucursal | Baja | Muy alto | Respaldo junto con la base; reenrolar |
| Navegador «recuerda» que no había certificado | Media | Bajo | Instrucción de reinicio en el guion |
| Alcance: mezclar CA central, reasignación entre sucursales y renovación en una sola entrega | Alta | Alto | Fases |

## 11. Decisiones que debe tomar Ortega

1. **Alcance multi-cuenta de Windows:** ¿basta «una vez por cuenta de Windows» (recomendado) o se exige «una vez por equipo» (agente local)?
2. **Móviles:** ¿se acepta la opción C (sin cambio de navegador) como base y el certificado solo si la Fase 0 lo demuestra?
3. **TPM:** ¿recomendado y no obligatorio? ¿Exigirlo por política en algunas cajas?
4. **Dónde nace el alta:** ¿en la sucursal (recomendado) o también desde el central con espera?
5. **CA central común y reasignación entre sucursales:** ¿se pospone a una fase posterior?
6. **Tiempo máximo de orden vigente / desconexión** (dato de negocio, no se inventa).
7. **Autorizar el laboratorio de la Fase 0** (equipos y 3 a 5 días).
8. De la lista de la propuesta anterior: autorizar nueva PC, reasignar caja, historial de accesos y reactivar desde el portal
   (`portal-administracion-de-pcs.md`): ¿entran en esta línea de trabajo?

## 12. Cambios propuestos a la especificación (resumen; texto completo tras la Fase 0)

- **ADR nuevo (ADR-017, enmienda parcial de ADR-016):** identidad por certificado de cliente en Windows, tabla de credenciales,
  método de protección, CA por sucursal. ADR-016 se conserva para móviles y migración.
- **SPEC-SYN-001:** §5 contratos (credenciales, método de identidad, estado por huella), §7 (activación con CSR), §8 (qué
  sobrevive y qué no, por plataforma), nuevos CP para AUT-001 a AUT-020 recortados a la matriz soportada; AUT-010 pasa a
  «una vez por cuenta de Windows».
- **SPEC-SYN-003:** reactivar, reasignar, historial, orden de generar código (si Ortega la elige), indicadores.
- **Criterios:** AUT-006/007/008/009 se verifican por plataforma con la matriz; AUT-012 solo con navegadores listados.

## 13. Plan y estimación (solo orientativa, sin iniciar)

| Fase | Contenido | Estimación |
|---|---|---|
| 0 | Laboratorio de persistencia (§9) y decisiones (§11) | 3–5 días |
| 1 | Especificación + ADR-017 (coordinador/Opus) y aprobación | 2–3 días |
| 2 | Servidor: CA con clientAuth, mTLS opcional, credenciales, migración, pruebas, mutaciones | 6–9 días |
| 3 | Guion Windows (`activar-pc.ps1`), política de navegadores, instalador siguiente versión | 4–6 días |
| 4 | Portal: reactivar, historial, indicadores, reasignar (con POS), estados | 5–7 días |
| 5 | Móviles según Fase 0 (opción C: 4–6 días; certificado: 5–7 días más) | 4–7 días |
| 6 | CA de empresa y reasignación entre sucursales | pospuesta |

Dependencias: instalador (siguiente versión), POS para reasignar caja, aprobación de ADR/SPEC. Complejidad alta (seguridad,
varias plataformas, migración). Fase 2 y 3 son seriales; la 4 puede ir en paralelo con la 3.

## 14. Preguntas abiertas

1. ¿Cuántas cuentas de Windows usa una caja típica del cliente de validación?
2. ¿Los teléfonos y tabletas operan ventas o solo consultan? Cambia cuánta fricción es aceptable.
3. ¿Quién instala el certificado en un móvil: el gerente o soporte? ¿Habrá MDM?
4. ¿La CA de sucursal conserva hoy su llave privada en el servidor? **Sin verificar**: `comun.ps1` genera la CA, pero no
   se comprobó si la llave se descarta tras emitir el certificado del servidor; de ello depende que la sucursal pueda emitir
   certificados de cliente sin internet.
5. ¿La `nameConstraints` crítica de la CA admite emitir certificados de cliente sin nombre de servidor? **Sin verificar**.
6. ¿Una IP que cambia (DHCP) forma parte del uso real? Afecta al certificado del servidor, no al del cliente.

## 15. Fuentes

- Chrome Enterprise, AutoSelectCertificateForUrls: <https://chromeenterprise.google/policies/auto-select-certificate-for-urls/>
- Chromium, selector de certificado en cada visita: <https://issues.chromium.org/issues/41149968>
- jpassing, ¿usuario o dispositivo?: <https://jpassing.com/2021/09/27/do-browsers-use-client-certificates-to-authenticate-the-user-the-device-or-both/>
- Mozilla, certificados de cliente en Firefox 75: <https://blog.mozilla.org/security/2020/04/14/expanding-client-certificates-in-firefox-75/>
- Apple, certificados en dispositivos: <https://support.apple.com/guide/deployment/depb5eff8914>
- Apple Developer Forums, WKWebView y certificados de cliente: <https://developer.apple.com/forums/thread/696591>
- PWA en iOS: <https://progressivewebapps.com/platforms/ios-safari/>

Las fuentes de terceros son orientativas y varias son antiguas: **nada de lo marcado «sin verificar» debe darse por cierto** hasta la
Fase 0.
