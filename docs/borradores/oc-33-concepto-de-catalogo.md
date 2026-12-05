# OC-33: habilitar el tipo «concepto» de CAT (contrato, borrador)

Borrador del 2026-12-04 (IT-222). **Contrato aprobado por DEC-212 (N-14 A)**
el 2026-12-04. No autoriza programar: DEC-182 sigue vigente y OC-33 se lanza
solo cuando se levante y el plan del taller lo indique (`plan-taller.md`,
«33 antes de 11»).

Origen: H2 y D20 de `taller-huecos-y-preguntas.md` (recomendación aceptada en
DEC-209). Alcance: US-CAT-006, FR-CAT-017, BR-CAT-005, CP-CAT-53; SPEC-CAT-001
§5.1 (DEC-116 punto 9). Quien lo usa después: SPEC-TAL-002 (líneas `concepto`,
cargo por diagnóstico §6.5) y SPEC-TAL-004 (cierre del cargo).

Clasificación (DEC-104): **compleja**. Vende sin inventario y toca CAT, VEN e
INV por contrato.

## 1. Qué es un concepto

Algo que se vende y no es producto ni servicio propio: flete, cargo por
diagnóstico, servicio de un tercero (FR-CAT-017). El núcleo no sabe para qué
lo usa el giro: CAT solo admite el tipo; el «cargo por diagnóstico» es un
concepto que la empresa da de alta y TAL lo toma de su parámetro
`tal.concepto_diagnostico`. Ningún código ni nombre se siembra.

## 2. Reglas

1. **Alta:** `POST /cat/conceptos` admite `tipo: "concepto"`. Deja de
   responder 422 `core.datos_invalidos` por el tipo.
2. **Sin existencias (BR-CAT-005):** `manejaExistencias` es `false` por
   omisión; `true` responde 422 `cat.concepto.sin_existencias` (ya existe, y
   la base ya lo impide con `ck_cat_concepto_existencias`).
3. **Sin bloque `servicio`:** un concepto no tiene precio mínimo ni duración;
   enviarlo responde 422 `core.datos_invalidos` con campo `servicio` (igual
   que un producto hoy).
4. **Tipo inmutable** (DEC-115 punto 4): un producto o servicio no se
   convierte en concepto ni al revés.
5. **Precios:** como cualquier concepto: listas, vigencias, cambio masivo
   (`alcance.tipo: "concepto"` ya se acepta), bitácora y eventos sin cambio.
   No se siembran importes: el precio lo captura la empresa.
6. **Venta y cotización (CP-CAT-53):** se vende como un servicio: sin
   almacén, sin consulta de existencia, sin reserva y **sin movimiento de
   inventario**, ni al vender ni al cancelar ni al devolver. La línea guarda
   `tipo_concepto = 'concepto'` en su copia (BR-VEN-007). Un descuento por
   línea, el mayor (BR-VEN-004), igual que hoy.
7. **INV:** nunca recibe un concepto. Si le llega, lo rechaza como hoy hace
   con todo lo que no maneja existencias.
8. **Fiscal:** la clave de producto o servicio del SAT de un concepto se
   asigna como la de cualquier otro (por concepto o por categoría, FIS
   `Claves`). No se inventa ninguna clave.

## 3. Lo que hoy rechaza o asume el tipo (lectura del código)

| Módulo | Archivo | Hoy | Cambio en OC-33 |
|---|---|---|---|
| CAT | `Catalogo.Aplicacion/Conceptos.cs` (`Tipos`, `CrearAsync`) | `Tipos = ["producto","servicio"]`; `concepto` → 422 «llega en E2» | Agregar `concepto` a `Tipos` y quitar la rama de E2 |
| CAT | `Catalogo.Aplicacion/Importaciones.cs` (validación de fila nueva) | Solo `producto` o `servicio` | Admitir `concepto` (pregunta P2) |
| CAT | `Catalogo.Aplicacion/ListasYPrecios.cs` | Cambio masivo ya acepta `concepto`; precio individual no filtra por tipo | Ninguno |
| CAT | `database/migrations/cat/0001…sql` | `ck_cat_concepto_tipo` ya admite `concepto`; `ck_cat_concepto_existencias` exige producto para existencias | **Sin migración** |
| VEN | `Ventas.Aplicacion/CalcularPrecios.cs` | Decide almacén y existencia por `ManejaExistencias`, no por tipo; precio convenido solo sin existencias | Ninguno; se prueba |
| VEN | `database/migrations/ven/0001` y `0002` | `tipo_concepto` ya admite `concepto` en venta y cotización | Ninguno |
| VEN | `ConsultasVentasParaReportesListas.cs` | Filtro `tipoConcepto` de más vendidos, texto libre | Ninguno |
| INV | `Libro.cs`, `Ajustes.cs`, `Conteos.cs`, `Reposicion.cs`, `Apertura.cs` | Rechazan o saltan lo que no maneja existencias | Ninguno |
| COM | `Compras.Aplicacion/Compras.cs` | Rechaza comprar lo que no maneja existencias | Ninguno (pregunta P4) |
| AUT | `VinculosYNumerosAlternos.cs` | Solo vincula `producto` | Ninguno |
| Pantallas | `app/catalogo/concepto-formulario.ts` | No ofrece el tipo (comentario «entra en E2») | Ofrecer «Concepto», sin bloque de servicio ni existencias |
| Pantallas | `app/catalogo/conceptos.ts`, `cambio-masivo.ts` | Filtros y alcance sin «Concepto» | Agregar la opción |

Conclusión: el bloqueo es solo de CAT (servidor, importación y pantallas). VEN
e INV ya se rigen por `manejaExistencias`; OC-33 los **prueba**, no los cambia.

## 4. Reserva propuesta

Servidor: `Catalogo.Aplicacion/Conceptos.cs`, `Catalogo.Aplicacion/Importaciones.cs`,
`Pruebas/Integracion/Catalogo/ConceptosPruebas.cs` (y una clase nueva de
pruebas de CP-CAT-53 en `Pruebas/Integracion/Catalogo/`). Pantallas:
`app/catalogo/concepto-formulario.ts`, `conceptos.ts`, `cambio-masivo.ts` y sus
`.spec.ts`. Documentos (solicitud de cambio, `10-sdd/control-cambios.md`):
SPEC-CAT-001 §5.1 (quitar «el alta lo rechaza con 422»), `catalogo-api.md` y la
fila de FR-CAT-017 y CP-CAT-53 en `09-testing/matriz-trazabilidad.md`. Sin
archivos de VEN, INV ni migraciones.

## 5. Pruebas (integración .NET obligatoria)

- **CP-CAT-53:** alta de un concepto (201, `manejaExistencias: false`); precio
  en una lista; venta de contado con una línea concepto y una de producto:
  `inv_movimiento` solo tiene la del producto. Cancelar y devolver la venta:
  sigue sin movimiento del concepto. Cotización con la misma línea: sin reserva.
- Alta con `manejaExistencias: true` → 422 `cat.concepto.sin_existencias`.
- Alta con bloque `servicio` → 422 `core.datos_invalidos`, campo `servicio`.
- Cambiar `tipo` en `PUT` no tiene efecto (inmutable).
- Compra de un concepto → el error de COM de sin existencias.
- Importación con una fila `concepto` (si P2 se aprueba).
- La prueba `BR_CAT_005_…_el_tipo_concepto_llega_en_E2` cambia: la parte de
  E2 pasa a esperar 201.
- Volumen: la búsqueda sigue en 1 s con 50 000 conceptos mezclando tipos.

**Mutaciones que deben morir:** que vender un concepto genere movimiento de
inventario; `manejaExistencias` por omisión `true` en un concepto; aceptar el
bloque `servicio` en un concepto; que la devolución de un concepto mueva
inventario.

## 6. Preguntas (no se resuelven al programar)

- **P1.** ¿OC-33 necesita levantar DEC-182? Es de CAT, no de `tal`, y DEC-209
  permite programar «lo que no es taller», pero DEC-116 punto 9 lo ubica en E2.
  Recomendación: lanzarlo con la primera iteración de E2 que lo use, como dice
  el plan. Decide el dueño del producto.
- **P2.** ¿La importación admite conceptos? Recomendación: sí, con las mismas
  reglas del alta.
- **P3.** ¿El precio de un concepto tiene precio mínimo o margen mínimo propio?
  Recomendación: no; vale el margen mínimo que ya existe por concepto o
  categoría.
- **P4.** ¿Se compran conceptos (por ejemplo, un flete de proveedor)?
  Recomendación: no en E2; COM sigue aceptando solo lo que maneja existencias.
- **P5.** Las claves SAT de los conceptos que use el cliente las proporciona el
  cliente o su contador; no se inventan.
