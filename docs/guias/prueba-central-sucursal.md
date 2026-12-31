# Guía: probar la sincronización entre un central (VPS) y una sucursal (otra máquina)

> Redactada el 2026-12-17 por lectura del código en `main` (`c10e24ee8`). No se instaló nada para escribirla.
> Repositorio público: aquí solo hay marcadores (`<dominio-del-central>`, `<ip-del-vps>`, `<correo>`, `<código>`…).
> Rutas abreviadas: `INS/` = `refaccionarias-platform/instalador/`, `BE/` = `refaccionarias-platform/src/backend/`,
> `SPEC/` = `refaccionarias-platform/docs/08-specifications/administracion/`.

## 0. Resumen honesto (léase primero)

- **Lo que sí se puede probar hoy entre dos máquinas:** instalar el central con su portal, crear la empresa y la sucursal
  en el portal, generar el **código de enlace**, enlazar la sucursal con `comando enlazar-central`, y ver el **latido**
  (estado «Al día» / «Sin conexión» en el portal), suspender y revocar el enlace.
- **Para que lleguen las ventas y movimientos y se activen las versiones,** el central debe usar los identificadores de la
  sucursal: una sucursal que ya opera se **adopta** con su ficha (IT-727c, sección 4 bis). Si se crean la empresa y la
  sucursal a mano en el portal, el enlace se rechaza (`syn.enlace.identidad_no_coincide`).
- El camino completo (adopción, enlace, línea base, eventos, aplicación, versiones, recuperación) **solo está probado en
  proceso**, con el central y la sucursal en el mismo proceso de pruebas y sin TLS real (sección 7).

## 1. Qué se intercambian central y sucursal

| Dato | Va de → a | Cómo | Evidencia |
|---|---|---|---|
| URL del central (`https://<dominio-del-central>`) | persona → sucursal | argumento `--url` de `enlazar-central`; solo `https://` | `BE/Anfitrion.Sucursal/Comandos/ComandosDelServidor.cs:103,420-437`; `BE/Modulos/Sincronizacion/Sincronizacion.Aplicacion/EnlaceDeLaSucursal.cs:81-84` |
| Código de enlace (un solo uso, 15 min, modo `adoptar` o `nueva`) | portal → persona → sucursal | botón del portal `POST /api/v1/portal/sucursales/{id}/codigo-enlace`; se muestra una vez | `BE/Modulos/Sincronizacion/Sincronizacion.Api/RutasDelPortalDeSincronizacion.cs:32,63-82`; `SPEC/SPEC-SYN-002…md:122` |
| Clave pública del enlace (ECDSA P-256) | sucursal → central | la genera `enlazar-central` y la manda en `POST /api/v1/syn/enlace/alta` | `EnlaceDeLaSucursal.cs:91-100`; `CasosDeUsoDelEnlace.cs:357-361` |
| Identificadores (organización, empresa, sucursal, época) | central → sucursal | respuesta del alta; la sucursal los guarda en `syn_enlace` | `CasosDeUsoDelEnlace.cs:370`; `EnlaceDeLaSucursal.cs:123-127` |
| Clave pública de **versiones** (`firma-versiones.pub`) | central → sucursal (a mano) | archivo en `<carpeta-central>/pki/firma-versiones.pub`; en la sucursal `--clave-publica-versiones` | `INS/central/instalar.sh:124,275-278`; `INS/LEEME.md:214-233` |
| Latido, eventos, cambios, versiones | sucursal ↔ central | la sucursal siempre llama (saliente 443); cada 60 s | `BE/…/RecepcionDelCentral.cs:19,51` (intervalo, `EnvioAutomatico=true`) |

No hay certificado de cliente: la sucursal se autentica con su par de claves (desafío firmado → token de 1 h).
La sucursal **confía en el certificado del central por el almacén del sistema operativo** y, con un central en red local, **solo por la autoridad que se guarda con `confiar-central.sh`** (IT-1262; sin opción `--ca` ni ajuste
de certificado en el cliente (`BE/Modulos/Sincronizacion/LEEME.md:12`: «`ClienteDelCentral` sin ajuste de certificado»)).

## 2. Requisitos previos

1. **VPS** Ubuntu 24.04 o más nuevo x86_64 con systemd, bibliotecas `libaio1t64`, `libnuma1` y `libncurses6`
   (en Ubuntu 22.04: `libaio1`, `libnuma1` y `libncurses6`; el instalador crea el enlace `libaio.so.1`, con paquetes armados con IT-1269, pero no instala paquetes: `INS/central/LEEME.md:10-13`). Puertos **80 y 443** abiertos también en el cortafuegos del proveedor del VPS.
2. **DNS:** un registro A de `<dominio-del-central>` → `<ip-del-vps>`, ya propagado. El instalador se niega si el dominio
   no resuelve a una IP del propio equipo (`INS/central/instalar.sh:155-157`; `lib/central.sh:75-81`). Si el VPS tiene
   la IP pública por NAT (no en la interfaz), esa comprobación falla: ver H-9.
3. **Sucursal:** otra máquina (Linux x86_64 con systemd o Windows 10/Server 2016+), con salida a internet por 443 y
   que resuelva `<dominio-del-central>`. No necesita puertos entrantes desde internet.
4. **Hora:** las dos máquinas con NTP activo (`timedatectl` debe decir `System clock synchronized: yes`; en Windows, el
   servicio de hora). Con más de 120 s de desfase el latido marca `desfase_reloj` y el portal muestra «Con error»
   (`RecepcionDelCentral.cs:27-28`; `BE/Anfitrion.Central/LEEME.md:12`).

## 3. Central (en el VPS)

1. Copiar `plataforma-central-<v>-linux-x64.tar.gz` y su `.sha256` a `/root/paquete-central` (carpeta 700 de root):
   ```bash
   sha256sum -c plataforma-central-<v>-linux-x64.tar.gz.sha256
   tar -xzf plataforma-central-<v>-linux-x64.tar.gz && cd <carpeta-desempacada>
   ```
2. Instalar (crea MySQL, servicio, Caddy con Let's Encrypt, clave de firma, abre 80/443 en ufw o firewalld):
   ```bash
   sudo ./instalar.sh --dominio <dominio-del-central> --correo-certificado <correo> --clave-firma generar \
        --operador-correo <correo-operador> --operador-organizacion-nombre "<nombre-del-proveedor>" \
        --admin-correo <correo-admin-cliente> --organizacion "<nombre-organizacion-cliente>"
   ```
   - Pide escribir `COPIAS HECHAS` tras sacar dos copias cifradas de `secretos/firma/firma-versiones.pem` (`instalar.sh:316-328`).
   - Muestra **una sola vez** dos invitaciones: la del operador y la del administrador de la organización cliente
     (`instalar.sh:354-365`). Guárdelas en el momento.
   - Códigos de salida: 0 bien, 4 con avisos (léalos; sin `--respaldo-destino` siempre hay aviso), 3 se negó sin cambiar nada.
3. Comprobar: `curl -fsS https://<dominio-del-central>/api/v1/salud` desde fuera del VPS.
4. Anotar la huella de la clave de versiones y copiar la pública para la sucursal:
   ```bash
   openssl pkey -pubin -in /opt/plataforma-central/pki/firma-versiones.pub -outform DER | sha256sum
   ```
5. Si no se dio `--admin-correo` al instalar: `sudo /opt/plataforma-central/comando.sh invitar-administrador --correo <correo> --nombre "<organización>"`
   (`BE/Anfitrion.Central/LEEME.md:10`; `instalar.sh:362`).

## 4. Cuentas del portal (en el navegador, `https://<dominio-del-central>`)

1. `https://<dominio-del-central>/invitacion`: pegar el código de invitación del **administrador de la organización
   cliente**, nombre y contraseña; luego configurar el segundo factor (`BE/…/Core.Api/Portal/RutasDelPortal.cs:85-93`).
2. **Use esa cuenta, no la del operador:** el operador (proveedor) no ve empresas de la organización
   (`RutasDeEmpresasDelPortal.cs`, `sesion.EsOperador ? []`), y crear una empresa es solo del administrador de la organización.
3. Permisos que intervienen: `core.sucursal.administrar` (empresas y sucursales), `syn.enlace.administrar` (código,
   suspender, revocar), `syn.estado.consultar` (estado), `syn.dispositivo.administrar` (PCs), `syn.revision.resolver`,
   `syn.version.publicar`. El administrador de la organización los tiene; a otros usuarios se les invita en «Invitar».
4. Portal → «Empresas»: crear la empresa. Portal → «Sucursales»: crear la sucursal (código y nombre). Nace «Sin enlazar».
5. En «Sucursales», «Código de enlace» con modo `adoptar` (sucursal que ya opera) o `nueva`. Se muestra una vez y vence
   a los 15 minutos (`bibliotecas/portal/pantallas/sucursales.ts:75-84`). **No lo genere hasta tener la sucursal lista** (paso 5.4).

## 4 bis. Adoptar una sucursal que ya opera (IT-727c)

Sustituye a los pasos 4 y 5 de la sección 4: **no** cree a mano la empresa ni la sucursal. La sucursal debe estar instalada,
con su `primera-configuracion`, y sin enlace.

1. Sucursal: `sudo /opt/plataforma/comando.sh ficha-de-adopcion > ficha.json` (Windows, como administrador:
   `C:\Plataforma\comando.ps1 ficha-de-adopcion | Out-File -Encoding ascii ficha.json`). Solo lee. Se niega (código 1, sin
   ficha) si la base no sabe cuál es su sucursal, no hay organización, la sucursal no está activa, ya hay un enlace o algún
   dato no se puede adoptar (un código de sucursal de más de 7 caracteres, por ejemplo). El archivo lleva datos fiscales de
   la empresa: bórrelo después.
2. Central, **solo si la organización de ese cliente ya existe allí con otro identificador:** reinstalar borrando todo
   (`desinstalar.sh --borrar-todo --confirmo-borrar-todo`; con un MySQL existente, borrar además la base en ese MySQL) e
   instalar **sin** `--admin-correo` ni `--organizacion`. Repetir la instalación sin borrar conserva la base y no sirve.
   **Reinstalar el central borra todo sin vuelta atrás: se confirma por escrito ese día.** No hace falta si la organización
   del cliente aún no existe.
3. Central: `sudo /opt/plataforma-central/comando.sh invitar-administrador --correo <correo> --ficha - < ficha.json`.
4. Portal: aceptar la invitación (paso 1 de la sección 4), «Adoptar sucursal existente», pegar la ficha, revisar y confirmar.
5. Portal: código de enlace en modo `adoptar`. Sucursal: `enlazar-central` (sección 5, paso 4) y después
   `comando.sh subir-linea-base` hasta que diga **aceptada** (`instalador/LEEME.md`, «Línea base»).
6. Aceptada la línea base se abre la edición en el portal; el administrador publica la versión 1 y la propiedad de los
   datos pasa al central.

**Desde la adopción hasta aceptar la línea base no se captura nada en el portal para esa empresa, tampoco catálogo ni
precios:** si choca, la línea base no se acepta y se repite.

## 5. Sucursal (en la otra máquina)

1. Instalar con el paquete de sucursal `plataforma-<v>-linux-x64.tar.gz` / `plataforma-<v>-win-x64.zip`, modo 1 o 2, con la
   pública de versiones del central (`INS/LEEME.md:58-72,228-233`):
   ```bash
   sudo ./instalar.sh --modo 2 --sucursal-nombre "<nombre>" --sucursal-codigo <S1> --direccion "<nombre-pc>,<ip-lan>" \
     --organizacion "<…>" --razon-social "<…>" --identificador-fiscal "<…>" --zona-horaria America/Mexico_City \
     --precios-con-impuesto si --admin-nombre-acceso admin --admin-nombre "<…>" \
     --primera-pc-nombre "Caja 1" --primera-pc-tipo caja --clave-publica-versiones /ruta/firma-versiones.pub
   ```
   Windows: `.\instalar.ps1 -Modo 2 … -ClavePublicaVersiones C:\ruta\firma-versiones.pub`. Comparar la huella que muestra
   con la del paso 3.4. **Ningún parámetro del instalador apunta al central**: la URL va solo en el paso 5.4.
2. **Modo 3 (demo):** `INS/LEEME.md:233` dice que no admite `--clave-publica-versiones`, y trae su propia organización
   con identificadores propios. Puede enlazarse y latir, pero no sirve para probar eventos ni versiones (H-1, H-6).
3. Confiar en la autoridad local en cada PC (`confiar-pc`), como siempre (`INS/LEEME.md:136-143`). Esto es para las PCs
   hacia el servidor de la sucursal; no tiene que ver con el central.
4. Enlazar (dentro de los 15 min del código):
   ```bash
   sudo /opt/plataforma/comando.sh enlazar-central --url https://<dominio-del-central> --codigo <código-de-enlace>
   ```
   Windows (PowerShell como administrador): `C:\Plataforma\comando.ps1 enlazar-central --url https://<dominio-del-central> --codigo <código-de-enlace>`.
   Éxito: «Sucursal enlazada con el central … (enlace …, modo …, época …)» y código 0 (`ComandosDelServidor.cs:435`).
   Fallos (`ErroresSincronizacion.cs:147-157`): URL sin `https://`, ya enlazada, «No se pudo hablar con el central, o su
   certificado no es válido», o alta rechazada con el 422 uniforme `syn.enlace.alta_no_valida` (código usado, vencido o mal escrito; 5 intentos fallidos en 15 min bloquean 15 min).
   **Antes de correrlo en Linux, ver H-2.** Este comando no está en `INS/LEEME.md` (H-4).
5. El servicio ya en marcha empieza a latir solo (cada 60 s). No hace falta reiniciar (la tarea lee el enlace en cada vuelta).

## 6. Comprobar que sincroniza y ver un fallo

**En el portal central**
- «Estado» (`/estado`): por sucursal, en orden de prioridad: `Sin enlazar` → `Con error` (alerta de identidad o secuencia,
  desfase de reloj, operación en revisión) → `Actualización necesaria` → `Sin conexión` (nunca llamó o más de 20 min) →
  `Atrasada` → `Al día` (`BE/Anfitrion.Central/LEEME.md:12`; `pantallas/estado-de-sucursales.ts:13-36`).
- «Revisiones» (`/revisiones`): eventos que no se pudieron aplicar (`sinAplicador`, `esperaVencida`, `alerta_identidad_ajena`).
- «PCs y órdenes» (`/pcs-y-ordenes`), «Versiones» (`/versiones`: estado por sucursal `activa`, `en_espera`, `rechazada`).
- En el VPS: `journalctl -u plataforma-central -f` y `journalctl -u plataforma-central-caddy -f`.

**En la sucursal**
- La barra de la aplicación deja de decir «Central no configurado» (`aplicacion/src/app/cascaron/cascaron.ts:236-238`);
  `GET /api/v1/syn/estado` (con sesión) devuelve `central`: `no-configurado`, `enlazado`, `sin-conexion`, `suspendido`, `revocado`
  (`EnvioAlCentral.cs:569-583`).
- Registro: `journalctl -u plataforma-sucursal -f` (Linux) o Visor de eventos → Aplicación (Windows).
- Diagnóstico directo en la base (consulta de lectura, no es un comando del producto), con la cuenta `plataforma_mig`:
  `SELECT estado, fallos_seguidos, envio_detenido, recibido_hasta, epoca, url_central FROM syn_enlace WHERE vigente = 1;`
  `envio_detenido` con valor (`identidad_distinta`, `secuencia_usada`, `epoca`, `version`) significa que el envío se paró.
- Bitácora: renglones de entidad `enlace` (`enlazar`, `desfase_reloj`).

**Provocar un fallo controlado:** suspender el enlace en el portal → la sucursal pasa a `suspendido` y sigue vendiendo;
reactivar lo devuelve. Detener el servicio de la sucursal 20 min → el portal pasa a «Sin conexión».

## 7. Qué está probado y qué no

| Tramo | Probado | Dónde | Comentario |
|---|---|---|---|
| Instalar central real en Linux (Caddy, llaves, firma, 2 cuentas, puertos) | Sí, CI en VM desechable | `INS/pruebas/probar-central-linux.sh` | Con certificado por archivo; no prueba Let's Encrypt real |
| Instalar sucursal real (Linux y Windows) | Sí, CI | `INS/pruebas/probar-linux.sh`, `probar-windows.ps1` | Sin enlace a ningún central |
| Alta de enlace, desafío, token, suspender, revocar, cambio de equipo | Sí, en proceso | `BE/Pruebas/Integracion/Sincronizacion/Central/EnlaceConElCentralPruebas.cs` (IT406_*) | Red simulada (`EscenarioCentral.cs:24`), sin TLS |
| Comando `enlazar-central` | Sí, en proceso | `EnlaceConElCentralPruebas.cs:326-380` | La prueba fija `ArchivoDeClaveDelEnlace` a una carpeta temporal (`:341`); el instalador no lo fija (H-2) |
| Envío, recepción, aplicación, línea base, conciliación, versiones, recuperación | Sí, en proceso | `…/Central/EnvioDeEventosPruebas.cs`, `RecepcionDeEventosPruebas.cs`, `Aplicacion*Pruebas.cs`, `LineaBase*Pruebas.cs`, `VersionesPruebas.cs`, `RecuperacionEnLaSucursalPruebas.cs` | El central recibe la sucursal **con los mismos identificadores** insertados por SQL (`EscenarioCentral.cs:221`) |
| Portal: estado, código de enlace, PCs, versiones | Sí (rutas en proceso y pantallas con pruebas unitarias) | `Pruebas/Integracion/Core/Portal*Pruebas.cs`, `bibliotecas/portal/**/*.spec.ts` | |
| Central y sucursal en dos máquinas, TLS real, DNS, cortafuegos | **No** | — | Nunca se ha hecho; esta guía sería la primera vez |
| Adopción y enlace de una sucursal instalada con `primera-configuracion`, con línea base, una venta nueva y una versión | Sí, en proceso | `…/Central/AdopcionDeExtremoAExtremoPruebas.cs` | Sin TLS real y sin la pantalla del portal |

## 8. Huecos y decisiones pendientes

1. **H-1 · Resuelto en el producto (IT-727c) · Identidades distintas.** Una sucursal que ya opera se adopta con su ficha
   (sección 4 bis). Sigue abierto `--unirse` para una sucursal nueva. Lo que sigue describe el hueco como se encontró.
   La sucursal crea su propia organización, empresa y sucursal con
   `primera-configuracion`; el portal crea otras con identificadores nuevos (`RutasDeEmpresasDelPortal.cs:12`, sin campo de id).
   El enlace se acepta igual (`EnlaceDeLaSucursal.cs:113-127` no compara), pero el envío lee la bandeja con el
   `sucursal_id` **del central** (`EnvioAlCentral.cs:397-408`): los eventos locales no se envían, el portal verá «Al día»
   sin datos, y las versiones llevan la empresa del central. SPEC-SYN-002 §8.6 punto 1 dice que en `adoptar` «el central
   toma los identificadores que ya usa la sucursal», y §8.7 que la sucursal `nueva` **no** corre `primera-configuracion`
   (`--unirse`); ninguno de los dos está construido (`docs/pendientes-por-construir.md:51`; SPEC-INS-002:51).
   **Decisión de Ortega:** construir primero `adoptar` en el portal o `--unirse` en el instalador, o autorizar para esta
   prueba igualar los identificadores a mano en la base del central (como hace el arnés). Sin eso, solo se prueba enlace y latido.
2. **H-2 · Alta · Llave del enlace en Linux** (resuelto en el instalador: ver `INS/LEEME.md`, «Enlazar la sucursal»). Sin `Plataforma__Sincronizacion__ArchivoDeClaveDelEnlace`, la llave va a
   `<carpeta>/servidor/datos/enlace-central.key` (`BE/…/Sincronizacion.Infraestructura/Enlace.cs:150-152`). `comando.sh`
   corre como el usuario del servicio (`INS/linux/instalar.sh:695`) y `servidor/` es de root (`instalar.sh:735`): lo esperable
   es que `enlazar-central` falle al escribirla (no verificado en máquina). Además, cada actualización mueve `servidor/` a
   `previa/` y la llave se perdería (también en Windows). Falta que el instalador fije la ruta en `datos/` o `secretos/`.
3. **H-3 · Alta · Certificado de prueba.** Con `--certificado-archivo` el instalador avisa que «las sucursales lo rechazarán»
   (`INS/central/instalar.sh:333`); no hay opción `--ca` en la sucursal. En teoría basta instalar la autoridad propia en el
   almacén del sistema de la sucursal (en Linux `confiar-pc.sh` lo hace con `update-ca-certificates`), pero **no está
   probado ni documentado**. Recomendación: probar con Let's Encrypt real (dominio ya existe, DEC-288).
4. **H-4 · Media · Documentación.** `enlazar-central` no aparece en `INS/LEEME.md` (que sí lista `nueva-epoca` y
   `recuperar-del-central`); tampoco hay guía de enlace en `INS/central/LEEME.md` ni pantalla con «instrucciones del instalador»
   que pide SPEC-SYN-003 §7 (línea 136).
5. **H-5 · Media · Línea base de `adoptar`.** No hay comando para tomar y subir la línea base; la automática está apagada por
   omisión (`LineaBaseDeLaSucursal.cs:26`) y el instalador no la enciende. Un enlace `adoptar` sin línea base envía desde la
   secuencia 1 (`BE/Modulos/Sincronizacion/LEEME.md:36`): la historia previa no sube.
6. **H-6 · Media · Demo (modo 3).** No admite la pública de versiones y tiene identidades propias: no sirve para probar
   sincronización. Si Ortega quiere demostrar el central con la demo, hace falta decidir cómo.
7. **H-7 · Media · `recuperar-del-central`** baja lo perdido pero no lo aplica ni ajusta folios (`INS/LEEME.md:279-281`);
   lo corre una persona, no el guion de restauración.
8. **H-8 · Baja · Respaldo y disco en el latido** viajan en nulo (SPEC-INS-002:53); el portal no los muestra.
9. **H-9 · Baja · VPS con NAT.** `dominio_resuelve_aqui` exige que la IP del DNS esté en una interfaz del equipo; en un VPS
   con IP pública por NAT el instalador se niega con ACME. Confirmar con `ip addr` antes de instalar.
10. **H-10 · Baja · Monitoreo.** Sin avisos por correo; la alerta del certificado queda en `registro/alertas.log`
    (`INS/central/LEEME.md:102-107`). El umbral de 20 min para «Sin conexión» es técnico revisable.

## 9. Sucursal en un servidor público (VPS) con un central en red local o público (IT-1268, C2 y C3)

La sucursal instalada con `--red publico` (guía `instalacion-sucursal-linux.md`, sección 8 bis) enlaza igual que las demás: **la sucursal siempre inicia la conexión**.
- **C2, central en red local:** el VPS debe alcanzar el central por la ruta (VPN del cliente) o por un reenvío con filtro por IP de origen (matriz B1/B2 de la guía del central); `confiar-central.sh` en el VPS con la **huella** que dio el central por otro medio. Lo de la VPN y el router es del cliente.
- **C3, central público:** el central se instaló con `--red publico`: el enlace usa su certificado público, sin `confiar-central`.
- **Pendiente:** la prueba automática de C2 y C3 (`probar-red-local-extremo.sh`) no se hizo en IT-1268; hoy esas combinaciones se comprueban a mano, con acta. Una VPN y un router reales siempre se comprueban a mano.
