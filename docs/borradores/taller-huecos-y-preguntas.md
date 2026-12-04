# Taller (E2): huecos de especificación y preguntas

**Contestada el 2026-12-04 (DEC-209):** aceptadas las recomendaciones de D4 a D22; asentadas con IT-217 (SC-025). El texto de abajo se conserva como se presentó. IT-206, 2026-12-04 (DEC-208). No autoriza programar: DEC-182 sigue vigente. No decide nada; lo que se acepte se registra en el registro de decisiones. Las preguntas al cliente salen de `docs/cuestionario-taller.md`; aquí no hay nombres, montos ni datos del cliente.

Fuentes contrastadas: `07-backlog/roadmap.md` (Etapa 6), `historias-taller.md`, `historias-usuario.md` («Entrega 2»), `01-discovery/alcance.md` §4, SPEC-TAL-001 a 004, `docs/borradores/plan-taller.md` y el código de la rama principal al 2026-12-04.

## 1. Contraste: las 41 historias de E2

Las 31 de TAL (US-TAL-001 a 031) están todas en alguna especificación y en el orden de construcción (SPEC-TAL-001 §H): 001 cubre 001–004, 022, 024–027 y 031; 002 cubre 005–009 y 017; 003 cubre 010–016, 028 y 029; 004 cubre 018–021, 023 y 030. Las diez generales:

| Historia | Especificación | Iteración | Situación hoy | Hueco |
|---|---|---|---|---|
| US-CORE-013 bandeja de avisos | SPEC-CORE-002 (rutas; «avisos en E2») | Ninguna | `core_aviso` no existe (`core/0005` lo dice) | **Sí, H1** |
| US-TER-006 cambio de propietario | SPEC-TER-001 (adelantada a E1, DEC-194) | E1 | Especificada en E1 | No |
| US-CAT-006 conceptos comerciales | SPEC-CAT-001 (DEC-116, punto 9: entra en E2) | Ninguna | El código rechaza el tipo «concepto» (`Conceptos.cs`: «llega en E2») | **Sí, H2** |
| US-AUT-006 unidades pesadas | SPEC-AUT-001 (sin placa ni serie) y SPEC-TER-001 (`medidaUso` kilómetros u horas) | E1 | Hecho en el modelo; «pendiente de validar con el cliente (DP-08)» | No; lo valida la pregunta 1 del cliente |
| US-VEN-011 anticipos | SPEC-VEN-003 | OC-03 | Integrada | No |
| US-VEN-012 documentos de otro origen | SPEC-VEN-003, SPEC-TAL-004 | OC-05 | Integrada | No |
| US-POS-007 cobrar el documento de una orden | SPEC-TAL-004, SPEC-POS-001 | OC-26 (insignia en caja) | La lista de pendientes de POS ya trae documentos de otro origen | No |
| US-FIS-006 facturar el documento de una orden | SPEC-FIS-001 («no necesita nada más») | — | Cubierta por E1 | No |
| US-CRM-004 seguimiento de presupuestos y recomendaciones | SPEC-CRM-001 (parte E2) | Ninguna | El puerto `IDocumentosPorSeguir` existe con VEN; TAL no lo implementa en ninguna especificación | **Sí, H3** |
| US-REP-005 indicadores del taller | SPEC-REP-001 (indicadores 1, 2, 10 y 12) | Ninguna | `IConsultasTaller` solo se nombra | **Sí, H4** |

## 2. Huecos y propuesta

- **H1. Bandeja de avisos.** El roadmap la pone en la parte (a) de E2 y US-CORE-013 la pide; SPEC-TAL-001 §F dice que en E2 no se construyen los avisos a una persona y que las alertas del tablero los sustituyen. US-TAL-016 («se avisa al jefe de taller») y FR-CRM-003 (segunda mitad, «E2 por bandeja») quedan colgando. Decide D17.
- **H2. Tipo «concepto».** Lo necesitan el cargo por diagnóstico (OC-11) y, si el cliente cobra materiales, la pregunta 17. Está especificado y bloqueado a propósito en el código; falta una iteración de CAT que lo habilite. Decide D20.
- **H3 y H4. Lo que el taller entrega a CRM y REP.** Borrador nuevo: `08-specifications/taller/SPEC-TAL-005-seguimiento-indicadores.md`, con OC-29 a OC-32 y sus preguntas P1 a P7. Decide D18.
- **H5. Tareas automáticas de CRM por eventos del taller.** SPEC-CRM-001 §2, punto 4 las prevé; SPEC-TAL-001 §F excluye reaccionar a eventos en E2. Decide D19.
- **H6. Piezas del cliente e insumos (FR-TAL-036).** El cuestionario las fecha en una «segunda parte de E2» que no existe en el roadmap ni en el orden de construcción. Decide D21.
- **H7. Recordatorio de próximo servicio.** `alcance.md` §4 lo pone en E2; `historias-taller.md` (US-TAL-044) y SPEC-CRM-001 lo ponen en V1. Decide D22.
- **H8. Para el coordinador, sin decisión de negocio.** Las historias de E2 siguen «pendientes» en `historias-taller.md` y `historias-usuario.md`, aunque sus especificaciones se aprobaron (DEC-182). Conviene marcarlas en el mismo cambio que registre las respuestas de esta hoja. Fuera de esta reserva.
- **Sin hueco nuevo:** permisos, roles, borradores que no viajan, modelo físico y teléfono (T5) van en la solicitud de cambio de IT-205; no se repiten aquí.

## 3. Lo que decide el dueño del producto

Mientras no haya respuesta rige la recomendación (DEC-182). Marque una casilla por renglón.

| # | Pregunta | Recomendación | Si se decide otra cosa | Antes de | Respuesta |
|---|---|---|---|---|---|
| D4 | ¿Se puede empezar sin la firma de ingreso? | Sí, con motivo registrado | Exigirla detiene las unidades que deja un chofer | OC-07 | ☒ Recomendación (DEC-209) |
| D5 | ¿Quién cancela una orden? | El jefe de taller; quien atiende, con autorización | Más rápido y con menos control | OC-16 | ☒ Recomendación (DEC-209) |
| D6 | Orden con anticipo que se cancela | Primero se devuelve el anticipo en caja | Queda dinero del cliente ligado a una orden muerta | OC-16 | ☒ Recomendación (DEC-209) |
| D7 | ¿Cuánto se guardan fotografías y firmas? | No borrar nada en E2; plazo con asesoría legal | Un plazo exige una tarea de borrado | Puesta en marcha | ☒ Recomendación (DEC-209) |
| D8 | Taller en teléfono, excepción al Design System (T5) | Sí, solo en recepción, hallazgos, trabajos, calidad y entrega | El mecánico necesita tableta o PC | OC-22 | ☒ Recomendación (DEC-209) |
| D9 | ¿El mecánico propone renglones del presupuesto o solo hallazgos? | Solo hallazgos | Alguien revisa lo propuesto | OC-09 | ☒ Recomendación (DEC-209) |
| D10 | Con una pieza faltante, ¿la orden se marca en espera aunque avance? | Sí: la marca avisa, no detiene | La falta solo se ve abriendo la orden | OC-11 | ☒ Recomendación (DEC-209) |
| D11 | El cliente cambia de opinión sobre algo autorizado | Se permite, con motivo, si no se entregó la pieza ni se empezó | Hay que cancelar la orden completa | OC-13 | ☒ Recomendación (DEC-209) |
| D12 | ¿Quién registra que una pieza volvió al almacén? | Almacenista y jefe de taller; no el mecánico | Puede subir existencia sin que nadie reciba | OC-12 | ☒ Recomendación (DEC-209) |
| D13 | ¿Una equivalente más barata pide otra autorización? (US-TAL-028 y SPEC-TAL-003 no coinciden) | No, si cuesta igual o menos | Se llama al cliente para cobrarle menos | OC-14 | ☒ Recomendación (DEC-209) |
| D14 | Clasificar una pieza como garantía, ¿pide autorización como cortesía y cargo interno? | Sí, las tres | Queda una puerta para no cobrar | OC-16 | ☒ Recomendación (DEC-209) |
| D15 | ¿Quién hace el cierre técnico? | Quien atiende, el jefe de taller y el gerente | Solo el jefe: más control, la unidad espera | OC-18 | ☒ Recomendación (DEC-209) |
| D16 | Cliente bloqueado para ventas con su unidad en el taller | Se desbloquea, se cierra y se vuelve a bloquear | Cobrar sin desbloquear es código nuevo en VEN | OC-18 | ☒ Recomendación (DEC-209) |
| D17 | Bandeja de avisos (H1): ¿E2 o V1? | **V1.** En E2 bastan las alertas del tablero, como dice SPEC-TAL-001 §F; una solicitud de cambio mueve US-CORE-013 y la segunda mitad de FR-CRM-003 a V1 y reescribe el criterio de US-TAL-016 («aparece en las alertas del tablero») | Hace falta especificar `core_aviso` y un contrato para publicar avisos (SPEC-CORE-002) y una iteración de CORE | Solicitud de cambio | ☒ Recomendación (DEC-209) |
| D18 | Aprobar SPEC-TAL-005 (H3, H4) con P1 a P7 y OC-29 a OC-32 | Sí, con sus recomendaciones | US-CRM-004 y US-REP-005 no tienen quién las construya y E2 no se acepta completa | OC-29 | ☒ Recomendación (DEC-209) |
| D19 | Tareas automáticas de CRM por eventos del taller (H5) | No en E2: la lista de seguimiento basta y la tarea se crea a mano (CP-CRM-51) | Hay que construir la reacción a eventos dentro del servidor, que E2 excluye | OC-31 | ☒ Recomendación (DEC-209) |
| D20 | Habilitar el tipo «concepto» de CAT (H2) | Sí, en una iteración propia de CAT (OC-33, compleja por vender sin inventario) antes de OC-11 | Sin concepto no hay cargo por diagnóstico ni renglón de materiales | OC-11 | ☒ Recomendación (DEC-209) |
| D21 | Piezas del cliente e insumos (FR-TAL-036, H6) | Fuera de E2: la pieza se anota en la mano de obra y los insumos van como concepto con precio; si el cliente pide control (pregunta 16), historia de V1 | Historia y especificación nuevas dentro de E2 | Pregunta 16 del cliente | ☒ Recomendación (DEC-209) |
| D22 | Recordatorio de próximo servicio (H7) | V1, como las historias y SPEC-CRM-001; se corrige `alcance.md` §4 en la solicitud de cambio de D17 | Historia y especificación nuevas dentro de E2 | Solicitud de cambio | ☒ Recomendación (DEC-209) |

D1 a D3 ya están contestadas (DEC-169).

## 4. Del cliente: las que más bloquean

Del cuestionario (sin respuestas). Solo la 6 detiene una iteración; las demás son datos o parámetros, pero cambiarlas tarde cuesta más.

| Orden | Pregunta | Por qué primero | Antes de |
|---|---|---|---|
| 1 | 7. ¿Paga siempre el dueño de la unidad? | Agregar «quién paga» después de los presupuestos cuesta más; también fija P1 de SPEC-TAL-005 | OC-09 |
| 2 | 11. ¿Cuántos días vale un presupuesto? | Sin el número no se presenta ningún presupuesto | Primera prueba |
| 3 | 6. ¿Citas u orden de llegada? | Detiene OC-21; si no las usa, no se construye en E2 | OC-21 |
| 4 | 8 y 9. Cómo autoriza y quién puede autorizar | Respaldo de lo autorizado | OC-11 |
| 5 | 15. ¿Se entrega alguna pieza antes de autorizar? | Toca una regla ya acordada | OC-12 |
| 6 | 18 y 19. Turno de la pieza que llega; un trabajo a la vez | Orden de consulta y una llave | OC-14, OC-15 |
| 7 | 14. ¿Mismo almacén que el mostrador? | De dónde se aparta y se descuenta | Puesta en marcha |
| 8 | 24 y 4. Piezas usadas; firma en pantalla o papel | Un dato en la entrega; pantallas de recepción | OC-19, OC-22 |
| 9 | 25. Garantías | Nacen sin plazo; no se inventa uno | Puesta en marcha |

## 5. Texto para aceptar

> Acepto las recomendaciones de D4 a D22 de `docs/borradores/taller-huecos-y-preguntas.md`, incluido el borrador SPEC-TAL-005, salvo: ______. Esto no autoriza programar el módulo `tal`: DEC-182 sigue vigente.
