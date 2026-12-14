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
El paquete DEMO es un paquete normal con `demo/` dentro («todo en uno»). Con él, `sudo ./instalar.sh --modo 3 --direccion mi-servidor` (Windows `.\instalar.ps1 -Modo 3 -Direccion mi-servidor`) instala la demo; sin `--modo` y con terminal aparece el menú **1** base limpia · **2** base limpia con los catálogos del SAT · **3** demostración completa. El modo 3 solo va sobre una base **vacía** (si no, se niega con código 3), trae su propia organización (no admite los datos del negocio), marca la base como demo (`tipo=demo`, `catalogos=cargados`) y no caduca. Reinstalar o actualizar nunca preguntan ni cargan la demo.

## Taller y facturación en la demo (IT-589)
La demo muestra Taller y Facturación porque el instalador deja `banderas.json` en `<carpeta>/wwwroot/`; una instalación productiva no lo tiene. Al abrir la
aplicación después de instalar o restablecer, recargue la página.

## Pasar la demo a productiva: restablecer a limpia (IT-487)
`sudo ./restablecer-limpia.sh --carpeta <carpeta>` (Windows `.\restablecer-limpia.ps1 -Carpeta <carpeta>`). **Borra** la base demo: se pide teclear exactamente `RESTABLECER`, antes se guarda un respaldo cifrado verificado en `respaldos-previos/` (con la historia de la demo; la clave se muestra una sola vez si la instalación no tenía una) y la base se recrea con migraciones y catálogos del SAT, marcada productiva y sin organización. Solo opera sobre una base marcada demo. Detalle: `instalador/LEEME.md`.

## Cuándo se niega (y no cambia nada)
La base no empieza con `demo_`; la carpeta o el servicio son los de producción por omisión; la carpeta tiene una instalación (de cualquier tipo); el equipo ya tiene otra instalación y no se dio `--junto-a-otra-instalacion` (con ella conviven sin tocarse); un puerto está ocupado; el paquete o el volcado están alterados; la `huellaMigraciones` del manifiesto no es la del paquete (respaldo de otra versión). Salida de error con código 3.

## Reinstalar o quitar
`desinstalar.sh --carpeta <carpeta> --nombre-servicio <servicio> --borrar-todo --confirmo-borrar-todo` (Windows: `desinstalar.ps1 … -BorrarTodo -ConfirmoBorrarTodo`) y volver a instalar para obtener contraseñas nuevas.

## Regenerar el paquete (quien arma la versión)
```bash
refaccionarias-platform/instalador/demo/regenerar-demo.sh --semilla 1 --fin 2026-12-08 --version 1.0.0-demo --salida /ruta/fuera/del/repositorio
```
Compila, genera con los flujos reales, valida (se detiene si hay violaciones), vuelca y arma los paquetes Linux y Windows. El paquete no se versiona en el repositorio. Necesita Docker y el SDK de .NET.

Medidas reales de una regeneración (IT-488, semilla 42, 75 días, volumen propuesta, 4 núcleos): ver `instalador/demo/LEEME.md`, sección «Medidas».

## Pendiente
Hecho: el preparador real de contraseñas (IT-445 fase B) y la validación integral (IT-446, `reporte-validacion.md`). Pendiente: Windows con el preparador real (la CI lo ve al marcar listo un PR que toque `instalador/demo`), recorrido en navegador y cerrar el puerto del cortafuegos al desinstalar (el instalador abre el 8461 y no lo cierra; ciérralo a mano).
