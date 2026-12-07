# Control de uso de sesión (DEC-171)

> **Sin efecto en lo que toca al uso (DEC-210, 2026-12-04):** los controles, metas,
> cortes y la bitácora de cuota ya no se aplican. Siguen valiendo la organización
> por carriles y los límites físicos del servidor.
>
> **Rotación de sesiones (DEC-246, 2026-12-07):** cuándo y cómo se cambia de
> sesión lo dice DEC-246 del registro de decisiones (se rota al cerrar módulo,
> fase o hito, no por tiempo; traspaso evaluado hacia 60-70 % de contexto y
> prioritario sobre 80 %; nunca a mitad de una operación crítica). Los pasos de
> cierre e inicio que la aplican están en `docs/README.md` §3, §5 y §6.

Regla permanente, vigente desde el ciclo que inicia el 2026-12-03 a las
4:50 p.m. La aplica el coordinador sin que se le pida. Hora local de
Monterrey.

## Controles

1. En cada ventana de 5 horas: al restablecer (unos 5 minutos después),
   a las 2 h 30 y a las 3 h 45.
2. La lectura es `claude -p "/usage"`. La hora de restablecimiento es la
   que reporta ese comando; solo si falla se calcula como el último
   restablecimiento + 5 horas.
3. Al iniciar o retomar una sesión se lee el uso y se programan los
   controles (viven solo en la sesión abierta).
4. Cada control se anota en la bitácora de abajo. La bitácora se publica
   junto con el checkpoint, sin commits propios (DEC-110).

## Meta semanal

Cerrar la semana entre 95 % y 98 % de uso. Cuota por ventana:
(96 − % semanal usado) ÷ ventanas de 5 horas que faltan. Por debajo del
ritmo se lanza trabajo listo; por encima, se cierra lo abierto.

**Excepción DEC-187:** esta semana se lleva al 100 %: sin meta ni cuota
por ventana hasta el 2026-12-04 (8 p.m.). Los cortes por ventana siguen.

**Excepción DEC-185:** hasta el restablecimiento semanal del 2026-12-04
(8 p.m.) se sigue construyendo aunque vayamos por encima del ritmo.

## Decisión en cada control

| Libre en la ventana | Acción |
|---|---|
| Más de 30 % | Se puede lanzar, si el servidor tiene margen. En el control de las 3 h 45, solo encargos que quepan en 45 minutos |
| De 10 % a 30 % | Se cierra lo abierto |
| Menos de 10 % | Solo relevo |

**Agentes a la vez** (DEC-181): sin máximo fijo; tantos como trabajo
listo e independiente permitan el servidor y la cuota. Compilar y probar
pasa siempre por las dos filas con candado.
**Servidor saturado:** carga de 1 minuto mayor que 8, menos
de 2 GB de memoria disponible o las dos filas de pruebas con espera.

## Ritmo de trabajo (DEC-178)

- **Mínimo tres agentes** si hay más de 30 % libre, el servidor tiene
  margen, la semana va por debajo del ritmo y hay trabajo sin choques.
- **Tres fichas listas** en la cola.
- **Se revisa mientras corre la CI,** con la rama unida a `main`;
  integrar exige todo en verde.
- **Máximo dos corridas completas de servidor** en GitHub a la vez.

Se evalúan en el informe del viernes.

## Organización del equipo (DEC-180)

| Carril | Quién | Trabajo |
|---|---|---|
| A · Ruta crítica | programador-1 | Lo que desbloquea la prueba y la siguiente integración |
| B · Servidor | programador-1, segunda instancia | Otro módulo, sin archivos comunes |
| C · Pantallas | programador-2 | Interfaz y recorridos |
| D · Revisión | revisor | Lo entregado |
| E · Sin servidor | Haiku | Fichas, aceptación, guías y preguntas al contador y al taller |

Sin máximo fijo de agentes (DEC-181); **dos compilando o probando** a la
vez, una por fila.

| Riesgo | Control | Si aun así pasa |
|---|---|---|
| Archivos fuera de reserva | `antes-de-revisar.sh`; los LEEME van en la ficha desde el inicio | Se corrige antes de revisar |
| Exceso de corridas | `antes-de-subir.sh` se niega con dos corridas de servidor | El commit queda local, en turno |
| Servidor saturado | `antes-de-lanzar.sh`: carga de 1 y 5 minutos, memoria y filas | Solo lectura |
| Encargos grandes | Un entregable por encargo; dinero se revisa solo, lo demás de dos en dos; relevo a las 70 llamadas | Se corta y se continúa con nota |
| Revisar antes del verde | Con CI roja el revisor solo mira lo corregido | Mismo ciclo si la corrección es menor |
| Trabajo encadenado | Se encadena solo después de la revisión | Se une la corrección antes de entregar |
| Conflictos al integrar | Orden fijo; la segunda rama se une justo antes de su turno | Encargo corto de unión |
| Relleno en el carril E | Cada entrega alimenta una ficha, un acta o una pregunta | Se cierra el carril |
| Borrado de ramas | Prohibición en cada encargo | Se detiene al agente y se avisa |
| Avisos perdidos | Estado en el checkpoint; controles reprogramados al retomar | Se reconstruye desde GitHub y los worktrees |

**Saturación:** con servidor o GitHub llenos, lectura, correcciones
locales y carril E; con archivos o una decisión pendientes, otra
iteración y la propuesta escrita.

## Reglas de mejora (DEC-198)

1. **Sesión nueva** del coordinador al cerrar cada ola o al pasar de 200k de historial: dejar el relevo y pedir a Ortega la indicación (DEC-186).
2. **Sin esperas en segundo plano:** todo encargo lo dice; las verificaciones largas las corre un guion del coordinador.
3. **Iteraciones partidas** en servidor y pantalla cuando no quepan en 70 llamadas.
4. **Tandas:** se arman, verifican y suben con `docs/herramientas/armar-tanda.sh`.
5. **Ficha en `main` antes de crear el árbol** del programador; el reporte va en la ficha, que se incluye en la reserva.
6. **Scratchpad:** cada iteración usa su subcarpeta, también en sus guiones.
7. **Encargos de dinero:** pedir siempre prueba de reintento, sin respuesta, sin diario, sin sesión y cierre mientras envía.
8. **Windows sin fallas falsas:** marcar listo el pull request antes del último push; ese push ya incluye Windows y no hace falta `listo-pr.sh` (se comprueba que la corrida lo incluya).
9. **Auditorías con Opus:** una vez por ola, nunca en paralelo con el cierre.
10. **Árboles integrados (DEC-199):** `docs/herramientas/arboles-integrados.sh` los lista; los quita Ortega, nunca un agente.

## Cola

1. Ruta crítica.
2. Revisiones e integraciones pendientes.
3. Iteraciones con especificación aprobada y plan.
4. Fichas de la siguiente ola y preparación de aceptación (es también el
   trabajo cuando el servidor está saturado y queda cuota).

Sin relleno. Si nada de la cola está listo, se espera y se anota.

## Lo que no cambia

Exclusividad de archivos, revisión acotada y por paquete (DEC-105,
DEC-107), modelos (DEC-150, DEC-170), ahorro de tokens (DEC-151),
pruebas en GitHub (DEC-103, DEC-162) y análisis al cerrar ola con
aprobación de Ortega (DEC-152). La meta nunca rebasa estas reglas.

## Informe semanal

Los viernes, antes del restablecimiento semanal: **máximo 5 líneas** con
cuota usada, iteraciones integradas, ciclos repetidos y qué se ajusta.
Usa `docs/herramientas/medir-agentes.py`.

## Bitácora

| Fecha | Restablecimiento de la ventana | Hora de control | Sesión usada / libre | Semana usada / libre | Servidor (carga, GB libres) | Decisión | Avance sin servidor |
|---|---|---|---|---|---|---|---|
| 2026-12-03 | 4:49 p.m. (próximo) | 1:27 p.m. (previo al primer ciclo) | 24 % / 76 % | 63 % / 37 % | 7.0; 2 GB | Referencia; sin lanzamientos por este control | — |
| 2026-12-03 | 9:49 p.m. | 4:51 p.m. (primer control del ciclo) | 0 % / 100 % | 68 % / 32 %; cuota ≈ 5 % de la semana por ventana | 10.4; filas ocupadas | Saturado: no se lanza lo que compila; integraciones y lectura | Seguimiento de la CI |
| 2026-12-03 | 9:50 p.m. | 4:55 p.m. (control programado de inicio) | 2 % / 98 % | 68 % / 32 % | 4.5 (5 min 7.3); 1.9 GB | No pasa por memoria: no se lanza; 4 agentes en curso | Fichas listas: IT-079, 080, 081, 087 |
| 2026-12-03 | 9:50 p.m. | 7:23 p.m. (2 h 30) | 56 % / 44 % | 76 % / 24 %; esta ventana lleva 8 puntos, por encima de la cuota (DEC-185) | 4.3 (5 min 6.4); 2.8 GB | Margen: siguen 3 programadores y 1 revisor; no se añade otro que compile; carril E: guía de prueba | Guía de prueba al día |
| 2026-12-03 | 9:50 p.m. | 8:36 p.m. (3 h 45) | 72 % / 28 % | 78 % / 22 % (sin tope semanal, DEC-187) | 9.4 (5 min 8.6); 3.1 GB | Solo cerrar: correcciones del candado fiscal y de IT-089 en curso, e integraciones | PAC registrado (DEC-189) |
| 2026-12-03 | 2:50 a.m. del 4 (próximo) | 9:53 p.m. (inicio, sesión nueva) | 0 % / 100 % | 79 % / 21 % (sin tope semanal, DEC-187) | 0.3 (5 min 0.1); 4.8 GB | Margen: dos que compilan y un revisor por lectura | Ficha IT-099 |
| 2026-12-03 | 2:50 a.m. del 4 | 10:37 p.m. (capacidad) | 12 % / 88 % | 80 % / 20 % (sin tope semanal, DEC-187) | 4.7 (5 min 4.6); 4.0 GB | Margen: dos compilan; se escribe IT-102 sin compilar | POS: IT-100 e IT-101 revisadas |
| 2026-12-03 | 2:50 a.m. del 4 | 11:36 p.m. (capacidad) | 20 % / 80 % | 81 % / 19 % (sin tope semanal, DEC-187) | 0.3; 4.8 GB | Margen: IT-107 e IT-081 | POS: PR 85 a 90 de la noche |
| 2026-12-04 | 2:50 a.m. | 12:21 a.m. (2 h 30) | 23 % / 81 % | ~35 % / 19 % | 0.6; 4.3 GB | Margen amplio: verificación previa de IT-092 y documentos pendientes de POS y FIS | PR 92 y 88 integrados |
| 2026-12-04 | 2:50 a.m. | 1:37 a.m. (3 h 45) | 28 % / 82 % | ~32 % / 18 % | 0.1; 5.3 GB | Solo encargos de menos de 45 min: IT-110 (menores de POS) | PR 91 y 93 integrados |
| 2026-12-04 | 7:55 a.m. | 2:55 a.m. (restablecimiento) | 0 % / 82 % | ~40 % / 18 % | 0.5; 5.2 GB | Aprobador de POS (Opus) con demostración; controles 5:25, 6:40 y 7:57 | POS integrado salvo IT-111 |
| 2026-12-04 | 7:50 a.m. | 5:25 a.m. (2 h 30) | 24 % / 86 % | ~45 % / 19 % (sin tope semanal, DEC-187) | 1.4; 4.0 GB | Margen amplio: seguir con facturación; límite real, dos corridas de CI | PR 97 y 99 integrados; PR 101 en Windows |
| 2026-12-04 | 7:50 a.m. | 6:40 a.m. (3 h 45) | 42 % / 88 % (sin vigilar el tope hoy, DEC-191) | ~55 % / 19 % | 8.5; 2.8 GB | Servidor al límite: no se lanza más; se cierran IT-130 e IT-131 | Tanda unida compilada; PR 102 en Windows |
| 2026-12-04 | 12:49 p.m. | 7:57 a.m. (restablecimiento) | 1 % / 90 % (sin tope semanal hoy, DEC-191) | ~35 % / 19 % | 0.0; 4.3 GB | Aprobador de facturación y auditoría de huecos; controles 10:19, 11:34 y 12:56 | PR 103 en Windows; IT-136 en espera |
| 2026-12-04 | 12:49 p.m. | 10:19 a.m. (2 h 30) | 45 % / 95 % (meta 98 %, DEC-192) | ~15 % / 3 % | 5.8; 2.5 GB | Semana en 95 %: solo revisiones de dinero y seguridad; nada nuevo grande; fichas de DEC-195 tras las 8:07 p.m. | PR 105 integrado; PR 106 y 107 en CI |
| 2026-12-04 | 12:49 p.m. | 11:34 a.m. (3 h 45) | 56 % / 97 % (sin tope semanal hoy, DEC-197) | ~25 % / 1 % | 2.0; 3.8 GB | Margen en la ventana: se termina IT-161 y la quinta tanda; nada nuevo grande antes de 12:50 | PR 106 y 107 integrados; PR 108 en Windows |
| 2026-12-04 | 5:49 p.m. | 12:56 p.m. (inicio) | 1 % / 98 % (Ortega restablece al 99, DEC-197) | por medir | 0.3; 4.4 GB | Sin agentes; relevo escrito, se espera el texto de Ortega | PR 105 a 109 integrados |
| 2026-12-04 | 5:50 p.m. | 1:04 p.m. (inicio, sesión nueva) | 1 % / 99 % | 98 % / 2 % (Ortega restablece al 99, DEC-197) | 0.5; 4 GB | Solo lo pequeño (DEC-200): IT-166, IT-169 y documentos; IT-167a e IT-168 en espera | Fichas en main |
| 2026-12-04 | 6:29 p.m. | 3:20 p.m. (2 h 30) | 71 % / 16 % (restablecimiento DEC-205; semana se renueva a las 7:59 p.m.) | por medir | 4.9; 5 GB | Más de 30 % libre: se mantiene lo abierto (IT-182, 183, 191, 192); sin más trabajo aprobado sin respuesta de Ortega | PR 110 a 113 y 115 a 118 integrados; PR 114 detenido (L62) |
| 2026-12-04 | 6:29 p.m. | 4:34 p.m. (control de cierre) | 59 % / 41 % | 87 % / 13 % (sin tope esta semana, DEC-187) | 2.6; 4 GB | Solo cerrar: integrar con verde, checkpoint y relevo; queda IT-200 en ciclo 2 | PR 120 a 123 integrados; PR 124 y 125 en CI; IT-201, 202, 200 y 203 por subir |
