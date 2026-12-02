# Plataforma ERP + CRM modular — CLAUDE.md

> Versión del 30 nov 2026. Sustituye a la del 25 nov 2026 (cuatro
> agentes, módulos M-01–M-26, portal Laravel, taller excluido).
> Cambios: cinco agentes con dos programadores, regla de exclusividad,
> catorce módulos del expediente, un solo stack y taller en la segunda
> entrega. Motivo y alcance: DEC-057 del registro de decisiones.

## Qué es
Plataforma empresarial modular (ERP + CRM) con núcleo independiente
del giro. Primer escenario: refaccionaria con taller automotriz;
cliente de validación: Muelles y Tracto-Refacciones Juquilita.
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
`docs/estado.md` (cola y reservas), `docs/iteraciones/IT-nnn.md`
(fichas), `docs/aceptacion/` (actas). Las decisiones nuevas no van en
un archivo aparte: se registran en `EXP/00-governance/registro-decisiones.md`.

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
9. **Fiscal:** sin datos fiscales válidos la venta va a la factura
   global y no se bloquea (BR-FIS-001); un documento se factura una
   sola vez (BR-FIS-002); la devolución facturada genera nota de
   crédito (BR-FIS-003). El PAC no está elegido: no inventarlo.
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
| coordinador | Opus 5.5 (`claude-opus-5-5`), siempre | Sesión principal. Planea la iteración, reparte y reserva, cierra | Escribir código |
| programador-1 | Sonnet | Implementa su iteración en su rama y worktree | Decidir negocio o arquitectura |
| programador-2 | Sonnet | Lo mismo, en otra iteración, otra rama y otro worktree | Lo mismo |
| revisor | Sonnet | Verifica contra la especificación y la Definition of Done | Corregir código |
| aprobador | Opus | Verifica trazabilidad y aceptación de negocio | Aceptar por el cliente |

### Regla de exclusividad (obligatoria)
**Los dos programadores nunca trabajan en lo mismo ni en los mismos
archivos al mismo tiempo.**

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
7. Si no hay una segunda tarea con archivos disjuntos, el segundo
   programador espera. No se fuerza el paralelismo.
8. Las ramas se integran de una en una. La segunda se actualiza con la
   rama principal antes de pasar a revisión.
9. El revisor rechaza toda iteración cuyo cambio toque archivos fuera
   de su reserva.

## Clasificación de tareas: simple o compleja (DEC-104, regla fija)

1. **Clasificación.**
   - **Simple:** CRUD directo a una sola tabla, sin reglas de negocio, sin cálculos, sin transacciones de varias tablas y sin tocar dinero, inventario, crédito, autorizaciones, CFDI ni sincronización. Ejemplos: altas, bajas, cambios y listados de catálogos; cambios de textos o de la interfaz; datos semilla y configuración.
   - **Compleja:** todo lo que tenga reglas de negocio, cálculos, dinero, inventario, descuentos, crédito, autorizaciones, CFDI o timbrado, traspasos, compras, taller, sincronización, concurrencia o transacciones de varias tablas.
   - **Ante cualquier duda, es compleja.**
   - El coordinador clasifica cada iteración en su ficha.
2. **Pruebas .NET.**
   - **Simple:** no se hacen pruebas de integración .NET. Solo se verifica que compila y que el endpoint responde.
   - **Compleja:** las pruebas de integración .NET son obligatorias, con un **tope de 10 minutos por corrida**. Si una corrida pasa de 10 minutos se aborta, se reporta y no se deja corriendo. Se reutiliza **un solo contenedor MySQL por corrida** y se limpia al terminar.
3. **Revisión y aprobación.**
   - **Simple:** programador → el coordinador aprueba en automático y fusiona, con las verificaciones de CI en verde. No se lanzan revisor ni aprobador.
   - **Compleja:** programador → revisor → aprobador → el coordinador fusiona.

Motivo: evitar otra saturación como la de IT-015, cuya corrida de pruebas pasó más de un día al 151 % de CPU. Esta regla prevalece sobre DEC-098 (E) y ajusta DEC-103 (el tope de la batería del servidor baja a 10 minutos).

## Optimización de revisiones, pruebas y tokens (DEC-105, regla fija)

Ajusta DEC-098 y DEC-104. Si se contradicen, vale esta.

1. **El aprobador entra solo al cierre de cada ola o módulo.** Revisa en conjunto todo lo integrado de la ola, con una sola demo contra el servidor real. No interviene por iteración.
2. **El revisor trabaja acotado.**
   - Solo lee el diff, la ficha IT-nnn y los archivos tocados.
   - Corre solo `dotnet test --filter` del módulo afectado, o las pruebas del frontend de los archivos tocados.
   - No hace sondas ni demos.
   - Hace como máximo 3 mutaciones dirigidas.
   - Su reporte tiene 20 líneas como máximo: PASA o FALLA, con `archivo:línea`.
   - **Hay como máximo 2 ciclos.** Al segundo fallo, escala al coordinador y no hay un tercero.
3. **Pruebas acotadas.**
   - Solo en tareas complejas, con un tope de 10 minutos.
   - **Una sola corrida de integración .NET a la vez en todo el servidor**, con el candado `flock -o /tmp/claude-0/pruebas.lock` (L19) y `dotnet build-server shutdown` al terminar.
   - **Un MySQL reutilizable compartido:** el contenedor `plataforma-mysql-pruebas` lo levanta el coordinador. Cada corrida usa una base propia y la borra al terminar. Se baja al cerrar la ola.
   - **La batería completa la corre solo la CI de GitHub.** En local, solo lo filtrado.
   - Mutaciones: el programador hace una por criterio y el revisor, como máximo 3.
4. **Modelos.**
   - **Haiku** para checklists, revisión de tareas simples y pasadas cortas.
   - **Sonnet** para la primera revisión de una tarea compleja.
   - **Opus** para el aprobador y el coordinador.
5. **Simple:** el coordinador aprueba y fusiona, sin revisor ni aprobador. **Compleja:** revisor por iteración y aprobador al cierre de la ola.
6. **Tokens.**
   - **Encargos cortos,** que remiten a la ficha y a secciones exactas sin copiar el contexto.
   - **Reportes de 40 líneas como máximo** para programadores y de 20 para revisores.
   - **Los agentes se continúan con SendMessage** en lugar de relanzarlos.
   - **Fichas breves:** alcance, criterios y reserva.
   - **Un checkpoint por cambio de estado real,** agrupado.
   - **Respuestas cortas a Ortega:** una tabla de estado y solo las decisiones que le tocan.
7. **Integración por lote.** Las iteraciones de una ola se integran juntas cuando es posible, y la CI corre una vez por lote.

## Revisión por paquete (DEC-107, regla fija)

1. **Las iteraciones independientes se revisan en paquete.** Son las que no comparten archivos ni dependen una de otra; por ejemplo, el servidor de un programador y la interfaz del otro.
2. **Las iteraciones encadenadas se revisan solas y de inmediato.** Si B se construye encima de A, A se revisa en cuanto se entrega: en modo acotado y con Haiku cuando se pueda.
3. **Tope de encadenamiento:** un programador tiene como máximo **una** iteración sin revisar debajo de la que programa. Antes de empezar una tercera encima, se revisa la de abajo.
4. **Cierre del paquete:** con 2 iteraciones independientes listas, o cuando una lleve 12 horas esperando, lo que ocurra primero.
5. **Una sola pasada para el paquete:**
   - una copia;
   - el MySQL compartido;
   - una corrida filtrada por la unión de los módulos tocados.
6. **Un veredicto por iteración.** La que falla regresa a su programador; las demás siguen hacia la integración.
7. **Se mantiene** el máximo de 2 ciclos por iteración, y al segundo fallo se escala al coordinador.
8. **La CI de GitHub corre en cada pull request al momento.** El aprobador entra una vez por ola (DEC-105).

## Mejora continua del equipo (DEC-108, regla fija)

Objetivo: acelerar el desarrollo y gastar menos tokens y recursos en cada ola.

1. **Lecciones.** Cuando algo cuesta un ciclo extra, tokens o recursos, el coordinador lo anota en `docs/lecciones.md` en una línea: qué pasó, cuánto costó y qué cambió.
2. **Al cerrar cada ola,** el coordinador revisa las lecciones y convierte en regla lo que se repitió.
   - Lo técnico menor lo aplica él mismo en este archivo o en los archivos de los agentes (DEC-076 A).
   - Lo que cambia el método se propone a Ortega como DEC nueva, con 3 propuestas como máximo.
3. **Lista del coordinador antes de lanzar al revisor**, según L3 y L7:
   - la rama está actualizada con main;
   - `gh pr checks` está en verde sobre el HEAD;
   - no quedan procesos ni contenedores del programador.

   Si algo falta, regresa al programador sin gastar una revisión.
4. **Contrato antes de programar** (L5). La ficha trae el contrato de API detallado o lo referencia. Las dudas del programador se resuelven como precisiones en la especificación.
5. **Pruebas de contrato con literales propios** (L4). Una prueba nunca verifica con la misma constante que el código, y las banderas se verifican como texto.
6. **Agentes:**
   - se continúan con SendMessage;
   - el que repite su reporte se detiene y se reemplaza por uno con un encargo corto (L6);
   - una sola espera de CI en segundo plano por pull request (L11).
7. **Medición por ola,** en `docs/lecciones.md`: iteraciones integradas, ciclos de revisión por iteración y rechazos por causa. Así se ve si el ajuste funcionó.

## Optimización de recursos (DEC-110)
1. **La CI del servidor** solo corre si cambian `src/backend/`, `database/` o su workflow. Los secretos se revisan siempre, en `secretos.yml`.
2. **El coordinador agrupa sus commits de documentación:** uno por cambio de estado real.
3. **Las tareas simples las programa un agente con Haiku;** las complejas, Sonnet.
4. **Mutaciones solo en lo crítico:** seguridad, dinero, inventario, concurrencia y contratos.

## Flujo de trabajo
- Los doce pasos de `EXP/10-sdd/flujo-implementacion.md`.
- Una iteración = una especificación aprobada (o parte de ella) con
  sus historias; se termina con su criterio de aceptación verificado
  por una comprobación que devuelve pasa o falla, no con "compila".
- El revisor trabaja en sesión distinta a la del programador que
  escribió el código.
- Probar con volumen realista desde el principio: las aplicaciones y
  las referencias cruzadas son las tablas caras.
- La aceptación final es humana (Ortega; Eliseo por el cliente).
  Ningún agente firma por el cliente ni activa un pago.
