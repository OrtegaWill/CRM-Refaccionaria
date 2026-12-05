# Pantallas de catálogo (SPEC-CAT-001)

- Conceptos, clasificaciones, impuestos, listas, precios, márgenes, cambio masivo e importación. Rutas y permisos en `app/ter-cat/`; tipos, servicio y mensajes en `bibliotecas/nucleo/catalogo/`.
- `selector-concepto.ts` lo usan inventarios, compras, automotriz y catálogo. Busca en el servidor (`GET /cat/conceptos`, 20 resultados). Trampas (IT-315): solo se aplica la última búsqueda; el elegido sigue como opción aunque no venga en los resultados; al cambiarlo hay que correr las pruebas de quienes lo usan.
- Importación (`importacion.ts`): `POST/GET /cat/importaciones`, `/plantilla` y `/{id}`. Aplicar exige simular el mismo archivo y devolver la `huella`. Más de 5,000 filas: se consulta el avance; un corte se reintenta solo y siempre hay «Consultar avance». Durante un envío no se cambia de archivo.
