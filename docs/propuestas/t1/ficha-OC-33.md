# IT-nnn (OC-33) — Tipo «concepto» en el catálogo (borrador)

- Estado: **Borrador.** Contrato aprobado (DEC-212, N-14): `docs/borradores/oc-33-concepto-de-catalogo.md`. Se lanza con T1 (DEC-222, D-4), en paralelo con OC-06 y OC-22.
- Programador: uno, carril P3 (servidor de otros módulos; también sus tres pantallas de CAT). Modelo: Sonnet.
- Rama / worktree: `iter/IT-nnn-cat-concepto` / `/root/wt/IT-nnn`
- Clasificación: **compleja** (vende sin inventario; prueba CAT, VEN e INV por contrato). Integración .NET obligatoria.

## Entrada
- Especificación: SPEC-CAT-001 §5.1 (DEC-116 punto 9) con el contrato de OC-33; US-CAT-006; FR-CAT-017; BR-CAT-005; CP-CAT-53.
- La usan después: OC-11 (líneas `concepto` y cargo por diagnóstico, SPEC-TAL-002 §6.5) y OC-18 (SPEC-TAL-004). Debe estar integrada antes de OC-11 (T2).
- Datos del negocio: ninguno. No se siembra ningún concepto, código, precio ni clave SAT.

## Objetivo
La empresa puede dar de alta, ponerle precio, cotizar y vender un concepto (por ejemplo, un flete o un cargo por diagnóstico que ella misma capture) sin existencias y sin ningún movimiento de inventario.

## Alcance
- **Sí:** reglas 1 a 8 del contrato §2; `Conceptos.cs` admite `concepto` en `Tipos` y quita la rama «llega en E2»; pantallas `concepto-formulario`, `conceptos` (filtro) y `cambio-masivo` (alcance) ofrecen «Concepto»; SPEC-CAT-001 §5.1 deja de decir que el alta lo rechaza (la enmienda se escribe en esta iteración, DEC-212).
- **Solo si el dueño contesta P2 = sí antes de lanzar:** `Importaciones.cs` admite filas `concepto` con las reglas del alta. Sin respuesta: fuera de la reserva y de esta iteración (pendientes, §1).
- **No:** VEN, INV, COM, AUT ni migraciones (el contrato §3 comprobó que ya se rigen por `manejaExistencias`; aquí se **prueban**); comprar conceptos y precio mínimo propio (recomendaciones P4 y P3 del contrato: no; sin decisión registrada, pendientes §1; no piden código); `catalogo-api.md` (el texto se deja abajo y lo aplica la habilitadora).

## Dependencias revisadas (contra `origin/main`, `cd0dd43b`)
| Hecho | Estado |
|---|---|
| `Conceptos.cs`: `Tipos = ["producto", "servicio"]` y error «El tipo «concepto» llega en E2» | Línea 164 y 177-179 |
| `Importaciones.cs`: fila nueva solo `producto` o `servicio` | Línea 458 |
| Filtro de búsqueda ya acepta `concepto` | `Conceptos.cs`, línea 712 |
| `catalogo.tipos.ts`: `TipoDeConcepto` ya incluye `'concepto'` | No hay que tocarlo |
| `concepto-formulario.ts`: comentario «entra en E2», no lo ofrece | Línea 42 |
| Prueba `BR_CAT_005_un_servicio_no_maneja_existencias_y_el_tipo_concepto_llega_en_E2` | `ConceptosPruebas.cs`, línea 56: su parte de E2 pasa a esperar 201 |
| `ck_cat_concepto_tipo` y `ck_cat_concepto_existencias` en `cat/0001` | Ya admiten el tipo y lo impiden con existencias: sin migración |

## Archivos reservados
- Servidor: `Modulos/Catalogo/Catalogo.Aplicacion/Conceptos.cs`; `Catalogo.Aplicacion/Importaciones.cs` **solo con P2 = sí**.
- Pruebas: `Pruebas/Integracion/Catalogo/ConceptosPruebas.cs` y un archivo nuevo en esa carpeta para CP-CAT-53 (nombre al lanzar).
- Pantallas: `app/catalogo/{concepto-formulario,conceptos,cambio-masivo}.ts` y sus `.spec.ts`.
- Documentos: `EXP/08-specifications/catalogos/SPEC-CAT-001-conceptos-precios.md` (§5.1, línea «El tipo `concepto` entra en E2»), esta ficha.
- No reserva `catalogo-api.md` ni `matriz-trazabilidad.md` (los tiene OC-06 o el cierre de la ola).

Comprobación antes de lanzar: IT-334 (`Conceptos.cs`), IT-343 (`Importaciones.cs`), IT-331 e IT-346 (`cambio-masivo.ts`) cerradas.

## Criterios comprobables
1. `POST /cat/conceptos` con `tipo: "concepto"` → 201 y `manejaExistencias: false`; con `manejaExistencias: true` → 422 `cat.concepto.sin_existencias`; con bloque `servicio` → 422 `core.datos_invalidos` con campo `servicio`.
2. `PUT` que cambia `tipo` no lo cambia (DEC-115 punto 4).
3. **CP-CAT-53:** precio en una lista; venta de contado con una línea concepto y una de producto → `inv_movimiento` tiene solo la del producto; la línea guarda `tipo_concepto = 'concepto'`; cancelar y devolver esa venta → sigue sin movimiento del concepto; cotización con la misma línea → sin reserva.
4. Compra de un concepto → el mismo error de COM de lo que no maneja existencias.
5. Cambio masivo con `alcance.tipo: "concepto"` cambia solo conceptos, con bitácora y evento como hoy.
6. Con P2 = sí: importación con una fila `concepto` válida y otra con existencias (rechazada con el mismo código del alta).
7. Volumen: búsqueda de conceptos en 1 s o menos con 50,000 conceptos de los tres tipos (meta del contrato §5).
8. Pantallas: el formulario ofrece «Concepto» sin bloque de servicio ni casilla de existencias; filtros y alcance con la opción; teclado completo y `violacionesAxe` sin hallazgos en los tres.

## Mutaciones que deben morir (DEC-110: inventario)
Que vender un concepto genere movimiento; `manejaExistencias` por omisión `true` en un concepto; aceptar el bloque `servicio`; que devolver un concepto mueva inventario.

## Texto para `catalogo-api.md` (lo aplica la habilitadora, no esta iteración)
Sección de CAT, alta de conceptos: «`tipo`: `producto`, `servicio` o `concepto`. Un concepto no maneja existencias ni lleva bloque `servicio`». En `origin/main` no se halló en `catalogo-api.md` un texto que diga que el tipo llega en E2 (búsqueda de «concepto» con «E2»); si el programador encuentra otro que lo contradiga, lo anota aquí y no lo edita.

## Aprobación del plan
| Responsable técnico | Fecha | Decisión |
|---|---|---|
| | | |
