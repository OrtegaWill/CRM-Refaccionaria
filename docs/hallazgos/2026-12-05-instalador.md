# Auditoría por lectura del instalador (2026-12-05)

Alcance: `refaccionarias-platform/instalador/` en `main`, contra SPEC-INS-001 y DEC-209, DEC-212 y DEC-214.
Solo lectura: nada se ejecutó, así que las pruebas propuestas están sin correr. Rutas relativas a `instalador/`.

## H1 (Alta). Un respaldo previo que se corta queda truncado; en Windows, además, el servicio queda detenido

- **Dónde:** `windows/lib/comun.ps1:176-188` (`Volcar-Base`), `windows/instalar.ps1:681-685` y `925-926`; `linux/lib/comun.sh:61-65`, `linux/instalar.sh:624-628`.
- **Escenario A (Windows):** al actualizar se llena el disco durante la compresión (`comun.ps1:185`). El `finally` borra el `.sql` temporal, pero no el destino. La excepción sale de `Respaldar-Base` sin pasar por `if (-not $respaldo) { Iniciar-Servicio }`: el servicio, ya detenido, no se vuelve a arrancar y queda un `…-v<versión>.sql.gz` truncado. `Conservar-BaseActual` y `Respaldar-AntesDeMigrar` sí atrapan esa excepción; `Respaldar-Base` no.
- **Escenario B (ambos):** apagón o señal a medio volcado deja un parcial con nombre de respaldo previo. En la siguiente actualización correcta, la retención de R6 (`comun.sh:297`, `comun.ps1:465`) lo cuenta entre los 3 y borra a cambio un respaldo bueno.
- **Relacionado (Windows):** la marca se baja al disco (`instalar.ps1:678`) y el respaldo no, a diferencia de `escribir_marca_actualizacion` en Linux. Tras un apagón posterior, la marca puede citar un respaldo incompleto, y `Cargar-Base` solo se protege si la descompresión lanza error.
- **Corrección mínima:** volcar a `<destino>.parcial` y renombrar solo al terminar bien (en Windows, con `Flush($true)` antes de renombrar); borrar el parcial ante cualquier falla; en `Respaldar-Base`, `try/catch` que devuelva `$null`.
- **Cómo probarlo:** con un `Volcar-Base` que lance excepción a media compresión (o `respaldos/` en un volumen casi lleno), actualizar: el servicio debe quedar en marcha y sin `.sql.gz` nuevo. En Linux, matar el instalador durante un volcado lento: no debe quedar archivo que cumpla `^\d{8}-\d{6}-v.+\.sql\.gz$`.

## H2 (Alta). Si la versión restaurada no pasa la verificación, el servicio sigue en marcha con la marca puesta

- **Dónde:** `linux/instalar.sh:688`; `windows/instalar.ps1:733`.
- **Escenario:** tras volver atrás, `arrancar_y_verificar` habilita y arranca el servicio y la verificación falla (por ejemplo, tarda más que la espera de salud o falla una comprobación web). El instalador termina sin detenerlo y sin quitar la marca `actualizacion-en-curso`. Si el servidor responde después, las PC capturan sobre él. La siguiente corrida entra en `recuperar` y reemplaza la base por el respaldo previo: lo capturado sale de la base y solo queda en el volcado `antes-de-recuperar`, para recaptura a mano. El LEEME (Recuperación, «Falló una actualización y la restauración automática también») afirma que el servicio quedó detenido.
- **Corrección mínima:** en esa rama de falla, deshabilitar (Windows: inicio manual) y detener el servicio antes de terminar, y decirlo en el mensaje.
- **Cómo probarlo:** actualización con migración rota y una verificación forzada a fallar solo para la versión restaurada (por ejemplo, `wwwroot` previo sin `<html`): al terminar, el servicio debe estar detenido, sin arranque automático, y la marca presente.

## H3 (Media). El respaldo diario corre con una actualización sin resolver y da por buena una base a medias

- **Dónde:** `linux/respaldo.sh:43-126`; `windows/respaldo.ps1:53-143`. Ninguno mira `actualizacion-en-curso`.
- **Escenario:** falla la carga al volver atrás (disco lleno): los archivos y `VERSION` ya son los anteriores (`restaurar_archivos` va antes de `restaurar_base`), la base quedó a medias y el servicio detenido, pero el temporizador sigue. El volcado de esa base termina con «Dump completed», pasa la verificación, cuenta como correcto y dispara la conservación. Si nadie atiende la marca durante más que los días de conservación, se borran los respaldos diarios buenos salvo los que aún entren en los 7 más recientes, que se van llenando de copias de la base a medias.
- **Corrección mínima:** con el candado tomado, si existe `<carpeta>/actualizacion-en-curso`, terminar como fallido (registrar e informar) sin escribir ni aplicar conservación.
- **Cómo probarlo:** crear la marca en una instalación de prueba y correr el respaldo: código distinto de cero, ningún `.respaldo` nuevo y ninguno borrado. Agregarlo a `probar-respaldo-linux.sh` y `probar-respaldo-windows.ps1`.

## H4 (Media, solo Windows). El registro del servicio cortado a medias no se completa al repetir

- **Dónde:** `windows/instalar.ps1:581-595` (`Asegurar-Servicio`) y `546-573` (`Escribir-Servicio`).
- **Escenario A:** `New-Service` termina y falla (o se corta antes) `sc.exe config` o `sc.exe failure`. Al repetir, como el servicio existe, no se configura nada: queda como LocalSystem y/o sin reinicio ante caídas, y la instalación termina «bien».
- **Escenario B:** corte entre `Set-ItemProperty` (línea 565) y `Set-Acl` (línea 573). Al repetir, el valor ya coincide y la función regresa en la línea 564: la clave, que lleva las contraseñas de la base y del certificado, conserva los permisos heredados.
- **Corrección mínima:** aplicar `sc.exe config`, `sc.exe failure` y la lista de acceso en cada corrida (son repetibles), fuera de las condiciones de «no existe» y «cambió».
- **Cómo probarlo:** en `probar-windows.ps1`, tras instalar, poner `obj= LocalSystem`, quitar las acciones de recuperación y restablecer la herencia de la clave; reinstalar la misma versión y comprobar cuenta, acciones y permisos.

## Límites

No se revisaron `confiar-pc` ni el contenido de las pruebas, ni se tocó `LEEME.md`. No se repiten los puntos IN-1 a IN-8 ni lo ya anotado sobre reinstalar tras desinstalar.
