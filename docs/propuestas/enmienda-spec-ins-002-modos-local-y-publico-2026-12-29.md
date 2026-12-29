# Propuesta de enmienda: central y sucursal en red local o en servidor público (IT-1262)

**Estado: PROPUESTA. No está Aprobada: nada de esto se programa hasta que Ortega la apruebe (regla 1, DEC-032).** Fecha: 2026-12-29.
Solicitud de cambio: `EXP/00-governance/cambios/SC-038.md`. `EXP/` es `refaccionarias-platform/docs/`; `INS/` es `refaccionarias-platform/instalador/`; `BE/` es `refaccionarias-platform/src/backend/`. Código leído en `origin/main` `549e19cdd`.

**Origen (Ortega, literal, respuesta a Q-040):** «el servidor central va a estar en red local, también el servidor de sucursal estará en red local, pero también se deben de poder instalar en servidor público de VPS».

**Vocabulario.** «Autoridad» es el certificado raíz que firma otros certificados. En SPEC-INS-002, «CA-n» son criterios de aceptación; aquí se conserva ese uso.

## 1. Resumen

| | Red local (`--red local`) | Pública (`--red publico`) |
|---|---|---|
| **Central** | **Nuevo.** Autoridad propia limitada al nombre del central. Sin ACME y sin puerto 80. Cada sucursal la guarda una vez, solo para el enlace, comprobando su huella | Lo de hoy: dominio propio, Let's Encrypt y Caddy (DEC-287, DEC-288) |
| **Sucursal** | Lo de hoy: autoridad local y `confiar-pc` (SPEC-INS-001 §2) | **Nuevo y al final.** Dominio propio y certificado público, servido por el propio Kestrel. Solo Linux. Espera P-3 |

Con un central público, la sucursal sigue validando el certificado como el sistema operativo. Con uno local, valida la misma cadena contra la autoridad guardada, y solo contra ella. **No se agrega ninguna opción para ignorar un certificado ni para aceptar uno desconocido.** Exige un cambio pequeño en `Enlace.cs` (§3.5).

## 2. Hechos comprobados

| # | Hecho | Evidencia |
|---|---|---|
| H-1 | El central exige un nombre con punto y rechaza una IP | `INS/central/instalar.sh:79` |
| H-2 | Con ACME, el dominio debe resolver a una IP del equipo. El código acepta **cualquier** IP propia; la especificación pide una pública | `instalar.sh:162-164`; `INS/central/lib/central.sh:75-82`; SPEC-INS-002 §5 |
| H-3 | `--certificado-archivo` es solo de prueba: sale con 4 y la comprobación final usa `curl -k` | `instalar.sh:19,341`; `central.sh:452` |
| H-4 | La sucursal valida con el almacén del sistema y no expone ajustes | `BE/Modulos/Sincronizacion/Sincronizacion.Infraestructura/Enlace.cs:15-26` |
| H-5 | La sucursal solo llama por HTTPS; no exige que el nombre sea público | `Enlace.cs:52,106`; `EnlaceDeLaSucursal.cs:111` |
| H-6 | `confiar-pc` instala en el almacén **de la máquina**: `ca-certificates` o `ca-trust` en Linux, `LocalMachine\Root` en Windows | `INS/linux/confiar-pc.sh:34-37`; `INS/windows/confiar-pc.ps1:32` |
| H-7 | El servicio corre con cuenta propia: usuario del servicio en Linux, `LocalService` en Windows. Ambas usan el almacén de la máquina | `INS/linux/instalar.sh:680`; `INS/windows/instalar.ps1:751` |
| H-8 | `confiar-pc` acepta seguir sin huella: `--si` / `-Si`, o contestar «si» | `confiar-pc.sh:10,29-31`; `confiar-pc.ps1:13,28-30` |
| H-9 | La autoridad de la sucursal admite **todos** los rangos privados. Copiada al central, valdría para cualquier equipo de la red | `INS/linux/lib/comun.sh:345`, `nombres_autoridad` |
| H-10 | La dirección del central se escribe solo al enlazar. No hay código que la cambie, y un enlace vigente impide enlazar de nuevo | `EnlaceDeLaSucursal.cs:116-119,183`; la orden «cambiar la dirección» de SPEC-SYN-002 §10 no está en `TiposDeOrden` (`CambiosYOrdenesEnElCentral.cs`) |
| H-11 | El respaldo del central copia `pki/`, pero no la llave del certificado | `INS/central/respaldo.sh:5-6,101` |
| H-12 | En la sucursal, el equipo se reconoce por el certificado de **la conexión TLS**, que lee Kestrel | ADR-018, decisiones 2 a 4; `BE/Anfitrion.Sucursal/Web/ServidorWeb.cs:44-50` |
| H-13 | La sucursal ya toma un PFX renovado sin reiniciar | `ServidorWeb.cs:47-48`; `CertificadoDelServidor.cs` (IT-847) |
| H-14 | En el instalador de sucursal, `--modo` ya significa 1, 2 o 3 | SPEC-INS-001 §4.1 |

### 2.1 Defecto confirmado: Caddy no puede recargar

`plantillas/Caddyfile:3` lleva `admin off`, y la unidad recarga con `caddy reload` (`central.sh:416`), que necesita justo esa interfaz de administración. Lo reproduje con Caddy 2.11.9, la versión fijada en `descargas-central.txt`, en su binario oficial de Windows: la recarga termina con 1 (conexión rechazada a `localhost:2019`) y Caddy **sigue sirviendo la configuración anterior**.

Consecuencias, por lectura del código (sin correr el instalador):
- **Cambiar `--dominio` o `--correo-certificado` con la misma versión:** `central.sh:433` falla e `instalar.sh:316` termina a medias, con el Caddyfile nuevo en disco y el viejo en uso.
- **Actualizar a una versión cuyo Caddyfile cambie sin que cambie la unidad:** la actualización falla y vuelve atrás (`actualizar.sh:387`).
- **Volver atrás:** `actualizar.sh:167` solo avisa.

Corrección: reiniciar Caddy en vez de recargarlo y quitar `ExecReload`. Se conserva `admin off`. Es un defecto frente a la especificación vigente, así que **no depende de esta enmienda** (IT-1263).

### 2.2 Pruebas del diseño
Con certificados desechables y datos ficticios, ya borrados. En Linux: contenedor Ubuntu 24.04, .NET 10.0.405 con el mismo tipo de cliente que `Enlace.cs`, conexión TLS real y una **cuenta sin privilegios**.

| Certificado emitido por la autoridad | .NET, Linux, almacén de la máquina | .NET, Linux, confianza solo del enlace | .NET, Windows, raíz explícita (solo la cadena) | Java 21, Linux, almacén de la máquina |
|---|---|---|---|---|
| Para el nombre del central | acepta | acepta | acepta | acepta |
| Para otro nombre | rechaza | rechaza | rechaza | **acepta** |
| Para una IPv4, con las IP excluidas | rechaza | rechaza | rechaza | **acepta** |
| Para una IPv6, con las IP excluidas | rechaza | no se probó | no se probó | **acepta** |
| Para otra IPv4, con una IPv4 admitida | rechaza | no se probó | rechaza | **acepta** |
| Para una IPv6, con una IPv4 admitida | rechaza | no se probó | no se probó | **acepta** |
| **Autoridad que limita nombres y no menciona las IP:** para una IPv4 | **acepta** | no se probó | no se probó | acepta |
| **Autoridad que excluye IPv4 y no IPv6:** para una IPv6 | **acepta** | no se probó | no se probó | acepta |

Conclusiones:
- **En Linux la restricción funciona con .NET**, también desde el almacén de la máquina. Un proceso ya en marcha tomó la autoridad en unos 5 segundos, sin reiniciar.
- **No todos los programas la respetan:** Java aceptó los certificados para otro nombre y otra IP. Por eso la autoridad no debe entrar al almacén de la máquina de la sucursal (§3.5).
- **La autoridad siempre debe limitar nombres, IPv4 e IPv6.** Las dos últimas filas son autoridades mal hechas, y `confiar-central` debe rechazarlas (CA-17).

> **HIPÓTESIS SIN VALIDAR.** En Windows no se probó una conexión TLS real ni la cuenta `LocalService`, ni el almacén de la máquina. No se hizo porque la única PC disponible es de trabajo y no se le instala ninguna autoridad. Lo decide **IT-1269**, en un ejecutor desechable, **antes de programar IT-1264 a IT-1267**.

## 3. Diseño para el central en red local

### 3.1 Recomendación
1. **Autoridad del central.** La genera el instalador en el propio central con `openssl`:
   - RSA 3072, 10 años, `pathlen:0`, uso solo `serverAuth`;
   - restricción de nombres **crítica**: solo el nombre exacto del central (DNS incluye también sus subdominios) y, si se dio `--ip`, solo esa IP; sin `--ip`, todas las IP excluidas;
   - la llave queda en `secretos/`, 600 y de root. Ni Caddy ni el servicio la leen.
2. **Certificado del servidor.** 90 días, firmado por la autoridad y renovado solo cuando le quedan menos de 30. Caddy lo sirve por archivo. Es más corto que el de la sucursal (730) porque la renovación es local y automática, y así un certificado robado vale menos tiempo.
3. **Confianza en la sucursal.** Un guion nuevo, `confiar-central` (`.sh` y `.ps1`), comprueba la autoridad y la guarda en `<carpeta>/pki/autoridad-central.crt`. **No toca el almacén del sistema** (§3.5). **La huella es obligatoria.**
4. **Enlace.** El servidor de sucursal usa ese archivo solo para hablar con el central. `enlazar-central` se usa como hoy.

### 3.2 Cómo llega la autoridad de forma auténtica
1. El instalador del central muestra en su terminal la huella SHA-256 completa y la ruta de `autoridad-central.crt`. `instalar.sh --mostrar-autoridad` la repite sin cambiar nada.
2. El **archivo** puede viajar por cualquier medio (USB, correo): es público.
3. La **huella** viaja por otro medio: anotada frente al central, o dictada por teléfono a una persona conocida. No va en el mismo mensaje ni en la misma memoria que el archivo.
4. **Formato.** Es el SHA-256 del certificado en DER, lo mismo que da `openssl x509 -noout -fingerprint -sha256`: 32 pares hexadecimales en mayúsculas, separados por dos puntos. Para dictarla se muestra en cuatro renglones de ocho pares. Al compararla se ignoran espacios, dos puntos, saltos de línea, mayúsculas y el prefijo `SHA256:`; deben quedar exactamente 64 dígitos hexadecimales, y se comparan todos.
5. En la sucursal, `confiar-central` compara la huella completa. No hay `--si` ni pregunta de confirmación.
6. **Nunca** se descarga la autoridad del propio central para confiar en ella: quien esté en medio entregaría la suya.

`confiar-central` guarda la autoridad solo si el archivo trae un único certificado, sin llave, que sea autoridad vigente, con restricción crítica **exactamente** igual al nombre (e IP) que se le dio, que cubra también IPv4 e IPv6, y con la huella dada. Después reinicia el servicio de la sucursal (corte de segundos; conviene fuera del horario de venta) y prueba `https://<nombre>/api/v1/salud` confiando solo en esa autoridad.

### 3.3 Nombre en la red sin DNS
En orden de preferencia:
1. **Un registro en el DNS o el router de la red**, si lo hay.
2. **`hosts` en cada servidor de sucursal**, escrito por `confiar-central --ip-central`: una línea marcada como propia. Si el nombre ya resuelve a otra IP, el guion se niega y lo dice.
3. **La IP en la dirección** (`https://<ip>`), solo si el central se instaló con `--ip`. Se admite porque Ortega lo pidió, pero cambiar la IP obliga a rehacer autoridad, confianza y enlace.

No se depende de `.local` (mDNS) ni de los nombres de Windows (NetBIOS, LLMNR): no están en todos los equipos y cualquiera de la red puede contestarlos. Un nombre suplantado no da acceso, porque TLS lo rechaza, pero sí corta el enlace.

Las PC que abran el **portal** sí necesitan la autoridad en su almacén, porque el navegador no lee el archivo de la sucursal. Se usa el `confiar-pc` que ya existe, siempre con `--huella`, **solo en las PC que administran el portal**, y se resuelve el nombre. En esas PC queda el riesgo de RL-1. Firefox usa su propio almacén.

**Recomendación (P-2):** usar también en red local un nombre bajo el dominio propio. Si el central pasa después al VPS con el mismo nombre, las sucursales no se vuelven a enlazar (H-10); solo se quita la autoridad en cada una (§4.1).

### 3.4 Alternativas descartadas

| Alternativa | Por qué no |
|---|---|
| Desactivar la validación o aceptar cualquier certificado | Cualquiera en la red leería y alteraría el enlace. SPEC-SYN-002 §10 lo prohíbe |
| Confiar en el primer certificado que se vea | Si el primer contacto está intervenido, se confía en el atacante para siempre |
| Fijar la huella del certificado en `Enlace.cs` | Cada renovación rompería el enlace |
| `tls internal` de Caddy | Sin restricción de nombres; la llave raíz quedaría legible para el proceso expuesto a la red; certificados de horas que dependen de su propia renovación |
| Certificado autofirmado sin autoridad | Renovarlo obliga a visitar cada sucursal |
| Reutilizar la autoridad de una sucursal | Admite todos los rangos privados (H-9) y mezcla dos confianzas |
| Certificado público por ACME con validación DNS | Evitaría instalar la autoridad, pero exige dominio, internet para renovar, una credencial del DNS en el servidor y un Caddy con módulo adicional. Va contra «sin dominio público ni ACME». Es la opción a reconsiderar si instalar la autoridad resulta pesado |
| HTTP en red local | El enlace lleva datos de clientes y credenciales; el código lo rechaza (H-5) |

### 3.5 Dónde confía la sucursal: almacén del sistema o solo el enlace

| | Almacén de la máquina | **Solo el enlace (recomendado)** |
|---|---|---|
| Quién confía | Todos los programas del servidor | Solo el cliente del central |
| Si roban la llave de la autoridad | Un programa que ignore la restricción, como Java, aceptaría **cualquier** sitio (§2.2) | Solo sirve contra el enlace, y ahí .NET respeta la restricción |
| Código del servidor | Ninguno | Unas líneas en `ManejadorDelCentral` (`Enlace.cs:19-26`): `CertificateChainPolicy` con raíz propia. Se probó en Linux |
| Windows y Linux | Dos almacenes distintos | El mismo archivo y el mismo código |
| Retirar la autoridad | Limpiar el almacén | Quitar el archivo |
| En contra | Alcance innecesario | Toca código de seguridad: segunda revisión con Opus. La sucursal debe tener una versión que lo incluya. Pasar el central a público exige quitar el archivo |

**Se recomienda la segunda.** El almacén era lo más simple, porque no pedía código, pero la prueba con Java muestra que su seguridad depende de lo que haya instalado en el servidor. Como todavía no existe ningún central en red local, exigir una versión nueva no afecta a nadie.

Reglas del cambio:
- **Sin archivo:** validación del sistema, como hoy.
- **Con archivo:** solo cuentan sus autoridades (una, o dos durante la rotación), con la cadena y el nombre validados.
- **Archivo ilegible o dañado:** el enlace no funciona y lo registra. **No** vuelve al almacén del sistema. La venta sigue.
- No hay función que decida por su cuenta si un certificado vale, ni parámetro que lo desactive.

## 4. Cómo se elige el modo

**`--red local|publico` en los dos instaladores** (`-Red` en Windows). El encargo proponía `--modo local|publico`. No se usa porque `--modo` ya es 1, 2 o 3 en la sucursal (H-14), y la misma opción con dos significados provoca instalaciones equivocadas.

- **Central, instalación nueva:** obligatorio y sin omisión; sin él, sale con 2.
- **Sucursal:** sin él vale `local`, que es lo de hoy.
- **Se guarda** como `RED=` en `parametros-instalacion.env`. Un central instalado antes de la enmienda, sin `RED`, cuenta como `publico` y no cambia.
- **Repetir con otro valor** se niega con 3, salvo con `--cambiar-red`.

| | Central `local` | Central `publico` |
|---|---|---|
| `--dominio` | Nombre del equipo; con o sin punto. No admite IP, `localhost` ni `.local` | Como hoy: con punto (`instalar.sh:79`) |
| `--ip` | Opcional. IPv4 privada y de este equipo; si no, 3 | No se admite (2) |
| `--correo-certificado` | No se admite (2) | Obligatorio |
| Resolución (`instalar.sh:163`) | No se exige; si el nombre no resuelve, se avisa | Debe resolver a una IP del equipo **y, en una instalación nueva o con `--cambiar-red`, pública** (corrige H-2). Al repetir o actualizar uno ya instalado no se exige: se conserva la regla de hoy |
| Puertos | Solo 443. El 80 ni se escucha ni se abre | 80 y 443 |
| Aviso de `:341` | No aplica: el certificado interno no es de prueba | Igual, con certificado de prueba |
| Comprobación final | Con `--cacert` de la autoridad, nunca `-k` | Como hoy |
| Salida sin avisos | 0 | 0 |

`--certificado-archivo` sigue siendo solo para pruebas en los dos modos.

### 4.1 Vigencia, renovación y cambios

| Suceso | Qué pasa |
|---|---|
| Al certificado le quedan menos de 30 días | Una tarea diaria de root emite otro con la misma autoridad y reinicia Caddy (corte de segundos; la sucursal reintenta sola). Las sucursales no hacen nada |
| La renovación falla | La unidad queda fallida y conserva el certificado vigente. A 14 días avisa la alerta que ya existe |
| A la autoridad le quedan 180 días o menos | La alerta diaria lo dice: hay que visitar cada sucursal |
| Renovar la autoridad | Dos pasos, para no cortar: `--preparar-autoridad` crea la siguiente y muestra su huella; se agrega en cada sucursal con `confiar-central`; `--activar-autoridad` empieza a usarla. Al final, `confiar-central --quitar <huella>` retira la anterior |
| **Cambia la IP y se enlazó por nombre** | El certificado sigue siendo válido. Se corrige el DNS, o `confiar-central --ip-central` en cada sucursal. Mientras tanto la sucursal vende y acumula |
| **Cambia la IP y se enlazó por IP** | Autoridad nueva, confianza nueva y enlace nuevo en cada sucursal. Por eso se recomienda el nombre y una IP fija |
| Cambia el nombre | Autoridad y enlace nuevos (H-10) |
| De local a público, mismo nombre | `--cambiar-red`. No se vuelve a enlazar. En cada sucursal, `confiar-central --quitar <huella>` retira la autoridad y su línea de `hosts`; hasta entonces rechaza el certificado público y acumula |

## 5. Alcance de la red local
«Red local» supone que la sucursal **alcanza** la IP del central. Una sucursal en otro local no lo hace sin una red privada (VPN) entre los dos. La VPN no la instala el producto (P-1).

| | Central local | Central público |
|---|---|---|
| **Sucursal local** | Misma red, o unidas por VPN | Funciona; solo necesita salida a internet |
| **Sucursal pública** | Solo con VPN hacia la red del central | Funciona |

Central y sucursal siguen sin compartir máquina (DEC-287, 2).

### 5.1 Qué NO cubre todavía esta enmienda
- **Sucursal en un VPS público: sin fecha.** Ortega pidió los dos modos también para la sucursal. Aquí solo quedan el diseño (§6) y la ficha IT-1268, bloqueada. **Aprobar esta enmienda no autoriza construirla:** faltan P-3, una prueba técnica y su propia especificación.
- **Sucursales en otros locales con el central en red local:** necesitan una VPN que el producto no instala (P-1).
- **Cambiar el nombre del central sin volver a enlazar:** no está construido (H-10).
- **Windows:** el rechazo de certificados ajenos con `LocalService` es una hipótesis hasta IT-1269 (§2.2).
- **Portal desde Mac o celular en red local:** no hay guion.

## 6. Sucursal en modo público

### 6.1 Qué cambia para las PC y sus navegadores

| Tema | Red local (hoy) | Público |
|---|---|---|
| Confianza | `confiar-pc` en cada PC | Nada: el certificado es público |
| Dirección | Nombre o IP de la red, más el puerto | `https://<dominio>` |
| **Sin internet** | La PC sigue vendiendo contra el servidor local | **La PC no vende** |
| Autorizar el equipo | Con código | Igual. Se conserva HTTPS, que exige ADR-016 §10 |
| Pasar de local a público | — | **Hay que autorizar de nuevo cada PC del método por navegador**, porque su llave pertenece a la dirección anterior (ADR-016 §4). En las PC con certificado se repite el guion, porque la política del navegador es por dirección (ADR-018, decisión 6) |
| Exposición | Red del negocio | Internet: pantalla de acceso, activación y API |

La fila «sin internet» contradice el principio local-first del producto. Por eso es decisión de Ortega (P-3).

### 6.2 Diseño
- **Sin proxy delante.** Un Caddy que terminara TLS ocultaría el certificado del equipo y rompería ADR-018 (H-12). Kestrel sigue sirviendo el 443.
- **Certificado:** un cliente ACME aparte usa solo el puerto 80, y una tarea de root convierte el resultado en `pki/servidor.pfx`, que Kestrel toma sin reiniciar (H-13). Candidato: el Caddy ya fijado, usado solo para emitir, con la validación por el 443 desactivada. **Sin probar**; su ficha empieza por esa prueba.
- **Solo Linux** en la primera versión, como el central.
- **Acceso restringido, siempre.** El instalador exige la lista de IP o rangos permitidos (los de la VPN, si la hay). **Sin lista no abre el 443, y no hay confirmación que lo salte.** Además, revisión de seguridad externa antes de usarla. Las contraseñas de mostrador tienen de 4 a 8 caracteres (DEC-085); el equipo autorizado es la barrera principal.
- **Autoridad local:** no se crea.

## 7. Riesgos de seguridad

| # | Riesgo | Tratamiento |
|---|---|---|
| RL-1 | Roban la llave de la autoridad | **En las sucursales** solo sirve para suplantar a este central, porque nada más confía en ella el enlace. **En las PC del portal**, donde sí está en el almacén, la restricción protege solo ante programas que la respetan: .NET lo hace en Linux; **Java no**; los navegadores están sin probar (IT-1267). Por eso va en las menos PC posibles. Rotar con §4.1 y quitar la anterior de cada equipo: no hay lista de revocación, y mientras siga instalada sigue valiendo |
| RL-2 | Entregan una autoridad falsa a la sucursal | Huella obligatoria por otro medio y restricción comprobada antes de instalar |
| RL-3 | Una autoridad demasiado amplia | `confiar-central` rechaza lo que no sea exactamente el nombre y la IP dados. También si no limita las IP, o si limita IPv4 y no IPv6 (§2.2) |
| RL-4 | Comprometen Caddy, que está expuesto a la red | Lee la llave del certificado, no la de la autoridad. Se emite otro certificado; el robado vale hasta vencer (**90 días** como máximo) o hasta rotar la autoridad |
| RL-5 | Se pierde el central y no hay copia de la autoridad | Se incluye en el respaldo cifrado (P-4). Sin ella, se visita cada sucursal. Hoy se copiaría el certificado sin su llave (H-11) |
| RL-6 | Respaldo y clave de recuperación caen en las mismas manos | Ya existe hoy con las llaves del portal (R-2). La clave se guarda aparte |
| RL-7 | Falsifican el DNS o la IP en la red | TLS lo rechaza; el efecto es un corte, no una intrusión |
| RL-8 | Reenvían el 443 del central local a internet | El instalador no abre el router; la guía lo advierte. Para eso está el modo público |
| RL-9 | **Alguien logra suplantar al central** (con RL-1 o RL-4, y desviando la red) | **Es grave.** Recibe todo lo que la sucursal envía por el enlace, incluidos datos de clientes. Puede mandarle las órdenes que la sucursal acepta, como suspender o revocar PC y suspender la venta (`TiposDeOrden`), y cambios que no son versión, como terceros y saldos. Según el diseño de los accesos (SPEC-SYN-002 §7.1), también podría retransmitirlos y actuar ante el central real como esa sucursal. **Solo las versiones firmadas, como el catálogo, están protegidas aparte** (SPEC-INS-002 §2.2). La defensa es cuidar las dos llaves, la vigencia de 90 días y rotar ante la sospecha |

## 8. Textos de la enmienda

Se aplican al aprobarse, de arriba hacia abajo (`EXP/10-sdd/control-cambios.md` §3). Los números CA siguen a CA-12.

### 8.1 SPEC-INS-002

| § | Texto propuesto |
|---|---|
| Encabezado | Decisiones: agrega DEC-342 |
| §1 | «…en un servidor Linux administrado por Ortega, en red local o público (`--red`)» sustituye a «en el VPS de producción, ya contratado y administrado por Ortega» |
| §2, Caddy | «En `publico`, el 80 redirige y el 443 sirve. En `local`, solo el 443» |
| §2, certificado | «**En `publico`:** Let's Encrypt, como hasta ahora. **En `local`:** autoridad propia del central limitada a su nombre y, si se da, a su IP; certificado de 90 días renovado por una tarea diaria a menos de 30. La alerta diaria cubre el certificado (14 días) y la autoridad (180 días). En los dos modos la sucursal rechaza un certificado inválido» |
| §2, cortafuegos | «Abre 80 y 443 en `publico`; solo 443 en `local`» |
| §2, «No incluye» | «Autoridad local, `confiar-pc` y `--direccion`» pasa a «`confiar-pc` y `--direccion`; la confianza de la sucursal en el central es `confiar-central` (SPEC-INS-001)» |
| §2.1 | El contenido agrega, en `local`, la autoridad y su llave (P-4). Al restaurar se conserva la autoridad y se emite otro certificado |
| §4 | Agrega `--red`, `--ip`, `--cambiar-red`, `--mostrar-autoridad`, `--preparar-autoridad` y `--activar-autoridad` (§4 y §4.1 de esta propuesta). `--correo-certificado`: solo en `publico` |
| §5 | El dominio debe resolver a una IP pública del equipo **solo en `publico`, y solo en la instalación nueva o con `--cambiar-red`**. Validaciones de `local`: tabla de §4 |
| §6 | «Hacia fuera, solo 80 y 443 en `publico`; solo 443 en `local`. La llave de la autoridad es de root, 600; ni Caddy ni el servicio la leen» |
| §7 | CA-3: el 80 solo se admite en `publico`. Agrega CA-13 a CA-24 (§8.4) |
| §8, R-1 | «Solo en `publico`». Agrega RL-1 a RL-9 |
| §9, A-1 y A-2 | «Se aplican al modo `publico`» |

### 8.2 SPEC-INS-001

| § | Texto propuesto |
|---|---|
| §2 | «**Confianza en el central (`confiar-central`):** guarda en la carpeta de la instalación la autoridad de un central en red local, solo para el enlace, con huella obligatoria y restricción de nombres comprobada. No toca el almacén del sistema. Se conserva al actualizar, respaldar y restaurar» |
| §4 | `--red local\|publico` · `-Red`. Sin él, `local`. `publico` queda **fuera de alcance hasta su propia aprobación** (P-3) |
| §6 | «La autoridad del central solo vale para el enlace, y solo se guarda con la huella dada por otro medio» |

### 8.3 SPEC-SYN-002 §10 y SPEC-SYN-003 §8.7
- **SPEC-SYN-002 §10.** Actual: «**TLS obligatorio** y con certificado público válido. La sucursal rechaza un certificado inválido: no hay opción para ignorarlo.» Propuesto: «**TLS obligatorio** y con certificado válido: público, según el sistema operativo; o, con un central en red local, emitido por la autoridad que se guardó con `confiar-central`, que entonces es la única que cuenta. Un archivo de autoridad dañado detiene el enlace. La sucursal rechaza un certificado inválido: no hay opción para ignorarlo.»
- **SPEC-SYN-003 §8.7.** Actual: «Puertos públicos: solo 80 (redirige) y 443.» Propuesto: agrega «En red local, solo 443».

### 8.4 Criterios de aceptación nuevos (pasa/falla)

| # | Pasa si |
|---|---|
| CA-13 | `--red local` con un nombre instala sin internet para el certificado y, sin otros avisos, sale con 0. La salud da 200 con `modo=central`, validada con la autoridad y sin `-k` |
| CA-14 | La autoridad lleva restricción crítica con solo su nombre y, según `--ip`, esa IP o todas excluidas. Con OpenSSL, un certificado suyo para otro nombre o para otra IP **no** valida |
| CA-15 | **Linux, con la cuenta del servicio y una conexión TLS real.** (a) Antes de `confiar-central`, el enlace falla por certificado; después, llega al central. (b) **Con la autoridad ya guardada, se rechaza** un certificado de esa misma autoridad para otro nombre; para otra IPv4 y otra IPv6, si el central tiene `--ip`; y para cualquier IPv4 o IPv6, si no lo tiene. (c) Se rechaza un certificado de otra autoridad que sí está en el almacén del sistema. (d) El almacén del sistema queda igual |
| CA-16 | **Lo mismo, (a) a (d), en Windows con `LocalService`.** Hipótesis sin validar hasta IT-1269 |
| CA-17 | `confiar-central` se niega y deja `pki/`, el almacén del sistema y `hosts` iguales byte a byte si: falta la huella o no coincide; el archivo trae una llave o dos certificados; no es autoridad; está vencida; no tiene restricción, no es crítica o es más amplia que el nombre dado; **limita los nombres y no dice nada de las IP; o excluye las IPv4 y no las IPv6** |
| CA-18 | En `local`, nada escucha en el 80 y el cortafuegos no lo abre |
| CA-19 | El certificado se emite por 90 días. Con menos de 30, la tarea renueva, Caddy sirve el certificado nuevo y la sucursal sigue conectada sin intervención. Si falla, el vigente queda intacto y la unidad, fallida |
| CA-20 | Con la autoridad preparada e instalada, activarla no corta el enlace. Una sucursal que no la instaló rechaza el certificado |
| CA-21 | Cambiar la IP con enlace por nombre: tras corregir `hosts`, el enlace vuelve sin tocar autoridad ni enlace |
| CA-22 | La llave de la autoridad es 600 de root; las cuentas de Caddy y del servicio no la leen; no aparece en el paquete, la salida, el registro ni los argumentos |
| CA-23 | Restaurar en un equipo limpio conserva la huella de la autoridad, y la sucursal conecta sin repetir `confiar-central` |
| CA-24 | Un central anterior, sin `RED`, se actualiza como `publico`, con el mismo Caddyfile y el mismo certificado, **aunque su dominio resuelva a una IP privada** |

### 8.5 Casos de falla

| Caso | Resultado |
|---|---|
| Central nuevo sin `--red`; `--ip` o `--correo-certificado` en el modo que no toca | 2, sin cambios |
| `local` con IP en `--dominio`, `localhost` o `.local` | 2, sin cambios |
| `--ip` pública o que no es de este equipo | 3, sin cambios |
| `publico`, instalación nueva o `--cambiar-red`, con un dominio que resuelve a una IP privada | 3, sin cambios |
| El archivo de la autoridad está dañado en la sucursal | El enlace se detiene y lo registra; no usa el almacén del sistema; la venta sigue |
| Repetir con otro `--red`, nombre o IP que la autoridad no admite | 3, y dice qué opción usar |
| Falta la llave de la autoridad al renovar | La unidad falla y conserva el certificado vigente |
| Reloj de la sucursal muy atrasado o adelantado | TLS rechaza el certificado; `confiar-central` compara la hora con la vigencia y lo dice |
| El nombre no resuelve en la sucursal | `confiar-central` lo dice y sugiere `--ip-central` |
| El nombre ya resuelve a otra IP | Se niega; no agrega una segunda línea a `hosts` |

## 9. Fichas

Todas en `docs/iteraciones/`. **Sin la enmienda aprobada solo pueden ir IT-1263**, ya autorizada por el coordinador, **e IT-1269**, que es una prueba y no se fusiona.

| Orden | Ficha | Contenido | Depende de |
|---|---|---|---|
| 1 | IT-1263 | Defecto: reiniciar Caddy en vez de recargarlo | Autorizada |
| 2 | **IT-1269** | Prueba en Windows que decide la hipótesis de §2.2 | Visto bueno del coordinador |
| 3 | IT-1264 | Central: `--red local`, autoridad y certificado | Enmienda Aprobada, IT-1263, IT-1269 |
| 4 | IT-1265 | Sucursal: `confiar-central` y confianza solo del enlace, en Linux y Windows | Enmienda Aprobada, IT-1269. Puede ir a la par de IT-1264 |
| 5 | IT-1266 | Central: renovación, rotación, alerta y respaldo de la autoridad | IT-1264, P-4 |
| 6 | IT-1267 | CI de punta a punta y guía | IT-1264 a IT-1266 |
| **Sin fecha** | IT-1268 | Sucursal pública | P-3 y su propia aprobación |

## 10. Decisión propuesta

Texto para `EXP/00-governance/registro-decisiones.md` **cuando Ortega apruebe**. DEC-342 está libre al 2026-12-29: `main` llega a DEC-341. Se confirma al registrar.

> **DEC-342 (PROPUESTA; fecha y texto de aprobación de Ortega pendientes; enmienda SPEC-INS-002, SPEC-INS-001, SPEC-SYN-002 §10 y SPEC-SYN-003 §8.7; SC-038; desarrolla DEC-341 (d)):** el central y la sucursal se instalan en **red local** o en **servidor público**, y el modo se elige con `--red local|publico`. (1) **Central público:** sigue DEC-287 (3) y DEC-288 sin cambio. (2) **Central en red local:** sin dominio público, ACME ni puerto 80; una autoridad propia, limitada a su nombre y, si se da, a su IP, firma su certificado; cada sucursal la guarda una vez, solo para el enlace y sin tocar el almacén del sistema, con la huella comprobada por otro medio. Nunca se desactiva la validación del certificado. (3) **DEC-287 (3)** queda precisada: Let's Encrypt y el dominio propio se exigen solo en modo público; Caddy y la alerta de 14 días rigen en los dos. **DEC-287 (8)**, que ya sustituyó DEC-332 (16), no revive: el VPS es una opción. (4) **DEC-288** rige solo para el modo público. (5) El resto de DEC-287 no cambia: solo Linux, máquinas separadas, custodia de la clave de firma, respaldo y purga, y avisos de SSH. (6) **Sucursal pública:** sin fecha y no autorizada por esta decisión; [según P-3]. DEC-287 y DEC-288 conservan su texto.

## 11. Preguntas para Ortega

| # | Pregunta | Recomendación | Si no se responde |
|---|---|---|---|
| **P-1** | ¿Todas las sucursales estarán en la misma red que el central, o habrá en otros locales? | Red local si comparten red. Con sucursales en otros locales, central público, o una VPN que contrate y administre el negocio | Se construye el modo local para la misma red |
| **P-2** | ¿El central en red local usa un nombre bajo su dominio propio? | Sí: así puede pasar al VPS sin volver a enlazar sucursales; solo hay que quitar la autoridad en cada una. El nombre no se escribe en el repositorio | Se admite cualquier nombre; la guía recomienda este |
| **P-3** | En una sucursal pública, **si se cae el internet no se vende**. ¿Se acepta? | Dejarla al final, solo Linux, con lista obligatoria de IP o VPN permitidas y revisión de seguridad previa. Para mostrador, red local | IT-1268 no se programa |
| **P-4** | ¿La llave de la autoridad del central va en el respaldo diario cifrado? | Sí: sin ella, restaurar obliga a visitar cada sucursal, y solo sirve para suplantar a este central | IT-1266 espera |

**Resuelto por el coordinador (2026-12-29):** se usa `--red`, e IT-1263 puede empezar.

## 12. Relación con el borrador de IT-1135
`docs/propuestas/enmienda-spec-ins-002-central-en-pc-2026-12-28.md` proponía llegar a la PC del central por túnel o IP fija (D-a). Con la respuesta a Q-040, el central en red local no necesita ninguno de los dos, salvo por P-1. Sus decisiones D-b a D-e siguen abiertas y no se tocan aquí.
