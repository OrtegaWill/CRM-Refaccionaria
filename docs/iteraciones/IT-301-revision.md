# IT-301 — Revisión acotada de f0318c88 (2026-12-05)

**Veredicto: FALLA** (un punto, en C-5).

## Falla

- **C-5**, `refaccionarias-platform/docs/03-business-processes/procesos-taller.md` §6: «De las diez de `analisis-taller.md` §9, lo contestado está en DEC-169 y DEC-209; lo pendiente, en `docs/cuestionario-taller.md`» no sale de las decisiones citadas. DEC-169 decide C1 a C3 y DEC-209 acepta D4 a D22: ninguna registra respuesta a las diez preguntas al negocio. El cuestionario del cliente sigue sin respuestas (`taller-huecos-y-preguntas.md` §4; `plan-taller-e2.md` §1) y DEC-041 sigue PENDIENTE. La frase da a entender que parte de las diez ya se contestó y quita las que alteran el flujo. La redacción propuesta en el cotejo no basta como fuente. Se espera: las diez siguen sin respuesta del cliente (DEC-041); DEC-169 y DEC-209 contestan otras dudas, del dueño del producto (C1 a C3 y D4 a D22).

## Pasa

- C-1 a C-4, C-6, C-7, C-9, C-10 y C-12, y el resto de C-5 (regreso y seguimiento): coinciden con DEC-169, DEC-209 (D5, D6, D10, D12, D13, D15, D19), DEC-212 (N-14), el modelo común B de SPEC-TAL-001, SPEC-TAL-003 §6.1 y §6.3 y SPEC-TAL-004 §6.1. Sin regla, alcance ni dato nuevo.
- C-11: coincide con DEC-169, DEC-182 y DEC-209. «K1 a K12 integrados» se apoya en un borrador (`plan-taller-e2.md` §1); en el código solo se muestreó `IDocumentosPorOrigen`, `IAnticipos` y `ven/0009_anticipos.sql`.
- Reserva: los archivos del cambio son documentos del taller, casos de uso (solo UC-TAL-06, 09 y 12) y la ficha. No se tocaron matriz ni registro de decisiones.
- Estados de aprobación: sin cambios. DEC-182 sigue vigente.

## Observación (no bloquea)

- SPEC-TAL-001 §H: al reescribir el párrafo se quitó «las dudas del dueño del producto se resuelven antes de su iteración». DEC-182 conserva esa confirmación para las dudas distintas de C1 a C3; conviene dejarlo escrito.

No se compiló ni se corrieron pruebas (solo documentos).
