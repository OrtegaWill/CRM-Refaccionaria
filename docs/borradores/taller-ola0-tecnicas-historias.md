# Taller (E2), ola 0: propuesta para T1, T3, T4, T6 y estado de las historias

IT-264, 2026-12-04. **Borrador.** T son las dudas técnicas de SPEC-TAL-001 §6.1; decide el coordinador. Nada se programa (DEC-182).

## 1. Dudas técnicas

| T | Qué hay hoy (comprobado) | Propuesta | Consecuencia y efecto en el plan |
|---|---|---|---|
| T1. `IIntegracionOpcional` | La especificación dice «moverla a `Core.Contratos` cuando la use el tercer módulo; aquí, copia propia». Ya hay **cuatro copias** (Ventas, Caja, Automotriz, Compras); comparadas sin comentarios ni espacios de nombres, son iguales | La condición ya se cumplió: **mover a `Core.Contratos` en una iteración propia de limpieza, antes de OC-06**; TAL usa esa. Si no hay hueco, OC-06 hace su copia, como dice el texto, y la limpieza queda en cola | La limpieza toca Core y cuatro módulos: no puede ir en paralelo con lo que los reserve. No es código de taller, pero requiere su plan aprobado (DEC-032). Cambiar «copia propia» pide nota en la especificación |
| T3. `aut` en el tipo de PC Taller | El tipo «taller» solo admite `tal` (`syn/0001`; `syn/0005` no lo cambió). DEC-128, punto 3, cubre clientes y catálogo. El modelo común F ya anota `ter`, `cat` y `aut` a Taller, y `tal` a Almacén y Caja | **Sí a `aut`**, en la migración única de OC-06 (`syn/0009` según el plan, si sigue libre), junto con `ter`, `cat` y `tal`. El permiso del usuario se sigue exigiendo | Sin `aut`, desde la PC de Taller no se busca refacción por vehículo. Al aceptarlo, registrar la decisión |
| T4. Serie de folios | `SeriesDeFolio.Catalogo` no usa la letra `S`. `SeCreaSola` solo cubre `inv.` | **Sí:** renglón `("tal.orden", 'S')` y ampliar `SeCreaSola` a `tal.orden`, con su prueba. Es un rótulo, no lógica de taller | Entra en la reserva de OC-06 (`Core.Dominio/SeriesDeFolio.cs`, ya listada) |
| T6. Retención de borradores | `tal_recepcion_borrador`: privilegio de borrar; `contenido` hasta 64 KB; no publica | **Aceptar la recomendación:** al guardar cualquier borrador, borrar los no tocados en 30 días. No choca con D7: el borrador no lleva archivos (se suben con la orden ya creada) | Si nadie guarda, nada se borra; lo borrado puede seguir en respaldos. Se prueba en OC-07 |

### Preguntas

| # | A quién | Pregunta | Recomendación |
|---|---|---|---|
| T1-1 | Coordinador | ¿Limpieza antes de OC-06 o copia propia? | Limpieza, si Core y los cuatro módulos están libres |
| T6-1 | Coordinador | Al guardar, ¿se purgan los borradores viejos de la sucursal o solo los del usuario? La especificación dice «cualquier otro» | De la sucursal (lectura literal) |
| T6-2 | Dueño del producto | ¿Confirma los 30 días, por tratarse de datos personales? | Sí, como parte de B7 |

## 2. Estado propuesto de las historias de E2

Hoy: `historias-taller.md` marca **todas** «pendiente»; `historias-usuario.md` dice pendientes «hasta que se apruebe su especificación». Por esa regla, las de especificación aprobada pasan a **aprobadas**. Aprobada no es lista para programar: la Definition of Ready pide además respuestas de negocio y dependencias, y DEC-182 detiene el módulo.

| Historias | Especificación | Estado propuesto | Nota para entrar a iteración |
|---|---|---|---|
| US-TAL-001, 002, 004, 022, 025, 026, 027, 031 | SPEC-TAL-001 (DEC-182) | Aprobadas | Detenidas por DEC-182 |
| US-TAL-003 | SPEC-TAL-001 | Aprobada | DoR §4: campos obligatorios sin respuesta del negocio |
| US-TAL-024 | SPEC-TAL-001 | Aprobada, condicionada | OC-21 espera la pregunta 6 del cliente; si no usa citas, no va en E2 |
| US-TAL-005, 007, 008, 017 | SPEC-TAL-002 | Aprobadas | DEC-182 |
| US-TAL-006, 009 | SPEC-TAL-002 | Aprobadas | DoR §4: vigencia del presupuesto y cobro de diagnóstico |
| US-TAL-010 a 016, 028, 029 | SPEC-TAL-003 | Aprobadas | US-TAL-016 y 028 con el texto de DEC-209 (D17, D13) |
| US-TAL-018 a 021, 030 | SPEC-TAL-004 | Aprobadas | DEC-182 |
| US-TAL-023 | SPEC-TAL-004 | Aprobada | DoR §4: garantías |
| US-VEN-011 | SPEC-VEN-003 | Aprobada; servidor integrado (OC-03) | Falta aceptación; no se marca terminada |
| US-VEN-012 | SPEC-VEN-003, SPEC-TAL-004 | Aprobada; contrato integrado (OC-05) | Su criterio completo (AC-VEN-10) se ve con el cierre del taller |
| US-POS-007 | SPEC-TAL-004, SPEC-POS-001 | Aprobada | Insignia en caja: OC-26 |
| US-TER-006 | SPEC-TER-001 (DEC-111; adelantada a E1, DEC-194) | Aprobada | Su avance se toma de `docs/estado.md` (no comprobado aquí) |
| US-CAT-006 | SPEC-CAT-001 (DEC-111, DEC-116) | Aprobada, no lista | Contrato de OC-33 aprobado (DEC-212, N-14); no se programa mientras siga DEC-182 |
| US-AUT-006 | SPEC-AUT-001, SPEC-TER-001 | Aprobada en el modelo, pendiente de validar | DP-08; pregunta 1 del cliente |
| US-FIS-006 | SPEC-FIS-001 (DEC-167: contra simulador) | Aprobada | PAC sin elegir (DP-15) |
| US-CRM-004, US-REP-005 | SPEC-TAL-005 (DEC-209, D18) | Aprobadas | OC-29 a OC-32; DEC-182 |

Son 31 de TAL y 9 generales: 40, igual que `roadmap.md`. US-CORE-013 ya está en V1.

### Cambio de texto propuesto (con la solicitud que registre estos estados)

- `historias-taller.md`, encabezado: «Estado de aprobación: **aprobadas** las historias de la entrega 2, con SPEC-TAL-001 a 004 (DEC-182) y las respuestas de DEC-209; la aprobación no autoriza programar (DEC-182). **Pendientes** las de V1 y posteriores».
- `historias-usuario.md`, encabezado: añadir las generales de la tabla de arriba como aprobadas con su especificación, con las notas «no lista» donde se indica.
- `definition-of-ready.md` §4: la fila «Todas» (aprobación del SRS y especificaciones) conviene revisarla; no se propone texto sin comprobar el estado del SRS.

| # | A quién | Pregunta |
|---|---|---|
| H-1 | Dueño del producto | La aprobación de historias, ¿se sigue de aprobar su especificación (regla escrita en `historias-usuario.md`) o la confirma aparte? Recomendación: se sigue, y se deja constancia en la solicitud |
| H-2 | Coordinador | `plan-taller-e2.md` y `historias-usuario.md`: ¿se marca aparte «integrada» para US-VEN-011 y 012? Recomendación: el avance vive en `docs/estado.md`, no en el backlog |
