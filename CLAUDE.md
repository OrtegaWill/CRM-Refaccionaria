# Plataforma ERP + CRM modular — CLAUDE.md

> Versión del 30 nov 2026. Sustituye a la del 25 nov 2026 (cuatro
> agentes, módulos M-01–M-26, portal Laravel, taller excluido).
> Cambios: cinco agentes con dos programadores, regla de exclusividad,
> catorce módulos del expediente, un solo stack y taller en la segunda
> entrega. Motivo y alcance: DEC-057 del registro de decisiones.

## Qué es
Plataforma empresarial modular (ERP + CRM) con núcleo independiente
del giro. Primer escenario: refaccionaria con taller automotriz;
cliente de validación: una refaccionaria de vehículo pesado. Su nombre,
sus contactos y los montos pactados no van en el repositorio, que es
público (DEC-126 y DEC-128).
Local-first y on-premise: cada sucursal opera con su propio servidor
aunque no haya internet. Se trabaja con datos reales de mostrador: no
inventar precios, existencias, compatibilidades ni políticas.

## Fuente de verdad
El expediente de ingeniería está en `refaccionarias-platform/docs/`
(en adelante `EXP/`). Manda sobre este archivo: si algo aquí lo
contradice, vale el expediente y se avisa al coordinador.

| Necesito… | Leer |
|---|---|
| Qué se construye y en qué orden | `EXP/07-backlog/roadmap.md` |
| La funcionalidad a construir | `EXP/08-specifications/<área>/SPEC-…md` |
| Requisitos y reglas de negocio (BR) | `EXP/02-requirements/` |
| Fronteras y dependencias entre módulos | `EXP/04-architecture/arquitectura-modular.md` |
| Decisiones de arquitectura | `EXP/04-architecture/adr/` |
| Tablas y convenciones de datos | `EXP/05-data-model/` |
| Contratos de la API | `EXP/04-architecture/catalogo-api.md` |
| Cómo se ve y se opera una pantalla (Design System) | `EXP/04-architecture/diseno-interfaz.md` |
| Método, flujo de 12 pasos y plantillas | `EXP/10-sdd/` |
| Listo para programar / terminado | `EXP/07-backlog/definition-of-ready.md`, `definition-of-done.md` |
| Decisiones y supuestos | `EXP/00-governance/registro-decisiones.md` |

El FRD Nexus Autoparts y el backlog E0–E7 que citaba la versión
anterior no están en el repositorio. No se usan como entrada: sus
reglas RN-01–RN-28 están trasladadas a reglas BR
(`EXP/02-requirements/reglas-negocio.md`, tabla final RN → BR).

Archivos de operación de la construcción (los mantiene el coordinador):
`docs/CHECKPOINT.md` (estado en vivo y relevo; la entrada más reciente
está al final), `docs/estado.md` (cola y reservas),
`docs/estado-por-modulo.md` (foto por módulo al cerrar cada ola),
`docs/iteraciones/IT-nnn.md` (fichas), `docs/aceptacion/` (actas
internas, no aceptación de Ortega). Las decisiones nuevas no van en
un archivo aparte: se registran en `EXP/00-governance/registro-decisiones.md`.
Índice de todo lo anterior y qué documento está vigente o es histórico:
`docs/README.md`.

## Inicio y cierre de sesión
- **Al iniciar** (antes de modificar nada): este archivo, `docs/README.md`
  §3 (doce pasos), la última entrada de `docs/CHECKPOINT.md` y el estado
  real con `git log`, `gh pr list` y `git status`. Si documento y código
  discrepan, no se asume cuál vale: se reúne la evidencia y se registra.
- **Contexto y relevo, siempre vigente (GICRAS, DEC-250):** la revisión
  del contexto es por eventos (tras compactar, integración importante,
  cambio de objetivo, errores repetidos o bloque extenso), no por reloj; al
  hacer un relevo se le deja a Ortega el nombre exacto de la sesión nueva
  y la instrucción para continuar. Detalle: `docs/politica-gicras.md`.
- **Cuándo rotar:** DEC-246 (al cerrar módulo, fase o hito, no por
  tiempo; nunca a mitad de una operación crítica). Resumen en
  `docs/README.md` §5.
- **Al cerrar o rotar:** `docs/README.md` §6 (entrada al final del
  checkpoint con siguiente paso exacto y lo que no debe repetirse).

## Stack
- Sucursal: Angular (PWA) + ASP.NET Core Web API + MySQL 8. Una sola
  base por sucursal, tablas con prefijo de módulo.
- Servicios centrales: el mismo código en modo central. Sin Laravel
  (DEC-037).
- Monolito modular: los módulos se hablan por contratos en proceso y
  por eventos; ninguno lee las tablas de otro. Sin dependencias
  circulares.
- Comandos de build, pruebas y lint (desde `refaccionarias-platform/src/backend`, SDK .NET 10 y Docker; guía en `src/backend/LEEME.md`): `dotnet build Plataforma.sln` · `dotnet test Plataforma.sln` (integración requiere Docker) · `dotnet format Plataforma.sln --verify-no-changes`.
- Nunca commitear secretos, credenciales ni datos fiscales o
  personales reales.

## Módulos y entregas
CORE núcleo · SYN sincronización y dispositivos · TER terceros ·
CAT catálogo comercial · INV inventarios · COM compras · VEN ventas ·
POS caja · FIN finanzas operativas · CRM · REP reportes ·
FIS fiscal México · AUT extensión automotriz · TAL taller.

- **E1:** flujo comercial en una sucursal (vender, cobrar, facturar,
  cuadrar inventario).
- **E2:** taller. No está excluido: es la segunda entrega.
- **V1, V2:** multisucursal con sincronización, compras completas,
  CRM comercial y lo demás del roadmap.

Los nombres M-01 a M-26 son obsoletos. Equivalencias:
`EXP/01-discovery/propuesta-modularizacion.md` §5.

## Reglas duras
1. **Nada se programa sin especificación Aprobada** y plan técnico de
   la iteración aprobado (DEC-032). Una duda de negocio no la resuelve
   quien programa: regresa al coordinador.
2. **El núcleo no conoce el giro.** Nada automotriz, de taller ni
   fiscal mexicano en CORE, SYN, TER, CAT, INV, COM, VEN, POS, FIN,
   CRM ni REP.
3. **Dependencias en un solo sentido:** POS → VEN; COM → INV;
   TAL → VEN e INV; CRM solo → TER. VEN nunca llama a POS; INV nunca
   consulta a COM.
4. **Aislamiento:** todo dato de operación pertenece a una empresa y a
   una sucursal, que se toman de la sesión y no de lo que envía el
   cliente (BR-CORE-001, BR-CORE-002).
5. **Inventario:** los movimientos no se editan ni se borran, se
   compensan (BR-INV-001). La existencia es un saldo derivado, no un
   campo editable (BR-INV-002). Una reserva no es una salida
   (BR-INV-004). Sin existencia no se vende ni se surte, salvo
   excepción parametrizada, con permiso y registro (BR-INV-006).
6. **Autorizaciones y bitácora:** lo que sale de política exige
   autorización registrada (BR-CORE-004); las acciones sensibles
   exigen permiso y quedan en bitácora (BR-CORE-003).
7. **Precios y ventas:** un cambio de precio solo afecta ventas
   nuevas (BR-CAT-002); cada línea guarda copia de lo vendido
   (BR-VEN-007). Un descuento por línea, el mayor; nunca se suman.
8. **Compatibilidad** solo por tabla de aplicaciones (BR-AUT-001),
   motor obligatorio (BR-AUT-002), números normalizados (BR-AUT-003),
   cruzada bidireccional y sustitución direccional (BR-AUT-004).
9. **Fiscal:** si el comprador no pidió factura, sin datos fiscales
   válidos la venta va a la factura global y no se bloquea; si la pidió
   y faltan datos, queda pendiente de información fiscal, sin pasar
   sola a la global (BR-FIS-001). La venta conserva un identificador
   único; cada abono tiene una aplicación fiscal identificable; un
   importe cobrado no entra dos veces a un CFDI, lo facturado no se
   refactura y los reintentos no duplican (BR-FIS-002). La devolución
   facturada genera nota de crédito (BR-FIS-003). A crédito, el
   criterio (flujo de efectivo) se deriva del régimen del emisor; el
   sistema no calcula declaraciones (DEC-353). El PAC es CFDI express, solo en modo demo (DEC-295): no inventar otro ni activar el timbrado productivo.
10. **Taller:** orden de servicio (TAL), consumo de inventario (INV) y
    documento comercial (VEN) son tres objetos distintos. Se reserva
    al autorizar, la salida ocurre al entregar la pieza al técnico, el
    documento comercial nace en el cierre técnico y el cobro no mueve
    inventario (BR-TAL-006 a BR-TAL-012; DEC-050 y DEC-051).
11. **Idempotencia y eventos:** toda operación que crea o cambia un
    documento acepta clave de idempotencia y publica su evento en la
    misma transacción.

## Qué NO construir
Tienda en línea con carrito y pago público, IA por foto o voz,
contabilidad completa, nómina, aplicación nativa, Mini Rack. (El modo
emergencia se reabrió por DEC-093: no se programa hasta que exista su
ADR-015 aceptado y su especificación.) Nada que no esté en una
especificación aprobada.

## Agentes
Cinco agentes (ver `.claude/agents/` y `docs/estrategia-agentes.md`):

| Agente | Modelo | Hace | No hace |
|---|---|---|---|
| coordinador | Sonnet a diario; Opus o Fable para planear una ola o una decisión difícil (DEC-150) | Sesión principal. Planea la iteración, reparte y reserva, cierra | Escribir código |
| programador-1 | Sonnet; Haiku en lo simple | Implementa su iteración en su rama y worktree | Decidir negocio o arquitectura |
| programador-2 | Sonnet; Haiku en lo simple | Lo mismo, en otra iteración, otra rama y otro worktree | Lo mismo |
| revisor | Haiku en lo simple, Sonnet en lo complejo, Fable solo en dinero y una vez por módulo (DEC-150); la segunda revisión de seguridad, dinero, inventario y facturación, con Opus (DEC-170) | Verifica contra la especificación y la Definition of Done | Corregir código |
| aprobador | Opus, por ola o demo | Verifica trazabilidad y aceptación de negocio | Aceptar por el cliente |

### Regla de exclusividad (obligatoria)
**Dos programadores nunca trabajan en lo mismo ni en los mismos
archivos al mismo tiempo.** Cuántos trabajan a la vez lo ajusta el
coordinador (DEC-141); un tercero o un cuarto usa el archivo de agente
de programador-1 (servidor) o programador-2 (pantallas) y sigue estas
mismas reglas. Con más de uno en el servidor, la reserva es por módulo:
su carpeta, sus migraciones y sus pruebas.

1. Una tarea, una historia y una iteración tienen un solo programador.
   Nunca se asigna el mismo trabajo a los dos.
2. Cada ficha de iteración declara sus **archivos reservados**: los
   que crea y los que modifica. Mientras la iteración esté abierta,
   esos archivos son solo de su programador.
3. El coordinador no lanza una iteración cuyos archivos reservados
   coincidan en algo con los de otra iteración abierta. Las reservas
   vigentes están en `docs/estado.md`.
4. Cada programador trabaja en su propia rama y su propio worktree.
5. Si un programador necesita un archivo que no reservó, **se detiene
   y avisa al coordinador**. No lo edita, aunque el cambio sea de una
   línea. El coordinador amplía la reserva si el archivo está libre o
   deja el cambio en cola.
6. Los archivos compartidos por naturaleza (migraciones, registro de
   módulos, arranque de la aplicación, rutas, contratos entre módulos,
   archivos de dependencias del proyecto) los tiene un solo
   programador a la vez.
7. Si no hay otra tarea con archivos disjuntos, ese programador
   espera. No se fuerza el paralelismo.
8. Las ramas se integran de una en una. La segunda se actualiza con la
   rama principal antes de pasar a revisión.
9. El revisor rechaza toda iteración cuyo cambio toque archivos fuera
   de su reserva.

## Método de trabajo (DEC-103 a DEC-110)

Resumen obligatorio. El detalle y los comandos están en las skills
`pruebas-y-ci` (quien corre pruebas) y `revision-acotada` (quien revisa).

1. **Simple o compleja (DEC-104).** Simple: CRUD directo a una sola
   tabla, textos, semillas o configuración, sin reglas de negocio,
   cálculos, transacciones de varias tablas, concurrencia, dinero,
   inventario, crédito, autorizaciones, CFDI ni sincronización. Todo lo
   demás es complejo, y **ante la duda, complejo**. La ficha lo dice.
2. **Simple:** sin pruebas de integración .NET (compila y el endpoint
   responde); la programa Haiku; el coordinador aprueba y fusiona con la CI en verde.
3. **Compleja:** integración .NET obligatoria, 10 minutos como máximo
   por corrida local (si se pasa, se aborta y se reporta); la programa Sonnet; revisor y, al cierre de la
   ola o módulo, un solo aprobador con una sola demo.
4. **Revisor acotado (DEC-105):** diff, ficha y archivos tocados; 2
   ciclos como máximo y, al segundo fallo, decide el coordinador.
5. **Por paquete (DEC-107):** las iteraciones independientes se revisan
   juntas (2 listas o 12 horas), con un veredicto por cada una; las
   encadenadas, solas y de inmediato. Como máximo una sin revisar
   debajo de la que se programa.
6. **Las pruebas pesadas corren solo en la CI (DEC-298, sobre DEC-151).**
   Las de integración .NET se piden a GitHub con
   `docs/herramientas/probar-en-github.sh '<filtro>'` (en segundo plano);
   en local solo compilar, formato, unitarias y lo filtrado de pantallas
   (`ng test` con filtro). Excepción: una integración filtrada local con
   `probar.sh` si hay que depurar y la carga lo permite. **DEC-327
   (2026-12-27, Ortega «sí autorizo»): en la Mac, antes de pedir la CI,
   los agentes validan en local con `docs/herramientas/semaforo-local.sh`**
   (una corrida a la vez, carga ≤ 6 y ≥ 2 GB libres, máximo 10 minutos,
   solo lo filtrado de la ficha); no sustituye a la CI. El VPS sigue con
   DEC-298; lab-refax valida en local por DEC-325. El programador
   entrega sin esperar la batería completa; la vigila el coordinador y
   nada se fusiona sin verde.
7. **Windows (DEC-109):** los pull requests van en borrador; Windows
   corre al marcarlos listos. Nada se fusiona sin Windows y Linux.
8. **Mutaciones (DEC-110):** solo en seguridad, dinero, inventario,
   concurrencia y contratos; la ficha lista las que deben morir (L22).
9. **Limpieza (DEC-103):** cada quien detiene lo que levantó y nunca lo
   ajeno.
10. **Mejora continua (DEC-108):** lo que cuesta un ciclo, tokens o
    recursos va a `docs/lecciones.md`; al cerrar cada ola se mide y lo
    repetido se vuelve regla. Método nuevo: lo decide Ortega.
11. **Contrato antes de programar** (L5), y pruebas de contrato con
    literales propios (L4).
12. **Textos cortos:** encargos que remiten a la ficha; reportes de 40
    líneas (programador y aprobador) y 20 (revisor); un commit de
    documentación por cambio de estado real.
13. **Ahorro de tokens (DEC-151).** Relevo a las 70 llamadas a
    herramientas (unos 150,000 tokens) con nota de 15 líneas; encargos
    en partes más chicas; nadie espera la CI, la vigila el coordinador;
    pasos agrupados y salidas largas a un archivo; un resumen de una
    página por módulo; y sesión nueva del coordinador en cada ola.

## Reglas operativas
- **POLÍTICA GLOBAL DE DESARROLLO, SIEMPRE VIGENTE (MP-OIR, DEC-249):**
  se aplica en toda sesión, relevo y cierre; también está en el
  `~/.claude/CLAUDE.md` global. Máxima productividad y paralelismo sin
  recortar trabajo por ahorrar tokens; el tope de agentes se fija por
  medición de recursos, no por un número fijo. Resumen operativo y
  equivalencias: `docs/politica-mp-oir.md`.
- **FLUJO CONTINUO DE AGENTES, SIEMPRE VIGENTE (orden de Ortega,
  2026-12-10, DEC-260):** el coordinador anticipa el trabajo para que
  nunca haya que esperar a que Ortega lo pida. La cola está en
  `docs/cola-de-trabajo.md`.
  1. Al iniciar o recibir un relevo: leer la cola, contar agentes
     activos, medir carga y memoria, y lanzar lo que quepa.
  2. Cuando un agente entrega: lanzar de inmediato su revisor (si la
     ficha es compleja) y la primera ficha de la cola cuya dependencia
     esté cumplida y cuya reserva no choque con otra abierta.
  3. Esperar la CI no detiene el trabajo: solo fusionar necesita verde.
  4. Mantener al menos 3 fichas escritas por adelantado. Al lanzar una,
     escribir la siguiente, solo de especificaciones aprobadas.
  5. Tope por medición: carga ≤6 y ≥2 GB disponibles. Si no cabe otro
     agente, la ficha queda en cola y se dice por qué.
  6. Si lo que sigue depende de un dato o una decisión de Ortega, se le
     pregunta y se avanza con lo demás.
- **Modelos (DEC-177):** Sonnet para lo diario; Opus para planear y
  cerrar olas, trabajos grandes y encargos complicados, tanto del
  coordinador como de los programadores. Precisa la tabla de «Agentes».
- **Sin control de uso por el coordinador (DEC-210, sustituye a DEC-171):** no
  se consultan los límites de ventana ni semanales; Ortega avisa cuando haya
  que bajar. Mientras no lo diga, el máximo de agentes en paralelo que no
  choquen, con calidad. Siguen los límites físicos del servidor.
- **Organización del equipo (DEC-180):** carriles, controles de riesgo
  y qué hacer con saturación, en `docs/control-uso-sesion.md`.
- **Control horario silencioso del coordinador (orden de Ortega,
  2026-12-09):** al iniciar o recibir un relevo, el coordinador crea una
  tarea recurrente cada hora que solo verifica y actúa, sin informes a
  Ortega. Prompt estándar y detalle: `docs/politica-control-horario.md`.

## Flujo de trabajo
- Los doce pasos de `EXP/10-sdd/flujo-implementacion.md`.
- Una iteración = una especificación aprobada (o parte de ella) con
  sus historias; se termina con su criterio de aceptación verificado
  por una comprobación que devuelve pasa o falla, no con "compila".
- El revisor trabaja en sesión distinta a la del programador que
  escribió el código.
- Probar con volumen realista desde el principio: las aplicaciones y
  las referencias cruzadas son las tablas caras.
- La aceptación final es humana (Ortega y el representante del cliente).
  Ningún agente firma por el cliente ni activa un pago.
