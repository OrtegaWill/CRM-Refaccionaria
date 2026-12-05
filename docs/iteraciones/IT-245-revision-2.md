# IT-245 — Segunda revisión (DEC-170: seguridad y datos)

**Veredicto: PASA** (por lectura, ciclo 1 de 2). Condición: `instalador.yml` en verde en Linux y Windows antes de fusionar, porque ahí mueren «migrar sin respaldo» y «raíz heredando» y se prueba la cadena con nameConstraints en CryptoAPI.

- **Reserva:** PASA. Los 8 commits de IT-245 tocan solo `instalador/`, SPEC-INS-001, ADR-016, `checklist-liberacion.md` y la ficha.
- **N-01, restauración:** PASA. Solo restaura si hubo respaldo (`linux/instalar.sh:709-728`, `windows/instalar.ps1:783-800`); base vacía o `--restaurar-base` no restauran. Base de origen y de destino son la misma variable dentro de la corrida. El volcado es completo o no existe (`pipefail` y `-s`, `linux/lib/comun.sh:61-65`; `Volcar-Base` lanza o devuelve falso) y sin él no se migra. Servicio detenido antes. Ningún EXIT trap borra la base ni los respaldos, y `conservar_previos` no poda `*-antes-de-instalar` (patrón `-v`). Pruebas: `probar-linux.sh:475-485`, `probar-windows.ps1:602-616`.
- **N-02, NTFS:** PASA. La raíz queda con SYSTEM/Admins F y LocalService RX (`windows/instalar.ps1:270`). La escritura del servicio sigue explícita: `archivos` M (:275), `datos` M con `mysql-error.log` dentro (:351, :382), llave R (:292). `registro` solo lo escriben el instalador y la tarea de respaldo (SYSTEM, :858). Linux `registro/` 750 root: solo lo escribe root.
- **N-03, autoridad:** PASA. nameConstraints crítica con permitted DNS/IP. Máscaras bien en los dos sistemas (`linux/lib/comun.sh` `restriccion_openssl`, `windows/lib/comun.ps1:509-525`). Sin inyección en `-addext` (`--direccion` limitado a `[A-Za-z0-9.:-]`). Una dirección no admitida se niega antes de cambiar nada (`windows/instalar.ps1:205-211`, igual en Linux). Una autoridad anterior se conserva con aviso.

**Menores (no bloquean):**
1. `linux/lib/comun.sh:66-69` `cargar_base` hace DROP antes de comprobar el `.gz` (Windows descomprime antes). Un `gzip -t` previo evitaría dejar la base vacía con un archivo dañado. Viene de antes y lo comparte la actualización.
2. `windows/lib/comun.ps1:56` `/inheritance:r` conserva las ACE explícitas que ya tuviera una raíz creada a mano; la prueba (:326) solo cubre una carpeta nueva.
3. `--direccion` admite `.com` o `com` (restricción amplia) y, en Windows, `Es-Ip("10")` da la IP de SAN 0.0.0.10 contra `DNS:10`: la cadena falla (afecta disponibilidad, no seguridad).
4. Si una restauración N-01 se corta, repetir respalda la base a medias. El LEEME (:91) debería decir que se use el primer `…-antes-de-instalar`.

**No verificado:** de punta a punta (sin pwsh, root ni MySQL; la revisión era de solo lectura), y las 3 mutaciones no se repitieron aquí: quedan en la CI.

Limpieza: sin procesos ni contenedores propios.
