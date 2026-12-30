# SPEC-INS-002 — Instalador del servidor central

| | |
|---|---|
| **Enmienda DEC-342 (2026-12-29, SC-038)** | Central en red local o en servidor público (`--red`). Cambia §1, §2, §2.1 y §4 a §9. Diseño, matriz de combinaciones (A, B1, B2, C1 a C3) y fichas: `docs/propuestas/enmienda-spec-ins-002-modos-local-y-publico-2026-12-29.md` («la propuesta»). El estado **Aprobada** se conserva |
| Módulo | Transversal (operación) |
| Entrega | V1 |
| Estado | **Aprobada por Ortega el 2026-12-16 (DEC-289)**, con A-2 y A-3 anotados como abiertos |
| Depende de | SPEC-INS-001 (guiones comunes), SPEC-SYN-002 (§8.9, §10, §12, §14), SPEC-SYN-003 (§8.7), SPEC-SYN-004 |
| Decisiones | DEC-342 (red local o servidor público); DEC-287 (resoluciones D-1 a D-12 de la propuesta); DEC-138 (central distinto del de desarrollo); DEC-139 (4) y DEC-241 (`purgableHasta = 0` sin respaldo verificado); DEC-276 (el central nunca encola, timbra ni cancela); DEC-140 (custodia de llaves); DEC-265 (la clave de firma, los secretos y la producción quedan fuera de la delegación) |
| Origen | `docs/propuestas/instalador-del-central.md` |

## 1. Objetivo

Instalar, actualizar, respaldar, restaurar y desinstalar el central (API del enlace, portal web y MySQL) de forma repetible en un servidor Linux administrado por Ortega, en red local o público (`--red`; DEC-342). Debe cumplir SPEC-SYN-003 §8.7 sin poner ningún secreto en el paquete ni en el repositorio.

## 2. Alcance

**Incluye:**
- **Paquete:** el servidor central (`Anfitrion.Central`) publicado de forma autocontenida para `linux-x64` en `<carpeta>/servidor`, y el portal compilado (`ng build portal`) en `<carpeta>/portal`, al que apunta `Plataforma:Central:RutaDelPortal`.
- **Sistema:** solo Linux (DEC-287, 1).
- **MySQL 8.4**, el que instala el guion o uno que ya exista, escuchando solo en `127.0.0.1`. Dos cuentas, como en la sucursal: `central_app` (solo datos, tabla por tabla) y `central_mig` (esquema).
- **Servicio de systemd:**
- usuario sin privilegios y sin sesión interactiva, `MemoryMax` y arranque automático;
- Kestrel solo en `127.0.0.1:<puerto interno>`;
- siempre en «solo verificar» (`Plataforma:Migraciones:EjecutarAlArrancar=false`).
- **Proxy inverso Caddy** (DEC-287, 3):
- termina TLS. En `publico`, el 80 redirige y el 443 sirve. En `local`, solo el 443;
- las cabeceras van como las de `ArchivosDelPortal`, más HSTS;
- `ProxiesDeConfianza=127.0.0.1`.
- **Certificado, en `publico`:** de Let's Encrypt para el dominio propio, renovado por Caddy. Un temporizador diario deja una alerta cuando faltan 14 días o menos para el vencimiento (DEC-287, 3). La sucursal rechaza cualquier certificado inválido (SPEC-SYN-002 §10).
- **Certificado, en `local` (DEC-342):** autoridad propia del central limitada a su nombre y, si se da, a su IP; certificado de 90 días renovado por una tarea diaria a menos de 30. La alerta diaria cubre el certificado (14 días) y la autoridad (180 días). La sucursal también rechaza cualquier certificado inválido.
- **Cortafuegos:** abre 80 y 443 en `publico`; solo 443 en `local`. **SSH y actualizaciones del sistema: solo se comprueban y se avisa; no se cambian** (DEC-287, 7).
- **Llaves del portal** (`LlaveDeSecretos` y `ClaveAdicional`): se generan una sola vez y se conservan en cada corrida posterior.
- **Clave de firma de versiones** con su ceremonia (§2.2).
- **Respaldo diario cifrado** hacia una carpeta remota ya montada, verificado y con restauración probada. Un respaldo verificado avanza `purgable_hasta` (§2.1; DEC-287, 5).
- **Primeros accesos**, por invitación de un solo uso que solo se muestra en pantalla:
- el primer operador del proveedor, en la organización «del proveedor», cuyo nombre es un parámetro obligatorio (DEC-287, 6);
- opcionalmente, el primer administrador de la organización cliente.
- **Comandos del servidor que usa el instalador:**
- existentes: `crear-operador` e `invitar-administrador`;
- nuevos, en IT-b: `migrar`, `registrar-respaldo` y la variante de `crear-operador` con el nombre de la organización.
- **Marca de rol** `ROL=central` en `configuracion/parametros-instalacion.env`.

**No incluye:**
- **Demo y modos:** ni datos de sucursal, ni demostración, ni modos 1, 2 o 3, ni `restablecer-limpia` (DEC-287, 6).
- **Sucursal en la misma máquina:** central y sucursal no comparten máquina en V1. Para demostrar se usan el arnés en proceso o dos máquinas virtuales (DEC-287, 2).
- **Windows:** el anfitrión no llama a `UseWindowsService` (DEC-287, 1).
- **`confiar-pc` y `--direccion`;** la confianza de la sucursal en el central es `confiar-central` (SPEC-INS-001).
- **Datos fiscales:** CSD, FIEL, credenciales del PAC, `Plataforma__Fiscal__CfdiExpress__*` y la llave maestra `Plataforma:Secretos:ArchivoDeLlave` (DEC-276; ver §3, hecho H-4).
- **Llaves de licencias:** la raíz (SPEC-SYN-004: fuera de línea) y la de emisión (todavía sin código).
- **Correo saliente** (SPEC-SYN-003 T3).
- **Operación de sucursales:** la actualización automática de sucursales y `--unirse` (SPEC-SYN-002 §8.7), que es trabajo aparte y posterior.
- **Rotación en caliente de las llaves del portal:** no está construida (riesgo R-6).
- **Medición de disco y respaldo en el latido de la sucursal:** hoy viaja en nulo (`EnvioAlCentral.cs`). Es de otra especificación.

### 2.1 Respaldo programado y purga (DEC-287, 5)

- **Contenido:**
- la base, las llaves del portal y la configuración;
- en `local`, además, la autoridad y su llave, con este aviso: «la pérdida de esa llave, o del respaldo y su clave, obliga a reinstalar la confianza en todas las sucursales» (DEC-342);
- **no** la clave de firma (§2.2);
- ni `secretos/migrar.env`, que se regenera al restaurar con la cuenta administradora.
- **Frecuencia y conservación:** como SPEC-INS-001 §2.1. Uno al día a la hora configurable, 14 días, y siempre al menos los 7 correctos más recientes.
- **Destino:** una carpeta remota **ya montada** en el servidor. El instalador no monta nada. Comprueba que el destino sea un punto de montaje distinto del volumen de datos; si no lo es, se niega. El proveedor del destino no se escribe en el repositorio (§8.7).
- **Cifrado y verificación:** AES-256 con HMAC y clave de recuperación mostrada una sola vez, como en la sucursal. Un respaldo solo cuenta como correcto después de descifrarlo y comprobarlo completo **en el destino**.
- **Purga:**
- el volcado se toma en una sola transacción consistente;
- en ella se leen `sucursal_id`, `epoca` y `recibido_hasta` de `syn_estado_sucursal`;
- verificado el respaldo, el guion llama a `registrar-respaldo` con esos valores;
- por cada sucursal de la misma época, el servidor pone `purgable_hasta = GREATEST(purgable_hasta, LEAST(valor, recibido_hasta))` y deja bitácora;
- con un respaldo fallido o sin verificar no cambia nada. Sin ningún respaldo verificado, sigue en 0 (DEC-241).
- **Restauración:**
- en un equipo limpio, con el paquete, el respaldo y la clave de recuperación;
- se niega si la carpeta tiene contenido o si el paquete es más viejo que el respaldo;
- pide de nuevo la clave de firma (`--clave-firma archivo:<ruta>` o `ninguna`);
- en `local`, conserva la autoridad y emite otro certificado (DEC-342);
- al final avisa: «las sucursales reenviarán desde `recibidoHasta`».

### 2.2 Clave de firma de versiones (DEC-287, 4)

1. **Generar.** Con `--clave-firma generar`, y solo si no existe ninguna, se genera en el central:
 - `umask 077` y P-256 en `<carpeta>/secretos/firma-versiones.pem`;
 - el archivo queda en 400 y la carpeta en 700, con dueño el usuario del servicio;
 - la pública va a `<carpeta>/pki/firma-versiones.pub` y se muestra la huella SHA-256 de su DER.
2. **Custodia.** La custodia Ortega, con dos copias cifradas en lugares distintos, que se sacan **en la misma sesión**:
 - el instalador muestra el procedimiento una sola vez;
 - pide escribir `COPIAS HECHAS`;
 - sin esa confirmación, termina con salida 4 y repite el aviso en cada corrida.
3. **Traer.** Con `archivo:<ruta>`:
 - el instalador verifica que sea una privada P-256, la copia con los mismos permisos y no borra el original;
 - una pública, una RSA o una P-384 se rechazan sin cambiar nada (salida 3).
4. **Conservar.**
 - Reinstalar o actualizar nunca la reemplaza.
 - Reemplazarla exige `--reemplazar-clave-firma` y una confirmación escrita.
 - Al reemplazarla se avisa que hay que repetir `--clave-publica-versiones` en todas las sucursales.
5. **Fuera del respaldo diario**, del paquete, del repositorio, de la CI (allí se usan claves desechables), del registro, de la salida y de los argumentos.
6. **Con `ninguna`:** instala, no publica versiones y termina con salida 4.

## 3. Requisitos y reglas

- **Normas que aplica:** SPEC-SYN-002 §12 y §14 (paquete del central para Linux, respaldo externo); SPEC-SYN-003 §8.7 (proxy con TLS, cuenta de la aplicación sin permisos de esquema, secretos fuera del paquete); BR-CORE-001 (ningún dato del negocio tiene valor por omisión).
- **Hechos comprobados en el código (2026-12-16):**
- **H-1.** El central es otro ejecutable (`Anfitrion.Central`). Hoy migra al arrancar con una sola cuenta (`MigracionesDelCentral`) y no tiene comando `migrar`.
- **H-2.** `crear-operador` exige `--organizacion <id>` existente; `invitar-administrador` acepta `--nombre`.
- **H-3.** **Nada avanza `purgable_hasta` en el central.**
  - En `syn_estado_sucursal` nace en 0 (`syn/0012`) y solo se escribe con 0, en `EpocaNueva.cs`.
  - `RecepcionDelCentral.cs` solo lo lee y lo devuelve.
  - La sucursal lo copia a `syn_enlace` (`EnvioAlCentral.cs`) y purga con él (`BandejaDeSalida.cs`).
  - Por eso hoy ninguna sucursal purga. IT-b lo construye.
- **H-4.** **El central no exige `Plataforma:Secretos:ArchivoDeLlave` al arrancar.**
  - Referencia `Fiscal.Aplicacion`, pero llama solo a `FiscalModulo.RegistrarParaElCentral`, que registra `AplicadorDeFiscal(ComandosSql)` y `ExportadorDeLineaBaseDeFiscal`.
  - No registra `ProtectorDeSecretos`, la cola ni CfdiExpress.
  - Además, `ProtectorDeSecretos` lee la llave en cada operación y no al arrancar.
  - Lo que sí impide arrancar: la cadena de conexión, la ruta de migraciones y las dos llaves del portal.

## 4. Parámetros del instalador

Los secretos nunca van como argumento: van por archivo o por entorno.

| Parámetro | Qué es |
|---|---|
| `--red local\|publico` | Obligatorio y sin omisión en la instalación nueva; sin él, sale con 2. Se guarda como `RED=` en `parametros-instalacion.env`; un central anterior, sin `RED`, cuenta como `publico` y no cambia (DEC-342) |
| `--cambiar-red` | Permite repetir con otro valor de `--red`; sin él, se niega con 3 |
| `--dominio` | Nombre del central. Obligatorio y sin omisión. En `publico`, nombre público (A-1). En `local`, con o sin punto; no admite IP, `localhost` ni `.local` (2) |
| `--ip` | Solo en `local` (2 en `publico`). Opcional: IPv4 de este equipo, privada o del rango 100.64.0.0/10; si no, 3 |
| `--mostrar-autoridad` | Solo en `local`. Muestra la autoridad y su huella |
| `--preparar-autoridad`, `--activar-autoridad` | Solo en `local`. Rotación en dos pasos: crear la autoridad siguiente y, ya instalada en las sucursales, empezar a usarla |
| `--correo-certificado` | Correo de la cuenta ACME de Let's Encrypt. Solo en `publico` (2 en `local`). Obligatorio salvo con certificado por archivo |
| `--certificado-archivo`, `--llave-certificado-archivo` | Solo para la CI, con un certificado de prueba marcado como tal (salida 4) |
| `--operador-correo`, `--operador-organizacion-nombre` | Primer operador y nombre de la organización del proveedor. Obligatorios en la instalación nueva |
| `--admin-correo`, `--organizacion` | Primer administrador del cliente. Opcional: también se emite después con `comando.sh invitar-administrador` |
| `--clave-firma generar\|archivo:<ruta>\|ninguna` | Obligatorio en la instalación nueva y sin omisión (§2.2) |
| `--reemplazar-clave-firma` | §2.2, punto 4 |
| `--respaldo-destino`, `--respaldo-hora`, `--respaldo-dias` | Carpeta remota montada (§2.1). Al actualizar se conservan los valores instalados, como en SPEC-INS-001 (DEC-209, R5) |
| `--mysql instalar\|existente`, `--mysql-anfitrion`, `--mysql-puerto`, `--mysql-admin-usuario` | La contraseña va en `PLATAFORMA_MYSQL_ADMIN_CONTRASENA` |
| `--carpeta`, `--nombre-servicio`, `--base-datos`, `--puerto-interno` | Técnicos. Omisión: `/opt/plataforma-central`, `plataforma-central`, `central`, `5080` |
| `--confirmo-base-con-datos` | SPEC-INS-001 §5.1, adaptado: «otra aplicación» o «este central» |

### 4.1 Modos, códigos y marcas

1. **`instalar.sh`:**
 - en una instalación nueva, instala;
 - con la misma versión, no cambia nada (salvo que Caddy renueve el certificado);
 - con otra versión, actualiza: respaldo previo → `previa/` → servicio detenido → `migrar` → arranque en «solo verificar» → salud y portal → si algo falla, vuelve atrás como en SPEC-INS-001 §2 (R6, IN-6 y DEC-214).
2. **`respaldo.sh`, `restaurar.sh` y `desinstalar.sh`:**
 - `desinstalar.sh` conserva la base, los respaldos y los secretos;
 - `--borrar-todo --confirmo-borrar-todo` solo actúa sobre una carpeta con las señales de una instalación.
3. **Códigos de salida:**

 | Código | Significado |
 |---|---|
 | 0 | Correcto |
 | 1 | Falló un paso ya iniciado |
 | 2 | Uso (parámetros) |
 | 3 | Se niega sin cambiar nada |
 | 4 | Instalado con aviso: sin clave de firma, sin copias confirmadas, sin destino de respaldo, certificado de prueba o SSH y actualizaciones con observaciones |

4. **Marcas:**
 - `ROL=central` en `parametros-instalacion.env`. El instalador de sucursal se niega sobre una carpeta con `ROL=central`, y el del central sobre una de sucursal; los dos salen con 3;
 - `core_instalacion_marca` lleva `tipo=productiva` y `catalogos=no_solicitados`, sin valores nuevos.

## 5. Validaciones

- **Antes de cambiar nada, se niega (salida 3)** si:
- el sistema no es Linux con systemd;
- no hay permisos de administrador;
- el 443 o, solo en `publico`, el 80 están ocupados por otro proceso que no sea Caddy;
- hay variables o archivos `Plataforma__Fiscal__CfdiExpress__*` o CSD en la configuración (DEC-276);
- la carpeta tiene `ROL` de sucursal o el servidor ya tiene una sucursal instalada (DEC-287, 2).
- **El dominio, en `publico`,** debe resolver a una IP del equipo; si no, se niega con 3. Que esa IP sea **pública** se exige solo en la instalación nueva o con `--cambiar-red` (DEC-342). Con certificado de prueba no se comprueba.
- **En `local` (DEC-342):** no se exige que el nombre resuelva; si no resuelve, se avisa. Valen las reglas de `--dominio` e `--ip` de §4. Solo se usa el 443: el 80 ni se escucha ni se abre. La comprobación final valida con la autoridad, nunca sin validar.
- **Base con datos:** SPEC-INS-001 §5.1. «Este central» se reconoce por la presencia de `syn_estado_sucursal` y `core_migracion`.
- **Comprobación final:**
- `GET https://<dominio>/api/v1/salud` responde 200 con `modo=central`;
- el portal responde en `/` y en una ruta interna;
- el servicio arranca solo después de reiniciar;
- la salida muestra el vencimiento del certificado y la huella de la clave de firma.

## 6. Seguridad

- **Paquete y repositorio:** sin `.pem`, `.key`, `.pfx`, `.env` con valores ni llaves. El empaquetador se cancela si encuentra alguno.
- **Secretos en el servidor:**
- las llaves del portal y la cadena de `central_app` van en `configuracion/servidor.env` (600, root), que se lee por `EnvironmentFile`;
- la cadena de `central_mig` va en `secretos/migrar.env`, que el servicio no carga.
- **Exposición de red:** MySQL y Kestrel solo en 127.0.0.1; hacia fuera, solo 80 y 443 en `publico`; solo 443 en `local`. La llave de la autoridad es de root, 600; ni Caddy ni el servicio la leen (DEC-342). La lista de procesos no muestra ningún secreto durante la instalación, el respaldo ni la restauración.
- **Llave de cifrado del portal:** si se pierde, se pierden todas las contraseñas del portal. Por eso va en el respaldo diario, y el instalador la menciona al mostrar la clave de recuperación.
- **Producción:** generar los secretos reales y abrir el central a un cliente son decisiones de Ortega (DEC-265). La revisión de seguridad externa de §8.7 va antes de abrirlo a un cliente.

## 7. Pruebas y criterios de aceptación (pasa/falla)

| # | Pasa si |
|---|---|
| CA-1 | En un contenedor Ubuntu de la CI con certificado de prueba, la instalación nueva sale con 4 (el aviso del certificado de prueba). `/api/v1/salud` da 200 y `modo=central`; `/` y una ruta interna dan `index.html`; `/api/x` da 404. Cualquier otro resultado falla |
| CA-2 | Repetir con la misma versión no cambia la suma de archivos, contraseñas, llaves del portal, clave de firma ni el PID del servicio |
| CA-3 | `ss` muestra MySQL y Kestrel solo en 127.0.0.1. El cortafuegos admite solo 80 (solo en `publico`), 443 y el SSH existente, cuya configuración queda igual byte a byte |
| CA-4 | La clave de firma queda en 400, con dueño el servicio y carpeta 700; otro usuario no la lee. La huella mostrada es igual a la de `openssl`. Una sucursal de prueba con esa pública activa una versión firmada |
| CA-5 | `archivo:` con una pública, una RSA o una P-384 sale con 3, sin cambios. Reinstalar sin `--reemplazar-clave-firma` conserva la clave. El respaldo diario no contiene la clave |
| CA-6 | El analizador de secretos no encuentra nada en el paquete ni en el repositorio. La lista de procesos tampoco muestra secretos |
| CA-7 | `central_app` no puede hacer `CREATE`, `ALTER` ni `DROP`, ni `UPDATE` o `DELETE` sobre `core_bitacora`. El servicio arranca en «solo verificar» |
| CA-8 | Una actualización con una migración rota vuelve atrás: base y archivos anteriores, salud correcta, salida 1 y volcado `antes-de-volver-atras` conservado |
| CA-9 | El respaldo se escribe en el montaje remoto simulado y se verifica. Uno alterado se rechaza. Restaurar en un contenedor limpio deja las mismas filas, las mismas llaves del portal y el mismo inicio de sesión |
| CA-10 | La invitación aparece solo en la terminal; no aparece en `instalacion.log` ni en el journal |
| CA-11 | Sin respaldo verificado, `purgable_hasta` sigue en 0. Tras uno verificado, es igual al `recibido_hasta` de la instantánea. Un respaldo fallido, una época distinta o un valor menor no lo cambian. Queda la bitácora |
| CA-12 | El instalador de sucursal sobre una carpeta con `ROL=central`, y al revés, sale con 3 sin cambios |
| CA-13 | `--red local` con un nombre instala sin internet para el certificado y, sin otros avisos, sale con 0. La salud da 200 con `modo=central`, validada con la autoridad y sin `-k` |
| CA-14 | La autoridad lleva restricción crítica con solo su nombre y, según `--ip`, esa IP o todas excluidas. Con OpenSSL, un certificado suyo para otro nombre o para otra IP **no** valida |
| CA-15 | **Linux, con la cuenta del servicio y una conexión TLS real.** (a) Antes de `confiar-central`, el enlace falla por certificado; después, llega al central. (b) **Con la autoridad ya guardada, se rechaza** un certificado de esa misma autoridad para otro nombre; para otra IPv4 y otra IPv6, si el central tiene `--ip`; y para cualquier IPv4 o IPv6, si no lo tiene. (c) Se rechaza un certificado de otra autoridad que sí está en el almacén del sistema. (d) El almacén del sistema queda igual |
| CA-16 | **Lo mismo, (a) a (d), en Windows con `LocalService`.** El supuesto sobre Windows se midió en IT-1271 (nota tras la tabla) |
| CA-17 | `confiar-central` se niega y deja `pki/`, el almacén del sistema y `hosts` iguales byte a byte si: falta la huella o no coincide; el archivo trae una llave o dos certificados; no es autoridad; está vencida; no tiene restricción, no es crítica o es más amplia que el nombre dado; **limita los nombres y no dice nada de las IP; o excluye las IPv4 y no las IPv6** |
| CA-18 | En `local`, nada escucha en el 80 y el cortafuegos no lo abre |
| CA-19 | El certificado se emite por 90 días. Con menos de 30, la tarea renueva, Caddy sirve el certificado nuevo y la sucursal sigue conectada sin intervención. Si falla, el vigente queda intacto y la unidad, fallida |
| CA-20 | Con la autoridad preparada e instalada, activarla no corta el enlace. Una sucursal que no la instaló rechaza el certificado |
| CA-21 | Cambiar la IP con enlace por nombre: tras corregir `hosts`, el enlace vuelve sin tocar autoridad ni enlace |
| CA-22 | La llave de la autoridad es 600 de root; las cuentas de Caddy y del servicio no la leen; no aparece en el paquete, la salida, el registro ni los argumentos |
| CA-23 | Restaurar en un equipo limpio conserva la huella de la autoridad, y la sucursal conecta sin repetir `confiar-central`. La salida muestra el aviso de §2.1 al configurar el respaldo y cuando falta su destino |
| CA-24 | Un central anterior, sin `RED`, se actualiza como `publico`, con el mismo Caddyfile y el mismo certificado, **aunque su dominio resuelva a una IP privada** |

**CA-16, lo medido en IT-1271** (corrida 52563104019, commit `cff61e516`, 2026-12-29, en verde; PR 1091, solo prueba). Ejecutor desechable con Windows Server 2025 (10.0.26100) y .NET 10.0.16; cliente de prueba como `NT AUTHORITY\LOCAL SERVICE` (S-1-5-19) por tarea programada; TLS real contra direcciones locales del ejecutor, con los nombres en `hosts`.
- Con la confianza solo del enlace (`CustomRootTrust`) y una autoridad que limita nombre, IPv4 e IPv6: acepta el nombre del central y, si la autoridad la admite, su IP; rechaza por la restricción otro nombre, otra IPv4 y una IPv6 y, sin IP admitida, una IPv4 y una IPv6. Sin la confianza, rechaza. Un certificado de una autoridad instalada en la máquina, que no es la del enlace, se rechaza.
- **Riesgo:** una autoridad que **no menciona las IP** aceptó una IPv4, y una que **excluye IPv4 y no IPv6** aceptó una IPv6, igual con la confianza solo del enlace que con el almacén de la máquina. CA-17 pide rechazar esas dos autoridades.
- **No medido en esa corrida:** `confiar-central`, `enlazar-central` ni `Enlace.cs` (es un programa de prueba, no el producto); (d), que el almacén del sistema quede igual; la revocación en `Online` (la prueba usó `NoCheck`); navegadores ni Java; Windows de escritorio; dos equipos o una red real. La prueba del producto es `instalador/pruebas/probar-confiar-central-windows.ps1` (IT-1265).

**Por combinación.** Cada prueba se corre primero en la situación de la columna «Falla antes» y debe fallar por ese motivo; después pasa. «Funciona» significa: `--probar` en PASA, alta del enlace, dos latidos correctos y un evento de la sucursal recibido en el central.

| # | Combinación | Pasa si | Falla antes |
|---|---|---|---|
| CA-25 | **A** | Funciona con central `local` en la misma red | Con el instalador de hoy no hay central `local`; y sin `confiar-central`, por certificado |
| CA-26 | **B1** | Funciona entre dos redes distintas unidas por una ruta. Con `--ip`, también por `https://<ip>` | Sin la ruta, falla el paso 2 |
| CA-27 | **B2** | Funciona con el central detrás de traducción de direcciones, por un puerto externo distinto de 443. Desde un origen no permitido no llega | Sin el reenvío, falla el paso 2; con el reenvío hacia otro servidor, el 3 o el 4 |
| CA-28 | **C1** | Funciona con central `publico` y **sin** autoridad guardada | Con la autoridad de otro central guardada, por certificado; al quitarla, pasa |
| CA-29 | **C2** | Una sucursal `publico` funciona con un central `local`, por ruta y por reenvío | Con la sucursal de hoy no hay `--red publico`; y sin `confiar-central`, por certificado |
| CA-30 | **C3** | Una sucursal `publico` funciona con un central `publico` | Con la sucursal de hoy no hay `--red publico` |

En la CI, las redes se simulan con contenedores y el certificado público, con un emisor de prueba cuya raíz está solo en el almacén del contenedor. **Let's Encrypt, una VPN y un router reales se comprueban a mano**, con acta, en la primera instalación de cada tipo.

## 8. Plan técnico

| Elemento | Detalle |
|---|---|
| Carpeta | `refaccionarias-platform/instalador/central/`, aparte, para no ramificar `linux/instalar.sh`. Lee `linux/lib/comun.sh` y `cifrado.sh` sin editarlos |
| Servidor | Anfitrión del central más un archivo nuevo en Sincronización. **Sin migración nueva:** usa la columna existente `syn_estado_sucursal.purgable_hasta` y `core_bitacora`. Así no toca los archivos compartidos de cierre de `docs/estado.md` (`TablasDeSincronizacion.cs`, `CuentasDeSincronizacion.cs`, `EsquemaSincronizacionPruebas.cs`, `Modulos/Sincronizacion/LEEME.md`, `catalogo-api.md`, `PortalAlcancePruebas.cs`) ni `migrations/syn/` |
| CI | `instalador-central.yml` corre los guiones `instalador/pruebas/probar-central-*.sh` que existan, cada uno en su contenedor |

**Iteraciones, en este orden.** Los archivos reservados no se repiten entre iteraciones, y ninguno está reservado por una ficha abierta (IT-693 a IT-712).

| IT | Contenido | Archivos reservados | CA |
|---|---|---|---|
| IT-a | Aprobar esta especificación y resolver A-1 y A-2 | Este archivo | — |
| IT-b | Servidor: comando `migrar` (con `central_mig`); «solo verificar» por configuración; `crear-operador --organizacion-nombre`; `registrar-respaldo` (§2.1) | `Anfitrion.Central/{ComandosDelCentral.cs, AnfitrionCentral.cs (solo `MigracionesDelCentral`), LEEME.md}`; nuevos `Sincronizacion.Aplicacion/RespaldoDelCentral.cs` y `Pruebas/Integracion/Sincronizacion/Central/RespaldoDelCentralPruebas.cs`, `ComandosDelCentralPruebas.cs` | 7 (servidor), 11 |
| IT-c | Empaquetador del central (servidor y portal) y su CI | Nuevos `instalador/central/empaquetar-central.sh` y `.github/workflows/instalador-central.yml` | 6 |
| IT-d | Instalación nueva: MySQL, servicio, Caddy, certificado de prueba en la CI, llaves del portal, clave de firma, invitaciones, comprobaciones de SSH y actualizaciones; marca `ROL` | Nuevos `instalador/central/{instalar.sh, lib/central.sh, plantillas/Caddyfile, plantillas/plataforma-central.service}` y `instalador/pruebas/probar-central-linux.sh`; una línea de lectura de `ROL` en `instalador/linux/instalar.sh` | 1–7, 10, 12 |
| IT-e | Actualizar y volver atrás. `instalar.sh` ya lo llama desde IT-d | Nuevos `instalador/central/lib/actualizar.sh` y `instalador/pruebas/probar-central-actualizar.sh` | 2, 8 |
| IT-f | Respaldo remoto, restaurar, desinstalar, alerta del certificado y LEEME | Nuevos `instalador/central/{respaldo.sh, restaurar.sh, desinstalar.sh, lib/respaldo-remoto.sh, plantillas/respaldo.{service,timer}, plantillas/alerta-certificado.{service,timer}, LEEME.md}` y `instalador/pruebas/probar-central-respaldo.sh` | 9, 11 (de punta a punta) |

**Orden:** IT-b va antes que IT-d. IT-e e IT-f van después de IT-d.

**Puntos de llamada:** IT-d deja en `instalar.sh` las llamadas a `lib/actualizar.sh` y a `lib/respaldo-remoto.sh`. Si esos archivos todavía no existen, avisa y termina con salida 4. Así IT-e e IT-f no editan `instalar.sh`.

**Riesgos:**
- R-1. Solo en `publico`: el certificado depende del dominio, del DNS y de tener abierto el 80 para ACME.
- R-2. Si se pierde la clave adicional del portal, se invalidan las contraseñas del portal.
- R-3. Si se pierde la clave de firma, hay que reconfigurar todas las sucursales.
- R-4. Mientras IT-b no esté construida, las bandejas de las sucursales no se purgan (H-3).
- R-5. Restaurar un respaldo viejo después de que las sucursales purgaron: la sucursal lo recupera con `recuperar-del-central` y la línea base.
- R-6. La rotación en caliente de las llaves del portal no existe.

**Riesgos de seguridad de los modos (DEC-342):**

| # | Riesgo | Tratamiento |
|---|---|---|
| RL-1 | Roban la llave de la autoridad | **En las sucursales** solo sirve para suplantar a este central, porque nada más confía en ella el enlace. **En las PC del portal**, donde sí está en el almacén, la restricción protege solo ante programas que la respetan: .NET lo hace en Linux; **Java no**; los navegadores están sin probar (IT-1267). Por eso va en las menos PC posibles. Rotar con la propuesta, §4.1, y quitar la anterior de cada equipo: no hay lista de revocación, y mientras siga instalada sigue valiendo |
| RL-2 | Entregan una autoridad falsa a la sucursal | Huella obligatoria por otro medio y restricción comprobada antes de instalar |
| RL-3 | Una autoridad demasiado amplia | `confiar-central` rechaza lo que no sea exactamente el nombre y la IP dados. También si no limita las IP, o si limita IPv4 y no IPv6 (propuesta, §2.2) |
| RL-4 | Comprometen Caddy, que está expuesto a la red | Lee la llave del certificado, no la de la autoridad. Se emite otro certificado; el robado vale hasta vencer (**90 días** como máximo) o hasta rotar la autoridad |
| RL-5 | Se pierde el central y no hay copia de la autoridad | Su llave va en el respaldo cifrado (§2.1). El instalador, al configurar el respaldo o si falta su destino, y la guía avisan: la pérdida de esa llave, o del respaldo y su clave, obliga a reinstalar la confianza en **todas** las sucursales. Hoy se copiaría el certificado sin su llave (propuesta, H-11) |
| RL-6 | Respaldo y clave de recuperación caen en las mismas manos | Ya existe hoy con las llaves del portal (R-2). La clave se guarda aparte |
| RL-7 | Falsifican el DNS o la IP en la red | TLS lo rechaza; el efecto es un corte, no una intrusión |
| RL-8 | El central en red local queda alcanzable desde internet por un reenvío (B2) | Se expone también el portal. Filtro por IP de origen en el router, a cargo del cliente. La guía pide comprobarlo desde una red ajena. Se recomienda VPN |
| RL-9 | **Alguien logra suplantar al central** (con RL-1 o RL-4, y desviando la red) | **Es grave.** Recibe todo lo que la sucursal envía por el enlace, incluidos datos de clientes. Puede mandarle las órdenes que la sucursal acepta, como suspender o revocar PC y suspender la venta (`TiposDeOrden`), y cambios que no son versión, como terceros y saldos. Según el diseño de los accesos (SPEC-SYN-002 §7.1), también podría retransmitirlos y actuar ante el central real como esa sucursal. **Solo las versiones firmadas, como el catálogo, están protegidas aparte** (SPEC-INS-002 §2.2). La defensa es cuidar las dos llaves, la vigencia de 90 días y rotar ante la sospecha |
| RL-10 | La sucursal en VPS queda abierta a todo internet | Lista obligatoria y cortafuegos que niega por omisión (propuesta, §6.2); si no, no se instala. IP dinámicas en las PC: usar VPN, no ampliar la lista |

## 9. Preguntas abiertas

A-1 y A-2 se aplican al modo `publico` (DEC-342).

1. **A-1, el dominio: resuelto (2026-12-16).** Ortega ya tiene dominio propio. Su nombre no se escribe en el repositorio: se da como `--dominio` al instalar y su DNS debe apuntar a la IP del VPS (A-2).
2. **A-2, el VPS: parcialmente resuelto (2026-12-16, DEC-290).** Ubuntu 22.04.5 LTS, puertos 80 y 443 libres, 8 GB de RAM. El VPS está asegurado solo hasta el 28 de diciembre de 2026 y Ortega aún no decide si se queda. `systemctl --version` dice systemd 249 (249.11-0ubuntu3.23), el de Ubuntu 22.04; `ps -p 1 -o comm=` dice systemd: es el proceso 1, no un contenedor (confirmado por Ortega). Siguen abiertos: que el DNS del dominio apunte a la IP del VPS, el método del destino remoto de respaldo y la decisión de permanencia del VPS. No se instala en producción mientras no se decida.
3. **ABIERTO A-3, el canal de la alerta del certificado:** no hay correo saliente en V1. Hoy la alerta queda en el journal y en `registro/alertas.log`. Falta decidir si además se muestra en el portal.
4. **Hechos ya verificados, no abiertos:** H-3 (nada avanza `purgable_hasta`) y H-4 (el central no exige la llave maestra fiscal), en §3.

## 10. Aprobación

| Aprobador | Fecha | Decisión |
|---|---|---|
| Dueño del producto (Ortega) | 2026-12-16 | **Aprobada** («apruebo SPEC-INS-002 con D1, D2, D3 y A-3 como recomiendas»): D1 (`COPIAS HECHAS`), D2 (temporizador propio de la alerta del certificado) y D3 (`registrar-respaldo` sin migración nueva) confirmadas; A-3: la alerta queda solo en el registro y en `registro/alertas.log` en V1 |
| Dueño del producto (Ortega) | 2026-12-29 | **Enmienda DEC-342 aprobada** («se aprueba», transmitido por el coordinador) |
