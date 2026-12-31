# Instalador del servidor de sucursal

Instala, actualiza y desinstala el servidor de una sucursal en **Windows** o en **Linux**, sin depender de internet para operar (SPEC-INS-001, DEC-085, ADR-016 §10). El mismo paquete sirve para instalar por primera vez, reinstalar sin cambios y actualizar.

Qué deja instalado: el servidor .NET (autocontenido), la aplicación web (el servidor la sirve desde el mismo origen), MySQL 8.4 (instalado por el guion o uno que ya exista), un servicio del sistema que arranca solo, una autoridad local propia de la sucursal y un certificado HTTPS del servidor con su nombre y su IP.

## Contenido del paquete

`plataforma-<versión>-linux-x64.tar.gz` y `plataforma-<versión>-win-x64.zip` (con su archivo `.sha256`). Cada uno trae `servidor/`, `wwwroot/` (aplicación web), `migraciones/` (guiones SQL por módulo), los guiones (`instalar`, `desinstalar`, `confiar-pc`, `confiar-central`, `respaldo`, `restaurar`), `VERSION`, `HUELLA` (suma del contenido: el instalador se niega si el paquete está alterado) y `descargas.txt`. Todo paquete trae además `catalogos/catalogos-sat.zip` (catálogos del SAT, ver abajo). **No lleva secretos**: ninguna contraseña, llave, certificado ni archivo de entorno; el empaquetador se cancela si encuentra uno.

Para armar un paquete (desarrollo o integración continua), desde la raíz del repositorio:

```bash
refaccionarias-platform/instalador/comun/empaquetar.sh --rid linux-x64 --version 1.0.0 --salida /ruta/paquetes   # o --rid win-x64
```

**Catálogos del SAT en cada versión** (SPEC-FIS-001 §6.1 punto 15; DEC-252). Todo paquete lleva por omisión `instalador/catalogos/catalogos-sat.zip`, versionado en el repositorio con su `ORIGEN.md` (archivo original, fecha, huellas, próxima revisión). El empaquetador verifica el SHA-256 del ZIP contra `ORIGEN.md` y se cancela si no coincide; nadie necesita pasar `--catalogos`. Al instalar y al actualizar, el instalador corre `cargar-catalogos-fiscales` con ese ZIP, con el servicio ya sano. Repetirlo con el mismo ZIP no cambia nada; con uno nuevo, la versión anterior queda `reemplazada`; si la carga falla, avisa y sigue la versión anterior.

**Cuando el SAT publique un catálogo nuevo** (revisar en la fecha de «Próxima revisión»): descargue el `catCFDI_V_4_AAAAMMDD.xls` vigente de la página del anexo 20 del SAT, conviértalo (la conversión se detiene si el diseño de una hoja cambió), reemplace el ZIP versionado, y actualice `ORIGEN.md` (archivo, fecha, SHA-256 del original y del ZIP, próxima revisión) en el mismo cambio:

```bash
dotnet run -c Release --project refaccionarias-platform/src/backend/herramientas-ci/catalogos-sat -- /ruta/catCFDI_V_4_AAAAMMDD.xls refaccionarias-platform/instalador/catalogos/catalogos-sat.zip
sha256sum refaccionarias-platform/instalador/catalogos/catalogos-sat.zip   # copiar en ORIGEN.md
```

Las instalaciones ya hechas lo reciben al actualizar con el paquete nuevo, o a mano: `sudo <carpeta>/comando.sh cargar-catalogos-fiscales <zip>`. Con `--catalogos <zip>` el empaquetador usa otro ZIP (sin la verificación de `ORIGEN.md`); sirve solo para pruebas.

Necesita el SDK de .NET de `global.json` y Node de `.nvmrc` (compila la aplicación web con `npm ci`; con `--web <carpeta>` usa una ya compilada).

Para `--rid win-x64` hace falta además `zip`, y para armar la demo de Windows (`demo/`) también `unzip`. En Windows, Git Bash no trae `zip` (ni, según la versión, `unzip`): instálelos aparte y póngalos en el `PATH`. El servidor de sucursal no los necesita para instalar ni para operar.

## Requisitos de la máquina

- **Linux:** x86_64 con systemd, `openssl`, `curl`, `tar`, `gzip`, `iproute2` (`ss`) y, para instalar MySQL, las bibliotecas `libaio`, `libnuma` y `libncurses` de la distribución (`libaio1t64`, `libnuma1` y `libncurses6` en Ubuntu 24.04 o más nuevo; `libaio1`, `libnuma1` y `libncurses6` en Ubuntu 22.04). En 24.04 el instalador crea el enlace `libaio.so.1` → `libaio.so.1t64` si falta, y la desinstalación no lo quita. Administrador (`sudo`).
- **Windows:** Windows 10 o Windows Server 2016 en adelante, 64 bits; PowerShell 5.1 o 7 abierto «como administrador»; para instalar MySQL, el Visual C++ Redistributable 2015-2022 x64. La carpeta de instalación no puede llevar espacios.
- Con MySQL **existente**: MySQL **8.4** y su cliente (`mysql` y `mysqldump`); una cuenta administradora, solo la primera vez, que además de crear la base, las cuentas y dar privilegios pueda **leer `mysql.user`** (`SELECT` sobre esa tabla): sin eso el instalador no puede saber si las cuentas ya existen y se detiene sin cambiar nada.
- Internet solo para bajar MySQL (si se elige instalarlo). Sin internet, baje el archivo de `descargas.txt` en otra máquina y pásalo con `--paquete-mysql` (Linux) o `-PaqueteMysql` (Windows). Su suma SHA-256 se verifica siempre.

## Instalar

Los datos del negocio **no se inventan**: se piden como parámetros (BR-CORE-001) y el instalador se los pasa al comando `primera-configuracion` del servidor, que crea la organización, la empresa, la sucursal y el **primer administrador** (con una contraseña temporal de 48 horas que el instalador muestra una sola vez, solo por pantalla). Si ya estaba configurado, no cambia nada.

| Parámetro (Linux · Windows) | Qué es |
|---|---|
| `--sucursal-nombre` · `-SucursalNombre` | Nombre de la sucursal |
| `--sucursal-codigo` · `-SucursalCodigo` | Código corto de la sucursal (ejemplo `S1`) |
| `--direccion` · `-Direccion` | Nombre y/o IP con que las PCs abren la aplicación; varios, separados por coma (`servidor,192.168.1.10`). El certificado los lleva todos, más `localhost` y `127.0.0.1` |
| `--puerto` · `-Puerto` | Puerto HTTPS. 443 por omisión en la instalación nueva; al actualizar, si se omite, el instalado |
| `--mysql` · `-Mysql` | `instalar` (por omisión) o `existente` |
| `--confirmo-base-con-datos` · `-ConfirmoBaseConDatos` | Solo si la base elegida ya tiene datos de esta sucursal (ver «Instalar sobre una base con datos») |
| `--renovar-autoridad` · `-RenovarAutoridad` | Crea una autoridad local nueva; después hay que repetir `confiar-pc` en cada PC (ver «Autoridad local y sus nombres») |
| `--carpeta` · `-Carpeta` | `/opt/plataforma` · `C:\Plataforma` |
| `--organizacion --razon-social --identificador-fiscal --zona-horaria --precios-con-impuesto si\|no --sucursal-codigo` | Datos de la organización, la empresa y la sucursal. Sin valores por omisión |
| `--admin-nombre-acceso --admin-nombre` | Primer administrador de la empresa |
| `--moneda` | Opcional (ISO 4217): sin ella rige la que el servidor trae por omisión, pendiente de confirmar con el negocio |
| `--primera-pc-nombre --primera-pc-tipo` | La PC cuyo código de activación se muestra al final |
| `--respaldo-destino`, `--respaldo-hora`, `--respaldo-dias` | Respaldo programado (ver abajo) |
| `--nombre-servicio`, `--base-datos`, `--mysql-anfitrion`, `--mysql-puerto`, `--mysql-admin-usuario`, `--paquete-mysql`, `--emitir-codigo` | Opcionales; ver `--ayuda` |

**Linux** (descomprimir el paquete y, dentro de su carpeta):

```bash
sudo ./instalar.sh --sucursal-nombre "Matriz" --sucursal-codigo S1 --direccion "servidor-matriz,192.168.1.10" \
  --organizacion "…" --razon-social "…" --identificador-fiscal "…" --zona-horaria America/Mexico_City \
  --precios-con-impuesto si --admin-nombre-acceso admin --admin-nombre "…" --primera-pc-nombre "Caja 1" --primera-pc-tipo caja
```

**Windows** (PowerShell como administrador, dentro de la carpeta del paquete; si la política de ejecución lo impide, `Set-ExecutionPolicy -Scope Process Bypass`):

```powershell
.\instalar.ps1 -SucursalNombre "Matriz" -SucursalCodigo S1 -Direccion "servidor-matriz,192.168.1.10" `
  -Organizacion "…" -RazonSocial "…" -IdentificadorFiscal "…" -ZonaHoraria America/Mexico_City `
  -PreciosConImpuesto si -AdminNombreAcceso admin -AdminNombre "…" -PrimeraPcNombre "Caja 1" -PrimeraPcTipo caja
```

Con un MySQL que ya existe: `--mysql existente --mysql-anfitrion HOST --mysql-puerto 3306 --mysql-admin-usuario root` y la contraseña en la variable de entorno `PLATAFORMA_MYSQL_ADMIN_CONTRASENA` (nunca como argumento). Solo se usa para crear la base y las dos cuentas (`plataforma_app` y `plataforma_mig`, ver «Dos cuentas de base de datos»); no se guarda. Las reinstalaciones ya no la piden. A una cuenta que **ya existe nunca se le cambia la contraseña** (IT-093): si no es la de esta instalación (por ejemplo, otra sucursal en el mismo MySQL, o se borró la carpeta con `--borrar-todo` y las cuentas siguieron en MySQL), el instalador se detiene sin cambiar nada en MySQL. Antes de crear nada comprueba qué tiene la base elegida (ver «Instalar sobre una base con datos»).

Si llega una señal del sistema (Ctrl+C, apagado, terminal cerrada), en Linux la instalación, el respaldo y la restauración limpian igual que ante un error: temporales en claro, la base que cargó una restauración inconclusa y lo que esta creó. Una actualización cortada a la mitad **no** se restaura sola (ver Recuperación). `kill -9` o un corte de luz no se pueden atrapar. En Windows la limpieza cubre errores y Ctrl+C, no el cierre forzado del proceso.

**Qué hace, en orden:** valida (administrador, sistema soportado, puerto libre) → genera las contraseñas → instala o prepara MySQL (base y usuario propios) → crea la autoridad local y el certificado → abre en el cortafuegos **solo el puerto elegido** (no lo desactiva) → instala el servicio, que **siempre** corre en «solo verificar» (ADR-014 D5: en operación normal el servidor no migra; si falta una migración, no arranca) → con el servicio detenido, aplica las migraciones con el comando **`migrar`** → crea la configuración inicial con **`primera-configuracion`** → arranca el servicio → comprueba que `GET /api/v1/core/salud` responde `ok` por HTTPS, por cada nombre y cada IP dados, que la aplicación web responde (también en rutas internas, con respaldo a `index.html`) y que el servicio queda configurado para arrancar con el sistema → muestra la **contraseña temporal del administrador** y **llama a `codigo-primera-pc`**, que entrega el código de activación (8 dígitos, un solo uso, 15 minutos). Ni la contraseña ni el código se escriben en el registro. Si el primer arranque falla, el instalador se detiene con el motivo; corregida la causa se vuelve a correr (es repetible).

Al terminar muestra la ruta de `autoridad-local.crt` y su **huella SHA-256**.

### Instalar sobre una base con datos (SPEC-INS-001 §5.1)

| En una instalación nueva, la base elegida | El instalador |
|---|---|
| no existe o está vacía | sigue |
| tiene datos de otra aplicación, o de otra sucursal | se niega; no cambia la base ni las cuentas |
| tiene datos de esta sucursal (mismo código **y** mismo identificador fiscal) | avisa y solo sigue con `--confirmo-base-con-datos` · `-ConfirmoBaseConDatos` |
| no se puede comprobar (conexión, o una cuenta que no ve todo su contenido) | se niega; no cambia nada |

La confirmación no salta las negativas. En un MySQL existente la comprobación usa la cuenta administradora (o la de migrar, si su contraseña ya está en `secretos/`). No pide nada: actualizar, reinstalar tras desinstalar y repetir una instalación que falló a medias, siempre que `configuracion/parametros-instalacion.env` de la carpeta sea de esa misma base y sucursal; ni la restauración, que ya exige base vacía.

Al confirmar sobre datos de esta sucursal: se conserva la organización registrada; si la base viene de otra carpeta, copie antes sus contraseñas y la llave maestra a `secretos/` (o use `restaurar`), porque a una cuenta existente no se le cambia la contraseña y lo cifrado no abre con otra llave. **Respaldo antes de migrar (DEC-212, N-01):** en una instalación nueva sobre una base que ya tiene datos (confirmada o repetida), el instalador la vuelca en `<carpeta>/respaldos/<fecha>-<proceso>-antes-de-instalar.sql.gz` antes de migrar y anuncia la ruta; si no puede respaldarla, no migra. Si la migración falla, devuelve la base desde ese respaldo (queda como estaba), dice dónde está y termina con error; corregida la causa, se repite. Ese archivo no se borra solo.

**Si la primera PC ya está activada,** la instalación queda hecha pero el último paso (código de activación) lo rechaza el servidor y el instalador termina con error. Repetirlo o cambiar `--primera-pc-nombre` no basta. Pida el código con `--confirmar`: `sudo <carpeta>/comando.sh codigo-primera-pc --nombre "Caja 2" --tipo caja --sucursal S1 --confirmar` (Windows: `<carpeta>\comando.ps1 codigo-primera-pc … --confirmar`).

**Aviso sobre la clave de recuperación:** ese error corta antes de mostrarla. Si en esa corrida se programó el respaldo por primera vez en la carpeta (con `--respaldo-destino` · `-RespaldoDestino`), la clave no se mostró y repetir el instalador tampoco la muestra. Borre `<carpeta>/secretos/respaldo.clave` (Windows: `<carpeta>\secretos\respaldo.clave.dpapi`) y repita el instalador con la misma versión y el destino, sin `--emitir-codigo`: genera una clave nueva, la muestra y respalda con ella. El respaldo hecho antes con la clave que no se mostró no se puede restaurar en otro equipo.

## Modos de instalación y códigos de salida (DEC-257, DEC-258)
En una instalación **nueva** se elige un modo: `--modo 1|2|3` (Windows `-Modo`). **1** base limpia; **2** base limpia con los catálogos del SAT; **3** base de
DEMOSTRACIÓN completa (datos ficticios, incluye el SAT; solo sobre base **vacía**; trae su propia organización, por lo que no admite `--organizacion`,
`--razon-social` ni los demás datos del negocio; la marca queda como demo, sin caducidad). Solo se acepta `1`, `2` o `3` exactos. Sin `--modo` y con terminal
aparece un menú numérico (sin opción por omisión; Enter vacío o una respuesta inválida repiten; fin de entrada = código 3); sin terminal se detiene (código 2).
Reinstalar y actualizar **nunca** preguntan ni cargan la demo y ignoran `--modo`; el SAT solo se recarga si la marca de la instalación dice `cargados`.
Si el SAT no se carga, la instalación continúa, la marca queda `pendientes` y al final un aviso trae el comando para repetir (código 4).

| Código | Significado |
|---|---|
| 0 | correcto |
| 1 | falló un paso ya iniciado |
| 2 | uso (parámetros o modo inválidos, sin terminal) |
| 3 | se niega sin cambiar nada (modo 3 sobre base con datos, paquete sin `demo/`, entrada cerrada en el menú) |
| 4 | instalada con aviso: catálogos del SAT pendientes |

Tras actualizar una instalación anterior (sin marca), ejecutar `comando.sh cargar-catalogos-fiscales <zip>` (Windows `comando.ps1`) si faltan los catálogos del SAT: la actualización solo los recarga con marca `cargados` (DEC-258).

`demo/instalar-demo.sh|ps1` es el modo 3 y conserva su interfaz. Pruebas: `pruebas/probar-modos-linux.sh` y `pruebas/probar-modos-windows.ps1`.

## Banderas de la demo (IT-589, DEC-269 y DEC-270)

Solo una instalación cuya marca es `tipo=demo` tiene `<carpeta>/wwwroot/banderas.json` (`{"banderas":{"taller":true,"fis":true}}`): la aplicación web lo lee
al arrancar y muestra taller y facturación; los permisos los sigue aplicando el servidor. `instalar` lo escribe o lo quita según la marca en cada corrida
(instalar, reinstalar, actualizar, restaurar) y `restablecer-limpia` lo quita. Sin el archivo valen las banderas compiladas.

## Restablecer una instalación demo a limpia (IT-487, DEC-257)
`restablecer-limpia.sh` (Windows `restablecer-limpia.ps1`, desde la carpeta del paquete, como administrador; `--carpeta` indica la instalación) convierte una
instalación **demo** en productiva **sin convertir datos: los borra**. Barreras: (1) solo si la marca de la instalación es `tipo=demo` (productiva, sin marca o
ilegible: código 3); (2) hay que escribir exactamente `RESTABLECER` (se pide con terminal; sin terminal, `--palabra RESTABLECER`; otra cosa: código 3);
(3) antes de borrar se hace un respaldo cifrado en `<carpeta>/respaldos-previos/` (la historia de la demo) y se **verifica**; si falla, no se borra nada (código 1).
Luego recrea la base configurada (nunca otra) con migraciones y catálogos del SAT, la marca productiva y arranca el servicio. Queda **sin organización**: con
`--organizacion --razon-social --identificador-fiscal --sucursal-codigo --sucursal-nombre --zona-horaria --precios-con-impuesto --admin-nombre-acceso --admin-nombre`
corre la primera configuración; sin ellos imprime el comando. Si el SAT falla: código 4, marca `pendientes` y aviso con el comando para repetir. Si algo falla
después de borrar, queda `restablecer-en-curso` y el mensaje lo dice: repetir el comando (con la palabra) continúa con el mismo respaldo. Si la instalación no
tenía clave de recuperación, se muestra una sola vez la del respaldo: guárdela fuera del servidor. El respaldo previo nunca se borra solo.

## Confianza en las PCs (HTTPS)

Una PC solo abre la aplicación sin advertencias, y solo puede activarse con su par de claves (contexto seguro), si confía en la autoridad local. Copie **solo** `autoridad-local.crt` (en `<carpeta>/pki/`) a la PC —nunca el contenido de `secretos/`— y corra, como administrador, el guion de su sistema; compare la huella con la que mostró el instalador:

- **Windows:** `.\confiar-pc.ps1 -Archivo .\autoridad-local.crt -Huella "AA:BB:…"` (instala el certificado en «Entidades de certificación raíz de confianza» de la máquina).
- **Linux:** `sudo ./confiar-pc.sh autoridad-local.crt --huella AA:BB:…` (usa `update-ca-certificates` o `update-ca-trust`; agrega también la base de navegadores del usuario si existe `certutil`).

Los guiones se niegan si el archivo no es una autoridad, si trae una llave privada o si la huella no coincide. En Linux, además, el archivo debe traer **un solo certificado** en formato PEM, y se instala solo ese certificado, no el archivo recibido. Los nombres e IP de `--direccion` deben ser con los que se abre la aplicación; si cambia la dirección, reinstale con la nueva y se emite otro certificado. Si la autoridad admite la dirección nueva (ver «Autoridad local y sus nombres»), la autoridad no cambia y las PCs no repiten nada. **Firefox** usa su propio almacén: en `about:config` ponga `security.enterprise_roots.enabled` en `true`, o importe la autoridad en Ajustes → Certificados. Las tabletas y teléfonos no se cubren aquí.

## Central en red local: confiar-central

Cuando el central está en la red local (o en una VPN) y su certificado lo firma su propia autoridad, la sucursal tiene que confiar en esa autoridad **solo para el enlace** (SPEC-INS-001 §2, DEC-342). `confiar-central` la guarda en `<carpeta>/pki/autoridad-central.crt` y **no toca el almacén de certificados del sistema** (no lo confunda con `confiar-pc`, que es para las PCs que abren la aplicación). Se corre en el servidor de la sucursal, ya instalado, con `sudo` en Linux o como administrador en Windows:

```bash
sudo ./confiar-central.sh --archivo autoridad-central.crt --huella AA:BB:… --nombre <nombre-del-central> --ip-central <ip-del-central>
sudo ./confiar-central.sh --probar --url https://<nombre-del-central>
sudo ./confiar-central.sh --quitar AA:BB:…
```

```powershell
.\confiar-central.ps1 -Archivo .\autoridad-central.crt -Huella "AA:BB:…" -Nombre <nombre-del-central> -IpCentral <ip-del-central>
.\confiar-central.ps1 -Probar -Url https://<nombre-del-central>
.\confiar-central.ps1 -Quitar "AA:BB:…"
```

| Opción (Linux · Windows) | Qué es |
|---|---|
| `--archivo` · `-Archivo` | Certificado de la autoridad del central (`autoridad-central.crt`). Puede llegar por cualquier medio |
| `--huella` · `-Huella` | Huella SHA-256 completa que muestra el central. Es obligatoria y debe llegar por **otro** medio que el archivo (en papel o por teléfono). Se ignoran espacios, dos puntos, mayúsculas y el prefijo `SHA256:` |
| `--nombre` · `-Nombre` | Nombre del central, el mismo con el que se instaló |
| `--ip-certificado` · `-IpCertificado` | La IP que el central incluyó con `--ip`, si la incluyó |
| `--ip-central` · `-IpCentral` | IPv4 por la que **esta** sucursal llega al central (local, de la VPN o del router); es la que se escribe en `hosts` |
| `--puerto` · `-Puerto` | Puerto por el que se llega (443 por omisión) |
| `--carpeta` · `-Carpeta` | Carpeta de la instalación (`/opt/plataforma` · `C:\Plataforma` por omisión) |
| `--probar --url` · `-Probar -Url` | No cambia nada: dice PASA o FALLA en cuatro pasos. Sirve también con un central público |
| `--quitar H` · `-Quitar H` | Retira la autoridad con esa huella; si no queda ninguna, también la línea de `hosts` |

- **Se niega sin cambiar nada** si la huella no coincide, si el archivo no es una autoridad raíz vigente limitada exactamente al nombre y a la IP dados, o si trae una llave privada.
- **`hosts`:** solo lo escribe con `--ip-central` y si el nombre no resuelve ya; si resuelve a otra IP, se niega. La línea lleva la marca `# plataforma confiar-central <carpeta>` y, al repetir con otra IP, se corrige.
- **Reinicia el servicio** de la sucursal si está en marcha (corte de segundos).
- **`--probar`** comprueba, en orden: (1) el nombre resuelve, (2) el puerto responde, (3) el certificado es válido según la autoridad guardada (o según el sistema, si no hay ninguna) y (4) la salud responde `modo=central`. En Linux necesita `sudo` para ver la autoridad guardada.
- **Cambio de autoridad del central:** repetir con la nueva la agrega sin quitar la anterior (dos como máximo); cuando el central ya use la nueva, retire la anterior con `--quitar`.
- **Códigos de salida:** 0 correcto; 1 algo falló: la prueba de salud (la autoridad queda guardada), una escritura o el reinicio del servicio (en `--probar`, algún paso o falta de permisos); 2 uso; 3 se niega sin cambiar nada.

Después, enlace la sucursal con `comando … enlazar-central` (ver «Primera configuración y comandos del servidor»), con el puerto en la URL si no es 443. La autoridad guardada viaja en el respaldo y se restaura con él; **la línea de `hosts` no**, y desinstalar la quita. Tras reinstalar o restaurar, si el nombre del central no resuelve, repita `confiar-central` con `--ip-central` · `-IpCentral`.

## Autoridad local y sus nombres (DEC-212, N-03)

La autoridad que crea el instalador (`pki/autoridad-local.crt`, 10 años) lleva una **restricción de nombres** crítica: las PCs que confían en ella solo aceptan certificados que emita para

- los nombres dados en `--direccion` · `-Direccion` y `localhost`;
- las IP de los rangos locales: `10.0.0.0/8`, `172.16.0.0/12`, `192.168.0.0/16`, `127.0.0.0/8` y `::1`;
- las IP dadas en `--direccion` que estén fuera de esos rangos (cada una sola).

La lista queda en `pki/autoridad-local.nombres`. Cambiar la IP del servidor dentro de los rangos locales no cambia nada. Un **nombre nuevo** (o una IP pública nueva) no cabe: el instalador se niega sin cambiar nada y lo dice. Entonces:

1. Corra el instalador con la dirección nueva y `--renovar-autoridad` · `-RenovarAutoridad`. Crea una autoridad nueva (la anterior y su llave se borran), emite el certificado del servidor y reinicia el servicio. Avisa en la salida.
2. En **cada PC** corra otra vez `confiar-pc` con el `autoridad-local.crt` nuevo y su huella. Hasta hacerlo, esa PC no abre la aplicación con confianza. Puede quitar la autoridad anterior del almacén de la PC (Windows: `certlm.msc`, «Entidades de certificación raíz de confianza», la de huella anterior; Linux: el archivo `plataforma-<huella>.crt` en el almacén y `update-ca-certificates`).

**Instalaciones hechas antes de DEC-212:** su autoridad no tiene restricción (las PCs confían en ella para cualquier sitio) y no hay `autoridad-local.nombres`. El instalador **no la reemplaza solo**: la conserva y al terminar avisa «se creó sin límite de nombres». Para limitarla siga los dos pasos de arriba cuando se pueda pasar por cada PC. Mientras tanto la instalación sigue funcionando igual.

**Restaurar en otro equipo** (`restaurar`) devuelve la misma autoridad y su lista: use los mismos nombres; la IP puede cambiar dentro de los rangos locales. Para cambiar de nombre, restaure con el anterior y después corra el instalador con el nuevo y `--renovar-autoridad`.

## Vigencia y renovación del certificado del servidor

| Qué | Vigencia | Quién lo renueva |
|---|---|---|
| Certificado del servidor (`pki/servidor.crt` y `servidor.pfx`) | 730 días desde que se emite | **Una tarea diaria del sistema** (DEC-314, ADR-018 decisión 9), cuando faltan menos de 60 días. El instalador también lo emite si falta, si cambió la dirección o si faltan menos de 30 días |
| Autoridad local (`pki/autoridad-local.crt`, la que confían las PCs) | 10 años | El instalador no la renueva |

**Una tarea diaria (SYSTEM en Windows, root en Linux) emite un certificado nuevo de 730 días cuando al vigente le quedan menos de 60.** Usa la misma autoridad local y los mismos nombres: las PCs no repiten `confiar-pc`. Con 60 días o más no toca nada. No reinicia el servicio: este toma el archivo nuevo por su cuenta (IT-847). Solo la tarea lee la llave de la autoridad; el servicio web nunca. El aviso amarillo a 30 días (DEC-214) solo aparece si la renovación lleva un mes fallando: revise el registro de la tarea. Cada corrida del instalador termina diciendo «Certificado del servidor vigente hasta el AAAA-MM-DD» y la fecha de la autoridad, y `GET /core/respaldos/estado` entrega el vencimiento.

Ver la última corrida de la tarea (cambie la carpeta y el nombre del servicio si no usa los de omisión; el registro dice la fecha, los días que quedaban y qué hizo):

- **Linux:** `sudo tail -n 5 /opt/plataforma/registro/renovar-certificado.log` y `systemctl status plataforma-renovar-certificado.service` (el temporizador: `systemctl list-timers plataforma-renovar-certificado.timer`).
- **Windows** (PowerShell como administrador): `Get-Content C:\Plataforma\registro\renovar-certificado.log -Tail 5` y `Get-ScheduledTaskInfo -TaskName plataforma-renovar-certificado` (`LastRunTime` y `LastTaskResult`; 0 es correcto).

Consultar la fecha de vencimiento en el servidor:

- **Linux:** `sudo openssl x509 -in /opt/plataforma/pki/servidor.crt -noout -enddate`
- **Windows** (PowerShell como administrador): `([Security.Cryptography.X509Certificates.X509Certificate2]::new('C:\Plataforma\pki\servidor.crt')).NotAfter`

Si la tarea falla (la salida es distinta de 0 y el registro lo dice), el certificado vigente no se toca. Para forzarla: `sudo systemctl start plataforma-renovar-certificado.service` (Linux) o `Start-ScheduledTask -TaskName plataforma-renovar-certificado` (Windows).

**Renovar a mano con el instalador (respaldo si la tarea no pudo):**

1. Hágalo fuera del horario de operación: al emitirse el certificado nuevo el servicio **se reinicia**.
2. Use el paquete de la **misma versión instalada** (`<carpeta>/VERSION`); conviene guardarlo. Con una versión más nueva también se renueva, pero es una actualización (ver «Reinstalar y actualizar»).
3. Corra `instalar` desde la carpeta del paquete con los datos de siempre; están en `<carpeta>/configuracion/parametros-instalacion.env`. Dé la **misma** `--direccion` · `-Direccion` y, si no son los de omisión, la misma carpeta, nombre de servicio, base y datos de MySQL. Con más de 30 días de vigencia esta corrida no renueva el certificado (la tarea sí, desde los 60).
4. La salida debe decir «Emitiendo el certificado del servidor». Vuelva a consultar la fecha y abra la aplicación desde una PC.

La autoridad no cambia (salvo con `--renovar-autoridad`, ver «Autoridad local y sus nombres»). Si el certificado ya venció, el procedimiento es el mismo. No se emite otro código de activación (salvo con `--emitir-codigo` · `-EmitirCodigo`). Desinstalar quita la tarea; reinstalar no la duplica.

## Sucursal en servidor público (`--red publico`; IT-1268, DEC-342)

Solo en **Linux**. La sucursal va en un servidor con IP pública (un VPS) con certificado público renovado solo y **sin proxy delante**: Kestrel sigue sirviendo el 443 y recibe directo el certificado del equipo (ADR-018). La sucursal en Windows no tiene este modo: `-Red publico` sale con 2.

**Lo que cambia para el negocio:** **sin internet, las PC de este servidor no venden.** Una sucursal en red local sí vende sin internet; esta no. Para un mostrador se recomienda la red local. El instalador pide escribir `SIN INTERNET NO SE VENDE` (o `--confirmo-sin-internet "SIN INTERNET NO SE VENDE"`).

```
sudo ./instalar.sh --red publico --direccion sucursal.ejemplo.mx --correo-certificado operador@ejemplo.mx \
     --permitir-desde 203.0.113.7,198.51.100.0/24,2001:db8::/32 [datos del negocio y el resto de las opciones de siempre]
```

**Controles que no se saltan** (si falta uno, sale con **3** sin cambiar nada; ninguna opción lo omite):
- `--permitir-desde` es **obligatoria**: la lista de IP o rangos (IPv4 e IPv6) que pueden llegar al 443. No admite `0.0.0.0/0` ni `::/0`. La **VPN o las IP fijas son del cliente**: si las PC tienen IP que cambian, use VPN en vez de ampliar la lista.
- **ufw activo** y negando por omisión la entrada, **con IPv6 cubierto** (`IPV6=yes` en `/etc/default/ufw`), y **sin** una regla previa que abra el 443 a cualquiera. El instalador **no activa** el cortafuegos: si está apagado, se niega y dice cómo (permita antes el SSH: `ufw allow from <su IP> to any port 22 proto tcp; ufw default deny incoming; ufw enable`). **De momento solo se admite ufw** (firewalld, nftables o iptables a mano no se pueden comprobar y se niegan).
- `--direccion` lleva **un solo dominio público** que resuelva a una **IP pública de este equipo** (no una IP, ni `localhost`, ni `.local`). `--correo-certificado` es obligatorio. El puerto es el 443.
- El 80 queda abierto en el cortafuegos solo para el emisor de certificados (Let's Encrypt no publica desde qué IP valida). **En el 80 solo contesta el emisor**: atiende la validación y a todo lo demás responde 404 vacío; ni la aplicación ni la API contestan ahí.
- El modo 3 (demostración) no se instala en `publico`.

**Qué se instala:** un Caddy aparte (`<carpeta>/emisor`, usuario `<servicio>-emisor`) que **solo** obtiene y renueva el certificado, por el puerto 80; una tarea de root (`<servicio>-certificado-publico.timer`, cada hora) que lo convierte en `pki/servidor.pfx` con **la hoja y su intermedio**, que el servidor toma sin reiniciar. **No hay autoridad local ni `confiar-pc`**: las PC abren `https://<dominio>` sin advertencia; el equipo autorizado sigue siendo la barrera principal (las contraseñas de mostrador son de 4 a 8 caracteres). Si la renovación falla, el servidor conserva el certificado vigente y, cuando le quedan **menos de 14 días**, la tarea falla y deja el aviso en `registro/alertas.log` (revise también `journalctl -u <servicio>-emisor`).

**Al volver de público a local (`--cambiar-red`), el 443 se reabre como en `local`: a todo el que llegue al equipo, no solo a la lista permitida.** Las reglas por rango anteriores y la del 80 no se quitan solas; revíselas con `ufw status` y ciérrelas si ya no hacen falta. **Acortar la lista:** al repetir con una `--permitir-desde` más corta, el instalador quita las reglas propias de los rangos que ya no están (nunca las ajenas).

**Repetir y cambiar de red:** repetir sin `--red` conserva lo instalado, con la lista y el correo guardados. Una sucursal instalada **antes** de esta versión (sin `RED` guardada) sigue como `local`. Cambiar de una red a otra exige `--cambiar-red`; **de local a público hay que autorizar de nuevo cada PC**, porque su llave pertenece a la dirección anterior (ADR-016 §4), y en las PC con certificado repetir el guion de autorizar (la política del navegador es por dirección, ADR-018). El servicio se reinicia en ese paso. De público a local se detienen el emisor y la tarea; las reglas de ufw que se abrieron se dejan (son más estrictas) y se cierran con `desinstalar.sh`.

**Límites:** `restaurar.sh` reinstala como `local`; para una restauración en público se pasan las opciones de red al instalador a mano. Let's Encrypt, el DNS y un VPS reales se comprueban a mano, con acta, en la primera instalación: la CI usa un emisor de prueba (Pebble) cuya raíz solo vale ahí (`--acme-url` y `--acme-raiz` son para esas pruebas). Prueba: `pruebas/probar-sucursal-publica-linux.sh`.

## Dos cuentas de base de datos (IT-055)

El instalador crea **dos cuentas** en MySQL para la base de la sucursal (modelo-fisico.md §6, BR-INV-001, BR-CORE-003):

| Cuenta | Para qué | Privilegios |
|---|---|---|
| `plataforma_app` (operar) | La usa **el servicio** | Solo datos, **tabla por tabla**: `SELECT`, y `INSERT`, `UPDATE` o `DELETE` donde el módulo los declara. Nunca estructura, ni permisos, ni otra base. En `core_bitacora` e `inv_movimiento` solo `SELECT` e `INSERT`: MySQL niega editarlas o borrarlas |
| `plataforma_mig` (migrar) | Los comandos `migrar` y `primera-configuracion`, y el respaldo y la restauración | Todo sobre la base de la sucursal, con `GRANT OPTION` |

Las contraseñas son al azar y se guardan con la misma protección de siempre (`secretos/mysql-aplicacion.clave` y `secretos/mysql-migracion.clave`; DPAPI en Windows). El **servicio no lleva la contraseña de migrar**: la cadena de migrar vive en `secretos/migrar.env` (solo `root` o Administradores) y `comando.sh` / `comando.ps1` la cargan únicamente para `migrar` y `primera-configuracion`. Los privilegios de `plataforma_app` los concede el comando `migrar` **al terminar de migrar**, a partir de la declaración de tablas de cada módulo; repetirlo no cambia nada, y si una migración falla no se quita nada a la versión anterior. A nivel de base solo se concede `LOCK TABLES`.

**Actualizar una instalación de una sola cuenta:** el instalador crea `plataforma_mig` y `migrar` le quita a `plataforma_app` su privilegio a nivel de base y le deja los de tabla. Con **MySQL existente** esta vez hace falta el administrador (`--mysql-admin-usuario` y `PLATAFORMA_MYSQL_ADMIN_CONTRASENA`), una sola vez. Si la actualización falla y se restaura la versión anterior: si **era de una sola cuenta** (no tenía `secretos/migrar.env` antes de empezar, o existe la marca `secretos/una-cuenta`), `plataforma_app` recupera sus privilegios a nivel de base para que esa versión funcione y la siguiente actualización vuelve a dejarlos por tabla; si **ya era de dos cuentas**, no se le da nada más: el instalador corre `migrar` con la versión restaurada y los privilegios quedan como esa versión los declara. Si ese paso falla, el instalador lo dice como error, no reinicia el servicio y remite a Recuperación. La marca `secretos/una-cuenta` la deja el instalador antes de crear `migrar.env`, se conserva al restaurar (así un segundo intento fallido, aunque `migrar` ya haya limitado la cuenta, vuelve a darle a esa versión sus privilegios) y se borra solo cuando una actualización termina bien; una instalación nueva nunca la deja. Si la ve en una instalación que ya funciona con dos cuentas (corte de luz justo al terminar), bórrela a mano. Repetir la actualización no cambia nada.

**Guion bajo en el nombre de la base (IN-5).** En `GRANT` y `REVOKE` a nivel de base, MySQL toma `_` como comodín: un permiso sobre `mi_base` alcanza también a `miXbase`. El instalador y `migrar` lo escriben escapado (`mi\_base`), salvo que el MySQL tenga `partial_revokes=ON`, donde el nombre ya es literal. No cambie `partial_revokes` en una instalación hecha sin volver a conceder los permisos. El nombre por omisión, `plataforma`, no lleva guion bajo y no le afecta nada de esto.

**Instalaciones anteriores a esta corrección, con guion bajo en el nombre:** `plataforma_app` pasa sola al nombre escapado en la siguiente actualización (la hace `migrar`, o el instalador al pasar de una cuenta a dos), sin quedarse sin permisos. `plataforma_mig` conserva el permiso sin escapar y todo sigue funcionando; para cerrarlo, **después de haber actualizado**, quien administra MySQL ejecuta, por cada anfitrión de la cuenta (`SELECT Host FROM mysql.user WHERE User='plataforma_mig'`) y cambiando `mi_base` por su base, en este orden:

```sql
GRANT ALL PRIVILEGES ON `mi\_base`.* TO 'plataforma_mig'@'localhost' WITH GRANT OPTION;
REVOKE ALL PRIVILEGES ON `mi_base`.* FROM 'plataforma_mig'@'localhost';
REVOKE GRANT OPTION ON `mi_base`.* FROM 'plataforma_mig'@'localhost';
```

Compruebe con `SHOW GRANTS FOR 'plataforma_mig'@'localhost'` que solo queda la forma escapada.

**Riesgo aceptado: `LOCK TABLES` a nivel de base.** MySQL exige `UPDATE`, `DELETE` o `LOCK TABLES` para `SELECT ... FOR UPDATE`; en lugar de dar `UPDATE` a tablas que nadie edita (movimientos, recepciones, bitácora), `plataforma_app` recibe `LOCK TABLES` sobre su base. Con él puede **bloquear** tablas, pero no leer, cambiar ni borrar nada por sí solo: `UPDATE` y `DELETE` sobre `inv_movimiento` y `core_bitacora` siguen negados (lo comprueban las pruebas de los instaladores).

**Protección de `migrar.env` (contiene la contraseña de la cuenta de migrar):** en Linux es `<carpeta>/secretos/migrar.env`, modo 600, dueño `root`, en una carpeta 700; el servicio no lo lee y `comando.sh` (700, `root`) lo carga con `sudo` solo para `migrar` y `primera-configuracion`. En Windows es `<carpeta>\secretos\migrar.env` con ACL solo para SYSTEM y Administradores (`icacls`, sin herencia), y `comando.ps1` lo lee solo para esos dos comandos; la contraseña está en claro dentro del archivo (no hay DPAPI para esta cadena porque la lee un proceso distinto del instalador), por lo que quien sea Administrador del equipo puede leerla. Los respaldos del equipo no deben incluir `secretos/`. Nunca va al registro, al paquete ni al entorno del servicio.

## Clave pública de versiones (IT-516, DEC-261)

El central firma cada versión que publica (SPEC-SYN-002 §8.5) y la sucursal solo activa las que verifica con la clave **pública** de esa pareja. Sin ella la sucursal se instala y opera igual, pero **rechaza toda versión**; el instalador lo dice al terminar.

**En el central, una sola vez** (nunca en el repositorio ni en el paquete):

```bash
( umask 077; openssl genpkey -algorithm EC -pkeyopt ec_paramgen_curve:P-256 -out firma-versiones.pem )   # PRIVADA: no sale del central
openssl pkey -in firma-versiones.pem -pubout -out firma-versiones.pub                                    # PÚBLICA: se copia a cada sucursal
openssl pkey -pubin -in firma-versiones.pub -outform DER | sha256sum                                     # huella para comparar
```

El servidor central lee la privada del archivo indicado en `Plataforma__Sincronizacion__Versiones__ArchivoDeClaveDeFirma` (el usuario del servicio debe poder leerlo, nadie más). Guarde una copia fuera del central: si se pierde, hay que generar otra pareja y poner la pública nueva en todas las sucursales.

**En cada sucursal**, al instalarla o después (repitiendo el instalador con los datos de siempre):

- Linux: `sudo ./instalar.sh … --clave-publica-versiones /ruta/firma-versiones.pub`
- Windows: `.\instalar.ps1 … -ClavePublicaVersiones C:\ruta\firma-versiones.pub`

Compare la huella SHA-256 que muestra el instalador con la del central. La clave queda en `pki/versiones-central.pub` y en la configuración del servicio (`Plataforma__Sincronizacion__Versiones__ClavePublicaDeFirma`); reinstalar, actualizar y restaurar un respaldo la conservan, y dar otro archivo la reemplaza. El instalador rechaza, sin cambiar nada, un archivo con la llave privada o que no sea una pública ECDSA P-256. El modo 3 (demostración) no la admite.

## Reinstalar y actualizar

Al reinstalar o actualizar, **el puerto y las opciones de respaldo que se omitan son los instalados** (DEC-209): salen de `configuracion/parametros-instalacion.env`, y lo que se dé expresamente los cambia. Si no se pueden leer (falta el archivo, falta una clave o su valor no es válido), el instalador se detiene sin cambiar nada y dice qué opciones dar (`--respaldo-destino ""` · `-RespaldoDestino ''` si no hay respaldo programado). Un destino conservado que en ese momento no esté disponible no detiene la actualización: se conserva y se avisa.

Correr el instalador con **la misma versión** y las mismas opciones no cambia nada: ni archivos, ni certificado, ni contraseñas, ni datos, ni reinicia el servicio, y no emite otro código (con `--emitir-codigo` sí; ver abajo). La excepción es el certificado del servidor cuando toca renovarlo (ver «Vigencia y renovación del certificado del servidor»). Con **otra versión**:

1. respaldo previo de la base (`<carpeta>/respaldos/AAAAMMDD-HHMMSS-v<versión anterior>.sql.gz`); si falla, no se cambia nada;
2. los archivos de la versión anterior pasan a `<carpeta>/previa/`;
3. con el servicio detenido, el comando `migrar` aplica las migraciones y el servicio arranca en «solo verificar»;
4. **si algo falla** (migración rota, el servidor no arranca, la verificación no pasa) el instalador detiene el servicio, **restaura los archivos y la base del respaldo**, arranca la versión anterior, la verifica y termina con error explicando qué pasó.

Una misma versión con contenido distinto se rechaza: cambie el número de versión. De estos respaldos previos se conservan **los 3 últimos** (DEC-209): al terminar bien una actualización se borran los más viejos, y el recién hecho nunca se borra. Una actualización fallida no borra ninguno. Los volcados `…-antes-de-recuperar.sql.gz` y `…-antes-de-volver-atras.sql.gz` (ver Recuperación) no cuentan ni se borran solos. No sustituyen al respaldo programado de la sección siguiente.

**Sucursal enlazada con un central (IT-836):** central y sucursal se actualizan juntos. Actualice ambos; hasta entonces la conciliación diaria puede alertar, porque una versión manda totales que la otra no calcula. Actualizar no quita de inmediato una alerta ya marcada: la sucursal repite el día en alerta a las 24 horas de su último intento y, cuando todos sus días cuadran, la alerta se apaga sola. Las alertas de identidad y de secuencia no se apagan así.

## Respaldo programado y restauración (SPEC-INS-001 §2.1, DEC-121)

Un respaldo completo **al día**, a la hora que se elija (02:00 por omisión), conservado **14 días**; nunca se borra el último respaldo correcto. Contenido: la base de datos, los archivos adjuntos (`<carpeta>/archivos`), la configuración y los secretos. Se programa con el instalador (también en una instalación que ya existe: se corre de nuevo con los parámetros nuevos, con la misma versión no cambia nada más):

```bash
sudo ./instalar.sh <los parámetros de siempre> --respaldo-destino /mnt/disco-respaldos --respaldo-hora 02:00 --respaldo-dias 14
```
```powershell
.\instalar.ps1 <los parámetros de siempre> -RespaldoDestino E:\respaldos -RespaldoHora 02:00 -RespaldoDias 14
```

- **Destino:** una carpeta en **otra unidad de disco**, un disco externo o un recurso de red, ya conectada. El instalador se niega si está en el mismo volumen que los datos (un respaldo ahí no protege contra la falla del disco; DEC-121) y la ejecución diaria también. Se compara el volumen **real**, no la letra o la ruta: en Windows se resuelven uniones (junction), vínculos, `subst`, carpetas donde está montado otro disco, unidades de red que apuntan a este equipo y `\\localhost\c$`; en Linux, el sistema de archivos (`stat`). **Límite en btrfs (Linux):** sus subvolúmenes de un mismo disco se ven como volúmenes distintos y el instalador no puede saber que comparten el disco: ponga el destino en otro disco físico, no en otro subvolumen. Una unidad dentro del mismo equipo no protege contra robo, incendio, descarga eléctrica o un virus que cifre todo el equipo: se recomienda un disco externo o un recurso de red, y conservar además una copia fuera del local (NFR-RES-02).
- **Clave de recuperación:** se genera una vez y **se muestra una sola vez** al terminar (64 caracteres en grupos de 8). Guárdela **fuera del servidor** (papel en lugar seguro, gestor de contraseñas). Sin ella un respaldo no se puede restaurar en otro equipo. El servidor conserva una copia protegida (`secretos/respaldo.clave`, 600; en Windows `respaldo.clave.dpapi`) solo para cifrar los respaldos diarios: esa copia no viaja en el respaldo, ni queda en el destino ni en los registros.
- **Cifrado:** AES-256 con una etiqueta de autenticación HMAC-SHA256 (cifrar y luego autenticar), con OpenSSL en Linux y .NET en Windows (formato idéntico, ver `linux/lib/cifrado.sh`); no se incluye ningún paquete adicional. Un respaldo truncado, alterado o con otra clave se rechaza.
- **Verificación:** al terminar, el respaldo escrito en el destino se vuelve a descifrar y se comprueba (manifiesto de sumas SHA-256, volcado completo). Solo entonces cuenta como correcto y se hace la conservación; si algo falla se registra como fallido, no se deja un archivo a medias y no se borra nada.
- **Registro y semáforo:** cada ejecución informa al servidor con `registrar-respaldo --resultado correcto|fallido --inicio <ISO 8601> --fin <ISO 8601> [--detalle <texto>]` (el servidor guarda la ejecución de la tarea `respaldo`; el semáforo pasa a rojo si falló o tiene más de 26 horas). Si el servidor no pudo recibirlo, el resultado queda en `registro/respaldo-pendiente.txt` y se reintenta en el siguiente respaldo. Registro local: `registro/respaldo.log` (nunca lleva la clave).
- **Programación:** temporizador de systemd `<servicio>-respaldo.timer` (con `Persistent=true`: si el equipo estaba apagado a esa hora, respalda al encenderse) · tarea del Programador de tareas `<servicio>-respaldo` (cuenta SYSTEM, `StartWhenAvailable`). A mano: `sudo <carpeta>/respaldo.sh` · `powershell -File <carpeta>\respaldo.ps1`. Comprobar un respaldo sin restaurar: `PLATAFORMA_CLAVE_RECUPERACION=… sudo <carpeta>/respaldo.sh --verificar ARCHIVO` · `respaldo.ps1 -Verificar ARCHIVO`.
- **Conservación:** el nombre es `plataforma-<servicio>-<sucursal>-AAAAMMDD-HHMMSS.respaldo` y la conservación se calcula **por servicio y sucursal**: dos sucursales pueden compartir destino sin tocarse (aunque un código sea prefijo del otro, `S1` y `S10`). Se borran los de más de N días (por la fecha del nombre) solo después de un respaldo correcto y **dejando siempre los 7 más recientes**, pasen o no de N días (protege de un salto del reloj hacia adelante; por tanto el último respaldo correcto nunca se borra). Los archivos del destino que no son respaldos o son de otro servicio o sucursal no se tocan.
- **Cortes y actualizaciones:** el instalador toma el mismo candado que el respaldo (`datos/respaldo.lock`, espera de hasta 30 minutos) para actualizar y reemplaza los guiones del respaldo con un archivo nuevo. Al iniciar, el respaldo borra, con el candado tomado, los temporales en claro que dejó un corte de luz.
- **Enlaces y uniones en Windows (IT-728):** el respaldo, la restauración, el restablecimiento y la desinstalación con borrado total **no siguen** uniones (junction), vínculos simbólicos ni puntos de reanálisis dentro de `datos` y `archivos`. Tres consecuencias para quien opera el equipo: (1) la carpeta temporal del respaldo en Windows está fuera de `datos`, en `<carpeta de instalación>\respaldo-tmp-<id>`, solo con acceso de SYSTEM y administradores, y se borra al terminar (si queda una tras un corte de luz, el siguiente respaldo la limpia); (2) si dentro de `archivos` hay un enlace o unión, **no se copia al respaldo**: se omite y queda anotado en `registro\respaldo.log` (nunca con el contenido); un archivo con más de un nombre (vínculo físico) también se omite; (3) si `datos\mysql` es una unión o un vínculo, la reinstalación **se niega** con un mensaje claro y no escribe ni borra nada: reemplácela por una carpeta normal. Si en `datos` aparece un resto `respaldo-*` que no dejó el respaldo (sin su protección de acceso), no se toca y se anota en el registro.

**Restaurar en un equipo nuevo** (sin instalación en la carpeta): descomprima el paquete de la **misma versión** (o una posterior), tenga a mano el respaldo y la clave de recuperación, y corra como administrador:

```bash
sudo PLATAFORMA_CLAVE_RECUPERACION='XXXXXXXX-…' ./restaurar.sh --respaldo /mnt/disco-respaldos/plataforma-plataforma-sucursal-20261201-020000.respaldo
```
```powershell
$env:PLATAFORMA_CLAVE_RECUPERACION = 'XXXXXXXX-…'; .\restaurar.ps1 -Respaldo E:\respaldos\plataforma-PlataformaSucursal-20261201-020000.respaldo
```

La clave también puede ir en un archivo (`--clave-archivo` · `-ClaveArchivo`) o teclearse cuando se pide; **nunca como argumento**. El guion verifica y abre el respaldo (si no se puede, no cambia nada), se niega si el paquete es **más viejo** que la versión del respaldo (use la misma o una posterior) o si la carpeta ya tiene contenido o el servicio ya existe (una instalación previa nunca se toca),  devuelve los secretos, la autoridad local (las PCs siguen confiando) y los archivos, reinstala con los datos de la sucursal que trae el respaldo (se pueden cambiar con las opciones del instalador: `--carpeta`, `--puerto`, `--direccion`, `--mysql…`, `--respaldo-destino`), carga la base, aplica las migraciones pendientes, emite de nuevo el certificado del servidor para los nombres de ese equipo y comprueba la salud. Si la restauración falla a la mitad, quita solo lo que ella creó y se puede repetir. No crea otro administrador ni otro código de activación: los usuarios y las PCs activadas son los del respaldo. El equipo restaurado vuelve a programar su respaldo con la misma clave.

**Época de sincronización (SPEC-SYN-002 §8.9; IT-618):** tras cargar la base y migrar, y antes de arrancar el servicio, el instalador corre `comando nueva-epoca` (sin red). Sube la época del enlace con el central, pasa los eventos pendientes del respaldo a la época nueva, renumerados desde 1, y quita el envío detenido; sin enlace no hace nada. El central adopta la época nueva en la primera llamada y desde entonces rechaza (409 `syn.lote.epoca`) al servidor viejo si alguien lo enciende. Si falla, la restauración se detiene sin arrancar el servicio, quita lo que creó y se puede repetir. **Restaurar dos veces el mismo respaldo** repetiría la época: fíjela con `sudo <carpeta>/comando.sh nueva-epoca --epoca N`, con N mayor que la que el central rechazó (`epocaVigente` + 1). **Folios:** el respaldo no tiene lo vendido después de él; hasta que exista la recuperación desde el central (§8.9 puntos 3 y 4) los folios siguientes pueden repetir folios ya impresos: el guion lo avisa.

**Recuperar lo perdido (SPEC-SYN-002 §8.9 punto 3; IT-649):** con red y después de `nueva-epoca`, `sudo <carpeta>/comando.sh recuperar-del-central` envía un latido (el central adopta la época) y baja del central, por páginas, los eventos que el respaldo no tenía. Los guarda en la bandeja de entrada de la sucursal sin aplicarlos (aplicarlos y los folios vienen después) y sin volver a subirlos. Sin enlace o sin época nueva no hace nada (sale con 0). Si la red falla o llega un evento que no es de esta sucursal, sale con 1: lo ya guardado se queda y repetir el comando sigue desde ahí sin duplicar. Hoy no lo corre el guion de restauración: es a mano.
**Aplicar lo recuperado (IT-912):** `comando.sh aplicar-recuperacion` (Windows: `comando.ps1`) aplica en orden lo que `recuperar-del-central` guardó; cada operación entra completa o no entra; sale con 0 si quedó todo y con 1 si algo quedó en revisión o se interrumpió (repetirlo lo reintenta); avisa, sin contarlo como error, de lo que no se restaura a propósito (lo fiscal, DEC-310; el registro de PCs); avanza las series de folios al máximo recuperado más 100. Si hay que saltar folios, sale con 3 sin aplicar nada y deja el salto propuesto. **El salto se firma antes de hacerse:** una persona entra a Administración → Saltos de folios y pide la firma; otra la da con su contraseña (gerente de sucursal o administrador de empresa; quien pide no firma). Después repita con `--confirmar-salto-de-folios --operador <nombre> --motivo <texto>`, que queda en bitácora (hasta 100 y 500 caracteres); solo se salta exactamente lo firmado y, si el salto cambió, hace falta otra firma. Conviene que quien corre el comando sea quien pidió la firma. Toda la corrida va en una sola transacción, con la opción o sin ella, que retiene los bloqueos de folios y documentos hasta terminar: **córralo sin ventas en curso.** **No escriba datos de clientes** en `--operador` ni en `--motivo`: la bitácora no se borra. **Límite conocido:** la venta no se detiene mientras falta el salto. Hasta aplicarlo, los folios nuevos pueden repetir los ya impresos antes de la restauración, y la operación recuperada con ese folio queda en revisión. Firme y aplique el salto enseguida de restaurar.

Los respaldos de Linux y de Windows no son intercambiables (los secretos de Windows se protegen con DPAPI de cada equipo; dentro del respaldo viajan descifrados y se vuelven a proteger al restaurar).

## Primera configuración y comandos del servidor

- **Código de la primera PC:** lo muestra el instalador. Para otra PC o si se perdió: `sudo <carpeta>/comando.sh codigo-primera-pc --nombre "Caja 2" --tipo caja --sucursal S1` (Windows: `<carpeta>\comando.ps1 codigo-primera-pc …`). Si la sucursal ya tiene una PC activa pide `--confirmar`, que sirve para recuperarse si se perdieron todas. También `instalar … --emitir-codigo`.
- **Enlazar la sucursal con el central (IT-725; SPEC-SYN-002 §8.5):** `sudo <carpeta>/comando.sh enlazar-central --url https://<dominio-del-central> --codigo <código-de-enlace>` (Windows, como administrador: `<carpeta>\comando.ps1 enlazar-central --url … --codigo …`). Orden real: (1) el administrador de la organización acepta su invitación en el portal del central; (2) crea la empresa y la sucursal; (3) genera el **código de enlace** (un solo uso, vence a los 15 minutos; se muestra una vez); (4) en el servidor de la sucursal, ya instalado y funcionando, corre el comando dentro de esos 15 minutos. El comando genera un par de claves ECDSA P-256, manda al central **solo la clave pública** con el código, y guarda la **llave privada** en `<carpeta>/enlace/enlace-central.key` (Windows `<carpeta>\enlace\enlace-central.key`): carpeta 700 y dueña la cuenta del servicio en Linux (el servicio escribe la llave); en Windows la escribe `comando.ps1` como el administrador que lo corre, y la carpeta solo la abren con control total SYSTEM y Administradores y la cuenta del servicio solo con lectura. Está **fuera de `servidor/`** a propósito (esa carpeta es de `root` y cada actualización la reemplaza) y el instalador fija su ruta en `Plataforma__Sincronizacion__ArchivoDeClaveDelEnlace`. Actualizar, volver atrás y desinstalar conservando datos no la tocan; `--borrar-todo` la borra con la carpeta. Una instalación anterior que la tuviera en `servidor/datos/` la pasa a la ruta nueva al correr el instalador; si ya había una nueva, la vieja se guarda en `<carpeta>/enlace-previo/` (Linux, `root` 700, fuera del respaldo) y se avisa. El instalador se niega si `enlace` o la llave son enlaces simbólicos o uniones. **Si se pierde la llave** (borrada o carpeta restaurada sin ella) la sucursal sigue enlazada en la base pero ya no puede firmar: el central rechaza su identidad. Remedio: en el portal, genere un código nuevo para esa sucursal en modo `adoptar` y vuelva a correr `enlazar-central`; no restaure una llave de otra sucursal. Hoy el respaldo **no** incluye esta llave (pendiente: decidir si entra al respaldo cifrado). **Identidad (IT-727a, DEC-293):** el alta lleva la identidad de la base local y el central la compara con la del enlace; si no coincide, el comando sale con código distinto de 0 y `syn.enlace.identidad_no_coincide`, sin enlazar nada ni guardar llave. Una sucursal instalada con `primera-configuracion` se enlaza solo si el central **adoptó** antes sus identificadores (`ficha-de-adopcion`, ver el punto siguiente); no vale crear la empresa y la sucursal a mano en el portal. **Línea base de la historia previa (IT-727b, DEC-265):** con un enlace en modo `adoptar`, `enlazar-central` deja el envío de eventos **retenido** (el latido sí sale, la venta sigue) y termina indicando el siguiente paso. El orden es: (1) `comando.sh enlazar-central --url … --codigo …`; (2) `comando.sh subir-linea-base` (Windows: `comando.ps1 subir-linea-base`): toma la historia que ya tenía la sucursal y la sube al central; **se puede reanudar**: si la red se corta, vuelva a correrlo y sigue con la misma toma. Imprime el corte, las partes y el resultado; sale con 0 solo si el central la **aceptó**, y entonces el envío empieza en el evento siguiente al corte; (3) si sale **rechazada** (los totales por módulo no cuadran; el comando imprime las diferencias) o no puede terminar, el envío sigue retenido: no se manda nada desde el evento 1. Revise las diferencias con el administrador y vuelva a correr `subir-linea-base` (toma una nueva) o corra `comando.sh abandonar-linea-base` para descartar la toma preparada y luego `subir-linea-base` otra vez. Un enlace `nueva` no usa este paso. La subida automática sigue apagada. Procedimiento completo de prueba entre dos máquinas: `docs/guias/prueba-central-sucursal.md`.
- **Ficha de adopción (IT-727c):** para una sucursal que ya opera, antes de enlazarla: `sudo <carpeta>/comando.sh ficha-de-adopcion > ficha.json` (Windows, como administrador: `<carpeta>\comando.ps1 ficha-de-adopcion | Out-File -Encoding ascii ficha.json`). Solo lee. La ficha sale por la salida y los avisos por la salida de errores. Sale con 1, sin ficha, si la base no sabe cuál es su sucursal, no hay organización, la sucursal no está activa, ya hay un enlace o algún dato no se puede adoptar (un código de sucursal de más de 7 caracteres, por ejemplo). El archivo lleva datos fiscales de la empresa: bórrelo después de usarlo. Lo que sigue en el central y en la sucursal está en `docs/guias/prueba-central-sucursal.md`, sección 4 bis. **Desde que se adopta hasta que se acepta la línea base no se captura nada en el portal para esa empresa, tampoco catálogo ni precios:** si choca, la línea base no se acepta y se repite.
- **Usuario bloqueado (DEC-101):** `sudo <carpeta>/comando.sh desbloquear-usuario --nombre-acceso ana`. Libera al bloqueado por intentos o por tres bloqueos en un día; no cambia su contraseña.
- **Verificar los datos (tras actualizar o restaurar):** `sudo <carpeta>/comando.sh verificar-datos` (Windows, como administrador: `<carpeta>\comando.ps1 verificar-datos`). Solo lee: comprueba saldos, folios y referencias huérfanas. Termina con `Resultado: PASA` y código 0; mientras haya módulos sin verificación de datos los nombra y el resultado es `Resultado: PASA (parcial: hay módulos sin revisar).`, también con código 0 (D-31, DEC-194). Si falla, código 1. Las pruebas de actualización y de restauración lo corren en Linux y en Windows (PI-PLA-06 y PI-PLA-07).

Los comandos `migrar`, `primera-configuracion`, `ficha-de-adopcion`, `codigo-primera-pc`, `desbloquear-usuario`, `registrar-respaldo`, `verificar-datos`, `nueva-epoca` y `recuperar-del-central` (este sí llama al central) corren el mismo ejecutable del servidor, con la configuración del servicio, sin abrir red (ver `src/backend/LEEME.md`).

## Desinstalar

`sudo ./desinstalar.sh` · `.\desinstalar.ps1`: quita el servicio, MySQL como servicio (si lo instaló el guion) y la regla del cortafuegos de Windows, y borra el servidor, la aplicación web y las migraciones. **Conserva** la base, los respaldos, las contraseñas y la autoridad local, para poder reinstalar sobre lo mismo. Para borrar todo, incluida la base, hay que pedirlo y confirmarlo: `--borrar-todo --confirmo-borrar-todo` · `-BorrarTodo -ConfirmoBorrarTodo`. Solo se borra una carpeta con las señales de una instalación (`configuracion/parametros-instalacion.env` o `secretos/`): con otra (una `--carpeta` mal escrita) se niega antes de detener o borrar nada (IN-8). También quita de `hosts` (`/etc/hosts` · `%SystemRoot%\System32\drivers\etc\hosts`) la línea que escribió `confiar-central` para **esa carpeta**, con o sin borrado total; las demás líneas, incluida la de otra instalación, quedan como estaban, y si no puede escribir el archivo, avisa y sigue (si la escritura se corta a la mitad, repone `hosts` o deja una copia íntegra y dice dónde). La autoridad del central (`pki/autoridad-central.crt`) se conserva salvo con borrado total. Tras reinstalar sobre lo mismo, si el nombre del central no resuelve, repita `confiar-central` con `--ip-central` · `-IpCentral` (ver «Central en red local: confiar-central»). En Linux cierra en `ufw`/`firewalld` solo el puerto que el instalador abrió y anotó en `configuracion/cortafuegos.abierto`. No lo cierra si ya estaba abierto antes, si la regla de `ufw` ya no lleva el nombre del servicio o si otra instalación o programa usa ese puerto; sin anotación (instalaciones anteriores o datos incompletos) no toca nada y avisa para cerrarlo a mano. Con un **MySQL existente** (externo), `--borrar-todo` borra solo lo del equipo: **la base y las cuentas `plataforma_app` y `plataforma_mig` siguen en ese MySQL**; si ya no se usan, las borra quien lo administra. Reinstalar sin hacerlo se detiene porque las contraseñas nuevas no coinciden (ver Recuperación).

## Dónde queda cada cosa y cómo se protege

| | Linux (`/opt/plataforma`) | Windows (`C:\Plataforma`) |
|---|---|---|
| Contraseñas generadas (base de datos, certificado, administrador de MySQL) y clave de recuperación de los respaldos | `secretos/*.clave`, permisos 600, solo `root` | `secretos\*.dpapi`, protegidas con DPAPI de la máquina; carpeta solo para SYSTEM y Administradores |
| Llave de la autoridad local | `secretos/autoridad-local.key` (600). **No sale del servidor** | `secretos\autoridad-local.pfx` (protegida con su contraseña DPAPI) |
| Certificado público de la autoridad (lo que va a las PCs) | `pki/autoridad-local.crt`; sus nombres admitidos en `pki/autoridad-local.nombres` | `pki\autoridad-local.crt`; `pki\autoridad-local.nombres` |
| Carpeta de la instalación (DEC-212, N-02) | `root`; `registro/` 750 y lo sensible como arriba | La raíz **no hereda** los permisos de la unidad: solo SYSTEM y Administradores (control total) y `LocalService` (lectura). Programas, MySQL, base y registro la heredan; `datos` y `archivos` suman escritura de `LocalService`; `secretos` y `respaldos` solo SYSTEM y Administradores |
| Autoridad del central (solo si se corrió `confiar-central`) | `pki/autoridad-central.crt` (644, `root`) | `pki\autoridad-central.crt` |
| Línea del central en `hosts`, marcada `# plataforma confiar-central <carpeta>` | `/etc/hosts` | `%SystemRoot%\System32\drivers\etc\hosts` |
| Certificado del servidor | `pki/servidor.pfx` (640, `root:<servicio>`) | `pki\servidor.pfx` |
| Configuración del servicio (`Plataforma__…`) | `configuracion/servidor.env`, 600 | valor `Environment` de la clave del servicio en el registro (`HKLM\SYSTEM\CurrentControlSet\Services\<nombre>`), solo SYSTEM y Administradores |
| Llave privada del enlace con el central (IT-725) | `enlace/enlace-central.key` (600), carpeta `enlace/` 700 del servicio | `enlace\enlace-central.key`; carpeta: SYSTEM y Administradores control total, cuenta del servicio solo lectura |
| Cuenta del servicio | usuario del sistema sin acceso interactivo | `NT AUTHORITY\LocalService` |
| Registro | `journalctl -u plataforma-sucursal`; `registro/instalacion.log` | Visor de eventos (Aplicación); `registro\instalacion.log` |

El servicio recibe su configuración por las variables `Plataforma__BaseDatos__CadenaConexion`, `Plataforma__Migraciones__Ruta`, `Plataforma__Migraciones__EjecutarAlArrancar`, `Plataforma__Https__Certificado`, `Plataforma__Https__Contrasena` y `Plataforma__Web__Ruta`, y `ASPNETCORE_ENVIRONMENT=Production`. MySQL escucha solo en `127.0.0.1`. La contraseña de MySQL, la del PFX y la llave de la autoridad **nunca** están en el repositorio ni en el paquete, y las contraseñas no salen en el registro de instalación.

En Windows, `instalar.ps1` fija en cada corrida (`sc.exe privs`) la lista de privilegios requeridos del servicio de la plataforma y del MySQL que instala: solo `SeChangeNotifyPrivilege` y `SeCreateGlobalPrivilege`, sin `SeImpersonatePrivilege` (IT-739). `LocalService` la trae por defecto y con ella un servicio comprometido suele llegar a SYSTEM, lo que debilitaría las defensas de uniones y ACL. Si `sc.exe privs` falla, la instalación falla. Con `-Mysql existente` el servicio de MySQL ajeno no se toca. Si la lista cambió, el instalador reinicia MySQL y el servicio para que el proceso pierda el privilegio de verdad (el token de un proceso en marcha no cambia): una sucursal ya instalada tendrá un reinicio breve de MySQL y del servicio al actualizar.

En Windows el servicio recibe su configuración del registro, en una clave que ni siquiera la cuenta del servicio (`LocalService`) puede leer: la lee el administrador de servicios (SYSTEM) al arrancarlo. Las copias de las contraseñas que necesita el instalador están protegidas con DPAPI de la máquina.

**Ninguna contraseña ni clave pasa como argumento de un proceso** (se vería en la lista de procesos): van por archivos de credenciales temporales (600 · solo SYSTEM y Administradores), por la entrada estándar o por el entorno del servicio. La integración continua lo comprueba observando la lista de procesos durante la instalación, los respaldos y la restauración.

## Recuperación

- **Falló la instalación limpia:** el instalador dice la causa y, si falló la migración, qué pasó con la base. Corrija la causa y repita el mismo comando (reutiliza contraseñas, autoridad y MySQL); para empezar de cero, `desinstalar --borrar-todo`. Repetir no siempre basta: una migración que falla a medias deja tablas y el reintento puede chocar con «already exists». En Windows (IT-1300) el instalador recrea vacía la base solo si la creó él (marca `<carpeta>\instalacion-incompleta`), estaba vacía, la migración terminó con error, nunca vio ocupado el candado de migraciones, pudo volcarla entera a `respaldos\…-antes-de-recrear.sql.gz` y, justo antes de borrar, sigue sin sucursales y sin cambios; el mensaje dice «se recreó vacía» y entonces basta repetir. En cualquier otro caso no la toca («No se tocó la base»): si ya existía antes de instalar, otro proceso la estaba migrando, no se pudo comprobar o volcar, o la corrida se cortó (apagón, Ctrl+C). Si no tiene nada que conservar, borre la base (`DROP DATABASE`) y repita: el instalador la crea de nuevo (con `-Mysql existente` pide la cuenta administradora). Si el mensaje dice que la marca existe y la base ya tiene contenido y quiere conservarla, borre solo el archivo de la marca y repita. Si dice que no pudo escribir la marca, borre la base vacía antes de repetir. En Linux (IT-1279) la base que estaba vacía al empezar se recrea vacía si la migración falla.
- **La instalación se cortó mientras se preparaba MySQL** (modo `instalar`; IN-4): repita el mismo comando. Mientras existe `<carpeta>/datos/mysql-sin-proteger`, la base de la plataforma aún no se ha creado: el instalador detiene ese MySQL, rehace su carpeta de datos y protege la cuenta administradora. No cree ni borre esa marca a mano. Si la marca existe pero MySQL ya tiene la carpeta de la base de la plataforma (`datos/mysql/<base>`), el instalador no rehace nada y se detiene: la marca no es de fiar; revise a mano antes de quitarla. Si el corte ocurrió con un instalador anterior a esta corrección (sin marca) y la primera instalación nunca terminó («No se pudo conectar a MySQL como administrador»), desinstale borrando todo (ver «Desinstalar») y repita; nunca lo haga sobre una instalación que ya operó.
- **Falló una actualización y se volvió atrás:** antes de restaurar el respaldo previo, el instalador vuelca la base tal como estaba (lo capturado con la versión nueva entre su arranque y la falla) en `<carpeta>/respaldos/…-antes-de-volver-atras.sql.gz`, anuncia la ruta y no lo borra (IN-6). **Lo capturado en ese volcado se conserva y se recaptura a mano con soporte; no se mezcla automáticamente** con la base restaurada (DEC-214). Vale igual para el volcado `…-antes-de-recuperar.sql.gz`. No lo borre hasta terminar la recaptura.
- **Falló el volcado al volver atrás o al recuperar** (DEC-214): no se restaura nada, sigue la marca `actualizacion-en-curso` y **el servicio queda detenido y sin arranque automático** (deshabilitado en Linux, en inicio manual en Windows), para que nadie opere sobre una versión sin terminar. El arranque automático se quita antes de volcar, así que un apagón, reinicio o Ctrl+C a medio volcado tampoco la levanta. No lo arranque a mano. Corrija la causa que muestra el instalador (espacio en disco, MySQL en marcha, objeto dañado en la base) y vuelva a correrlo: repite el volcado, devuelve la versión anterior con su base y deja el arranque automático. Si el volcado sigue fallando, pida soporte sin borrar la marca, `previa/` ni `respaldos/`.
- **Respaldo diario con una actualización sin resolver:** mientras exista `<carpeta>/actualizacion-en-curso` el respaldo termina como fallido (semáforo en rojo) y no escribe ni borra ningún respaldo. Se resuelve volviendo a correr el instalador.
- **Se restauró la versión anterior pero no responde:** el servicio queda detenido y sin arranque automático (deshabilitado en Linux, en inicio manual en Windows) y la marca sigue. No lo arranque a mano: corrija la causa y vuelva a correr el instalador, que conserva la base de ese momento (`…-antes-de-recuperar.sql.gz`) y repite la restauración.
- **Respaldos `.parcial` en `<carpeta>/respaldos/`:** son volcados que un corte dejó sin terminar; no sirven para restaurar y se quitan solos al terminar bien la siguiente actualización.
- **Falló una actualización y la restauración automática también:** el servicio quedó detenido. El respaldo está en `<carpeta>/respaldos/` y los archivos anteriores en `<carpeta>/previa/`. A mano: detener el servicio; devolver `previa/servidor`, `previa/wwwroot`, `previa/migraciones`, `previa/VERSION` y `previa/HUELLA` a `<carpeta>`; restaurar la base (`gunzip -c respaldo.sql.gz | mysql … plataforma`, después de `DROP DATABASE plataforma; CREATE DATABASE plataforma CHARACTER SET utf8mb4;`) con las credenciales de `plataforma_mig`, la cuenta de migrar (la clave está en `secretos/mysql-migracion.clave`; `plataforma_app` solo tiene privilegios de datos tabla por tabla y no puede borrar ni crear la base); poner `Plataforma__Migraciones__EjecutarAlArrancar=false`, borrar `<carpeta>/actualizacion-en-curso`, dejar el servicio con arranque automático y arrancarlo.
- **Actualización cortada a medias** (apagón, reinicio o error al copiar): el instalador deja `<carpeta>/actualizacion-en-curso` después del respaldo previo y antes de mover nada. La siguiente corrida la encuentra, **antes de restaurar** vuelca la base tal como está en `<carpeta>/respaldos/…-antes-de-recuperar.sql.gz` (anuncia la ruta y no lo borra: ahí quedan los datos capturados después del corte; si el volcado falla, no restaura nada y termina con error), devuelve la versión anterior y su base desde el respaldo previo, verifica la salud y termina con un mensaje; después se repite el instalador para actualizar. No borre la marca a mano salvo en la recuperación manual de arriba. **Desinstalar** (sin borrar todo) con la marca presente conserva además los archivos del servidor, `previa/`, `VERSION` y `HUELLA`, y no borra ningún respaldo: al reinstalar con la misma carpeta se hace la misma recuperación.
- **«DEC-209 (R5): no se pueden leer las opciones instaladas»:** repita el mismo comando agregando las opciones que pide, con los valores de esta instalación (el puerto con que abren las PCs; el destino, la hora y los días del respaldo, o el destino vacío si no hay). El instalador no cambió nada.
- **«… vale '…' (dado u omitido) pero esta instalación usa '…'»:** al reinstalar o actualizar, la base, el modo de MySQL, su anfitrión y puerto y el nombre del servicio deben ser los de `configuracion/parametros-instalacion.env`. Repita con los valores guardados; el instalador no cambió nada.
- **Dos actualizaciones fallidas seguidas desde una instalación de una sola cuenta:** el instalador recuerda con `secretos/una-cuenta` que esa versión es de una sola cuenta y, en cada restauración, le devuelve a `plataforma_app` sus privilegios a nivel de base. No borre la marca a mano mientras la versión instalada sea la anterior; la quita sola la primera actualización que termina bien.
- **El servidor no arranca tras reiniciar el equipo:** revise que MySQL esté en marcha (`systemctl status plataforma-sucursal-mysql` · servicio `…-mysql`), el registro del servicio y que el certificado no haya vencido (ver «Vigencia y renovación del certificado del servidor»).
- **«N-03 (DEC-212): la autoridad local de esta instalación no admite …»:** la dirección dada no está entre los nombres de la autoridad. Use las de siempre o siga «Autoridad local y sus nombres». El instalador no cambió nada.
- **«Las migraciones fallaron; la base … se devolvió a como estaba»** (instalación nueva sobre una base con datos, N-01): corrija la causa y repita. Si además dice que no pudo devolverla, la base quedó a medias: restáurela a mano con el respaldo que nombra, como en «Falló una actualización y la restauración automática también».
- **Se perdió la autoridad local (`secretos/`):** las PCs dejan de confiar. Hay que reinstalar con carpeta nueva o borrar `pki/` y `secretos/autoridad-local.*`, reinstalar y volver a correr `confiar-pc` en cada PC.
- **Se perdió la PC de mostrador o todas:** `comando.sh codigo-primera-pc --confirmar` y activar de nuevo (ver arriba).
- **«La cuenta ya existe y su contraseña no es la de esta instalación»:** si las cuentas son de esta sucursal, escriba sus contraseñas en `secretos/mysql-aplicacion.clave` y `secretos/mysql-migracion.clave` (en Windows están protegidas con DPAPI: más simple es que quien administra MySQL borre las cuentas). Si son de otra sucursal, no comparta ese MySQL: los nombres de las cuentas son fijos.
- **`migrar` dice «No se pudieron conceder los privilegios de la cuenta de operar: Access denied … to database»** (base con guion bajo; IN-5): `plataforma_app` conserva un permiso sin escapar que `plataforma_mig`, ya escapada, no puede retirar. Quien administra MySQL lo quita, por cada anfitrión, con ``REVOKE ALL PRIVILEGES ON `mi_base`.* FROM 'plataforma_app'@'localhost';`` y se repite el instalador.
- **MySQL existente sin acceso de administrador:** pida a quien lo administra que cree la base y dos usuarios: `plataforma_mig` con todos los privilegios sobre ella y `WITH GRANT OPTION` (si el nombre lleva guion bajo, escapado: ``ON `mi\_base`.*``, salvo con `partial_revokes=ON`), y `plataforma_app` sin ningún privilegio (la plataforma se los concede tabla por tabla). Sus contraseñas deben quedar en `secretos/mysql-migracion.clave` y `secretos/mysql-aplicacion.clave` (Linux) antes de correr el instalador.

## Pruebas

- `pruebas/probar-linux.sh` y `pruebas/probar-windows.ps1` instalan **de verdad** un paquete y comprueban la instalación limpia, la negativa con el puerto ocupado, HTTPS con la autoridad local (por nombre y por IP), el guion de confianza, los permisos de los secretos, la reinstalación idempotente (archivos, proceso, certificado y datos idénticos), la recuperación tras caerse el proceso, la actualización con respaldo y la restauración cuando una migración falla, y la desinstalación que conserva los datos. Úselos solo en una máquina de prueba.
- `pruebas/probar-autoridad-linux.sh` (DEC-212, N-03) prueba la lista de nombres de la autoridad y, con openssl, que un certificado para un sitio ajeno o una IP pública no dada no valida contra ella. No necesita instalar ni ser administrador; la corre `probar-linux.sh`, que además comprueba en la instalación real la autoridad limitada, la negativa con una dirección no admitida, el aviso de una autoridad anterior y `--renovar-autoridad`, el respaldo antes de migrar sobre una base con datos (N-01) y la fecha de vencimiento en la salida (N-04). `probar-windows.ps1` comprueba lo mismo en Windows, más los permisos de la carpeta raíz (N-02) y el traslado de permisos de una sola cuenta a dos (IN-5).
- `pruebas/probar-confiar-pc-linux.sh` (IT-226, IN-3) prueba `confiar-pc.sh` con certificados generados al correr: rechaza dos certificados, una llave, un certificado que no es autoridad o una huella distinta, y comprueba que lo instalado es solo el certificado verificado. Cambia el almacén de confianza y quita lo suyo al terminar; no necesita instalar la plataforma. La corre `probar-linux.sh`.
- `pruebas/probar-inicializacion-linux.sh` y `pruebas/probar-inicializacion-windows.ps1` (IN-4) cortan la preparación de MySQL a media inicialización, antes y después de proteger la cuenta administradora, y comprueban que repetir la repara sin tocar una carpeta de datos terminada. Usan un MySQL y unos servicios simulados en una carpeta temporal; no instalan nada. Las corren `probar-linux.sh` y `probar-windows.ps1`.
- `pruebas/probar-respaldo-linux.sh` y `pruebas/probar-respaldo-windows.ps1` prueban el respaldo programado y la restauración: instalan, agregan el respaldo a una instalación existente, respaldan, comprueban el cifrado, la verificación (respaldo truncado o alterado), el destino en el mismo volumen o no disponible, el disco lleno, la conservación de 14 días y la lista de procesos; borran la instalación y restauran en un equipo limpio comparando los datos fila por fila, los archivos y la autoridad local. Las claves y contraseñas de prueba se generan al correr, nunca son literales.
- `pruebas/probar-existente-linux.sh` (IT-093 e IT-210) comprueba contra un MySQL de prueba cómo se clasifica la base elegida (SPEC-INS-001 §5.1) y que las negativas no la cambian; que a una cuenta existente no se le cambia la contraseña y que `TERM`, `HUP` e `INT` limpian, que `preparar_base` de `instalar.sh` se niega ante una cuenta ajena sin crear nada y que una señal que llega solo a `restaurar.sh` alcanza al instalador; no necesita instalar nada, solo el cliente `mysql` y la cuenta administradora (ver su encabezado). La corre `probar-respaldo-linux.sh` con MySQL existente.
- `pruebas/probar-confiar-central-linux.sh` y `pruebas/probar-confiar-central-windows.ps1` (IT-1265) prueban `confiar-central` y la confianza solo del enlace, con autoridades y certificados generados al correr. La de Linux cambia `hosts` y el almacén del sistema (y los deja como estaban); con un paquete, las dos instalan de verdad: úselas solo en una máquina de prueba.
- `pruebas/probar-desinstalar-hosts-linux.sh` y `pruebas/probar-sust-desinstalar-hosts-windows.ps1` (IT-1296) comprueban que `desinstalar` quita de `hosts` solo su propia línea. Corren una copia del guion con un `hosts` temporal y sustitutos: no tocan el equipo ni necesitan administrador. La de Windows la corre `probar-windows.ps1`.
- La integración continua (`.github/workflows/instalador.yml`) revisa los guiones, arma los dos paquetes con el servidor real y los prueba: Linux (MySQL instalado por el guion y MySQL existente) siempre; Windows (PowerShell 5.1 y 7) cuando el pull request deja de ser borrador (DEC-109).
- No se prueba en la integración continua: el reinicio real del equipo (se comprueba que el servicio esté habilitado para arrancar con el sistema y que se reponga solo si el proceso cae), distribuciones distintas de Ubuntu, ni Windows Server.

## Pendientes y supuestos

- Si el instalador se interrumpe después de `primera-configuracion` y antes de mostrar su contraseña, al repetirlo el servidor responde «ya estaba configurado» y no la vuelve a mostrar: use el restablecimiento de contraseña de un administrador, o `desinstalar --borrar-todo` y reinstale en una instalación aún vacía.
- El servicio de Windows es el nativo (el anfitrión usa `UseWindowsService`); no se usa ninguna envoltura.
- MySQL 8.4.13: la versión y la suma SHA-256 están en `comun/descargas.txt`; cuando Oracle retire esa versión de su sitio hay que actualizar la línea (bajar, calcular la suma, probar).
- Actualización automática desde el central y consola central: fuera de alcance (V1).
- Archivos adjuntos: el servidor los guarda en `<carpeta>/archivos` (`Plataforma__Archivos__Ruta`, que el instalador fija; por omisión el servidor usaría una carpeta dentro de `servidor/`, que cada actualización reemplaza). Una instalación hecha con una versión anterior al respaldo no tiene adjuntos que mover.
- El respaldo no prueba el inicio de sesión de punta a punta (exige una PC activada con su par de claves): la restauración comprueba que la tabla de usuarios, con el resumen de contraseña, vuelve idéntica.

## Probar el enlace con un central en red local
El guion `pruebas/probar-red-local-extremo.sh` (ver `central/LEEME.md`) ejercita `confiar-central.sh` de este paquete contra un central real en contenedores: sin `confiar-central` la sucursal no se enlaza; con la huella correcta, `--probar` pasa y el enlace, los latidos y un evento funcionan.

## Cómo se conecta la sucursal con el central (matriz de redes)

| Caso | Qué pone usted | Qué prueba la integración continua |
|---|---|---|
| **A.** Central y sucursal en la misma red | Nombre del central en el DNS o en el equipo de la sucursal (`confiar-central --ip-central`); IP fija o reservada | Una red, de punta a punta |
| **B1.** Redes distintas con una VPN o un router que enruta | La ruta de ida y de vuelta (o la VPN) y que el 443 del central sea alcanzable | Dos redes y un router; sin la ruta, `confiar-central` falla en el paso 2 |
| **B2.** Un router que traduce direcciones (DNAT) y filtra por origen | Un reenvío de un puerto del router (p. ej. el 8443) al 443 del central, y el filtro que deja pasar solo a las sucursales | Con el reenvío, funciona; hacia otro servidor, falla en el paso 3; desde un equipo ajeno el puerto no abre |
| **C1.** Central público con un certificado de una autoridad pública | Dominio, certificado y llave | Con una raíz de prueba en el almacén del sistema |
| **C2, C3** | — | Todavía no disponible (IT-1268) |

**Probar el filtro (B2).** Desde un equipo que **no** sea una sucursal, abra una conexión al puerto del router (`bash -c '</dev/tcp/<router>/<puerto>'` con `timeout`): no debe abrir.

## Si cambia la IP del central (§4.1)
- **La sucursal entra por el nombre:** basta que el DNS (o la línea que dejó `confiar-central --ip-central`) apunte a la IP nueva; repita `confiar-central.sh --archivo … --huella … --nombre <nombre> --ip-central <ip-nueva>` y `--probar`. La autoridad no cambia.
- **La sucursal entra por IP (`--ip`):** la autoridad y el certificado solo admiten la IP con que se instaló y el instalador se niega a repetir con otra. Hay que reinstalar el central con la IP nueva (autoridad nueva), entregar la **huella nueva por otro medio** y repetir `confiar-central` en cada sucursal. **Asigne al central una IP fija o reservada** para no llegar aquí.

## El portal en las PC
Quien administre desde una PC debe confiar en la autoridad de ese equipo: copie **solo** el certificado público y corra `sudo ./confiar-pc.sh autoridad-central.crt --huella <huella>` (del paquete de la sucursal; siempre con `--huella`, solo en las PC que lo administran). Firefox usa su propio almacén de certificados: impórtela allí aparte.
