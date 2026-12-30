# Guía: el central en modo pruebas en lab-refax (para Ortega)

Escrita por lab-refax para IT-1136 (SPEC-INS-002; DEC-334 puntos 26 y 30). **La ejecuta Ortega con sus credenciales; ningún agente instala ni entra al central.** Todo valor de esta guía es ficticio: el nombre local, los correos y las rutas son de ejemplo y se cambian aquí por los tuyos sin subirlos al repositorio (DEC-332: el dominio real no va en el repositorio). Ubuntu 24.04. Los parámetros y mensajes citados existen en `refaccionarias-platform/instalador/central/` (cita `archivo:línea` entre paréntesis).

## A. Antes de empezar

1. **El paquete.** Baje el artefacto `paquete-central` de la corrida del flujo `instalador-central` (o el de una liberación) con su `.sha256` y compruébelo: `sha256sum -c plataforma-central-*.sha256` (LEEME «El paquete»). No bajes ni desempaques nada como otro usuario en una carpeta donde otros escriban.
2. **Carpeta de root, permisos 700.** Desempaquete y corra desde una carpeta a la que nadie más escriba, p. ej. `sudo install -d -m 700 /root/paquete-central` y desempaquete ahí (LEEME «El paquete», punto 2: la huella se revisa al arrancar y otra persona no debe poder cambiar archivos entre la revisión y el uso).
3. **Bibliotecas de Ubuntu 24.04.** El instalador no instala paquetes del sistema (LEEME «Requisitos»). Para el MySQL que trae el paquete:
   ```
   sudo apt-get install -y libaio1t64 libnuma1 libncurses6
   ```
   MySQL busca `libaio.so.1`: el instalador crea el enlace si falta (paquetes armados con ese cambio, IT-1269), y la desinstalación no lo quita. `libncurses6` la pide el cliente de MySQL y el instalador no la comprueba.
   Después de instalar, compruebe `ldd <carpeta>/mysql/bin/mysqld`: no debe decir «not found». Si faltara un programa (openssl, curl, tar, xz, sha256sum, ss, runuser, gzip, flock, useradd…), el instalador se niega con salida 3 y dice cuál.

## B. Convivencia con el desarrollo en la misma PC

El central usa los puertos **80 y 443** (Caddy, públicos), **3306** (MySQL, solo `127.0.0.1`) y **5080** (Kestrel, solo `127.0.0.1`) (`instalar.sh:27,68,70`). En esta PC hay además el MySQL de Docker de desarrollo y pruebas y otros servicios.

Medición de lectura hecha por lab-refax el 2026-12-28 (`ss -ltn` y `docker ps`; sin escribir direcciones): estaban en uso **22, 53, 3306 (el MySQL de Docker de desarrollo, publicado en el 3306), 8443, 8444** y algunos puertos altos efímeros. **Libres: 80, 443 y 5080.**

- **El 3306 choca.** Con el MySQL de Docker arriba, el instalador se niega: «El puerto 3306 (MySQL) está ocupado. Use --mysql-puerto.» (`instalar.sh:269`). Use otro puerto libre: `--mysql-puerto 3316`. (Compruebe antes: `ss -ltn | grep ':3316 '` no debe devolver nada.)
- **5080:** libre hoy; si dejara de estarlo, `--puerto-interno 5081` (rango 1024 a 65535, `instalar.sh:89`).
- **80 y 443:** libres hoy; si algún día los usa otro servicio de la PC, el instalador se niega (código 3) en vez de pisarlo (`instalar.sh:156-159`). Ni el desarrollo ni las pruebas deben abrirlos mientras el central esté instalado.
- **8443 y 8444** son de otros procesos de la PC; el central no los usa, pero la **sucursal de pruebas** del instalador de sucursal sí puede querer el 8443: no corra ese instalador en esta máquina.
- **El central y una sucursal nunca van en la misma máquina ni en la misma carpeta** (CA-12): cada instalador se niega con salida 3 sobre la carpeta del otro. Use una carpeta propia del central: la de omisión es `/opt/plataforma-central`.
- No pare ni toque el MySQL de Docker de desarrollo para hacer sitio: cambie el puerto del central.

## C. Certificado de prueba y la instalación

Un nombre **local ficticio** (aquí `central-pruebas.local`; cámbielo si quiere, pero no lo suba al repositorio).

1. **El nombre en la PC que lo abra.** En `/etc/hosts` de cada PC desde la que lo use: `127.0.0.1 central-pruebas.local` (si el navegador corre en lab-refax) o la dirección de lab-refax en su red local (escríbala solo en ese archivo, nunca en el repositorio).
2. **Certificado y llave de prueba** (autofirmados, 30 días, en una carpeta de root 700 fuera del repositorio):
   ```
   sudo install -d -m 700 /root/certificado-prueba
   sudo openssl req -x509 -newkey ec -pkeyopt ec_paramgen_curve:prime256v1 -nodes -days 30 \
        -subj "/CN=central-pruebas.local" -addext "subjectAltName=DNS:central-pruebas.local" \
        -keyout /root/certificado-prueba/llave.pem -out /root/certificado-prueba/certificado.pem
   ```
   `--certificado-archivo` y `--llave-certificado-archivo` son «solo pruebas»: sin ACME ni internet, y la instalación termina con **salida 4** (`instalar.sh:19,85,341`).
3. **Instalar** (desde la carpeta del paquete, como root). Valores ficticios:
   ```
   sudo ./instalar.sh --dominio central-pruebas.local \
        --certificado-archivo /root/certificado-prueba/certificado.pem \
        --llave-certificado-archivo /root/certificado-prueba/llave.pem \
        --clave-firma ninguna \
        --operador-correo operador@ejemplo.invalid --operador-organizacion-nombre "Proveedor de pruebas" \
        --mysql instalar --mysql-puerto 3316
   ```
   - **Salida esperada: 4** y el aviso «Certificado de PRUEBA (--certificado-archivo): no es para producción; las sucursales lo rechazarán.» (`instalar.sh:341`). Salida 0 no es lo esperado con certificado de prueba; 1, 2 o 3 son fallas (1: falló un paso ya iniciado; 2: parámetros; 3: se niega sin cambiar nada; ver `instalar.sh:4`).
   - **`--clave-firma ninguna`** es lo recomendado en pruebas: sin ceremonia de copias. El instalador avisa «Sin clave de firma: el central no publica versiones hasta que la ponga (--clave-firma)» (`instalar.sh:338`). *Pregunta para usted (no bloquea):* si quiere ensayar la ceremonia, use `--clave-firma generar`: pide sacar dos copias cifradas y escribir `COPIAS HECHAS` (`instalar.sh:332-335`); sin eso el aviso se repite en cada corrida.
   - **Respaldo:** no se configura en modo pruebas (queda para la enmienda IT-1135 y para usted). Si lo quiere ensayar: `--respaldo-destino <carpeta> --respaldo-hora 02:00 --respaldo-dias 14`.
   - **La invitación del primer operador sale una sola vez, en la terminal** (`LEEME «Instalar»`). Anótela ahí mismo; no se guarda en ningún registro.
   - Repetir el comando con la misma versión es seguro: no cambia archivos, llaves ni contraseñas.

## D. Comprobación

Cuando exista el guion de humo del central (IT-1138, `instalador/pruebas/humo-central.sh`) [PENDIENTE DE FUSIÓN], córralo desde su copia del repositorio (`refaccionarias-platform/instalador/pruebas/`): `sudo ./humo-central.sh --dominio central-pruebas.local --cacert /root/certificado-prueba/certificado.pem --carpeta /opt/plataforma-central`. Revise una línea `PASA`, `FALLA` o `AVISO` por comprobación y no cambia nada. Mientras tanto, a mano:

```
curl --cacert /root/certificado-prueba/certificado.pem --resolve central-pruebas.local:443:127.0.0.1 https://central-pruebas.local/api/v1/salud   # 200 y "modo":"central"  (CA-1)
curl --cacert /root/certificado-prueba/certificado.pem --resolve central-pruebas.local:443:127.0.0.1 -o /dev/null -w '%{http_code}\n' https://central-pruebas.local/api/x   # 404 (CA-1)
ss -ltnH | awk '{print $4}' | grep -E ':(3316|5080)$'        # solo 127.0.0.1:… (CA-3); cambie 3316 si usó otro
ss -ltnH | awk '{print $4}' | grep -E ':(80|443)$'           # Caddy
```
Si MySQL o Kestrel aparecen en `0.0.0.0` o en una dirección de red, **deténgase y avise**: no debe ocurrir (CA-3).

## E. Dónde quedan secretos y registro (solo nombrados; nunca los copies a un chat, canal ni repositorio)

Bajo la carpeta de la instalación (`/opt/plataforma-central` por omisión): `secretos/` (contraseñas de MySQL y, con clave de firma, `secretos/firma/`), `configuracion/` (parámetros y `servidor.env` con las llaves del portal), `pki/` (certificado y llave públicas del central), `registro/` (`instalacion.log` y `alertas.log`, sin invitaciones ni contraseñas) y `respaldos/` si configuraste respaldo. Las unidades `systemd` se llaman `plataforma-central.service`, `plataforma-central-mysql.service` y `plataforma-central-caddy.service` (más los temporizadores de respaldo y de alerta del certificado).

## F. Retirar el modo pruebas

`sudo /opt/plataforma-central/desinstalar.sh` (`desinstalar.sh:4`):
- **Sin `--borrar-todo`** quita las 7 unidades y cierra solo lo que `instalar.sh` anotó para este servicio (nunca el 22 ni `/etc/ssh`); **conserva** `datos/` (la base), `respaldos/`, `secretos/`, `configuracion/`, `pki/`, `registro/`, `caddy-datos/` y los usuarios. Reinstalar con la misma carpeta reutiliza todo.
- **Con `--borrar-todo --confirmo-borrar-todo`** borra la carpeta entera y los tres usuarios (base, respaldos y secretos incluidos): úselo solo cuando ya no quiera nada del modo pruebas (`desinstalar.sh:17-18,31`). Con un MySQL existente (`--mysql existente`) la base y las cuentas siguen en ese MySQL y se borran ahí.
- Después, quite la línea de `central-pruebas.local` de `/etc/hosts` y borre `/root/certificado-prueba`.

## G. Qué no hace esta guía
Dominio real, ACME (certificado de Let's Encrypt), abrir puertos a internet, respaldo semanal cifrado a disco externo y el respaldo programado de producción: pendientes de la enmienda IT-1135 y de usted. Tampoco instala la sucursal ni corre pruebas del repositorio contra el central.
