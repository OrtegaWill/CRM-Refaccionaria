# Servidor central de la plataforma: instalación y operación (Linux)

Este paquete instala el servidor **central**: la base de datos MySQL, el servicio de la plataforma, el proxy HTTPS (Caddy), las llaves del portal
y la clave de firma de versiones. El central **nunca timbra**: no lleva datos fiscales. Una máquina es central o es sucursal, nunca las dos.

## Requisitos

- Linux x86_64 con systemd, y los programas que revisa `instalar.sh` (openssl, curl, tar, xz, sha256sum, ss, runuser, gzip, flock, useradd y otros).
  Si falta uno, el instalador se niega con el código 3 y dice cuál.
- **El instalador no instala paquetes del sistema.** MySQL (genérico) necesita dos bibliotecas:
  - Ubuntu 22.04: `libaio1` y `libnuma1`.
  - Ubuntu 24.04 o posterior: `libaio1t64` y `libnuma1`. El paquete no trae el nombre `libaio.so.1` que pide MySQL: el instalador crea el enlace
    `libaio.so.1 -> libaio.so.1t64` en `/usr/lib/x86_64-linux-gnu` si no existe. La desinstalación no lo quita.
  - Compruébelo después de instalar con `ldd <carpeta>/mysql/bin/mysqld`: no debe decir «not found».
- El nombre (`--dominio`) no distingue mayúsculas: el instalador lo guarda en minúsculas (la sucursal también lo pasa a minúsculas al enlazarse).
- El DNS del dominio debe apuntar a este equipo y el **puerto 80 debe estar abierto** para que la emisión automática del certificado (ACME) funcione; el 443 sirve el portal.
- Con un MySQL existente (`--mysql existente`) hace falta el cliente de MySQL 8.4 y un administrador, solo para la primera vez.

## El paquete

1. Compruebe el `.sha256` que acompaña al archivo: `sha256sum -c plataforma-central-*.sha256`.
2. Desempáquelo y córralo **desde una carpeta de root a la que nadie más pueda escribir** (por ejemplo `/root/paquete-central`, con permisos 700).
   La huella que revisa el instalador se calcula al arrancar; si otra persona pudiera cambiar archivos entre esa revisión y su uso, la revisión no protege (TOCTOU).
3. El empaquetador cancela el paquete si encuentra llaves privadas o archivos de secretos por su texto o su nombre. **Límite declarado:** no detecta un
   certificado `.p12` o `.pfx` binario que se haya guardado con otro nombre. No meta archivos propios en la carpeta del paquete.

## Instalar

```
sudo ./instalar.sh --dominio <dominio> --correo-certificado <correo> --clave-firma generar \
     --operador-correo <correo> --operador-organizacion-nombre "<nombre>" [--respaldo-destino <carpeta> --respaldo-hora 02:00 --respaldo-dias 14]
```

- Todos los parámetros están en `./instalar.sh --ayuda`. Los secretos nunca van como argumento.
- **Códigos de salida:** 0 correcto · 1 falló un paso ya iniciado · 2 uso (parámetros) · 3 se niega sin cambiar nada · 4 instalado con avisos (léalos).
- Repetir con la misma versión es seguro: no cambia archivos, llaves ni contraseñas.
- **Ceremonia de la clave de firma:** la clave privada queda en `secretos/firma/` y solo la lee el servicio. El instalador pide sacar **dos copias cifradas**,
  guardarlas en dos lugares distintos fuera del servidor y escribir `COPIAS HECHAS`. Sin esa confirmación el aviso se repite en cada corrida.
- **Reemplazar la clave** (`--reemplazar-clave-firma`) exige escribir `REEMPLAZAR` y obliga a repetir la clave pública en todas las sucursales.
- La invitación del primer operador se muestra **una sola vez**, en la terminal. No se guarda en ningún registro.

## Actualizar y volver atrás

- Actualizar es correr el `instalar.sh` de un paquete más nuevo con la misma carpeta (lo hace el módulo de actualización del paquete).
- Actualice el central y las sucursales a la misma versión; hasta entonces la conciliación diaria puede mostrar alerta.
- Mientras una actualización no termina existe el archivo `actualizacion-en-curso` en la carpeta de instalación: el respaldo no corre y la desinstalación conserva los archivos.
- Repetir la instalación con el paquete **anterior** se niega con el código 3: volver atrás no es repetir la instalación vieja.
- Antes de cada actualización se deja un volcado `antes-de-*` de la base; sirve para la recuperación manual.

### Recuperación

1. Si un mensaje habla de una actualización sin resolver, **no arranque el servicio a mano**: la base puede estar a medias.
2. Vuelva a correr el `instalar.sh` del paquete que se estaba instalando; la recuperación termina lo que quedó a medias.
3. Si no se puede, use el volcado `antes-de-*` más reciente con el paquete anterior y avise a quien mantiene la plataforma.
4. Solo cuando la marca `actualizacion-en-curso` ya no exista el respaldo vuelve a correr.

## Respaldo remoto

- **El destino se monta antes.** El instalador no monta nada ni nombra un proveedor: recibe una carpeta que ya existe, en **otro sistema de archivos** que la carpeta
  de instalación (si se desmonta, el respaldo se niega en lugar de llenar el disco local), sin espacios ni enlaces simbólicos, y donde root puede escribir.
  Un destino malo da un aviso (código 4) y no cambia nada.
- Se programa un temporizador diario (`<servicio>-respaldo.timer`, con `Persistent=true`: si el equipo estuvo apagado, corre al encender). Se conservan 14 días
  (`--respaldo-dias`) y **siempre los 7 más recientes**.
- **La clave de recuperación** (64 caracteres) se muestra **una sola vez** al configurar. **Guárdela fuera del servidor** (papel en lugar seguro o gestor de contraseñas).
  Sin ella no se puede restaurar. El archivo `secretos/respaldo.clave` es solo para que el servidor cifre; no entra en el respaldo.
- **El respaldo contiene las llaves del portal** (la llave de cifrado del portal y la clave adicional), la base y las tres contraseñas de MySQL: cuide el archivo y la clave por separado.
  **No contiene** la clave de firma (`secretos/firma/`), ni `firma-copias-confirmadas`, ni la cadena de migrar, ni el certificado ni su llave, ni la clave de recuperación.
- **Comprobar un respaldo:** `sudo PLATAFORMA_CLAVE_RECUPERACION=<clave> <carpeta>/respaldo.sh --verificar <archivo>` (o `--clave-archivo`). Un respaldo cuenta como correcto solo si,
  ya escrito en el destino, se descifra desde ahí y está completo.
- **A mano:** `sudo <carpeta>/respaldo.sh`. Sale con 0 si quedó verificado y registrado, con 1 si falló o si el respaldo es correcto pero no se pudo registrar (el archivo se conserva).
- Solo un respaldo verificado le dice al servidor hasta dónde puede purgar lo recibido de cada sucursal (`registrar-respaldo`). **Nunca corra `registrar-respaldo` a mano con `correcto`**:
  adelantaría la purga sin que haya respaldo y se perdería lo que falte.
- Registro: `registro/respaldo.log`. No contiene claves ni cadenas de conexión.

## Restaurar

En un **equipo limpio** (carpeta vacía o inexistente, sin el servicio), con un paquete de la **misma versión o posterior** a la del respaldo:

```
sudo PLATAFORMA_CLAVE_RECUPERACION=<clave> ./restaurar.sh --respaldo <archivo> --clave-firma archivo:<copia de la custodia> \
     --certificado-archivo <crt> --llave-certificado-archivo <llave>   # los dos últimos solo si el certificado era por archivo
```

- La **clave de firma** sale de la custodia (las dos copias cifradas de la ceremonia); `--clave-firma ninguna` si el central no tenía. `generar` no se acepta al restaurar.
  La clave dada debe ser la pareja de la pública del respaldo; si no, se niega con 3.
- El **certificado**: con ACME se vuelve a pedir solo (el DNS debe apuntar al equipo nuevo). Si era por archivo, el respaldo no lo trae: pase los dos archivos.
- Se conservan las mismas llaves del portal y las mismas contraseñas, así que los inicios de sesión siguen valiendo. La clave de recuperación queda igual.
- Pasa por `instalar.sh` (puede pedir `COPIAS HECHAS` porque la confirmación de las copias no viaja en el respaldo), carga la base con el servicio detenido, corre `migrar` y arranca.
  Entre la instalación y la carga el servicio responde con una base vacía; las sucursales no tienen enlace en ella y sus envíos se rechazan sin guardarse.
- **Al final:** las sucursales reenviarán desde `recibidoHasta`: lo que enviaron después del respaldo lo vuelven a enviar solas.
- Códigos: 0 correcto, 4 restaurado con avisos, 1 falló (se quita solo lo que se creó), 2 uso, 3 se niega sin cambiar nada (respaldo de otro rol, paquete más viejo, carpeta con contenido, servicio ya existente).

## Desinstalar

`sudo <carpeta>/desinstalar.sh [--carpeta C] [--nombre-servicio S]`

- Quita las 7 unidades (servicio, Caddy, MySQL, respaldo y alerta, estas dos con su temporizador) y cierra en el cortafuegos solo lo que `instalar.sh` anotó para este servicio.
  Nunca toca el puerto 22 ni `/etc/ssh`.
- **Por omisión conserva** `datos/` (la base), `respaldos/`, `secretos/` (con `firma/`), `configuracion/`, `pki/`, `registro/`, `caddy-datos/`, los binarios ya descargados y los usuarios.
  Borra los archivos del paquete, `previa/`, `comando.sh`, `proxy/`, `VERSION` y `HUELLA`. Reinstalar con la misma carpeta reutiliza todo.
- Con `actualizacion-en-curso` no borra ningún archivo y avisa.
- **`--borrar-todo --confirmo-borrar-todo`** borra la carpeta entera y los tres usuarios. Con `--mysql existente` la base y las cuentas siguen en ese MySQL: bórrelas ahí.
- Se niega (3) si la carpeta no es de un central, si hay un enlace en el camino o si hay una instalación o un respaldo en curso; y (2) con carpetas del sistema como `/opt`.

## Alerta del certificado

- Un temporizador diario (`<servicio>-alerta-certificado.timer`) lee el certificado que **sirve** Caddy y avisa si vence en **14 días o menos** o si no se puede leer.
- **V1: el aviso queda solo** en `registro/alertas.log` y en el journal (`journalctl -u <servicio>-alerta-certificado`); la unidad queda fallida (`systemctl --failed`) para que se vea.
  No hay correo ni aviso en el portal.
- Con ACME, Caddy renueva solo. Con un certificado por archivo, repetir la instalación con otro certificado o otra llave reinicia Caddy solo (con los mismos no lo reinicia).

## Red local: la autoridad propia del central (IT-1264, IT-1266)

Con `--red local` el central no usa ACME: crea su **autoridad** (vale 10 años y solo para su nombre y, si se dio `--ip`, solo esa IP) y con ella emite el certificado del servidor (**90 días**). `--mostrar-autoridad` muestra su huella; se entrega a cada sucursal por otro medio que el propio central.

- **Renovación automática.** Una tarea diaria (`<servicio>-renovar-certificado.timer`, `Persistent=true`) revisa el certificado; con **menos de 30 días** emite otro de 90 con la misma autoridad, lo comprueba contra ella, cambia los dos archivos y reinicia Caddy (un corte de segundos; las sucursales reintentan solas y no hacen nada). Si falla, el certificado vigente queda como estaba, la unidad queda fallida (`systemctl --failed`) y la línea queda en `registro/alertas.log`. A mano: `sudo <carpeta>/renovar-certificado-central.sh`. En `--red publico` no se instala (Caddy renueva con ACME).
- **Rotar la autoridad** (dos pasos, para no cortar): 1) `sudo ./instalar.sh --carpeta <carpeta> --preparar-autoridad` crea la **siguiente** y muestra su huella; no cambia lo que se usa. 2) Agréguela en cada sucursal con `confiar-central.sh` (huella por otro medio). 3) `sudo ./instalar.sh --carpeta <carpeta> --activar-autoridad` empieza a usarla (sale con 3 si no se preparó; una sucursal que no la instaló rechaza el certificado). 4) Al final, en cada sucursal `confiar-central.sh --quitar <huella anterior>`. La anterior queda en `pki/autoridad-central-anterior.crt`.
- **Alerta.** Además de la del certificado (14 días), la alerta diaria avisa cuando a la **autoridad** le quedan **180 días o menos**: hay que rotarla y visitar cada sucursal.
- **Respaldo y restauración.** El respaldo cifrado incluye `secretos/autoridad/` (la actual y, si las hay, la siguiente y la anterior). **La pérdida de esa llave, o del respaldo y su clave, obliga a reinstalar la confianza en todas las sucursales**; si falta la llave, el respaldo falla. Restaurar conserva la huella de la autoridad, la red y la IP guardadas, y solo emite otro certificado; un respaldo de un central local **sin** la llave se niega (3) antes de tocar nada.

## Endurecimiento de las unidades (IT-735)

Las tres unidades de larga vida corren con refuerzos de systemd. Se comprueba con `systemd-analyze security <servicio>.service` (también `-caddy` y `-mysql`); menor puntaje, más cerrado.

| Unidad | Dónde está el refuerzo | Qué lleva | Dónde puede escribir |
|---|---|---|---|
| `<servicio>.service` | la propia plantilla `plantillas/plataforma-central.service` | `ProtectSystem=strict`, `ProtectHome`, `PrivateTmp`, `PrivateDevices`, `ProtectKernel{Tunables,Modules,Logs}`, `ProtectControlGroups`, `ProtectClock`, `RestrictAddressFamilies=AF_UNIX AF_INET AF_INET6`, `RestrictNamespaces`, `RestrictSUIDSGID`, `LockPersonality`, `CapabilityBoundingSet=` vacío, `SystemCallFilter=@system-service` | solo su `/tmp` privado. **No lleva `ReadWritePaths`**: el servicio no escribe en la carpeta de instalación (es de root; `secretos/firma` solo se lee). Escucha en un puerto alto, sin capacidades |
| `<servicio>-caddy.service` | drop-in `/etc/systemd/system/<servicio>-caddy.service.d/endurecimiento.conf` (`plantillas/endurecimiento-caddy.conf`) | `ProtectSystem=strict`, `ProtectHome`, `PrivateDevices`, `ProtectKernel{Tunables,Modules}`, `ProtectControlGroups`, `LockPersonality`, `RestrictSUIDSGID`, `CapabilityBoundingSet=CAP_NET_BIND_SERVICE` | `caddy-datos/` |
| `<servicio>-mysql.service` | drop-in `.../<servicio>-mysql.service.d/endurecimiento.conf` (`plantillas/endurecimiento-mysql.conf`) | las mismas protecciones, sin filtro de llamadas ni de capacidades | `datos/mysql/` y `datos/mysql-error.log` |

- Los drop-ins los escribe `instalar.sh` en cada corrida y la actualización; si cambian, reinicia solo esa unidad. Nunca se edita una unidad del sistema. Si una actualización falla, al volver atrás se devuelven los drop-ins anteriores (o se quitan si no existían).
- **MySQL y la red:** el servidor del central y las cuentas de la aplicación se conectan por TCP local (`Server=127.0.0.1;Port=...`), así que MySQL **queda con `bind-address=127.0.0.1`**, no con `--skip-networking`. Solo en una instalación nueva arranca sin red (drop-in transitorio `arranque-nuevo.conf`, que se quita) hasta que la cuenta `root` tiene contraseña; el instalador comprueba `@@skip_networking=1` y el puerto sin escuchar, y lo anota en `registro/instalacion.log`.
- `RestrictAddressFamilies` del servicio no incluye `AF_NETLINK`: la CI de IT-735 aún no ha mostrado que algo falle sin él (se agregará solo si falla).
- Lo que la prueba (`probar-central-linux.sh`) comprueba en la VM: cada unidad con `ProtectSystem=strict`, dónde puede y no puede escribir (con `nsenter` sobre el proceso real), el arranque sin red de MySQL nuevo y el puntaje de `systemd-analyze security`.
- La desinstalación (y el deshacer de restaurar) quitan los dos drop-ins junto con sus unidades.

## Riesgos conocidos

- **R-2, llaves del portal en el respaldo:** el respaldo contiene la llave de cifrado del portal. Quien tenga el archivo **y** la clave de recuperación puede leer lo que el portal cifra.
  Guarde la clave aparte del destino del respaldo.
- **R-6, sin rotación en caliente:** las llaves del portal no se pueden rotar con el servicio en marcha; perder la adicional invalida las contraseñas del portal.
- **Sin clave de firma el central no publica versiones.** Perderla obliga a reconfigurar todas las sucursales: por eso la custodia de las dos copias cifradas.

## Adoptar una sucursal que ya opera (IT-727c)

Una sucursal instalada por su cuenta tiene sus propios identificadores de organización, empresa y sucursal. El central los toma de su **ficha de adopción**; no cree a mano la empresa ni la sucursal en el portal.

1. En la sucursal: `comando.sh ficha-de-adopcion > ficha.json` (ver `instalador/LEEME.md`). Lleve el archivo al central.
2. **Solo si en este central ya existe la organización de ese cliente con otro identificador:** hay que reinstalar el central borrando todo (`sudo <carpeta>/desinstalar.sh --borrar-todo --confirmo-borrar-todo`; con `--mysql existente`, borre además la base en ese MySQL) e instalar **sin** `--admin-correo` ni `--organizacion`. Repetir la instalación sin borrar conserva la base y no sirve. **Borra todo sin vuelta atrás: se confirma por escrito ese día.** Si la organización del cliente aún no existe, no hace falta.
3. `sudo <carpeta>/comando.sh invitar-administrador --correo <correo> --ficha - < ficha.json`. Crea la organización con el identificador de la ficha y muestra la invitación una sola vez. Si la organización ya existía, el comando lo avisa y la invitación da acceso de administrador a ella: la ficha no prueba su origen, así que confirme que es la del cliente antes de entregarla.
4. El administrador acepta la invitación en el portal y usa «Adoptar sucursal existente»: pega la ficha, revisa y confirma.
5. En el portal, código de enlace en modo `adoptar`; en la sucursal, `enlazar-central` y `subir-linea-base`.
6. Aceptada la línea base se abre la edición en el portal; al publicar la primera versión, la propiedad de los datos pasa al central.

**Desde que se adopta hasta que se acepta la línea base no se captura nada en el portal para esa empresa, tampoco catálogo ni precios:** si choca, la línea base no se acepta y se repite.

## Prueba de punta a punta (IT-1267)
`pruebas/probar-red-local-extremo.sh --combinacion A|B1|B2|C1 [--por-ip] --paquete-central P --paquete-sucursal P` monta un central y una sucursal reales en contenedores con systemd (Docker; una combinación de red por corrida: A una red, B1 dos redes y un router, B2 con reenvío de puerto y filtro por origen, C1 central público con raíz de prueba). Comprueba, con «falla antes» incluido: instalar los dos, la huella, `confiar-central`, `--probar`, el enlace, dos latidos, un evento, la renovación del certificado y `humo-central.sh`. Los identificadores del central se siembran por SQL (D-1: el portal aún no los crea). La corre la CI (`instalador-central.yml`, trabajo `extremo`, solo con el PR listo). Matriz y guía: `docs/guias/instalacion-central-linux.md`.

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
