# Catálogos del SAT precargados (DEC-252, SPEC-FIS-001 §6.1 punto 15)

Datos públicos del SAT (anexo 20 del CFDI 4.0). No contienen nada del cliente. Todo paquete del instalador, de actualización y de la demo trae este ZIP, y el instalador lo carga con `cargar-catalogos-fiscales`.

- Archivo original: `catCFDI_V_4_20261204.xls`
- Fecha de publicación: 2026-12-04
- SHA-256 del original: `5BAFA2F154AD5C9145DF4CF3A264D74393DA1C63F408801AE4817C28D23609EF`
- SHA-256 del ZIP: `8f0b4601ed7b3e48533e76402f4ae67124d29b2ea0f28f3e7931df2dfb31867e`
- Catálogos: 17 (151,001 filas en total; el detalle está en `manifiesto.json` dentro del ZIP)
- Cómo se regeneró: `dotnet run -c Release --project refaccionarias-platform/src/backend/herramientas-ci/catalogos-sat -- catCFDI_V_4_20261204.xls catalogos-sat.zip`
- Próxima revisión: 2027-06-08 (o antes si el SAT publica un catálogo nuevo)

`empaquetar.sh` se niega a empaquetar si el SHA-256 del ZIP no coincide con la línea «SHA-256 del ZIP». Cómo actualizar: `instalador/LEEME.md`.
