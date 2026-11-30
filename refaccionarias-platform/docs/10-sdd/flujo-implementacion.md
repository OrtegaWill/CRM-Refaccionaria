# Flujo de implementación

Fase 5 — 2026-11-29 — Estado: PROPUESTO

Los doce pasos de D-15 §5.3, con responsable, entrada, salida y condición para avanzar.

```mermaid
flowchart TD
    P1[1 Seleccionar especificación aprobada] --> P2[2 Revisar requisitos]
    P2 --> P3[3 Revisar dependencias]
    P3 --> P4[4 Elaborar plan técnico]
    P4 --> P5{5 ¿Plan aprobado?}
    P5 -- No --> P4
    P5 -- Sí --> P6[6 Implementar]
    P6 --> P7[7 Ejecutar pruebas]
    P7 --> P8{8 ¿Criterios de aceptación cumplidos?}
    P8 -- No --> P6
    P8 -- Sí --> P9[9 Revisar seguridad]
    P9 --> P10[10 Revisar calidad]
    P10 -- Fallos --> P6
    P10 --> P11[11 Actualizar documentación]
    P11 --> P12{12 ¿Funcionalidad aprobada?}
    P12 -- No --> P6
    P12 -- Sí --> F[Terminada]
    P2 -. duda de negocio .-> CC[Control de cambios]
    P6 -. la especificación no alcanza .-> CC
    CC -.-> P1
```

## Pasos

| # | Paso | Responsable | Entrada | Qué se hace | Salida | Avanza si |
|---|---|---|---|---|---|---|
| 1 | Seleccionar especificación aprobada | Coordinador | Roadmap; especificaciones en estado Aprobada | Elige la siguiente según el orden de dependencias y las prioridades; elige las historias que entran | Especificación e historias de la iteración | La especificación está Aprobada |
| 2 | Revisar requisitos | Coordinador | Especificación; requisitos, reglas, casos de uso y criterios que cita | Lee todo lo citado; busca ambigüedades, valores faltantes y contradicciones | Lista de dudas, o ninguna | Se cumple la Definition of Ready. Una duda de negocio detiene la historia afectada y va a control de cambios |
| 3 | Revisar dependencias | Coordinador | Sección "Depende de"; matriz de dependencias; estado de las otras especificaciones | Comprueba que los contratos de otros módulos que se usarán existen y están implementados o entran antes en la misma iteración | Dependencias confirmadas | Ninguna dependencia obligatoria está pendiente |
| 4 | Elaborar plan técnico | Coordinador | Sección de plan técnico de la especificación; estado real del código | Concreta archivos a crear y modificar, migraciones, orden y tareas; estima; identifica riesgos | Ficha de iteración con tareas, programador asignado y archivos reservados | El plan no cambia contratos, reglas ni alcance, y sus archivos reservados no coinciden con los de otra iteración abierta |
| 5 | Aprobar el plan | Responsable técnico (humano) | Ficha de iteración | Revisa que respete la arquitectura, los ADR y las fronteras de módulo | Plan aprobado | Aprobación registrada en la ficha |
| 6 | Implementar | Programador asignado (1 o 2) | Tareas y archivos reservados de su iteración | Por cada tarea: escribe primero la prueba del criterio o la regla; implementa; mantiene las plantillas transversales (aislamiento, permiso, idempotencia, bitácora, evento) | Código y pruebas | Las pruebas de la tarea pasan en su equipo y el cambio solo toca archivos reservados |
| 7 | Ejecutar pruebas | Integración continua | Cambio propuesto | Unitarias, de arquitectura, de integración, de contrato, de aceptación, de migración, análisis estático y de secretos | Resultado | Todo en verde |
| 8 | Validar criterios de aceptación | Revisor | Criterios de las historias; resultado de las pruebas | Comprueba que cada criterio tiene una prueba que realmente lo verifica y que pasa; prueba a mano lo que es de interfaz | Lista de criterios cumplidos o fallos | Todos los criterios cumplidos |
| 9 | Revisar seguridad | Revisor | Sección de seguridad de la especificación; `pruebas-seguridad.md` | Permisos declarados, aislamiento, autorizaciones por tercero, datos sensibles en respuestas y registros, entradas no confiables | Lista de fallos o ninguna | Sin fallos |
| 10 | Revisar calidad | Revisor | Definition of Done; reglas duras heredadas | Recorre la lista completa; devuelve los fallos exactos; no corrige | Lista de verificación | Sin fallos. Con fallos, regresa al paso 6 |
| 11 | Actualizar documentación | Programador y aprobador | Lo construido | Actualiza la especificación si hubo desviaciones aprobadas; descripción de la API; ficha del módulo; diccionario de datos si cambió el esquema; matriz de trazabilidad; guía de usuario cuando aplique | Documentos al día | La especificación describe lo que existe |
| 12 | Aprobar funcionalidad | Aprobador; después el dueño del producto | Reporte de la iteración | Verifica trazabilidad completa y que no quedan pendientes; presenta al dueño del producto | Especificación en estado Implementada (total o parcial) | Aprobación registrada |

## Reglas del flujo

1. **Regreso al análisis.** Si en los pasos 2 o 6 la especificación resulta insuficiente o equivocada, no se improvisa: se abre una solicitud de cambio (`control-cambios.md`). La historia afectada se detiene; las demás siguen.
2. **Tamaño de la iteración.** Las historias que el equipo pueda terminar con todos los pasos, no solo con el 6.
3. **Sin trabajo a medias entre iteraciones.** Una historia que no llega al paso 12 vuelve completa al backlog.
4. **Cambios de esquema.** Van en la misma iteración que el código que los usa, como migraciones; nunca por adelantado ni a mano.
5. **Contratos entre módulos.** Cambiar un contrato usado por otro módulo requiere la revisión de la especificación del otro módulo en el paso 3.
6. **Primera iteración de un módulo.** Incluye su declaración de módulo (permisos, parámetros, dependencias, eventos), su primera migración con las columnas comunes y su prueba de arquitectura.
7. **Evidencia.** La ficha y el reporte de iteración quedan en `docs/iteraciones/` con la plantilla existente [D-12], ampliada según `plantillas.md` §3.
8. **Dos programadores, nunca en lo mismo.** Puede haber dos iteraciones abiertas a la vez, una por programador, solo si sus archivos reservados son disjuntos y ninguna consume un contrato que la otra crea o cambia. Los dos programadores nunca trabajan en la misma tarea ni en los mismos archivos al mismo tiempo; quien necesita un archivo no reservado se detiene y avisa al coordinador. Las ramas se integran de una en una. Detalle en `metodologia-sdd.md` §4.

## Qué pasa después del paso 12

La funcionalidad queda terminada, no liberada. La liberación ocurre por entrega, con `checklist-liberacion.md`, y la aceptación la firma el cliente de validación.
