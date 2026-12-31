# Guía: actualizar el servidor de una sucursal en producción

Una página para el día en que la sucursal ya opere con datos reales y llegue una versión nueva. El detalle y las opciones están en `refaccionarias-platform/instalador/LEEME.md` (secciones «Reinstalar y actualizar» y «Recuperación»); si esta guía y el LEEME difieren, vale el LEEME. No hay un proceso aparte para «actualizar solo el programa»: se usa el mismo instalador, y si la versión no trae migraciones la base no cambia, pero el respaldo previo se hace igual.

## Antes (15 minutos)
1. Verifique el paquete nuevo con su archivo `.sha256`.
2. Confirme que el último respaldo programado (el diario, en otra unidad) terminó correcto. Es independiente del respaldo previo que hace el instalador.
3. Elija un momento sin ventas: el servicio se detiene durante la actualización.
4. Si la sucursal está enlazada con el central, actualice ambos juntos; si no, la conciliación diaria puede alertar y la alerta no se apaga sola.
5. Guarde el paquete de la versión instalada (`<carpeta>/VERSION`): sirve para renovar el certificado o restaurar.

## Actualizar
- **Linux:** descomprima el paquete y, desde su carpeta, `sudo ./instalar.sh`.
- **Windows:** PowerShell como administrador, `.\instalar.ps1`.
- Use la misma carpeta y el mismo nombre de servicio. No dé más opciones: el puerto y las de respaldo que se omitan se toman de `configuracion/parametros-instalacion.env`. Si ese archivo no se puede leer, el instalador se detiene sin cambiar nada y dice qué opciones dar.
- No use `--modo` (se ignora) ni `instalar-demo`.

## Qué hace el instalador
1. Respaldo previo de la base en `<carpeta>/respaldos/AAAAMMDD-HHMMSS-v<versión anterior>.sql.gz`; si falla, no cambia nada.
2. Pasa los archivos anteriores a `<carpeta>/previa/`.
3. Con el servicio detenido, aplica las migraciones pendientes (ninguna, si no las hay) y arranca en «solo verificar».
4. Si algo falla, restaura archivos y base del respaldo, arranca la versión anterior y termina con error explicado.

Se conservan los datos, las contraseñas, las PCs activadas y el certificado; no se emite otro código de activación. Se guardan los 3 últimos respaldos previos y el recién hecho nunca se borra.

## Después
- Abra la aplicación, compruebe que `<carpeta>/VERSION` diga la versión nueva y haga una consulta de reportes o una venta de práctica según el procedimiento de la sucursal.
- Si falló y se volvió atrás, no repita a ciegas: lea el mensaje y la sección «Recuperación» del LEEME.

## Cuidados
- Una misma versión con contenido distinto se rechaza: cambie el número de versión.
- Si instala en otra carpeta, esa no hereda contraseñas ni llave maestra; cópielas a `secretos/` o use `restaurar`.
- Los catálogos del SAT solo se recargan en la actualización si la instalación los tiene marcados como cargados; lo fiscal sigue sujeto a lo que cierre el contador (DEC-310).
- Esta guía no cubre el central ni su dominio; eso lo describe `instalador/central/LEEME.md`.
