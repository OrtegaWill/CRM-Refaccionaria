# IT-242 — Segunda revisión (DEC-170, seguridad)

- **Fecha:** 2026-12-04. **Revisor:** sesión distinta a la del programador. Solo lectura: sin compilar, sin pruebas, sin contenedores.
- **Base:** `e55bf8ff..61e428c5` (rama `iter/IT-242-ins-inicializacion`).
- **Veredicto: PASA** (IN-4 e IN-5), con dos observaciones no bloqueantes.

## Comprobaciones
1. Exclusividad: PASA. Todo el diff está en `instalador/`, la ficha y la ampliación (`ConcesionDePrivilegios.cs` y las dos pruebas de `Pruebas/Integracion/Datos/`).
2. IN-4, nunca borra datos en uso: PASA. La marca se crea solo dentro de `if [ ! -d "$ddir/mysql" ]` (`linux/instalar.sh:353`, `windows/instalar.ps1:350`) y se quita, con fallo explícito si no puede, justo después del `ALTER USER` (`linux/instalar.sh:385`, `windows/instalar.ps1:379`). `preparar_base` (que crea la base) corre después, así que con marca nunca hay base. La marca y `ddir` salen del mismo `$CARPETA` (no hay ruta cruzada) y `ddir` lleva sufijo literal (`datos/mysql`), nunca vacío. Los respaldos no incluyen `datos/` (`linux/respaldo.sh:5`, `windows/respaldo.ps1:9`): restaurar no puede traer una marca vieja. Actualizar sin marca no rehace nada (prueba `probar-inicializacion-linux.sh:73-77`). Solo aplica en modo `instalar`.
3. IN-4, cuenta administradora protegida: PASA. Tras rehacer, `nuevo=1` obliga al `ALTER USER`; los tres cortes (inicializando, antes y después de proteger) quedan protegidos al repetir (`probar-inicializacion-linux.sh:64-72` y su par de Windows). Linux comprueba que MySQL quedó detenido antes de `rm -rf`. El corte con instalador anterior (sin marca) queda documentado en el LEEME, como dice la ficha.
4. IN-5, ninguna cuenta sin permisos: PASA. Servidor: concede `LOCK TABLES` en la forma correcta antes de retirar nada (`ConcesionDePrivilegios.cs:131-145`). Instalador: `GRANT` antes que `REVOKE IF EXISTS` en el mismo lote, que se detiene al primer error (`lib/comun.sh:217`, `instalar.ps1:165-168`). Restaurar una versión de una cuenta devuelve `ALL` sobre la forma escapada, que da acceso a la base literal (prueba `IN5_lo_devuelto_...`).
5. IN-5, ninguna cuenta con más: PASA. Lo trasladado es exactamente lo que la cuenta tenía sobre la forma sin escapar; los permisos sobrantes en la forma escapada se retiran uno a uno y se conserva `LOCK TABLES` (pruebas `IN5_una_instalacion_con_el_permiso_sin_escapar_...` con `LOCK TABLES` y `ALL PRIVILEGES`, convergencia idempotente `(0, 0)`). Con `partial_revokes=ON` no se escapa (`ConcesionConRevocacionesParcialesPruebas.cs`). Base sin guion bajo (`plataforma`): `destino == otraForma`, sin cambio. `plataforma_mig` antigua conserva la forma sin escapar: documentado en el LEEME con los pasos para cerrarlo. Si queda un permiso sin escapar que la cuenta de migrar no puede retirar, `migrar` falla con error (no en silencio).
6. Secretos y datos reales: PASA. Ninguno.

## Observaciones (no bloquean)
- O1 (IN-4): la creación de la marca se sincroniza (`sync`), su retiro no. En la práctica el siguiente `fsync` de InnoDB confirma el diario del sistema de archivos, pero un `sync` tras el `rm -f` (y una guarda que se niegue a rehacer si existe `$ddir/$BASE`) cerraría el caso sin depender de eso.
- O2 (IN-5): `permisos_sin_escapar` / `Permisos-SinEscapar` leen los privilegios de la cuenta de operar con el anfitrión con que se conecta y los aplican a todos sus anfitriones. Hoy el instalador da lo mismo a todos, así que no da de más; si alguien los igualó a mano de forma distinta, otro anfitrión podría recibir lo del primero hasta que `migrar` converja.
- Las pruebas nuevas de `CuentasDeBaseDeDatosPruebas.cs` no llevan límite de tiempo por prueba (DEC-103, regla 2), igual que las 16 que ya tenía el archivo; la nueva clase sí (`Timeout = 120_000`).

Limpieza: sin procesos ni contenedores propios (no se levantó nada).
