# IT-157 — Revisión, ciclo 1 (revisor, Sonnet, por lectura, 2026-12-04)

**FALLA** por tres pruebas de `ConfirmacionSimultaneaDeVentaPruebas.cs` que cuentan eventos; reserva ampliada. El candado pasa (residual menor: cancelación durante `GET_LOCK` o error al soltarlo). El alta sin sesión queda sin evento: pregunta 35.
