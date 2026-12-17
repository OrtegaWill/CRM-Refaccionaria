# Propuesta: SPEC-INS-002, instalador del servidor central

> **PROPUESTA, PENDIENTE DE APROBACIÓN DE ORTEGA.** No aprueba nada ni decide nada del negocio. Ninguna especificación cubre hoy el central:
> SPEC-INS-001 §2 lo excluye («consola central (V1)», «actualización automática desde el central (V1)»). Esta propuesta parte de SPEC-SYN-002 §12 y §14
> («paquete del central para Linux»), de SPEC-SYN-003 §8.7 y de DEC-138. Las decisiones sobre secretos y producción no entran en la delegación DEC-265: son de Ortega.

## 1. Lo que hay hoy en el código (hechos comprobados)
- El central es **otro ejecutable**, no una bandera: `src/backend/Anfitrion.Central` (`Plataforma.Anfitrion.Central`, entrada en `ProgramaCentral.Main`). Carga los mismos módulos y las mismas migraciones que la sucursal (`AnfitrionCentral.DelProducto`). Según DEC-138 y su LEEME, «solo existe simulado, en proceso y en la CI»: el instalador no lo despliega.
- **No tiene HTTPS propio**: Kestrel no lleva certificado. El TLS lo termina un proxy inverso (SPEC-SYN-003 §8.7), y `Plataforma:Central:ProxiesDeConfianza` es la lista de proxies de confianza. **No llama a `UseWindowsService`**: hoy no puede correr como servicio de Windows.
- **Migraciones:** `MigracionesDelCentral` migra al arrancar, salvo con `Plataforma:Migraciones:EjecutarAlArrancar=false`, que solo verifica. **No hay comando `migrar`.** Usa **una sola cuenta** de MySQL (IT-406). Esto choca con §8.7: la cuenta de la aplicación no debe poder cambiar el esquema.
- **Comandos que existen:** `crear-operador --correo C --organizacion ID` (la organización tiene que existir antes) e `invitar-administrador --correo C (--organizacion ID | --nombre N)`. Los dos migran y muestran una invitación de un solo uso.
- **Configuración que ya existe:**
- Obligatoria: `Plataforma__BaseDatos__CadenaConexion`, `Plataforma__Migraciones__Ruta`, `Plataforma__Portal__LlaveDeSecretos` (32 B, Base64) y `Plataforma__Portal__ClaveAdicional` (32 B o más). Sin las dos llaves del portal el central no arranca. Si se pierde la clave adicional, se invalidan todas las contraseñas y los códigos de recuperación.
- Opcional: `Plataforma__Central__RutaDelPortal` (portal Angular `src/frontend/portal`; sin esa carpeta el central sirve solo la API), `Plataforma__Central__ProxiesDeConfianza` y `Plataforma__Sincronizacion__Monitoreo__*`.
- `Plataforma__Sincronizacion__Versiones__ArchivoDeClaveDeFirma` (PEM PKCS#8 ECDSA P-256, `FirmanteDeArchivo`): se lee en cada publicación; si falta, no se publica nada.
- **Licencias:** la llave de emisión del central (SPEC-SYN-004 §6) **no está construida**. Las raíces públicas están en `Plataforma:Licencias:RaicesPublicas` (sucursal).
- **Época:** es de la sucursal (`nueva-epoca` existe solo en `Anfitrion.Sucursal`). Al restaurar el central, `recibidoHasta` baja y las sucursales reenvían desde ahí, siempre que no hayan purgado más allá de `purgable_hasta` (SPEC-SYN-002 §8.9). DEC-241 fija `purgableHasta = 0` mientras no haya un respaldo verificado del central. **No encontré código que avance `purgable_hasta` en el central.**

## 2. Objetivo
Instalar, actualizar, respaldar, restaurar y desinstalar el central (API del enlace, portal web y MySQL) de forma repetible en un servidor virtual con acceso de administrador (SPEC-SYN-002 §12). Debe cumplir SPEC-SYN-003 §8.7 sin poner ningún secreto en el paquete ni en el repositorio.

## 3. Alcance
**Instala:**
1. El servidor central publicado de forma autocontenida (`linux-x64`, D-1) en `<carpeta>/servidor`.
2. El portal compilado (`ng build portal`) en `<carpeta>/portal`; `RutaDelPortal` apunta ahí.
3. MySQL 8.4, el que instala el guion o uno existente, escuchando **solo en 127.0.0.1**. Dos cuentas, como en la sucursal: `central_app` (solo datos, tabla por tabla) y `central_mig` (esquema).
4. Un servicio del sistema con un usuario sin privilegios ni sesión interactiva, límite de memoria (`MemoryMax`) y arranque automático. Kestrel solo en `127.0.0.1:<puerto interno>`.
5. Un proxy inverso que termina TLS: 80 redirige y 443 sirve. Cabeceras como las de `ArchivosDelPortal`. `ProxiesDeConfianza=127.0.0.1`.
6. Un certificado **público** con renovación automática y alerta antes de vencer (D-3, D-4). SPEC-SYN-002 §10 lo exige porque la sucursal rechaza cualquier certificado inválido.
7. Cortafuegos con 80 y 443 abiertos. El SSH no se toca: se comprueba y se avisa.
8. Las llaves del portal: se generan **una sola vez** y se conservan en cada corrida posterior.
9. La clave de firma de versiones, con su ceremonia (§6).
10. Respaldo diario cifrado **fuera del servidor**, verificado, con restauración probada (SPEC-SYN-002 §12).
11. El alta del primer operador del proveedor y del primer administrador de la organización cliente, por invitación de un solo uso que se muestra solo en pantalla.
12. La marca de rol `central` en `configuracion/parametros-instalacion.env`.

**No instala:**
- datos de una sucursal ni de una demostración (sin modos 1, 2 o 3; D-6);
- autoridad local ni `confiar-pc`;
- certificados fiscales, CSD, FIEL ni credenciales del PAC (**DEC-276**: el central nunca encola, timbra ni cancela);
- la llave raíz de licencias (SPEC-SYN-004: fuera de línea, nunca en el central);
- la llave de emisión de licencias, mientras no exista su código;
- correo saliente (SPEC-SYN-003 T3);
- la administración de SSH ni de las actualizaciones del sistema (solo las comprueba);
- actualización automática de las sucursales.

## 4. Diferencias con el instalador de sucursal
| Tema | Sucursal (SPEC-INS-001) | Central (propuesta) |
|---|---|---|
| Sistemas | Windows y Linux (DEC-085) | Linux (D-1). DEC-085 habla del servidor de sucursal |
| HTTPS | Kestrel con autoridad local y `nameConstraints` | Proxy con certificado público; Kestrel sin TLS, solo local |
| Datos del negocio | `primera-configuracion` | Invitaciones (`crear-operador`, `invitar-administrador --nombre`) |
| Secretos | MySQL, PFX, autoridad, `migrar.env`, respaldo | MySQL, llaves del portal, clave de firma, respaldo. Sin autoridad |
| Migrar | Comando `migrar`, servicio «solo verificar» | Igual. **Falta crear `migrar` en el central** y fijar `EjecutarAlArrancar=false` |
| Respaldo | Otro disco del mismo equipo | **Otro servidor** (§8.7). Además avanza `purgable_hasta` (D-9) |
| Restaurar | Sube la época (`nueva-epoca`) | No hay época propia; las sucursales reenvían. Aviso y comprobación de `recibidoHasta` |
| Modos | 1, 2, 3 y `restablecer-limpia` | Solo instalar, actualizar, respaldar, restaurar y desinstalar |
| Primera PC | `codigo-primera-pc` | No aplica |

**Se reutiliza** de `instalador/comun`, `instalador/linux/lib/comun.sh` y `cifrado.sh`:
- la HUELLA del paquete y el empaquetador que se niega si hay secretos;
- `descargas.txt` (MySQL 8.4.13 con su SHA-256);
- generar y proteger contraseñas, sin pasar ninguna como argumento;
- preparar MySQL, crear las dos cuentas y la regla de «a una cuenta existente nunca se le cambia la contraseña»;
- la comprobación de la base con datos (§5.1 de SPEC-INS-001, adaptada a «otra aplicación / este central»);
- respaldo previo, `previa/`, la marca `actualizacion-en-curso`, los volcados `antes-de-volver-atras` y `antes-de-recuperar`, y la conservación de los 3 últimos;
- el cifrado AES-256 con HMAC de los respaldos, su verificación y la conservación de 14 días con 7 mínimos;
- la limpieza ante señales y los códigos de salida.

**Cambia:** sin autoridad local, sin `--direccion` de red local y sin `--modo`. Se agregan el proxy, el certificado público, las llaves del portal, la clave de firma y el destino remoto. Los guiones van aparte (`instalador/central/`) para no ramificar `instalar.sh`.

## 5. Parámetros (Linux)
Ningún dato del negocio tiene valor por omisión (BR-CORE-001). Los secretos nunca van como argumento: se pasan por archivo o por entorno.

| Parámetro | Qué es |
|---|---|
| `--dominio` | Nombre público del central. Obligatorio. Sin omisión |
| `--correo-certificado` | Correo para la autoridad certificadora (si se usa ACME, D-3) |
| `--certificado-archivo`, `--llave-certificado-archivo` | Alternativa a ACME. También sirve para la CI con un certificado de prueba marcado como tal |
| `--operador-correo`, `--operador-organizacion-nombre` | Primer operador del proveedor (D-8) |
| `--admin-correo`, `--organizacion` | Primer administrador de la organización cliente (opcional; se puede emitir después con `comando.sh invitar-administrador`) |
| `--clave-firma generar\|archivo:<ruta>\|ninguna` | Obligatorio en la instalación nueva. Sin omisión (§6) |
| `--respaldo-destino`, `--respaldo-hora`, `--respaldo-dias` | Destino **remoto ya montado** o con su método (D-10) |
| `--mysql instalar\|existente`, `--mysql-anfitrion`, `--mysql-puerto`, `--mysql-admin-usuario` | La contraseña de MySQL va en `PLATAFORMA_MYSQL_ADMIN_CONTRASENA` |
| `--carpeta`, `--nombre-servicio`, `--base-datos`, `--puerto-interno` | Técnicos. Omisión propuesta: `/opt/plataforma-central`, `plataforma-central`, `central`, `5080` |
| `--confirmo-base-con-datos` | Igual que en la sucursal, sobre una base que ya tiene datos de este central |

## 6. Clave de firma de versiones: ceremonia y custodia (propuesta)
1. **Generar.** Con `--clave-firma generar`, solo si no existe ninguna:
 - `umask 077` y `openssl genpkey` EC P-256 en `<carpeta>/secretos/firma-versiones.pem`;
 - permisos 400, dueño el usuario del servicio, carpeta 700. Solo el servicio la lee (lo pide `instalador/LEEME.md`);
 - la pública se escribe en `<carpeta>/pki/firma-versiones.pub` y se muestra su huella SHA-256 del DER.
2. **Traer.** Con `archivo:<ruta>`, el instalador verifica que el archivo sea una privada P-256, la copia con los mismos permisos y no borra el original (lo decide quien custodia). Una pública suelta o una llave de otra curva se rechazan sin cambiar nada (código 3).
3. **Conservar.** Reinstalar o actualizar nunca la reemplaza. Para cambiarla hace falta `--reemplazar-clave-firma` más una confirmación escrita. Ese cambio obliga a repetir `--clave-publica-versiones` en **todas** las sucursales y el instalador lo avisa.
4. **Copia de custodia.** El instalador muestra una sola vez el procedimiento para sacar una copia cifrada fuera del servidor. Quién la guarda y dónde es D-5.
5. **Respaldo diario.** Propuesta: la clave **no** entra al respaldo diario. Así, quien robe un respaldo y su clave de recuperación no puede firmar versiones. Restaurar exige volver a dar `archivo:` (D-5).
6. **Prohibido:** que la clave esté en el paquete, en el repositorio, en la CI (las pruebas generan claves desechables), en el registro o en la salida. También pasarla por argumento.
7. **Con `ninguna`:** el central se instala, pero no publica versiones. Se avisa al final y la salida es 4.

## 7. Modos, códigos y marcas
- **`instalar.sh`:**
- en la instalación nueva, instala;
- con la misma versión, no cambia nada (salvo el certificado si toca renovarlo);
- con otra versión, actualiza: respaldo previo → `previa/` → servicio detenido → `migrar` → arranque en «solo verificar» → salud por `https://<dominio>/api/v1/salud` (`modo=central`) y el portal en una ruta interna → si algo falla, vuelve atrás como en la sucursal.
- **`respaldo.sh` y `restaurar.sh`:**
- restaurar se niega si la carpeta ya tiene contenido o si el paquete es más viejo que el respaldo;
- devuelve la base, las llaves del portal y la configuración;
- avisa: «las sucursales reenviarán desde `recibidoHasta`; las que purgaron más allá de `purgable_hasta` necesitan una línea base».
- **`desinstalar.sh`:** conserva la base, los respaldos y los secretos. `--borrar-todo --confirmo-borrar-todo` solo actúa sobre una carpeta que tenga las señales de una instalación.
- **Sin `restablecer`:** no hay demo en el central. Si Ortega pide una demo, se trata en D-6.
- **Códigos:** 0 correcto · 1 falló un paso ya iniciado · 2 uso · 3 se niega sin cambiar nada · 4 instalado con aviso (sin clave de firma, sin destino de respaldo o certificado de prueba).
- **Marcas:**
- `parametros-instalacion.env` lleva `ROL=central`. El instalador de sucursal se niega sobre una carpeta `central` y al revés: el cambio en el instalador de sucursal es una línea, sujeta a D-2;
- `core_instalacion_marca` lleva `tipo=productiva` y `catalogos=no_solicitados`. No se agrega ningún valor nuevo sin decisión.

## 8. Seguridad (comprobaciones obligatorias)
- El paquete no tiene `.pem`, `.key`, `.pfx`, `.env` con valores ni llaves del portal (el empaquetador se cancela).
- Las llaves del portal y las cadenas de conexión viven en `configuracion/servidor.env` (600, root), que systemd lee por `EnvironmentFile`. La cadena de migrar está en `secretos/migrar.env`, que el servicio no carga.
- Nada de `Plataforma__Fiscal__CfdiExpress__*` ni archivos de CSD en la configuración del central. El instalador se niega si los encuentra (DEC-276).
- MySQL solo en 127.0.0.1. Kestrel solo en local. Solo los puertos 80 y 443. HSTS desde el proxy.
- La lista de procesos se observa durante la instalación, el respaldo y la restauración, como en la sucursal.
- Rotar las llaves del portal sin detener el servicio (§8.7) **no está construido**: queda fuera y se registra como riesgo.

## 9. Pruebas y criterios de aceptación (pasa/falla)
| # | Comprobación |
|---|---|
| CA-1 | En un contenedor Ubuntu de la CI, una instalación nueva con certificado de prueba sale con 0. `GET https://<dominio>/api/v1/salud` da 200 con `modo=central`. `/` y una ruta interna del portal dan `index.html`. `/api/x` da 404 |
| CA-2 | Repetir con la misma versión no cambia archivos, contraseñas, llaves del portal, clave de firma ni PID del servicio |
| CA-3 | `ss` muestra MySQL y Kestrel solo en 127.0.0.1. El cortafuegos tiene solo 80 y 443 más SSH |
| CA-4 | La clave de firma queda 400 con dueño el servicio y carpeta 700. Otro usuario no la puede leer. La huella mostrada es igual a la de `openssl`. Una sucursal de prueba con esa pública activa una versión publicada |
| CA-5 | `archivo:` con una pública, una RSA o una P-384 sale con 3 sin cambios. Reinstalar sin `--reemplazar-clave-firma` conserva la clave |
| CA-6 | Paquete y repositorio: el analizador de secretos no encuentra nada. La lista de procesos no muestra ningún secreto |
| CA-7 | `central_app` no puede `CREATE`, `ALTER` ni `DROP`, ni `UPDATE` o `DELETE` en `core_bitacora` |
| CA-8 | Actualizar con una migración rota vuelve atrás: base y archivos anteriores, salud correcta, código 1 |
| CA-9 | El respaldo diario cifrado se escribe en el destino remoto simulado y se verifica. Uno alterado se rechaza. Restaurar en un contenedor limpio deja las mismas filas, las mismas llaves del portal y el mismo inicio de sesión |
| CA-10 | La invitación se muestra solo en pantalla y no aparece en `instalacion.log` ni en el journal |
| CA-11 | Un respaldo verificado avanza `purgable_hasta` (si se aprueba D-9). Sin respaldo, sigue en 0 |
| CA-12 | El instalador de sucursal sobre una carpeta `ROL=central`, y al revés, sale con 3 |

## 10. Archivos reservados probables
- `docs/08-specifications/administracion/SPEC-INS-002-instalador-central.md`
- `instalador/central/{instalar,desinstalar,respaldo,restaurar}.sh`, `instalador/central/lib/central.sh`, `instalador/central/plantillas/{proxy,servicio}`
- `instalador/comun/empaquetar.sh` (opción `--central`) o `instalador/comun/empaquetar-central.sh`
- `instalador/pruebas/probar-central-linux.sh`, `.github/workflows/instalador-central.yml`, `instalador/central/LEEME.md`
- `src/backend/Anfitrion.Central/ComandosDelCentral.cs` (comandos `migrar` y `registrar-respaldo`) y `AnfitrionCentral.cs` (dos cuentas, solo verificar)
- El instalador de sucursal: una línea para leer `ROL`

## 11. Dependencias y orden respecto del módulo central web
- **Ya existen:** pasos 1 a 4 del orden de SPEC-SYN-003 §11 (acceso, aislamiento, enlace y estado), el portal compilable y la firma.
- **Faltan del servidor antes de instalar:** el comando `migrar` y las dos cuentas en el central, y el registro del respaldo verificado (D-9).
- El tablero «Hoy» (paso 5) no bloquea el instalador, pero sí la «primera entrega útil».
- **Producción:** con DEC-265 vigente, ponerlo en producción, generar secretos reales y contratar el servidor son de Ortega. Lo mismo la revisión de seguridad externa (§8.7) antes de abrirlo a un cliente.
- **Las sucursales:** el instalador de sucursal sigue igual. `--unirse <código>` (SPEC-SYN-002 §8.7) es trabajo aparte y se hace después del central.

## 12. Riesgos
1. El certificado público depende del dominio y del DNS. Si se usa ACME, el puerto 80 tiene que estar abierto.
2. Si se pierde la clave adicional del portal, se pierden todas las contraseñas del portal.
3. Si se pierde la clave de firma, hay que reconfigurar todas las sucursales.
4. Mientras `purgable_hasta` no avance, las sucursales nunca purgan su bandeja y crece sin límite.
5. Un respaldo restaurado en un central viejo puede chocar con sucursales que ya purgaron.
6. Hoy el central migra con una sola cuenta y en el arranque. Si se instala así, incumple §8.7.
7. El servidor de HostGator: no está claro qué permite (systemd, puertos, ACME).
8. La rotación de llaves en caliente no existe.
9. Central y sucursal en la misma máquina: chocan los puertos, los nombres de servicio y las cuentas `plataforma_*`, y falta un certificado público para el enlace.

## 13. Decisiones pendientes para Ortega (con recomendación)
1. **Sistema del central.** Recomiendo **solo Linux** (SPEC-SYN-002 §12 y §14). Windows queda fuera: obligaría a cambiar el anfitrión (`UseWindowsService`) y a usar otro proxy.
2. **¿Central y sucursal en la misma máquina para demos?** Recomiendo **no en V1**. Para demostrar, usar el arnés en proceso ya existente o dos máquinas virtuales. Si lo pide, requiere un certificado público o una excepción explícita a SPEC-SYN-002 §10 «solo demo».
3. **Certificado.** Recomiendo **dominio propio con Let's Encrypt (ACME) renovado solo**, con alerta 14 días antes. Opción B: un certificado comprado, renovado a mano.
4. **Proxy.** Recomiendo **Caddy** (renueva el certificado solo y su configuración es corta). Opción B: nginx con certbot.
5. **Custodia de la clave de firma.** Recomiendo **Ortega, con dos copias cifradas en lugares distintos**, como la llave maestra (DEC-140). ¿Quién la genera, el instalador en el central o Ortega fuera de él? Recomiendo **generarla en el central y sacar las copias en la misma sesión**.
6. **¿Demo o modos en el central?** Recomiendo que no.
7. **¿La clave de firma va en el respaldo diario?** Recomiendo que **no** (§6.5).
8. **Organización del operador.** `crear-operador` exige una organización. ¿Se crea una organización «del proveedor» con un nombre que él dé? Recomiendo que sí, con el nombre como parámetro obligatorio.
9. **Respaldo y purga.** ¿El respaldo verificado del central avanza `purgable_hasta`? Recomiendo que sí, y es requisito para la purga de las sucursales (DEC-139 (4), DEC-241).
10. **Destino remoto del respaldo.** Recomiendo **una carpeta remota ya montada** (SSHFS o almacenamiento del proveedor), conservando una copia fuera del proveedor. El proveedor no se publica en el repositorio (§8.7).
11. **¿El instalador configura las actualizaciones automáticas del sistema y la restricción de SSH, o solo las comprueba?** Recomiendo que **solo compruebe y avise**.
12. **Servidor de producción.** ¿Cuándo se contrata y quién lo administra? Debe ser distinto del de desarrollo (DEC-138).

## 14. Estimación (6 iteraciones, en este orden)
1. **IT-a:** aprobar SPEC-INS-002 (D-1 a D-12) y reservar los archivos.
2. **IT-b:** servidor: `migrar` y las dos cuentas en `Anfitrion.Central`, «solo verificar», `registrar-respaldo` y `purgable_hasta` (D-9).
3. **IT-c:** empaquetador del central (servidor y portal) y la CI que lo arma.
4. **IT-d:** `instalar.sh` nueva: MySQL, servicio, proxy, certificado (de prueba en la CI), llaves del portal, clave de firma e invitaciones. CA-1 a CA-7, CA-10 y CA-12.
5. **IT-e:** actualizar y volver atrás. CA-2 y CA-8.
6. **IT-f:** respaldo remoto, restaurar y desinstalar, más el LEEME. CA-9 y CA-11.
