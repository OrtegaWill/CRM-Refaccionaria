# IT-245 — Revisión acotada (ciclo 1 de 2)

- **Fecha:** 2026-12-04. **HEAD revisado:** `2e40d762`. Solo los commits de IT-245 (sobre `11588a74`, IT-242).
- **Veredicto: PASA** por lectura y pruebas locales. **No se fusiona sin `instalador.yml` en verde en Linux y Windows** (aún no hay PR).

## Comprobado
- **Reserva:** los commits propios solo tocan `instalador/`, SPEC-INS-001, ADR-016, `checklist-liberacion.md` y la ficha. Lo demás del diff llega por las fusiones.
- **N-01 a N-05 y menores de IT-242:** código, prueba y enmienda presentes. Paridad Linux/Windows correcta; en Linux N-02 es `registro/` 750.
- **Local:** `bash -n` de todos los `.sh`; `probar-autoridad-linux.sh` e `probar-inicializacion-linux.sh` pasan (OpenSSL 3.0.2).
- **DER de Windows:** la lógica de `Extension-NombresAutoridad`, portada a un guion aparte, da bytes idénticos a los de openssl (no es una ejecución del `.ps1`).
- **`.ps1` por lectura:** sin errores encontrados; conservan BOM; MySQL escribe su registro en `datos\` (con M), así que la raíz RX no lo bloquea.
- **CI:** `instalador.yml` → `probar-linux.sh` (llama a autoridad e inicialización) y `probar-windows.ps1` (llama a inicialización Windows). Conectadas.

## Mutaciones (en copia propia)
1. Restricción sin DNS (`linux/lib/comun.sh`): muere en `probar-autoridad-linux.sh`.
2. Sin la guarda de base junto a la marca IN-4 (`linux/instalar.sh`): muere en `probar-inicializacion-linux.sh`.
3. `autoridad_admite` admite todo: muere en `probar-autoridad-linux.sh`.

## No verificado
- Ejecución de los `.ps1` y de `probar-linux.sh` (N-01, N-02, N-03 instalado, N-04, IN-5): requieren CI. Sin `pwsh` ni `shellcheck` aquí.
- Mutaciones de la ficha «migrar sin respaldo», «raíz heredando» y quitar `nameConstraints` de los instaladores: por lectura, las pruebas de punta a punta las detectarían.
- Que CryptoAPI acepte el certificado del servidor bajo la restricción (`CN=`).

## Bloqueantes
Ninguno.

## Menores
1. `linux/instalar.sh:477-492` y `windows/instalar.ps1:475-496`: `--renovar-autoridad` borra la autoridad anterior antes de crear la nueva; si la creación falla, se pierde. Un corte entre el certificado y `.nombres` deja el aviso falso «sin límite».
2. `windows/instalar.ps1`, `Migrar-InstalacionNueva`: si `Restaurar-Base` lanza excepción, el error no dice la ruta del respaldo (sí salió antes en pantalla).
3. N-01 no deja marca: tras un apagón a media migración, la repetición respalda la base a medias; el respaldo original queda en `respaldos/`.
4. `linux/restaurar.sh:168` y `windows/restaurar.ps1:163`: el mensaje invita a cambiar el nombre sin decir que uno nuevo exige `--renovar-autoridad`.
5. `windows/instalar.ps1:270`: los permisos explícitos que ya tuviera una carpeta preexistente se conservan en la raíz.
6. La rama va un commit (checkpoint) detrás de `origin/main`.

Limpieza: sin procesos ni contenedores propios. Por indicación no se borró la copia `/tmp/claude-0/rev-IT-245`.
