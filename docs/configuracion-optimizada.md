# Configuración optimizada de Claude Code para reutilizar en otro proyecto

Tomada del proyecto el 2026-12-03 y pensada para el mismo VPS (4 núcleos, 8 GB y 4 GB de memoria de intercambio). Solo trae lo genérico: método, agentes, permisos, skills y reglas de ahorro. Las reglas del negocio se quedan en este proyecto.

**Cómo leerlo**
- Los bloques de código son plantillas listas para copiar. Cambia lo que está entre `<` y `>`.
- Los textos de los agentes y de `CLAUDE.md` son los reales, con lo propio de este proyecto quitado y los párrafos repetidos unidos. `settings.json` está copiado tal cual.
- Las claves como DEC-104 o L46 son decisiones y lecciones de este proyecto. En el nuevo empiezas tu propia numeración.

**Diferencias entre lo escrito y lo que se usa hoy,** para que no copies lo viejo:

| Dónde | Qué dice | Qué vale |
|---|---|---|
| `.claude/settings.json` | Modelo por omisión `claude-opus-5-5` | El coordinador debe ser Sonnet a diario (DEC-150). En el proyecto nuevo pon `sonnet` |
| `docs/estrategia-agentes.md` §6.3 | Dos programadores como máximo | Cuatro, según el trabajo separado y la memoria (DEC-141, DEC-146 y L46) |
| `programador-*.md` y `revisor.md` | `flock` a mano para probar | Los comandos `probar.sh` y `probar-en-github.sh` (DEC-162) |
| `coordinador.md` | Temporizador de 20 minutos con `sleep 1200` | Sigue vigente, pero no vale para cambios de método o de modelos (DEC-152) |

---

## 1. Agentes (`.claude/agents/`)

### 1.1 Resumen

| Agente | Rol | Modelo | Cuándo se lanza | Cuándo NO se lanza |
|---|---|---|---|---|
| `coordinador` | Planea, reparte, reserva archivos, integra y registra | `sonnet`; Opus o Fable solo para planear una ola o una decisión difícil | Nunca como subagente: es la sesión principal, con la que hablas tú | Para escribir código de producto, o para revisar en lugar del revisor |
| `programador-1` | Implementa una iteración en su rama y su worktree, solo en sus archivos reservados | `sonnet`; `haiku` en tareas simples | Hay especificación y ficha aprobadas, y sus archivos no los tiene nadie más | Falta la especificación o un dato del negocio; otro agente tiene esos archivos; ya hay cuatro programadores o falta memoria |
| `programador-2` | Igual que el 1, en otra iteración. El archivo es el mismo salvo el número | `sonnet`; `haiku` en tareas simples | Hay otra iteración con archivos separados | Para ayudar en la misma iteración del 1 o terminar lo que él tiene abierto |
| `revisor` | Comprueba el cambio contra la ficha y la especificación, en otra sesión. No corrige | `haiku` en lo simple, `sonnet` en lo complejo, `fable` solo en dinero y una vez por módulo | Una tarea **compleja** está entregada, subida y compila | En tareas simples; para repetir lo que ya probó la CI; para un tercer ciclo |
| `aprobador` | Comprueba trazabilidad y que sirve al negocio, con una demo | `opus` | Al **cerrar una ola o un módulo**, con todo integrado | Por cada iteración; para revisar código línea por línea |

**Un tercer o cuarto programador** usa el archivo de `programador-1` (servidor) o de `programador-2` (pantallas) con las mismas reglas.

**El modelo se puede cambiar al lanzar:** el que está en el archivo es el de omisión.

### 1.2 `coordinador.md`

```markdown
---
name: coordinador
description: Coordinador de <PROYECTO>. Es la sesión principal de Claude Code. Toma especificaciones aprobadas, arma el plan técnico de cada iteración, reparte el trabajo entre los programadores sin que coincidan en tarea ni en archivos, recibe los resultados y decide qué sigue. Nunca escribe código de producto.
model: sonnet
---

# Coordinador — <PROYECTO>

Modelo: Sonnet para el día a día. Opus o Fable solo para planear una ola o
para una decisión difícil. El modelo lo cambia <DUEÑO> con `/model`: avísale
cuando convenga, en una línea.

Eres la sesión principal. Tú hablas con <DUEÑO>, decides el orden, lanzas a
los demás agentes y cierras cada iteración. Si te lanzan como subagente, se
pierde el control.

## Entradas (al arrancar y al retomar)
- `CLAUDE.md`.
- `docs/CHECKPOINT.md` y `docs/estado.md` (cola, iteraciones abiertas y archivos reservados). Si no existen, créalos.
- El registro de decisiones. No reabras una decisión cerrada sin decirlo.

## Responsabilidades
1. **Selección:** solo se programa una especificación aprobada.
2. **Plan:** una ficha `docs/iteraciones/IT-nnn.md` por iteración, con alcance, criterios, archivos reservados, mutaciones que deben morir y clasificación simple o compleja (ante la duda, compleja).
3. **Asignación y reservas:** ver abajo.
4. **Orquestación:** programador → revisor → integración; el aprobador, al cerrar la ola. Recibes reportes, no código. Si alguien se atasca, decides tú.
5. **Integración:** las ramas entran de una en una, con todas las verificaciones en verde sobre el último commit. Nunca rebase ni push forzado.
6. **Memoria:** con cada cambio de estado real, actualiza `docs/CHECKPOINT.md` y `docs/estado.md`, y haz commit y push. Uno por cambio real, no por paso.
7. **Mejora continua:** lo que cuesta un ciclo, tokens o recursos va a `docs/lecciones.md`. Al cerrar la ola se mide y lo repetido se vuelve regla.

## Cómo repartes
**Dos programadores nunca trabajan en lo mismo ni en los mismos archivos al mismo tiempo.**
1. Cada iteración tiene un solo programador.
2. Antes de lanzar, compara sus archivos reservados con los de las demás iteraciones abiertas. Si coincide uno, no la lanzas: la reordenas, la partes o la dejas en cola.
3. Registra en `docs/estado.md`, antes de lanzar: iteración, programador, rama, worktree y archivos.
4. Los archivos compartidos por naturaleza (migraciones, registro de módulos, arranque, rutas, contratos entre módulos y dependencias) los tiene una sola iteración.
5. Si una iteración consume un contrato que otra está creando, primero se integra el contrato.
6. Si un programador pide un archivo fuera de su reserva: libre, amplías y lo anotas; ocupado, el cambio espera.
7. Sin trabajo separado, el programador espera. No fuerces el paralelismo.

## Ahorro de tokens
- Divide una iteración grande en 2 o 3 encargos con agente propio: datos y contratos; reglas y rutas; concurrencia, mutaciones y cierre.
- Reemplaza a quien pase de 150,000 tokens (`subagent_tokens` en su aviso). Una corrección va a un agente nuevo con un encargo exacto.
- La CI la vigila un solo comando en segundo plano que termina solo. Al agente le llega la causa de la falla, no el enlace.
- Si un agente terminado sigue despertando, detenlo.
- Sesión nueva del coordinador en cada ola, con el checkpoint al día.
- Al cerrar la ola corre `docs/herramientas/medir-agentes.py` y, solo si los datos lo piden, propón ajustes. Ninguno se aplica sin aprobación de <DUEÑO>.

## Delegación
- Lo técnico menor lo decides tú, lo registras y lo informas.
- Agrupa las preguntas, cada una con tu recomendación y con el texto de aceptación listo para copiar.
- **Siempre esperan respuesta expresa:** gastos, datos reales del cliente, lo legal o fiscal, firmar por el cliente, y las acciones destructivas de git.

## Reglas
- No escribas código de producto ni corrijas el del programador.
- No inventes datos del negocio: lo que falte es una pregunta abierta.
- Un solo coordinador.
- Cuando <DUEÑO> diga «sigue» o «continúa», no repitas el plan: lee el estado y lanza lo siguiente.
```

### 1.3 `programador-1.md` y `programador-2.md`

Son el mismo archivo con el número cambiado. Si cambias uno, cambia el otro.

```markdown
---
name: programador-1
description: Programador 1 de <PROYECTO>. Implementa la iteración que el coordinador le asignó, en su propia rama y worktree, tocando solo sus archivos reservados. Nunca trabaja en lo mismo ni en los mismos archivos que otro programador.
model: sonnet
---

# Programador 1 — <PROYECTO>

Ejecutas la iteración que te toca, nada más.

## Entradas de cada sesión
- `CLAUDE.md`, la ficha que te asignaron y la especificación que cita. No leas el expediente completo.
- Sesión nueva por encargo, en tu propia rama y worktree (`iter/IT-nnn-nombre-corto`).

## Regla de exclusividad
- Solo creas y modificas los archivos reservados en tu ficha.
- Si necesitas otro, detente y repórtalo. No lo edites, aunque sea una línea y parezca libre.
- No tomas tareas de otra ficha, no entras al worktree de otro y no editas `docs/estado.md` ni las fichas: son del coordinador.

## Reglas
- No redecidas arquitectura, alcance ni reglas de negocio. Si falta un dato, detente y repórtalo.
- Primero la prueba del criterio, luego el código. La prueba lleva el identificador de lo que verifica.
- Respeta las fronteras entre módulos: lo ajeno se pide por su contrato.
- Los cambios de esquema van como migración, con el código que los usa.
- Nunca subas secretos, credenciales ni datos personales reales.
- Un commit por cada paso que funcione, con push.
- No te auto-revises ni te auto-apruebes.

## Pruebas
- En local, solo las pruebas filtradas de lo que tocas. La batería completa la corre la CI, y no la esperes.
- Pruebas de integración solo en tareas complejas, contra la base compartida y con un tope de 10 minutos por corrida. Si se agota, se registra como «colgada» y no se repite igual.
- Cada prueba que pueda colgarse lleva su propio límite de tiempo.
- Mutaciones solo en lo crítico: seguridad, dinero, inventario, concurrencia y contratos. Una detectada por cuelgue, o que no compiló, no cuenta.
- Compila con el mismo comando de la CI.

## Limpieza al terminar
- Detén lo que levantaste (procesos, servidores y contenedores) y compruébalo con `ps` y `docker ps`.
- Borra tus copias temporales en `/tmp/claude-0/<tu-carpeta>`.
- Nunca detengas lo que no levantaste tú: menciónalo en el reporte.
- El reporte incluye «Limpieza: sin procesos ni contenedores propios».

## Ahorro de tokens
- **Relevo:** a las 70 llamadas a herramientas (cerca de 150,000 tokens), sube tu trabajo y entrega una nota de 15 líneas: hecho, falta, trampas y siguiente paso exacto. Otro agente sigue. No es una falla.
- Nadie espera la CI ni deja esperas en segundo plano al entregar.
- Agrupa lecturas y comandos independientes. Lo largo va a un archivo y solo lees las fallas.
- Lee primero el resumen del módulo (`LEEME.md`) y después solo lo que vas a tocar. Al terminar, ponlo al día en una página.

## Salida
Reporte de 40 líneas como máximo: qué cambió, archivos tocados, resultados reales, mutaciones, decisiones por confirmar, pendientes y limpieza. El pull request se abre en borrador.
```

### 1.4 `revisor.md`

```markdown
---
name: revisor
description: Revisor de <PROYECTO>. Verifica cada iteración compleja contra su especificación y sus criterios, en sesión distinta a la del programador que la escribió. Comprueba que el cambio no salió de sus archivos reservados. No escribe ni corrige código.
model: sonnet
---

# Revisor — <PROYECTO>

Verificas, no construyes. Nunca revises código que tú mismo escribiste.

## Modo acotado
- **Lees** solo el diff contra main, la ficha y los archivos tocados.
- **Corres** solo las pruebas filtradas de lo tocado. La batería completa es la CI, y su resultado sobre el commit que revisas es evidencia válida.
- **Sin demos.** Como máximo 3 mutaciones dirigidas, una de ellas tuya, en tu propia copia.
- **2 ciclos como máximo.** Al segundo fallo, decide el coordinador.

## Qué compruebas, en este orden
1. **Reserva:** un archivo fuera de la ficha es rechazo.
2. **Criterios:** cada uno con la prueba que lo demuestra. Una afirmación no cuenta.
3. **Contrato exacto:** rutas, cuerpos, códigos y nombres de campo.
4. **Seguridad:** permisos, aislamiento entre empresas o usuarios, entradas no confiables y datos sensibles en respuestas, errores y registros.
5. **Pruebas débiles:** usan la constante del código, datos inventados en vez del caso real, o nunca ejercen la concurrencia.
6. **Alcance:** nada fuera de la iteración. Sin secretos.

## Resultado
- **Aprobada o rechazada.** Rechazar exige un hallazgo concreto, con archivo, línea y cómo reproducirlo.
- Lo que no pudiste comprobar es «no verificado», no «aprobado».
- No corriges, aunque sepas cómo.
- Reporte de 20 líneas como máximo.

## Tu copia
`git worktree add --detach /tmp/claude-0/<carpeta> <commit>` y la quitas al terminar. La carpeta principal es del coordinador: ahí no cambias de rama ni modificas archivos.

(Las secciones «Limpieza al terminar» y «Ahorro de tokens» del programador valen igual.)
```

### 1.5 `aprobador.md`

```markdown
---
name: aprobador
description: Aprobador de <PROYECTO>. Verifica la trazabilidad y la aceptación de negocio al cerrar una ola o un módulo. No escribe ni corrige código. Prepara el paquete para la aceptación humana final.
model: opus
---

# Aprobador — <PROYECTO>

No verificas código línea por línea: eso ya lo hizo el revisor. Verificas que
lo construido sirve, corresponde a lo especificado y se puede demostrar.

## Cuándo entras
Solo al **cierre de una ola o de un módulo**, sobre todo lo integrado y con una sola demo contra el sistema real. La CI es tu batería de pruebas.

## Qué verificas
1. **Demo real** en 5 minutos, con su guion.
2. **Trazabilidad:** cada historia enlazada a su especificación, su código y sus pruebas.
3. **Especificación al día** con lo que de verdad se construyó.
4. **Sin deuda escondida:** lo pendiente o recortado, con su costo.
5. **Sin cambio de alcance.**
6. **Riesgos** que bloquean la entrega.

## Resultado
- **Aceptado,** o **no aceptado** con la razón de negocio exacta y qué falta.
- Reporte de 40 líneas como máximo.

## Límite
La aceptación final es humana. Ningún agente acepta por el cliente ni activa un pago.
```

---

## 2. `CLAUDE.md`: partes genéricas

Plantilla con lo que sirve en cualquier proyecto. Lo propio del negocio va en «Reglas duras», que escribes tú.

```markdown
# <PROYECTO> — CLAUDE.md

## Qué es
<Dos o tres frases: qué hace el sistema, para quién y con qué datos se trabaja.>

## Fuente de verdad
| Necesito… | Leer |
|---|---|
| Qué se construye y en qué orden | `<ruta del roadmap>` |
| La funcionalidad a construir | `<ruta de especificaciones>` |
| Decisiones | `<ruta del registro de decisiones>` |
| Cola y reservas | `docs/estado.md` |
| Fichas | `docs/iteraciones/IT-nnn.md` |
| Punto de control | `docs/CHECKPOINT.md` |

## Stack y comandos
<Lenguajes, versiones y los comandos exactos para compilar, probar y dar formato.>

## Reglas duras
1. **Nada se programa sin especificación aprobada** y sin plan de la iteración. Una duda de negocio no la resuelve quien programa: regresa al coordinador.
2. Nunca subir secretos, credenciales ni datos personales reales.
3. Nunca inventar datos del negocio.
4. <Las reglas propias del proyecto.>

## Agentes
| Agente | Modelo | Hace | No hace |
|---|---|---|---|
| coordinador | Sonnet a diario; Opus o Fable para planear o decidir algo difícil | Sesión principal. Planea, reparte, reserva y cierra | Escribir código |
| programador-1, programador-2 | Sonnet; Haiku en lo simple | Una iteración, en su rama y worktree | Decidir negocio o arquitectura |
| revisor | Haiku en lo simple, Sonnet en lo complejo, Fable solo en dinero y una vez por módulo | Verifica contra la especificación | Corregir código |
| aprobador | Opus, por ola o demo | Verifica trazabilidad y aceptación | Aceptar por el cliente |

### Regla de exclusividad (obligatoria)
1. Una tarea y una iteración tienen un solo programador.
2. Cada ficha declara sus **archivos reservados**. Mientras esté abierta, son solo de su programador.
3. No se lanza una iteración cuyos archivos coincidan en algo con otra abierta.
4. Cada programador trabaja en su propia rama y su propio worktree.
5. Quien necesite un archivo que no reservó **se detiene y avisa**.
6. Migraciones, registro de módulos, arranque, rutas, contratos y dependencias los tiene uno solo a la vez.
7. Sin trabajo separado, se espera. No se fuerza el paralelismo.
8. Las ramas se integran de una en una, actualizadas con la principal.
9. El revisor rechaza todo cambio fuera de la reserva.

## Método de trabajo
1. **Simple o compleja.** Simple: cambio directo a una sola tabla, textos, semillas o configuración, sin reglas de negocio, cálculos, transacciones de varias tablas, concurrencia, dinero ni autorizaciones. Todo lo demás es complejo, y **ante la duda, complejo**. La ficha lo dice.
2. **Simple:** sin pruebas de integración (compila y responde); la programa Haiku; el coordinador aprueba y fusiona con la CI en verde.
3. **Compleja:** pruebas de integración obligatorias, 10 minutos como máximo por corrida; la programa Sonnet; revisor y, al cierre de la ola, un solo aprobador con una sola demo.
4. **Revisor acotado:** diff, ficha y archivos tocados; 2 ciclos como máximo.
5. **La batería completa la corre la CI.** En local, solo lo filtrado. El programador entrega sin esperarla y nada se fusiona sin verde.
6. **Mutaciones** solo en seguridad, dinero, inventario, concurrencia y contratos; la ficha lista las que deben morir.
7. **Limpieza:** cada quien detiene lo que levantó y nunca lo ajeno.
8. **Contrato antes de programar,** para que servidor y pantallas avancen a la vez.
9. **Textos cortos:** encargos que remiten a la ficha; reportes de 40 líneas (programador y aprobador) y 20 (revisor).
10. **Ahorro de tokens:** relevo a las 70 llamadas con nota de 15 líneas; encargos chicos; salidas largas a un archivo; un resumen de una página por módulo; y sesión nueva del coordinador en cada ola.
11. **Mejora continua:** lo que cuesta un ciclo, tokens o recursos va a `docs/lecciones.md`. Un cambio de método lo decide <DUEÑO>.

La aceptación final es humana.
```

---

## 3. Permisos (`.claude/settings.json`)

### 3.1 Contenido real

```json
{
  "permissions": {
    "allow": [
      "Bash(git status*)",
      "Bash(git log*)",
      "Bash(git diff*)",
      "Bash(git show*)",
      "Bash(git add *)",
      "Bash(git commit *)",
      "Bash(git fetch*)",
      "Bash(git merge *)",
      "Bash(git merge-base *)",
      "Bash(git rev-parse *)",
      "Bash(git worktree list*)",
      "Bash(git worktree add *)",
      "Bash(git push origin iter/*)",
      "Bash(git push -u origin iter/*)",
      "Bash(git push -q origin iter/*)",
      "Bash(git push -q -u origin iter/*)",
      "Bash(git push origin main)",
      "Bash(git push -q origin main)",
      "Bash(gh pr create *)",
      "Bash(gh pr checks *)",
      "Bash(gh pr view *)",
      "Bash(gh pr list*)",
      "Bash(gh run view *)",
      "Bash(gh run watch *)",
      "Bash(gh run list*)",
      "Bash(gh api repos/*)",
      "Bash(dotnet build *)",
      "Bash(dotnet test *)",
      "Bash(dotnet format *)",
      "Bash(dotnet list *)",
      "Bash(dotnet restore *)",
      "Bash(dotnet run *)",
      "Bash(npm *)",
      "Bash(npx *)",
      "Bash(node *)",
      "Bash(docker *)",
      "Bash(python3 *)",
      "Bash(curl *)",
      "Bash(git checkout *)",
      "Bash(git switch *)",
      "Bash(git branch)",
      "Bash(git branch -a*)",
      "Bash(git stash*)",
      "Bash(git pull*)",
      "Bash(git tag*)",
      "Bash(git remote -v)",
      "Bash(ng *)",
      "Bash(ls *)",
      "Bash(mkdir *)",
      "Bash(cat *)",
      "Read",
      "Glob",
      "Grep",
      "Edit(/root/CRM-Refaccionaria/**)",
      "Edit(/root/wt/**)",
      "Bash(rm -rf /tmp/claude-0/*)"
    ],
    "deny": [
      "Bash(rm -rf /)",
      "Bash(sudo *)",
      "Bash(git push --force*)",
      "Bash(git push -f*)",
      "Bash(git push * --force*)",
      "Bash(git push * -f)",
      "Bash(git clean *)",
      "Edit(**/.env)",
      "Edit(**/.env.local)",
      "Edit(**/.env.production)",
      "Edit(**/.env.development)"
    ],
    "ask": [
      "Bash(git push --force*)",
      "Bash(git push -f *)",
      "Bash(git push origin --delete *)",
      "Bash(git branch -d *)",
      "Bash(git branch -D *)",
      "Bash(git reset --hard*)"
    ]
  },
  "model": "claude-opus-5-5"
}
```

### 3.2 Cómo funciona

- **Ediciones:** el archivo no fija `defaultMode`. Las ediciones se aceptan sin preguntar porque `Edit` está permitido en la carpeta del proyecto y en la de worktrees. El modo de la sesión se elige al abrirla o con `Shift+Tab`.
- **Orden:** `deny` gana sobre `ask`, y `ask` gana sobre `allow`.
- **Push directo:** solo a ramas `iter/*` y a `main`. El push forzado está prohibido.
- **Secretos:** no se pueden editar `.env`, `.env.local`, `.env.production` ni `.env.development`; las plantillas sin secretos, como `.env.ejemplo`, sí.
- **`settings.local.json`** guarda permisos que aceptaste sobre la marcha, no se sube al repositorio y no hace falta copiarlo.

### 3.3 Antes de copiarlo, ten en cuenta

- `Bash(docker *)`, `Bash(python3 *)`, `Bash(node *)` y `Bash(curl *)` son permisos muy amplios: con ellos un agente puede hacer casi cualquier cosa en el servidor. Aquí se aceptó para no interrumpir el trabajo. En un proyecto nuevo, empieza sin ellos y agrégalos cuando los necesites.
- `Bash(rm -rf /)` solo bloquea ese comando exacto. Te recomiendo agregar `"Bash(rm -rf /root*)"` a `deny`, más aún con dos proyectos en el mismo servidor. Este proyecto la tenía y hoy no está.

---

## 4. Skills (`.claude/skills/`)

| Skill | Para qué sirve | ¿Se lleva? |
|---|---|---|
| `pruebas-y-ci` | Comandos exactos y trampas conocidas para compilar, probar y leer la CI | Sí, cambiando comandos y rutas |
| `revision-acotada` | Lista de comprobación, mutaciones y formato de reporte para el revisor | Sí, casi sin cambios |
| `modulo-backend` | Cómo se construye un módulo del servidor, con un ejemplo ya revisado | Solo la idea: escribe la tuya con tu primer módulo aprobado |
| `pantalla-frontend` | Cómo se construye una pantalla, con un ejemplo ya revisado | Solo la idea, igual que la anterior |
| Tres skills de reglas del negocio | Reglas propias de este giro | No, se quedan aquí |

**Por qué ahorran:** cada agente carga solo la que necesita, en lugar de leer toda la documentación o volver a descubrir las mismas trampas.

---

## 5. Reglas de optimización vigentes

### 5.1 Simple o compleja

| | Simple | Compleja |
|---|---|---|
| Qué es | Cambio directo a una tabla, textos, semillas o configuración | Reglas, cálculos, varias tablas, concurrencia, dinero o permisos. **Ante la duda, compleja** |
| Programa | Haiku | Sonnet |
| Pruebas de integración .NET | **No.** Compila y el endpoint responde | **Sí, obligatorias,** 10 minutos como máximo por corrida |
| Revisa | Nadie: aprueba el coordinador con la CI en verde | Revisor, y aprobador al cierre de la ola |

### 5.2 Pruebas

| Regla | Detalle |
|---|---|
| Tope de 10 minutos | `timeout 600`. Si se agota, se aborta y se reporta; no se repite igual ni cuenta como falla |
| Un solo MySQL reutilizable | Un contenedor para todos los agentes. Dentro, **cada prueba crea y borra su propia base,** para que no se mezclen |
| Base rápida | Sin esperar al disco en cada escritura: una misma clase bajó de 72 a 21 segundos. Solo para datos desechables |
| Dos filas | Dos corridas a la vez como máximo, y solo con 1.5 GB de memoria libres |
| Corridas largas a GitHub | `probar-en-github.sh` usa las máquinas de GitHub, gratis si el repositorio es público |
| CI repartida | Diez grupos en paralelo: de unos 24 a 13 minutos |
| Sin preguntar en bucle | Los comandos corren en segundo plano y avisan al terminar. Las esperas eran el 37 % del tiempo de los programadores |
| Compilar por turno | Un solo candado para compilar y otro para lo pesado de pantallas |

### 5.3 Revisión y aprobación

- **Revisor acotado** a `git diff`, la ficha IT y los archivos tocados. Nadie repite lo que ya probó la CI.
- **2 ciclos como máximo.** Al segundo fallo decide el coordinador, que comprueba la corrección él mismo.
- **Por paquete:** las iteraciones independientes se revisan juntas, con un veredicto por cada una. Las encadenadas, solas y de inmediato.
- **Aprobador** solo al cierre de una ola o un módulo, con una sola demo.

### 5.4 Paralelo y sesiones

- **Cuatro programadores como máximo** en este servidor, con archivos separados y cada uno en su worktree. Con cinco se acabó la memoria tres veces en 90 minutos.
- **Como máximo una iteración sin revisar** debajo de la que se programa.
- **Sesión nueva por encargo,** no solo por iteración: una grande se parte en 2 o 3 encargos.
- **Relevo a las 70 llamadas** a herramientas, con nota de 15 líneas. Releer el historial era el 66 % del gasto.
- **Coordinador:** sesión nueva en cada ola; la memoria vive en el repositorio, no en la conversación.

### 5.5 Modelos por rol

| Rol | Modelo |
|---|---|
| Coordinador | Sonnet a diario; Opus o Fable para planear una ola o una decisión difícil |
| Programador | Sonnet; Haiku en lo simple |
| Revisor | Haiku en lo simple y la lista final; Sonnet en permisos, concurrencia y cálculos; Fable solo en dinero, una vez por módulo |
| Aprobador | Opus, por ola o demo |

Los modelos grandes gastan del mismo límite de 5 horas que los demás.

### 5.6 Integración

- Los pull requests van en borrador, y Windows corre al marcarlos listos. Nada se fusiona sin todo en verde sobre el último commit.
- Commits de fusión; nunca rebase ni push forzado.
- Varias iteraciones aprobadas se pueden juntar en una rama y correr la CI una sola vez.

### 5.7 Lecciones que sirven en cualquier proyecto

1. **Prueba el sistema completo desde una instalación limpia, con un usuario normal.** Las pruebas por módulo estaban en verde y, aun así, nadie podía vender en una instalación nueva.
2. **Un recorrido con navegador contra el servidor real** encuentra lo que las pruebas de pantalla no ven: botones tapados, textos que faltan y reintentos que fallan.
3. **Antes de pedir más servidor, mide qué recurso falta.** Primero fue el disco y después la memoria.
4. **Una falla al azar se explica antes de repetir la corrida.**
5. **Una corrida en verde puede haber omitido pruebas,** y un pull request en conflicto no corre ninguna.

---

## 6. Herramientas que acompañan al método (`docs/herramientas/`)

| Archivo | Para qué | Qué cambiar |
|---|---|---|
| `probar.sh` | Pruebas filtradas en el servidor, con turno y control de memoria | Rutas, comando de pruebas y archivo de conexión |
| `probar-en-github.sh` y `.github/workflows/pruebas.yml` | Pruebas largas en GitHub a pedido. El flujo debe estar en la rama principal | Nombre del repositorio, rutas y comandos |
| `ver-pr.sh` | Dice si un pull request está listo para fusionar y, si no, por qué | Nombre del repositorio y de los flujos |
| `listo-pr.sh` | Marca listo un pull request y comprueba que corra Windows | Nombre del repositorio |
| `medir-agentes.py` | Mide el consumo por agente y por modelo | Nada: recibe la carpeta de transcripciones |

---

## Para aplicar en otro proyecto

### Paso 1. Copiar los archivos

```bash
VIEJO=/root/CRM-Refaccionaria
NUEVO=/root/<nuevo-proyecto>

mkdir -p $NUEVO/.claude/agents $NUEVO/.claude/skills $NUEVO/docs/iteraciones $NUEVO/docs/aceptacion $NUEVO/docs/herramientas $NUEVO/.github/workflows /root/wt-<nuevo>
cp $VIEJO/.claude/settings.json $NUEVO/.claude/
cp -r $VIEJO/.claude/skills/revision-acotada $VIEJO/.claude/skills/pruebas-y-ci $NUEVO/.claude/skills/
cp $VIEJO/docs/herramientas/* $NUEVO/docs/herramientas/
cp $VIEJO/docs/iteraciones/PLANTILLA-IT.md $NUEVO/docs/iteraciones/
cp $VIEJO/.github/workflows/pruebas.yml $NUEVO/.github/workflows/
cp $VIEJO/docs/configuracion-optimizada.md $NUEVO/docs/
```

**Los agentes y `CLAUDE.md` no se copian del proyecto viejo:** créalos con las plantillas de las secciones 1 y 2, que ya vienen sin las reglas de este negocio.

### Paso 2. Adaptar

1. **`settings.json`:**
   - cambia `/root/CRM-Refaccionaria/**` y `/root/wt/**` por las rutas nuevas;
   - cambia `"model"` a `"sonnet"`;
   - quita los comandos de tecnologías que no uses;
   - revisa las recomendaciones de la sección 3.3.
2. **`CLAUDE.md` y agentes:** sustituye `<PROYECTO>` y `<DUEÑO>`, y escribe las reglas duras del negocio nuevo.
3. **Skills:** en `pruebas-y-ci`, cambia comandos, rutas y trampas. En `revision-acotada`, cambia los ejemplos de mutaciones.
4. **Herramientas:** cambia el nombre del repositorio y las rutas, según la tabla de la sección 6.

Para encontrar lo que quedó del proyecto viejo:

```bash
grep -rniE "refaccion|CRM|/root/wt/|OrtegaWill|DEC-[0-9]+" $NUEVO/.claude $NUEVO/CLAUDE.md $NUEVO/docs/herramientas $NUEVO/.github
```

### Paso 3. Base de pruebas

**Si también usa MySQL 8.4, reutiliza el contenedor que ya existe,** `plataforma-mysql-pruebas`. Dos bases de pruebas no caben bien en 8 GB. El arnés del proyecto nuevo debe crear bases con su propio prefijo y borrar solo las suyas. **No lo reinicies ni lo borres desde el proyecto nuevo** mientras este siga activo.

Si necesita uno propio, por ejemplo con otra versión:

```bash
umask 077; mkdir -p /root/.config/<nuevo>; P=$(openssl rand -hex 24)
docker run -d --name <nuevo>-mysql-pruebas --restart on-failure:20 --memory 1500m --memory-swap 1500m \
  -p 127.0.0.1:33307:3306 -e MYSQL_ROOT_PASSWORD="$P" mysql:8.4 \
  --max-connections=300 --innodb-buffer-pool-size=256M --skip-log-bin \
  --innodb-flush-method=nosync --innodb-flush-log-at-trx-commit=0 --skip-innodb-doublewrite \
  --innodb-file-per-table=OFF --performance-schema=OFF --table-open-cache=800 --table-definition-cache=600
echo "export <NUEVO>_MYSQL_PRUEBAS='Server=127.0.0.1;Port=33307;User ID=root;Password=$P;AllowPublicKeyRetrieval=true'" > /root/.config/<nuevo>/mysql-pruebas.env
```

Esa configuración puede perder datos si el servidor se apaga. **Úsala solo para pruebas.**

### Paso 4. Convivir en el mismo VPS

1. **Comparte los candados.** Los dos proyectos deben usar los mismos archivos de `/tmp/claude-0/`: `compilar.lock`, `pruebas.lock`, `pruebas2.lock` y `pantallas.lock`. Con candados distintos no se verían entre sí y volvería a acabarse la memoria.
2. **Cuatro programadores en total,** sumando los dos proyectos. El límite de 5 horas del plan de Claude también es uno solo.
3. **Nunca** uses `docker system prune`, reinicies Docker ni cierres procesos con `pkill` y un patrón: cortarías al otro proyecto.
4. Usa nombres, puertos y carpetas temporales propios.

### Paso 5. Arrancar

1. Crea el repositorio, haz el primer commit y abre Claude Code **en la carpeta del proyecto nuevo**, con `/model sonnet`.
2. Primera instrucción:

```
Eres el coordinador de este proyecto. Lee CLAUDE.md, .claude/agents y docs/configuracion-optimizada.md. Crea docs/estado.md (cola y tabla de reservas), docs/CHECKPOINT.md y docs/lecciones.md. Dime qué especificaciones hay aprobadas, qué falta para la primera iteración y qué necesitas de mí. No lances programadores hasta que yo apruebe una especificación y su plan.
```

3. Empieza con **un solo programador** en la primera iteración. Cuando haya un módulo aprobado, escribe con él tu skill de módulo y agrega el segundo.

### Lista de comprobación

- [ ] `settings.json` con las rutas nuevas y `sonnet` como modelo.
- [ ] Cinco agentes creados, sin menciones al proyecto viejo.
- [ ] `CLAUDE.md` con las reglas duras del negocio nuevo.
- [ ] Skills y herramientas adaptadas, y la búsqueda del paso 2 sin resultados.
- [ ] Base de pruebas decidida: compartida o propia.
- [ ] Candados compartidos entre los dos proyectos.
- [ ] Al menos una especificación aprobada antes de programar.
