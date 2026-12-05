# IT-299 — Revisión acotada (2026-12-05)

**Veredicto: PASA** (commit `fdd02e2a`).

- Exclusividad: solo `app/compras/` y la ficha; `compra-formulario.*` sin tocar.
- H1: `compras/operacion.ts` consulta `GET /com/recepciones/{correccionId}`. Coincide con IT-298 (`08d1e7d5`, leído): la corrección se inserta en `com_recepcion` con `id = correccionId` y la ruta usa el mismo permiso que la lista. No depende de campos nuevos.
- H2: `almacenId` y `almacenDanadosId` (por línea, solo con dañada > 0 y `noVendible`) según §5.1; sin elegir no viajan.
- H3: `recepcion-vigente.ts` suma las líneas correctivas (negativas, por `recepcionLineaOrigenId`), igual que `actualR` y `actualD` del servidor.
- H4 y relectura de la lista: se relee sea cual sea el resultado. H6: inicio y fin del día del equipo; el servidor filtra `<=`.
- Pruebas: `ng test aplicacion --include='**/compras/**/*.spec.ts'` con candado, 7 archivos, 107/107.
- No verificado aquí: lint, prettier, build completo, batería (CI) ni mutaciones.

Observaciones que no bloquean:

- El selector de destino ofrece todos los almacenes activos, incluidos los no vendibles; §5.1 no exige tipo para `almacenId`.
- Cambiar solo un almacén no se comprobó como captura a descartar.
- La lista de recepciones pide una página de 200; H3 supone que caben.
