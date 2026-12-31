# Noche del 30 al 31-dic: fichas del frente opencode (IT-1430 a IT-1439)

Pedido de Ortega (2026-12-30): diez fichas por frente para trabajar toda la noche, con el objetivo de que el instalador de la demostración del **lunes 4-ene ~08:00 CDMX** salga con las puertas en verde y buena calidad (corte: fusionado con CI completa antes del domingo 3-ene 20:00; congelamiento del instalador y la demostración el sábado 2-ene).

**Dominio de este frente:** solo fichas SIMPLES (Haiku): textos, documentación, manual de usuario, limpieza de documentos, comprobadores y lecturas. Sin lógica de negocio, sin dinero, sin migraciones, sin `instalador/**` ni flujos de la CI, sin nada fiscal nuevo (DEC-353 a DEC-360 son de otro planificador). Ninguna cambia el comportamiento del producto: todas son documentos o una herramienta de lectura.

**Foco elegido:** las pasadas a «usted» (IT-1281 a IT-1289, IT-1352, IT-1370) cambiaron los textos de pantalla y dejaron fuera, a propósito, las guías que los citan. Medido el 2026-12-30 sobre `origin/main` `19fc65c50`: 101 de 1617 citas del manual y 57 de 224 citas de las dos guías de prueba no coinciden con la pantalla. Ortega prueba el lunes con esas guías.

## Orden de lanzamiento (un solo agente OpenCode, en serie)

| Orden | Ficha | Título | Tipo | Depende de | Lanzable |
|---|---|---|---|---|---|
| 1 | IT-1430 | Comprobador de citas «…» contra las pantallas (guion nuevo + prueba) | simple | — | **ya** |
| 2 | IT-1431 | `docs/guia-de-prueba.md`: citas al día | simple | IT-1430 entregada (PR abierto basta) | tras 1 |
| 3 | IT-1433 | Manual, grupo A (catálogo, búsqueda por vehículo, cotizaciones, mostrador, caja, primeros pasos) | simple | IT-1430 entregada | tras 1 |
| 4 | IT-1434 | Manual, grupo B (compras, por pagar, existencias, seguimiento, configuración, reportes, administración, crédito) | simple | IT-1430 entregada | tras 1 |
| 5 | IT-1432 | `docs/guia-prueba-pos.md`: citas al día | simple | IT-1430 entregada | tras 1 |
| 6 | IT-1437 | Índice del manual: enlaces a los 18 capítulos publicados | simple | — | **ya** |
| 7 | IT-1436 | Índice de `docs/`: 20 documentos sin lugar en el mapa de vigencia | simple | — | **ya** |
| 8 | IT-1438 | Borrador de notas de la versión del paquete del 4-ene | simple | — | **ya** |
| 9 | IT-1435 | Manual, grupo C (clientes, conteos, saldos a favor, taller, traspasos) | simple | IT-1430 entregada y PR 1286 (IT-1370k) en `main`; si a las 06:00 sigue abierto, solo taller y traspasos | tras 1 y 1286 |
| 10 | IT-1439 | Verificación documental al congelamiento (acta + notas al commit congelado) | simple | congelamiento del sábado 2-ene, IT-1438 fusionada, IT-1430 en `main` | sábado |

Si hay más de un agente OpenCode, las fichas 1, 6, 7 y 8 pueden ir a la vez (reservas disjuntas); 2 a 5 y 9 después de que exista la rama de IT-1430.

## Reservas (todas disjuntas entre sí y con los 46 PR abiertos al 2026-12-30)

| Ficha | Archivos |
|---|---|
| IT-1430 | `docs/herramientas/citas-contra-pantallas.py`, `docs/herramientas/pruebas/probar-citas-contra-pantallas.sh` (nuevos) |
| IT-1431 | `docs/guia-de-prueba.md` |
| IT-1432 | `docs/guia-prueba-pos.md` |
| IT-1433 | 11 archivos del manual (lista en la ficha) |
| IT-1434 | 17 archivos del manual (lista en la ficha) |
| IT-1435 | 14 archivos del manual (lista en la ficha; 3 tras PR 1286) |
| IT-1436 | `docs/README.md` (§2 y la fila de lecciones) |
| IT-1437 | `refaccionarias-platform/docs/manual-usuario/README.md` |
| IT-1438 | `docs/notas-de-version-demo-2027-01-04.md` (nuevo) |
| IT-1439 | `docs/aceptacion/VERIFICACION-documentos-demo-2027-01-02.md` (nuevo) y las notas de IT-1438 (tras fusionarla) |

Cada ficha reserva además su propio `docs/iteraciones/IT-143n.md` (solo «Reporte del programador»).

**Antes de lanzar, el coordinador** cruza estas reservas con las de los índices `NOCHE-*.md` de los otros tres frentes (se escribieron a la vez y no se pudieron ver): si otro frente reserva `docs/guia-de-prueba.md`, `docs/guia-prueba-pos.md`, `docs/README.md` o un archivo del manual, gana la ficha que se lance primero y la otra espera (exclusividad).

## Reglas comunes
- Un PR por ficha, en borrador, un solo push; la rama se une con `main` una sola vez, justo antes del push (IT-1343).
- Nada de `prettier --write` sobre el manual ni las guías; los `.txt` de `imagenes/` no se editan.
- Regla de las citas (IT-1350): solo se cambia una cita si el texto nuevo **existe** en el código y la cita ya no coincide; lo dudoso se reporta, no se decide.
- Repositorio público: sin datos reales, nombres de cliente, IP, montos ni rutas con usuario.
- En Windows, `python` si no hay `python3`.
- Ninguna afecta el congelamiento: son documentos y una herramienta que no corre en la CI.
