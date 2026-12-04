# IT-196 — Revisión (modo acotado, ciclo 1 de 2)

- **Veredicto: PASA**, sobre `5c3e1aa3`. No se fusiona sin Linux y Windows en verde en el PR #121.
- **Reserva:** cumplida (dos flujos, `probar-windows.ps1` y la ficha).
- **`workflow_call` en PR y push:** sin cambio de comportamiento. Con `inputs.version` vacío quedan el grupo `instalador-<ref>`, la cancelación, la caché de npm y la versión `0.0.0-ci.N`.
- **`liberacion.yml`:** `paquetes` necesita `version` e `instalador`; el flujo llamado es el del mismo commit y archiva el artefacto `paquetes` de esa corrida, el que Linux y Windows instalan. Una falla en cualquier trabajo impide archivar; Windows no se omite en `push` ni en `workflow_dispatch`.
- **Permisos:** `contents: read` en ambos, sin secretos ni `secrets: inherit`.
- **R3 (por lectura):** el sustituto pasa `migrar` al ejecutable real y sin argumentos sale con 1. El mensaje `El servicio no arrancó:` (`instalar.ps1`, `Arrancar-Y-Verificar`) solo sale si la migración terminó bien; se comprueban versión, archivos, base, marca, salud y privilegios. La restauración borra `servidor` con el sustituto y la copia en `$T` se borra en el `finally`.
- **Bloqueantes:** ninguno.
- **Menor 1:** `refaccionarias-platform/docs/10-sdd/checklist-liberacion.md:133-134` quedó atrasada: dice que `liberacion` arma los paquetes y no los instala, y pide comprobar `instalador` a mano. Fuera de la reserva.
- **Menor 2:** los `checkout` de `.github/workflows/instalador.yml` no llevan `persist-credentials: false`, que la liberación sí tenía antes de este cambio. El token es de solo lectura.
- **Comprobado:** actionlint (contenedor `--rm`, montaje de solo lectura): `liberacion.yml` sin hallazgos; `instalador.yml` solo SC2034 y SC2129 en el paso de MySQL, no tocado.
- **No verificado:** R3 en Windows PowerShell 5.1 y PowerShell 7 (en el PR #121 solo había terminado `Guiones` y `secretos`; `Paquetes` seguía en curso); la primera corrida de `liberacion`, ni las pruebas del instalador con una versión sin sufijo `-ci.N` (ensayar a mano desde `main` antes de la primera etiqueta).
- **Mutaciones:** ninguna (sin Windows aquí).
- **Limpieza:** sin procesos ni contenedores propios.
