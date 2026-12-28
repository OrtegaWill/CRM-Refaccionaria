# Solución de problemas de la sucursal en Windows

Consulta rápida para instalar, reinstalar, actualizar y desinstalar. Busque con **Ctrl F** un trozo del mensaje que ve (sin las rutas, números ni nombres, que cambian).

Esta guía se escribió leyendo los guiones de `refaccionarias-platform/instalador/windows/`. **Los casos no se han provocado ni probado en un equipo.** Cuando un remedio no está en el [LEEME del instalador](../../refaccionarias-platform/instalador/LEEME.md) ni en el mensaje, se dice «No probado». Para instalar paso a paso: [guía de instalación](../guia-instalacion-windows.md).

## Antes de tocar nada

- **No borre** `secretos\`, `previa\`, `respaldos\` ni el archivo `actualizacion-en-curso`.
- **Si existe `<carpeta>\actualizacion-en-curso`, no arranque el servicio a mano.** Vuelva a correr el instalador (ver sección C).
- `<carpeta>` es la carpeta de instalación (por omisión `C:\Plataforma`) y `<servicio>` es el nombre del servicio (por omisión `PlataformaSucursal`; el de MySQL es `<servicio>-mysql`).
- El mensaje sale después de `ERROR:`. Debajo, PowerShell puede agregar líneas técnicas en inglés; copie todo para soporte.

## A. Códigos de salida de `instalar.ps1`

Se ven con `$LASTEXITCODE` justo después de correr el instalador. LEEME, «Modos de instalación y códigos de salida».

| Código | Qué significa | Qué hacer |
|---|---|---|
| 0 | Terminó. Puede haber avisos en amarillo. | Lea los avisos. |
| 1 | Error. **Puede ser una negativa que no cambió nada o un paso que falló a medias.** | Busque el mensaje en esta guía. No suponga que no cambió nada. |
| 2 | Faltan datos del negocio, o `-Modo` no es válido, o no hay consola para preguntarlo. | Corrija el comando y repita. |
| 3 | Se negó sin cambiar nada (entrada cerrada en el menú de modo, o la demostración sin paquete o sobre una base con datos). | Lea el mensaje. |
| 4 | Instalada, pero sin los catálogos del SAT. | Corra el comando `cargar-catalogos-fiscales` que muestra el aviso. |

El LEEME reserva 2 y 3 para errores de parámetros y negativas, pero la mayoría de esos casos sale hoy con **1** (comprobado en la revisión de mensajes con un guion de ensayo en Windows PowerShell 5.1, no con el instalador; PowerShell 7 sin comprobar). `desinstalar.ps1` y `confiar-pc.ps1` usan 1 para sus errores.

## B. Al instalar

En la columna «¿Cambió algo?», «Preparación» significa que ya pudo crear `<carpeta>`, contraseñas y, según el caso, MySQL, pero no terminó la instalación. Corregida la causa, se repite el mismo comando (LEEME, «Recuperación», «Falló la instalación limpia»).

| Mensaje que ve | Qué significa | Qué hacer | ¿Cambió algo? | LEEME |
|---|---|---|---|---|
| `Se necesitan permisos de administrador` | PowerShell no está elevado. | Ábralo con «Ejecutar como administrador». | No | Requisitos de la máquina |
| `Sistema no soportado` | Se requiere Windows 10 o Server 2016 en adelante, 64 bits. | Use un equipo que cumpla. | No | Requisitos de la máquina |
| `-Carpeta debe ser una ruta absoluta sin espacios` | La carpeta elegida tiene espacios, signos no admitidos o no es ruta completa. | Use, por ejemplo, `C:\Plataforma`. | No | Requisitos de la máquina |
| `Esto no es la carpeta de un paquete del instalador para Windows.` | Faltan `VERSION`, `HUELLA` o el servidor junto al guion. | Extraiga el paquete completo y corra el guion desde ahí. | No | Contenido del paquete |
| `El paquete está alterado o incompleto (la huella no coincide).` | Algún archivo no es el original. | Obtenga otra vez el paquete y extráigalo en una carpeta nueva. No cambie archivos dentro (No probado). | No | Contenido del paquete |
| `ya está instalada pero con otro contenido` | Misma versión, paquete distinto. | Use el paquete original de esa versión o uno con otro número de versión. | No | Reinstalar y actualizar |
| `está ocupado por otro programa. Elija otro con -Puerto.` | El puerto de la aplicación está en uso. | Repita con `-Puerto` y otro número, o libere el puerto (No probado). | No | Instalar |
| `(MySQL) está ocupado. Use -MysqlPuerto.` | Hay otro MySQL u otro programa en ese puerto. | Repita con `-MysqlPuerto` y otro número. | Preparación | Instalar |
| `No se pudo descargar MySQL. Sin internet, use -PaqueteMysql` | No hubo descarga tras 4 intentos. | Baje en otra PC el archivo que nombra el mensaje y pase su ruta con `-PaqueteMysql`. | Preparación | Requisitos de la máquina |
| `no coincide con la esperada; no se usa.` | El archivo de MySQL está incompleto o es otra versión (suma SHA-256). | Si lo pasó con `-PaqueteMysql`, vuelva a bajarlo. Si lo bajó el instalador, está en `<carpeta>\descargas`: pida soporte (borrarlo: No probado). | Preparación | Requisitos de la máquina |
| `No existe` (seguido de la ruta que dio en `-PaqueteMysql`) | La ruta del paquete de MySQL está mal. | Corrija la ruta. | Preparación | Requisitos de la máquina |
| `Visual C++ Redistributable 2015-2022 (x64)` | Falta ese componente de Microsoft. | Instálelo y repita. | Preparación | Requisitos de la máquina |
| `MySQL no arrancó` | El servicio de MySQL no respondió. | Revise `<carpeta>\datos\mysql-error.log`, corrija y repita. | Preparación | Recuperación |
| `IN-4: está la marca` | Quedó una inicialización a medias, pero la base ya existe. No se borra nada. | No borre la marca. Pida soporte. | Preparación | Recuperación |
| `ya existe en este MySQL y su contraseña no es la de esta instalación` | Las cuentas de la aplicación son de otra instalación. | No comparta ese MySQL entre sucursales. Si son de esta, pida a quien administra MySQL que las atienda según el LEEME. | Preparación; las cuentas y la base no | Recuperación |
| `tiene datos de otra aplicación` | La base elegida no es de la plataforma. | Elija una base vacía con `-BaseDatos`. | No en la base ni sus cuentas (con MySQL instalado por el guion, sí preparación) | Instalar sobre una base con datos |
| `tiene datos de otra sucursal` | El código de sucursal y el identificador fiscal no coinciden. | Revise los datos o elija otra base con `-BaseDatos`. | Igual que la anterior | Instalar sobre una base con datos |
| `ya tiene datos de esta sucursal` | Falta confirmar que quiere instalar sobre ellos. | Solo si es la base correcta, repita con `-ConfirmoBaseConDatos`. Con una base de otra carpeta, lea antes el LEEME (contraseñas y llave). | Igual que la anterior | Instalar sobre una base con datos |
| `no se pudo comprobar qué tiene la base` | Falló la conexión o la cuenta no tiene permisos suficientes. | Use `-MysqlAdminUsuario` y la variable `PLATAFORMA_MYSQL_ADMIN_CONTRASENA`. No escriba la contraseña en el comando. | Igual que la anterior | Instalar sobre una base con datos |
| `para comprobar qué tiene la base` | Con `-Mysql existente` falta la cuenta administradora. | Igual que la fila anterior. | No | Instalar sobre una base con datos |
| `Se necesita MySQL 8.4; el servidor responde` | El MySQL existente es de otra versión. | Use MySQL 8.4. | Preparación; la base no | Requisitos de la máquina |
| `la autoridad local de esta instalación no admite` | La dirección dada no está entre las del certificado (N-03). | Use las direcciones de siempre, o repita con `-RenovarAutoridad` y después corra `confiar-pc.ps1` en **cada** PC. | No | Autoridad local y sus nombres |
| `Las migraciones fallaron. Corrija la causa` | No se pudo crear la estructura de la base. | Revise lo que salió antes del error y repita. | Preparación | Recuperación |
| `se devolvió a como estaba antes de migrar` | Falló la migración sobre una base con datos; se restauró. | Corrija la causa y repita. Conserve el respaldo que nombra. | La base volvió a como estaba | Recuperación |
| `no se pudo devolver la base a como estaba` | La base quedó a medias. | No repita a ciegas. Pida soporte con la ruta del respaldo que nombra. | Sí, base a medias | Recuperación |
| `El servidor no arrancó sano o la verificación falló.` | El servicio no respondió. | Lea los mensajes anteriores (nombre, certificado, aplicación web), corrija y repita. | Sí, instalación sin terminar | Instalar |
| `El servidor no entregó el código` | **La instalación quedó hecha**; falló solo el código de la primera PC (por ejemplo, ya hay una PC activa). No se muestran los avisos finales. | Pida el código: `<carpeta>\comando.ps1 codigo-primera-pc --nombre "Caja 2" --tipo caja --sucursal S1 --confirmar`. Si era la primera vez que daba `-RespaldoDestino`, la clave de recuperación no se mostró: siga el LEEME. | Sí, instalada | Instalar sobre una base con datos («Si la primera PC ya está activada») |

### Cambio de puerto (defecto conocido)

Al reinstalar con **otro** `-Puerto`, el instalador abre una regla nueva en el cortafuegos (`<servicio> HTTPS <puerto>`) y **no quita la anterior**: el puerto viejo sigue abierto. `desinstalar.ps1` sí quita todas las reglas `<servicio> HTTPS *`. Mientras no se corrija, anote el cambio y pida soporte para cerrar la regla vieja (quitarla a mano: No probado).

## C. Al actualizar o reinstalar

| Mensaje que ve | Qué significa | Qué hacer | ¿Cambió algo? | LEEME |
|---|---|---|---|---|
| `DEC-209 (R5): no se pueden leer las opciones instaladas` | Falta o está dañada la configuración guardada. | Repita agregando las opciones que pide, con los valores de esta instalación. | No | Recuperación |
| `pero esta instalación usa` | La base, MySQL o el nombre del servicio no son los guardados (dado u omitido). | Repita con el valor que indica el mensaje. | No | Recuperación |
| `Hay un respaldo en curso desde hace más de 30 minutos.` | Un respaldo no ha terminado. | Espere y repita. | No en los programas ni en la base; la preparación pudo ajustar permisos, certificado y regla del cortafuegos | Respaldo programado y restauración |
| `No se pudo hacer el respaldo previo` | Falló la copia de la base antes de actualizar. El instalador intenta volver a arrancar el servicio. | **Revise que el servicio esté en marcha.** Corrija la causa (espacio en disco, MySQL) y repita. | Los programas y la base no; aunque diga «no se cambió nada», pudo ajustar la configuración del servicio, permisos, certificado o cortafuegos | Reinstalar y actualizar |
| `La verificación falló.` | Reinstalación de la misma versión y el servicio no responde. | Lea las líneas anteriores (`Salud no responde ok en`, `La aplicación web no responde en`). | No en archivos de la versión ni datos; pudo reiniciar el servicio | Reinstalar y actualizar |
| `falló y se restauró la versión` | La actualización no se hizo; quedaron la versión y la base anteriores. | No borre el volcado `…-antes-de-volver-atras.sql.gz`: lo capturado ahí se recaptura a mano con soporte. | Volvió a la versión anterior | Recuperación |
| `quedó cortada a medias` | Hubo apagón, reinicio o error. El instalador recupera solo. | Déjelo terminar. Después corra otra vez el instalador para actualizar. | Recupera la versión anterior | Recuperación |
| `Se recuperó la versión` | Terminó la recuperación (sale como error a propósito). | Repita el instalador para actualizar. No borre `…-antes-de-recuperar.sql.gz`. | Volvió a la versión anterior | Recuperación |
| `No se pudo volcar la base actual antes de` | No pudo copiar la base antes de restaurar. El servicio quedó **detenido y sin arranque automático** (DEC-214). | **No arranque el servicio a mano.** Corrija la causa (disco, MySQL) y corra otra vez el instalador. | Sí: servicio detenido; no restauró; la marca sigue | Recuperación |
| `No se pudo quitar el arranque automático del servicio` | El servicio quedó detenido pero todavía podría arrancar solo. | **No reinicie el equipo.** Corrija la causa y corra otra vez el instalador. | Sí: servicio detenido | Recuperación |
| `No se pudo detener el servicio; no se restauró nada.` | No pudo parar el servicio antes de restaurar. | Corrija la causa y repita. No reinicie antes (No probado). | No restauró; puede haber quedado el servicio en inicio manual | Recuperación |
| `la versión anterior no responde, y NO se pudo dejar el servicio detenido` | Se restauró, no responde y el servicio puede seguir activo. | **Que nadie capture.** Deténgalo y déjelo en inicio manual, como pide el mensaje, y pida soporte. | Sí: versión anterior restaurada; la marca sigue | Recuperación |
| `El servicio quedó DETENIDO y sin arranque automático, y la marca` | Se restauró pero la versión anterior no responde. | No lo arranque a mano. Corrija la causa y corra el instalador. | Sí; la marca sigue | Recuperación |
| `No se pudieron restaurar los archivos de la versión anterior` | Falló la restauración automática. Los archivos están en `<carpeta>\previa`. | Pida soporte. No borre `previa\` ni `respaldos\`. | Sí, a medias | Recuperación |
| `No se pudo restaurar la base. El respaldo está en` | La base no se restauró y el servicio queda detenido. | Pida soporte. La recuperación a mano está en el LEEME («la restauración automática también»). | Sí, a medias | Recuperación |
| `No está el respaldo previo` | No existe el respaldo que se necesita para volver atrás. | No borre nada y pida soporte: el LEEME no describe este caso. | Depende: si dice `no se tocó nada`, no; si dice `no se tocó la base`, los archivos sí se restauraron | Recuperación |
| `está incompleta: no se sabe a qué versión volver` | El archivo `actualizacion-en-curso` está dañado. | No lo borre. Pida soporte: el LEEME no describe este caso. | No | Recuperación |
| `Se restauró la versión` … `privilegios` | Volvió la versión anterior, pero no se ajustaron los permisos en MySQL. | Pida soporte. No borre la marca. | Sí; el servicio no se reinició | Dos cuentas de base de datos; Recuperación |

## D. Después de reiniciar o con la instalación en uso

El instalador no muestra mensajes para estos casos; se parte de lo que se ve.

| Qué ve | Qué significa | Qué hacer | ¿Cambió algo? | LEEME |
|---|---|---|---|---|
| La aplicación no abre tras reiniciar | El servicio o MySQL pueden estar detenidos. | Primero revise si existe `<carpeta>\actualizacion-en-curso` (si existe, vea la sección C). Consulte `Get-Service <servicio>, <servicio>-mysql`, el Visor de eventos (Aplicación) y `<carpeta>\datos\mysql-error.log`. | No (solo consultar) | Recuperación («El servidor no arranca tras reiniciar el equipo») |
| El navegador dice que el certificado venció | La renovación diaria no se hizo. | Lea `<carpeta>\registro\renovar-certificado.log`. Fuércela con `Start-ScheduledTask -TaskName <servicio>-renovar-certificado` (el LEEME escribe `plataforma-…`; la tarea lleva el nombre del servicio). | La tarea emite un certificado nuevo | Vigencia y renovación del certificado del servidor |
| En el registro: `corra el instalador. No se tocó nada.` | Faltan archivos del certificado. | Siga «Renovar a mano con el instalador». | No | Vigencia y renovación del certificado del servidor |
| En el registro: `No se puede renovar: falta` | Falta un archivo de la autoridad o su contraseña. El certificado vigente sigue. | Pida soporte antes de que venza. | No | Vigencia y renovación del certificado del servidor |
| En el registro o al instalar: `La autoridad local vence el` | La autoridad vence antes que el certificado nuevo. | Corra el instalador con `-RenovarAutoridad` y repita `confiar-pc.ps1` en cada PC. | No se emite certificado | Autoridad local y sus nombres |
| `No se pudieron leer los nombres del certificado vigente` | El certificado vigente no trae los datos esperados. | Pida soporte. | No | Vigencia y renovación del certificado del servidor |
| `La huella no coincide con la esperada; no se instala.` (en `confiar-pc.ps1`) | El archivo no es el de este servidor o la huella se copió mal. | Copie otra vez `autoridad-local.crt` y la huella que mostró el instalador. | No | Confianza en las PCs (HTTPS) |
| `El certificado no es una autoridad; no se instala.` | Se eligió otro certificado. | Use `<carpeta>\pki\autoridad-local.crt` del servidor. | No | Confianza en las PCs (HTTPS) |
| `El archivo contiene una llave privada.` | Se eligió un archivo secreto. | Copie solo el certificado público. No saque nada de `secretos\`. | No | Confianza en las PCs (HTTPS) |

## E. Al desinstalar

Sin `-BorrarTodo` se **conservan** la base, los respaldos, los secretos y la autoridad local.

| Mensaje que ve | Qué significa | Qué hacer | ¿Cambió algo? | LEEME |
|---|---|---|---|---|
| `ERROR: se necesitan permisos de administrador.` | PowerShell no está elevado. | Ejecútelo como administrador. | No | Desinstalar |
| `ERROR: -BorrarTodo borra la base y los respaldos` | Falta la confirmación. | Si quiere conservar los datos, quite `-BorrarTodo`. Borrar todo es irreversible. | No | Desinstalar |
| `ERROR: -Carpeta debe ser una ruta absoluta sin espacios.` | Ruta mal escrita. | Corrija `-Carpeta`. | No | Desinstalar |
| `ERROR (IN-8):` … `no parece una instalación de la plataforma` | Con `-BorrarTodo`, la carpeta no tiene señales de instalación. | Revise `-Carpeta`. | No | Desinstalar |
| Un error técnico en inglés al final de `-BorrarTodo` | No pudo borrar algún archivo; los servicios, tareas y reglas ya se quitaron. | Reinicie el equipo y repita con los mismos parámetros (No probado); si persiste, pida soporte. | Sí, a medias | Desinstalar |

## F. Cuándo pedir soporte y qué juntar

Pida soporte si: el mensaje lo indica en esta guía, el mismo error se repite, existe `actualizacion-en-curso` y el instalador no la resuelve, o hay riesgo de perder datos.

Junte:

1. El mensaje **exacto** y completo (copiar y pegar) y el código de salida.
2. La versión: contenido de `<carpeta>\VERSION` y la del paquete que corrió.
3. `<carpeta>\registro\instalacion.log` (y `renovar-certificado.log` si es del certificado). **Léalo antes de enviarlo.**
4. Qué estaba haciendo (instalar, actualizar, desinstalar) y si hubo apagón o reinicio.
5. Los nombres, no el contenido, de los archivos en `<carpeta>\respaldos`.

**Nunca envíe** `secretos\`, `pki\servidor.pfx`, contraseñas, la clave de recuperación ni respaldos de la base.
