# Propuesta consolidada: autorización persistente de terminales REFAX

**Fecha:** 15 de diciembre de 2026  
**Estado:** Propuesta para evaluación técnica y funcional por Claude  
**Decisión de desarrollo:** NO AUTORIZADA  
**Responsable de aprobar cambios:** Ortega

---

## 1. Propósito del documento

Este documento reúne la propuesta de evolución del mecanismo de autorización de dispositivos de REFAX. Su objetivo es que Claude realice una **evaluación técnica, funcional, de seguridad, viabilidad y esfuerzo**, identifique riesgos y vacíos, y recomiende ajustes antes de que se autorice cualquier implementación.

Este documento **no constituye una autorización para programar**. Claude debe evaluar y devolver observaciones, preguntas, dependencias y una propuesta de especificación revisada. No debe modificar código, base de datos, instalador, configuración ni documentos normativos del proyecto como si las decisiones ya estuvieran aprobadas.

## 2. Objetivo funcional

Conseguir que cada equipo físico se registre y autorice una sola vez, y que su identidad autorizada no dependa del navegador, del perfil del navegador, de los datos locales del navegador ni de la dirección utilizada para acceder al servidor.

Una vez autorizado, el dispositivo deberá poder acceder al sistema conforme a su asignación y permisos, incluso cuando:

- Se cierre y vuelva a abrir el navegador.
- Se borren cookies, caché y almacenamiento del navegador.
- Se utilice otro navegador compatible.
- Se utilice otro perfil de navegador.
- Se acceda mediante otra dirección o nombre de dominio que apunte al mismo servidor.
- En una computadora Windows, se utilice otra cuenta de usuario del mismo equipo, sujeto a la viabilidad técnica que debe comprobarse.

La autorización debe identificar al **dispositivo físico**, no a una persona, cuenta de usuario, navegador, dirección IP, MAC o hostname.

## 3. Principios de diseño propuestos

1. **Identidad criptográfica persistente:** la terminal debe contar con una credencial criptográfica propia.
2. **Independencia del navegador:** el navegador no debe ser el almacén principal de la identidad de la terminal.
3. **Autorización por dispositivo:** una autorización corresponde al equipo y no a una cuenta individual.
4. **Administración centralizada:** la administración de altas, suspensiones, revocaciones y reasignaciones se realiza desde el módulo central.
5. **Validación local en sucursal:** la sucursal debe poder validar localmente las credenciales autorizadas, de acuerdo con una política de sincronización y operación desconectada que aún debe definirse.
6. **Trazabilidad:** las operaciones administrativas y los cambios de estado deben quedar registrados.
7. **Migración gradual:** los dispositivos existentes no deben perder acceso de forma masiva por introducir el nuevo mecanismo.
8. **Separación entre identidad y asignación:** la identidad criptográfica de la terminal debe ser independiente de la empresa, sucursal o caja a la que esté asignada.
9. **Revocación efectiva:** una terminal revocada no debe poder seguir iniciando sesiones ni ejecutar nuevas operaciones protegidas una vez que la revocación sea conocida por el punto de validación.
10. **No depender de identificadores débiles:** IP, MAC, hostname, user-agent, cookies o identificadores generados únicamente en el navegador no son suficientes como identidad de seguridad.

## 4. Decisiones preliminares indicadas por el responsable

Las siguientes son las decisiones tecnológicas y funcionales preliminares comunicadas por Ortega. Deben ser evaluadas por Claude; no deben interpretarse como autorización para implementar.

| Tema | Decisión preliminar |
|---|---|
| Identidad de computadoras | Certificado de Windows mediante CNG/TPM. |
| Identidad de dispositivos móviles | Certificado respaldado por el sistema operativo. |
| Alcance de la autorización | Todo el dispositivo; debe aplicar a todas las cuentas de usuario del equipo. |
| Administración | La administración se realiza centralmente y la sucursal valida localmente. |
| Instalador | La integración se contempla para la siguiente versión del instalador. |

### 4.1 Puntos que requieren comprobación

Claude debe comprobar expresamente:

- Si la identidad Windows basada en CNG/TPM puede utilizarse de manera segura y práctica desde la aplicación y los navegadores previstos.
- Cómo se garantiza el acceso a la credencial desde distintas cuentas de Windows sin exponer la clave privada ni conceder permisos excesivos.
- Si TPM será obligatorio o si se requiere una alternativa para equipos que no dispongan de TPM compatible.
- Qué mecanismos de certificados del sistema operativo son viables en Android, iOS y iPadOS.
- Si los navegadores móviles previstos permiten utilizar esos certificados en el flujo real de autenticación de la aplicación web/PWA.
- Si la solución móvil funciona al cambiar de navegador, reinstalar la PWA o borrar los datos del navegador.
- Qué componente obtiene, instala, protege, renueva y utiliza cada certificado.
- Cómo se valida la identidad cuando el dispositivo no tiene conectividad con el servidor central.

No debe asumirse compatibilidad universal entre navegadores o sistemas operativos. Debe proponerse una matriz de compatibilidad y un plan de pruebas en dispositivos reales.

## 5. Identidad de la terminal

### 5.1 Identificador lógico

Cada dispositivo tendrá un identificador interno estable denominado `terminal_id`.

El `terminal_id`:

- Se genera durante el registro inicial.
- No debe depender de IP, MAC, hostname, navegador o usuario.
- Se conserva durante la vida útil lógica de la terminal.
- Se mantiene al reasignar la terminal a otra empresa, sucursal o caja, salvo que la evaluación justifique una excepción documentada.
- Se relaciona con la credencial criptográfica vigente y con el historial de credenciales anteriores.

### 5.2 Credencial criptográfica

La terminal tendrá una credencial criptográfica cuya clave privada deberá permanecer protegida por el mecanismo seguro disponible en el sistema operativo o hardware.

La propuesta contempla:

- Windows: certificado con clave protegida mediante CNG y, cuando esté disponible y resulte viable, TPM.
- Móviles: certificado respaldado y protegido por el sistema operativo.

Claude debe proponer la arquitectura concreta para emisión, instalación, almacenamiento, uso, renovación y revocación. Debe indicar qué componentes se requieren en servidor, cliente, instalador y dispositivos móviles.

**No se considera aceptable** sustituir esta identidad por un token guardado únicamente en localStorage, IndexedDB, cookies o almacenamiento ordinario de la PWA.

## 6. Flujo propuesto de alta y autorización

El siguiente flujo es una propuesta que debe revisarse y completarse técnicamente.

### 6.1 Alta administrativa

1. Un administrador central inicia el alta de una terminal.
2. Captura o selecciona la empresa, sucursal y, cuando aplique, caja o punto de atención.
3. Indica el tipo de dispositivo y registra una descripción que permita reconocer físicamente el equipo.
4. El sistema crea el registro de terminal con estado `PENDIENTE`.
5. El sistema genera un código temporal de activación de un solo uso.
6. El código se muestra al administrador para entregarlo a la persona que está realizando el registro físico del equipo.

### 6.2 Código temporal

La propuesta actual considera:

- Código numérico de 8 dígitos.
- Un solo uso.
- Vigencia de 15 minutos.
- Asociado a una solicitud de alta concreta.
- Invalidación después de una activación exitosa.
- Registro de intentos y eventos relevantes.

Claude debe evaluar si la longitud y vigencia son adecuadas, así como definir controles contra fuerza bruta, enumeración, reutilización, filtración y solicitudes repetidas. Debe especificar límites de intentos, bloqueos, generación criptográficamente segura, almacenamiento seguro del código y auditoría.

Estos valores son parámetros propuestos, no decisiones aprobadas.

### 6.3 Registro desde el dispositivo

1. El usuario abre REFAX en el dispositivo que se desea autorizar.
2. El sistema solicita el código temporal.
3. El dispositivo demuestra que posee o puede generar una identidad criptográfica protegida.
4. El servidor valida el código y la solicitud de alta.
5. Se emite o vincula la credencial del dispositivo.
6. Se relaciona la credencial con el `terminal_id`.
7. La terminal pasa a estado `ACTIVA` cuando se completan las validaciones necesarias.
8. Se registra el evento de activación y los datos técnicos pertinentes.

Claude debe detallar el protocolo real de enrolamiento. No debe limitarse a describir una pantalla o a guardar un identificador local.

## 7. Validación de acceso

En cada acceso protegido, el sistema debe comprobar como mínimo:

- Que la terminal está registrada.
- Que su estado permite operar.
- Que presenta una credencial válida y vigente.
- Que la credencial corresponde al `terminal_id` registrado.
- Que la terminal conserva una asignación válida.
- Que la credencial no está revocada.
- Que la política local de validación y sincronización permite aceptar la operación.

La sucursal debe validar localmente, pero la autoridad administrativa de altas y cambios es central. Claude debe definir cómo se distribuyen y actualizan las listas, certificados, estados y eventos de revocación.

La solución debe contemplar que el usuario acceda mediante distintas direcciones del mismo servidor sin que eso genere una terminal diferente o invalide su identidad, siempre que se cumplan las condiciones de confianza y configuración de dominios/certificados.

## 8. Estados de la terminal

Se proponen los siguientes estados:

| Estado | Significado propuesto |
|---|---|
| `PENDIENTE` | Registro creado, pero la terminal todavía no ha completado la activación. |
| `ACTIVA` | Terminal autorizada y habilitada para operar conforme a su asignación. |
| `SUSPENDIDA` | Terminal temporalmente bloqueada; puede reactivarse mediante una acción autorizada. |
| `REVOCADA` | Autorización invalidada de forma definitiva para esa credencial o registro, conforme a la política que se defina. |
| `INACTIVA` | Terminal sin actividad o retirada de operación, sin que necesariamente se haya revocado su identidad. |

Claude debe revisar si estos estados son suficientes, si `INACTIVA` debe ser un estado operativo o una condición calculada, y cuáles son las transiciones permitidas. Debe evitar estados ambiguos o transiciones que permitan eludir una revocación.

## 9. Operaciones administrativas

Se contemplan las siguientes operaciones desde la administración central:

- Registrar terminal.
- Generar o regenerar código de activación.
- Consultar detalle de terminal.
- Consultar historial de actividad y cambios.
- Suspender.
- Reactivar.
- Revocar.
- Reautorizar, cuando la política lo permita.
- Reasignar a otra empresa, sucursal o caja.
- Renovar credencial.
- Consultar estado de sincronización con la sucursal.

Cada operación debe validar permisos, solicitar confirmación cuando corresponda y registrar actor, fecha, motivo, estado anterior, estado nuevo y resultado.

### 9.1 Suspensión

La suspensión debe bloquear el uso de la terminal sin eliminar su registro ni su historial. Debe existir un procedimiento controlado para reactivarla.

Claude debe especificar cómo se propaga una suspensión a las sucursales y qué ocurre si alguna está desconectada.

### 9.2 Revocación

La revocación debe invalidar la credencial correspondiente. La propuesta contempla:

- Impedir nuevas autenticaciones con esa credencial.
- Cerrar o invalidar sesiones asociadas, en la medida en que el sistema pueda hacerlas efectivas.
- Bloquear nuevas solicitudes protegidas cuando el punto de validación ya conozca la revocación.
- Impedir la reutilización de la credencial.
- Registrar quién revocó, cuándo y por qué.

**Restricción importante:** en una sucursal desconectada no es posible garantizar que una revocación central sea conocida instantáneamente. Claude debe proponer una política explícita de operación offline, incluyendo tiempos máximos de desactualización, riesgos aceptados y comportamiento ante expiración de la información local.

### 9.3 Reasignación

La identidad de la terminal debe permanecer separada de su asignación organizacional.

Flujo propuesto:

1. Un administrador autorizado solicita la reasignación.
2. El sistema comprueba si existen ventas, turnos, cajas abiertas, operaciones pendientes o procesos que impidan el cambio.
3. La terminal se suspende temporalmente o se bloquea para evitar operaciones durante la transición.
4. Se actualiza la empresa, sucursal y caja/punto de atención de destino.
5. La nueva asignación se sincroniza con el destino.
6. Se valida que el destino reconozca la terminal y su credencial.
7. Se reactiva la terminal.
8. Se conserva el mismo `terminal_id` y se registra el historial completo.

Claude debe definir qué ocurre si falla la sincronización, si la sucursal de origen está desconectada o si la nueva sucursal no reconoce la autoridad certificadora. Debe evaluar si una autoridad certificadora central común permite evitar la emisión de un certificado nuevo por cada cambio de sucursal.

### 9.4 Renovación de credenciales

Se ha planteado una vigencia tentativa de dos años para los certificados, todavía no aprobada.

La renovación deseada debe:

- Mantener el mismo `terminal_id`.
- No requerir un nuevo código de activación para una terminal que continúa autorizada.
- Generar una nueva credencial y retirar la anterior de acuerdo con un proceso seguro.
- Evitar dejar la terminal bloqueada si la renovación falla a mitad del proceso.
- Registrar la renovación y conservar trazabilidad.

Claude debe recomendar vigencia, anticipación, renovación automática, convivencia temporal de credenciales y tratamiento de equipos que permanezcan desconectados.

## 10. Administración central y validación local

La arquitectura funcional propuesta separa responsabilidades:

**Administración central**
- Crea y administra terminales.
- Emite o coordina las solicitudes de enrolamiento.
- Administra asignaciones.
- Suspende, reactiva y revoca.
- Gestiona políticas de credenciales.
- Mantiene el historial administrativo y la fuente de verdad.

**Sucursal**
- Valida localmente las credenciales y el estado conocido de la terminal.
- Aplica la política de operación local.
- Recibe actualizaciones de asignación, estado y revocación.
- Registra eventos locales que deban sincronizarse.

Claude debe diseñar el mecanismo de sincronización, incluyendo:
- Fuente de verdad y resolución de conflictos.
- Frecuencia y disparadores de sincronización.
- Confirmación de recepción y aplicación.
- Reintentos e idempotencia.
- Integridad y autenticidad de los mensajes.
- Manejo de relojes desfasados.
- Política de desconexión.
- Qué operaciones se permiten o bloquean sin conexión.
- Cómo se detecta y corrige una sucursal desactualizada.

No debe afirmarse que la revocación central es inmediata en una sucursal desconectada.

## 11. Integración con el instalador

La integración se contempla para la siguiente versión del instalador.

Claude debe evaluar qué responsabilidades corresponden al instalador y cuáles al servicio o aplicación de REFAX. Debe precisar:

- Qué componentes se instalan en Windows.
- Si se requiere un servicio de Windows o si puede evitarse.
- Cómo se crea o importa la clave y el certificado.
- Cómo se configura el almacén y los permisos de la credencial.
- Cómo se garantiza el uso desde todas las cuentas de Windows.
- Cómo se actualizan y desinstalan componentes sin perder o exponer la identidad.
- Cómo se recupera una instalación dañada.
- Cómo se evita que una reinstalación cree accidentalmente una terminal nueva.
- Qué ocurre cuando se reemplaza físicamente el equipo.

No se debe dar por decidido que será necesario instalar un servicio permanente. Esa alternativa debe justificarse frente a otras opciones técnicamente viables.

## 12. Migración de terminales existentes

La incorporación del mecanismo debe ser gradual.

- Las terminales existentes deben continuar utilizando el mecanismo vigente hasta que sean migradas.
- Debe identificarse claramente qué mecanismo de autorización utiliza cada terminal.
- La migración debe realizarse por terminal, con trazabilidad.
- No se debe invalidar de manera masiva el acceso de los equipos actuales.
- Debe existir un procedimiento de reversión o recuperación ante fallas de enrolamiento.
- La migración no debe duplicar terminales ni perder su historial o asignación.

Claude debe revisar el mecanismo actual del proyecto antes de proponer cambios y documentar las diferencias entre el comportamiento existente y el objetivo propuesto. No debe inventar cómo funciona actualmente el código.

## 13. Interfaz de administración central

Se contempla una pantalla de administración de terminales con las siguientes capacidades:

### 13.1 Listado y filtros

- Búsqueda por identificador, nombre o descripción de terminal.
- Filtro por empresa.
- Filtro por sucursal.
- Filtro por tipo de dispositivo.
- Filtro por estado.
- Indicadores generales: total, activas, pendientes/suspendidas y revocadas.
- Acceso al detalle de cada terminal.

### 13.2 Detalle de terminal

Mostrar, según disponibilidad y pertinencia:

- `terminal_id`.
- Nombre o descripción.
- Empresa, sucursal y caja/punto de atención.
- Tipo de dispositivo.
- Sistema operativo y versión.
- Método de identidad.
- Identificador de credencial o huella pública; nunca la clave privada.
- Estado.
- Fecha de registro y activación.
- Última actividad.
- Última sincronización conocida.
- Versión de REFAX/instalador.
- Historial de eventos y cambios.

### 13.3 Acciones

- Alta.
- Generación de código temporal.
- Suspensión y reactivación.
- Revocación.
- Reautorización, si se define como operación válida.
- Reasignación.
- Consulta de historial.

Las acciones deben estar sujetas a roles y permisos, confirmaciones y auditoría. Los datos sensibles no deben exponerse en pantalla ni en logs.

**Nota:** existe un prototipo HTML de interfaz para revisión visual y de flujo. Es una demostración local, sin API, base de datos, autoridad certificadora ni certificados reales. Sus acciones y datos son simulados; no constituyen evidencia de que el mecanismo de seguridad ya esté implementado.

## 14. Auditoría e historial

Como mínimo, se deben evaluar eventos para:

- Creación de terminal.
- Generación, expiración, invalidación y uso de código.
- Inicio y resultado de enrolamiento.
- Emisión, renovación y revocación de credencial.
- Activación.
- Suspensión y reactivación.
- Revocación.
- Reasignación.
- Intentos de autenticación fallidos.
- Rechazo por estado o credencial inválida.
- Sincronización y errores de sincronización.
- Cambios administrativos y de configuración.

Cada evento debe incluir los datos necesarios para reconstruir qué ocurrió, quién lo realizó, cuándo, desde dónde y con qué resultado, evitando almacenar secretos o claves privadas.

## 15. Seguridad y amenazas que deben analizarse

Claude debe realizar un análisis de amenazas que incluya, al menos:

- Robo o copia de credenciales.
- Extracción de claves privadas.
- Uso de una terminal revocada.
- Reutilización o adivinación de códigos temporales.
- Suplantación de terminal.
- Ataques de repetición.
- Manipulación del reloj.
- Reasignación fraudulenta.
- Acceso desde otra cuenta de Windows.
- Malware con privilegios locales.
- Pérdida o robo físico del equipo.
- Sucursal desconectada o con información desactualizada.
- Compromiso del servidor central o autoridad certificadora.
- Errores de sincronización y conflictos.
- Reinstalación o sustitución de hardware.
- Exposición de información en logs, interfaz o respaldos.

Debe proponer controles y distinguir qué amenazas se mitigan, cuáles solo se reducen y cuáles permanecen como riesgo residual.

## 16. Criterios de aceptación propuestos

Los siguientes identificadores son una base inicial para que Claude los revise, amplíe y convierta en pruebas verificables. No representan pruebas ejecutadas ni resultados ya garantizados.

| ID | Criterio propuesto |
|---|---|
| AUT-001 | Un administrador puede crear una terminal pendiente con empresa y sucursal asignadas. |
| AUT-002 | El sistema genera un código temporal de un solo uso para una solicitud específica. |
| AUT-003 | El código expira al cumplirse su vigencia y no puede reutilizarse. |
| AUT-004 | Los intentos inválidos están limitados y auditados. |
| AUT-005 | Una terminal completa el enrolamiento y obtiene una identidad criptográfica vinculada a su `terminal_id`. |
| AUT-006 | Una terminal activa puede cerrar y volver a abrir el navegador sin perder su identidad. |
| AUT-007 | Borrar cookies, caché y almacenamiento del navegador no elimina la identidad criptográfica de la terminal. |
| AUT-008 | La misma terminal puede autenticarse desde otro perfil de navegador compatible. |
| AUT-009 | La misma terminal puede autenticarse desde otro navegador compatible, dentro de la matriz soportada. |
| AUT-010 | En Windows, la terminal puede utilizarse desde distintas cuentas de usuario autorizadas del mismo equipo, sin exportar la clave privada. |
| AUT-011 | Cambiar la dirección de acceso dentro de los dominios y configuraciones confiables del mismo servidor no crea una terminal distinta. |
| AUT-012 | En Android, iOS y iPadOS se comprueba el flujo en los navegadores y versiones expresamente soportados. |
| AUT-013 | Una terminal suspendida no puede realizar operaciones protegidas. |
| AUT-014 | Una terminal reactivada puede volver a operar sin crear una identidad nueva. |
| AUT-015 | Una terminal revocada no puede autenticarse con la credencial revocada una vez aplicada la revocación en el punto de validación. |
| AUT-016 | La reasignación conserva el `terminal_id`, registra el historial y actualiza la validación en origen y destino. |
| AUT-017 | La renovación de credencial conserva la identidad lógica y no requiere un nuevo código de alta. |
| AUT-018 | La migración de una terminal existente no duplica su registro ni elimina su acceso antes de completar el proceso. |
| AUT-019 | El comportamiento de una sucursal desconectada respeta la política offline documentada. |
| AUT-020 | Las operaciones administrativas y los eventos de seguridad quedan auditados sin almacenar secretos. |

Claude debe agregar pruebas negativas, de concurrencia, recuperación, rendimiento y seguridad. Debe especificar precondiciones, pasos, resultado esperado y evidencia para cada prueba.

## 17. Decisiones y asuntos pendientes

Los siguientes puntos no deben darse por resueltos:

1. **Compatibilidad móvil:** demostrar que los certificados del sistema operativo pueden utilizarse desde la aplicación web/PWA en los navegadores y versiones requeridos.
2. **Persistencia entre cuentas Windows:** definir y probar el acceso seguro a la credencial desde todas las cuentas del equipo.
3. **TPM:** decidir si será requisito obligatorio o si habrá un mecanismo alternativo.
4. **Autoridad certificadora:** definir si habrá una CA central, jerarquía de CA u otro mecanismo de confianza; analizar impacto en sucursales.
5. **Operación offline:** definir cuánto tiempo puede operar una sucursal con información de autorización desactualizada y qué operaciones se bloquean.
6. **Propagación de revocaciones:** definir garantías reales y límites de tiempo.
7. **Vigencia de certificados:** los dos años son una referencia tentativa, no una decisión aprobada.
8. **Renovación:** definir automatización, anticipación, tolerancia a desconexión y recuperación ante fallas.
9. **Servicio de Windows:** determinar si es necesario, qué privilegios requiere y cómo se mantiene.
10. **Reinstalación y reemplazo:** definir recuperación de identidad y tratamiento de un equipo nuevo.
11. **Dominios y direcciones:** definir cómo se establece la confianza entre diferentes URLs del mismo servidor sin abrir la autenticación a orígenes no confiables.
12. **Estados y transiciones:** validar el modelo de estados, especialmente `INACTIVA`, `REVOCADA` y reautorización.
13. **Asignación y cajas:** definir reglas cuando existan operaciones abiertas o pendientes.
14. **Modelo de datos y APIs:** diseñarlos solo después de validar el flujo y las decisiones arquitectónicas.
15. **Integración con el instalador:** precisar alcance, componentes y estrategia de actualización.

## 18. Alternativas que no deben adoptarse sin justificación

La propuesta busca evitar que la identidad de seguridad dependa exclusivamente de:

- IP.
- Dirección MAC.
- Hostname.
- User-agent.
- Cookies.
- localStorage o IndexedDB.
- Un identificador aleatorio guardado solo en el navegador.
- Un token persistente sin protección criptográfica del sistema operativo.

También se habían considerado alternativas como un servicio permanente instalado y el almacenamiento propio de la PWA. No se consideran decisiones adoptadas. Claude puede reabrir la comparación si demuestra que una alternativa es necesaria, pero debe explicar sus ventajas, riesgos, costo operativo y compatibilidad con los requisitos.

## 19. Instrucciones específicas para Claude

Realiza una evaluación rigurosa de esta propuesta **antes de recomendar su desarrollo**.

### Fase A. Comprensión del proyecto actual

1. Inspecciona el repositorio REFAX y localiza la implementación vigente de autorización de dispositivos, autenticación, sesiones, instalador, APIs, persistencia y sincronización.
2. Identifica los documentos existentes `SPEC-SYN-001` y `ADR-016`, así como sus versiones y decisiones relacionadas.
3. Distingue con precisión el comportamiento que existe en el código de lo que este documento propone.
4. No inventes componentes, tablas, endpoints, servicios, procesos ni comportamientos que no estén en el repositorio.
5. Si no tienes acceso a algún repositorio, archivo o ambiente, indícalo expresamente y no simules haberlo inspeccionado.

### Fase B. Evaluación técnica

1. Evalúa la viabilidad de Windows CNG/TPM y el acceso desde todas las cuentas de usuario.
2. Evalúa por separado Android, iOS y iPadOS.
3. Define una matriz de compatibilidad de sistema operativo, navegador, versión y modalidad de instalación.
4. Compara las alternativas arquitectónicas y recomienda una con argumentos.
5. Diseña el ciclo de vida de certificados y claves.
6. Evalúa la CA, la confianza entre central y sucursales y la operación offline.
7. Realiza un análisis de amenazas y riesgos.
8. Identifica dependencias, componentes nuevos, cambios al instalador y necesidades de infraestructura.
9. Evalúa impacto en el mecanismo actual y una estrategia segura de migración.

### Fase C. Revisión funcional y de especificaciones

1. Revisa los flujos de alta, activación, validación, suspensión, reactivación, revocación, reasignación y renovación.
2. Valida estados y transiciones.
3. Revisa el modelo de datos y las APIs requeridas, pero preséntalos como propuesta si todavía no existen.
4. Amplía y vuelve verificables los criterios AUT-001 a AUT-020.
5. Identifica contradicciones, ambigüedades y requisitos faltantes.
6. Propón los cambios necesarios para `SPEC-SYN-001` y `ADR-016`, indicando claramente qué texto sería nuevo, qué se modifica y por qué.

### Fase D. Entregable de evaluación

Entrega un informe que incluya:

1. Resumen ejecutivo y dictamen de viabilidad.
2. Tabla de requisitos: requisito, estado actual en el código, propuesta, evidencia y observaciones.
3. Arquitectura recomendada y diagrama de componentes/flujo.
4. Comparación de alternativas descartadas o pendientes.
5. Matriz de compatibilidad de plataformas.
6. Análisis de amenazas y mitigaciones.
7. Riesgos técnicos y operativos, con severidad y probabilidad.
8. Decisiones que debe tomar Ortega.
9. Preguntas que requieren respuesta antes de cerrar el diseño.
10. Propuesta de actualización de `SPEC-SYN-001`.
11. Propuesta de actualización de `ADR-016`.
12. Plan de pruebas y criterios de aceptación.
13. Plan de migración gradual.
14. Estimación por fases, dependencias y complejidad, sin iniciar el trabajo.

## 20. Límites de autorización y control de cambios

**No implementar todavía.**

Hasta que Ortega revise y apruebe expresamente la evaluación y las especificaciones:

- No modificar código fuente.
- No crear ni alterar tablas, migraciones o datos.
- No modificar APIs ni contratos.
- No cambiar la configuración de seguridad.
- No generar ni instalar certificados reales.
- No modificar el instalador.
- No desplegar servicios ni componentes.
- No migrar terminales existentes.
- No sustituir el mecanismo actual.
- No marcar `SPEC-SYN-001` ni `ADR-016` como aprobados.
- No convertir las decisiones preliminares en decisiones definitivas.

Puedes preparar propuestas, diagramas, matrices, pseudocódigo y cambios documentales sugeridos en un informe separado, claramente marcados como **PROPUESTA PENDIENTE DE APROBACIÓN**.

La autorización para desarrollar deberá ser una decisión posterior y explícita de Ortega.

## 21. Regla rectora

La meta es que **cada dispositivo se autorice una sola vez y conserve una identidad criptográfica propia durante su vida útil**, independientemente del navegador y de la cuenta de usuario, mientras la administración central controla su estado y asignación y la sucursal valida localmente conforme a una política de sincronización y desconexión definida.

La solución debe ser segura, comprobable, operable y recuperable. No se debe sacrificar la seguridad para aparentar compatibilidad universal ni prometer revocación instantánea cuando una sucursal está desconectada.

---

**Fin del documento.**  
**Estado final: PROPUESTA PARA EVALUACIÓN. DESARROLLO NO AUTORIZADO.**
