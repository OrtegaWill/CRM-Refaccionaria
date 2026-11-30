# IT-nnn — [Título corto]

- Estado: Por hacer | En curso | En revisión | En aprobación | Aceptado | Rechazado
- Programador asignado: programador-1 | programador-2 (uno solo)
- Rama / worktree: `iter/IT-nnn-nombre-corto`
- Agentes: programador → revisor → aprobador

## Entrada
- Especificación: SPEC-… en estado Aprobada (fecha de aprobación)
- Historias: US-…
- Definition of Ready verificada por: … el …
- Datos del negocio pendientes de los que depende (DP-…): ninguno | …

## Objetivo
[Una frase: qué queda funcionando al terminar.]

## Alcance (sí / no)
- Sí: …
- No: …

## Reglas y criterios que aplica
- BR-…
- AC-… / CP-…

## Dependencias revisadas
| Contrato o especificación | Estado |
|---|---|

## Plan técnico
| # | Tarea | Historia | Archivos a crear | Archivos a modificar | Migraciones | Pruebas |
|---|---|---|---|---|---|---|

Orden de implementación: …
Riesgos: …

## Archivos reservados (exclusivos de esta iteración)
Todo archivo que esta iteración crea o modifica. Mientras la iteración
esté abierta, solo su programador los toca. Se puede reservar una
carpeta completa.

- …

Comprobación del coordinador antes de lanzar:
- [ ] Ningún archivo de esta lista está reservado por otra iteración abierta (`docs/estado.md`).
- [ ] La otra iteración abierta no crea ni cambia un contrato que esta consume.
- [ ] Reserva registrada en `docs/estado.md`.

Ampliaciones de la reserva durante la iteración (archivo, fecha, quién la autorizó): …

## Aprobación del plan
| Responsable técnico | Fecha | Decisión |
|---|---|---|

## Datos necesarios
- [ ] … (si falta, bloquear y avisar al coordinador, no inventar)

## Reporte del programador
- Qué cambió, cómo se comprueba, qué quedó pendiente.
- Archivos tocados (deben estar todos en la reserva): …
- Archivos fuera de la reserva que hicieron falta y no se tocaron: …

## Reporte del revisor
- Aprobado / Rechazado — comprobaciones corridas, fallos exactos.
- ¿El cambio toca solo archivos reservados?: sí / no (lista).

## Reporte del aprobador
- Aceptado / No aceptado — guion de demo en 5 min, trazabilidad, pendientes registrados.
- Desviaciones respecto de la especificación: ninguna | SC-…
- Documentos actualizados: …

## Cierre
- [ ] Rama integrada a la principal.
- [ ] Reservas liberadas en `docs/estado.md`.
