# IT-242 — Revisión acotada (ciclo 1 de 2)

**Veredicto: PASA** (HEAD de código `61e428c5`; condicionado a la CI en verde, Linux y Windows: la rama no está subida).

- **Reserva:** los 14 archivos del diff están en la reserva y su ampliación.
- **Paridad Linux/Windows:** IN-4 (marca, rehacer, quitarla tras proteger) e IN-5 (escape, `partial_revokes`, traslado, restauración) equivalentes, según lectura.
- **Pruebas corridas:** `bash -n`; `probar-inicializacion-linux.sh` pasa (4 de 4); `probar-existente-linux.sh` contra el MySQL compartido, con candado: pasa completa en la segunda corrida. La primera falló en «§5.1: la negativa cambió la base o las cuentas (otra sucursal)»; la base de la rama (merge-base) pasó y la repetición también. Causa probable (no demostrada): esa foto incluye todo `mysql.user` y `mysql.db` del servidor compartido.
- **Mutaciones (3), todas mueren con falla limpia:** sin crear la marca IN-4; sin borrar la carpeta de datos con marca; `base_en_permisos` sin escapar (aserciones simuladas de `probar-existente-linux.sh`).

**Bloqueantes:** ninguno.

**Menores:**
1. `instalador/linux/instalar.sh:385` quita la marca sin `sync` de la carpeta; la marca autoriza `rm -rf` de los datos. En Windows (`windows/instalar.ps1:379`) tampoco se fuerza a disco. Riesgo muy bajo; conviene el `sync` tras el `rm`.
2. El traslado de permisos de una a dos cuentas en Windows (`windows/instalar.ps1:399-423`, `Permisos-SinEscapar`) no tiene prueba que lo ejecute; en Linux sí (`probar-existente-linux.sh`).
3. `probar-existente-linux.sh` (función `foto`, anterior a esta iteración) es sensible a actividad ajena en un MySQL compartido.

**No verificado:** compilación y pruebas .NET (incluidas las IN5 y su mutación en `ConcesionDePrivilegios.cs`), `probar-linux.sh` y `probar-windows.ps1` completos, `probar-inicializacion-windows.ps1` (sin PowerShell aquí), shellcheck y analizador de PowerShell, Windows real.

Limpieza: sin procesos ni contenedores propios; sin bases ni cuentas de prueba en el MySQL compartido. Las copias quedan en el directorio temporal de la sesión (se pidió no borrar).
