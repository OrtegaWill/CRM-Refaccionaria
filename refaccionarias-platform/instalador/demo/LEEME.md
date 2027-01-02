# Instalación de pruebas / demostración (IT-445, SPEC-DEMO-001 §6.4, §6.5, §7)

Variante del instalador que **envuelve** al real sin modificarlo (`instalador/{linux,windows,comun}` no se tocan). Instala el paquete DEMO (paquete normal + `demo/`) en un equipo limpio con una base ficticia precargada. **No usar en operación.** Guía de uso: `docs/Demo-BD/guia-instalacion-demo.md`.

## Piezas
| Archivo | Qué hace |
|---|---|
| `instalar-demo.sh` · `instalar-demo.ps1` | Verifica, se niega ante lo no DEMO, llama al instalador real con `--restaurar-base demo.sql.gz` (carga el volcado, migra, verifica), corre `verificar-datos`, comprueba la salud, ejecuta el preparador y emite el código de la PC |
| `lib/demo-comun.sh` · `lib/demo-comun.ps1` | Verificaciones (§7.1-§7.2), registro sin secretos, filtro en memoria de la salida |
| `validar-paquete-demo.sh` | Solo lectura (IT-1413): comprueba que un paquete DEMO (`.tar.gz` o `.zip`) esté completo e íntegro (archivos obligatorios, huella, manifiesto, migraciones, sin llaves ni secretos) y lista cada comprobación. Salida 0: íntegro; 1: alguna comprobación falla (líneas `FALLA`); 2: uso o falta de un programa |
| `empaquetar-demo.sh` | Paquete normal + `demo/` (volcado, manifiesto, preparador, guiones); recalcula `HUELLA`; rechaza volcado o migraciones que no coinciden con el manifiesto |
| `regenerar-demo.sh` | Un comando (IT-471: la base generada ya lleva los 17 catálogos del SAT y `manifiesto-demo.json` trae `catalogosSat`; el ZIP sigue en el paquete porque el instalador normal lo necesita y repetir su carga no cambia nada): compila, MySQL de trabajo (Compose propio, se borra), `generar`, `validar`, `volcar`, paquetes Linux y Windows, y **valida cada paquete con `validar-paquete-demo.sh` al terminarlo** (si uno no pasa, sale con **6** y borra ese paquete y su `.sha256` de `--salida`) |
| `pruebas/probar-demo-linux.sh` · `probar-demo-windows.ps1` | CP-DEMO-301 a 304 y 306; `--solo-negativas` (Linux) corre sin servidor ni MySQL |

## Contratos
- **Usa:** instalador real (`instalar.sh|ps1 … --restaurar-base`), `comando.sh|ps1 verificar-datos | codigo-primera-pc --confirmar`, el generador congelado (SPEC-DEMO-001 §6.1) y el manifiesto §6.2 (campos: `formato`, `huellaMigraciones`, `sha256Volcado`, `organizacion.*`, `sucursal.*`, `historial.*`, `usuarios[]`).
- **Preparador (§6.4):** `demo/preparador/Plataforma.Herramientas.PreparadorDemo[.exe] preparar --manifiesto <archivo>` con la configuración del servicio; salida `0|2|3|4`; la tabla de contraseñas **solo por la salida estándar**. **Pendiente (fase B, tras IT-443):** el preparador real (`PreparadorDemo/Preparador.cs`, `Preparacion/**`); mientras tanto las pruebas usan `pruebas/preparador-simulado.sh` y un exe de prueba (Windows) con el mismo contrato (CP-DEMO-305 queda para la fase B).
- Parámetros: ver `./instalar-demo.sh --ayuda`. Salida: `0` correcto, `2` uso, `3` se niega (no cambió nada), `1` falló un paso ya iniciado.

## Facturación en el sandbox (IT-591, DEC-271)
El instalador real, solo con la marca `tipo=demo`, agrega el adaptador de CFDI Express en ambiente `test` (Linux: complemento `/etc/systemd/system/<servicio>.service.d/fiscal-demo.conf`; Windows: variables en `Environment` del servicio) y reinicia si cambió; cualquier otra marca lo quita, igual que restablecer a limpia y desinstalar. Sin llave ni ruta de llave: el dueño la captura en Configuración fiscal → Proveedor. Pruebas: `instalador/pruebas/probar-modos-{linux.sh,windows.ps1}`. Guía: `docs/guia-prueba-facturacion.md`.

## Decisiones de diseño
- La carga de la base usa `--restaurar-base` del instalador real (equivale a «vaciar y cargar con la cuenta de migrar» de §7.1, sin leer secretos). Consecuencia: el instalador real no ejecuta `primera-configuracion` ni emite contraseña o código; el filtro de salida es defensa adicional. Tampoco guarda `parametros-instalacion.env`: la protección distingue por `VERSION`.
- Para reinstalar: `desinstalar.sh|ps1 --borrar-todo` y volver a instalar (la variante nunca instala encima).
- MySQL propio de la demo: `--mysql instalar` con `--mysql-puerto 3307` (el instalador real admite otro puerto).

## Trampas
- Los `.ps1` llevan BOM UTF-8 (Windows PowerShell 5.1 lee los acentos así).
- `huellaMigraciones` se calcula igual que `comun/huella.sh` sobre `migraciones/`; el paquete DEMO debe armarse del mismo commit que el volcado.
- El PR en borrador no corre Windows (DEC-109): marcarlo listo para CP-DEMO-306.

## Medidas de `regenerar-demo.sh` (IT-488, datos reales; semilla 42, `--fin 2026-12-09`, 75 días, volumen `propuesta`, servidor de 4 núcleos y 7 GB)
Una corrida contó 516 s hasta fallar al armar el paquete (la comprobación de secretos de `empaquetar-demo.sh` tomaba por secreto la clave `c_ClaveProdServ` del manifiesto; corregido en esta iteración) y lo que faltaba se midió aparte sin repetir la generación; no es una sola corrida continua.
| Paso | Tiempo |
|---|---|
| Compilación Release del generador | 49 s |
| MySQL de trabajo (Docker, imagen ya descargada) | 11 s |
| Generar el historial (los flujos reales) | 404 s |
| Validar (122 reglas, 0 violaciones) · volcar | 4 s · 6 s |
| Paquete normal linux-x64 (servidor autocontenido + web ya compilada) | 30 s |
| Preparador linux-x64 · empaquetar-demo | ~10 s · ~16 s |
| win-x64: paquete normal · preparador · empaquetar-demo | 21 s · 9 s · 9 s |
| **Total aproximado (suma de las tandas)** | **~580 s (≈ 9,7 min)**; la generación es el 70 % |
| Tamaños | |
|---|---|
| Volcado `demo.sql.gz` (41,8 MB sin comprimir) | 5,5 MB |
| Paquete normal Linux (`.tar.gz`) · Windows (`.zip`) | 60 MB · 61 MB |
| **Paquete DEMO Linux** (`.tar.gz`, 293 MB descomprimido) | **123,7 MB** |
| **Paquete DEMO Windows** (`.zip`, 305 MB descomprimido, 1 317 archivos) | **125,8 MB** |
La aplicación web usada (4,3 MB) es la compilación existente del árbol principal, no una recompilación (`--web`); con `npm ci && npm run build` el tiempo sube. El volcado trae 17 catálogos del SAT y 151 001 filas; `huellaMigraciones` coincide con `migraciones/` del paquete.

## Validación de los modos (IT-488)
`pruebas/probar-modos-paquete-demo-linux.sh` y `probar-modos-paquete-demo-windows.ps1` (en `instalador/pruebas/`) instalan con el paquete regenerado los modos 1, 2 y 3, el SAT roto (salida 4 y reintento) y restablecer a limpia. Corren en los trabajos manuales `demo-regenerada` y `demo-regenerada-windows` de `instalador.yml` (workflow_dispatch; no en cada pull request).

## Generar en macOS (IT-730)
Requisitos: Docker, dotnet, python3, gzip, openssl, tar y `sha256sum` (viene con macOS reciente), más `zip` y `unzip` si se genera el paquete de Windows (`regenerar-demo.sh` lo comprueba al empezar y sale con 2 si falta alguno). `mysqldump` es opcional: si no está en el PATH y `PLATAFORMA_DEMO_MYSQLDUMP` no está fijada, `regenerar-demo.sh` crea en su carpeta temporal un envoltorio que ejecuta el `mysqldump` del MySQL de trabajo con `docker compose exec`; el archivo de opciones (con la contraseña) viaja por la entrada estándar y no aparece en la línea de órdenes ni en el registro. Para usar otro cliente, fije `PLATAFORMA_DEMO_MYSQLDUMP=<ruta>`: se respeta tal cual. Los guiones son compatibles con bsdtar y con `wc -l` de macOS.
