# SPEC-INS-001 — Instalador del servidor de sucursal

| | |
|---|---|
| **Aprobación DEC-207 (2026-12-04)** | **Aprobada** §5.1 (D-23, con D-P1 a D-P6). Prevalece sobre las notas «pendiente de aprobación» de esas secciones |
| **Enmiendas DEC-212 (2026-12-04)** | N-01 (§5.1, respaldo antes de migrar), N-02 (§6, permisos de la carpeta raíz en Windows), N-03 (§2 y §4, autoridad con nombres limitados; con ADR-016 §10), N-04 (§2, aviso de vencimiento del instalador) y N-05 (§2, catálogos del SAT en la liberación). Programadas en IT-245 |
| **Enmienda DEC-257 y DEC-258 (2026-12-09)** | Modos de instalación 1/2/3, marcas de la instalación, catálogos SAT en la instalación y la actualización, códigos de salida y herramienta «restablecer a limpia» (§4.1). Cambia §4 (parámetro `--modo`) y la carga del SAT al actualizar. El estado **Aprobada** se conserva |
| **Enmienda DEC-342 (2026-12-29, SC-038)** | `confiar-central` y sucursal en servidor público (`--red publico`). Cambia §2 y §4 a §7. Diseño y fichas: `docs/propuestas/enmienda-spec-ins-002-modos-local-y-publico-2026-12-29.md`. El estado **Aprobada** se conserva |
| Módulo | Transversal (operación) |
| Entrega | E1 |
| Estado | **Aprobada** el 2026-12-01 por el dueño del producto (DEC-111) |
| Depende de | SPEC-CORE-001, SPEC-SYN-001 |
| Decisiones | ADR-003, ADR-014 (D5, «solo verificar»), ADR-016 §10 (HTTPS local); DEC-085 (Windows y Linux); DEC-101; NFR-COM-02 |

## 1. Objetivo

Que una sucursal se instale y se actualice de forma repetible, en Windows o en Linux, sin depender de internet (salvo en modo `publico`, que lo necesita para su certificado y para operar; DEC-342), y que sus PCs de mostrador se conecten por HTTPS para poder activarse con su par de claves.

## 2. Alcance

**Incluye:**
- **Paquete de la versión:** el servidor .NET publicado de forma autocontenida para `win-x64` y para `linux-x64`, la aplicación web compilada y los guiones de migración.
- **Guion de instalación repetible:** PowerShell para Windows y bash para Linux.
- **MySQL 8.4:**
  - instalado por el guion, o uno que ya exista, con su usuario de aplicación;
  - la contraseña se genera al instalar y se guarda protegida (DPAPI en Windows; archivo con permisos 600 en Linux), **nunca en el repositorio**.
- **Servicio del sistema:** servicio de Windows o unidad de systemd.
- **Migraciones:**
  - la instalación aplica las pendientes;
  - en operación normal, el servidor arranca en «solo verificar».
- **Certificado local:**
  - una autoridad propia de la sucursal y un certificado del servidor con su nombre y su IP en la red local;
  - **la autoridad solo admite los nombres de la sucursal (DEC-212, N-03):** lleva una restricción de nombres crítica con los nombres dados en `--direccion`, `localhost`, las IP de los rangos locales (`10.0.0.0/8`, `172.16.0.0/12`, `192.168.0.0/16`, `127.0.0.0/8`, `::1`) y las IP dadas fuera de ellos. La lista se guarda junto a la autoridad. Si una dirección nueva no cabe, el instalador se niega sin cambiar nada; reemplazar la autoridad solo ocurre con `--renovar-autoridad`, y obliga a repetir la confianza en cada PC. Una autoridad creada antes de esta enmienda **no se reemplaza sola**: se conserva y el instalador avisa en cada corrida;
  - **vencimiento (DEC-212, N-04, opción B):** el certificado del servidor dura 730 días y el instalador lo renueva cuando se vuelve a correr en los últimos 30; cada corrida termina mostrando su fecha de vencimiento y la de la autoridad, y el LEEME tiene el procedimiento. El aviso dentro de la aplicación antes del vencimiento es de otra iteración (`docs/borradores/plan-n04-n11.md`). Sin tarea programada de renovación;
  - Kestrel sirve por HTTPS;
  - la aplicación web se sirve desde el mismo servidor (mismo origen).
- **Confianza en las PCs:** un guion por sistema operativo que instala la autoridad local en el almacén de confianza de la PC, y su instructivo.
- **Confianza en el central (`confiar-central`; DEC-342):** guarda en la carpeta de la instalación la autoridad de un central en red local, solo para el enlace, con huella obligatoria y restricción de nombres comprobada. No toca el almacén del sistema. Se conserva al actualizar, respaldar y restaurar.
- **Sucursal en servidor público (`--red publico`; DEC-342):** certificado público renovado solo y servido por el propio servidor, sin proxy. No crea autoridad local ni usa `confiar-pc`. Sin internet, sus PC no venden. La VPN o las IP fijas son prerrequisito del cliente: el instalador no las crea.
- **Comandos del servidor que usa el instalador** (DEC-117):
  - `migrar`: aplica las migraciones pendientes y termina; el servicio arranca siempre en «solo verificar»;
  - `primera-configuracion`: crea la organización, la empresa, la sucursal y el primer administrador, con una contraseña temporal de 48 horas que se muestra solo en pantalla; si ya estaba configurado, no cambia nada.
- **Primera configuración:**
  - el instalador llama a `codigo-primera-pc` y muestra el código;
  - `desbloquear-usuario` queda documentado (DEC-101).
- **Catálogos del SAT en la liberación (DEC-212, N-05, opción A):** el flujo de liberación arma los paquetes sin ellos; agregarlos con `empaquetar.sh --catalogos` es un paso manual escrito en `10-sdd/checklist-liberacion.md` (11.5). Un lugar fijo de donde los tome el flujo queda para cuando haya liberaciones frecuentes.
- **Actualización:** con la misma versión no cambia nada (idempotente). Una versión nueva hace respaldo previo, migra y reinicia el servicio. Si la migración falla, restaura.
  - **Puerto y respaldo (DEC-209, R5):** al actualizar (también al reinstalar sobre una instalación o recuperar una actualización cortada) el puerto HTTPS y las opciones de respaldo que se omitan son los instalados (`configuracion/parametros-instalacion.env`); lo que se dé expresamente los cambia. Si no se pueden leer, el instalador se detiene sin cambiar nada y los pide. Un destino conservado que en ese momento no esté disponible no detiene la actualización: se conserva y se avisa.
  - **Respaldos previos (DEC-209, R6):** al terminar bien una actualización se conservan los 3 últimos respaldos previos; el más reciente nunca se borra. Una actualización fallida no borra ninguno. Los volcados `antes-de-recuperar` y `antes-de-volver-atras` no son respaldos previos y no se borran.
  - **Base actual antes de volver atrás (IT-255, IN-6):** si la actualización falla y se restaura, antes se vuelca la base tal como está (lo capturado con la versión nueva antes de la falla) en `respaldos/…-antes-de-volver-atras.sql.gz` y se informa la ruta; si no se puede volcar, no se restaura y queda la marca de actualización en curso. No cambia cuándo se vuelve atrás.
  - **Volcado fallido y datos conservados (DEC-214, puntos 4 y 5):** si ese volcado falla (al volver atrás o al recuperar una actualización cortada), el servicio queda detenido y sin arranque automático (se quita antes de volcar, de modo que un volcado interrumpido por apagón, reinicio o Ctrl+C tampoco lo deja arrancar solo), y se avisa con el remedio: corregir la causa y repetir el instalador, que vuelve a volcar, restaura la versión anterior y deja el arranque automático. Lo capturado en un volcado conservado no se borra y se recaptura a mano con soporte; no se mezcla automáticamente.
- **Desinstalación:** conserva los datos y el respaldo, salvo que se pida lo contrario de forma explícita. Borrar todo exige que la carpeta tenga las señales de una instalación (`configuracion/parametros-instalacion.env` o `secretos/`); si no, se niega sin tocar nada (IT-255, IN-8).

**No incluye:**
- actualización automática desde el central (V1);
- consola central (V1);
- respaldo incremental o réplica en línea.

### 2.1 Respaldo programado (SC-012, DEC-121)

- **Contenido:** base de datos, archivos adjuntos, configuración y secretos.
- **Frecuencia y conservación:** uno completo al día, a una hora configurable (02:00 por omisión), conservado 14 días. Siempre se conservan al menos los 7 respaldos correctos más recientes, aunque sean más viejos. El nombre lleva el código de la sucursal y la conservación se calcula por sucursal.
- **Destino:** una carpeta configurable en **otra unidad de disco**, en un disco externo o en un recurso de red. El instalador comprueba que no sea el mismo volumen que los datos y, si lo es, se niega.
- **Cifrado** (NFR-PRO-03): con una **clave de recuperación** que la instalación genera y muestra una sola vez. Se guarda fuera del servidor: sin ella, un respaldo no se puede restaurar en otro equipo.
- **Verificación:** al terminar, se comprueba que el respaldo se puede descifrar y que está completo. Solo entonces cuenta como correcto.
- **Registro:** el resultado se informa al servidor con `registrar-respaldo`, que alimenta el semáforo. Si el destino no está disponible, se registra como fallido.
- **Restauración:** un guion por sistema que recupera en un equipo nuevo con el paquete, el respaldo y la clave, y verifica la salud al terminar. Se niega si el paquete es más viejo que el respaldo o si el equipo ya tiene una instalación.

## 3. Requisitos y reglas

NFR-COM-02 (Windows y Linux); ADR-016 §10 (HTTPS local); `04-architecture/arquitectura-local-first.md` §7 (paquete único, guion repetible y certificado local); BR-CORE-001 (organización, empresa y sucursal desde el asistente o el SQL inicial).

## 4. Parámetros del instalador

Parámetros reales, según `refaccionarias-platform/instalador/LEEME.md` (Linux `--…` · Windows `-…`):

| Parámetro | Qué es |
|---|---|
| `--organizacion` · `-Organizacion` | Organización |
| `--razon-social` · `-RazonSocial` | Razón social de la empresa |
| `--identificador-fiscal` · `-IdentificadorFiscal` | Identificador fiscal de la empresa |
| `--sucursal-nombre` · `-SucursalNombre` | Nombre de la sucursal |
| `--sucursal-codigo` · `-SucursalCodigo` | Código corto de la sucursal (ejemplo `S1`) |
| `--zona-horaria` · `-ZonaHoraria` | Zona horaria (ejemplo `America/Mexico_City`) |
| `--precios-con-impuesto si\|no` · `-PreciosConImpuesto si\|no` | Si los precios incluyen impuesto |
| `--admin-nombre-acceso` · `-AdminNombreAcceso`; `--admin-nombre` · `-AdminNombre` | Primer administrador de la empresa |
| `--moneda` | Opcional (ISO 4217). Sin ella rige la que el servidor trae por omisión, pendiente de confirmar con el negocio |
| `--direccion` · `-Direccion` | Nombres y/o IP con que las PCs abren la aplicación, separados por coma (el certificado los lleva todos). En `publico`, un solo dominio público, el único que lleva el certificado (DEC-342) |
| `--puerto` · `-Puerto` | Puerto HTTPS. 443 por omisión |
| `--mysql` · `-Mysql` | `instalar` (por omisión) o `existente` |
| `--carpeta` · `-Carpeta` | `/opt/plataforma` · `C:\Plataforma` |
| `--confirmo-base-con-datos` · `-ConfirmoBaseConDatos` | Confirmación para instalar sobre datos de esta misma sucursal (§5.1) |
| `--renovar-autoridad` · `-RenovarAutoridad` | Crea una autoridad local nueva con los nombres de `--direccion` (DEC-212, N-03); después hay que repetir la confianza en cada PC |
| `--modo 1\|2\|3` · `-Modo 1\|2\|3` | Modo de instalación nueva (§4.1). Sin él y con terminal, se pregunta; sin terminal, se detiene |
| `--red local\|publico` · `-Red` | Sin él, `local`. En Windows, la sucursal se instala como hoy, en `local`: el instalador de Windows rechaza `-Red publico` (sale con 2); no detecta si el equipo es un VPS (DEC-342) |
| `--correo-certificado`, `--permitir-desde` | Solo en `publico`, y obligatorios: correo de la cuenta del certificado público, y lista de IP o rangos permitidos. En `publico`, además, el servidor es Linux, `--direccion` lleva un único dominio público y se confirma por escrito que sin internet no se vende (DEC-342) |
| `--primera-pc-nombre` · `-PrimeraPcNombre`; `--primera-pc-tipo` · `-PrimeraPcTipo` | PC cuyo código de activación se muestra al final |

Los datos del negocio (organización, empresa, sucursal y administrador) **no se inventan**: se piden como parámetros (BR-CORE-001) y el instalador se los pasa al comando `primera-configuracion` del servidor (DEC-117), que los crea. El asistente de primera configuración de SPEC-CORE-001 se entrega así.

### 4.1 Modos de instalación (enmienda DEC-257 y DEC-258, 2026-12-09)
1. **Modos.** 1 = base limpia; 2 = base limpia con los catálogos del SAT; 3 = base de demostración completa (incluye los catálogos del SAT). El paquete lleva siempre la demo dentro (todo en uno, DEC-258); su tamaño real se mide en IT-488.
2. **Cómo se elige.** Con `--modo` (solo el carácter `1`, `2` o `3`; otro valor, salida 2). Sin él y con terminal, menú numérico sin opción por omisión, que repite hasta una respuesta válida. Sin terminal y sin `--modo`, se detiene antes de cambiar nada (salida 2).
3. **Solo en la instalación nueva.** Reinstalar la misma versión o actualizar **nunca** pregunta el modo, nunca carga la demo y conserva la base y sus marcas; un `--modo` dado en ese caso se ignora con un aviso. Al actualizar, los catálogos del SAT se recargan **solo si** la marca de la instalación dice «cargados» (SPEC-FIS-001 §6.1 punto 15), y nunca si dice «pendientes» o «no solicitados».
4. **Modo 3** solo sobre base vacía (si no, se niega sin cambiar nada); trae su propia organización, por lo que no acepta los parámetros de negocio de §4 ni ejecuta `primera-configuracion`. Detalle de la secuencia: SPEC-DEMO-001 §7.
5. **Marcas de la instalación** (tabla global `core_instalacion_marca`, core/0023; excepción razonada a BR-CORE-002 porque describe la base y no un dato de operación): `tipo` = `productiva` | `demo` y `catalogos` = `no_solicitados` | `cargados` | `pendientes`. Se leen por `GET /core/instalacion`, sin permiso nuevo. La aplicación muestra «Base de demostración» a todos y «Catálogos SAT pendientes» solo a quien tenga `core.sucursal.administrar`.
6. **Si falla la carga del SAT** (modos 2 y 3) la instalación continúa: marca `pendientes`, aviso final con el comando exacto para reintentar (`cargar-catalogos-fiscales`) y salida 4. Un reintento correcto pasa la marca a «cargados».
7. **Códigos de salida:** 0 correcto · 1 falló un paso ya iniciado · 2 uso (parámetros) · 3 se niega sin cambiar nada · 4 instalada con aviso.
8. **Restablecer a limpia.** Una base demo solo se vuelve productiva con la herramienta `restablecer-limpia`: exige la palabra `RESTABLECER`, hace un respaldo verificado antes de borrar, recrea la base con migraciones y catálogos del SAT, la marca productiva y solo opera sobre bases marcadas demo. No se convierte sin borrar (BR-INV-001: los movimientos no se editan ni se borran).

## 5. Validaciones

- La instalación se niega si el puerto está ocupado, si no hay permisos de administrador o si el sistema no está soportado.
- El certificado debe incluir el nombre y la IP con los que las PCs abren la aplicación. En `publico`, solo el dominio (DEC-342).
- **En `publico` (DEC-342), se niega (3)** si falta la lista, si admite a todo internet, si el cortafuegos no está activo y negando por omisión, si otra regla abre el 443 a todos, o si el dominio no resuelve a una IP pública del equipo.
- Instalación nueva sobre una base con datos (D-23, DEC-204, SC-022; DEC-207): ver §5.1.
- La instalación termina con una comprobación:
  - `GET /core/salud` responde `ok`;
  - el servicio arranca solo después de reiniciar;
  - la aplicación web responde por HTTPS.

### 5.1 Instalación nueva sobre una base con datos (D-23, DEC-204, SC-022)

Construida en IT-210. Aplica a la **instalación nueva**: la carpeta no tiene una versión instalada ni la configuración guardada de esa misma base y sucursal. La comprobación ocurre antes de crear la base, las cuentas o sus privilegios (en un MySQL existente, antes de crear la carpeta).

| La base elegida | La instalación nueva |
|---|---|
| Está vacía | Sigue como hoy |
| Tiene datos de otra aplicación | Se niega, sin cambiar nada |
| Tiene datos de otra sucursal | Se niega, sin cambiar nada |
| Tiene datos de la misma sucursal (mismo código e identificador fiscal) | Avisa y solo sigue con una confirmación expresa |

- Confirmación: `--confirmo-base-con-datos` en Linux y `-ConfirmoBaseConDatos` en Windows. No permite saltarse las dos negativas ni la de no poder comprobar.
- **Vacía:** no existe o no tiene tablas, vistas, rutinas, eventos ni disparadores.
- **Otra aplicación:** tiene objetos y le falta el historial de migraciones (`core_migracion`), `core_empresa` o `core_sucursal`.
- **Misma sucursal:** `core_sucursal` contiene el código dado en una empresa con el identificador fiscal dado (se exigen los dos, sin distinguir mayúsculas). Si no, es otra sucursal; también lo es la estructura sin ninguna sucursal, salvo que sea el resto de una instalación de la misma carpeta sobre esa base.
- **No se puede determinar** (error de conexión, o una cuenta sin `SELECT`, `EXECUTE`, `EVENT` y `TRIGGER` sobre la base): se niega sin cambiar nada. En un MySQL existente se comprueba con la cuenta administradora o, si ya está en `secretos/`, con la de migrar.
- **Configuración guardada:** `configuracion/parametros-instalacion.env` se escribe antes de migrar, así que repetir una instalación limpia que falló a medias, o reinstalar tras desinstalar con la misma base y sucursal, no pide confirmación.
- Si la sucursal ya está en la base, se conserva su organización: no se crea una segunda aunque se dé otro nombre.
- **Respaldo antes de migrar (DEC-212, N-01):** en una instalación nueva, si la base ya tiene algo (tablas, vistas, rutinas, eventos o disparadores; confirmada o repetida con la configuración guardada), el instalador la vuelca en `respaldos/` antes de migrar, igual que al actualizar. Si no puede respaldarla o comprobar si tiene datos, no migra. Si la migración falla, devuelve la base desde ese respaldo y termina con error, con la ruta del respaldo; el archivo no se borra solo. Una base vacía no se respalda.
- La actualización y la reinstalación de una instalación existente (§2) no cambian.

## 6. Seguridad

- Las contraseñas y llaves privadas solo viven en el servidor, protegidas.
- La llave de la autoridad local no sale del servidor; a las PCs solo va su certificado público.
- No hay secretos en el paquete ni en el repositorio.
- Los guiones no desactivan el cortafuegos: abren solo el puerto elegido.
- **Permisos de la carpeta de instalación (DEC-212, N-02):** en Windows la carpeta raíz corta la herencia de la unidad y solo la abren SYSTEM y Administradores (control total) y la cuenta del servicio (lectura); programas, MySQL, base y registro la heredan, y solo `datos` y `archivos` suman la escritura de la cuenta del servicio. En Linux, `registro/` queda en 750 como lo demás sensible.
- La autoridad local solo admite los nombres de la sucursal (§2, N-03).
- La autoridad del central solo vale para el enlace, y solo se guarda con la huella dada por otro medio (DEC-342).

## 7. Pruebas

- **Instalación limpia y reinstalación idempotente en Linux:** en un contenedor de la CI.
- **Instalación en Windows:** en un ejecutor `windows-latest` de la CI, con el servicio y HTTPS.
- **Actualización con datos:** respaldo, migración y verificación.
- **Puerto, opciones de respaldo y retención (DEC-209):** actualizar omitiéndolos los conserva; sin poder leerlos se detiene sin cambios; quedan 3 respaldos previos y el recién hecho nunca se borra.
- **Volcado fallido al volver atrás (DEC-214):** en Linux y en Windows, con una base que no se puede volcar, el servicio queda detenido y sin arranque automático, se informa el remedio y no se restaura ni se borra nada; repetir sin corregir lo deja igual; corregida la causa, se recupera, y el volcado conservado sigue ahí.
- **Base con datos:** en Linux y en Windows, los cuatro casos de §5.1, el de no poder comprobar y los de repetición; en las negativas, las bases y las cuentas quedan sin cambios.
- **Confianza:** una petición HTTPS con el certificado de la autoridad local responde sin advertencia.
- **DEC-212:** en Linux y en Windows, la autoridad lleva la restricción crítica y un certificado para un sitio ajeno firmado por ella no valida; una dirección no admitida se niega sin cambios; una autoridad anterior sin restricción se conserva con aviso y `--renovar-autoridad` la reemplaza; la salida dice la fecha de vencimiento; una instalación nueva sobre una base con datos respalda antes de migrar y, si la migración falla, la base vuelve a como estaba. En Windows, la raíz no hereda permisos.

**Sucursal en servidor público (DEC-342).** La numeración sigue a la de SPEC-INS-002 §7; `confiar-central` se prueba con CA-15 a CA-17 de esa especificación.

| # | Pasa si |
|---|---|
| CA-31 | Una PC sin `confiar-pc` abre la aplicación sin advertencia; un equipo autorizado entra y uno no autorizado no |
| CA-32 | Una IP fuera de la lista no llega al 443, ni por IPv4 ni por IPv6. En el 80 no contestan ni la aplicación ni la API |
| CA-33 | Se niega con 3, sin cambios, en cada caso de §5; ninguna opción lo salta |
| CA-34 | El certificado se renueva y Kestrel lo sirve, con su cadena completa, sin reiniciar. Si la renovación falla, conserva el vigente y avisa |
| CA-35 | Una sucursal ya instalada, sin `--red`, se actualiza como `local`, sin cambios en su certificado ni en su cortafuegos |

## 8. Plan técnico

| Elemento | Detalle |
|---|---|
| Carpeta | `refaccionarias-platform/instalador/` (`windows/`, `linux/`, `comun/`) |
| Servidor | Servir la aplicación web desde `wwwroot` con respaldo a `index.html`, y HTTPS con certificado configurable. Es un cambio en el anfitrión (`Anfitrion.Sucursal`) |
| CI | Workflow `instalador.yml`: corre al marcar el pull request como listo (DEC-109) |
| Documentación | `instalador/LEEME.md`, con la instalación, la confianza en las PCs, la actualización y la recuperación |

## 9. Aprobación

| Aprobador | Fecha | Decisión |
|---|---|---|
| Dueño del producto | 2026-12-01 | Aprobada (DEC-111) |
| Dueño del producto (Ortega) | 2026-12-29 | Enmienda DEC-342 aprobada («se aprueba», transmitido por el coordinador) |

**Enmienda DEC-306 (2026-12-23, Ortega):** el respaldo incremental deja de estar fuera de alcance. Se incorporan: binlog copiado y cifrado cada 15 minutos (parámetro `-RespaldoIncrementalMinutos`), volcado diario con posición del binlog, copia externa en USB rotado (`-RespaldoExternoDestino`), segundo disco obligatorio, prueba de restauración semanal automática con conciliación §8.10, y retención de 2 años en la copia externa. Detalle y fichas B0 a B7 en `docs/propuestas/propuesta-respaldo-local-por-sucursal-2026-12-23.md`. El instalador no se regenera hasta que lo indique Ortega.
