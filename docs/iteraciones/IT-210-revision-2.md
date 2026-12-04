# IT-210 — Segunda revisión (pérdida de datos y seguridad)

- **Fecha:** 2026-12-04. Revisor, segunda revisión delicada (DEC-170). Solo lectura, sin corridas propias (no se crean ni borran bases en el MySQL compartido).
- **Base:** diff `origin/main...edfde892`, ficha IT-210, SPEC-INS-001 §5.1, ficha D de `docs/borradores/fichas-dec204.md`.
- **Veredicto: PASA** contra §5.1 (Linux por lectura más la evidencia del programador; Windows solo por lectura, su ejecución queda a la CI al marcar listo, DEC-109). Con un riesgo abierto (R1) que decide el coordinador.

## Comprobaciones

| # | Busqué | Resultado |
|---|---|---|
| 1 | Base ajena o con datos tratada como vacía | PASA. `base_vacia` cuenta tablas, vistas, rutinas, eventos y disparadores (`linux/lib/comun.sh:110`, `windows/lib/comun.ps1:329`) y antes `clasificar_base` exige SELECT, EXECUTE, EVENT y TRIGGER globales o sobre la base; si no, «indeterminada» y se niega (`comun.sh:146-148`). Base validada por expresión (`instalar.sh:89`): sin inyección en el nombre. |
| 2 | Tratada como la misma sucursal | PASA. Exige código y RFC (`comun.sh:137-141`), valores con `sql_cadena` / `Texto-Sql`; prueba con comillas. Estructura sin sucursales = otra sucursal salvo configuración guardada de la carpeta (`instalar.sh:222`, `instalar.ps1:195`). |
| 3 | Crear cuentas o privilegios antes de negarse | PASA. MySQL existente: antes de `mkdir` (`instalar.sh:234-244`, `instalar.ps1:211-229`). MySQL del instalador: después de arrancarlo y antes de `preparar_base` (`instalar.sh:402`, `instalar.ps1:392`); `instalar_mysql_local` no crea base ni cuentas. Las pruebas comparan volcado y `mysql.user`/`mysql.db` antes y después de cada negativa. |
| 4 | La confirmación salta negativas | PASA. Solo actúa en `misma_sucursal` (`instalar.sh:229`, `instalar.ps1:200`). |
| 5 | Exposición de contraseñas | PASA. El cnf temporal va en carpeta 700 con umask 077 y trampa EXIT (`instalar.sh:236-243`); en Windows en carpeta con ACL solo SYSTEM y Administradores, borrada en `finally` (`instalar.ps1:221-228`). Ninguna clave en argumentos ni en mensajes. |
| 6 | Quedar a medias sin respaldo al confirmar | **Existe (R1).** Ver abajo. |

## Riesgos abiertos (no son defecto contra §5.1; decide el coordinador)

- **R1 (pérdida de datos).** Con `--confirmo-base-con-datos`, el flujo `nueva` corre `guardar_parametros` → `migrar_base` → `configurar_primera_vez` sin respaldo previo ni restauración (`linux/instalar.sh:761-763`, `windows/instalar.ps1:792-794`); la actualización sí respalda. Si una migración falla a medias, la base de producción queda a medias, y como la configuración ya quedó guardada, la siguiente corrida no vuelve a avisar. Solo lo mitiga el LEEME (`instalador/LEEME.md:89`) y el AVISO no pide respaldar. §5.1 no lo exige. Recomendación: enmienda de §5.1 para respaldar automáticamente (como en actualizar) antes de migrar cuando se confirmó, o como mínimo que el AVISO lo diga. No usar con cliente hasta decidirlo.
- **R2.** Con la configuración guardada de la misma base y sucursal (`instalar.sh:212-216`) no se clasifica nada, ni siquiera «otra aplicación». Conforme a §5.1 («instalación nueva»), pero tras desinstalar con un MySQL existente la base pudo cambiar de dueño.
- **R3 (menor).** Con `partial_revokes` activo, una cuenta con SELECT global y revocación parcial sobre la base vería la base vacía; `preparar_base` crearía cuentas antes de fallar el GRANT. Caso improbable.
- **R4.** Si la base viene de otra carpeta, se genera una llave maestra nueva (`instalar.sh:270`) y lo cifrado no abre; lo advierte el LEEME.

## Sin verificar

Windows en ejecución (no hay PowerShell aquí) y `probar-linux.sh` de punta a punta: los corre la CI.

Limpieza: sin procesos ni contenedores propios.
