# Actualizar un servidor de sucursal (Linux) a la versión nueva

Guion para el administrador (IT-932, SPEC-INS-001). Sirve para pasar de la versión instalada (N) a la siguiente (N+1) sin perder datos. Donde dice `<carpeta>` use la de la instalación (por omisión `/opt/plataforma`). No escriba contraseñas ni claves en la línea de comandos ni en mensajes: use los valores que su instalación ya tiene.

## Antes de empezar
1. Tenga a la mano la **clave de recuperación** que mostró el instalador (guardada fuera del servidor). Sin ella un respaldo no se puede restaurar.
2. Descargue el paquete nuevo y su archivo `.sha256`; compruebe `sha256sum -c <archivo>.sha256` (debe decir `OK`). Desempaquételo en una carpeta que solo root pueda escribir.
3. Avise a las cajas: el servicio se reinicia unos segundos. Elija una hora sin ventas en curso.
4. Compruebe que el servicio está sano: `systemctl is-active plataforma-sucursal` y `<carpeta>/comando.sh verificar-datos` (debe decir `Resultado: PASA`).

## Paso 1. Respaldo manual y copia fuera del servidor
1. `sudo <carpeta>/respaldo.sh`. Debe terminar con «Respaldo correcto».
2. Anote la ruta del archivo `.respaldo` más reciente en su destino de respaldos y cópielo a otra unidad. Es su vuelta atrás completa.
3. Anote la huella de la autoridad local (la que dio el instalador) y la versión instalada (`cat <carpeta>/VERSION`).

## Paso 2. Actualizar
1. Entre a la carpeta del paquete nuevo.
2. Corra `sudo ./instalar.sh` con los **mismos parámetros** de la primera instalación (puerto, dirección, base, MySQL, datos de la sucursal). El instalador toma de la instalación lo que omita (puerto y opciones de respaldo); la base y el MySQL deben ser los mismos o se niega sin cambiar nada.
3. Espere el final. El instalador hace por su cuenta un respaldo previo, migra la base, reinicia el servicio y verifica la salud.
4. Una actualización **no** muestra otro código de activación ni otra contraseña temporal. Si los mostrara, deténgase y avise.

Si el instalador dice que el paquete «está alterado o incompleto», no se cambió nada: descargue otra vez el paquete y repita la suma de comprobación.

## Paso 3. Comprobar
- [ ] `cat <carpeta>/VERSION` muestra la versión nueva.
- [ ] `systemctl is-active plataforma-sucursal` dice `active` y la aplicación abre por HTTPS sin advertencias en una PC.
- [ ] `<carpeta>/comando.sh verificar-datos` dice `Resultado: PASA`.
- [ ] La huella de la autoridad local es la misma que anotó. El certificado no cambia al actualizar.
- [ ] Los datos de la sucursal (ventas, existencias, usuarios) son los de antes: revise unos documentos conocidos.
- [ ] `<carpeta>/comando.sh marca-instalacion leer` muestra el mismo tipo de instalación de antes.

## Si algo falla
- **Falla la migración o la verificación:** el instalador restaura solo el respaldo previo y deja la versión anterior funcionando; el mensaje final dice dónde conservó la base que dejó la versión nueva. Verifique con el Paso 3 que sigue en la versión N y avise antes de reintentar.
- **Repetir la actualización** con el mismo paquete es seguro: si ya está instalada la misma versión no cambia nada ni aplica migraciones otra vez.
- **Recuperar desde el respaldo del Paso 1** (último recurso, equipo sin instalación): `sudo <carpeta-del-paquete>/desinstalar.sh --carpeta <carpeta> --borrar-todo --confirmo-borrar-todo` (esto borra la instalación y la base de ESTE equipo: hágalo solo con el respaldo ya copiado fuera), y después `sudo ./restaurar.sh --respaldo <archivo>.respaldo` con el paquete de la misma versión o una posterior; la clave de recuperación va en la variable `PLATAFORMA_CLAVE_RECUPERACION` o se teclea cuando se pide.

## Cómo se prueba esto (para quien mantiene el instalador)
`instalador/pruebas/probar-actualizar-desde-anterior-linux.sh` instala N, carga datos de dos sucursales, actualiza a N+1 y comprueba datos, marca, certificado, migraciones, segunda corrida, actualización rota y restauración (AC-932-1 a AC-932-5). Corre en una máquina desechable (la CI), no en un servidor real. Windows queda para una ficha posterior, cuando exista un equipo Windows local.
