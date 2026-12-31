# Cotejo de mensajes de error y códigos de salida del instalador de Windows (IT-1133)

2026-12-27 · SPEC-INS-001 §4.1, §5, §6 · `instalador/LEEME.md` · base `origin/main` efa473292. Solo lectura de código: no se ejecutó ningún guion del instalador ni se cambió nada del equipo.

## Resultado

- 145 salidas (filas): **alta 40**, media 56, baja 26, sin observación 12, no son salida propia 11.
- 36 filas salen con código 1 donde §4.1 y el LEEME piden 2 (uso) o 3 (se niega sin cambiar nada). Es un solo defecto de origen: `Fallar` hace `throw` (`lib/comun.ps1:12`). `linux/instalar.sh` sí usa 2 para los parámetros (líneas 82 a 136).
- Secretos: ningún texto de error de estos guiones interpola una contraseña, el contenido de un archivo de credenciales ni la cadena de conexión. Ver «Secretos» (un riesgo condicional sin comprobar).

## Método y conteo (AC-1133-1)

Desde la raíz del repositorio, en Git Bash; `P=refaccionarias-platform/instalador/windows`:

```bash
git grep -nE "(Fallar|Rechazar-Destino) +[\"'\$]|(^|[^A-Za-z-])throw([^A-Za-z-]|\$)|(^|[^A-Za-z-])exit +([1-9]|\`?\\\$)" -- \
  $P/instalar.ps1 $P/desinstalar.ps1 $P/confiar-pc.ps1 $P/renovar-certificado.ps1 $P/lib/comun.ps1 | wc -l
```

Conteo: **145** (instalar 106, comun 24, desinstalar 5, confiar-pc 5, renovar-certificado 5). Incluye líneas que no son salida propia (definición de `Fallar`, excepciones atrapadas, paso del código de otro proceso), marcadas `n/a`, para que filas y búsqueda coincidan.

No cuenta la búsqueda (no son llamadas escritas en el guion): errores de enlace de parámetros de PowerShell y errores no atrapados de cmdlets con `$ErrorActionPreference = 'Stop'` (por ejemplo `New-Service`, `Copy-Item`, `Register-ScheduledTask`). `lib/cifrado.ps1` (lo carga `instalar.ps1`) queda fuera del alcance de la ficha y **no se cotejó**.

### Códigos de salida: cómo se comprobó

Con un guion de prueba propio (no el instalador) que repite la forma de los parámetros y un `throw`, en Windows PowerShell 5.1, `-NoProfile -NonInteractive -File`: `throw` no atrapado, falta del obligatorio, valor no numérico, valor fuera de `ValidateSet` y parámetro inexistente salen **todos con 1**. PowerShell 7 no está en esta PC: sin comprobar. Que las líneas de `instalar.ps1` lleguen sin atrapar se dedujo del código (el `try` de la línea 597 no tiene `catch`).

## Cómo leer la tabla

- Código: el que sale hoy; `del hijo` = el de otro proceso; `—` = no sale.
- «Cambió»: si el mensaje dice si el instalador cambió algo. «LEEME»: `sí` = hay entrada en «Recuperación» para ese caso; `otra secc.` = lo trata otra sección. No se cuenta como entrada la genérica «Falló la instalación limpia» (LEEME 330).
- «§4.1»: se aplica a `instalar.ps1` (y a `comun.ps1` cuando la llama); en los otros guiones, `n/a`. Para las negativas de la base (323 a 329) el 3 esperado vale con `-Mysql existente`; con `instalar` MySQL ya quedó instalado.
- Gravedad: **alta** = deja al operador sin salida o contradice el LEEME o la especificación (incluye el código equivocado); **media** = falta la acción; **baja** = falta decir la causa o si cambió algo. La cita de cada alta va entre corchetes.
- Las columnas de calificación son juicio de lectura; el texto y la línea salen del código (recortado a 120).

## Tabla

| archivo:línea | código | texto | causa | acción | cambió | LEEME | §4.1 | gravedad | nota |
|---|---|---|---|---|---|---|---|---|---|
| instalar.ps1:83 | 2 | `` -Modo debe ser 1, 2 o 3 (dado: '$ModoInstalacion') `` | sí | sí | no | otra secc. | sí | baja |  |
| instalar.ps1:90 | 2 | `` Faltan parámetros: $($faltan -join ' ') (use Get-Help) `` | sí | sí | no | no | sí | baja |  |
| instalar.ps1:91 | 2 | `` -PreciosConImpuesto debe ser si o no `` | sí | sí | no | no | sí | baja |  |
| instalar.ps1:96 | 1 | `` Se necesitan permisos de administrador: abra PowerShell con "Ejecutar como administrador". `` | sí | sí | no | no | no (debe 3) | alta [C3] |  |
| instalar.ps1:98 | 1 | `` Sistema no soportado: este paquete es para Windows 10, Windows Server 2016 o posterior, de 64 bits. `` | sí | parcial | no | no | no (debe 3) | alta [C3] | no dice qué equipo detectó |
| instalar.ps1:100 | 1 | `` -Puerto no es válido. `` | parcial | no | no | no | no (debe 2) | alta [C2] |  |
| instalar.ps1:101 | 1 | `` -Moneda debe ser un código de tres letras mayúsculas (ISO 4217). `` | sí | sí | no | no | no (debe 2) | alta [C2] |  |
| instalar.ps1:102 | 1 | `` -NombreServicio: letras y números (2 a 25). `` | parcial | sí | no | no | no (debe 2) | alta [C2] |  |
| instalar.ps1:103 | 1 | `` -BaseDatos: letras, números y guion bajo. `` | parcial | sí | no | no | no (debe 2) | alta [C2] |  |
| instalar.ps1:104 | 1 | `` -Carpeta debe ser una ruta absoluta sin espacios (por ejemplo C:\Plataforma). `` | parcial | sí | no | no | no (debe 2) | alta [C2] |  |
| instalar.ps1:106 | 1 | `` -RespaldoHora debe ser HH:MM (24 horas). `` | parcial | sí | no | no | no (debe 2) | alta [C2] |  |
| instalar.ps1:107 | 1 | `` -RespaldoDias debe ser un número de 1 a 3650. `` | parcial | sí | no | no | no (debe 2) | alta [C2] |  |
| instalar.ps1:108 | 1 | `` -RestaurarBase: no existe $RestaurarBase `` | sí | no | no | no | no (debe 2) | alta [C2] |  |
| instalar.ps1:113 | 1 | `` -RespaldoDestino debe ser una ruta absoluta (unidad o recurso de red). `` | parcial | sí | no | no | no (debe 2) | alta [C2] |  |
| instalar.ps1:114 | 1 | `` -RespaldoDestino tiene caracteres que no se admiten. `` | parcial | no | no | no | no (debe 2) | alta [C2] |  |
| instalar.ps1:123 | 1 | `` -Direccion: '$d' no es un nombre ni una IP. `` | sí | parcial | no | no | no (debe 2) | alta [C2] |  |
| instalar.ps1:126 | 1 | `` -Direccion está vacía. `` | sí | no | no | no | no (debe 2) | alta [C2] |  |
| instalar.ps1:134 | 1 | `` Esto no es la carpeta de un paquete del instalador para Windows. `` | sí | no | no | no | no (debe 3) | alta [C3] |  |
| instalar.ps1:138 | 1 | `` El paquete está alterado o incompleto (la huella no coincide). `` | sí | no | no | no | no (debe 3) | alta [C3] |  |
| instalar.ps1:152 | 1 | `` La versión $version ya está instalada pero con otro contenido. Cambie el número de versión del paquete. `` | sí | sí | no | otra secc. | no (debe 3) | alta [C3] |  |
| instalar.ps1:167 | 1 | `` La marca $marcaActualizacion está incompleta: no se sabe a qué versión volver. Ver LEEME, sección Recuperación. `` | sí | parcial | no | no | no (debe 3) | alta [C5] | remite a «Recuperación», que no trata una marca incompleta |
| instalar.ps1:178 | 2 | `` -RestaurarBase solo admite -Modo 3 (o ningún modo). `` | sí | sí | no | no | sí | baja |  |
| instalar.ps1:182 | 2 | `` El modo 3 trae su propia organización: no admite -$k (datos del negocio). `` | sí | sí | no | no | sí | baja |  |
| instalar.ps1:193 | 3 | `` Entrada cerrada: no se cambió nada. `` | sí | no | sí | otra secc. | sí | media |  |
| instalar.ps1:197 | 2 | `` Indique -Modo 1\|2\|3 (no hay consola para preguntar). `` | sí | sí | no | otra secc. | sí | baja |  |
| instalar.ps1:211 | 2 | `` El modo 3 trae su propia organización: no admite -$k (datos del negocio). `` | sí | parcial | no | otra secc. | sí | media |  |
| instalar.ps1:212 | 2 | `` El modo 3 no admite -$k. `` | sí | parcial | no | otra secc. | sí | media |  |
| instalar.ps1:217 | 3 | `` ERROR: este paquete no trae la demo (carpeta demo\). No se cambió nada. `` | sí | no | sí | otra secc. | sí | media |  |
| instalar.ps1:221 | del hijo | `` exit $LASTEXITCODE `` | — | — | — | — | del hijo | n/a | devuelve el código de instalar-demo (guion fuera del alcance) |
| instalar.ps1:235 | 1 | `` $($c[1]) vale '$($c[2])' (dado u omitido) pero esta instalación usa '$g' ($parametrosGuardados). Repita con $($c[1]) $g… `` | sí | sí | sí | sí | no (debe 3) | alta [C3] |  |
| instalar.ps1:241 | 1 | `` DEC-209 (R5): no se pueden leer las opciones instaladas ($parametrosGuardados). Repita dando: $($instaladas.Faltan)$($i… `` | sí | sí | sí | sí | no (debe 3) | alta [C3] |  |
| instalar.ps1:262 | 1 | `` -SucursalCodigo: de 1 a 7 letras o números, sin espacios ni signos (el prefijo de los folios lo lleva). `` | sí | sí | no | no | no (debe 2) | alta [C2] |  |
| instalar.ps1:268 | 1 | `` Fallar $Mensaje } `` | sí | parcial | no | no | no (debe 3) | alta [C3] | $Mensaje = textos de 273, 278 y 280 (instalación nueva o destino dado) |
| instalar.ps1:273 | 1 | `` -RespaldoDestino: $RespaldoDestino no existe. Conecte primero el disco o el recurso de red. `` | sí | sí | no | otra secc. | no (debe 3) | alta [C3] |  |
| instalar.ps1:278 | 1 | `` -RespaldoDestino: no se puede escribir en $RespaldoDestino. `` | sí | parcial | no | otra secc. | no (debe 3) | alta [C3] |  |
| instalar.ps1:280 | 1 | `` -RespaldoDestino: $RespaldoDestino está en el mismo volumen que los datos ($Carpeta). Un respaldo ahí no protege contra… `` | sí | sí | no | otra secc. | no (debe 3) | alta [C3] |  |
| instalar.ps1:287 | 1 | `` El puerto $Puerto está ocupado por otro programa. Elija otro con -Puerto. `` | sí | sí | no | otra secc. | no (debe 3) | alta [C3] |  |
| instalar.ps1:295 | 1 | `` N-03 (DEC-212): la autoridad local de esta instalación no admite $($faltanCa -join ' ') (admite: $(([IO.File]::ReadAllL… `` | sí | sí | sí | sí | no (debe 3) | alta [C3] |  |
| instalar.ps1:319 | 3 | `` ERROR: el modo 3 (demostración) solo se instala sobre una base vacía y la base '$BaseDatos' tiene datos (o no se pudo c… `` | sí | no | sí | otra secc. | sí | media | no dice qué hacer (usar otra base) |
| instalar.ps1:323 | 1 | `` SPEC-INS-001 §5.1: la base '$BaseDatos' tiene datos de otra aplicación; no se instala sobre ella. $sinCambios Elija una… `` | sí | sí | sí | otra secc. | no (debe 3) | alta [C3] | código 3 esperado con -Mysql existente; con «instalar» ya se cambió el equipo |
| instalar.ps1:324 | 1 | `` SPEC-INS-001 §5.1: la base '$BaseDatos' tiene datos de otra sucursal (no coinciden el código '$SucursalCodigo' y el ide… `` | sí | sí | sí | otra secc. | no (debe 3) | alta [C3] |  |
| instalar.ps1:326 | 1 | `` SPEC-INS-001 §5.1: la base '$BaseDatos' ya tiene datos de esta sucursal (código '$SucursalCodigo' y mismo identificador… `` | sí | sí | sí | otra secc. | no (debe 3) | alta [C3] |  |
| instalar.ps1:329 | 1 | `` SPEC-INS-001 §5.1: no se pudo comprobar qué tiene la base '$BaseDatos' (error de conexión o una cuenta sin permiso para… `` | parcial | sí | sí | no | no (debe 3) | alta [C3] | «indeterminada»: no distingue error de conexión de falta de permisos |
| instalar.ps1:341 | 1 | `` Faltan mysql.exe y mysqldump.exe (cliente de MySQL 8.4): agréguelos al PATH o use -MysqlBin. `` | sí | sí | no | no | no (debe 3) | alta [C3] |  |
| instalar.ps1:345 | 1 | `` SPEC-INS-001 §5.1: para comprobar qué tiene la base '$BaseDatos' antes de instalar use -MysqlAdminUsuario y la variable… `` | sí | sí | sí | otra secc. | no (debe 3) | alta [C3] |  |
| instalar.ps1:439 | 1 | `` No se pudo leer la lista de privilegios del servicio ${Servicio}: $($r.Salida) `` | parcial | no | no | no | sí | media |  |
| instalar.ps1:446 | 1 | `` No se pudo fijar la lista de privilegios del servicio ${Servicio}: $($r.Salida) `` | parcial | no | no | no | sí | media |  |
| instalar.ps1:447 | 1 | `` La lista de privilegios del servicio $Servicio no quedó como se fijó. `` | sí | no | no | no | sí | media |  |
| instalar.ps1:455 | 1 | `` No existe $PaqueteMysql `` | sí | no | no | no | sí | media |  |
| instalar.ps1:466 | 1 | `` No se pudo descargar MySQL. Sin internet, use -PaqueteMysql con el archivo $($d.Archivo). `` | sí | sí | no | otra secc. | sí | baja |  |
| instalar.ps1:481 | 1 | `` A MySQL le falta el Visual C++ Redistributable 2015-2022 (x64) de Microsoft. Instálelo y vuelva a correr el instalador. `` | sí | sí | no | no | sí | baja |  |
| instalar.ps1:491 | 1 | `` IN-4: está la marca $pendiente pero MySQL ya tiene la base '$BaseDatos' ($ddir\$BaseDatos); no se rehace su carpeta de … `` | sí | parcial | sí | sí | sí | media |  |
| instalar.ps1:500 | 1 | `` IN-4: no se pudo rehacer la carpeta de datos de MySQL: $($_.Exception.Message) `` | sí | no | no | sí | sí | media |  |
| instalar.ps1:512 | 1 | `` No se pudo inicializar MySQL: $($r.Salida) `` | parcial | no | no | no | sí | media |  |
| instalar.ps1:518 | 1 | `` No se pudo registrar el servicio de MySQL: $($r.Salida) `` | parcial | no | no | no | sí | media |  |
| instalar.ps1:533 | 1 | `` MySQL no arrancó (ver datos\mysql-error.log). `` | parcial | parcial | no | parcial | sí | media |  |
| instalar.ps1:539 | 1 | `` No se pudo proteger la cuenta administradora de MySQL: $($r.Salida) `` | parcial | no | no | no | sí | media |  |
| instalar.ps1:550 | 1 | `` Para preparar la base y sus dos cuentas (operar y migrar) en un MySQL existente, o para pasar una instalación de una so… `` | sí | sí | no | otra secc. | sí | baja |  |
| instalar.ps1:555 | 1 | `` No se pudo conectar a MySQL como administrador: $($v.Salida) `` | parcial | no | no | sí | sí | media |  |
| instalar.ps1:556 | 1 | `` Se necesita MySQL 8.4; el servidor responde $($v.Salida). `` | sí | parcial | no | no | sí | media |  |
| instalar.ps1:558 | 1 | `` IN-5: no se pudo leer partial_revokes de este MySQL; no se cambió nada. `` | sí | no | sí | no | sí | media |  |
| instalar.ps1:563 | 1 | `` IN-5: no se pudieron leer los privilegios de la cuenta de operar; no se cambió nada. `` | sí | no | sí | no | sí | media |  |
| instalar.ps1:572 | 1 | `` IT-093: no se pudo comprobar si la cuenta '$($par[0])' ya existe; no se cambió nada en MySQL. `` | sí | no | sí | no | sí | media |  |
| instalar.ps1:575 | 1 | `` IT-093: la cuenta '$($par[0])' ya existe en este MySQL y su contraseña no es la de esta instalación. No se cambió ni la… `` | sí | sí | sí | sí | sí | ninguna |  |
| instalar.ps1:591 | 1 | `` No se pudo crear la base ni las cuentas de la aplicación: $($r.Salida) `` | parcial | no | no | no | sí | media |  |
| instalar.ps1:593 | 1 | `` La cuenta de migrar no puede conectarse a '$BaseDatos': $($r.Salida) `` | parcial | no | no | no | sí | media |  |
| instalar.ps1:599 | 1 | `` El puerto $MysqlPuerto (MySQL) está ocupado. Use -MysqlPuerto. `` | sí | sí | no | no | sí | baja |  |
| instalar.ps1:612 | 1 | `` MySQL no arrancó tras fijar sus privilegios (ver datos\mysql-error.log). `` | parcial | parcial | no | parcial | sí | media |  |
| instalar.ps1:617 | 1 | `` Faltan mysql.exe y mysqldump.exe (cliente de MySQL 8.4): agréguelos al PATH o use -MysqlBin. `` | sí | sí | no | otra secc. | sí | baja |  |
| instalar.ps1:739 | 1 | `` No se pudo fijar la cuenta del servicio: $($r.Salida) `` | parcial | no | no | no | sí | media |  |
| instalar.ps1:742 | 1 | `` No se pudo fijar la recuperación del servicio: $($r.Salida) `` | parcial | no | no | no | sí | media |  |
| instalar.ps1:814 | 1 | `` Falta $d y no está en $previa. `` | sí | no | no | parcial | sí | media |  |
| instalar.ps1:848 | 1 | `` Se restauró la versión $versionInstalada pero no se pudo leer partial_revokes para devolver sus privilegios a la cuenta… `` | sí | sí | parcial | sí | sí | baja |  |
| instalar.ps1:851 | 1 | `` Se restauró la versión $versionInstalada pero no se pudo devolver a la cuenta de operar los privilegios de una sola cue… `` | sí | sí | parcial | sí | sí | baja |  |
| instalar.ps1:854 | 1 | `` Se restauró la versión $versionInstalada pero no se pudieron reajustar los privilegios de la cuenta de operar; el servi… `` | sí | sí | parcial | sí | sí | baja |  |
| instalar.ps1:867 | 1 | `` No se pudo detener el servicio; no se restauró nada. Ver LEEME, sección Recuperación. `` | sí | sí | sí | parcial | sí | ninguna |  |
| instalar.ps1:868 | 1 | `` No se pudo quitar el arranque automático del servicio; no se volcó ni se restauró nada. El servicio quedó detenido: no … `` | sí | sí | sí | sí | sí | ninguna |  |
| instalar.ps1:874 | 1 | `` No se pudo volcar la base actual antes de $texto; no se restauró nada y la marca $marcaActualizacion sigue. El servicio… `` | sí | sí | sí | sí | sí | ninguna |  |
| instalar.ps1:883 | 1 | `` No se pudieron restaurar los archivos de la versión anterior (están en $Carpeta\previa). Ver LEEME, sección Recuperació… `` | sí | sí | no | sí | sí | baja |  |
| instalar.ps1:884 | 1 | `` No está el respaldo previo $Respaldo; no se tocó la base. Ver LEEME, sección Recuperación. `` | sí | parcial | sí | no | sí | alta [C6] | sin respaldo previo no hay salida descrita |
| instalar.ps1:885 | 1 | `` No se pudo restaurar la base. El respaldo está en $Respaldo; ver LEEME, sección Recuperación. `` | sí | sí | no | sí | sí | baja | no dice que el servicio quedó detenido (LEEME 337) |
| instalar.ps1:892 | 1 | `` H2: se restauró, pero la versión anterior no responde, y NO se pudo dejar el servicio detenido y sin arranque automátic… `` | sí | sí | sí | sí | sí | ninguna |  |
| instalar.ps1:893 | 1 | `` H2: se restauró, pero la versión anterior no responde. El servicio quedó DETENIDO y sin arranque automático, y la marca… `` | sí | sí | sí | sí | sí | ninguna |  |
| instalar.ps1:896 | 1 | `` Fallar $Mensaje `` | sí | parcial | sí | sí | sí | media | $Mensaje = textos de 1183 y 1190 (actualización fallida o recuperada) |
| instalar.ps1:925 | del hijo | `` exit `$codigo `` | — | — | — | — | del hijo | n/a | línea del comando.ps1 generado: devuelve el código del servidor (sin texto propio) |
| instalar.ps1:957 | 1 | `` No se marcó la base como demo porque esta corrida no comprobó que estuviera vacía (no se fija el tipo sobre datos ajeno… `` | sí | no | no | no | sí | media |  |
| instalar.ps1:958 | 1 | `` No se pudo marcar la base como demostración. `` | parcial | no | no | no | sí | media |  |
| instalar.ps1:992 | 1 | `` N-01 (DEC-212): no se pudo comprobar si la base '$BaseDatos' tiene datos; no se migró nada. `` | sí | no | sí | no | sí | media |  |
| instalar.ps1:996 | 1 | `` N-01 (DEC-212): la base '$BaseDatos' ya tiene datos y no se pudo respaldar antes de migrar; no se migró nada. `` | sí | no | sí | no | sí | media |  |
| instalar.ps1:1003 | 1 | `` Las migraciones fallaron. Corrija la causa y vuelva a correr el instalador (es repetible). `` | parcial | sí | no | parcial | sí | baja |  |
| instalar.ps1:1004 | 1 | `` Las migraciones fallaron y no se pudo devolver la base a como estaba. Su respaldo está en $r; ver LEEME, sección Recupe… `` | sí | sí | sí | sí | sí | ninguna |  |
| instalar.ps1:1006 | 1 | `` Las migraciones fallaron; la base '$BaseDatos' se devolvió a como estaba antes de migrar (respaldo: $r). Corrija la cau… `` | sí | sí | sí | sí | sí | ninguna |  |
| instalar.ps1:1011 | 1 | `` No se pudo comprobar si la sucursal ya está en la base; no se creó la configuración inicial. `` | sí | no | sí | no | sí | media |  |
| instalar.ps1:1022 | 1 | `` No se pudo crear la configuración inicial (código $rc); vea el mensaje del servidor. `` | parcial | no | no | no | sí | media |  |
| instalar.ps1:1106 | 1 | `` Hay un respaldo en curso desde hace más de 30 minutos. Espere a que termine y repita. `` | sí | sí | no | no | sí | baja |  |
| instalar.ps1:1126 | 1 | `` La base '$BaseDatos' no está vacía (tiene tablas, vistas, rutinas, eventos o disparadores): no se restaura encima de da… `` | sí | sí | sí | otra secc. | sí | ninguna |  |
| instalar.ps1:1127 | 1 | `` No se pudo comprobar si la base '$BaseDatos' está vacía; no se tocó. `` | sí | no | sí | otra secc. | sí | media |  |
| instalar.ps1:1128 | 1 | `` No se pudo cargar la base de datos del respaldo. `` | parcial | no | no | otra secc. | sí | media |  |
| instalar.ps1:1138 | 1 | `` No se pudo subir la época de sincronización (nueva-epoca); el servicio no se arrancó. Corrija la causa y repita la rest… `` | sí | sí | parcial | otra secc. | sí | baja |  |
| instalar.ps1:1141 | 1 | `` El servidor no arrancó sano o la verificación falló. Corrija la causa y vuelva a correr el instalador (es repetible). `` | parcial | sí | no | sí | sí | baja |  |
| instalar.ps1:1151 | 1 | `` La verificación falló. `` | no | no | no | no | sí | media | la causa solo sale, si sale, en las líneas previas de Verificar-Instalacion |
| instalar.ps1:1159 | 1 | `` No se pudo hacer el respaldo previo; no se cambió nada. `` | parcial | no | sí | otra secc. | sí | media | dice «no se cambió nada», pero ya se cambiaron configuración, permisos o certificado; no dice si el servicio volvió a arrancar |
| instalar.ps1:1188 | 1 | `` No está el respaldo previo $respaldoMarca; no se tocó nada. Ver LEEME, sección Recuperación. `` | sí | parcial | sí | no | sí | alta [C6] | sin respaldo previo no hay salida descrita |
| instalar.ps1:1199 | 1 | `` El servicio no volvió sano tras ajustar la facturación de la demo (IT-591). Vea el visor de eventos. `` | sí | parcial | no | no | sí | media |  |
| instalar.ps1:1224 | 1 | `` El servidor no entregó el código (ver su mensaje). Repita con: $Carpeta\comando.ps1 codigo-primera-pc --nombre ... --ti… `` | parcial | parcial | no | otra secc. | sí | alta [C4] | corta antes de mostrar la clave de recuperación y no lo dice; tampoco dice que la instalación ya quedó hecha |
| instalar.ps1:1263 | 4 | `` exit 4 `` | sí | sí | parcial | otra secc. | sí | baja |  |
| desinstalar.ps1:15 | 1 | `` ERROR: se necesitan permisos de administrador. `` | sí | no | no | no | n/a | media |  |
| desinstalar.ps1:16 | 1 | `` ERROR: -BorrarTodo borra la base y los respaldos; confírmelo con -ConfirmoBorrarTodo. `` | sí | sí | no | otra secc. | n/a | baja |  |
| desinstalar.ps1:17 | 1 | `` ERROR: -Carpeta debe ser una ruta absoluta sin espacios. `` | sí | parcial | no | no | n/a | media |  |
| desinstalar.ps1:25 | 1 | `` ERROR (IN-8): $Carpeta no parece una instalación de la plataforma (no tiene configuracion\parametros-instalacion.env ni… `` | sí | sí | sí | otra secc. | n/a | ninguna |  |
| desinstalar.ps1:56 | 1 | `` throw }; Start-Sleep -Seconds 2 } `` | no | no | no | no | n/a | alta [C7] | relanza el error crudo tras quitar ya servicios, tareas y regla; sin texto ni remedio |
| confiar-pc.ps1:18 | 1 | `` Se necesitan permisos de administrador: abra PowerShell con "Ejecutar como administrador". `` | sí | sí | no | otra secc. | n/a | baja |  |
| confiar-pc.ps1:19 | 1 | `` No existe $Archivo `` | sí | no | no | no | n/a | media |  |
| confiar-pc.ps1:22 | 1 | `` El certificado no es una autoridad; no se instala. `` | sí | no | sí | otra secc. | n/a | media |  |
| confiar-pc.ps1:27 | 1 | `` La huella no coincide con la esperada; no se instala. `` | sí | no | sí | otra secc. | n/a | media |  |
| confiar-pc.ps1:30 | 1 | `` Cancelado. `` | parcial | no | no | no | n/a | baja | cancelación pedida por la persona |
| renovar-certificado.ps1:21 | 1 | `` ERROR: se necesitan permisos de administrador. `` | sí | no | no | no | n/a | media |  |
| renovar-certificado.ps1:31 | 1 | `` Falta $f; corra el instalador. No se tocó nada. `` | sí | sí | sí | no | n/a | ninguna |  |
| renovar-certificado.ps1:40 | 1 | `` No se puede renovar: falta $f (quedan $quedan días). El certificado vigente no se tocó. `` | sí | no | sí | otra secc. | n/a | media |  |
| renovar-certificado.ps1:44 | 1 | `` No se pudieron leer los nombres del certificado vigente (quedan $quedan días). No se tocó nada. `` | sí | no | sí | no | n/a | media |  |
| renovar-certificado.ps1:58 | 1 | `` exit 1 `` | parcial | no | no | otra secc. | n/a | media |  |
| lib/comun.ps1:12 | — | `` ERROR: $Texto `` | — | — | — | — | — | n/a | definición de Fallar (no es una salida propia) |
| lib/comun.ps1:46 | 1 | `` Un valor tiene caracteres de control: no se acepta. `` | parcial | no | no | no | sí | media |  |
| lib/comun.ps1:54 | 1 | `` -ClavePublicaVersiones: '$Archivo' no existe o no es una clave pública ECDSA P-256 (PEM). No se cambió nada. `` | sí | parcial | sí | otra secc. | no (debe 2) | alta [C2, C8] | instalar.ps1:683 la llama después de cambiar el equipo: «No se cambió nada» sería falso ahí |
| lib/comun.ps1:56 | 1 | `` -ClavePublicaVersiones: $Archivo trae una llave PRIVADA. Esa se queda en el central; aquí va solo la pública. No se cam… `` | sí | sí | sí | otra secc. | no (debe 2) | alta [C2, C8] | igual que 54 (llamada de instalar.ps1:683) |
| lib/comun.ps1:62 | — | `` encabezado `` | — | — | — | — | — | n/a | excepción atrapada en la misma función (no llega al operador) |
| lib/comun.ps1:65 | 1 | `` -ClavePublicaVersiones: '$Archivo' no existe o no es una clave pública ECDSA P-256 (PEM). No se cambió nada. `` | sí | parcial | sí | otra secc. | no (debe 2) | alta [C2, C8] | igual que 54 (llamada de instalar.ps1:683) |
| lib/comun.ps1:83 | 1 | `` No se pudieron fijar los permisos de $Ruta`: $($r.Salida) `` | parcial | no | no | no | sí | media |  |
| lib/comun.ps1:108 | 1 | `` throw new IOException("No se pudo abrir una ruta sin seguir enlaces (error de Windows " + e + ")."); } `` | parcial | no | no | no | n/a | media |  |
| lib/comun.ps1:113 | 1 | `` throw new IOException("No se pudo leer la información de una ruta."); } `` | parcial | no | no | no | n/a | media |  |
| lib/comun.ps1:125 | 1 | `` throw new IOException("Se esperaba una carpeta."); } `` | parcial | no | no | no | n/a | media |  |
| lib/comun.ps1:127 | — | `` throw; } `` | — | — | — | — | — | n/a | relanza la excepción (sin texto propio) |
| lib/comun.ps1:172 | 1 | `` $Ruta es un enlace o unión, no una carpeta o archivo normal. No se tocó nada; revísela a mano. `` | sí | sí | sí | otra secc. | sí | ninguna |  |
| lib/comun.ps1:212 | 1 | `` Copia: el destino '$Rel' cambió a un enlace mientras se copiaba; no se siguió. `` | sí | no | parcial | no | n/a | media |  |
| lib/comun.ps1:307 | 1 | `` La suma SHA-256 de $(Split-Path $Archivo -Leaf) no coincide con la esperada; no se usa. `` | sí | no | sí | otra secc. | sí | media |  |
| lib/comun.ps1:321 | 1 | `` El archivo contiene una llave privada. Copie solo el certificado público. `` | sí | sí | no | otra secc. | n/a | baja |  |
| lib/comun.ps1:323 | 1 | `` El archivo no es un certificado válido en formato PEM. `` | sí | no | no | no | n/a | media |  |
| lib/comun.ps1:441 | — | `` throw new IOException("No se pudo abrir " + ruta + " (error " + Marshal.GetLastWin32Error() + ")"); `` | parcial | no | no | no | — | n/a | atrapada por Mismo-Volumen: el operador ve «mismo volumen» (causa engañosa) |
| lib/comun.ps1:444 | — | `` throw new IOException("No se pudo resolver " + ruta); `` | parcial | no | no | no | — | n/a | igual que 441 |
| lib/comun.ps1:454 | — | `` throw new IOException("No se pudo ubicar el volumen de " + rutaFinal); `` | parcial | no | no | no | — | n/a | igual que 441 |
| lib/comun.ps1:485 | — | `` No existe ninguna parte de la ruta $Ruta `` | sí | no | no | no | — | n/a | igual que 441 |
| lib/comun.ps1:497 | — | `` No se pudo resolver el volumen de $Ruta `` | sí | no | no | no | — | n/a | igual que 441 |
| lib/comun.ps1:682 | — | `` No está el respaldo previo recién hecho: $Recien `` | sí | no | no | no | — | n/a | atrapada en instalar.ps1:1177; sale como aviso |
| lib/comun.ps1:791 | 1 | `` La lista de nombres del certificado del servidor está vacía. `` | sí | no | no | no | sí | media |  |
| lib/comun.ps1:806 | 1 | `` La autoridad local vence el $($Autoridad.NotAfter.ToUniversalTime().ToString('yyyy-MM-dd')), antes de los $Dias días de… `` | sí | sí | no | otra secc. | sí | baja |  |

## Citas de las filas altas (AC-1133-2)

- **C2** (LEEME 111; SPEC §4.1.7 «2 uso (parámetros)»): «| 2 | uso (parámetros o modo inválidos, sin terminal) |».
- **C3** (LEEME 112; SPEC §4.1.7): «| 3 | se niega sin cambiar nada (modo 3 sobre base con datos, paquete sin `demo/`, entrada cerrada en el menú) |».
- **C4** (LEEME 97): «ese error corta antes de mostrarla [la clave de recuperación]. Si en esa corrida se programó el respaldo por primera vez […] la clave no se mostró y repetir el instalador tampoco la muestra». El mensaje de 1224 no lo dice.
- **C5** (LEEME 338): «No borre la marca a mano salvo en la recuperación manual de arriba». No hay caso para una marca incompleta, y 167 remite ahí.
- **C6** (LEEME 337): «El respaldo está en `<carpeta>/respaldos/` y los archivos anteriores en `<carpeta>/previa/`». No hay caso para un respaldo que falta, y 884 y 1188 remiten ahí.
- **C7** (LEEME 304): «Para borrar todo, incluida la base, hay que pedirlo y confirmarlo». Ni ahí ni en «Recuperación» se dice qué hacer si el borrado falla a medias.
- **C8** (LEEME 240): «El instalador rechaza, sin cambiar nada, un archivo con la llave privada o que no sea una pública ECDSA P-256». En `instalar.ps1:683` esos textos pueden salir después de cambiar el equipo.

## (a) Mensajes del LEEME que no existen en el código

- Ninguno falta. Se buscaron los textos citados en LEEME 97, 188, 331, 339, 340, 343, 344 y 347.
- LEEME 347 («La cuenta ya existe y su contraseña no es la de esta instalación») no es literal: `instalar.ps1:575` dice «la cuenta '…' ya existe en este MySQL y su contraseña…».
- LEEME 348 cita un mensaje del servidor (`migrar`), no de estos guiones; existe en `src/backend`.
- LEEME 330 dice «el instalador dice la causa»: no lo cumplen bien 1128 y 1151.

## (b) Inglés y nombres internos sin explicar

- Visto con el guion de prueba (PowerShell 5.1 en español): tras el `ERROR: …`, la consola añade ruta y línea del guion, `CategoryInfo`, `FullyQualifiedErrorId` en inglés y el texto repetido. Al operador le llega así cada `Fallar`.
- Identificadores internos en pantalla: `IN-4`, `IN-5`, `IN-8`, `IN-6`, `IT-093`, `IT-591`, `H2`, `N-01`, `N-03`, `DEC-209 (R5)`, `DEC-212`, `DEC-214`, `SPEC-INS-001 §5.1`; y `partial_revokes` (558, 848).
- Salida ajena pegada tal cual, normalmente en inglés: `$($r.Salida)` de `mysql`, `mysqld`, `sc.exe`, `icacls` (439, 446, 512, 518, 539, 555, 591, 593, 739, 742; comun 83) y `$_` o `$_.Exception.Message` (500; renovar 58).

## (c) Códigos de salida que §4.1 no define

- Literales en `instalar.ps1`: solo 2, 3 y 4, todos definidos.
- `instalar.ps1:221` devuelve el de `demo/instalar-demo.ps1` y el `comando.ps1` generado (925) el del servidor: no se cotejó su conjunto.
- `desinstalar`, `confiar-pc` y `renovar-certificado` usan 1; §4.1 no habla de ellos.
- Observación: si falla el primer respaldo, `instalar.ps1` termina con 0 y un aviso (1238); §4.1 solo define el 4 para catálogos del SAT.

## (d) Propuesta: una ficha de corrección (no escrita)

1. **Códigos 2 y 3** (lo primero): uso en `instalar.ps1` 100-104, 106-108, 113, 114, 123, 126, 262 y `comun.ps1` 54, 56, 65; negativa en `instalar.ps1` 96, 98, 134, 138, 152, 167, 235, 241, 273, 278, 280 (vía 268), 287, 295, 323, 324, 326, 329, 341, 345. Cuidado: hay quien llama a `instalar.ps1` en el mismo proceso (`demo/instalar-demo.ps1`, pruebas) y hoy atrapa la excepción; `Fallar` no puede pasar a `exit` sin revisar esos llamadores.
2. **Altas de texto:** `instalar.ps1` 167, 884, 1188, 1224; `desinstalar.ps1` 56; `comun.ps1` 54, 56, 65 (llamada de 683). Tres casos piden además entrada en «Recuperación» (marca incompleta, respaldo que falta, borrado a medias). El PR abierto 856 (IT-1048) reserva el LEEME: coordinar.
3. **Medias (falta la acción):** instalar.ps1: 193, 211, 212, 217, 319, 439, 446, 447, 455, 491, 500, 512, 518, 533, 539, 555, 556, 558, 563, 572, 591, 593, 612, 739, 742, 814, 896, 957, 958, 992, 996, 1011, 1022, 1127, 1128, 1151, 1159, 1199; desinstalar.ps1: 15, 17; confiar-pc.ps1: 19, 22, 27; renovar-certificado.ps1: 21, 40, 44, 58; lib/comun.ps1: 46, 83, 108, 113, 125, 212, 307, 323, 791.
4. Revisar 1159: dice «no se cambió nada» y para entonces ya pudo cambiar configuración del servicio, permisos, cortafuegos o certificado; además traga el fallo al volver a arrancar el servicio.

## Secretos

- Búsqueda en las filas de `$appClave`, `$migClave`, `$claveRoot`, `$pfxClave`, `$caClave`, `$claveClase`, `$cadena` y `PLATAFORMA_…` usada como valor: sin coincidencias.
- **Riesgo condicional, no comprobado:** 591 pega la salida de `mysql` al ejecutar un SQL que lleva las dos contraseñas (`IDENTIFIED BY`), y `Fallar` la escribe también en `registro\instalacion.log`. Si MySQL devolviera un error de sintaxis que cite la sentencia (por ejemplo con un `-MysqlHostUsuario` con comillas), podría mostrarlas. Lo mismo en 539 con la de `root`, que solo tiene letras y números. Para confirmarlo hace falta una prueba con MySQL.
- Los errores de `mysql` pueden mostrar la **ruta** del `.sql` temporal, no su contenido; el archivo se borra enseguida (`instalar.ps1:428`).
- Sin revisar qué imprimen el servidor (`migrar`, catálogos, `marca-instalacion`: 938, 951, 981), `respaldo.ps1` (1215) y el visor de eventos (771).
