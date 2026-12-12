# SPEC-CAT-003 — Alta urgente en mostrador con el central activo

| | |
|---|---|
| Módulo | CAT (ruta de la sucursal); SYN y CAT en el central (aplicar y revisar) |
| Entrega | V1 (antes de enlazar una sucursal real; cola-de-trabajo, revisión de IT-511) |
| Estado | **Aprobada** (Ortega, 2026-12-12: «de acuerdo, apruébala»; DEC-264) |
| Depende de | SPEC-CAT-001 (conceptos y precios), SPEC-SYN-002 §5, §7.3, §8.3 a 8.6, §9.1 y §13.3; SPEC-SYN-003 (pantalla de revisión) |
| Decisiones | DEC-140 (N2: crear, marca «por revisar», no editar lo del central); DEC-099 punto 8; DEC-116; IT-511 (escritura cerrada); IT-518 (la activación nunca borra conceptos). Supuestos de negocio confirmados en DEC-264 |

## 1. Objetivo
Que la sucursal pueda vender en el momento una pieza que no está en el catálogo, aunque el catálogo lo administre el central y no haya internet, sin poder cambiar lo que puso la oficina.

## 2. Alcance
Incluye: la marca «por revisar»; un permiso nuevo; una ruta de alta con su precio que sigue abierta con enlace vigente; el evento completo; el aplicador `cat.*` en el central; adoptar o unir desde el central; las pruebas.
No incluye: la existencia (la entrada se hace con la recepción de COM o con un ajuste de INV, que son de la sucursal; si no hay entrada, la venta sigue FR-INV-014); la pantalla del portal (SPEC-SYN-003); servicios y conceptos sin existencias (solo `producto`, DEC-264); editar conceptos del central (siguen con 409).

## 3. Requisitos, reglas e historias
| Tipo | Identificadores |
|---|---|
| Requisitos | FR-SYN-008 y 009; FR-CAT (alta de concepto y precio, SPEC-CAT-001) |
| Reglas | BR-SYN-007; BR-CORE-001 a 003; regla dura 4 (la sucursal sale de la sesión) |
| Historias | US-CAT-0xx por crear: «Como quien atiende la sucursal quiero dar de alta una pieza que llegó para venderla ya» |
| Criterios | CP de §10 |

## 4. Entidades y modelo de datos
- `cat_concepto`: se agregan `revision_estado` (`NULL` = normal, `por_revisar`, `adoptado`, `unido`), `alta_sucursal_id` y `revisado_por` / `revisado_en`. Migración aditiva.
- La marca viaja en el evento, en la línea base (IT-524) y en la sección de versión (IT-518). Hoy la forma canónica no lleva columnas de origen, así que se agrega como campo opcional (T-1).
- El precio se guarda en `cat_precio` como siempre, en una sola lista, la de mostrador (DEC-264). Sin costo de referencia salvo que quien captura tenga `cat.costo.consultar`.

## 5. Contratos
| Operación | Ruta | Permiso |
|---|---|---|
| Alta urgente con precio | `POST /cat/conceptos/alta-urgente` (`.Idempotente()`, **sin** `.EscrituraDelCentral()`) | `cat.producto.alta_urgente` (nuevo, alcance sucursal) |
| Pendientes de la sucursal | `GET /cat/conceptos?revision=por_revisar` | `cat.producto.consultar` |
| Adoptar o unir (en el central) | por SPEC-SYN-003 | `syn.revision.resolver` |
- Cuerpo: `{ codigo, nombre, unidadMedidaId, categoriaId, marcaId?, impuestoIds, codigos?, precio: { listaPrecioId?, importe }, costoReferencia?, nota }`. Responde lo mismo que `POST /cat/conceptos` más el precio creado.
- Sin `listaPrecioId` se usa la lista de omisión de mostrador (DEC-268).
- Mínimos obligatorios: código, nombre, unidad, categoría, impuestos, precio y nota (qué llegó y de quién). La categoría es obligatoria para que aplique la clave SAT por categoría (`fis_clave_concepto`); si la categoría no tiene clave, se vende con ticket y la factura espera (DEC-264; por validar con el contador).
- Errores: 422 `core.datos_invalidos`; 409 `cat.concepto.codigo_repetido` y `cat.codigo.repetido` (se responde con el id existente para que se venda ese); 428 `cat.precio.autorizar` si el precio queda bajo el costo; 409 nuevo `cat.alta_urgente.sin_central` si no hay enlace vigente (sin central se usa `POST /cat/conceptos`) (T-2).
- Siguen cerradas con 409 `syn.dato.lo_administra_el_central`: editar, desactivar o poner precio a cualquier concepto, incluido el urgente: lo corrige la oficina al revisarlo (DEC-264).

## 6. Flujos
**Sucursal (una transacción, un `operacionId`):**
1. Busca código y códigos de barras. Si existen, 409 con el id.
2. Inserta el concepto con `revision_estado = por_revisar`, sus códigos e impuestos, y el precio abierto en la lista indicada.
3. Escribe la bitácora y los eventos `cat.concepto.creado` y `cat.precio.cambiado` completos (§7.3): el registro entero, la marca, la sucursal de origen y `version`.
4. Se vende de inmediato y no llama al central (SPEC-SYN-002 §4.2).

**Central:**
1. El aplicador `cat.*` (nuevo, `IAplicadorDeEvento`; las claves son el concepto) inserta la fila con su marca. Si el código ya existe (otra sucursal o el catálogo), igual guarda la fila, porque las ventas la citan, y la pone en la cola con el motivo «alta urgente con código repetido» (T-3).
2. Revisión. **Adoptar:** la persona puede corregir nombre, categoría o precio; el concepto queda `adoptado` y entra en la siguiente versión. **Unir:** se declara sustituto del existente (`estado = sustituido`, `sustitutoId`) y queda `unido`; las ventas no se reescriben (§9.1).
3. La sucursal recibe la versión. La activación escribe lo distinto y nunca borra conceptos (IT-518).

## 7. Validaciones
| Validación | Regla | Respuesta |
|---|---|---|
| Mismas reglas de texto, unidad, impuestos y códigos que el alta normal | SPEC-CAT-001 | 422 o 409 |
| La lista existe y está activa; importe ≥ 0 con dos decimales | DEC-116 | 422 `cat.lista.inactiva` / `cat.precio.negativo` |
| Bajo el costo o el margen mínimo | SPEC-CAT-001 §5.1 | 428, con autorización de la sucursal |
| `tipo` distinto de `producto` | Solo `producto` (DEC-264) | 422 |
| Tope de altas urgentes por día y sucursal | Sin tope; reporte para revisarlas (DEC-264) | — |

## 8. Excepciones y recuperación
- Si se repite la petición con la misma clave, da el mismo resultado (ADR-011). Dos cajas con el mismo código: la llave única deja pasar solo una y la otra recibe 409 con el id.
- El enlace se revoca entre la petición y su repetición: se repite el resultado guardado (cola-de-trabajo, punto 4).
- Durante la adopción (§8.6, pasos 2 a 6): lo creado antes del corte sube en la línea base; lo de después, por evento.
- **Riesgo:** dos sucursales crean la misma clave y el central publica una de las dos. La otra rechazaría toda la versión (choque de llave única contra una fila local). El central no publica una versión hasta resolver los choques de su cola (T-3).
- Unir con existencia en el concepto urgente: la existencia no se mueve sola. Hace falta un ajuste de reclasificación en INV (T-4).

## 9. Seguridad
- Permiso nuevo de alcance sucursal; no da `cat.producto.administrar` ni `cat.precio.administrar`. En la semilla lo llevan todos los roles de la sucursal, incluidos vendedor y cajero (Ortega, 2026-12-12).
- La bitácora queda con el valor y la nota. El costo solo sale con `cat.costo.consultar`, y en el evento viaja entre servidores (§13.3). Los ids del cuerpo se comprueban contra la empresa (§8.3 punto 6).

## 10. Pruebas
| CP | Caso | Esperado |
|---|---|---|
| CP-1 | Con enlace vigente, un vendedor da de alta la pieza con precio | 201; marca `por_revisar`; precio vigente; se puede vender |
| CP-2 | Misma petición, misma clave | Mismo resultado; un solo concepto, precio y evento |
| CP-3 | Código o código de barras existente | 409 con el id existente; nada se escribe |
| CP-4 | Usuario al que se le quitó el permiso | 403; con el permiso, `PUT /cat/conceptos/{id}` del urgente da 409 `syn.dato…` |
| CP-5 | Precio bajo el costo | 428; con autorización, 201 |
| CP-6 | Sin enlace | 409 `cat.alta_urgente.sin_central` |
| CP-7 | Eventos | Un `operacionId`; registro completo; sin contraseñas |
| CP-8 | Central aplica dos veces | Una fila (idempotente); de otra empresa, revisión |
| CP-9 | Dos sucursales, mismo código | Las dos filas en el central; cola; la versión no se publica hasta resolver |
| CP-10 | Adoptar y unir | La versión llega; urgente `sustituido`; las ventas intactas; la sucursal no borra nada |
| CP-11 | Línea base con un urgente antes del corte | Viaja con su marca; los totales cuadran |
| CP-12 | Prueba literal de la lista de rutas cerradas (IT-511) | Sigue con 21 rutas cerradas; `alta-urgente` abierta y declarada |
Mutaciones: quitar el filtro de empresa; aceptar sin marca; dejar abierta `PUT /conceptos`.

## 11. Plan técnico
1. Migración CAT con la marca.
2. Caso de uso y ruta, reutilizando las validaciones de `AdministrarConceptos.CrearAsync` y del alta de precio.
3. Eventos completos de `cat.concepto.creado` y `cat.precio.cambiado`, sin subir versión (§13.3).
4. La marca en `CapturaDeCatalogo`.
5. `AplicadorDeCatalogo` en el central y el motivo nuevo en la cola.
6. Pantalla de mostrador.
7. Actualizar `catalogo-api.md` y la prueba de IT-511.

Compleja (dinero y sincronización). Toca `Core.Contratos` solo si cambia la lista de rutas cerradas.

## 12. Preguntas abiertas
Negocio (para Ortega): respondida la 1 (todos pueden dar de alta); respondidas también cuándo se permite (siempre), lista y precio bajo el costo, corrección y facturación (DEC-264). Confirmados: solo productos y sin tope diario, con reporte. Técnicas (las decide el coordinador; voy con la recomendación de cada una):
- **T-1** La marca como campo opcional en `formato: 1`: sí.
- **T-2** Ruta propia, permitida solo con enlace vigente: sí.
- **T-3** Llave única en el central que no aplica a las filas `por_revisar` con código repetido (columna generada), y no publicar versión con choques pendientes: sí.
- **T-4** La reclasificación de existencia al unir, en una SPEC de INV: sí.

## 13. Aprobación
| Aprobador | Fecha | Decisión |
|---|---|---|
| Dueño del producto | 2026-12-12 | Aprobada |
