# IT-210 — Revisión acotada (ciclo 1 de 2)

- **Revisado:** `edfde892` contra la base `39553396`. Solo lectura: sin instalar, sin contenedores, sin push.
- **Veredicto: NO PASA** (un bloqueante, de documentación; no se halló defecto en la clasificación ni en las negativas).

## Bloqueante

1. `refaccionarias-platform/instalador/LEEME.md:90` da un remedio que no funciona: «Si la primera PC ya está activada… repita con otro `--primera-pc-nombre`».
   - `Sincronizacion.Aplicacion/CasosDeUsoDeActivacion.cs`, `GenerarCodigoDeLaPrimeraPc`: con una PC activa en la sucursal, **cualquier** nombre nuevo devuelve `NecesitaConfirmacion` sin `--confirmar`, y el instalador nunca lo pasa (`linux/instalar.sh`, bloque «primera configuración»; `windows/instalar.ps1:861-865`).
   - Al repetir, la versión ya está anotada (modo `igual`): no pide código, así que «termina bien» sin entregar ninguno.
   - Lo correcto es `comando.sh` / `comando.ps1 codigo-primera-pc … --confirmar` (el mensaje de error del instalador ya lo dice).
   - Falta además avisar: ese fallo corta antes de mostrar la clave de recuperación. Si esa corrida generó `secretos/respaldo.clave` (carpeta nueva con `--respaldo-destino`), la clave no se muestra ni en la repetición. Es el caso normal de «misma sucursal con datos». Corregir también la frase «LEEME dice cómo seguir» del reporte.

## Comprobado por lectura

- **Reserva:** los 10 archivos del cambio están en ella. `bash -n` de cuatro guiones y `git diff --check`: pasan.
- **Criterios §5.1 y D-P1 a D-P6:** vacía, otra aplicación, otra sucursal, misma sucursal, no determinable y confirmación que no salta negativas, iguales en Linux y Windows. Empresa por identificador fiscal y sucursal por código, como `PrimeraConfiguracion.cs`; textos SQL escapados.
- **Negativas:** con MySQL existente ocurren antes de crear carpeta, base o cuentas. Con MySQL propio ocurren antes de `preparar_base`, pero después de carpeta, secretos y arranque o registro del servicio de MySQL; bases y cuentas no cambian.
- **Windows (PowerShell 5.1):** no se vio error de sintaxis ni construcción exclusiva de PowerShell 7; los tres `.ps1` conservan BOM. No sustituye al análisis ni a la ejecución.
- **Regresión:** actualizar, versión igual, recuperar y restaurar no entran en la comprobación; reinstalar con la configuración guardada de esa base y sucursal la omite. `Buscar-Mysql` solo se movió. `Guardar-Parametros` adelantado crea su carpeta.

## No verificado

- No hay pull request: sin CI de `probar-linux.sh`, `probar-existente-linux.sh`, respaldo y restauración, ni nada de Windows (exige PR listo, DEC-109).
- Mutaciones de la ficha: no se corrieron (solo lectura). Por lectura, las cinco tienen prueba que debería matarlas; «crear antes de clasificar» en Linux se apoya además en una comprobación de orden del texto.
- Ninguna prueba activa una PC antes de confirmar sobre la misma sucursal.

## Menores

- SPEC-INS-001 §5.1: la fila de la tabla sigue diciendo «misma sucursal (mismo código)»; la regla exige también el identificador fiscal.
- Con la configuración guardada de esa base y sucursal no se comprueba nada, ni siquiera «otra aplicación» (si alguien cambió el contenido de la base). Conforme a D-P5 y §5.1; conviene saberlo.
- Confirmar con otro `--admin-nombre-acceso` crea un administrador más sobre datos existentes (conducta previa de `primera-configuracion`); el LEEME no lo dice.

## Cuestiones «para decidir» del reporte

| Cuestión | ¿Bloquea? | ¿Quién decide? |
|---|---|---|
| Sin respaldo previo al confirmar | No: §5.1 no lo pide y el LEEME lo advierte | **Dueño:** si el instalador debe respaldar (o restaurar al fallar `migrar`); es cambio de especificación. Recomendado antes de usarlo con datos reales |
| Primera PC ya activada: el último paso falla | La conducta no (ya ocurre al reinstalar); **el texto del LEEME sí** | Coordinador: corregir el texto ahora; que el instalador avise sin fallar y muestre la clave puede ir en otra iteración |
| Organización registrada se conserva aunque se dé otro nombre | No: evita duplicar | Coordinador; sin decisión del dueño |
| La negativa en modo `instalar` deja arrancado el MySQL propio | No: base y cuentas intactas | Coordinador; sin decisión del dueño |

El cierre (matriz, casos de prueba, `docs/estado.md`) es tarea del coordinador, no una decisión.

Limpieza: sin procesos ni contenedores propios.

## Ciclo 2 (último)

- **Revisado:** `c84f9693` y `0b1cee64` (desde `edfde892`). Solo lectura: sin contenedores, sin pruebas de ejecución, sin push.
- **Veredicto: PASA** (condicionado a la CI de Linux y Windows antes de fusionar, DEC-109).

### Comprobado por lectura

- **Reserva:** los archivos de los dos commits están en ella. `bash -n` de los guiones de Linux tocados y de las pruebas, y `git diff --check`: pasan.
- **Bloqueante del ciclo 1:** corregido (`instalador/LEEME.md`). `codigo-primera-pc … --confirmar` existe con esas opciones (`ComandosDelServidor.cs:379`). La receta de la clave concuerda con ambos guiones: en versión igual no se pide código, sin el archivo de clave se genera otra, se muestra y se respalda.
- **SPEC §5.1:** tabla corregida; los puntos de R5 y R6 describen lo construido.
- **R5:** actúa en todo modo distinto de instalación nueva y antes de cambiar la instalación; lo dado manda; lo ilegible o no válido detiene y pide las opciones. Rangos de puerto y días equivalentes en Linux y Windows; patrones de destino iguales a la validación de entrada de cada sistema.
- **R6:** solo tras actualización terminada; el recién hecho se excluye por nombre y, si no está, no se borra nada; quedan 3 en total aun con el reloj atrasado. `antes-de-recuperar` no coincide con el patrón. Paridad correcta (solo difieren mayúsculas y orden de nombres con la misma marca de tiempo, sin efecto práctico).

### Puntos «a confirmar» del programador

| Punto | Juicio |
|---|---|
| R5 también en versión igual y recuperar; tras desinstalar es instalación nueva | Aceptado: conforme a §5.1 y DEC-209. Conviene que el dueño sepa que tras desinstalar vuelven el puerto 443 y «sin respaldo» si se omiten |
| Destino conservado no disponible: avisa y sigue; el dado a mano se niega | Aceptado: escrito en SPEC y LEEME; R5 no pide frenar la actualización |
| `--respaldo-destino ""` no desprograma | Aceptado como conducta previa, no bloquea. Menor: la configuración queda sin destino pero la tarea y `respaldo.conf` siguen con el anterior; falta decirlo en el LEEME |
| R6 no cuenta ni borra `antes-de-recuperar`; la actualización fallida no borra | Aceptado: conforme a §5.1. Esos volcados crecen sin límite |

### No verificado

- CI: `probar-linux.sh` de punta a punta, respaldo y restauración en Linux, y Windows en ejecución (PowerShell 5.1 incluido). Las pruebas y mutaciones locales del programador no se repitieron.

Limpieza: sin procesos ni contenedores propios.
