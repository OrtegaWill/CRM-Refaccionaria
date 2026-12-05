# IT-261 — Revisión acotada (ciclo 1 de 2)

- **Veredicto: PASA** (revisión estática de 00666734, 136365d2 y 36ab45fd contra 4dcebdd3). Fecha: 2026-12-04.
- **Bloqueantes:** ninguno.
- **Rutas:** 34 marcadas, igual a la lista aprobada: FIS 6, TER 11, CAT 17. Ninguna ruta «No» ni escritura recibe `.LecturaHistorica()`; los literales de las tres pruebas coinciden con la lista.
- **Pruebas §4:** puntos 1 a 4 cubiertos en `Pruebas/Integracion/{Fiscal,Terceros,Catalogo}/LecturaHistorica*Pruebas.cs`: apagado por la API, 200 y 403 sin permiso, otra empresa (en FIS también otra sucursal), resto negado (34, 27, 23) y lista marcada igual al literal. Los puntos 5 y 6 son de C2-a y C2-b.
- **`fis`:** sigue apagada; el cambio no toca declaraciones, semillas ni migraciones.
- **SPEC-CORE-002:** solo se quitaron las dos notas «pendiente» (líneas 133 y 262); la sección D-12 ya describe la marca.
- **Reserva:** los 15 archivos están dentro (fila C2-d, `LEEME.md` y ficha).
- **Condición para fusionar:** SPEC-CORE-002:133 y :262 dan D-12 por construido; fusionar después o junto de C2-b (IT-260) y C2-c (INV y COM). Si C2-c no está programada, el texto se adelanta.
- **Menor:** `Terceros.Api/RutasDeImportaciones.cs:20-23` tiene 3 `GET` que no figuran en el inventario aprobado (cuenta 12 `GET` de TER). Quedan negados (P1); corregir el inventario o pedir aprobación nueva es del coordinador.
- **No verificado:** compilación, formato, Arquitectura e integración (el encargo pidió no compilar ni probar) y la CI (sin push). Lo reportado por el programador no se repitió. No se corrió la carpeta Fiscal completa: se exige la CI en verde (Linux y Windows) antes de fusionar.
- **Mutaciones:** ninguna corrida por el revisor; las 5 y 7 constan solo en el reporte de la ficha.
- Limpieza: sin procesos ni contenedores propios.
