# Auditoría de instalador, flujos y lista de liberación — 2026-12-04

Solo lectura sobre `/root/wt/TANDA-E1D` (`873b8960`). No se ejecutó ningún instalador ni prueba: todo sale de leer el código.
Rutas relativas a `refaccionarias-platform/` salvo `.github/`. L = Linux, W = Windows.

## Altos

| # | Hallazgo | Dónde | Efecto | Arreglo sugerido |
|---|---|---|---|---|
| A1 | Una actualización cortada a medias (apagón, reinicio, error al copiar o mover) se toma después como instalación nueva: `VERSION` ya pasó a `previa/` y solo se vuelve a escribir al terminar bien. La corrida siguiente borra `previa/`, migra sin respaldo previo y no restaura si falla. | L `instalador/linux/instalar.sh:136-143,477-479,666`; W `instalador/windows/instalar.ps1:105-112,471-476` | Se pierde la vuelta atrás con datos reales | Marca de «actualización en curso» escrita antes de mover y revisada al iniciar |
| A2 | El respaldo previo a actualizar se toma con el servicio en marcha; se detiene después. | L `instalar.sh:661-663`; W `instalar.ps1:667-670` | Si hay vuelta atrás, se pierde lo capturado entre el volcado y la parada | Detener el servicio y después volcar |
| A3 | (W) Un fallo al arrancar o al verificar puede salir como excepción y no como «falso»: el arranque del servicio y dos peticiones de verificación no la atrapan, y la rama de actualización no tiene `catch`. Lo mismo un fallo al copiar la versión. | `instalar.ps1:431,459,461,637,670-685,726` | No se restaura; el servicio queda detenido o con la versión fallida. La prueba de CI rompe la migración, que sí devuelve «falso» (confirmar con una prueba de arranque fallido) | `try/catch` que lleve a la restauración |
| A4 | Una sucursal con código de más de 7 caracteres, que la actualización conserva a propósito, no se puede restaurar en un equipo nuevo: la restauración instala en modo «nueva», que lo rechaza. | L `instalar.sh:156-160` y `restaurar.sh:243,265`; W `instalar.ps1:127` y `restaurar.ps1:261,287` | Respaldo válido que no se restaura | Eximir de la regla cuando se restaura |
| A5 | (W) La carpeta raíz de la instalación y las de programas, base y registro no cortan la herencia de permisos; solo se restringen algunas subcarpetas y a las demás se les agregan permisos. La prueba solo revisa secretos. | `instalar.ps1:144-151,248-249,479-481`; `instalador/pruebas/probar-windows.ps1:155` | Los permisos efectivos dependen de los de la unidad y pueden ser más amplios de lo necesario | Fijar permisos explícitos en la raíz y comprobarlos en CI |
| A6 | Al actualizar no se comparan los parámetros con los guardados: omitir una opción distinta de la de omisión (por ejemplo la base) hace que se use la de omisión. Con MySQL instalado por el guion y otro nombre de base, se prepararía una base vacía y la verificación de salud no lo distingue. | L `instalar.sh:49,172-175,298-327,553-558`; W `instalar.ps1:580-590` | El sistema puede quedar operando sobre una base vacía | Leer `parametros-instalacion.env` y negarse ante diferencias |

## Medios

| # | Hallazgo | Dónde |
|---|---|---|
| M1 | La recuperación manual indica restaurar la base con la cuenta `plataforma_app`, que solo tiene privilegios de datos tabla por tabla: no puede borrar ni crear la base. Debe ser la de migrar (la que usa el guion). | `instalador/LEEME.md:181` contra `LEEME.md:93` e `instalar.sh:492-494` |
| M2 | El flujo `instalador` no corre cuando cambian el servidor o la aplicación web, aunque el instalador depende de sus comandos y de su arranque. | `.github/workflows/instalador.yml:13-22` |
| M3 | Lista 2.4 («últimas siete ejecuciones diarias»): ningún flujo tiene disparador programado. No hay forma de juntar la evidencia. | `docs/10-sdd/checklist-liberacion.md:27`; `.github/workflows/*.yml` |
| M4 | Lista 11.5 (etiqueta y artefactos archivados): no hay flujo de liberación; la CI arma paquetes con versión de prueba, sin `--catalogos`, y los borra a los 3 días. | `checklist-liberacion.md:127`; `instalador.yml:80-92`; `instalador/comun/empaquetar.sh:63-70` |
| M5 | Lista 2.5 (`PI-PLA-01` a `05`): por nombre solo aparecen 01, 03 y 05 en `src/` e `instalador/`; 02 y 04 no tienen referencia (confirmar si existen con otro nombre). | `checklist-liberacion.md:28` |

## No revisado

Cifrado (`lib/cifrado.*`), `confiar-pc`, guiones de prueba salvo búsquedas puntuales, alertas de disco, saldos y timbrado (lista 5.5; ver P4 del acta INV-COM-FIN-CORE para tareas).
