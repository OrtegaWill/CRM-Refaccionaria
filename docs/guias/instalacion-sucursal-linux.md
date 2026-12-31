# Instalar el servidor de sucursal en Ubuntu Server 24.04

> **Ubuntu 24.04: PENDIENTE DE VALIDAR.** La integración continua no prueba Ubuntu 24.04. La instalación de sucursal se prueba en ella solo sobre Ubuntu 26.04 (corrida 52505366073 del flujo `instalador`, `main` `3b48fc8ac`). La ficha IT-1258 está en camino para cubrirlo. Haga la primera instalación en 24.04 como una prueba: con tiempo, sin vender todavía con ese servidor y anotando lo que no coincida.

Guía para quien instala y administra el servidor. El detalle técnico está en `LEEME.md`, dentro del paquete (en el repositorio: `refaccionarias-platform/instalador/LEEME.md`).

**Regla para todos los pasos:** si no ve lo «Esperado», copie el mensaje **exacto** (los errores del instalador suelen empezar con `ERROR:`) y avise. No repita el mismo paso más de dos veces. No agregue opciones que la guía no pida.

**Cómo leer las marcas.** Cada sección dice qué tiene comprobado la integración continua (CI) y qué falta probar en una instalación real. «Validada en CI (Ubuntu 26.04)» **no** significa probada en 24.04.

**Marcadores.** Sustituya todo lo que va entre `<…>` y no publique los valores reales.

| Marcador | Qué es |
|---|---|
| `<usuario>` | Su cuenta de administrador en el servidor |
| `<servidor>` | Nombre con que las PCs abren la aplicación |
| `<ip-del-servidor>` | Dirección fija del servidor en la red local |
| `<puerto>` | Puerto HTTPS (443 si no elige otro) |
| `<versión>` | Versión del paquete, la que va en su nombre |
| `<carpeta-de-descarga>` | Carpeta suya donde deja el paquete |
| `<carpeta-del-paquete>` | La carpeta `plataforma-<versión>-linux-x64` ya desempaquetada |
| `<carpeta-respaldos>` | Carpeta en otro disco para los respaldos |
| `<huella>` | Huella SHA-256 de la autoridad que mostró el instalador |

## 1. Antes de empezar

**Validación:** validada en CI (Ubuntu 26.04) — `probar-linux.sh` (instalar las bibliotecas y bajar MySQL; el enlace lo crea el instalador).

**Validación:** pendiente de validar en una instalación real (Ubuntu Server 24.04).

Necesita:

- Ubuntu Server 24.04 de 64 bits (x86_64) con `systemd`, y una cuenta con `sudo`.
- Internet en el servidor para que el instalador baje MySQL. Sin internet, vea la sección 4.
- Los datos del negocio: organización, razón social, identificador fiscal, zona horaria, si los precios incluyen impuesto, nombre y código de la sucursal (1 a 7 letras o números) y el nombre del primer administrador. **No invente ninguno.**
- El nombre y la dirección fija con que las PCs llegarán al servidor. Reserve la dirección en el router o configúrela fija.
- Para los respaldos, un disco o recurso de red **distinto** del disco del servidor, ya montado (sección 12).
- Papel y lápiz o un gestor de contraseñas: el instalador muestra datos **una sola vez**.

Instale las bibliotecas que MySQL pide y los programas que usa el instalador:

```bash
sudo apt-get update
sudo apt-get install -y libaio1t64 libnuma1 libncurses6 xz-utils openssl curl iproute2
```

MySQL busca `libaio.so.1` y Ubuntu 24.04 entrega esa biblioteca como `libaio.so.1t64`: el instalador crea el enlace `libaio.so.1` si falta. Vale para paquetes armados con ese cambio (IT-1269, en `main` desde el commit `a39b7e747`); con un paquete anterior, baje uno más reciente (sección 2).

`libncurses6` la pide el programa cliente de MySQL. En Ubuntu Server normalmente ya viene; en una imagen mínima puede faltar, y el instalador no la comprueba.

- **Esperado:** `apt-get` termina sin errores.
- **Si no coincide:** copie el mensaje y avise; no siga a la sección 5.

## 2. Obtener y comprobar el paquete

**Validación:** validada en CI (Ubuntu 26.04) — `probar-linux.sh` (usa el paquete recién armado; el instalador se niega si su huella no coincide).

**Validación:** pendiente de validar en una instalación real (descargar el paquete y correr `sha256sum -c`).

**Origen del paquete.** Todavía no hay una publicación de versiones: el paquete se baja de una corrida del flujo `instalador` (artefacto `paquetes`). **El artefacto vence a los 3 días**; pasado ese plazo hay que usar una corrida más reciente, así que guarde los archivos que baje.

En cualquier equipo con la herramienta `gh` de GitHub y sesión iniciada (`gh auth login`):

```bash
gh run list -R <propietario>/<repositorio> -w instalador.yml -b main -s success -L 5
gh run download <id-de-corrida> -R <propietario>/<repositorio> -n paquetes -D <carpeta-de-descarga>
```

El artefacto `paquetes` pesa unos 125 MB (trae los paquetes de Linux y de Windows): la descarga puede tardar varios minutos; espere a que `gh` termine.

Anote el `<id-de-corrida>` que use: lo necesitará en la sección 10. Si la descarga dice que el artefacto ya no existe, elija una corrida más reciente.

Si descargó en otro equipo, copie al servidor los dos archivos de Linux (el `.zip` es el de Windows; lo necesitará para las PCs en la sección 8):

```bash
scp <carpeta-de-descarga>/plataforma-<versión>-linux-x64.tar.gz* <usuario>@<servidor>:<carpeta-de-descarga>/
```

En el servidor, en una carpeta donde solo usted pueda escribir, compruebe y desempaquete:

```bash
cd <carpeta-de-descarga>
sha256sum -c plataforma-<versión>-linux-x64.tar.gz.sha256
tar -xzf plataforma-<versión>-linux-x64.tar.gz
cd plataforma-<versión>-linux-x64
ls
./instalar.sh --ayuda
```

- **Esperado:** `sha256sum` dice `OK`; `ls` muestra, entre otros, `instalar.sh`, `restaurar.sh`, `desinstalar.sh`, `confiar-pc.sh`, `LEEME.md` y la carpeta `servidor`; `--ayuda` imprime el uso y las opciones, sin cambiar nada.
- **Si no coincide:** no use el paquete. Vuelva a bajarlo (no más de dos veces) y avise.

**Conserve la carpeta del paquete y el `.tar.gz`**: se usan para reinstalar, restaurar y desinstalar.

## 3. Puertos y cortafuegos

**Validación:** validada en CI (Ubuntu 26.04) — `probar-linux.sh` (el instalador se niega si el puerto está ocupado) y `probar-cortafuegos-linux.sh` (`ufw` y `firewalld` **simulados**).

**Validación:** pendiente de validar en una instalación real (`ufw` activo y acceso desde otra PC).

| Puerto | Para qué | Quién debe llegar |
|---|---|---|
| `<puerto>` (443) TCP | La aplicación, por HTTPS | Las PCs de la red local |
| 3306 TCP | MySQL que instala el guion | Solo el propio servidor (`127.0.0.1`) |

El servidor de sucursal no usa el puerto 80. Para otro puerto, use `--puerto <puerto>` en la sección 5.

El instalador abre **solo** el puerto elegido, y solo si `ufw` (o `firewalld`) **ya está activo**. Si no lo está, dice `No hay un cortafuegos activo` y no cambia nada.

Si `ufw` está apagado, ni el instalador ni esta guía lo activan solos: decide quien administra el servidor.

Si decide usarlo, actívelo **antes** de instalar. **Abra primero el acceso SSH**; si activa `ufw` sin hacerlo, puede quedarse sin entrar al servidor. Si su SSH usa otro puerto, permita ese puerto en lugar de `OpenSSH`.

```bash
sudo ufw allow OpenSSH
sudo ufw enable
sudo ufw status
```

Si lo activa **después** de instalar, agregue la regla del servidor **antes** de `sudo ufw enable`:

```bash
sudo ufw allow <puerto>/tcp comment 'plataforma-sucursal'
```

- **Esperado:** `sudo ufw status` muestra `OpenSSH` y, tras instalar, `<puerto>/tcp` con `ALLOW`.
- **Si no coincide:** no cierre la sesión SSH que tiene abierta; revise las reglas y avise.

## 4. MySQL: el que instala el guion o uno existente

**Validación:** validada en CI (Ubuntu 26.04) — `probar-linux.sh` (los dos modos; el existente es un contenedor MySQL 8.4).

**Validación:** pendiente de validar en una instalación real (un MySQL existente instalado en el propio servidor o en otro equipo).

**Recomendado: deje que lo instale el guion** (es lo que ocurre si no dice nada). Baja MySQL 8.4.13, comprueba su suma SHA-256, lo instala en `/opt/plataforma/mysql` como servicio propio y lo deja escuchando solo en `127.0.0.1:3306`.

- **Sin internet:** baje en otro equipo el archivo que nombra `descargas.txt` del paquete, cópielo al servidor y agregue `--paquete-mysql <carpeta-de-descarga>/<archivo>`.
- **Si ya hay otro MySQL en el puerto 3306:** el instalador se niega. Use `--mysql-puerto <puerto-mysql>`.

**MySQL existente** (`--mysql existente`): tiene que ser **8.4** (cualquier otra serie se rechaza; el paquete `mysql-server` de Ubuntu 24.04 es de la serie 8.0), con los programas `mysql` y `mysqldump` en el servidor. La primera vez hace falta una cuenta administradora de MySQL que además pueda leer `mysql.user`. Su contraseña **nunca** se escribe en la orden:

```bash
sudo -s
read -rs PLATAFORMA_MYSQL_ADMIN_CONTRASENA; export PLATAFORMA_MYSQL_ADMIN_CONTRASENA
./instalar.sh <los parámetros de la sección 5> --mysql existente --mysql-anfitrion <servidor-mysql> --mysql-puerto <puerto-mysql> --mysql-admin-usuario <usuario-admin-mysql>
unset PLATAFORMA_MYSQL_ADMIN_CONTRASENA; exit
```

Tras `read` no aparece nada en pantalla: teclee la contraseña y pulse Enter. Si MySQL está en otro equipo, agregue `--mysql-host-usuario` con la dirección desde la que se conecta este servidor (por omisión las cuentas se crean solo para el acceso local). El instalador crea dos cuentas, `plataforma_app` y `plataforma_mig`; si ya existen con otra contraseña, se detiene sin cambiarlas.

## 5. Instalar

**Validación:** validada en CI (Ubuntu 26.04) — `probar-linux.sh` (instalación limpia y negativas, con datos de prueba).

**Validación:** pendiente de validar en una instalación real (con los datos del negocio).

En la carpeta del paquete. La barra `\` al final de cada renglón une las líneas: no deje espacios después de ella.

```bash
sudo ./instalar.sh --modo 2 \
  --sucursal-nombre "<nombre de la sucursal>" --sucursal-codigo <código> \
  --direccion "<servidor>,<ip-del-servidor>" \
  --organizacion "<organización>" --razon-social "<razón social>" \
  --identificador-fiscal "<identificador fiscal>" \
  --zona-horaria <zona-horaria> --precios-con-impuesto si \
  --admin-nombre-acceso admin --admin-nombre "<nombre del administrador>" \
  --primera-pc-nombre "Caja 1" --primera-pc-tipo caja
```

| Parámetro | Qué es |
|---|---|
| `--modo 2` | Admite `1`, `2` o `3`: `1` es una base limpia sin los catálogos del SAT; `2`, una base limpia con ellos (la de esta guía); `3`, una demostración con datos ficticios (**no use `3`**). Solo cuenta en una instalación nueva; si no lo da, el instalador pregunta |
| `--sucursal-codigo` | 1 a 7 letras o números, sin espacios; va al inicio de los folios |
| `--direccion` | Nombres y direcciones con que las PCs abrirán la aplicación, separados por coma. El certificado solo sirve para ellos |
| `--zona-horaria` | Por ejemplo `America/Mexico_City` |
| `--precios-con-impuesto` | `si` o `no`, en minúsculas |
| `--primera-pc-tipo` | `caja`, `mostrador`, `almacen`, `administracion` o `taller` (sin acentos) |

Opcionales: `--puerto <puerto>`, `--moneda` (código de tres letras), y las opciones de respaldo de la sección 12, que puede dar desde ahora. La lista completa: `./instalar.sh --ayuda`.

- **Esperado:** empieza con `Instalación nueva de la versión <versión> en /opt/plataforma (servicio plataforma-sucursal)`, avanza (MySQL, autoridad local, certificado, servicio) y termina con `Instalación terminada.`
- **Si no coincide:** busque el mensaje en la tabla.

| Mensaje (inicio o parte) | Qué hacer |
|---|---|
| `Se necesitan permisos de administrador` | Repita con `sudo` |
| `Faltan parámetros:` | Agregue los que nombra |
| `Indique --modo 1\|2\|3` | Agregue `--modo 2` |
| `Falta el programa` | Instálelo (sección 1) y repita |
| `El paquete está alterado o incompleto` | Vuelva a la sección 2 |
| `El puerto ... está ocupado por otro programa` | Libere el puerto o use `--puerto` |
| `El puerto ... (MySQL) está ocupado` | Hay otro MySQL: vea la sección 4 |
| `A MySQL le faltan bibliotecas del sistema` | Sección 1; repita |
| `No se pudo proteger la cuenta administradora de MySQL` | Si arriba dice `error while loading shared libraries`, falta la biblioteca que nombra (por ejemplo `libncurses6`): sección 1; repita |
| `Las migraciones fallaron` | Si arriba dice `The Command Timeout expired`, **no repita**: lea «Disco lento», abajo. Avise |
| `No se pudo descargar MySQL` | Revise internet o use `--paquete-mysql` |
| `Se necesita MySQL 8.4` | El MySQL existente es de otra serie: no sirve |
| `IT-093: la cuenta` | Las cuentas ya existen en ese MySQL: avise |
| `SPEC-INS-001 §5.1:` | La base ya tiene datos. No agregue opciones por su cuenta: avise |
| `--respaldo-destino:` | El destino no existe, no admite escritura o está en el mismo disco (sección 12) |
| `N-03 (DEC-212)` | La dirección no cabe en la autoridad ya creada: vea «Autoridad local y sus nombres» en `LEEME.md` |

Códigos de salida (`echo $?` justo después): `0` correcto; `1` falló o se negó (lea el mensaje); `2` parámetros; `3` menú de modo cancelado o demostración negada, sin cambiar nada; `4` instalado, pero con los catálogos del SAT pendientes. Si falló a medias, corrija la causa y **repita la misma orden**: es repetible, salvo en el caso siguiente.

**Disco lento (hasta que se integre IT-1279):** la migración inicial puede agotar el tiempo de espera (`The Command Timeout expired before the operation completed`). En ese caso **no repita la orden**, aunque el mensaje diga que es repetible: la repetición falla con `Table '…' already exists`. Copie el mensaje y avise.

## 6. Lo que muestra al terminar y debe anotar

**Validación:** validada en CI (Ubuntu 26.04) — `probar-linux.sh` (contraseña temporal, código y huella) y `probar-respaldo-linux.sh` (clave de recuperación).

**Validación:** pendiente de validar en una instalación real (con los datos del negocio).

| En pantalla | Qué hacer |
|---|---|
| `Contraseña temporal:` | Anótela en papel. Vale 48 horas y se cambia al entrar |
| `Código de activación:` (8 dígitos) | Un solo uso, **15 minutos** (sección 9) |
| `Instalación terminada. ... https://<servidor>:<puerto>/` | Anote la dirección |
| `Autoridad local (copie a las PCs el archivo, nunca la llave)` | Anote la ruta |
| `Huella SHA-256 de la autoridad` | Cópiela **completa**: la usan las PCs y el humo |
| `Certificado del servidor vigente hasta el ...` | Anote las dos fechas |
| `CLAVE DE RECUPERACIÓN DE LOS RESPALDOS` (solo si dio respaldo) | Guárdela **fuera del servidor**. Sin ella no se restaura en otro equipo |

No guarde en fotos, correos ni mensajes la contraseña, el código ni la clave. No se escriben en el registro y no vuelven a mostrarse.

Avisos normales: `Sin --respaldo-destino: no se programa respaldo` (sección 12), `Sin clave pública de versiones` (solo importa con un servidor central) y `No hay un cortafuegos activo` (sección 3). Si ve `AVISO: CATÁLOGOS SAT PENDIENTES`, la instalación quedó hecha: corra la orden que trae el aviso.

Si repite el instalador y dice que ya estaba configurado, la contraseña temporal **no** vuelve a salir: avise.

## 7. Servicios systemd

**Validación:** validada en CI (Ubuntu 26.04) — `probar-linux.sh` (quedan habilitados y el proceso se repone si cae).

**Validación:** pendiente de validar en una instalación real (reinicio del equipo).

| Unidad | Qué es |
|---|---|
| `plataforma-sucursal.service` | El servidor de la aplicación |
| `plataforma-sucursal-mysql.service` | MySQL, solo si lo instaló el guion |
| `plataforma-sucursal-renovar-certificado.timer` | Revisa el certificado cada día a las 04:30 |
| `plataforma-sucursal-respaldo.timer` | Respaldo diario, solo si dio destino |

```bash
systemctl is-active plataforma-sucursal plataforma-sucursal-mysql
systemctl is-enabled plataforma-sucursal plataforma-sucursal-mysql
systemctl list-timers 'plataforma-sucursal-*' --no-pager
sudo journalctl -u plataforma-sucursal -n 50 --no-pager
```

Con un MySQL existente no hay unidad `plataforma-sucursal-mysql`: quítela de las dos primeras órdenes.

- **Esperado:** `active` y `enabled` en cada servicio. Reinicie el equipo una vez (`sudo reboot`) y repita: deben volver solos.
- **Si no coincide:** `systemctl status plataforma-sucursal --no-pager` y avise con el texto. No borre nada en `/opt/plataforma`.

El registro de la instalación está en `/opt/plataforma/registro/instalacion.log` (solo administrador).

## 8. Certificado y confianza en las PCs

**Validación:** validada en CI (Ubuntu 26.04) — `probar-linux.sh` (autoridad local, renovación y `confiar-pc.sh` en el propio servidor).

**Validación:** pendiente de validar en una instalación real (PCs y navegadores de la sucursal).

**Enlazar con un central en red local.** Antes de `enlazar-central`, la sucursal debe confiar en la autoridad del central: `sudo ./confiar-central.sh --archivo <autoridad-central.crt> --huella <huella> --nombre <nombre-del-central> --ip-central <ip>` (la huella llega por otro medio que el archivo) y `sudo ./confiar-central.sh --probar --url https://<nombre-del-central>`. Con un central público de certificado reconocido por el sistema no hace falta. Detalle de la matriz de redes en [`instalacion-central-linux.md`](instalacion-central-linux.md). **No ejecute `enlazar-central` contra un central real** mientras la ficha IT-727c siga bloqueada.

#### Cómo se conecta la sucursal con el central (matriz de redes)

| Caso | Qué pone usted | Qué prueba la integración continua |
|---|---|---|
| **A.** Central y sucursal en la misma red | Nombre del central en el DNS o en el equipo de la sucursal (`confiar-central --ip-central`); IP fija o reservada | Una red, de punta a punta |
| **B1.** Redes distintas con una VPN o un router que enruta | La ruta de ida y de vuelta (o la VPN) y que el 443 del central sea alcanzable | Dos redes y un router; sin la ruta, `confiar-central` falla en el paso 2 |
| **B2.** Un router que traduce direcciones (DNAT) y filtra por origen | Un reenvío de un puerto del router (p. ej. el 8443) al 443 del central, y el filtro que deja pasar solo a las sucursales | Con el reenvío, funciona; hacia otro servidor, falla en el paso 3; desde un equipo ajeno el puerto no abre |
| **C1.** Central público con un certificado de una autoridad pública | Dominio, certificado y llave | Con una raíz de prueba en el almacén del sistema |
| **C2, C3** | — | Todavía no disponible (IT-1268) |

**Probar el filtro (B2).** Desde un equipo que **no** sea una sucursal, abra una conexión al puerto del router (`bash -c '</dev/tcp/<router>/<puerto>'` con `timeout`): no debe abrir.

#### Si cambia la IP del central (§4.1)
- **La sucursal entra por el nombre:** basta que el DNS (o la línea que dejó `confiar-central --ip-central`) apunte a la IP nueva; repita `confiar-central.sh --archivo … --huella … --nombre <nombre> --ip-central <ip-nueva>` y `--probar`. La autoridad no cambia.
- **La sucursal entra por IP (`--ip`):** la autoridad y el certificado solo admiten la IP con que se instaló y el instalador se niega a repetir con otra. Hay que reinstalar el central con la IP nueva (autoridad nueva), entregar la **huella nueva por otro medio** y repetir `confiar-central` en cada sucursal. **Asigne al central una IP fija o reservada** para no llegar aquí.

#### El portal en las PC
Las PC de la sucursal que administran el portal del central deben confiar en la autoridad del central: copie **solo** el certificado público y corra `sudo ./confiar-pc.sh autoridad-central.crt --huella <huella>` (del paquete de la sucursal; siempre con `--huella`, solo en las PC que lo administran). Firefox usa su propio almacén de certificados: impórtela allí aparte.


El instalador crea una **autoridad local** propia (10 años) y un certificado del servidor (730 días) que se renueva solo cuando le quedan menos de 60. Cada PC debe confiar en la autoridad; la renovación no obliga a repetirlo.

1. En el servidor, copie **solo** el certificado público. Nunca copie la carpeta `secretos`:

```bash
sudo install -m 644 /opt/plataforma/pki/autoridad-local.crt <carpeta-de-descarga>/
```

2. Llévelo a cada PC por un medio de confianza (memoria USB o `scp`).
3. En una **PC con Windows**: necesita `confiar-pc.ps1` y la carpeta `lib` del paquete `.zip`. En PowerShell como administrador: `.\confiar-pc.ps1 -Archivo .\autoridad-local.crt -Huella "<huella>"`
4. En una **PC con Linux**: `sudo ./confiar-pc.sh autoridad-local.crt --huella <huella>`

- **Esperado:** el guion dice `Listo:` y al abrir `https://<servidor>:<puerto>` no hay aviso de certificado.
- **Si no coincide** (por ejemplo, la huella no coincide): no continúe y avise.

Firefox usa su propio almacén: en `about:config` ponga `security.enterprise_roots.enabled` en `true`, o importe la autoridad en Ajustes → Certificados. Las tabletas y teléfonos no se cubren aquí.

Si la tarea de renovación falla: `sudo tail -n 5 /opt/plataforma/registro/renovar-certificado.log`.

## 8 bis. Sucursal en un servidor público (VPS): `--red publico` (IT-1268)

Solo en Linux. Es **otra modalidad**, no la normal: la sucursal está en internet, con certificado público (sin `confiar-pc` en las PC) y **sin internet las PC no venden**. Para un mostrador se recomienda la red local de las secciones anteriores. Todo el detalle está en `instalador/LEEME.md`, «Sucursal en servidor público»; aquí, lo que se hace.

**Antes de empezar (del cliente, no del instalador):**
1. El **dominio** (uno solo, público) debe resolver, en el DNS, a la **IP pública** de este servidor.
2. El proveedor del VPS debe dejar llegar el puerto 80 (lo necesita la autoridad de certificados para validar) y el 443.
3. Un **cortafuegos ufw activo** que niegue por omisión la entrada, **con IPv6** (`IPV6=yes` en `/etc/default/ufw`) y **sin** una regla que abra el 443 a todos. El instalador no lo activa. Antes de activarlo deje entrar su SSH: `sudo ufw allow from <su IP> to any port 22 proto tcp; sudo ufw default deny incoming; sudo ufw enable`. **De momento solo se admite ufw**: con firewalld, nftables o iptables a mano el instalador se niega y lo dice.
4. La **lista de IP o rangos** que pueden llegar al 443 (las IP fijas de la tienda o las de su VPN). Si las PC tienen IP que cambian, use una VPN; no amplíe la lista. No se admite `0.0.0.0/0` ni `::/0`.

**Instalar:**
```
sudo ./instalar.sh --red publico --direccion <dominio> --correo-certificado <correo> \
     --permitir-desde <ip1>,<rango2> --confirmo-sin-internet "SIN INTERNET NO SE VENDE" [los datos del negocio de siempre]
```
Si falta o falla alguna condición, sale con **3** y **no cambia nada**; el mensaje dice cuál. Si el puerto 80 o el DNS no llegan, el instalador espera hasta tres minutos el certificado y se detiene mostrando el registro del emisor; corrija y repita (es repetible).

**Después:** las PC abren `https://<dominio>` sin advertencia; el equipo autorizado entra y uno no autorizado no. No hay autoridad local ni `confiar-pc`. El certificado se renueva solo (un emisor aparte, solo por el puerto 80) y una tarea cada hora lo convierte para el servidor, **sin reiniciarlo**. Si la renovación falla y al certificado vigente le quedan menos de 14 días, la tarea falla y deja el aviso en `<carpeta>/registro/alertas.log`: revíselo (y `journalctl -u plataforma-sucursal-emisor`).

**Cuidado con el cortafuegos al cambiar de red:** de local a público, una regla anterior que abra el 443 a todos (la que puso el modo local) hace que el instalador se NIEGUE (sale 3, no cambia nada): ciérrela antes con `ufw delete` y repita. Al revés, de público a local el 443 se reabre a todos y las reglas por rango y la del 80 quedan: revíselas con `ufw status`.

**Pasar de local a público (`--cambiar-red`):** se reinstala con las opciones de arriba y `--cambiar-red`. **Hay que autorizar de nuevo cada PC**: su llave pertenece a la dirección anterior; en las PC con certificado se repite el guion de autorizar. El servicio se reinicia en ese paso.

**Límites y lo que no cubre la CI:** `restaurar.sh` reinstala como `local` (para público, pase las opciones a mano al instalador). La CI prueba todo con un emisor ACME de prueba (Pebble) y direcciones de documentación; **Let's Encrypt, el DNS y un VPS reales se comprueban a mano, con acta**, en la primera instalación (guarde el resultado en `docs/aceptacion/`).

## 9. Activación de la primera PC y licencia

**Validación:** validada en CI (Ubuntu 26.04) — `probar-linux.sh` (el instalador emite el código de la primera PC).

**Validación:** pendiente de validar en una instalación real (activar una PC desde el navegador).

1. Con la PC ya preparada (sección 8), tenga el código del instalador. Si venció (15 minutos), pida otro en el servidor:

```bash
sudo /opt/plataforma/comando.sh codigo-primera-pc --nombre "Caja 1" --tipo caja --sucursal <código>
```

Si la sucursal ya tiene una PC activa, el comando pide agregar `--confirmar`.

2. En la PC, abra `https://<servidor>:<puerto>`. En «Activar esta computadora» escriba el código de 8 dígitos. En PCs con Windows puede autorizarla con `autorizar-equipo.ps1` (va en el paquete `.zip`): siga `docs/guias/autorizar-equipos.md`.
3. Entre con el usuario administrador y la contraseña temporal, y cámbiela.

- **Esperado:** aparece el inicio de sesión sin avisos y el administrador puede entrar.
- **Si no coincide:** pida un código nuevo una vez; si vuelve a fallar, avise.

**Licencia.** Instalar no pide licencia: según SPEC-SYN-004, una instalación nueva opera sin licencia durante la preparación y la venta no se detiene. Cargar una licencia **no es parte de esta instalación**.

En esta fase es correcto instalar sin licencia. No intente cargar una.

## 10. Comprobar con el humo posinstalación

**Validación:** validada en CI (Ubuntu 26.04) — `probar-linux.sh` (el humo corre sobre la instalación real, con los dos modos de MySQL).

**Validación:** pendiente de validar en una instalación real (llevar el guion al servidor y `--direccion-externa` desde su red).

El «humo» es un guion que comprueba la instalación. No escribe datos, no usa contraseñas y no imprime llaves. **No viene en el paquete**: bájelo del repositorio, del **mismo commit** que el paquete, en el equipo donde tiene `gh`. Use una terminal de Linux o Git Bash; **no PowerShell**, que cambia el formato del archivo al guardarlo:

```bash
gh api repos/<propietario>/<repositorio>/actions/runs/<id-de-corrida> -q .head_sha
gh api -H "Accept: application/vnd.github.raw" "repos/<propietario>/<repositorio>/contents/refaccionarias-platform/instalador/pruebas/humo-posinstalacion.sh?ref=<commit>" > humo-posinstalacion.sh
```

`<commit>` es lo que imprime la primera orden. Copie el archivo al servidor y córralo:

```bash
sudo bash ./humo-posinstalacion.sh --carpeta /opt/plataforma --huella <huella> --version-esperada <versión>
echo $?
```

Use la huella que **mostró el instalador**, no una calculada del archivo. Si cambió el puerto, agregue `--url https://127.0.0.1:<puerto>`; si cambió el nombre del servicio, `--servicio <nombre>`. Para probar los puertos cerrados con una dirección concreta, `--direccion-externa <ip-del-servidor>`.

- **Esperado:** una línea `PASA` por comprobación, `RESULTADO: PASA` al final y código `0`. Un `AVISO` no lo hace fallar, pero léalo.
- **Si no coincide:** vaya a la sección 11.

Comprueba: servicio activo, salud y base de datos, migraciones, versión, certificado y huella, puerto de MySQL cerrado desde fuera, carpeta de respaldo escribible, una ruta protegida que responde 401 o 403 sin sesión, y la aplicación web.

## 11. Si el humo dice FALLA

**Validación:** pendiente de validar en una instalación real (los remedios; los casos de falla solo se han probado simulados).

**No empiece a vender con un `FALLA` sin resolver.** Copie la salida completa (no lleva contraseñas), revise lo de la tabla y, tras corregir, corra el humo otra vez. Si falla dos veces, avise.

| La línea `FALLA` dice | Causa probable | Qué revisar |
|---|---|---|
| `servicio inactivo` | El servidor no está en marcha | `systemctl status plataforma-sucursal --no-pager`; `sudo journalctl -u plataforma-sucursal -n 50 --no-pager` |
| `salud no responde ok` | Servidor detenido, otro puerto o certificado | Lo anterior; el `--url` que dio al humo |
| `la base de datos no responde ok` | MySQL detenido o inaccesible | `systemctl status plataforma-sucursal-mysql --no-pager` o su MySQL existente |
| `carpeta de migraciones vacía o ausente` | Instalación incompleta o `--carpeta` equivocada | Repita el instalador con la misma versión |
| `no hay VERSION en la carpeta` | `--carpeta` equivocada o instalación incompleta | La carpeta; repita el instalador |
| `distinta de la esperada` | Hay instalada otra versión | El `--version-esperada`; si la actualización volvió atrás, vea la sección 14 |
| `no existe la autoridad local` | `--carpeta` equivocada o falta `pki/` | La carpeta; avise si no aparece |
| `el servidor no presentó certificado` | Servidor detenido o puerto equivocado | Servicio y `--url` |
| `certificado vencido` | La renovación diaria no ha funcionado | `renovar-certificado.log`; `sudo systemctl start plataforma-sucursal-renovar-certificado.service` |
| `no verifica contra la autoridad local` | El certificado no es de esta autoridad | No borre nada; avise |
| `falta --huella` | No dio la huella | Repita con `--huella <huella>` |
| `huella distinta` | Copió mal la huella o la autoridad se renovó | Compare con la anotada. Si no cambió la autoridad a propósito, avise: no confíe en ella |
| `abierto en` | El puerto de MySQL se ve desde la red | Con MySQL existente en este equipo: que escuche solo en `127.0.0.1` o ciérrelo en el cortafuegos |
| `ruta de respaldo no escribible` | El disco no está montado o es de solo lectura | `df <carpeta-respaldos>`; monte el disco |
| `debía ser 401 o 403` | Una ruta protegida responde sin sesión | **Grave:** no ponga el servidor en uso y avise |
| `no enlaza el paquete principal` | La aplicación web no se está sirviendo | Repita el instalador; avise |
| `web sin Taller encendido` | El paquete no es el esperado | Versión y origen del paquete; avise |
| `banderas.json: el servidor respondió` | El servidor contestó un error | Estado del servicio; avise |
| `banderas.json de la demo apaga Taller` | Solo en la demostración (`--tipo demo`) | No aplica a una sucursal real |
| `existe banderas.json en una instalación normal` | Quedó una marca de demostración | Avise; no lo borre a mano |

## 12. Respaldo programado

**Validación:** validada en CI (Ubuntu 26.04) — `probar-respaldo-linux.sh` (programar, respaldar, verificar y negar destinos malos).

**Validación:** pendiente de validar en una instalación real (disco externo o recurso de red y su montaje al arrancar).

**Sin este paso no hay respaldo.** El destino debe existir, admitir escritura y estar en **otro disco**, ya montado (y configurado para montarse solo al arrancar). Compruebe que es otro: `df <carpeta-respaldos> /opt` debe mostrar dos sistemas de archivos distintos.

Puede programarlo al instalar o después, repitiendo el instalador con **los mismos parámetros** de la sección 5 y:

```bash
sudo ./instalar.sh <los parámetros de la sección 5> --respaldo-destino <carpeta-respaldos> --respaldo-hora 02:00 --respaldo-dias 14
```

La primera vez muestra la **clave de recuperación**: anótela fuera del servidor. Luego hace un primer respaldo. Guarda 14 días y siempre los 7 más recientes. Incluye la base, los archivos adjuntos, la configuración y los secretos, cifrados.

```bash
sudo /opt/plataforma/respaldo.sh
sudo ls -l <carpeta-respaldos>
sudo tail -n 20 /opt/plataforma/registro/respaldo.log
systemctl list-timers plataforma-sucursal-respaldo.timer --no-pager
```

Compruebe que un respaldo se puede abrir con **su** clave anotada:

```bash
sudo -s
read -rs PLATAFORMA_CLAVE_RECUPERACION; export PLATAFORMA_CLAVE_RECUPERACION
/opt/plataforma/respaldo.sh --verificar <carpeta-respaldos>/<archivo>.respaldo
unset PLATAFORMA_CLAVE_RECUPERACION; exit
```

- **Esperado:** un archivo `.respaldo` de hoy y `Respaldo válido: se descifra y está completo`.
- **Si no coincide:** `RESPALDO FALLIDO` o `RESPALDO NO VÁLIDO` dicen la causa. Corríjala y repita; avise si persiste.

Si el instalador programó el respaldo pero terminó con error **antes** de mostrar la clave, no la volverá a mostrar: siga «Aviso sobre la clave de recuperación» de `LEEME.md`.

Conserve además una copia fuera del local: un disco conectado al mismo equipo no protege contra robo o incendio.

## 13. Restaurar un respaldo

**Validación:** validada en CI (Ubuntu 26.04) — `probar-respaldo-linux.sh` (restaurar en un equipo limpio y comparar los datos).

**Validación:** pendiente de validar en una instalación real (un segundo equipo físico).

Es para un **equipo limpio**: sin el servicio instalado y con `/opt/plataforma` vacía o inexistente. No sobrescribe una instalación. Necesita:

- las bibliotecas de la sección 1;
- el paquete de la **misma versión** del respaldo o una posterior;
- el archivo `.respaldo` (monte el disco) y la clave de recuperación.

En la carpeta del paquete:

```bash
sudo ./restaurar.sh --respaldo <carpeta-respaldos>/<archivo>.respaldo
```

Cuando pida `Clave de recuperación:`, tecléela (no se ve) y pulse Enter. No la escriba en la orden. Opciones para cambiar lo que trae el respaldo (`--direccion`, `--puerto`, `--respaldo-destino`, las de `--mysql`): `./restaurar.sh --ayuda`. Un nombre de servidor nuevo no cabe en la autoridad restaurada: restaure con el anterior y cambie después.

- **Esperado:** `Restauración terminada: ... sucursal(es) y ... usuario(s) restaurados; el servicio responde por HTTPS.` Las PCs siguen confiando y usan los mismos usuarios.
- **Si no coincide:** si dice que ya existe el servicio o que la carpeta tiene contenido, no es un equipo limpio; si dice que el paquete es más viejo, baje uno igual o posterior. Ante una falla a la mitad, lea el mensaje: dice qué quedó y cómo repetir.

**Antes de vender:** el respaldo no tiene lo vendido después de él y los folios pueden repetir folios ya impresos. Revise el último folio impreso. Corra el humo (sección 10) y no encienda el servidor anterior a la vez.

## 14. Actualizar y volver atrás

**Validación:** validada en CI (Ubuntu 26.04) — `probar-linux.sh` (respaldo previo, migración que falla y vuelta atrás, actualización cortada).

**Validación:** pendiente de validar en una instalación real (con un paquete publicado y datos reales).

1. Fuera del horario de venta, con un respaldo reciente verificado (sección 12).
2. Baje y compruebe el paquete nuevo (sección 2) y entre en su carpeta.
3. Corra `instalar.sh` **con los mismos datos** de la sección 5 (se piden también al actualizar; no hace falta `--modo`). Los valores guardados: `sudo cat /opt/plataforma/configuracion/parametros-instalacion.env`. El puerto y las opciones de respaldo que omita se conservan. La carpeta, el nombre del servicio, la base y los datos de MySQL deben ser los de la instalación.

El instalador respalda la base en `/opt/plataforma/respaldos/`, actualiza y comprueba. **Si algo falla, vuelve solo a la versión anterior con su base** y termina con error; lo capturado entre medio queda en un archivo `…-antes-de-volver-atras.sql.gz`: no lo borre.

- **Esperado:** `Actualización a <versión> terminada.` y, después, el humo con `RESULTADO: PASA`.
- **Si no coincide:** si la actualización se cortó (apagón), **corra otra vez el instalador** del paquete nuevo: recupera primero la versión anterior. Si el mensaje dice que el servicio quedó detenido, **no lo arranque a mano**; siga «Recuperación» de `LEEME.md` y avise.

No hay una orden aparte para volver a una versión anterior a voluntad. **No instale un paquete más antiguo para «volver atrás»**: el instalador lo trata como una actualización. Para eso, avise.

## 15. Desinstalar

**Validación:** validada en CI (Ubuntu 26.04) — `probar-linux.sh` (quita los servicios y conserva los datos).

**Validación:** pendiente de validar en una instalación real.

En la carpeta del paquete:

```bash
sudo ./desinstalar.sh
```

Quita los servicios y las tareas programadas, y cierra el puerto solo si lo abrió el instalador. **Conserva** la base, los respaldos, los secretos y la autoridad en `/opt/plataforma`; reinstalar con la misma carpeta los reutiliza. La desinstalación (tampoco con `--borrar-todo`) no quita el enlace `libaio.so.1` ni los paquetes de Ubuntu.

Para borrar **todo**, incluida la base, y sin vuelta atrás (saque antes un respaldo a otro disco):

```bash
sudo ./desinstalar.sh --borrar-todo --confirmo-borrar-todo
```

Con un MySQL existente, la base y las cuentas siguen en ese MySQL y las borra quien lo administra. Si cambió la carpeta o el servicio, agregue `--carpeta` y `--nombre-servicio`.

- **Esperado:** `Servicios quitados. Se conservan los datos, ...` (o `Se borró todo: ...`).
- **Si no coincide:** copie el mensaje y avise.

## 16. Lista de verificación

**Validación:** pendiente de validar en una instalación real (toda la lista, en Ubuntu Server 24.04).

Fecha: ____ / ____ / ________   Instaló: ______________________

Antes de instalar:

- [ ] Servidor con Ubuntu Server 24.04 de 64 bits y cuenta con `sudo`.
- [ ] Dirección fija o reservada, y nombre del servidor decidido.
- [ ] `libaio1t64`, `libnuma1` y `libncurses6` instalados (el instalador crea el enlace `libaio.so.1`).
- [ ] El paquete se comprobó con `sha256sum -c` y dijo `OK`.
- [ ] Datos del negocio confirmados, sin inventar ninguno.
- [ ] Si uso `ufw`: permití SSH antes de activarlo.

Al instalar:

- [ ] Terminó con `Instalación terminada.` y código 0 (si fue 4, cargué los catálogos del SAT).
- [ ] Contraseña temporal anotada en papel.
- [ ] Huella de la autoridad anotada completa.
- [ ] Clave de recuperación guardada fuera del servidor.

Comprobaciones:

- [ ] `plataforma-sucursal` (y su MySQL) activos y habilitados.
- [ ] Reinicié el equipo y los servicios volvieron solos.
- [ ] El humo posinstalación termina con `RESULTADO: PASA`.
- [ ] `sudo /opt/plataforma/comando.sh verificar-datos` termina con `Resultado: PASA`.
- [ ] La organización, la sucursal, el código y la zona horaria que muestra la aplicación son correctos.

PCs:

- [ ] Cada PC confía en la autoridad y abre `https://<servidor>` sin avisos.
- [ ] La primera PC quedó activada.
- [ ] Entré con el administrador y cambié la contraseña temporal.

Respaldo:

- [ ] El destino está en otro disco y se monta solo al arrancar.
- [ ] Hay un `.respaldo` de hoy y pasa `respaldo.sh --verificar` con la clave anotada.
- [ ] Tengo una copia fuera del local o sé cómo hacerla.
- [ ] Fijé una fecha para probar una restauración en otro equipo: ____ / ____ / ________

Pendientes:

- [ ] Anoté lo que no coincidió con la guía en Ubuntu 24.04 y lo entregué.
- [ ] No cargué ninguna licencia (en esta fase se instala sin ella).
- [ ] No intenté enlazar la sucursal con un servidor central (todavía no funciona).
