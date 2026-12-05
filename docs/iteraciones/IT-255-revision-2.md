# IT-255 — Segunda revisión (DEC-170, datos)

**Revisor, 2026-12-04.** Commits `f644c169` y `9c96ebdd`. Solo lectura del diff y de los archivos tocados; sin pruebas de punta a punta locales (no hay `pwsh` y `desinstalar` toca servicios reales).

**Veredicto: PASA** en lo revisado. Lo de punta a punta en Linux y Windows (pruebas IN-6 e IN-8 nuevas y la mutación IN-6) sigue **no verificado** hasta que la CI esté en verde; no se fusiona sin ella.

1. Exclusividad: PASA. Los 9 archivos están en la reserva (`instalador/`, SPEC-INS-001 y la ficha).
2. IN-6, nada se pierde: PASA. `linux/instalar.sh:882` y `windows/instalar.ps1:944` vuelcan antes de `volver_a_la_previa` / `Volver-ALaPrevia`, y esos son los únicos caminos que restauran en `actualizar`. El servicio se detiene antes del volcado (`instalar.sh:664-666`).
3. Sin restaurar lo no guardado: PASA. Si el volcado falla, `die` / `Fallar` sale antes de restaurar (`instalar.sh:668-671`, `instalar.ps1:715-718`). `volcar_base` borra el archivo a medias (`lib/comun.sh:64`). La de Windows queda fuera de todo `try`, así que la excepción no cae en otra restauración.
4. Guardado fallido con salida: PASA. La marca se escribe antes de copiar (`instalar.sh:872`, `instalar.ps1:925`) y sigue en su lugar. La siguiente corrida entra en `recuperar`, que vuelve a volcar antes de restaurar, y el LEEME da el camino manual.
5. Que no se borre lo conservado: PASA. R6 solo depura `^[0-9]{8}-[0-9]{6}-v.+` (`lib/comun.sh:301`); el nombre nuevo lleva `-<PID>-antes-de-volver-atras`.
6. Valor de retorno en Windows: PASA. `Info` usa `Write-Host` (`lib/comun.ps1:11`) y no se mezcla con lo que devuelve `Conservar-BaseActual`.
7. IN-8, carpeta ajena: PASA. La comprobación va antes de detener servicios, cerrar procesos o hacer `rm -rf` (`desinstalar.sh:17-22`, `desinstalar.ps1:19-25`). Una ruta con `..` (`/opt/plataforma/..`) también se niega, salvo que el padre tenga `secretos/`.
8. IN-8, instalación a medias: PASA. `secretos/` se crea en la misma orden que la carpeta y antes de MySQL, descargas o servicios (`instalar.sh:270-271`, `instalar.ps1:263-265`). Una carpeta que no existe sigue quitando los servicios.
9. Mutaciones (razonadas, no corridas): quitar la línea IN-6 deja sin el anuncio que exige `probar-linux.sh:328-331`. Quitar IN-8 detiene el servicio de prueba y borra la carpeta, y lo detectan las líneas 410-411.
10. Observación, no bloquea: si el volcado falla en la vuelta atrás, se vuelve a arrancar el servicio que estaba activo, que es la versión nueva fallida (`instalar.sh:669`, `instalar.ps1:716`). Los datos no se pierden porque la marca obliga a recuperar, pero las PC pueden operar sobre esa versión hasta la siguiente corrida. Lo decide el coordinador.

Limpieza: sin procesos ni contenedores propios.
