# IT-252 — Revisión acotada (ciclo 1 de 2)

**Veredicto: PASA** sobre los 4 commits propios (d40c33bc, ea026bca, b937bcac, f05d4b1c), por lectura. Condición para integrar: punto 1. Sin compilar ni ejecutar (por encargo).

## Pendiente antes de integrar

1. **Reserva:** durante la revisión llegó 509a45cf, que toca `refaccionarias-platform/src/backend/Modulos/Ventas/LEEME.md`, fuera de la ficha (`docs/iteraciones/IT-252.md:12-14`). Por L63 el coordinador la amplía; sin esa ampliación, el HEAD es FALLA por exclusividad. El texto (4 líneas) es correcto. El reporte de la ficha aún dice que la nota falta y que nada se editó fuera de la reserva.
2. **CI:** no hay evidencia propia ni de CI (sin push). Las corridas (45/45, 47/47, Arquitectura 349/349) las declara el programador. Falta CI verde en Linux y Windows.
3. La rama está 34 commits detrás de `origin/main`; la mezcla simulada no da conflictos (común: SPEC-CORE-002). Actualizar antes de integrar.

## Comprobado por lectura

- Reserva de los 4 commits: dentro.
- Rutas marcadas: 9, iguales a las «Sí» de VEN de la lista aprobada; `/reglas-descuento` y `/{id}` sin marca. Literal propio en `LecturaHistoricaVentasPruebas.cs`.
- Canal paso 5: solo `GET` con marca salta la comprobación del módulo; los demás pasos no cambian.
- Arranque: rechaza la marca fuera de solo `GET` y en CORE y SYN; `StartAsync` usa `VerificarRutas`.
- Pruebas del plan §4 (1 a 5): presentes; permiso, otra sucursal, otra empresa, 16 rutas negadas, AUT/REP/CORE/SYN sin marca.
- Enmiendas de SPEC-CORE-002 y `permisos.md`: conformes al §2 del plan. La nota «Pendiente de construir» queda para C2-d.
- Sin secretos ni datos reales.

## Mutaciones

No ejecutadas por el revisor. El programador declara muertas las 7 de C2-a (la 8 es de C2-b); por lectura, cada una tiene una aserción que la detecta. La 5 solo se repitió sobre `Anticipos.ListarAsync`.

## Menores

- `PlataformaSinExtensionesPruebas.cs:128`: `NotEqual` del código es débil; no exige 200.
- `ModulosApagados.cs:37`: omite todo `GET` marcado de cualquier módulo; hasta C2-b/c/d ninguna prueba exige cero marcas en POS, FIN, CRM, INV, COM, FIS, TER y CAT.

Limpieza: sin procesos ni contenedores propios.
