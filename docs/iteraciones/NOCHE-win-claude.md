# Noche del 30 al 31-dic-2026: fichas del frente `win-claude` (IT-1420 a IT-1429)

Objetivo: que el instalador DEMO del lunes 4-ene-2027 (~08:00 CDMX) salga con puertas en verde y más regresiones cubiertas. Corte: fusionado con CI completa antes del dom 3-ene 20:00; congelamiento del instalador y la demo el sáb 2-ene.

Dominio de este frente: servidor .NET (robustez de rutas, pruebas de aislamiento y contratos), herramienta de demo (`herramientas-demo/**`) y `catalogo-api.md`. **No** toca: FIS nuevo (DEC-353 a 360), migraciones, instalador (`instalador/**`, flujos `instalador*.yml`), pantallas, timbrado.

Escritas sobre `origin/main` en `0fa0d63b6` (2026-12-30). Reservas comprobadas contra los PR abiertos de esa fecha: ninguno toca `Compartido/Rutas/RespuestasApi.cs`, `RutasDelEnlace.cs`, `herramientas-demo/**` ni `catalogo-api.md` (salvo el PR 809, que IT-1429 retoma).

Sin ficha de pruebas intermitentes: las fallas de `backend` de los últimos tres días (`OpcionesDeReportesAjenasPruebas`, `PortalAlcancePruebas` CP_SYN_80, `ContratoYVolumenDeVentasPruebas` criterio 12) fueron deriva de contrato en su rama y ya están corregidas en `main` (comprobado leyendo el código: `OpcionesDeReportesAjenasPruebas.cs:238-243` ya crea el cliente). IT-1293 (`FichaDeMovilPorForma`) está fusionada (PR 1129) y no volvió a fallar.

## Orden de lanzamiento

| Orden | Ficha | Título corto | Tipo | Programa | Depende de | Se lanza |
|---|---|---|---|---|---|---|
| 1 | IT-1420 | `charset` no reconocido → 400 en rutas con sesión y en el enlace | compleja | programador-1 Sonnet (+ Opus revisor) | — | ya |
| 1 | IT-1424 | Roles de la demo = copia fiel de su semilla y con los permisos del guion | compleja | programador-1 Sonnet | — | ya |
| 1 | IT-1426 | Verificación de lectura: volúmenes y escenarios del paquete demo de 75 días | simple | Haiku | — (artefacto vence 2-ene) | ya |
| 1 | IT-1429 | `catalogo-api.md`: PR 809 al día y rutas del móvil | simple | Haiku | — | ya |
| 2 | IT-1427 | Rescate lote A: PR 807, 834, 839 | compleja | programador-1 Sonnet | — | ya |
| 2 | IT-1428 | Rescate lote B: PR 844, 1005, 1020, 810 | compleja | otro programador de servidor, Sonnet | — | ya |
| 3 | IT-1421 | Demo: ninguna compra, devolución, cotización, taller ni CRM con fecha real | compleja | programador-1 Sonnet | — | ya |
| 4 | IT-1422 | Demo: escenarios de §5 por separado | compleja | programador-1 Sonnet | IT-1421 (mismo archivo) | tras 1421 |
| 5 | IT-1423 | Demo: `conteos.json` completo reproducible | compleja | programador-1 Sonnet | IT-1422 (mismo archivo) | tras 1422 |
| 6 | IT-1425 | Demo: ninguna llave privada en log, manifiesto ni volcado | compleja | programador-1 Sonnet (+ Opus revisor) | IT-1423 (mismo archivo) | tras 1423 |

**Lanzables ya (7):** IT-1420, IT-1421, IT-1424, IT-1426, IT-1427, IT-1428, IT-1429. **En cadena (3):** IT-1422 → IT-1423 → IT-1425, todas sobre `herramientas-demo/GeneradorDemo.Pruebas/Historial/HistorialReducidoPruebas.cs` (una a la vez; se lanza cada una al fusionarse la anterior, o apilada si el coordinador lo autoriza).

## Reservas (disjuntas entre sí)

| Ficha | Archivos |
|---|---|
| IT-1420 | `src/backend/Compartido/Rutas/RespuestasApi.cs` (solo `LeerAsync`), `Modulos/Sincronizacion/Sincronizacion.Api/RutasDelEnlace.cs` (solo `if (leerCuerpo)`); crea `Pruebas/Unitarias/Compartido/LecturaConCharsetPruebas.cs`, `Pruebas/Integracion/Transversales/CharsetNoReconocidoConSesionPruebas.cs`, `Pruebas/Integracion/Sincronizacion/Central/CharsetNoReconocidoEnElEnlacePruebas.cs` |
| IT-1421, 1422, 1423, 1425 | `herramientas-demo/GeneradorDemo.Pruebas/Historial/HistorialReducidoPruebas.cs` (en serie, cada una su método) |
| IT-1424 | `herramientas-demo/GeneradorDemo.Pruebas/GeneracionDeMaestrosPruebas.cs` |
| IT-1426 | solo su ficha |
| IT-1427 | los archivos de prueba y fichas de los PR 807, 834 y 839 |
| IT-1428 | los archivos de prueba y fichas de los PR 844, 1005, 1020 y 810 |
| IT-1429 | `docs/04-architecture/catalogo-api.md` (filas descritas), `docs/iteraciones/IT-918.md` |

Rutas bajo `refaccionarias-platform/` salvo `docs/iteraciones/`. Si una ficha FIS de la noche reserva `catalogo-api.md`, IT-1429 espera a que se fusione.

## Para el coordinador
- Ninguna cambia el paquete de forma riesgosa: IT-1420 cambia un 500 por un 400; las demás son pruebas, documentación o lectura. Si IT-1420 no se fusiona antes del sáb 2-ene, se queda fuera del instalador y no pasa nada.
- IT-1421 a IT-1425 salen del cotejo de SPEC-DEMO-001 (PR 1004, sin fusionar): conviene fusionar ese PR de documentación para que las citas queden en `main`.
- Los huecos H2 a H6 del cotejo (instalador demo en Windows, detector de secretos del empaquetado, puertos) son del instalador y **no** están aquí.
