# Guía de instalación de la demostración (IT-445)

La **INSTALACIÓN DE PRUEBAS / DEMOSTRACIÓN** trae datos ficticios (SPEC-DEMO-001). No se usa en operación ni se mezcla con una instalación real. No contiene contraseñas: se crean al instalar y se muestran una sola vez.

## Requisitos
Los del instalador real (`instalador/LEEME.md`): Linux x86_64 con systemd, `openssl`, `curl`, `tar`, `gzip`, `ss`, `libaio` y `libnuma`; o Windows 10/Server 2016+ de 64 bits con PowerShell como administrador. Además, en Linux, `python3`. Al menos 2 GB libres y los puertos 8443 (HTTPS) y 3307 (MySQL propio de la demo) libres.

## Instalar
Descomprima `instalacion-demo-<versión>-<rid>` y, desde su carpeta `demo/`:
```bash
sudo ./instalar-demo.sh --direccion mi-servidor,192.168.1.10
```
```powershell
.\instalar-demo.ps1 -Direccion mi-servidor,192.168.1.10
```
Opciones: `--puerto`, `--carpeta` (`/opt/plataforma-demo` · `C:\PlataformaDemo`), `--nombre-servicio` (`plataforma-demo` · `PlataformaDemo`), `--base-datos` (`demo_plataforma`), `--mysql-puerto` (3307), `--primera-pc-nombre`, `--primera-pc-tipo`, `--junto-a-otra-instalacion`.

Al terminar la pantalla muestra la URL, la tabla de usuarios con su contraseña temporal (cambio obligatorio al entrar), el código de activación de la PC (15 minutos, un uso) y la huella de la autoridad local. **No se vuelven a mostrar y no quedan en ningún archivo.** El registro está en `<carpeta>/registro/instalacion-demo.log` (pasos y resultados).

## Desde el instalador único: modo 3 (IT-486, DEC-257 y DEC-258)
El paquete DEMO es un paquete normal con `demo/` dentro («todo en uno»). Con él, `sudo ./instalar.sh --modo 3 --direccion mi-servidor` (Windows `.\instalar.ps1 -Modo 3 -Direccion mi-servidor`) instala la demo; sin `--modo` y con terminal aparece el menú **1** base limpia · **2** base limpia con los catálogos del SAT · **3** demostración completa. El modo 3 solo va sobre una base **vacía** (si la base ya tiene datos y la carpeta no tiene instalación, se niega con código 3). Repetir `instalar.sh --modo 3` sobre una carpeta que **ya tiene** una instalación no la toca: el instalador reinstala, ignora `--modo` y, al faltarle los datos del negocio, sale con **2** («Faltan parámetros»), sin cambiar nada (el texto no dice que es una demo; ya está anotado como mejora posterior a la demostración). El modo 3 trae su propia organización (no admite los datos del negocio), marca la base como demo (`tipo=demo`, `catalogos=cargados`) y no caduca. Reinstalar o actualizar nunca preguntan ni cargan la demo.

## Taller y facturación en la demo (IT-589, IT-1123 e IT-1124)
**Taller** va encendido en todo paquete: la bandera viene compilada en la aplicación web (IT-1123) y una instalación normal ya no lleva `banderas.json` (IT-1124); el humo posinstalación lo comprueba. Lo que la demo agrega es `banderas.json` en `<carpeta>/wwwroot/`, que además enciende **Facturación** (`fis`, solo en modo demo, con el PAC de pruebas); una instalación productiva no lo tiene y el instalador lo borra. Al abrir la aplicación después de instalar o restablecer, recargue la página.

## Pasar la demo a productiva: restablecer a limpia (IT-487)
`sudo ./restablecer-limpia.sh --carpeta <carpeta>` (Windows `.\restablecer-limpia.ps1 -Carpeta <carpeta>`). **Borra** la base demo: se pide teclear exactamente `RESTABLECER`, antes se guarda un respaldo cifrado verificado en `respaldos-previos/` (con la historia de la demo; la clave se muestra una sola vez si la instalación no tenía una) y la base se recrea con migraciones y catálogos del SAT, marcada productiva y sin organización. Solo opera sobre una base marcada demo. Detalle: `instalador/LEEME.md`.

**Volver a un respaldo** (`sudo ./restaurar.sh --respaldo <archivo> --clave-archivo <archivo>`): `restaurar.sh` exige un equipo **sin instalación**; se niega si ya existe el servicio o si la carpeta tiene contenido, y no cambia nada (`linux/restaurar.sh:88-93`). Para volver al respaldo previo de un «restablecer a limpia», primero copie el respaldo **fuera** de la carpeta (la desinstalación con `--borrar-todo` lo borra), desinstale y restaure.

## Cuándo se niega (y no cambia nada)
La base no empieza con `demo_`; la carpeta o el servicio son los de producción por omisión; la carpeta tiene una instalación (de cualquier tipo); el equipo ya tiene otra instalación y no se dio `--junto-a-otra-instalacion` (con ella conviven sin tocarse); un puerto está ocupado; el paquete o el volcado están alterados; la `huellaMigraciones` del manifiesto no es la del paquete (respaldo de otra versión). Salida de error con código 3.

## Reinstalar o quitar
`desinstalar.sh --carpeta <carpeta> --nombre-servicio <servicio> --borrar-todo --confirmo-borrar-todo` (Windows: `desinstalar.ps1 … -BorrarTodo -ConfirmoBorrarTodo`) y volver a instalar para obtener contraseñas nuevas.

## Regenerar el paquete (quien arma la versión)
```bash
refaccionarias-platform/instalador/demo/regenerar-demo.sh --semilla 1 --fin 2026-12-08 --version 1.0.0-demo --salida /ruta/fuera/del/repositorio
```
Compila, genera con los flujos reales, valida (se detiene si hay violaciones), vuelca y arma los paquetes Linux y Windows. **Después de armar cada paquete lo valida con `validar-paquete-demo.sh`** (IT-1413 e IT-1414): si uno no pasa, escribe «no pasó la validación; vea las líneas FALLA», borra ese paquete y su `.sha256` de la carpeta de salida y sale con **6** (los códigos 1, 2 y 5 son los de siempre: error, falta un programa o uso, y violaciones de la generación). El paquete no se versiona en el repositorio.

Requisitos de quien regenera: Docker, el SDK de .NET, `python3`, `gzip`, `openssl`, `tar` y `sha256sum`, y además `zip` y `unzip` si se arma el paquete de Windows; el guion los comprueba al empezar y sale con 2 nombrando el que falte.

Para comprobar a mano un paquete ya hecho, antes de copiarlo a otro equipo (solo lectura, no instala nada):
```bash
refaccionarias-platform/instalador/demo/validar-paquete-demo.sh instalacion-demo-<versión>-<rid>.tar.gz   # o el .zip
```
Sale 0 si está completo e íntegro, 1 si alguna comprobación falla (líneas `FALLA`) y 2 si falta un programa o se usa mal.

Medidas reales de una regeneración (IT-488, semilla 42, 75 días, volumen propuesta, 4 núcleos): ver `instalador/demo/LEEME.md`, sección «Medidas».

## Pendiente
Hecho: el preparador real de contraseñas (IT-445 fase B), la validación integral (IT-446, `reporte-validacion.md`) y el cierre de los puertos del cortafuegos al desinstalar (`desinstalar.sh` cierra las reglas que el instalador anotó; lo cubre `probar-cortafuegos-linux.sh`). Pendiente: Windows con el preparador real (la CI lo ve al marcar listo un PR que toque `instalador/demo`) y el recorrido en navegador.
