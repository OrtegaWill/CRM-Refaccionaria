# IT-156 — Revisión, ciclo 1 (revisor, Sonnet, por lectura, 2026-12-04)

**FALLA** H1: se puede cerrar mientras envía y, al recuperar con «no», se borra el diario sin aviso; no se comprueba que el diario se haya escrito; el corte no avisa de un movimiento pendiente. Devuelta al programador.

## Ciclo 2

Código de `74ccb32a` correcto; **FALLA solo por dos pruebas** débiles. Decide el coordinador: se ajustan las pruebas, sin tocar producto, y se cierra con la verificación en verde.

`70b3ddf3`: las dos pruebas ya fallan con su mutación; `npm run verificar` en verde. El coordinador da por **PASA** H1; fusionar exige la CI.
