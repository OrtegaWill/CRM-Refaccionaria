# Noche del 30 al 31-dic-2026 — fichas del frente `duet` (IT-1400 a IT-1409)

Objetivo: que el instalador de demostración del lunes 4-ene (~08:00 CDMX) salga con las pantallas en verde y en buen estado. Corte: fusionado con la CI completa antes del domingo 3-ene a las 20:00; congelamiento del instalador y de la demo el sábado 2-ene. Dominio: pantallas Angular, herramientas de recorrido, accesibilidad, «usted», manual de usuario y sus capturas (datos inventados, DEC-345). Sin servidor, sin migraciones, sin nada fiscal nuevo.

Todas comprobadas el 2026-12-30 sobre `main` `79f97a9f0`: numeración libre en `main` y en los PR abiertos; ningún PR abierto toca sus archivos reservados; disjuntas entre sí salvo las cadenas que se indican.

## Orden de lanzamiento

| Orden | Ficha | Tipo | Modelo | Depende de | Lanzable |
|---|---|---|---|---|---|
| 1 | IT-1400 El recorrido `todos` vuelve a verde: Compras espera «reintente» y el aviso dice «consulte» | simple | Haiku | — | **ya** (primera de la noche) |
| 2 | IT-1401 La guarda de accesibilidad también revisa las plantillas `.html` | simple | Haiku | — | **ya** |
| 3 | IT-1402 Guiones de Ortega al día: primera entrega y prueba a fondo del rediseño | simple | Haiku | — | **ya** |
| 4 | IT-1403 Guion de la demostración de Taller (E2) al día | simple | Sonnet | — | **ya** |
| 5 | IT-1408 Volver a tomar las 9 capturas del manual que muestran textos en «tú» | simple | Haiku | turno de corrida tras IT-1400 | **ya** |
| 6 | IT-1405 Capturas del manual: capítulo de Compras | simple | Sonnet | turno de corrida | **ya** |
| 7 | IT-1404 Guarda de «usted» en pantallas y capturas | simple | Sonnet | IT-1400 e IT-1408 fusionadas | tras 1 y 5 |
| 8 | IT-1406 Capturas que necesitan una PC activada: Administración > PCs (06 y 07) | compleja acotada | Sonnet | IT-1035 no abierta | **ya** |
| 9 | IT-1407 Captura «Esta PC no abre ese módulo» (primeros pasos, 08) | compleja acotada | Sonnet | IT-1406 fusionada | tras 8 |
| 10 | IT-1409 Pasada final de pantallas sobre el candidato congelado | verificación | Sonnet | commit congelado (sáb 2-ene) | sábado |

## Cadenas y choques
- **Corridas de recorridos (GitHub):** IT-1400, IT-1405, IT-1406, IT-1407, IT-1408 e IT-1409 piden `recorridos.yml`; una a la vez, avisando al coordinador. Las de documentación (IT-1402, IT-1403) y las guardas (IT-1401, IT-1404) no las necesitan.
- **`banderas-recorrido.mjs`:** IT-1406 → IT-1407 (en serie). IT-1035 (sin lanzar, DEC-329) también lo reserva: no se abre a la vez.
- **`imagenes-pendientes.txt`:** IT-1406 → IT-1407 (cada una quita solo sus líneas).
- **IT-1404** nace en rojo sin IT-1400 e IT-1408.
- **Solo lectura de archivos con PR abierto:** IT-1401 lee `inicio-sesion.html`, `cambio-contrasena.html` y `ui/campo/campo.html` (PR 799) sin modificarlos.

## Qué aporta cada una a la demostración
- IT-1400 e IT-1409: evidencia de pantallas del commit que se empaqueta (las puertas no miden los recorridos).
- IT-1402 e IT-1403: Ortega prueba con guiones cuyas citas coinciden con la pantalla de hoy.
- IT-1401 e IT-1404: guardas baratas contra regresiones de última hora antes del congelamiento.
- IT-1405, IT-1406, IT-1407 e IT-1408: el manual queda completo y coherente con la pantalla en «usted».

## Lo que no se programa aquí
Cambios de comportamiento de pantallas, servidor, migraciones, lo fiscal (DEC-353 a DEC-360), timbrado productivo y lo de «Qué NO construir». Las capturas `configuracion/05-licencia`, `configuracion/06-versiones-en-espera`, `anticipos/03-anticipo-aplicar` y las tres de traspasos entre sucursales siguen pendientes con su motivo (entorno sin llaves de licencia, sin central o con decisión pendiente, DEC-330 punto 6).
