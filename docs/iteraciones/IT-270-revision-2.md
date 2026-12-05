# IT-270 — Segunda revisión (DEC-170, datos)

Revisor, 2026-12-04. Base 90475dfa..eecc6edf. Solo lectura; sin correr el instalador (instala servicios; no hay `pwsh`).

**Veredicto: NO PASA.**

## Comprobaciones
- Exclusividad: PASA. Los 7 archivos están en la reserva (`instalador/`, SPEC-INS-001, ficha).
- Volcado fallido, Linux: PASA. `linux/instalar.sh:670` deshabilita y no arranca; `die` sin vuelta atrás; la marca sigue.
- Volcado fallido, Windows: PASA. `windows/instalar.ps1:716` inicio `Manual`, sin `Iniciar-Servicio`; `Fallar` lanza fuera del `try`.
- Segunda corrida: PASA. Con la marca y versión anotada distinta de DESTINO el modo es siempre `recuperar` (`linux/instalar.sh:160-167`, `windows/instalar.ps1:132-139`); nada antes del `case` arranca la unidad; el modo `igual` no se alcanza con la marca.
- Rehabilitación: PASA. `arrancar_y_verificar` (`linux/instalar.sh:828`) y `Arrancar-Y-Verificar` (`windows/instalar.ps1:884`) la habilitan; `igual` también (`:860`, `:913`).
- Volcados: PASA. Nombre con fecha y PID, sin sobrescribir; `conservar_previos` (`linux/lib/comun.sh:301`) solo depura `-v…`, no `antes-de-…`; la salida del instalador no vacía la base salvo en una instalación nueva desde respaldo.
- Pruebas: escritas y bien dirigidas (`pruebas/probar-linux.sh`, `probar-windows.ps1:549-566`). **No verificadas**: dependen de la CI `instalador.yml`.

## Falla
1. **La versión fallida vuelve a arrancar si el volcado se interrumpe (reinicio, apagón, Ctrl+C).** `linux/instalar.sh:664` detiene la unidad pero la deja habilitada mientras corre el volcado; la deshabilita solo después de que `volcar_base` regresa con error (`:670`). Un corte o una señal (`atrapar_senales`, salida 129/130/143) durante el volcado, que en una base grande dura minutos, deja la unidad habilitada: al reiniciar el equipo arranca la versión sin terminar, sobre la base a medio migrar. Igual en Windows: `windows/instalar.ps1:709` detiene y el inicio sigue `Automatic` hasta `:716`. Un volcado interrumpido es un volcado fallido (DEC-214, punto 4). Remedio sugerido: quitar el arranque automático antes de volcar; la restauración ya lo devuelve.

## Observaciones (no bloquean)
- En `recuperar` con la versión anterior intacta y sana (corte antes de copiar), un volcado fallido ahora la deja detenida y deshabilitada. Coincide con la ficha («al recuperar»), pero es un servicio sano deshabilitado: que el coordinador lo confirme.
- Si falla `systemctl stop` / `Detener-Servicio` (`linux/instalar.sh:664-665`, `windows/instalar.ps1:709`) se termina sin deshabilitar. Ya existía; el volcado no llegó a correr.

Limpieza: sin procesos ni contenedores propios.

## Ciclo 2 (dc1d3fe6), revisor, 2026-12-04

**Veredicto: PASA.** Solo lectura; sin correr el instalador.

- Exclusividad: PASA. 6 archivos, todos en la reserva (`instalador/`, SPEC-INS-001, ficha).
- Hueco cerrado, Linux: PASA. `linux/instalar.sh:667` deshabilita antes de `stop` (`:668`) y de `volcar_base` (`:672`); un corte a medio volcado deja la unidad deshabilitada. Nada entre `escribir_unidad` (`:827`) y el `case` la habilita; la unidad de respaldo solo tiene `After=`; la salida (`lib/comun.sh:252`) no arranca nada.
- Hueco cerrado, Windows: PASA. `windows/instalar.ps1:712` deja `Manual` antes de `Detener-Servicio` y de `Volcar-Base`; `Asegurar-Servicio` (`:581`) solo crea en `Automatic` si no existe, antes de `Conservar-BaseActual`.
- Éxito: PASA. `volver_a_la_previa` -> `arrancar_y_verificar` (`linux/instalar.sh:831`) y `Volver-ALaPrevia` -> `Arrancar-Y-Verificar` (`windows/instalar.ps1:733`, `:887`) devuelven el arranque automático antes de quitar la marca.
- Error tras volcar (restaurar archivos, base o privilegios): queda detenido, sin arranque automático y con la marca; la siguiente corrida es `recuperar` y lo rehabilita. No queda habilitada la versión fallida.
- `igual`: PASA. Rehabilita (`linux/instalar.sh:863`, `windows/instalar.ps1:916`); no se alcanza con la marca (ciclo 1).
- Prueba: `pruebas/probar-linux.sh:415-418` exige `ActiveState=inactive` y no habilitado; Windows conserva `probar-windows.ps1:552` (`Manual`). No verificadas localmente: CI `instalador.yml`.

Observaciones (no bloquean): (a) si falla `systemctl disable`/`Set-Service`, termina antes de volcar con el servicio detenido pero habilitado y lo avisa («no reinicie»); (b) si, ya quitado el arranque, falla la parada, en `recuperar` una versión anterior sana podría seguir corriendo sin arranque automático; la marca sigue y la siguiente corrida lo rehabilita.

Limpieza: sin procesos ni contenedores propios.
