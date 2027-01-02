# Ensayo general en Linux del paquete DEMO (IT-1417) — acta

Máquina: `lab-refax` (Ubuntu 24.04, 4 núcleos, 9 GB; disco con fsync lento). Instalación en un contenedor Ubuntu 24.04 con systemd, desechable. Sin datos sensibles en esta acta (sin contraseñas, códigos de PC, tabla de usuarios, IP ni rutas de usuario).

## Qué se ensayó
- **Paquete:** `regenerar-demo.sh --semilla 42 --fin 2026-12-30 --version 0.0.0-ensayo.1 --rids "linux-x64 win-x64"` (75 días, volumen `propuesta`). **No es puro `main`:** se generó desde `main` en `75601897d` (31-dic, 03:40 CDMX) **más** el cambio de IT-1446 (MySQL de trabajo sin fsync por confirmación), sin fusionar: commit `eabfc9f7d`, y la cabeza actual del PR 1353 es `b6c33d7ea` (solo añade el merge de `main` a ese commit). El código de la aplicación es el de `75601897d`; lo único distinto es el compose del MySQL de trabajo. Una corrida anterior **sin** ese cambio no terminó la generación en 2 h 40 min y se cortó (dato en IT-1446).
- **Resultado de la generación:** salida 0, **0 violaciones en 129 reglas**, `verificar-datos` PASA. Tiempo total **109 min** de punta a punta (compilar ~3 min, MySQL ~1,5 min, generar y validar el grueso, volcar y armar los dos paquetes el resto; no se midió por paso; otra corrida igual llegó al volcado en 53 min con la máquina menos cargada). Tamaños: linux-x64 135 304 673 bytes, win-x64 136 699 432 bytes.
- `validar-paquete-demo.sh` (IT-1413): los dos paquetes «completo e íntegro». Huellas: linux-x64 `636e39a1fef6ac75e066f764d37894e21aaa2da15b71163eaec91877913319d9`, win-x64 `661946e3c0aff8b1e515a8cd74978d8afd8031620529004f39a9de45a724d4bf`.

## Pasos
| # | Paso | Resultado | Evidencia |
|---|---|---|---|
| 1 | Regenerar los dos paquetes y validarlos | **PASA** | salida 0; 0 violaciones; validador en verde en los dos; 109 min |
| 2 | Equipo limpio: `instalar.sh --modo 3` | **PASA** | salida 0 en 154 s; la salida trae URL, huella de la autoridad, código de la primera PC y la tabla de usuarios (14 líneas de contraseña temporal, no se copian aquí) |
| 3 | Humo `humo-posinstalacion.sh --tipo demo` | **PASA** | 13 PASA, 0 FALLA, `RESULTADO: PASA` (servicio, salud, migraciones, versión 0.0.0-ensayo.1, certificado y huella, puerto de MySQL cerrado, ruta protegida 403, web con Taller, banderas de la demo) |
| 4 | Protección: repetir el paso 2 sobre la demo | **FALLA (texto)** | sale **2**, no 3, con «AVISO: --modo se ignora al reinstalar o actualizar… Faltan parámetros: --sucursal-nombre …»; **no cambió nada** (huella de /opt y puertos igual antes y después). Es el mensaje confuso de IT-1349: niega, pero por otra razón y con otro código |
| 5 | `restablecer-limpia.sh` con `RESTABLECER` | **PASA** | salida 0; marca `tipo=productiva catalogos=cargados`; terceros 76→0 y movimientos 2582→0 (ventas: no se midieron, mi consulta usó un nombre de tabla que no existe y no se repitió); un respaldo cifrado en `respaldos-previos/` |
| 6 | Restaurar ese respaldo | **PASA** (en equipo limpio) | `restaurar.sh` solo corre sin instalación: se copió el respaldo fuera, se desinstaló (paso 7) y se restauró con su clave: salida 0, terceros **76** y movimientos **2582** (iguales que antes del restablecer; ventas no medidas, igual que en el paso 5), marca `tipo=demo catalogos=cargados`, misma autoridad local; avisa del riesgo de folios repetidos |
| 7 | `desinstalar.sh --borrar-todo --confirmo-borrar-todo` | **PASA** (2 veces) | salida 0; sin servicio, sin carpeta, sin puertos a la escucha (se verificó con `ss -ltn`), también tras la restauración; «sin base»: el MySQL propio de la demo vive dentro de la carpeta, que ya no existe |
| 8 | Limpieza | **PASA** | contenedor, carpeta de salida y proyecto de Compose borrados; nada queda corriendo |
| + | `probar-modos-paquete-demo-linux.sh` (IT-488) con este paquete | **PASA** | salida 0 en 581 s: modos 1, 2 y 3, humo en la demo y tras restablecer, SAT roto (salida 4 y reintento) |

## Hallazgos
1. **Protección de la demo instalada: sale 2 con «Faltan parámetros», no 3 (IT-1349).** No cambia nada, pero el texto no dice que es una demo ni por qué se niega. Dueño propuesto: sucursal Linux → `win-claude` (DEC-344).
2. **Generar en `lab-refax` es lento** (53 a 109 min en 75 días frente a ~7 min en la Mac): `IT-1446` quita el fsync por confirmación (datos idénticos con y sin la opción en 3 días). Dueño: demo/empaquetado → `lab-refax`; decide el coordinador.
3. **Paquete Windows:** se generó y validó (íntegro) pero **no se instaló** (no hay Windows aquí); su `.zip` se armó con un `zip` local de sustitución porque `lab-refax` no tiene `zip`: conviene generar el de Windows en la Mac. Dueño: coordinador.
4. **`restaurar.sh` exige un equipo sin instalación** (comprobado en el código: se niega si ya existe el servicio o si la carpeta tiene contenido, `restaurar.sh:88-93`): para ensayar «restablecer y volver» hay que desinstalar entre medias y conservar el respaldo fuera de la carpeta (la desinstalación con `--borrar-todo` lo borra). Es el comportamiento documentado; se anota para la guía (IT-1416).

## Límites
Un solo ensayo; paquete solo de Linux instalado; en un contenedor, no en una máquina. La corrida de generación se repitió con Node 26.13.1 porque la primera falló por el Node 24 de la máquina (entorno, no producto). No se probó el preparador de PC real ni la conexión de otra PC.
