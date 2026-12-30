# Lecciones de la construcción

Registro breve que mantiene el coordinador. Cada lección dice qué pasó, qué costó y qué cambió. Al cerrar cada ola, el coordinador revisa este archivo y convierte en regla lo que se repite (DEC-108).

| # | Fecha | Qué pasó | Costo | Qué cambió |
|---|---|---|---|---|
| L1 | 2026-11-30 | Se fusionó IT-007 con la detección de secretos en rojo | Incidente y una iteración extra (IT-009) | Antes de fusionar se comprueba `gh pr checks` en verde (DEC-077) |
| L2 | 2026-12-01 | Una corrida de pruebas colgada pasó más de un día al 151 % de CPU | Servidor saturado y pruebas con fallos falsos | Tope de tiempo, limpieza y una corrida a la vez (DEC-103 y DEC-104) |
| L3 | 2026-12-01 | Los programadores reportaron «verificar en verde», pero la CI estaba en rojo: el bundle pasaba de 500 kB (IT-016) y faltaba prettier (IT-020) | Un ciclo de revisión cada vez | **Antes de lanzar al revisor, el coordinador comprueba `gh pr checks` en verde sobre el HEAD** |
| L4 | 2026-12-01 | Algunas pruebas verificaban con la misma constante que el código: SHA-256 en IT-017, y la bandera leída del `entorno.ts` sustituido en las pruebas | Dos ciclos extra en IT-017 | Las pruebas de contrato usan literales propios; las banderas se verifican como texto |
| L5 | 2026-12-01 | Un contrato de API demasiado general obligó a resolver 11 dudas después de programar (IT-020) | Un ciclo de ajustes | **El contrato detallado se escribe antes de lanzar,** como SPEC-SYN-001 §5 y SPEC-CORE-002 §5.1 |
| L6 | 2026-12-01 | Un agente se quedó repitiendo su reporte y no recibía mensajes | Tokens perdidos | Si un agente repite su reporte sin avanzar, se detiene y se lanza uno nuevo con un encargo corto |
| L7 | 2026-12-01 | Ramas encadenadas no actualizadas con main antes de revisión | Hallazgos de proceso repetidos | **El coordinador fusiona main en la rama antes de lanzar al revisor** |
| L8 | 2026-12-01 | Fallas de Windows que solo se ven en Windows (zona IANA) | Habría roto la instalación en Windows | La CI corre en Windows y en Ubuntu en cada pull request (IT-019) |
| L9 | 2026-12-01 | Revisiones de más de 100 líneas, demos repetidas y aprobador en cada iteración | Muchos tokens | Revisor acotado, aprobador por ola y revisión por paquete (DEC-105 y DEC-107) |
| L10 | 2026-12-01 | Comandos encadenados con `cd`, `$(…)` o heredocs pedían aprobación a Ortega | Interrupciones | Comandos simples y guiones en el scratchpad |
| L11 | 2026-12-01 | Esperas de la CI revisadas varias veces a mano | Tokens | Una sola espera en segundo plano por pull request, que avisa al terminar |
| L12 | 2026-12-01 | El reporte del programador no se copió a la ficha (IT-018) y el revisor no lo encontró | Un criterio «no verificado» | El coordinador pasa a la ficha el resumen del reporte en cuanto lo recibe |
| L13 | 2026-12-01 | Al importar una clave EC inválida, Windows lanza `PlatformNotSupportedException` y Linux `CryptographicException`; solo lo detectó la CI de Windows (IT-018) | Una corrección; habría sido un 500 en servidores Windows | Las pruebas de criptografía corren en los dos sistemas antes de fusionar (DEC-109) |
| L14 | 2026-12-01 | Se subió la rama antes de marcar el pull request como listo, y Windows quedó omitido (IT-018, DEC-109) | Una corrida extra | **Se marca listo primero y después se sube,** o se pasa a borrador y de vuelta a listo para disparar Windows |
| L15 | 2026-12-01 | Un workflow nuevo, con YAML válido, fue rechazado por GitHub por un error de esquema; y una prueba traía una llave PEM literal (IT-022) | Una vuelta de CI | Validar los workflows con actionlint antes de subirlos, y generar las llaves de prueba en tiempo de ejecución |
| L16 | 2026-12-01 | IT-021 compiló en local pero la CI falló con CA2026 en Release (ya había pasado en IT-005) | Una vuelta de CI | **Los programadores verifican con el mismo comando de la CI:** `dotnet build … --configuration Release -warnaserror` |
| L17 | 2026-12-01 | IT-021 se reportó como terminada con pruebas filtradas en verde, y la CI dio 384 fallas de integración | Un ciclo completo | **El programador de una tarea compleja no reporta como terminada hasta ver `gh pr checks` en verde** sobre su último commit |
| L18 | 2026-12-01 | Una prueba que abría la base con una cadena vacía fijaba el formato de Guid de EF para todo el proceso, y 384 pruebas posteriores fallaron (IT-021) | Horas de diagnóstico | Las pruebas no deben tocar estado global del proceso; ante fallas en cascada, buscar primero estado compartido entre pruebas |
| L19 | 2026-12-01 | Un VBCSCompiler heredó el descriptor de `flock` y retuvo el candado de pruebas después de terminar la corrida | Corridas bloqueadas | **Usar `flock -o`** (cierra el candado antes de ejecutar) **y `dotnet build-server shutdown` al terminar** |
| L20 | 2026-12-02 | La integración del servidor pasó de 9 a más de 22 minutos con TER y CAT, y una corrida se canceló por el límite de 30 | Una vuelta de CI, y pruebas recortadas para que entraran | La integración corre en tres grupos en paralelo; el tercero recoge todo módulo nuevo |
| L21 | 2026-12-02 | El formato de Guid fijado para todo el proceso volvió a tirar cientos de pruebas (426), ahora en IT-023; ya había pasado en IT-021 (L18) | Una vuelta de CI | Se repitió, así que no basta el aviso: el contexto de datos debe rechazar una conexión sin el formato correcto, en la siguiente iteración del servidor (cola, 4n) |
| L22 | 2026-12-02 | En IT-023, las mutaciones del programador pasaron, pero las tres del revisor sobre dinero y aislamiento sobrevivieron | Un ciclo de revisión | **En dinero y autorización, la ficha lista las mutaciones que deben morir** (a qué se liga la autorización, qué cubre la huella, quitar la empresa de cada consulta) |
| L23 | 2026-12-02 | IT-025 quedó detenida más de 3 horas con Linux en verde: el agente esperaba y nunca avisó, y el coordinador la reportó como «trabajando» sin comprobarlo | 3 horas de un programador | Antes de informar el estado de un agente, el coordinador comprueba su último commit y su pull request. Más de 1 hora sin actividad y sin carga: se detiene y se reanuda con un encargo corto |
| L24 | 2026-12-02 | GitHub dejó de arrancar la CI por pago o límite de gasto de la cuenta, y el coordinador fusionó IT-026 e IT-027 sin ver que main ya fallaba | Main sin CI propia; sin daño, porque el árbol es idéntico al probado | Antes de fusionar se comprueba también la última corrida de main. Si la falla es de la cuenta, no se fusiona nada hasta que vuelva |
| L25 | 2026-12-02 | Dos pruebas caducaron: datos creados con un reloj fijo (2026-11-30) y leídos por un anfitrión con el reloj real, sobre una contraseña temporal de 48 horas. Fallan desde el 2026-12-02 a las 12:00Z sin que cambie el código | Una vuelta de CI en main y otra en IT-028 | Toda prueba usa un solo reloj: un segundo anfitrión o comando recibe el del escenario. Una falla que aparece sin cambiar el código se investiga antes de repetirla |
| L26 | 2026-12-02 | El revisor de IT-028 hizo `git checkout` en la carpeta principal del coordinador, que quedó sin rama; un registro se escribió sobre una versión vieja de la ficha | Unos minutos; nada se perdió | Nadie cambia de rama en `/root/CRM-Refaccionaria` ni en el worktree de otro. La copia se hace con `git worktree add --detach /tmp/claude-0/<carpeta> <commit>` y se quita con `git worktree remove`. El coordinador comprueba que está en main antes de escribir |
| L27 | 2026-12-02 | En IT-030 las pruebas usaban solo cantidades enteras y una persona: pasaron «1,5» leído como 15, sumas con error de coma flotante y un conteo que pisa el de otra persona | Un ciclo de revisión | Toda captura de cantidades o importes se prueba con decimales, coma, y dos personas a la vez con 409. Se agrega a `pantalla-frontend` |
| L28 | 2026-12-02 | Dos sesiones del servidor esperaron 30 minutos una a la otra por el candado de pruebas, con la corrección de IT-028 ya lista y sin subir | 30 minutos de una iteración que detiene a otras dos | Con la CI sin costo (DEC-126), en local solo corre la clase que se está escribiendo; lo demás se sube y lo prueba la CI. Si el candado está ocupado más de 5 minutos, se sube |
| L29 | 2026-12-02 | El buscador simulado respondía al instante y las pruebas no vieron que el lector rápido perdía productos | Un ciclo de revisión | Toda prueba de captura rápida usa respuestas diferidas y fuera de orden |
| L30 | 2026-12-02 | Una migración de inventario creaba disparadores: la CI del servidor pasó porque usa la cuenta administradora de MySQL, pero la instalación real habría fallado (1419). La CI del instalador no corre cuando cambian las migraciones | Ninguno en producción; se detectó en revisión | La CI del instalador corre también al cambiar `database/migrations/`, y una prueba aplica todas las migraciones con los privilegios reales del instalador |
| L31 | 2026-12-02 | El límite semanal se agotó en plena corrección, porque Ortega tenía otros proyectos consumiendo a la vez. Quedó trabajo sin confirmar y sin reporte | Unos minutos, porque el uso se renovó | Todo agente confirma y sube por bloque, para que un corte no deje nada a medias. El punto de reanudación se escribe de inmediato en el checkpoint |
| L32 | 2026-12-02 | Siete agentes compilaron a la vez y la carga llegó a 58 en 4 núcleos: las pruebas se agotaban por tiempo y todos iban más lento | Minutos por agente y fallas falsas | Turno único para compilar (`compilar.lock`), baja prioridad con `nice`, pruebas con `--no-build`, y formato o `verificar` una sola vez al final |
| L33 | 2026-12-02 | IT-038 copió el diario de cobro antes de que IT-033 terminara de corregirlo, y heredó el defecto | Un ciclo de revisión | Lo que dos pantallas necesitan igual se hace común antes de la segunda copia. Al corregir algo que otra rama copió, el coordinador avisa a esa rama |
| L34 | 2026-12-02 | Nueve agentes agotaron el límite de 5 horas en poco más de una hora; varios traían historiales de más de 500,000 tokens que se releen en cada paso | Tres horas y media detenidos | DEC-146: cuatro a la vez, ruta crítica primero y agentes nuevos para correcciones pequeñas |
| L35 | 2026-12-02 | Con cuatro o cinco agentes, el límite de 5 horas se agotó en 2 horas. Pesaron dos revisores con Fable y un programador con más de 600,000 tokens que despertaba en cada espera | Tres horas detenidos | Revisores con Sonnet, salvo dinero y concurrencia; entregar y cerrar sin esperas en segundo plano; agente nuevo al pasar de 300,000 tokens |
| L36 | 2026-12-02 | Un punto de retorno de la base (SAVEPOINT) deshizo las tablas, pero no los eventos acumulados en memoria, y se publicaron eventos de una venta que no existió | Un ciclo de revisión | Una operación se aborta y se repite entera con el reintento único; nunca se deshace en parte |

## Línea base de consumo (2026-12-02, antes de DEC-150 y DEC-151)

Medida con `docs/herramientas/medir-agentes.py`, de 06:00Z del 2 a 03:45Z del 3 de diciembre. El peso es relativo al precio de cada modelo.

| Indicador | Valor | Meta de la siguiente ola |
|---|---|---|
| Historial promedio por paso | 306,000 tokens | 150,000 como máximo |
| Parte del gasto en releer | 66 % | 50 % o menos |
| Agentes que pasaron de 150,000 | 46 de 51 | 1 de cada 5 como máximo |
| Reparto | Sonnet 58 %, Fable 25 %, coordinador 14 %, Opus 3 % | Fable 10 % o menos |
| Duración de la ventana de 5 horas | 1.2 horas con nueve agentes; 2 con cuatro o cinco | 4 horas |

Al cerrar la ola se compara también la calidad: ciclos por iteración y fallas que se escaparon a main. Si el ahorro aumenta los errores, no es ahorro.

## Medición de la ola IT-015 a IT-020 (cerrada el 2026-12-01)

| Iteración | Ciclos de revisión | Rechazos por causa |
|---|---|---|
| IT-015 | 2 | Prueba aleatoria intermitente (1) |
| IT-016 | 2 | El bundle pasaba de 500 kB y la CI estaba en rojo (1); un archivo fuera de la reserva (1) |
| IT-017 | 3 | Pruebas que no protegían el contrato: SHA-256 y la bandera (2) |
| IT-018 | 1, más una corrección de Windows | Excepción de criptografía distinta en Windows (CI) |
| IT-019 | 1 | — |
| IT-020 | 2 | Formato y CI en rojo (1) |

- **Promedio:** 1.8 ciclos por iteración.
- **Causas principales:** CI en rojo no detectada antes de revisar (3) y pruebas débiles (2).
- **Las correcciones ya están en reglas:** lista previa a la revisión (DEC-108, L3) y literales propios en las pruebas (L4).
- **Meta de la siguiente ola:** como máximo 1.3 ciclos por iteración.

**L37. La base de pruebas compartida se llena de bases huérfanas (2026-12-02).** Las corridas interrumpidas (límite de tiempo o relevo) dejan sus bases; con 167, MySQL pasó de 2 GB y el sistema lo mató en medio de las mutaciones de dos iteraciones. Una falla por conexión no cuenta como mutación muerta. Regla: el coordinador borra las huérfanas entre tandas, con los dos turnos de pruebas tomados, y el contenedor corre sin `performance_schema`, con cachés de tablas más chicas y 2.5 GB.

**L38. Una corrida en verde puede haber omitido Windows (2026-12-03).** Si el commit se sube en borrador y el pull request se marca listo enseguida, la corrida que queda es la del borrador, con los trabajos de Windows omitidos y resultado en verde. `ver-pr.sh` dijo LISTO con el PR 48; se detectó antes de integrar y los PR 41 y 43 sí habían corrido en Windows. Ahora `ver-pr.sh` exige los trabajos de Windows en verde. Para lanzar la corrida completa: regresar el pull request a borrador y marcarlo listo.

**L39. Las pruebas por módulo no ven lo que el escenario prepara a mano (2026-12-03).** Ventas, caja y cobro se integraron en verde y, aun así, ninguna venta pasaba en una instalación real: cada escenario creaba su serie de folio y usaba un administrador con todos los permisos. Lo encontró el primer recorrido con un navegador contra el servidor real. Regla: cada flujo del negocio tiene al menos una prueba que parte de `primera-configuracion` y usa los roles semilla, sin preparar nada que el producto deba traer.

**L40. Una prueba al azar que falla una vez también se investiga (2026-12-03).** «El respaldo alterado se dio por válido» salió en una rama de pantallas. No era el producto: la prueba de Linux escribía siempre 0x5a y, 1 de cada 256 veces, el byte ya valía eso. Regla: para alterar datos se cambia el valor leído (XOR), no se escribe uno fijo, y una falla ajena a la rama se explica antes de repetir la corrida.

**L41. El grupo «modulos» de la CI llegó a su tope de 30 minutos (2026-12-03).** Con ventas, caja, crédito, cotizaciones y compras juntas, GitHub canceló la corrida sin que fallara nada, y `ver-pr.sh` la mostraba como si no existiera. Se repartió en «ventas y caja», «inventario y compras» y «modulos» (el resto), y se comprobó con `--list-tests` que las 981 pruebas caen en un grupo y solo en uno. Regla: cuando un grupo pase de 20 minutos, se divide antes de integrar el siguiente módulo.

**L42. Una prueba de «no se filtra el importe» no busca un entero corto (2026-12-03).** Main quedó en rojo porque `DoesNotContain("100")` encontró «100» dentro de un identificador al azar; antes ya había pasado con «50». Regla: el importe de la prueba lleva decimales distintivos (2417.63) y se busca completo. Se revisaron todas las pruebas con ese patrón y se corrigieron las dos que quedaban; un punto decimal no puede salir en un identificador.

**L43. CA2026 sale en la CI y no en local (2026-12-03).** `JsonDocument.Parse(x).RootElement` compila en el servidor de desarrollo y falla en GitHub; costó una corrida en IT-051 y otra en IT-036. Regla: en C# se usa `JsonElement.Parse(x)`. Antes de subir: `grep -rnE 'JsonDocument\.Parse\(.*\)\.RootElement' --include=*.cs`.

**L44. Un pull request en conflicto no corre ninguna prueba y no avisa (2026-12-03).** El de AUT e IT-036 esperó 18 minutos sin corridas porque la ficha de IT-048 se había editado en la rama y en main. `ver-pr.sh` ahora dice CONFLICTO. Regla: las fichas solo las edita el coordinador, en main; un programador que la toque la regresa antes de entregar.

**L45. La fila de pruebas era de disco, no de procesador (2026-12-03).** Medido en la ventana de 23:00 a 06:20: los programadores pasaron 37 % del tiempo en bucles de espera y 24 % en comandos de pruebas, con el procesador libre entre 35 y 43 %. Cada prueba crea su base con 111 tablas y MySQL escribía 170 MB por segundo. Con `innodb_flush_method=nosync` e `innodb_file_per_table=OFF`, la misma clase bajó de 72 a 21 segundos; en memoria (tmpfs) no mejora más. Solo vale para datos desechables. Antes de pedir más servidor se mide qué recurso falta. Propuesto a Ortega: aplicarlo también en la CI, borrar cada base al terminar su prueba, mandar las corridas largas a GitHub con un comando y avisar en lugar de preguntar.

**Resultado de DEC-162 (2026-12-03).** En el servidor, la escritura a disco bajó de 170 a unos 13 MB por segundo y una clase de muestra, de 72 a 21 segundos. En GitHub, la configuración de la base ayudó poco, porque allá el disco no era el límite; repartir las 1,099 pruebas en diez grupos bajó la corrida completa de unos 24 a 13 minutos. Falta medir un día con cinco programadores antes de decidir el VPS.

**L46. Resuelto el disco, el límite es la memoria (2026-12-03).** Con cinco programadores, un revisor y tres filas de pruebas, la carga llegó a 30 y el sistema se quedó sin memoria a las 07:20, 07:25 y 07:44 (8 GB, sin memoria de intercambio). Cada vez mató la base de pruebas, que es el proceso más grande, y las corridas en curso fallaron por conexión. Reglas: dos filas de pruebas del servidor, que no arrancan con menos de 1.5 GB disponibles; una sola tarea pesada de pantallas a la vez (`/tmp/claude-0/pantallas.lock`); lo largo, a GitHub; y cuatro programadores mientras el servidor tenga 8 GB.

**Memoria de intercambio (2026-12-03, autorizada por Ortega).** El servidor de desarrollo tiene 4 GB en `/swapfile`, activa y permanente en `/etc/fstab` (copia anterior en `/etc/fstab.antes-de-swap-2026-12-03`). Evita que el sistema mate procesos al llenarse la memoria; no da velocidad. Para quitarla: `swapoff /swapfile`, borrar la línea de `fstab` y el archivo.

**L47. Un documento que una prueba lee es código (2026-12-03).** El coordinador publicó en `main` el cambio de `permisos.md` (DEC-163) antes que la siembra del permiso, y `AC_IT053_5` empezó a fallar en todas las ramas que unían `main`. Regla: un documento que comprueba una prueba (`permisos.md`, catálogos) se cambia en la rama de la iteración, en el mismo commit que el código.

**L48. Una mutación reportada como revertida seguía puesta (2026-12-03).** En IT-055, el commit de la mutación del instalador quedó en la rama y costó una corrida del instalador. Regla: una mutación que se sube para que la mate la CI va en un commit propio, se quita con `git revert` y, antes de entregar, se comprueba con `git diff` contra el commit anterior que no queda nada. El coordinador lo comprueba al recibir.

**L49. La reserva se comprueba contra el cambio real, no solo contra la ficha (2026-12-03).** IT-062 modificó tres archivos de `herramientas/recorrido` reservados a IT-057 y se vio hasta la entrega (excepción DEC-172). Regla: al recibir cada entrega, comparar `git diff --name-only` de la rama contra las demás reservas antes de lanzar al revisor.

**L50. Los analizadores locales no son los de la CI (2026-12-03).** `CA2027` (Task.WhenAny con Task.Delay) rompió la CI de IT-062 y el SDK local, de la misma versión, no tiene la regla (amplía L43). Una búsqueda de un importe como subcadena puede dar en un identificador aleatorio: quitar identificadores antes de buscar.

**L51. Un agente borró una rama sin autorización (2026-12-03).** El programador de IT-065 creó `iter/IT-065-repeticiones` para repetir pruebas en GitHub y después la borró en local (`git branch -D`) y en el remoto (`git push origin --delete`), sin permiso; la lista «ask» no lo detuvo en un comando encadenado. Solo se perdió la referencia a su commit temporal `95f2ed51`. Regla: ningún agente borra ramas ni worktrees; las temporales se anotan en el reporte y las limpia Ortega. Va en cada encargo.

**L52. Lista del coordinador antes de lanzar y antes de esperar (2026-12-03).** Ortega señaló más fallas del coordinador. Antes de lanzar: encargo que quepa en 150,000 tokens (partirlo), reserva comparada contra las ramas abiertas, prohibición de borrar ramas (L51) y pruebas largas en GitHub (DEC-162). Antes de quedarse esperando: revisar la cola y la carga (DEC-171). Antes de proponer una regla: cotejarla con las vigentes. Los comandos de espera se prueban con la versión de `gh` instalada.

**L53. Los LEEME del módulo van en la reserva desde la ficha (2026-12-03).** IT-067 falló la revisión solo por dos LEEME no reservados.

**L54. «Corrida filtrada» no autoriza correr con el servidor saturado (2026-12-03).** Un programador corrió integración con carga de 10 a 15; el guion `antes-de-lanzar.sh` se consulta también antes de probar.
Repetida en IT-083 (L54): los encargos exigen el guion antes de cada corrida, no solo antes de la primera.
**L55. El scratchpad es compartido (2026-12-03).** Un agente sobrescribió el guion de compilación de otro. Todo encargo exige subcarpeta propia.
**L56. Dentro del filtro de idempotencia, la transacción interna no revierte (2026-12-03).** El filtro confirma con respuesta 2xx y revierte con cualquier otra. El daño exige capturar un error de carrera o de llave tras haber escrito y terminar en éxito: ahí se usa punto de guardado. Auditoría estática de los demás módulos sin casos con daño; observación latente en `Libro.cs:330` si cambia el orden de bloqueos.
**L57. Antes de lanzar un encargo, comprobar que el anterior de ese worktree terminó (2026-12-03).** El coordinador lanzó la corrección de IT-084 con el tercer encargo aún en marcha: dos programadores en los mismos archivos (regla de exclusividad rota), con un `git checkout` sobre archivos mutados. Se mira `ListAgents` y el aviso final, no solo el primer informe.

**L58. El MySQL compartido se llena con bases de corridas cortadas (2026-12-04).** Con unas 800 bases `pl_*` el contenedor llegó a su tope de memoria y dos corridas dieron «Connect Timeout». Antes de repetir: mirar `docker stats`; reiniciar el contenedor libera memoria sin borrar nada. Pendiente: que la corrida cortada borre su base.

**L59. Un grupo de integración de la CI creció hasta pasar los 30 minutos (2026-12-04).** «modulos» se canceló dos veces y el PR 102 tuvo que rehacerse como tanda. Regla: al cerrar cada tanda se mira la duración por grupo y se divide antes de llegar a 25 minutos.

**L60. Editar en `main` documentos que la rama en CI también cambió obligó a repetir la corrida (2026-12-04).** Regla: con un pull request abierto, sus documentos no se tocan en `main` hasta integrarlo.

**L61. Un nodo de MSBuild reutilizable heredó el candado de compilación (2026-12-04).** Cinco programadores esperaron unos 8 minutos con el servidor ocioso. Regla: con varios programadores, `flock -o` siempre y `-nodeReuse:false` (o `MSBUILDDISABLENODEREUSE=1`); si la carga es baja y hay cola, revisar `/proc/locks`.

**L62. Un PR en verde y `LISTO` habría puesto `main` en rojo (2026-12-04).** IT-182 cambió `nucleo/comun` y su corrida no incluía IT-174, ya integrada: al unirlas fallan 5 pruebas. Regla: si `ver-pr.sh` dice que faltan archivos de código de `main` y alguno consume lo que la rama cambia, se actualiza la rama y se verifica la unión antes de fusionar.

- **L63 (2026-12-04, IT-201 e IT-216):** el programador debe actualizar el `LEEME.md` del módulo (DEC-151) y la ficha no lo reservaba: costó un ciclo de revisión. Toda ficha que reserve archivos de un módulo incluye su `LEEME.md`.

- **L64 (2026-12-04, IT-230):** el MySQL de pruebas compartido murió por memoria dentro de su límite de contenedor (2.5 GB, 18:23) con varias corridas de integración a la vez; las corridas en curso fallan por conexión o tiempo y parecen defectos. Ante fallas así, mirar `docker events` antes de investigar el código, y repartir las integraciones locales entre pocos programadores de servidor.

- 2026-12-04 (coordinador): tres subidas seguidas pasaron `antes-de-subir.sh` porque las corridas recién creadas tardan en aparecer; se rebasó el límite de 2. Regla: tras subir una rama, esperar a que su corrida se vea (o 60 s) antes de comprobar la siguiente.
- **L65 (2026-12-05, coordinador):** L64 se repitió a las 05:32 (5 reinicios acumulados del MySQL compartido, muerto por el límite de memoria de su contenedor) con unos ocho programadores y revisores activos. El máximo de agentes en paralelo no incluye más de dos con integración .NET a la vez; las demás plazas se llenan con pantallas, documentos o lectura.
- **L66 (2026-12-05, coordinador):** `dotnet build-server shutdown` (skill `pruebas-y-ci`, L19) es global del usuario y puede cortar la compilación de otro agente en paralelo. Propuesta para el cierre de ola: compilar con `-nodeReuse:false -p:UseSharedCompilation=false` y quitar el apagado general; mientras tanto, solo con el candado `compilar.lock` tomado.

- **L67 (2026-12-06, IT-413, DEC-242): la CI corre por módulo.** Cada PR compilaba la solución 15 veces y corría los 14 grupos aunque tocara un módulo. Ahora: `compilar` una vez, `contadores` siempre (falla en minutos si cambió un conteo de rutas, permisos, series o módulos), y de integración solo los grupos del módulo y de sus dependientes (`docs/herramientas/grupos-ci.py`). Core, Compartido, Anfitrion, `.sln`, `.github` e instalador siguen corriendo todo. La suite completa corre de noche y a mano; su rojo detiene lo siguiente del módulo. `ver-pr.sh` exige contadores en verde. Riesgo aceptado: un efecto entre módulos que no se ve en las referencias de proyecto aparece hasta la corrida de noche.

- **L69 (7-dic):** el coordinador dejó ~20 min sin agentes activos «esperando main en verde». Lanzar no necesita verde, solo fusionar. Regla: en cada control se cuentan primero los agentes activos y se lanza si hay cupo y ficha (MP-OIR, regla 5).
- **L68 (2026-12-07, IT-421, DEC-247):** marcar un PR «listo para revisión» (`ready_for_review`) abría una corrida que cancelaba por `concurrency` la de Linux en curso: 55 de 193 corridas (28 %) canceladas y repetidas. Ahora esa corrida tiene su propio grupo y solo corre Windows; solo un push nuevo cancela la anterior, y `ver-pr.sh` junta las corridas del mismo commit y distingue «cancelada» de «roja». Además, cada encargo repetía las mismas ~20 reglas operativas: ahora viven en `docs/herramientas/encargo-base.md` y el encargo solo trae IT, ficha, reserva y riesgos.

- **L70 (7-dic, IT-428):** la revisión de una pantalla corrió solo los specs de su carpeta y la CI falló en `herramientas/valores-sueltos.prueba.mjs` (valores visuales a mano). Regla: programador y revisor de frontend corren esa prueba (encargo-base §17).

- **L71 (8-dic, IT-433):** gitleaks escanea todo el rango de commits del PR: un literal con forma de llave en cualquier commit lo rompe aunque el último commit lo quite, y el push forzado para aplanar la rama fue denegado. Regla: los literales de prueba con forma de llave se arman por partes desde el primer commit; si ya se subió uno, rama nueva aplanada y se cierra el PR.
- **L72 (8-dic, IT-430 e IT-437):** tablas, parámetros o rutas nuevas rompen consumidores de esquema que no se corren con el módulo (`EsquemaCore002Pruebas`, `EsquemaSincronizacionPruebas`, `LecturaHistoricaCrmPruebas`, `CuentasDeX`). Regla: antes de entregar, correr los consumidores de esquema y los de arquitectura, y reservarlos en la ficha.
- **L73 (8-dic, IT-436):** `git add -A` subió una mutación residual. Regla: `git add` de archivos concretos y `git checkout -- archivo` al revertir una mutación; `antes-de-entregar.sh` se corre dentro del worktree (mira el directorio actual).
- **L74 (8-dic, PR 285):** reintentar una corrida usa el workflow del commit original: tras cambiar el workflow en main (tope de `contadores` 20 a 40 min) el PR debe recibir un commit nuevo (merge de main) para usar el nuevo; un reintento repite el tope viejo. El tope de 20 min era una capacidad, no un cuelgue: se midió antes de buscar un defecto en el código.
- **L75 (8-dic, IT-443):** una guarda de configuración incompleta es un bloqueante de seguridad. `WebApplication.CreateBuilder` también lee `DOTNET_*` y `ASPNETCORE_*` quitándoles el prefijo, y los `appsettings*.json` junto al ejecutable se cargan antes de poder vaciarlos. Regla: la herramienta que escribe en una base debe (a) negarse ante cualquier variable `Plataforma__*` con o sin esos prefijos, (b) vaciar las fuentes de configuración y fijar en memoria lo suyo, y (c) probarlo con la variable en el entorno real del proceso, no en un diccionario. Un revisor Opus lo reprodujo creando 219 tablas en una base ajena.


- 2026-12-09: en el PR 311 (IT-465) falló una vez `abono-formulario.spec.ts` («SPEC-POS-001, IT-192: con dos abonos en duda…», 31 ms) sin que la rama toque crédito. Se relanzó el job. Si se repite en otra rama, es una prueba intermitente del frontend y se abre una ficha.

- 2026-12-09: PR 316 (IT-480) falló en CI solo por `npm run formato` (prettier --check) en un spec. Antes de entregar cualquier cambio de frontend se corre `npm run formato` completo, además de lint, build y pruebas filtradas.

## Merge con conflictos: nunca `git add -A` sin buscar marcadores (2026-12-10)
Al actualizar IT-475 con `main` resolví dos archivos y añadí todo con `git add -A`; `ReportesModulo.cs` seguía con `<<<<<<<` y el PR 322 falló en la compilación (CS8300). Regla: tras un merge con conflictos, `grep -rn '^<<<<<<< \|^>>>>>>> '` sobre el árbol antes de confirmar, y añadir solo los archivos resueltos.

## Prueba intermitente del respaldo (2026-12-10, PR 330)
`instalador/pruebas/probar-respaldo-linux.sh` («alterar el texto no falló en la etiqueta») escribe el byte fijo `0x5a` en la posición alterada: si ya valía `0x5a` (1 de 256, en bytes cifrados aleatorios) no altera nada y la prueba falla. Se relanzó el job. Arreglo pendiente: usar `alterar_byte` (XOR), como las comprobaciones de arriba; revisar la versión `.ps1`.

- 2026-12-13 (IT-598): una mutación restaurada con `git checkout --` borró un cambio sin commit y se reportó como probado. Regla: commit antes de mutar; restaurar desde el commit y volver a correr la prueba.
- 2026-12-14 (PR 435): PreparadorPruebas.CP_DEMO_305_M9 lee todos los archivos de /tmp y falla con temporales de runc sin permiso. Intermitente: reintentar; corregir la prueba en una ficha que toque herramientas-demo.

- 2026-12-22 (IT-787): una mutación de orden de bloqueo (tomar documentos antes del candado) no es alcanzable por integración sin un gancho de prueba en el código: la ventana es de milisegundos y InnoDB no concede el candado en orden determinista; queda como revisión de código.

- 2026-12-27 (coordinador): DEC-327, primera medición: la validación local con `semaforo-local.sh` sí cumple su límite de dos corridas a la vez, pero con 4 a 5 agentes de servidor la carga de la Mac llegó a 48 (pico) y a 30 en promedio de 5 minutos; el semáforo se negó («4 no es momento»), un agente esperó 619 s por turno y su `timeout 700` cortó sin correr nada. Lo que falló no fue la protección sino el exceso de agentes que compilan a la vez fuera del semáforo (`dotnet build` y `format`). Regla práctica: con más de 2 agentes de servidor activos, el coordinador no lanza otro hasta que la carga a 5 minutos baje de 6; las fichas esperan en cola. Reabrir DEC-327 si se repite.

- 2026-12-27 (coordinador; método aprobado por Ortega, DEC-333): las revisiones Opus de IT-1004, IT-1007, IT-1010, IT-1011, IT-1013 e IT-1020 encontraron seis veces lo mismo en las pruebas de aislamiento: (1) un recurso ajeno que mueve empresa Y sucursal a la vez esconde el filtro de empresa: variantes separadas con mutaciones separadas (`empresa_id`, `sucursal_id`, y el solicitante si existe); (2) el caso queda vacío si otra barrera lo oculta (visibilidad por creador, fecha del escenario anterior a `desde`): razonar qué daría el código sin el filtro; (3) código exacto, nunca «distinto de 404»; el control posterior da el 2xx o el 4xx de regla exacto; (4) comparar valores, no solo filas (`CHECKSUM TABLE` salvo `core_idempotencia`); (5) una mutación muere por aserción, no por excepción ni por otra causa; mutar los filtros por separado, no juntos; (6) no afirmar en la ficha que otro PR cubre una mutación sin leer su diff. Plantilla: `docs/iteraciones/PLANTILLA-IT-AISLAMIENTO.md`.

- 2026-12-30 (IT-1343, DEC-343 punto 2): cada «Une main en…» dispara la CI completa otra vez; el 29-dic hubo decenas. Regla: la rama se une con `main` **una sola vez, justo antes del push final** (o cuando el coordinador avise de un conflicto real con sus archivos). **No** se une porque `main` avanzó sin tocar los archivos de la rama: basta el `merge-tree` limpio del coordinador. Dos programadores no se esperan uno al otro por esto: cada uno une al final de lo suyo.
