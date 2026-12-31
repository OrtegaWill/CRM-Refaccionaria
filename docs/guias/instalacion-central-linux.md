# Instalar el servidor central en Ubuntu Server 24.04

Guía paso a paso del central (SPEC-INS-002). La ejecuta una persona con permisos de administrador en el servidor.

> **Dos modos de red.** `--red publico` (por omisión): un dominio que resuelva a una IP pública del equipo, con certificado de Let's Encrypt (ACME) o por archivo. `--red local` (SPEC-INS-002, enmienda DEC-342): el central en una red privada, con una **autoridad propia** limitada a su nombre (y a su IP si se da `--ip`), certificado de 90 días que se renueva solo y solo el puerto 443. El nombre en red local es el del equipo (con o sin punto; sin `localhost` ni `.local`); no distingue mayúsculas.

**Red local, en corto.** (1) `sudo ./instalar.sh --red local --dominio <nombre> --ip <ip-privada> …`. (2) Obtenga la **huella** de la autoridad con `sudo ./instalar.sh --mostrar-autoridad` y entréguela a cada sucursal **por otro medio que el archivo** (llamada, mensaje, papel). (3) En cada sucursal: `sudo ./confiar-central.sh --archivo <autoridad-central.crt> --huella <huella> --nombre <nombre> --ip-central <ip>` y luego `--probar`. (4) Asigne al central una **IP fija o reservada**: si cambia, la autoridad y el certificado ya no valen y hay que repetir el proceso (`--renovar-autoridad` y volver a confiar). Para rotar la autoridad sin cortar: `--preparar-autoridad`, agregarla en cada sucursal y `--activar-autoridad`; después `confiar-central --quitar <huella>` retira la anterior.

`confiar-central.sh --probar` imprime cuatro comprobaciones: 1. nombre resuelve, 2. el puerto responde, 3. el certificado valida con la autoridad guardada (o el almacén del sistema si no hay), 4. la salud responde. Un `FALLA  n.` dice cuál falló.

### Cómo se conecta la sucursal con el central (matriz de redes)

| Caso | Qué pone usted | Qué prueba la integración continua |
|---|---|---|
| **A.** Central y sucursal en la misma red | Nombre del central en el DNS o en el equipo de la sucursal (`confiar-central --ip-central`); IP fija o reservada | Una red, de punta a punta |
| **B1.** Redes distintas con una VPN o un router que enruta | La ruta de ida y de vuelta (o la VPN) y que el 443 del central sea alcanzable | Dos redes y un router; sin la ruta, `confiar-central` falla en el paso 2 |
| **B2.** Un router que traduce direcciones (DNAT) y filtra por origen | Un reenvío de un puerto del router (p. ej. el 8443) al 443 del central, y el filtro que deja pasar solo a las sucursales | Con el reenvío, funciona; hacia otro servidor, falla en el paso 3; desde un equipo ajeno el puerto no abre |
| **C1.** Central público con un certificado de una autoridad pública | Dominio, certificado y llave | Con una raíz de prueba en el almacén del sistema |
| **C2, C3** | — | Todavía no disponible (IT-1268) |

**Probar el filtro (B2).** Desde un equipo que **no** sea una sucursal, abra una conexión al puerto del router (`bash -c '</dev/tcp/<router>/<puerto>'` con `timeout`): no debe abrir.

### Si cambia la IP del central (§4.1)
- **La sucursal entra por el nombre:** basta que el DNS (o la línea que dejó `confiar-central --ip-central`) apunte a la IP nueva; repita `confiar-central.sh --archivo … --huella … --nombre <nombre> --ip-central <ip-nueva>` y `--probar`. La autoridad no cambia.
- **La sucursal entra por IP (`--ip`):** la autoridad y el certificado solo admiten la IP con que se instaló y el instalador se niega a repetir con otra. Hay que reinstalar el central con la IP nueva (autoridad nueva), entregar la **huella nueva por otro medio** y repetir `confiar-central` en cada sucursal. **Asigne al central una IP fija o reservada** para no llegar aquí.

### El portal en las PC
Quien administre desde una PC debe confiar en la autoridad de ese equipo: copie **solo** el certificado público y corra `sudo ./confiar-pc.sh autoridad-central.crt --huella <huella>` (del paquete de la sucursal; siempre con `--huella`, solo en las PC que lo administran). Firefox usa su propio almacén de certificados: impórtela allí aparte.

**Con certificado por archivo (`--certificado-archivo`)**, si viene de una autoridad que el sistema de la sucursal ya conoce, la sucursal lo acepta sin `confiar-central`.

**La integración continua prueba Ubuntu 22.04, 24.04 y 26.04** (flujo `instalador-central`, corrida 52564029127, commit `d6ac05dfc`, donde `ubuntu-latest` es Ubuntu 26.04), en máquinas desechables. Eso no sustituye la validación en un servidor real.

**Cómo leer las marcas.** Cada sección lleva una línea «Validación». La que nombra un guion `probar-*.sh` dice qué se probó en la integración continua, en máquinas desechables, con certificado de prueba y con el MySQL que instala el propio instalador. Todo lo demás está **pendiente de validar en una instalación real**.

**Marcadores.** Sustituya en su equipo, nunca en el repositorio: `<usuario>`, `<servidor>`, `<dominio>`, `<correo>`, `<organización>`, `<versión>`, `<carpeta-respaldos>` y `<carpeta-de-descarga>`.

**Valores por omisión que usa esta guía:** carpeta de instalación `/opt/plataforma-central` y servicio `plataforma-central`. Si cambia alguno, pase `--carpeta` o `--nombre-servicio` y ajuste las órdenes.

## 1. Antes de empezar

**Validación:** validada en CI (Ubuntu 22.04, 24.04 y 26.04) — probar-central-linux.sh prueba las negativas (puerto 80 ocupado, variables fiscales en el entorno, carpeta de una sucursal), prepara `libaio` y `libnuma` y, donde Ubuntu trae `libaio.so.1t64`, comprueba que el instalador crea el enlace. No prueba un equipo sin `libncurses6`.

**Validación:** pendiente de validar en una instalación real (un servidor con Ubuntu 24.04 y su tamaño, para el que esta guía no da cifra).

Necesita:

- Un equipo Linux x86_64 con systemd. El central y una sucursal **nunca** van en la misma máquina ni en la misma carpeta.
- Acceso de administrador (`sudo`).
- Internet desde el servidor: el instalador descarga MySQL y, si el equipo no tiene ya un Caddy, también Caddy.
- Los puertos 80 y 443 libres (sección 3) y alcanzables desde internet.
- Un dominio propio cuyo DNS apunte a una IP pública de una interfaz del equipo.
- Dos lugares fuera del servidor para las copias de la clave de firma (sección 7).
- Un destino de respaldo ya montado en otro sistema de archivos (sección 12). Puede configurarlo después.
- Una aplicación de códigos (segundo factor) para quien entre al portal.

No hace falta una licencia: instalar el central no pide ninguna. En esta fase se instala sin licencia.

El central **nunca timbra**: no ponga certificados fiscales (CSD) ni variables del PAC en el equipo; el instalador se niega.

**Paso 1. Compruebe el sistema.**

```bash
lsb_release -d
uname -m
```

Esperado: Ubuntu 24.04 y `x86_64`.
Si no coincide: otra arquitectura no está soportada. Otra versión de Ubuntu cambia las bibliotecas del paso 3.

**Paso 2. Compruebe los programas que el instalador exige.**

```bash
sudo bash -c 'for c in openssl curl tar xz sha256sum ss runuser gzip flock stat od sed getent awk grep ldd install mktemp useradd; do command -v "$c" > /dev/null || echo "falta $c"; done'
```

Esperado: no imprime nada.
Si no coincide: instale el paquete que trae el programa que falta. El instalador **no instala paquetes del sistema** y se niega con el código 3.

**Paso 3. Instale las bibliotecas que necesita MySQL en 24.04.**

```bash
sudo apt-get update
sudo apt-get install -y libaio1t64 libnuma1 libncurses6
```

MySQL busca `libaio.so.1` y Ubuntu 24.04 entrega esa biblioteca como `libaio.so.1t64`: el instalador crea el enlace `libaio.so.1` si falta, y no cambia uno que ya exista. Vale para paquetes armados con ese cambio (IT-1269, en `main` desde el commit `a39b7e747`); con un paquete anterior, baje uno más reciente (sección 2).

`libncurses6` la pide el programa cliente de MySQL. En Ubuntu Server normalmente ya viene; en una imagen mínima puede faltar, y el instalador no la comprueba.

Esperado: `apt-get` termina sin errores.
Si no coincide: no siga. Sin `libaio1t64` y `libnuma1` el instalador falla con «A MySQL le faltan bibliotecas del sistema»; sin `libncurses6`, vea la tabla de la sección 6.

## 2. Obtener y comprobar el paquete

**Validación:** validada en CI (Ubuntu 22.04, 24.04 y 26.04) — el flujo comprueba el paquete con `sha256sum -c` y lo analiza en busca de secretos, y probar-central-linux.sh instala ese mismo paquete.

**Validación:** pendiente de validar en una instalación real (la descarga a su equipo y la copia al servidor).

El paquete del central sale del flujo `instalador-central`, en el artefacto **`paquete-central`**, y **vence a los 3 días**. El flujo `liberacion` no arma el paquete del central. Se baja de la corrida de integración continua con `gh run download`.

**Paso 1. Elija la corrida.** En un equipo con `gh` autenticado y desde una copia del repositorio:

```bash
gh run list -w instalador-central.yml -b main -s success -L 5
```

Esperado: corridas en verde de la rama `main`, de hace menos de 3 días. Anote el número de la más reciente.
Si no coincide: el flujo corre a diario sobre `main`. También puede lanzarlo con `gh workflow run instalador-central.yml -r main` y esperar a que termine en verde. No use paquetes de corridas de pull requests.

**Paso 2. Descargue el artefacto.**

```bash
gh run download <número-de-la-corrida> -n paquete-central -D <carpeta-de-descarga>
ls <carpeta-de-descarga>
```

Esperado: dos archivos, `plataforma-central-<versión>-linux-x64.tar.gz` y el mismo nombre terminado en `.sha256`.
Si no coincide: si `gh` dice que no hay artefacto, ya venció; vuelva al paso 1.

**Paso 3. Cópielos al servidor.**

```bash
scp <carpeta-de-descarga>/plataforma-central-* <usuario>@<servidor>:
```

Esperado: los dos archivos quedan en la carpeta de inicio de `<usuario>`.

**Paso 4. Pásese a una carpeta de root a la que nadie más pueda escribir, compruebe y desempaque.** Desde la carpeta donde quedaron los archivos:

```bash
sudo install -d -m 700 /root/paquete-central
sudo cp plataforma-central-* /root/paquete-central/
sudo -i
cd /root/paquete-central
sha256sum -c plataforma-central-*.sha256
tar -xzf plataforma-central-<versión>-linux-x64.tar.gz
cd plataforma-central-<versión>-linux-x64
./instalar.sh --ayuda
```

Esperado: la suma dice `OK` y la ayuda lista las opciones.
Si no coincide: **no instale**. Vuelva a descargar.

El empaquetador rechaza llaves y secretos que reconoce por texto o por nombre; no detecta un `.p12` o `.pfx` guardado con otro nombre. No meta archivos propios en la carpeta del paquete.

## 3. Dominio, puertos y cortafuegos

**Validación:** validada en CI (Ubuntu 22.04, 24.04 y 26.04) — probar-central-linux.sh prueba que con el 80 ocupado se niega y que MySQL y Kestrel escuchan solo en el equipo; probar-central-desinstalar.sh prueba el cierre de puertos con un `ufw` simulado.

**Validación:** pendiente de validar en una instalación real (DNS, router o proveedor, y un `ufw` activo).

| Puerto | Quién lo usa | Alcance |
|---|---|---|
| 80 | Caddy (redirige a HTTPS; ACME) | Público |
| 443 | Caddy (portal y API) | Público |
| 3306 | MySQL | Solo `127.0.0.1` |
| 5080 | El servicio de la plataforma | Solo `127.0.0.1` |

`<dominio>` debe ser un nombre con al menos un punto; una dirección IP no sirve.

**Paso 1. Compruebe que los puertos están libres.**

```bash
sudo ss -ltnp | grep -E ':(80|443|3306|5080) '
```

Esperado: no imprime nada.
Si no coincide: en el 80 o el 443, el instalador se niega si hay otro servidor web, incluido un Caddy que no sea de esta instalación; deténgalo y desactívelo. El 3306 y el 5080 se cambian con `--mysql-puerto` y `--puerto-interno`.

**Paso 2. Compruebe el DNS.**

```bash
getent ahosts <dominio>
ip -o addr show
```

Esperado: alguna dirección del primer comando aparece en el segundo.
Si no coincide: el instalador se niega con «El dominio no resuelve a una IP de este equipo». Pasa, por ejemplo, detrás de un router o de un NAT, donde la dirección pública no está en ninguna interfaz; ese montaje no está soportado. `getent` también lee `/etc/hosts`: pasar esta comprobación no demuestra que internet llegue al equipo.

**Paso 3. Cortafuegos.** No se activa `ufw` solo: el instalador **no lo activa**; si ya está activo, abre el 80 y el 443 y anota lo que abrió para cerrarlo al desinstalar.

Si decide activarlo, hágalo **antes de instalar** y **permita primero SSH**, o perderá el acceso al servidor:

```bash
sudo ufw allow OpenSSH      # si SSH usa otro puerto, permita ese puerto
sudo ufw enable
sudo ufw status
```

Esperado: `Status: active` y la regla de SSH en la lista.
Si no coincide: no cierre su sesión hasta comprobar que puede abrir otra por SSH.

Si activa `ufw` **después** de instalar, abra usted los puertos (`sudo ufw allow 80/tcp` y `sudo ufw allow 443/tcp`); la desinstalación no los cerrará.

El router, el proveedor o el cortafuegos externo se configuran aparte; el instalador no los toca.

## 4. Certificado

**Validación:** validada en CI (Ubuntu 22.04, 24.04 y 26.04) — probar-central-linux.sh instala con certificado por archivo; probar-central-desinstalar.sh prueba la alerta de vencimiento.

**Validación:** pendiente de validar en una instalación real (Let's Encrypt y su renovación; la integración continua solo usa certificado por archivo).

Con Let's Encrypt no hay que preparar archivos. Al instalar pase `--correo-certificado <correo>`: es el correo de la cuenta ACME. Necesita el DNS correcto y el puerto 80 abierto desde internet. Caddy renueva solo.

**Certificado por archivo: solo para pruebas.** El instalador lo admite (`--certificado-archivo` y `--llave-certificado-archivo`), termina con el código 4 y avisa que no es para producción y que las sucursales lo rechazarán. No sirve para poner el central en una red local. El modo de pruebas en una sola máquina está en [`central-modo-pruebas.md`](central-modo-pruebas.md).

**Alerta.** Un temporizador diario avisa si el certificado que sirve Caddy vence en 14 días o menos, o si no se puede leer. El aviso queda **solo** en `/opt/plataforma-central/registro/alertas.log` y en el journal, y la unidad queda fallida. No hay correo ni aviso en el portal. Revíselo con `systemctl --failed`.

Cambiar `<dominio>` o el tipo de certificado en un central ya instalado no está probado. Si tiene que repetir el instalador con otro dominio, detenga antes Caddy (`sudo systemctl stop plataforma-central-caddy`) para que el instalador lo arranque con la configuración nueva.

## 5. MySQL: el que instala el guion o uno existente

**Validación:** validada en CI (Ubuntu 22.04, 24.04 y 26.04) — probar-central-linux.sh instala el MySQL que trae el guion, comprueba que solo escucha en `127.0.0.1` y que la cuenta de la aplicación no puede alterar la bitácora.

**Validación:** pendiente de validar en una instalación real (todo `--mysql existente`).

**Recomendado: deje que el instalador instale MySQL** (es la omisión; no agregue nada). Lo descarga, comprueba su suma, lo deja en `/opt/plataforma-central/mysql` con su servicio propio y solo en `127.0.0.1`.

Sin internet, descargue antes el archivo de MySQL que nombra `descargas.txt` (dentro del paquete, línea `mysql-linux`) y agregue `--paquete-mysql <archivo>`.

**MySQL existente.** Si lo usa:

- Servidor MySQL **8.4** y sus clientes `mysql` y `mysqldump` 8.4 en el servidor central.
- Opciones `--mysql existente`, `--mysql-anfitrion`, `--mysql-puerto` y `--mysql-admin-usuario`.
- La contraseña de administrador va en la variable `PLATAFORMA_MYSQL_ADMIN_CONTRASENA`, solo la primera vez; no la escriba como argumento. En una sesión de root:

```bash
read -rs PLATAFORMA_MYSQL_ADMIN_CONTRASENA && export PLATAFORMA_MYSQL_ADMIN_CONTRASENA
```

- Si la base ya tiene los datos de este mismo central, agregue `--confirmo-base-con-datos`. Una base con datos de otra aplicación se rechaza.

## 6. Instalar

**Validación:** validada en CI (Ubuntu 22.04, 24.04 y 26.04) — probar-central-linux.sh prueba la instalación nueva y que repetirla con la misma versión no cambia archivos, llaves ni contraseñas.

**Validación:** pendiente de validar en una instalación real (con datos reales y con Let's Encrypt).

Antes de ejecutar:

- Lea las secciones 7 y 8: durante la instalación aparecen cosas que **se muestran una sola vez**.
- No redirija la salida a un archivo ni la comparta: lleva invitaciones y, con respaldo, la clave de recuperación.
- Si quiere el respaldo desde el inicio, agregue al comando las opciones de la sección 12.

**Paso 1. Desde la carpeta del paquete, ejecute:**

```bash
sudo ./instalar.sh --dominio <dominio> --correo-certificado <correo> --clave-firma generar \
     --operador-correo <correo> --operador-organizacion-nombre "<organización>"
```

Opcional, para invitar de una vez al primer administrador de la organización cliente, agregue **los dos**: `--admin-correo <correo> --organizacion "<organización>"`.

Qué es cada cosa:

- El **operador** es la primera cuenta del proveedor en el portal.
- `--clave-firma` es obligatoria en una instalación nueva: `generar`, `archivo:<ruta>` (una clave privada ECDSA P-256 que ya tenga, sin contraseña) o `ninguna` (el central no publica versiones hasta que la ponga).
- Los secretos nunca van como argumento.

**Paso 2. Atienda lo que pida:** la clave de firma (sección 7) y la invitación (sección 8).

Esperado: una línea «Central `<versión>` instalado: `https://<dominio>` (salud y portal responden)…».

**Paso 3. Revise el código de salida.**

```bash
echo $?
```

| Código | Significa | Qué hacer |
|---|---|---|
| 0 | Correcto | Siga |
| 4 | Instalado con avisos | Lea cada línea `AVISO:` (tabla siguiente) |
| 1 | Falló un paso ya iniciado | Corrija la causa y repita **el mismo comando completo** (salvo la migración que agota el tiempo, abajo) |
| 2 | Parámetros | Corrija el comando; `./instalar.sh --ayuda` |
| 3 | Se niega sin cambiar nada | Corrija la causa que nombra y repita |

Avisos que producen el código 4:

| Aviso | Qué hacer |
|---|---|
| «Sin destino de respaldo» | Configure el respaldo (sección 12) |
| «No se confirmaron las copias de la clave de firma» | Haga las copias y repita el instalador (sección 7) |
| «Sin clave de firma» | Esperado solo si pidió `ninguna` |
| «SSH permite entrar como root» o «SSH acepta contraseñas» | El instalador no cambia SSH. Revíselo usted; antes de quitar contraseñas compruebe que entra con llave |
| «No se pudo revisar la configuración de SSH» | Revísela a mano |
| «No están instaladas las actualizaciones automáticas» o «están instaladas pero apagadas» | Instale o active `unattended-upgrades` |
| «ufw ya tiene una regla limit, deny o reject» | El central no será alcanzable por ese puerto hasta que quite la regla |
| «La alerta del certificado no quedó programada» o «El respaldo remoto no quedó configurado» | Lea el aviso anterior y repita el instalador |

Fallas frecuentes (códigos 1 y 3):

| Mensaje | Remedio |
|---|---|
| «Falta el programa…» | Sección 1, paso 2 |
| «El paquete está alterado o incompleto» | Sección 2 |
| «El puerto 80 (o 443) lo ocupa…» | Sección 3, paso 1 |
| «El dominio… no resuelve a una IP de este equipo» | Sección 3, paso 2 |
| «A MySQL le faltan bibliotecas del sistema» | Sección 1, paso 3 |
| «IT-735: MySQL nuevo debe arrancar sin red…» | Ejecute `/opt/plataforma-central/mysql/bin/mysql --version`. Si dice `error while loading shared libraries`, instale la biblioteca que nombra (por ejemplo `libncurses6`, sección 1, paso 3) y repita |
| «El comando migrar falló» | Si arriba dice `The Command Timeout expired`, **no repita**: vea «Disco lento», abajo. Avise |
| «El puerto 3306 (MySQL) está ocupado» | Libérelo o use `--mysql-puerto` |
| «No se pudo descargar MySQL» o «No se pudo descargar Caddy» | Revise la salida a internet; para MySQL, sección 5 |
| «La comprobación final falló» | `journalctl -u plataforma-central -n 50 --no-pager` y `journalctl -u plataforma-central-caddy -n 50 --no-pager`; suele ser el certificado (DNS o puerto 80) |

Repetir el instalador con la misma versión ya instalada es seguro: no cambia archivos, llaves ni contraseñas. El detalle queda en `/opt/plataforma-central/registro/instalacion.log`.

**Disco lento (hasta que se integre IT-1279):** la migración inicial puede agotar el tiempo de espera (`The Command Timeout expired before the operation completed`). En ese caso **no repita la orden**: la migración que quedó a medias no se registra y al repetirla puede fallar con `Table '…' already exists`. Copie el mensaje y avise. Se observó al instalar una sucursal; el central usa el mismo ejecutor de migraciones, pero en el central no se ha reproducido.

## 7. Clave de firma de versiones

**Validación:** validada en CI (Ubuntu 22.04, 24.04 y 26.04) — probar-central-linux.sh prueba los permisos, la huella, el rechazo de claves que no sirven, el aviso sin `COPIAS HECHAS` y el reemplazo con confirmación.

**Validación:** pendiente de validar en una instalación real (las copias reales y su custodia).

La clave privada queda en `/opt/plataforma-central/secretos/firma/firma-versiones.pem` y solo la lee el servicio. **Si se pierde, hay que reconfigurar todas las sucursales.** El instalador se detiene y pide dos copias **cifradas**, en dos lugares distintos fuera del servidor.

**Paso 1.** Con el instalador esperando, abra una segunda sesión y cifre una copia (pide una contraseña; guárdela aparte de las copias):

```bash
sudo -i
openssl enc -aes-256-cbc -pbkdf2 -salt -in /opt/plataforma-central/secretos/firma/firma-versiones.pem -out /root/firma-versiones.pem.cifrada
openssl enc -d -aes-256-cbc -pbkdf2 -in /root/firma-versiones.pem.cifrada | cmp - /opt/plataforma-central/secretos/firma/firma-versiones.pem && echo "copia correcta"
```

Esperado: «copia correcta».
Si no coincide: repita el cifrado.

**Paso 2.** Lleve dos copias del archivo cifrado a dos lugares distintos fuera del servidor, y borre la de `/root` cuando las haya comprobado.

**Paso 3.** Vuelva a la sesión del instalador, escriba `COPIAS HECHAS` y pulse Enter.

Esperado: la instalación continúa sin el aviso de copias.
Si no coincide: el instalador sigue, termina con 4 y vuelve a pedirlo en cada corrida.

Anote la huella SHA-256 que muestra. Reemplazar la clave (`--reemplazar-clave-firma` junto con `--clave-firma`) exige escribir `REEMPLAZAR` y obliga a cambiar la clave pública en **todas** las sucursales.

## 8. Primeros accesos y licencia

**Validación:** validada en CI (Ubuntu 22.04, 24.04 y 26.04) — probar-central-linux.sh prueba que las invitaciones salen solo en la terminal (ni en el registro ni en el journal).

**Validación:** pendiente de validar en una instalación real (entrar al portal desde un navegador).

**Licencia:** instalar el central no pide ninguna; en esta fase se instala sin licencia y esta guía no tiene ningún paso para emitirla.

Al final de una instalación nueva aparece:

```
== Primer operador (la invitación se muestra UNA vez; guárdela ahora)
Organización creada: <identificador>
Invitación de un solo uso (se muestra una vez): <código>
Vence: <fecha>
```

**Paso 1.** Guarde el código en un gestor de contraseñas y anote el identificador de la organización.

**Paso 2.** Abra `https://<dominio>`, elija «Tengo un código de invitación» y escriba el código, su nombre y una contraseña.

**Paso 3.** Agregue a su aplicación de códigos el secreto del segundo factor (se muestra una sola vez), entre y genere sus códigos de recuperación.

Esperado: entra al portal sin aviso de certificado.
Si no coincide: si el código venció o se perdió, emita otro y vuelva al paso 2:

```bash
sudo /opt/plataforma-central/comando.sh crear-operador --correo <correo> --organizacion <identificador>
```

El portal pantalla por pantalla está en [`guia-del-portal.md`](guia-del-portal.md). El portal no envía correos: los códigos se entregan a mano.

## 9. Servicios systemd

**Validación:** validada en CI (Ubuntu 22.04, 24.04 y 26.04) — probar-central-linux.sh prueba el endurecimiento de las tres unidades y dónde pueden escribir.

**Validación:** pendiente de validar en una instalación real (el arranque tras reiniciar el equipo).

| Unidad | Para qué |
|---|---|
| `plataforma-central.service` | La plataforma |
| `plataforma-central-mysql.service` | MySQL (solo si lo instaló el guion) |
| `plataforma-central-caddy.service` | HTTPS |
| `plataforma-central-respaldo.service` y `.timer` | Respaldo diario (solo con destino) |
| `plataforma-central-alerta-certificado.service` y `.timer` | Alerta del certificado |

**Paso 1. Compruebe.**

```bash
systemctl is-active plataforma-central plataforma-central-mysql plataforma-central-caddy
systemctl list-timers 'plataforma-central-*'
systemctl --failed
```

Esperado: `active` tres veces, el temporizador de alerta (y el de respaldo si lo configuró) y ninguna unidad fallida.
Si no coincide: `journalctl -u <unidad> -n 50 --no-pager`.

**Paso 2. Reinicie el equipo una vez** (`sudo reboot`) y repita el paso 1.

Esperado: todo arranca sin intervención.

No edite las unidades a mano: el instalador las reescribe. El nivel de aislamiento se consulta con `systemd-analyze security plataforma-central.service`.

El instalador **solo avisa** sobre SSH y sobre las actualizaciones automáticas; no cambia ninguna de las dos cosas.

## 10. Comprobar con el humo del central

**Validación:** pendiente de validar en una instalación real. La integración continua no ejecuta este guion contra una instalación.

`humo-central.sh` **no viaja en el paquete**: está en el repositorio, en `refaccionarias-platform/instalador/pruebas/`. Solo lee; no cambia nada. No comprueba rutas protegidas sin credencial.

Con `--mysql existente` no exige la unidad de MySQL del central y, si MySQL está en otro equipo, avisa que no comprueba su puerto.

**Paso 1. Cópielo al servidor** desde su copia del repositorio:

```bash
scp refaccionarias-platform/instalador/pruebas/humo-central.sh <usuario>@<servidor>:
```

**Paso 2. Ejecútelo.**

```bash
sudo bash ./humo-central.sh --dominio <dominio>
```

Esperado: líneas `PASA` y al final «El central pasa el humo.» (código 0). Sin destino de respaldo aparece un `AVISO`.
Si no coincide: sección 11. El código 2 indica un parámetro mal escrito o que no hay instalación en la carpeta.

## 11. Si el humo dice FALLA

**Validación:** pendiente de validar en una instalación real.

Para casi todo, mire primero el journal (`journalctl -u plataforma-central -n 50 --no-pager`). Repetir `sudo ./instalar.sh` desde el mismo paquete vuelve a escribir y habilitar lo que falte.

| La línea dice | Remedio |
|---|---|
| `unidad … no está activa y habilitada` | `journalctl -u <unidad>`; `sudo systemctl enable --now <unidad>`; si la unidad no existe, repita el instalador |
| `temporizador …-alerta-certificado.timer no está habilitado` | Repita el instalador |
| `temporizador …-respaldo.timer no está habilitado` | La instalación tiene destino de respaldo: repita el instalador con `--respaldo-destino <carpeta-respaldos>` |
| `GET /api/v1/salud no responde 200 con "modo":"central"` | Revise el servicio y MySQL; después Caddy (`journalctl -u plataforma-central-caddy`) |
| `GET / no entrega el portal` | Revise que exista `/opt/plataforma-central/portal` y el journal de Caddy y del servicio |
| `GET /api/x debía responder 404` | Algo que no es este central responde en el 443, o el paquete está mal: no lo use y avise a quien mantiene la plataforma |
| `puerto … (MySQL o Kestrel) no está escuchando` | Arranque el servicio correspondiente y revise su journal. Con MySQL existente en este equipo, revise ese MySQL |
| `puerto … (Caddy) no está escuchando` | `journalctl -u plataforma-central-caddy -n 50 --no-pager` y `sudo systemctl restart plataforma-central-caddy` |
| `puerto … escucha fuera de 127.0.0.1` | No debe ocurrir: cierre ese puerto en el cortafuegos y avise a quien mantiene la plataforma |
| `no se pudo leer el certificado que sirve Caddy` | Caddy detenido o sin certificado: revise su journal, el DNS y el puerto 80 |
| `certificado … vencido el …` | Revise por qué Caddy no renovó (journal de Caddy, DNS y puerto 80) |

## 12. Respaldo remoto

**Validación:** validada en CI (Ubuntu 22.04, 24.04 y 26.04) — probar-central-respaldo.sh, contra un destino de prueba: configuración, destinos malos, primer respaldo, contenido y verificación.

**Validación:** pendiente de validar en una instalación real (el destino real y su montaje).

El instalador **no monta nada**: recibe una carpeta que ya existe, en **otro sistema de archivos** que la instalación, sin espacios ni enlaces simbólicos, donde root pueda escribir.

**Paso 1. Monte el destino** con su proveedor y compruébelo:

```bash
stat -c %d <carpeta-respaldos> /opt/plataforma-central
```

Esperado: dos números distintos.
Si no coincide: el destino no está montado; el instalador lo rechazará. (Antes de instalar, compare contra `/opt`.)

**Paso 2. Configure.** En una instalación nueva, agregue las opciones al comando de la sección 6. Después, desde la carpeta del paquete instalado:

```bash
sudo ./instalar.sh --respaldo-destino <carpeta-respaldos> --respaldo-hora 02:00 --respaldo-dias 14
```

Esperado: aparece **una sola vez** la **clave de recuperación** (64 caracteres en grupos). Guárdela **fuera del servidor**: sin ella no se restaura en otro equipo.
Si no coincide: un destino malo da un aviso (código 4) y no cambia nada.

**Paso 3. Haga un respaldo ahora** (en una instalación nueva el instalador no lo hace):

```bash
sudo /opt/plataforma-central/respaldo.sh
```

Esperado: «Respaldo correcto: …», un archivo `.respaldo` en el destino.
Si no coincide: lea `/opt/plataforma-central/registro/respaldo.log`.

**Paso 4. Verifíquelo tecleando la clave que anotó:**

```bash
sudo -i
read -rs PLATAFORMA_CLAVE_RECUPERACION && export PLATAFORMA_CLAVE_RECUPERACION
/opt/plataforma-central/respaldo.sh --verificar <archivo>
unset PLATAFORMA_CLAVE_RECUPERACION
```

Esperado: «Respaldo válido».
Si no coincide: la clave anotada está mal. Mientras el servidor viva, root puede leerla en `secretos/respaldo.clave`; anótela de nuevo y repita.

El temporizador corre a diario (si el equipo estaba apagado, al encender). Conserva los días indicados y siempre los 7 más recientes.

El respaldo **contiene** la base, las contraseñas de MySQL y las llaves del portal: guarde la clave aparte del destino. **No contiene** la clave de firma, ni el certificado y su llave. **Nunca** ejecute a mano `registrar-respaldo` con `correcto`: adelantaría la purga sin que exista respaldo.

## 13. Restaurar un respaldo

**Validación:** validada en CI (Ubuntu 22.04, 24.04 y 26.04) — probar-central-respaldo.sh prueba la restauración y sus negativas.

**Validación:** pendiente de validar en una instalación real (en un segundo equipo, con Let's Encrypt o con MySQL existente).

Necesita:

- Un equipo **limpio** (carpeta vacía o inexistente y sin los servicios), preparado como en las secciones 1 a 3.
- Un paquete de la **misma versión o posterior** a la del respaldo (sección 2).
- El archivo `.respaldo` y la **clave de recuperación**.
- Una copia de la clave de firma, ya descifrada (o `ninguna` si el central no tenía).
- El DNS de `<dominio>` apuntando al equipo nuevo: el certificado se vuelve a pedir solo.

**Paso 1. Descifre la copia de la clave de firma** en el equipo nuevo, como root:

```bash
openssl enc -d -aes-256-cbc -pbkdf2 -in <copia-cifrada> -out /root/firma-restaurar.pem
chmod 600 /root/firma-restaurar.pem
```

**Paso 2. Desde la carpeta del paquete:**

```bash
sudo ./restaurar.sh --respaldo <archivo> --clave-firma archivo:/root/firma-restaurar.pem
```

Con MySQL existente agregue las opciones de la sección 5.

El guion pide la clave de recuperación (no se ve al teclearla); puede pedir también `COPIAS HECHAS`.

Esperado: «Restauración terminada». Código 0, o 4 con avisos.
Si no coincide: 1 falló y quita lo que creó (salvo la base de un MySQL existente); 2 parámetros; 3 se niega sin cambiar nada (paquete más viejo, carpeta con contenido, servicio existente o clave de firma que no es la pareja).

**Paso 3.** Borre `/root/firma-restaurar.pem` y compruebe con la sección 10.

Se conservan las contraseñas y las llaves del portal: los inicios de sesión siguen valiendo. No pase `--clave-firma generar`: no se admite al restaurar. Las sucursales enlazadas vuelven a enviar lo que mandaron después del respaldo.

## 14. Actualizar y volver atrás

**Validación:** validada en CI (Ubuntu 22.04, 24.04 y 26.04) — probar-central-actualizar.sh, con paquetes de prueba: actualizar, fallar y volver atrás, y recuperar una actualización cortada.

**Validación:** pendiente de validar en una instalación real (con un paquete descargado, sobre datos reales).

**Paso 1.** Haga y verifique un respaldo (sección 12).

**Paso 2.** Baje y compruebe el paquete nuevo (sección 2).

**Paso 3.** Desde la carpeta del paquete **nuevo**:

```bash
sudo ./instalar.sh
```

No hace falta repetir los parámetros: usa los instalados. Si cambió la carpeta de instalación, pase `--carpeta`.

Esperado: «Central actualizado de … a …». Código 0, o 4 con avisos. Antes de cambiar nada el instalador detiene el servicio y deja un volcado en `/opt/plataforma-central/respaldos/`.
Si no coincide:

- **Falló:** vuelve solo a la versión y la base anteriores y sale con 1. La base que había antes de volver atrás queda en un archivo `…-antes-de-volver-atras.sql.gz`.
- **Se cortó** (apagón, reinicio): queda `/opt/plataforma-central/actualizacion-en-curso`. **No arranque el servicio a mano.** Vuelva a correr el instalador del mismo paquete: recupera la versión anterior y sale con 1; córralo otra vez para actualizar.
- **«El servicio quedó DETENIDO»:** corrija la causa que nombra y vuelva a correr el instalador.

Volver a una versión anterior **no** es correr su instalador: se niega con 3. Mientras exista `actualizacion-en-curso` el respaldo diario no corre.

## 15. Desinstalar

**Validación:** validada en CI (Ubuntu 22.04, 24.04 y 26.04) — probar-central-desinstalar.sh prueba la desinstalación que conserva los datos, la reinstalación y el borrado total.

**Conservando los datos:**

```bash
sudo /opt/plataforma-central/desinstalar.sh
```

Esperado: quita las 7 unidades y los archivos del paquete, y cierra en el cortafuegos solo lo que anotó. Conserva la base, respaldos locales, secretos (con la clave de firma), configuración, certificados, registro, binarios descargados y usuarios. Reinstalar en la misma carpeta los reutiliza.
Si no coincide: se niega con 3 si la carpeta no es de un central o si hay una instalación o un respaldo en curso.

**Borrando todo (no se puede deshacer).** Antes, compruebe que tiene un respaldo verificado fuera del equipo y la clave de firma:

```bash
sudo /opt/plataforma-central/desinstalar.sh --borrar-todo --confirmo-borrar-todo
```

Esperado: «Se borró todo». No borra el destino de respaldo. Con MySQL existente, la base y las cuentas siguen en ese MySQL.

Ni esta desinstalación ni el borrado total quitan el enlace `/usr/lib/x86_64-linux-gnu/libaio.so.1` ni los paquetes de Ubuntu.

El desinstalador nunca toca SSH ni el puerto 22.

## 16. Enlazar sucursales

**Validación:** pendiente de validar en una instalación real.

Estado al 30 de diciembre de 2026. Para una sucursal que ya opera, el central **adopta sus identificadores** con la ficha de adopción (IT-727c). El camino completo está probado solo en proceso; la prueba de punta a punta entre equipos (`probar-red-local-extremo.sh`) todavía siembra los identificadores a mano. No lo dé por probado en una instalación real.

1. En la sucursal: `sudo /opt/plataforma/comando.sh ficha-de-adopcion > ficha.json` (Windows, como administrador: `C:\Plataforma\comando.ps1 ficha-de-adopcion | Out-File -Encoding ascii ficha.json`). Solo lee.
2. **Solo si en este central ya existe la organización de ese cliente con otro identificador:** reinstale el central borrando todo (sección 15; con un MySQL existente, borre además la base ahí) y sin `--admin-correo` ni `--organizacion`. **Se borra todo sin vuelta atrás: se confirma por escrito ese día.** Si la organización del cliente aún no existe, no hace falta.
3. En el central: `sudo /opt/plataforma-central/comando.sh invitar-administrador --correo <correo> --ficha - < ficha.json`. Si avisa que la organización ya existía, confirme que es la del cliente antes de entregar la invitación: la ficha no prueba su origen y la invitación da acceso de administrador.
4. En el portal: aceptar la invitación, «Adoptar sucursal existente», pegar la ficha, revisar y confirmar; después, código de enlace en modo `adoptar`.
5. En la sucursal: `enlazar-central` y `subir-linea-base`.

**Desde que se adopta hasta que se acepta la línea base no se captura nada en el portal para esa empresa, tampoco catálogo ni precios:** si choca, la línea base no se acepta y se repite.

Con certificado de prueba, las sucursales lo rechazan. El detalle está en [`prueba-central-sucursal.md`](prueba-central-sucursal.md), sección 4 bis.

## 17. Lista de verificación

**Validación:** pendiente de validar en una instalación real.

Antes de instalar:

- [ ] Leí el aviso de red local del inicio: mi central tiene dominio e IP pública.
- [ ] El equipo es x86_64, no tiene sucursal y no faltan programas.
- [ ] Instalé `libaio1t64`, `libnuma1` y `libncurses6` (el instalador crea el enlace `libaio.so.1`).
- [ ] Los puertos 80 y 443 están libres.
- [ ] El DNS apunta a una IP pública del equipo y el puerto 80 está abierto desde internet.
- [ ] Si activé `ufw`, permití SSH antes.
- [ ] La suma del paquete dice `OK` y está en una carpeta de root con permisos 700.

Al instalar:

- [ ] Código de salida 0, o 4 con todos los avisos leídos y entendidos.
- [ ] Hice dos copias cifradas de la clave de firma, las comprobé, las guardé en dos lugares fuera del servidor y escribí `COPIAS HECHAS`.
- [ ] Anoté la huella de la clave de firma.
- [ ] Guardé la invitación del operador y el identificador de la organización.
- [ ] Guardé la clave de recuperación de los respaldos fuera del servidor.

Después:

- [ ] Los tres servicios dicen `active` y el temporizador de alerta aparece en la lista.
- [ ] Reinicié el equipo y todo volvió solo.
- [ ] `https://<dominio>` abre el portal sin aviso de certificado.
- [ ] El operador aceptó la invitación, activó su segundo factor y guardó sus códigos de recuperación.
- [ ] El humo del central termina con «El central pasa el humo.».
- [ ] Hay un respaldo verificado en otro sistema de archivos.
- [ ] No dejé copias del paquete, claves ni salidas del instalador en carpetas compartidas.

Primera semana:

- [ ] Los respaldos aparecen todos los días.
- [ ] Probé una restauración completa en un equipo de prueba.
- [ ] Anoté quién custodia la clave de recuperación, las copias de la clave de firma y los códigos del portal.
- [ ] Sé cómo revisar la alerta del certificado (`systemctl --failed`).
- [ ] Antes de enlazar una sucursal leí la sección 16 (la que ya opera se adopta con su ficha).
