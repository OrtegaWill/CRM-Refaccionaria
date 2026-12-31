# Cotejo de SPEC-INS-001 (§2, §2.1, §4.1, §5, §6, §7) contra las pruebas del instalador de sucursal (IT-1181)

Acta de **solo lectura**: no se instaló ni se corrió ninguna prueba; los veredictos salen de leer los guiones y `instalador.yml` en `main`. «Cubierta» significa que existe la aserción y que un flujo de la CI la ejecuta, no que se haya visto una corrida verde. Hecha en `win-claude` el 2026-12-28. Spec: `refaccionarias-platform/docs/08-specifications/administracion/SPEC-INS-001-instalador-sucursal.md`. Las secciones §4 (parámetros) se recogen dentro de §4.1 y §5.

## 0. Cómo leer

Rutas relativas a `refaccionarias-platform/instalador/pruebas/`:

| Sigla | Guion |
|---|---|
| W | `probar-windows.ps1` |
| R | `probar-respaldo-windows.ps1` |
| M | `probar-modos-windows.ps1` |
| X | `probar-restablecer-windows.ps1` |
| D | `probar-modos-paquete-demo-windows.ps1` |
| H / I | `probar-hallazgos-windows.ps1` / `probar-inicializacion-windows.ps1` (los llama W en `:231` y `:234`) |
| L, LR, LE, LM, LX, LA | `probar-linux.sh`, `probar-respaldo-linux.sh`, `probar-existente-linux.sh`, `probar-modos-linux.sh`, `probar-restablecer-linux.sh`, `probar-autoridad-linux.sh` |

Columna **CI** (`.github/workflows/instalador.yml`):
- **Win**: trabajo `windows` (`windows-latest`), matriz Windows PowerShell 5.1 y PowerShell 7 (`:236-305`). **Win5**: solo 5.1 (M `:254-261`, X `:274-281`).
- **Ubu**: trabajo `linux` (`ubuntu-latest`), MySQL instalado y existente (`:177-231`).
- **Manual**: solo `workflow_dispatch` (`:309-370`, D y su par de Linux).
- En un pull request solo corre si toca `instalador/**`, migraciones o `instalador.yml` (`:76`, `:84-91`); Windows además no corre en borrador (`:240`). Corre todo en `main`, a diario (`:26`) y a mano.

Veredictos: **Cubierta**, **Parcial**, **Solo Linux**, **Sin prueba**, **Manual** (hay aserción, pero ningún flujo automático la ejecuta en Windows).

## 1. Matriz

Resumen: 110 filas; 70 cubiertas, 14 parciales, 12 solo Linux, 10 sin prueba, 2 solo a mano y 2 fuera de alcance.

### §2 Alcance

| # | Afirmación | Aserción (`archivo:línea`, texto) | CI | Veredicto |
|---|---|---|---|---|
| 2.01 | Paquete autocontenido `win-x64` y `linux-x64`, web compilada y migraciones | `instalador.yml:141-158` (arma ambos); W`:272` «la aplicación web responde por HTTPS (respaldo a index.html)»; W`:242` «AC1: instalación limpia» | Ubu, Win | Parcial: no se afirma que sea autocontenido (el ejecutor podría traer .NET) |
| 2.02 | Guion repetible en PowerShell y bash | W`:532` «reinstalar la misma versión no cambia archivos, proceso, certificado ni datos» | Win, Ubu | Cubierta |
| 2.03 | MySQL instalado por el guion | W`:242` (`Mysql = 'instalar'`, W`:69`) | Win | Cubierta |
| 2.04 | MySQL que ya existe, con su usuario de aplicación | Windows: solo negativas, W`:936-941`. Instalación completa: L con `--mysql existente` (`instalador.yml:218-224`) | Ubu | Solo Linux |
| 2.05 | Contraseña generada y protegida con DPAPI, fuera del repositorio | W`:355` «las contraseñas generadas están protegidas con DPAPI»; W`:340` «la contraseña de MySQL no aparece en el paquete»; W`:346` «la carpeta de secretos solo la abren SYSTEM y Administradores» | Win | Cubierta |
| 2.06 | Servicio de Windows / systemd | W`:263` «el servicio queda en inicio automático y ejecutándose»; L`:155` | Win, Ubu | Cubierta |
| 2.07 | La instalación aplica migraciones; en operación el servidor solo verifica | W`:261` «en operación normal el servidor solo verifica (ADR-014 D5)»; W`:632` «la migración nueva se aplicó» | Win | Cubierta (la primera por configuración, no por comportamiento) |
| 2.08 | Autoridad propia y certificado con nombre e IP de la red local | W`:271` «el certificado lleva el nombre y la IP» (solo `localhost` y la IP de bucle). L`:171` (nombre e IP de prueba de red) | Win, Ubu | Parcial: en Windows nunca se prueba un nombre distinto de `localhost` ni una IP de la red local |
| 2.09 | La autoridad lleva restricción de nombres crítica (N-03) | W`:289` «N-03: la autoridad lleva la restricción de nombres, crítica»; W`:303`/`:304` (admitido valida; sitio ajeno NO valida) | Win | Cubierta |
| 2.10 | La lista de nombres (rangos locales, `localhost`, IP de fuera dadas) se guarda junto a la autoridad | W`:287` «N-03: la autoridad guarda la lista de nombres que admite» (solo `-Direccion localhost`); LA`:22-32` (nombres e IP fuera de rango) | Win, Ubu | Parcial: las IP fuera de rango y varios nombres solo en Linux |
| 2.11 | Dirección que no cabe: se niega sin cambiar nada | W`:308` «N-03: una dirección que la autoridad no admite se niega…»; W`:310` «la negativa no cambia la autoridad ni el certificado» | Win | Cubierta |
| 2.12 | Autoridad anterior sin restricción: se conserva y avisa; `-RenovarAutoridad` la reemplaza | W`:324`, W`:328` | Win | Cubierta |
| 2.13 | Certificado de 730 días; se renueva al repetir el instalador en los últimos 30 | 730 días: W`:475` (tarea diaria). Renovación por el instalador (`windows/instalar.ps1:657`): ninguna | Win | Parcial: la rama de los 30 días del instalador no tiene aserción |
| 2.14 | Cada corrida muestra el vencimiento (N-04) | W`:283` «N-04: la instalación dice hasta cuándo vale el certificado» | Win | Cubierta |
| 2.15 | «Sin tarea programada de renovación» | La conducta vigente es la contraria (DEC-314): W`:458-461` afirma la tarea diaria, W`:887` que desinstalar la quita | Win | Cubierta según DEC-314; **texto de la spec desactualizado** |
| 2.16 | Kestrel por HTTPS y la web en el mismo origen | W`:268`, W`:272` | Win | Cubierta |
| 2.17 | Guion e instructivo de confianza en las PCs | W`:275` «confiar-pc.ps1: HTTPS sin advertencias»; W`:279` «rechaza un archivo con llave privada»; instructivo `LEEME.md:140-141` | Win | Cubierta (guion); el instructivo es documento, sin prueba |
| 2.18 | `migrar` y `primera-configuracion` crean organización, empresa, sucursal y administrador con contraseña temporal | W`:238`, W`:257-259` | Win | Cubierta |
| 2.19 | La contraseña temporal dura 48 horas | Ninguna en el instalador (es regla del servidor; no cotejada aquí) | — | Sin prueba (en el instalador) |
| 2.20 | Si ya estaba configurado, `primera-configuracion` no cambia nada | W`:532` (conteos en la instantánea), W`:946` «no duplica organización, empresa ni sucursal» | Win | Cubierta |
| 2.21 | El instalador muestra el código de la primera PC | W`:240` «AC4: la instalación mostró el código de activación» | Win | Cubierta |
| 2.22 | `desbloquear-usuario` documentado (DEC-101) | `LEEME.md:297` (documento) | — | Sin prueba (documental) |
| 2.23 | Catálogos del SAT en el paquete (la spec dice: paso manual, N-05) | La conducta vigente es incluirlos (DEC-252): W`:245` «AC-454-1: el paquete trae el ZIP…»; `instalador.yml:159-170` | Win, Ubu | Cubierta según DEC-252; **texto de la spec desactualizado** |
| 2.24 | Misma versión: no cambia nada | W`:532`, W`:535` | Win | Cubierta |
| 2.25 | Versión nueva: respaldo previo, migra y reinicia | W`:631` «hay respaldo previo y no está vacío»; W`:632`; W`:636` «salud tras actualizar» | Win | Cubierta |
| 2.26 | Si la migración falla, restaura | W`:644-648` («la versión volvió a la anterior», «la base restaurada conserva los datos») | Win | Cubierta |
| 2.27 | R5: lo omitido sale de lo instalado; lo dado manda | W`:200`, W`:202`, W`:628`; R`:190` | Win | Cubierta |
| 2.28 | R5: si no se pueden leer, se detiene sin cambios y los pide | W`:205`, W`:622`, W`:623` | Win | Cubierta |
| 2.29 | R5: destino conservado no disponible no detiene la actualización; avisa | Ninguna | — | Sin prueba (Windows) |
| 2.30 | R6: quedan los 3 últimos; el más reciente nunca se borra | W`:222`, W`:225`, W`:677` | Win | Cubierta |
| 2.31 | R6: una actualización fallida no borra ninguno | W`:674` «hay más de 3 respaldos previos antes de la actualización correcta» | Win | Cubierta |
| 2.32 | Los `antes-de-recuperar` y `antes-de-volver-atras` no se borran | W`:222` (nombre `antes-de-recuperar`), W`:870` «los volcados conservados no se borran» | Win | Cubierta |
| 2.33 | IN-6: antes de volver atrás vuelca la base actual e informa la ruta | W`:786-788` | Win | Cubierta |
| 2.34 | IN-6: si no se puede volcar, no restaura y queda la marca | W`:853`, W`:856` «no se tocó la base sin haberla guardado» | Win | Cubierta |
| 2.35 | DEC-214: servicio detenido y sin arranque automático, con remedio | W`:847`, W`:850`, W`:851` | Win | Cubierta |
| 2.36 | DEC-214: el arranque automático se quita **antes** de volcar (apagón a medio volcado) | Ninguna corta durante el volcado; W`:851` mira el estado final | — | Parcial |
| 2.37 | Repetir tras corregir: vuelve a volcar, restaura y deja arranque automático; lo capturado se conserva y no se mezcla | W`:863`, W`:865`, W`:867`, W`:868` | Win | Cubierta |
| 2.38 | Desinstalar conserva datos y respaldo | W`:888` «se conservan respaldos, secretos y autoridad»; datos: W`:946` (reinstalar y contar) | Win | Cubierta |
| 2.39 | Borrar todo solo si se pide de forma explícita (`-BorrarTodo` sin `-ConfirmoBorrarTodo` se niega) | Ninguna: todas las llamadas llevan los dos (`windows/desinstalar.ps1:16`) | — | **Sin prueba** (tampoco en Linux) |
| 2.40 | IN-8: borrar todo en una carpeta sin señales se niega sin tocar nada | W`:879-881` | Win | Cubierta |
| 2.41 | Borrar todo no sigue uniones ni enlaces | R`:485`, R`:486` | Win | Cubierta |

### §2.1 Respaldo programado

| # | Afirmación | Aserción | CI | Veredicto |
|---|---|---|---|---|
| 21.01 | Contenido: base, adjuntos, configuración y secretos | R`:539` (llave maestra), R`:541` (autoridad), R`:542` (datos), R`:543` (adjuntos), R`:580-581` (configuración) | Win | Cubierta |
| 21.02 | Diario a hora configurable | R`:176` «criterio 1 (Windows): … (SYSTEM, 03:15)» | Win | Cubierta |
| 21.03 | 02:00 por omisión | Ninguna sobre el valor por omisión del instalador (W`:196` es un valor que pone la propia prueba) | — | Sin prueba |
| 21.04 | Conservación 14 días y al menos 7 correctos | R`:299-301`, R`:307` | Win | Cubierta |
| 21.05 | Nombre con código de sucursal; conservación por sucursal | R`:127-128`, R`:302` | Win | Cubierta |
| 21.06 | Destino en el mismo volumen que los datos: se niega | R`:146`, R`:153`, R`:157`, R`:162`, R`:242` | Win | Cubierta |
| 21.07 | Destino en disco externo o recurso de red | Otra unidad y VHD: R`:274-277`; red solo como negativa `\\localhost\c$`, condicional (R`:159-160`) | Win | Parcial: ningún recurso de red como destino válido |
| 21.08 | Cifrado; la clave se muestra una sola vez y no queda en destino ni registros | R`:179-181`, R`:187`, R`:195`, R`:197`, R`:199`, R`:260`, R`:268` | Win | Cubierta |
| 21.09 | Ninguna contraseña ni clave en la lista de procesos | R`:561` | Win | Cubierta |
| 21.10 | Al terminar verifica que se puede descifrar y está completo; solo entonces cuenta como correcto | R`:177`, R`:200`, R`:254` verifican desde fuera; ninguna fuerza que la verificación interna (`windows/respaldo.ps1:159`) falle | Win | Parcial |
| 21.11 | Resultado por `registrar-respaldo`; destino no disponible = fallido | R`:224`, R`:239`, R`:284`; con el servidor real R`:215-216`, **con una rama que solo avisa «PENDIENTE» y sigue verde** (R`:211-213`) | Win | Cubierta (con reserva) |
| 21.12 | Restaurar en equipo nuevo con paquete, respaldo y clave, y verificar la salud | R`:536`, R`:542-548` | Win | Cubierta |
| 21.13 | Se niega con paquete más viejo o si ya hay instalación; sin clave correcta o alterado | R`:503`, R`:507`, R`:493`, R`:496` | Win | Cubierta |
| 21.14 | Alimenta el semáforo | No es del instalador | — | Fuera de alcance del cotejo |

### §4.1 Modos de instalación

| # | Afirmación | Aserción | CI | Veredicto |
|---|---|---|---|---|
| 41.01 | Modo 1: base limpia sin catálogos | D`:62`; Linux par en el flujo manual | Manual | Manual |
| 41.02 | Modo 2: limpia con catálogos, marca productiva | W`:253-255` (`ModoInstalacion = '2'`, W`:69`); D`:67`; L`:147` | Win, Ubu | Cubierta |
| 41.03 | Modo 3: demo completa; el paquete la lleva dentro | D`:39`, D`:47` | Manual | Manual |
| 41.04 | `-Modo` solo `1`, `2` o `3`; otro valor sale con 2 | M`:20-22` «AC-INS-257-01» | Win5 | Cubierta |
| 41.05 | Sin terminal y sin `-Modo`: se detiene con 2 | M`:24-25` «AC-INS-257-02» | Win5 | Cubierta |
| 41.06 | Menú sin opción por omisión que repite | LM`:85-99` | Ubu | Solo Linux |
| 41.07 | Reinstalar o actualizar no pregunta, ignora `-Modo` con aviso, no carga la demo y conserva marcas | L`:369-371` «AC-INS-257-04» | Ubu | Solo Linux |
| 41.08 | Al actualizar, el SAT se recarga solo si la marca dice «cargados» | W`:633` (marca cargados); nada para «pendientes» ni «no solicitados» | Win | Parcial |
| 41.09 | Modo 3 solo sobre base vacía | LM`:122-139` | Ubu | Solo Linux |
| 41.10 | Modo 3 no admite datos del negocio ni corre `primera-configuracion` | M`:27-28` «AC-INS-257-08» (parámetros). La omisión de `primera-configuracion`: ninguna directa | Win5 | Parcial |
| 41.11 | Marcas `tipo` y `catalogos` | D`:47`, D`:62`, D`:67` (manual); W no lee la marca. L`:147` | Ubu, Manual | Parcial en Windows |
| 41.12 | `GET /core/instalacion` y avisos en la aplicación | No es del instalador; hay `MarcaDeInstalacionPruebas.cs` y `aviso-instalacion.spec.ts` (no cotejados) | — | Fuera de alcance del cotejo |
| 41.13 | SAT falla: continúa, `pendientes`, aviso y salida 4; el reintento pasa a `cargados` | D`:74`, D`:76` (manual); L`:714-717` | Ubu, Manual | Solo Linux (en automático) |
| 41.14 | Códigos 0, 2, 3 | M`:20`, `:24`, `:27`, `:30`; X`:34`, `:40` | Win5 | Cubierta |
| 41.15 | Códigos 1 y 4 | 4: D`:74` (manual), L`:714`. 1: LX`:139` | Ubu, Manual | Solo Linux (en automático) |
| 41.16 | Restablecer: negativas (productiva, sin marca, palabra exacta) | X`:37`, X`:45` «AC-INS-257-10/11» | Win5 | Cubierta |
| 41.17 | Restablecer: respaldo verificado antes de borrar, recrea con migraciones y SAT, marca productiva | D`:54`, D`:56` (manual); LX`:139`, `:161`; real en `instalador.yml:213-217` | Ubu, Manual | Solo Linux (en automático) |

### §5 y §5.1 Validaciones y base con datos

| # | Afirmación | Aserción | CI | Veredicto |
|---|---|---|---|---|
| 5.01 | Puerto ocupado: se niega | W`:191-192` | Win | Cubierta |
| 5.02 | Sin permisos de administrador: se niega | Ninguna (`windows/instalar.ps1:95-96`) | — | Sin prueba |
| 5.03 | Sistema no soportado: se niega | Ninguna (`windows/instalar.ps1:97-98`) | — | Sin prueba |
| 5.04 | El certificado incluye nombre e IP | W`:271` | Win | Parcial (ver 2.08) |
| 5.05 | Comprobación final: salud, arranque tras reiniciar, web por HTTPS | W`:268`, W`:263` (`StartMode Auto`, sin reiniciar el equipo), W`:272`, W`:602` «el servicio vuelve solo tras caerse» | Win | Cubierta (el reinicio real no se prueba) |
| 5.06 | Base vacía sigue | W`:242`; R`:459`, R`:461` | Win | Cubierta |
| 5.07 | Vacía = sin tablas, vistas, rutinas, eventos ni disparadores | R`:460` (rutina, evento, tablas); LE (vista y rutina) | Win, Ubu | Parcial: en Windows sin vista ni disparador |
| 5.08 | Datos de otra aplicación: se niega, aun con confirmación | W`:923-924` | Win | Cubierta |
| 5.09 | «Otra aplicación» = falta `core_migracion`, `core_empresa` o `core_sucursal` | Windows solo una base con una tabla ajena; LE (core_sucursal sin historial) | Ubu | Solo Linux |
| 5.10 | Otra sucursal (código o identificador distinto): se niega | W`:925-926` | Win | Cubierta |
| 5.11 | Estructura sin ninguna sucursal = otra sucursal | LE`:209` `sin_sucursal` | Ubu | Solo Linux |
| 5.12 | Misma sucursal: avisa y solo sigue con confirmación | W`:929`, W`:945` | Win | Cubierta |
| 5.13 | La comparación no distingue mayúsculas | LE («mismo código en minúsculas») | Ubu | Solo Linux |
| 5.14 | No se puede determinar por error de conexión | W`:939` «no se pudo comprobar» | Win | Cubierta |
| 5.15 | No se puede determinar por cuenta sin `SELECT`, `EXECUTE`, `EVENT`, `TRIGGER` | LE`:220-224` | Ubu | Solo Linux |
| 5.16 | En MySQL existente se comprueba antes de crear la carpeta; negativas sin cambios en bases ni cuentas | W`:941`, W`:942` | Win | Cubierta |
| 5.17 | Configuración guardada: repetir una limpia fallida o reinstalar tras desinstalar no pide confirmación | W`:915` «D-P5», W`:972` | Win | Cubierta |
| 5.18 | Si la sucursal ya está, conserva su organización | W`:946` | Win | Cubierta |
| 5.19 | N-01: respalda antes de migrar; si falla devuelve la base y dice la ruta; el archivo no se borra | W`:956`, W`:958`, W`:959`, W`:961` | Win | Cubierta |
| 5.20 | N-01: si no puede respaldar o comprobar datos, no migra | Ninguna en la instalación nueva | — | Sin prueba |
| 5.21 | N-01: una base vacía no se respalda | Ninguna | — | Sin prueba |

### §6 Seguridad

| # | Afirmación | Aserción | CI | Veredicto |
|---|---|---|---|---|
| 6.01 | Contraseñas y llaves privadas solo en el servidor, protegidas | W`:346`, W`:355`, W`:361`, W`:463`; R`:183` | Win | Cubierta |
| 6.02 | Contraseñas y códigos fuera del registro y del entorno del servicio | W`:342`, W`:344` | Win | Cubierta |
| 6.03 | La llave de la autoridad no sale; a las PCs solo el certificado | W`:279`, W`:463` (LocalService no la lee); que viaja cifrada en el respaldo: R`:197` | Win | Cubierta |
| 6.04 | Sin secretos en el paquete | W`:336` (extensiones) y W`:340` (una contraseña). No hay analizador de secretos sobre el paquete de sucursal (el central sí, `instalador-central.yml:137`) | Win, Ubu | Parcial |
| 6.05 | Sin secretos en el repositorio | `.github/workflows/secretos.yml` (gitleaks por digest) | Ubu | Cubierta |
| 6.06 | No desactiva el cortafuegos; abre solo el puerto elegido | En `main` ninguna aserción de Windows mira la regla creada ni los perfiles; H`:107-123` (IT-1179, PR 922 fusionado) solo cubre quitar las reglas anteriores, simulado. Las aserciones sobre el cortafuegos real están **en curso** en el PR 930 (IT-1132). Linux: `probar-cortafuegos-linux.sh`, simulado | Ubu | Solo Linux (en curso para Windows) |
| 6.07 | N-02: la raíz no hereda y solo SYSTEM, Administradores y la cuenta del servicio; solo `datos` y `archivos` con escritura del servicio | W`:350`, W`:353` (quiénes, en `servidor`, `mysql`, `datos`, `registro`, `migraciones`, `wwwroot`) | Win | Parcial: no se afirma que el servicio **no** pueda escribir en programas (sí en `enlace`, W`:372`) |
| 6.08 | N-02 Linux: `registro/` en 750 | Ninguna | — | Sin prueba (Linux) |
| 6.09 | La autoridad solo admite los nombres de la sucursal | W`:304` | Win | Cubierta |

### §7 Pruebas (una fila por viñeta)

| # | Viñeta | Dónde | CI | Veredicto |
|---|---|---|---|---|
| 7.1 | Instalación limpia y reinstalación idempotente en Linux, en un contenedor | L (`instalador.yml:177-224`); corre en el ejecutor, no en un contenedor | Ubu | Cubierta (no en contenedor) |
| 7.2 | Instalación en Windows con servicio y HTTPS | W`:236-279` | Win | Cubierta |
| 7.3 | Actualización con datos: respaldo, migración y verificación | W`:625-639` (`verificar-datos` «Resultado: PASA») | Win | Cubierta |
| 7.4 | Puerto, opciones de respaldo y retención (DEC-209) | W`:194-228`, W`:613-628`, W`:677`; R`:190` | Win | Cubierta |
| 7.5 | Volcado fallido al volver atrás (DEC-214), en Linux y Windows | W`:841-871`; L`:575-598` | Win, Ubu | Cubierta (salvo 2.36) |
| 7.6 | Base con datos: cuatro casos, no comprobable y repetición, en ambos | W`:889-947`; LE`:205-247` | Win, Ubu | Cubierta (huecos en 5.07 a 5.15) |
| 7.7 | Confianza: HTTPS con la autoridad local sin advertencia | W`:275`, W`:332` | Win | Cubierta |
| 7.8 | DEC-212 en Linux y Windows: restricción crítica, sitio ajeno, dirección negada, autoridad anterior, vencimiento, respaldo antes de migrar, raíz sin herencia | W`:289`, `:304`, `:308`, `:324`, `:328`, `:283`, `:956-961`, `:350`; L y LA | Win, Ubu | Cubierta |

## 2. Huecos por gravedad

**Alta (secretos, autoridad local, respaldo cifrado, volver atrás, borrar todo). La mutación de cada uno es la que hoy no mataría ninguna prueba y debería morir (DEC-110).**

| Hueco | Ficha propuesta (una línea, sin escribir) | Mutación que debe morir |
|---|---|---|
| H1 (2.39) borrar todo sin confirmación | «IT-nnn: `-BorrarTodo` sin `-ConfirmoBorrarTodo` se niega sin tocar nada»: `probar-windows.ps1` junto a IN-8 (y `probar-linux.sh`) | Quitar la línea 16 de `windows/desinstalar.ps1` |
| H2 (21.10) la verificación interna del respaldo | «IT-nnn: un respaldo que no pasa su verificación cuenta como fallido»: `probar-respaldo-windows.ps1` | Quitar la verificación de `windows/respaldo.ps1:159` |
| H3 (2.36) orden de quitar el arranque automático | «IT-nnn: cortar durante el volcado previo a volver atrás deja el servicio sin arranque automático»: `probar-hallazgos-windows.ps1` (simulado) | Mover el paso a inicio manual después del volcado |
| H4 (2.08, 2.10) autoridad en Windows solo con `localhost` | «IT-nnn: nombres e IP de la red e IP fuera de rango en el certificado y la lista (Windows)»: `probar-windows.ps1` | Omitir del `nameConstraints` de `windows/lib/comun.ps1:720` las IP dadas fuera de los rangos, o los nombres adicionales |
| H5 (6.04) secretos en el paquete de sucursal | «IT-nnn: gitleaks sobre el paquete de sucursal desempacado, rojo si falta»: `instalador.yml`, trabajo `paquetes` | Plantar un secreto falso en `windows/lib/` |

**Media**

| Hueco | Ficha propuesta | Mutación |
|---|---|---|
| H6 (6.06) cortafuegos de Windows | Ninguna nueva: IT-1132 (PR 930) en curso | — |
| H7 (41.01, 41.03, 41.13, 41.15, 41.17) modos 1 y 3, SAT roto y restablecer real en Windows solo a mano | «IT-nnn: correr el trabajo demo de Windows en la corrida diaria o exigirlo antes de liberar»: `instalador.yml` | Quitar la marca `pendientes` al fallar el SAT |
| H8 (2.04) MySQL existente en Windows | «IT-nnn: instalación completa con `-Mysql existente` en Windows»: `probar-windows.ps1` | Saltar la creación de la cuenta de operar en MySQL existente |
| H9 (6.07) escritura del servicio en programas | «IT-nnn: LocalService sin escritura en `servidor`, `wwwroot`, `migraciones`, `mysql`, `registro`»: `probar-windows.ps1` | Dar Modify a la cuenta del servicio en la raíz |
| H10 (5.02, 5.03, 5.20, 5.21) negativas sin prueba | «IT-nnn: negativas del instalador (sin administrador, sistema, respaldo imposible antes de migrar)»: guion de Windows que no instala | Ignorar el fallo del volcado en la instalación nueva |
| H11 (2.13) renovación del instalador en los últimos 30 días | «IT-nnn: reinstalar con un certificado a 29 días lo renueva»: `probar-windows.ps1` | Quitar `windows/instalar.ps1:657` |
| H12 (21.11) rama «PENDIENTE» que queda verde | «IT-nnn: que la falta de `registrar-respaldo` sea roja»: `probar-respaldo-windows.ps1` | Quitar el comando del servidor |

**Baja:** 2.01 (autocontenido), 2.29 (destino conservado no disponible), 21.03 (02:00 por omisión), 21.07 (destino de red), 41.08 (marcas sin recarga), 6.08 (`registro/` 750 en Linux).

**Texto de la spec desactualizado** (decide el coordinador si va enmienda): N-04 «Sin tarea programada de renovación» frente a DEC-314; N-05 «paquetes sin catálogos» frente a DEC-252.

## 3. Solo se prueba en Linux y conviene probar en Windows para la fase 1 (solo Windows, DEC-335 a)

1. Reinstalar ignora `-Modo`, no carga la demo y conserva las marcas (41.07).
2. Menú de modos con terminal (41.06).
3. Modo 3 sobre base no vacía se niega (41.09).
4. SAT roto y restablecer real en la CI automática (41.13, 41.17).
5. MySQL existente con instalación completa (2.04).
6. §5.1: estructura sin sucursales, falta de historial de migraciones, mayúsculas y cuenta sin privilegios (5.09, 5.11, 5.13, 5.15).
7. Nombres e IP de red y IP fuera de rango en la autoridad (2.08, 2.10).
8. Cortafuegos (6.06; en curso).

## 4. Notas

- No se corrió ninguna prueba ni comprobación estática; no se cambió ninguna prueba, la especificación ni los flujos.
- La enmienda DEC-306 (respaldo incremental) queda fuera: la spec dice que el instalador no se regenera hasta que Ortega lo indique.
- La ficha citaba IT-1179 (PR 922) como abierto; ya está fusionado.
- `probar-modos-windows.ps1` cubre además las banderas de demo (IT-589) y el adaptador fiscal de demo (IT-591), que no son de estas secciones.
