# Propuesta: anticipar la siguiente ficha (MP-OIR)

Fecha: 2026-12-09. Autor: coordinador. Estado: **propuesta, en uso desde hoy** (no cambia especificaciones ni reglas duras; Ortega la ajusta).

## Problema
El 2026-12-09 dos programadores quedaron parados varios turnos tras entregar, porque la siguiente ficha no existía y el coordinador la escribió después. Causa: la ficha se preparaba al terminar, no antes.

## Regla propuesta
1. **Colchón de una ficha lista por programador.** Mientras un programador trabaja la ficha N, la ficha N+1 de su carril ya está escrita, subida a `main` y con archivos reservados que no chocan con nada abierto. Se escribe en cuanto la ficha N se lanza, no cuando termina.
2. **Carriles fijos** (un solo dueño por carril; evita choques de reserva): servidor INV/FIN/REP/SYN-CORE (programador-1) y pantallas (programador-2). Un tercer carril solo con RAM libre ≥ 4 GB y una ficha disjunta.
3. **Mientras un revisor revisa la rama N, el programador ya sigue con la N+1** (DEC-107: como máximo una sin revisar debajo de la que se programa; en cadena sobre la rama revisada).
4. **Cola de 3 niveles** en `docs/estado.md` (una línea cada una): *en curso*, *lista* (ficha escrita), *por escribir* (con su dependencia). Al lanzar una *lista*, se promueve una *por escribir*.
5. **Control cada 15 minutos** (tarea programada del coordinador): agentes activos y cabida (`uptime`, RAM), PR y CI, ramas listas para PR, programadores libres o por terminar. Si alguno está libre o a punto: lanzar la *lista*; si no hay *lista*, escribirla en ese mismo control.
6. **Fusionar solo con verde** (Linux y Windows, verificado con `gh pr view`); lanzar solo necesita ficha y reserva libre. Los PR de una cadena se abren de uno en uno (tope: 2 backends en CI).

## Cola anticipada hoy (por escribir → lista)
| Carril | En curso | Lista / siguiente | Dependencia |
|---|---|---|---|
| Servidor | IT-467 (FIN consultas para REP) | **IT-469** REP: reportes por pagar y antigüedad (encadenada a IT-467; rangos DN-R-02 pendientes de dato) | IT-467 fusionada |
| Servidor | — | T6 zona horaria por sucursal (CORE) | IT-464 y IT-463 fusionadas |
| Servidor | — | REP-002 §5.2 reportes de traspasos (INV) | IT-461 y IT-463 fusionadas |
| Pantallas | IT-468 (reportes de compras) | pantallas de por pagar y antigüedad | IT-469 |
| Pantallas | — | IN6/PI2 restante y pantallas CRM-002 | especificación y ficha por revisar |
| Coordinación | PR 306, 307 | documentar `core/0020` + DEC-254; regenerar paquete demo | 306/307 fusionados |
| Estimación | — | central web (cruce de V1-a) | decisión de Ortega |

## Qué NO cambia
Reglas duras, especificaciones aprobadas, clasificación simple/compleja, revisor acotado ni aprobación final de Ortega.
