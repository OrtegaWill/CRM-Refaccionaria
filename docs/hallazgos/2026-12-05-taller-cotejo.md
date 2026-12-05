# Taller (E2): cotejo de especificaciones contra D4 a D22, SC-026, BR-TAL y DEC-050/051

2026-12-05. Solo documentos. No aprueba nada, no edita el expediente y no autoriza programar (DEC-182 vigente).

**Revisado:** SPEC-TAL-001 a 005, BR-TAL-001 a 021, `permisos.md` §3.4, `casos-uso.md` (UC-TAL), `procesos-taller.md` §1 a §6, SC-025, SC-026, los borradores `taller-*`, `plan-taller*.md`, `cuestionario-taller.md` y el puerto `IDocumentosPorSeguir`. **Por muestreo:** requisitos, historias, criterios, arquitectura, catálogo de API. **No revisado:** diccionario y modelo físico a fondo, SPEC-VEN-003, SPEC-REP-001, el texto de SPEC-CRM-001 más allá de la parte de taller.

**Resultado:** DEC-050 y DEC-051 se respetan en las especificaciones (reserva al autorizar, salida al entregar, documento al cierre, cobro sin movimiento). D4 a D22 están en las SPEC-TAL. Lo que falla está sobre todo en documentos de alrededor, y hay cinco puntos que necesitan al dueño (§3).

`EXP/` = `refaccionarias-platform/docs/`.

## 1. Contradicciones y decisiones sin trasladar (corrigibles sin decidir negocio)

| # | Dónde | Hallazgo | Redacción propuesta |
|---|---|---|---|
| C-1 | `EXP/03-business-processes/procesos-taller.md` §2, diagrama y tabla; FR-TAL-011 | FR-TAL-011 solo permite las transiciones de ese diagrama. Faltan las filas 4, 7, 17, 20 y 21 del modelo común B (C1 a C3, DEC-169, y SPEC-TAL-004) | Agregar al diagrama: `Recibida --> Presupuestada: sin diagnóstico (DEC-169)`; `Rechazada --> Presupuestada: versión nueva`; `ListaParaEntrega --> Terminada: documento cancelado antes de entregar`; `EnEsperaRefaccion --> Cancelada` y `EnProceso --> Cancelada: sin actividad de trabajo iniciada`. Y bajo la tabla: «La tabla completa y sus condiciones es la del modelo común B de SPEC-TAL-001, que manda» |
| C-2 | Mismo, tabla de transiciones | D15: calidad a Terminada dice «Jefe de taller» y Rechazada a Terminada, «Asesor». D5: cancelar dice «Asesor con autorización» | Cierre (las dos filas): «Asesor, jefe de taller o gerente». Cancelar: «Jefe de taller; asesor, con autorización» |
| C-3 | Mismo, §2 (D10) | «Autorizada → En espera: falta una refacción para iniciar»; «En proceso → En espera: Sistema o asesor» (no hay acción manual: SPEC-TAL-003 §6.1, punto 2) | «Sistema: alguna línea autorizada con faltante por surtir, aunque se pueda avanzar en lo demás; la marca avisa y no detiene (DEC-209, D10)» |
| C-4 | Mismo, §3 | «Cierre técnico: reservas no surtidas liberadas». SPEC-TAL-004 §6.1, punto 5: el cierre no libera ninguna. «Técnico devuelve sobrante» omite quién registra (D12) | Cierre: «Se exige que no haya reservas vivas; el cierre no libera ninguna». Devolución: «El técnico devuelve; almacenista o jefe de taller registra la entrada (DEC-209, D12)» |
| C-5 | Mismo, §2 (final), §5 y §6 | Regreso «de garantía o normal, ligada» (en E2 es orden `cliente`, sin liga); seguimiento «→ actividad en CRM» (D19); «las diez preguntas siguen abiertas» sin mencionar DEC-169 ni DEC-209 | «Un regreso es una orden nueva; en E2, de tipo cliente (garantía ligada: V1)». «→ lista de seguimiento en CRM; la tarea se crea a mano (DEC-209, D19)». «Lo contestado está en DEC-169 y DEC-209; lo pendiente, en `docs/cuestionario-taller.md`» |
| C-6 | UC-TAL-12, paso 4 (D6) | «Si hubo anticipo, se devuelve o se aplica» contradice D6 | «Si hay anticipo con saldo, primero se devuelve en caja; hasta entonces la orden no se cancela (DEC-209, D6)». Al paso 1: «el jefe de taller cancela; quien atiende, con autorización (D5)» |
| C-7 | UC-TAL-09, actores (D15) | «jefe de taller o asesor» | «jefe de taller, asesor o gerente» |
| C-8 | FR-TAL-014, US-TAL-026, AC-TAL-19 (D5) | Piden siempre «motivo y autorización»; el jefe cancela directo | «con motivo; quien no puede cancelar por sí mismo, además, con autorización» |
| C-9 | UC-TAL-06 FA3 | «se devuelve la original si ya salió». SPEC-TAL-003 §6.3: lo entregado se devuelve antes o se queda y se cobra | «se sustituye lo pendiente; lo ya entregado se devuelve antes o se queda y se cobra» |
| C-10 | SPEC-TAL-001, modelo común B (filas 4, 7, 20, 21 y la viñeta «Pendiente de Cn») y §H | Siguen «Pendiente de C1/C2/C3», ya resueltas (DEC-169) | Sustituir por «(C1, C2 o C3, resuelta, DEC-169)» y borrar la viñeta |
| C-11 | SPEC-TAL-001 §F y §H; SPEC-TAL-004 §6.1 (entrada) | «Declarado, sin implementación», «No existe»; «solo la de OC-03 ya lo está [aprobada]». Según `plan-taller-e2.md` §1, K1 a K12 ya están en el código y las cinco especificaciones están aprobadas | Nota al inicio de §F: «Estado al 2026-12-04: K1 a K12 integrados (`plan-taller-e2.md` §1); la columna "Qué falta" es la de la fecha de revisión». En §H: «las especificaciones están aprobadas; la condición pendiente es DEC-182» |
| C-12 | `plan-taller-e2.md` §1; `taller-ola0-tecnicas-historias.md`, fila US-CAT-006 | OC-33 «contrato en borrador, sin aprobar»; lo aprobó DEC-212 (N-14) | «Contrato aprobado (DEC-212, N-14); no se programa mientras siga DEC-182» |
| C-13 | `historias-taller.md` (encabezado) e `historias-usuario.md` | Siguen «pendientes» (H8, anotado y sin aplicar) | El texto ya propuesto en `taller-ola0-tecnicas-historias.md` §2; depende de P-6 |
| C-14 | SPEC-TAL-005 §5.1 y §5.2 (indicador 10) | «Complementarios pendientes»: `complementario_pendiente` se enciende desde el borrador, que no tiene envío, importe presentado ni antigüedad | «complementarios **enviados** y sin respuesta» |
| C-15 | SPEC-TAL-005 §5.2, indicador 12 | P6 evita contar dos veces `terminada`, pero un nuevo cierre también repite `lista_entrega` | «una orden cuenta una sola vez, por su primera llegada a `lista_entrega`». Nota: P7 usa la fecha prometida vigente al llegar; con esto, la de la primera llegada |
| C-16 | SPEC-TAL-005 §5.1 e historia de PA-2 | Varias líneas rechazadas pueden citar el mismo hallazgo: «Total de la línea rechazada» queda ambiguo y «dos líneas → dos recomendaciones» no siempre se cumple (SPEC-TAL-002, «Efecto», paso 5) | Importe: «suma de las líneas rechazadas de la última versión que citan el hallazgo; 0.00 si ninguna». PA-2: «dos líneas sin hallazgo común» |
| C-17 | SPEC-TAL-005 §5.1 contra `DocumentosPorSeguir.cs` | Lista presupuestos `rechazada`, pero las vistas del puerto son solo `Abiertos`, `PorVencer` y `Vencidos`: no se dice en cuál salen (US-CRM-004 habla de lo no autorizado) | Decide el coordinador. Recomendación: «los rechazados no se listan como abiertos; se cuentan en `Perdidos` y se siguen por sus recomendaciones» y quitar la frase «en `rechazada`, la última versión» y el estado `rechazada`. Si el negocio quiere verlos en lista, pasa al dueño |

### Reglas BR-TAL que quedaron cortas frente a lo aprobado

Todas son redacciones para una solicitud de cambio; las confirma el dueño (P-5).

| Regla | Choque | Redacción propuesta |
|---|---|---|
| BR-TAL-011 | Exige calidad aprobada; la fila 15 y SPEC-TAL-004 §6.1 cierran una orden rechazada sin calidad | Agregar: «Una orden rechazada, sin trabajo ejecutado, se cierra sin control de calidad» |
| BR-TAL-012 | «Cada línea a cobrar pasa una sola vez»; el cobro complementario y el nuevo cierre tras cancelar ponen la misma línea en otro documento | «Cada **cantidad** a cobrar de una línea está en un solo documento vigente» |
| BR-TAL-013 | No contempla la orden sin nada que cobrar (`sin_cobro`) | Agregar: «o cuando el cierre no generó documento porque no hay nada que cobrar» |
| BR-TAL-015 | La reclamación «abre una orden de tipo garantía»; en E2 la API rechaza ese tipo | Agregar: «(reclamación y orden ligada: V1; en E2, orden de tipo cliente)» |

## 2. Huecos de las especificaciones que las decisiones no cierran

| # | Hueco | Detalle |
|---|---|---|
| H-1 | D6 no queda blindada | SPEC-TAL-004 §6.1, punto 7: no se valida que la caja reciba un anticipo de una orden ya cancelada o cerrada (VEN no conoce la orden). SPEC-TAL-001 §6.1 solo revisa el saldo al cancelar. La pantalla de caja de T6 busca la orden por folio y podría filtrar. Redacción: «La búsqueda de órdenes para anticipo ofrece solo órdenes abiertas; la carrera restante se resuelve devolviendo el anticipo en caja». Coordinador; el filtro es de pantalla y no impide una llamada directa |
| H-2 | Cortesía o garantía sin cobro en mano de obra | SPEC-TAL-004 §10 habla de «presupuesto en cero autorizado, con la pieza clasificada garantía», pero una refacción no admite precio capturado (SPEC-TAL-002 §6.1) y la mano de obra libre exige precio mayor que cero. §3 manda poner la cortesía de mano de obra «en el presupuesto». No queda escrito cómo: descuento total, precio mínimo u otro. Ver P-2 |
| H-3 | D13 y «cuesta» | SPEC-TAL-003 §6.1, punto 6, compara el precio unitario aplicado y además niega la herencia si VEN pide autorización de margen o descuento. Con precios sin impuesto y tasa distinta, un unitario igual puede cobrar más. Ver P-1 |
| H-4 | D8 y la firma de autorización | La excepción de teléfono cubre recepción, hallazgos, trabajos, calidad y entrega. La pantalla «Autorización del cliente» (SPEC-TAL-002 §6.1, punto 7) pide firma en pantalla completa y no dice si va en teléfono. Ver P-4 |
| H-5 | D11, «no se haya entregado la pieza» | SPEC-TAL-002 exige consumo **neto** cero: entregada y devuelta sí se puede rechazar. Es coherente con su prueba 9 y no pide dueño salvo que quiera otra cosa. Precisar N12: «mientras no quede pieza entregada sin devolver ni actividad iniciada» |
| H-6 | D16 y quién desbloquea | `permisos.md` no nombra un permiso de bloqueo de clientes (búsqueda de «bloque» sin resultado). Coordinador: citar en SPEC-TAL-004 N9 qué permiso de TER lo hace, según SPEC-TER-001 |
| H-7 | FR-TAL-033, actores | Nombra técnico y almacén; D12 incluye al jefe de taller como quien registra. Agregar ACT-11 |

## 3. Preguntas que necesitan al dueño del producto

Nuevas o sin respuesta registrada. Las recomendaciones son propuestas; nada rige hasta que él decida.

| # | Pregunta | Recomendación | Antes de |
|---|---|---|---|
| P-1 | Una equivalente «que cuesta igual o menos»: ¿se compara lo que paga el cliente, con impuestos? ¿Si el sistema pide autorización interna de margen o descuento, se llama de nuevo al cliente, como dice hoy la especificación? | Comparar el importe con impuestos de la cantidad sustituida; mantener que con excepción interna no hereda | OC-14 |
| P-2 | Trabajo que no se va a cobrar desde el presupuesto (cortesía de mano de obra, retrabajo por garantía en otra orden): ¿se permite renglón en cero, y quién lo autoriza? | Descuento hasta el total sobre el renglón de lista, con las autorizaciones de precio mínimo y descuento ya definidas; sin permiso nuevo. Falta comprobar que VEN admita 100 % | OC-09 |
| P-3 | Ver H-1: ¿basta el filtro en pantalla para que no entren anticipos a órdenes canceladas o cerradas? | Sí en E2 | OC-26 |
| P-4 | ¿La firma de autorización del presupuesto se puede tomar en teléfono? | Sí, solo la vista de autorización para firmar; el editor sigue en consulta. Amplía D8 | OC-23 |
| P-5 | ¿Se ajustan BR-TAL-011, 012, 013 y 015 como en §1? Varias BR-TAL (002, 004, 011, 013, 015, 017 a 021) siguen marcadas PROPUESTO aunque sus especificaciones están aprobadas: ¿pasan a confirmadas? | Ajustar las cuatro y confirmar las que la especificación aprobada ya aplica, salvo 016 (V1) | OC-06 |
| P-6 | (H-1 de ola 0) ¿La aprobación de historias se sigue de aprobar su especificación? | Sí, dejando constancia en la solicitud | Solicitud de cambio |
| P-7 | (T6-2) ¿Confirma 30 días para borrar borradores de recepción, que llevan datos personales? | Sí | OC-07 |
| P-8 | (B7-1, con asesoría legal) El expediente muestra órdenes de propietarios anteriores con el cliente: ¿se ve ese nombre? | Ocultarlo hasta tener la opinión legal | OC-20 |
| P-9 | (B7-2 y B7-3, asesoría legal) Aviso de privacidad o consentimiento y plazo de conservación (D7) | Sin recomendación de plazo: no se inventa | Puesta en marcha |
| P-10 | Levantar DEC-182 para programar `tal` (B1). No se pide aquí; solo se registra que es lo que detiene OC-06 | Sin recomendación | OC-06 |

**Del cliente** (cuestionario, sin respuestas; no son del dueño del producto): antes de OC-09 la 7 (quién paga); antes de la primera prueba la 11 (vigencia); la 6 (citas) detiene OC-21; el resto, con la fecha de la tabla final de `docs/cuestionario-taller.md`.

## 4. Orden sugerido

1. Una solicitud de cambio documental con C-1 a C-12 y C-14 a C-16, y H-7.
2. El dueño contesta P-1, P-2, P-4 y P-5 antes de que se levante DEC-182; con P-6 se aplica C-13.
3. El coordinador resuelve C-17, H-1 y H-6.
