# Saldos iniciales de cartera — contrato propuesto

| | |
|---|---|
| Estado | **Trasladado** a SPEC-FIN-001 §14 (enmienda «Propuesta, pendiente de aprobación», IT-175, 2026-12-04), que prevalece sobre este borrador. No autoriza a programar (DEC-032). Se conserva como antecedente |
| Decidido | D-10 y D-10a a f, DEC-204: resuelven P2 (D-10a), P3 (D-10c), P4 (`clave_externa`, D-10 e IMP-P3), P6 (D-10b), P7 y la corrección por reversa (D-10e) y quién carga (D-10f). En la enmienda: P1 pasa a T-SI-1 con una tabla de partidas en lugar de `carga_id` y `referencia_anterior` en `fin_documento_cobrar` (la unicidad cubre también los saldos a favor); P5 a P-SI-4; P8 a P-SI-1; P9 a P-SI-7 y P-SI-8 (reversa solo AE, como la de un abono); P10 a P-SI-2; P11 a P-SI-5; nueva P-SI-9 sobre el alcance de «se detiene el crédito nuevo» |
| Módulo | FIN |
| Base | SPEC-FIN-001 §5.1 (N3, l. 183; pregunta abierta 2, l. 234); `10-sdd/checklist-liberacion.md` 8.4; FR-FIN-003; BR-FIN-001 a 004; ficha B de `docs/borradores/fila-2026-12-04.md`; acta `docs/aceptacion/OLA-INV-COM-FIN-CORE-2026-12-04.md` P3; analogía: existencia inicial de INV (DEC-127 punto 4, DEC-129 punto 5) y borrador `importacion-de-terceros.md` |
| Fecha | 2026-12-04 |

Todo es propuesta. Donde dice (P*n*) hay una pregunta abierta en §12 y el texto describe la opción recomendada. Ningún importe, plazo, límite, cliente ni fecha real entra al repositorio: los datos los da el negocio al cargar.

## 1. Alcance

Incluye: carga de los saldos **por cobrar** de clientes que vienen del sistema anterior, como documentos por cobrar con fecha y vencimiento; carga de **saldos a favor** iniciales (P3); simulación, reporte por fila, totales de control para conciliar (checklist 8.4), consulta de cargas y reversa de una carga o de un documento que todavía no se ha tocado.

No incluye: líneas de crédito (se asignan en pantalla con `PUT /fin/creditos/{terceroId}`, N1 de SPEC-FIN-001; P5); cuentas por pagar a proveedores (V1); anticipos iniciales (FR-FIN-011 es E2); intereses; antigüedad de saldos (V1); alta de clientes (TER, borrador `importacion-de-terceros.md`). El saldo inicial **no pasa por caja ni por VEN**: no es una venta, no tiene folio de venta, no mueve inventario y no se factura (regla dura 9 no aplica: no hay documento comercial nuevo).

## 2. Lo que cambia en el modelo (la decisión de fondo)

Hoy `fin_documento_cobrar.documento_venta_id` es `NOT NULL` y único (`database/migrations/fin/0001`), y todo el contrato en proceso (`ICredito`) localiza el documento por ese identificador. Un saldo inicial no tiene venta. Opciones:

| Opción | Qué implica | Recomendación |
|---|---|---|
| A. Columna de origen | `documento_venta_id` pasa a `NULL`; se agregan `origen_tipo` (`ven.documento` o `fin.saldo_inicial`), `carga_id` y `referencia_anterior`. Verificación: `(origen_tipo = 'ven.documento') = (documento_venta_id IS NOT NULL)`. La llave única de `documento_venta_id` sigue (MySQL admite varios `NULL`) | **Sí** (P1) |
| B. Identificador sintético en `documento_venta_id` | Sin migración de forma, pero el campo dice «venta» y apunta a nada; REP, el central (V1) y cualquier lectura por venta lo confundirían | No |
| C. Tabla aparte de saldos iniciales | Duplica saldo, vencido, abono y estado de cuenta: todo lo que hoy suma documentos tendría dos fuentes | No |

Con la opción A, nada del contrato con VEN cambia: `ICredito` sigue buscando por `documentoVentaId` y nunca encuentra un saldo inicial. Abonos, reversas, bloqueo por vencido, disponible, estado de cuenta y verificación diaria leen `fin_documento_cobrar` sin distinguir el origen, que es justo lo que se busca: **un saldo inicial se cobra y bloquea igual que una venta a crédito**.

### 2.1 Migración `fin/0003_saldos_iniciales.sql`

`fin_documento_cobrar`:
- `documento_venta_id BINARY(16) NULL` (antes `NOT NULL`).
- `origen_tipo VARCHAR(30) COLLATE utf8mb4_bin NOT NULL DEFAULT 'ven.documento'`; verificación `origen_tipo IN ('ven.documento', 'fin.saldo_inicial')` y la de coherencia de arriba.
- `carga_id BINARY(16) NULL` con llave a `fin_saldo_inicial_carga`; verificación `(origen_tipo = 'fin.saldo_inicial') = (carga_id IS NOT NULL)`.
- `referencia_anterior VARCHAR(40) NULL`: el folio del sistema anterior, tal como lo da el negocio. Se copia también a `folio` para que estado de cuenta y listas lo muestren sin cambio de lectura; `folio_serie` y `folio_numero` quedan nulos.
- Única generada `saldo_inicial_vivo = IF(origen_tipo = 'fin.saldo_inicial' AND estado <> 'cancelado', CONCAT(empresa_id, tercero_id, referencia_anterior), NULL)`: el mismo documento anterior no se carga dos veces mientras esté vivo (§5, P7). Índice `carga_id`.

`fin_saldo_favor`: sin cambio de forma. Un saldo a favor inicial usa `origen_tipo = 'fin.saldo_inicial'` y `origen_id` = identificador de la fila de la carga; la llave única `(empresa_id, origen_tipo, origen_id)` ya impide duplicarlo.

`fin_saldo_inicial_carga` (nueva; de empresa, con `sucursal_id` de la sesión): `id`, `empresa_id`, `sucursal_id`, `estado` (`simulada`, `aplicada`, `fallida`, `revertida`), `nombre_archivo`, `huella BINARY(32)`, `fecha_corte DATE`, `total_filas`, `filas_con_error`, `filas_con_advertencia`, `documentos`, `importe_por_cobrar DECIMAL(14,2)`, `saldos_favor`, `importe_a_favor DECIMAL(14,2)`, `clientes INT`, `errores JSON NULL` (hasta 10,000), `advertencias JSON NULL`, `reversa_motivo_id NULL`, `reversa_autorizacion_id NULL`, `revertida_en NULL`, columnas de creación y cambio, `version`. Solo se actualizan `estado` y los datos de la reversa.

Privilegios en `TablasDeFinanzas`: L I A en la tabla nueva, como las demás de FIN. Sin borrado.

### 2.2 Eventos

- `fin.documento_cobrar.registrado` agrega `origenTipo` y `referenciaAnterior`, y `documentoVentaId`, `folioSerie` y `folioNumero` pueden ir nulos. Es un cambio de forma de un evento ya publicado: sube su versión de contrato (`catalogo-api.md` §7; T1). Se publica uno por documento, en la transacción de la carga.
- `fin.saldo_favor.movido` (`movimiento: "alta"`) por cada saldo a favor inicial, sin cambio.
- Nuevo `fin.saldo_inicial.aplicado` `{ cargaId, fechaCorte, documentos, importePorCobrar, saldosFavor, importeAFavor, clientes, creadoEn }`, y `fin.saldo_inicial.revertido` `{ cargaId | documentoPorCobrarId, motivoId, autorizacionId, aplicaciones: [ AplicacionDeEvento ], documentos: [ SaldoPorCobrar ] }`. Son resumen; las filas viajan en los eventos de arriba (regla de SPEC-FIN-001: cada fila del libro en un solo evento).
- `fin.credito.bloqueado` no se publica en la carga: lo publica la tarea diaria al detectar el vencido, como hoy (T6 de SPEC-FIN-001).

## 3. Rutas

Prefijo `/api/v1/fin`. Convenciones de `catalogo-api.md` §1 y de SPEC-FIN-001 §5.1.

| Método | Ruta | Permiso | Idempotente |
|---|---|---|---|
| GET | `/saldos-iniciales/plantilla` | `fin.saldo_inicial.cargar` | No |
| POST | `/saldos-iniciales` (multiparte: `archivo`, `simular`, `fechaCorte`, `huella?`, `totalPorCobrarEsperado?`, `totalAFavorEsperado?`) | `fin.saldo_inicial.cargar` | Sí |
| GET | `/saldos-iniciales?pagina&tamano` | `fin.saldo_inicial.cargar` | No |
| GET | `/saldos-iniciales/{id}?pagina&tamano` | `fin.saldo_inicial.cargar` | No |
| POST | `/saldos-iniciales/{id}/revertir` `{ operacionId, motivoId, autorizacionId?, version }` | `fin.saldo_inicial.cargar` y autorización | Sí |
| POST | `/por-cobrar/{id}/revertir-saldo-inicial` `{ operacionId, motivoId, autorizacionId?, version }` | Igual | Sí |

- `simular` obligatorio, sin valor por omisión (como CAT e INV).
- **Aplicar exige** la `huella` de una simulación del mismo archivo y los **dos totales de control** (§6): 422 `fin.saldo_inicial.simulacion_requerida`, `.simulacion_obsoleta`, `.totales_requeridos`.
- Empresa y sucursal de la sesión. Una carga o documento de otra empresa: 404 `core.no_existe`.
- No hay `PUT`, `PATCH` ni `DELETE`: 405. Se corrige con reversa y otra carga (§7).
- Hasta 5,000 filas y 5 MB por archivo, siempre en la petición (sin segundo plano; P10). La `Idempotency-Key` declara el tope de 5 MB (IT-088).

**Objeto carga:** `{ id, estado, nombreArchivo, fechaCorte, huella, totalFilas, filasCorrectas, filasConError, filasConAdvertencia, documentos, importePorCobrar, saldosFavor, importeAFavor, clientes, resumenPorCliente: [ { terceroId, nombre, documentos, porCobrar, vencido, aFavor, limite?, excedido } ], errores: [ { fila, columna, codigo, mensaje } ], advertencias: [ misma forma ], creadoPor: { id, nombre }, creadoEn, reversa?: { motivoId, autorizadoPor, revertidaEn }, version }`. `resumenPorCliente` paginado en el detalle; la lista no trae errores ni resumen.

**Documento por cobrar** (`GET /fin/por-cobrar` y detalle): agrega `origen: "venta" | "saldoInicial"`, `referenciaAnterior?` y `cargaId?`; `documentoVentaId` puede ser nulo. **Estado de cuenta:** el movimiento `cargo` de un saldo inicial lleva `documento: { id, folio: referenciaAnterior }` y `origen: "saldoInicial"`.

## 4. Plantilla y columnas

CSV con la lectura de CAT e INV: UTF-8 con o sin BOM o Windows-1252; coma o punto y coma; RFC 4180. Plantilla con BOM y solo encabezados. `.xlsx` se rechaza con el mensaje de guardarlo como CSV (DEC-128). Una fila es **un documento anterior** o **un saldo a favor** (P2).

| Columna | Obligatoria | Regla |
|---|---|---|
| `cliente` | Sí | Identifica al tercero (P4): `clave_externa` si se aprueba la importación de terceros; si no, identificador fiscal no genérico. Debe tener rol cliente y no ser el «público en general» (BR-TER-005) |
| `tipo` | Sí | `cargo` (por cobrar) o `favor` (saldo a favor) |
| `referencia` | Sí | Folio del sistema anterior, hasta 40; único por cliente dentro del archivo y entre los vivos (§2.1) |
| `fecha_documento` | Sí en `cargo` | `AAAA-MM-DD`, fecha local de la sucursal; no posterior a `fechaCorte` |
| `vence` | Sí en `cargo` | `AAAA-MM-DD`; no anterior a `fecha_documento`. **No se calcula con el plazo de la línea** (P6) |
| `saldo` | Sí | Importe pendiente a la fecha de corte; mayor que 0; punto decimal, dos decimales como máximo. Moneda MXN (E1) |
| `observaciones` | No | Hasta 200. No se escriben datos personales ni fiscales |

Lo que no hay: importe original, abonos anteriores, moneda, sucursal (P8). Columna desconocida o faltante: rechazo del archivo completo.

## 5. Reglas

1. **El saldo inicial es un documento por cobrar más** (BR-FIN-004): `importe = saldo` de la fila, `saldo` derivado del libro igual que los demás; cuenta en el saldo del cliente, en `disponible`, en el bloqueo por vencido (`vence + fin.dias_gracia < hoy`) y en la aplicación por antigüedad de un abono.
2. **No crea ni cambia líneas de crédito** (P5). Un cliente sin línea sí recibe saldo inicial: puede abonar y no puede comprar a crédito hasta que se le asigne (SPEC-FIN-001 §8). Un cliente cuyo saldo supera su límite queda `excedido`, igual que al bajar un límite; es **advertencia**, no error.
3. **Sin autorización de crédito excedido:** la carga no es una venta; la controla el permiso propio, la simulación obligatoria y los totales de control.
4. **Todo o nada:** con un solo error en cualquier fila no se escribe nada; la carga queda `fallida` y consultable.
5. **Repetido:** la misma `cliente` + `referencia` ya cargada y viva es error de fila `fin.saldo_inicial.ya_cargado` (con el `cargaId`), no «sin cambio»: con dinero, una recarga silenciosa esconde un doble cargo (P7).
6. **Bloqueo y orden** (SPEC-FIN-001 §5.1, `fin/0002`): por cliente, en orden de `terceroId`, el candado del cliente, su línea si existe y nada más (los documentos son nuevos). Una venta a crédito o un abono del mismo cliente en paralelo se serializa con la carga.
7. **Aislamiento:** el crédito y los saldos son de la empresa (BR-FIN-001); la carga y sus documentos llevan la sucursal de la sesión.
8. **Bitácora** (BR-CORE-003): una entrada por carga aplicada (totales, fecha de corte, huella) y por reversa; no una por fila.
9. **Advertencias** (no bloquean; se listan en la simulación y quedan guardadas): `fin.saldo_inicial.sin_linea`, `.excede_limite`, `.vencido` (el cliente quedará bloqueado para crédito desde mañana; cuenta de clientes en el resumen), `.cliente_inactivo`, `.cliente_con_movimientos` (ya tiene ventas a crédito o abonos en el sistema: revisar que el saldo anterior no los incluya).

## 6. Conciliación (checklist 8.4)

El sistema no conoce las cifras del sistema anterior; la conciliación se hace con **totales de control**:

- Para aplicar, quien carga escribe `totalPorCobrarEsperado` y `totalAFavorEsperado`, tomados del reporte del sistema anterior a la fecha de corte. Si no coinciden al centavo con la suma del archivo: 422 `fin.saldo_inicial.totales_no_cuadran` con `calculado` y `esperado`, y nada se escribe.
- Tras aplicar, `GET /saldos-iniciales/{id}` da el resumen por cliente para compararlo, cliente por cliente, con el reporte anterior. El estado de cuenta de cada cliente muestra los documentos con su referencia.
- `verificar-datos` y la verificación diaria de FIN agregan: suma de documentos y saldos a favor de cada carga aplicada igual a sus totales guardados; coherencia `origen_tipo`, `documento_venta_id`, `carga_id`.

## 7. Reversa y corrección

- **Reversa de una carga completa** o **de un documento**: con motivo del catálogo `motivos`, tipo nuevo `reversaSaldoInicial` (pendiente del negocio, como N5 de SPEC-FIN-001), y autorización 428 `accion: "fin.saldo_inicial.autorizar_reversa"`, `documentoTipo: "fin.saldo_inicial_carga"` o `"fin.documento_cobrar"`, `valorSolicitado` el importe, `unidad: "importe"`, `limiteUsuario: 0`, `motivoRequerido: true` (P9).
- **Solo si nada lo tocó:** sin aplicaciones vigentes de abono, devolución o saldo a favor en sus documentos y sin aplicaciones en sus saldos a favor. Si no: 422 `fin.saldo_inicial.con_aplicaciones` con la lista; primero se revierten los abonos (ruta existente).
- **Efecto:** por cada documento, una aplicación `tipo: "cancelacion"` con `origen_tipo: "fin.saldo_inicial_reversa"` por el saldo vigente (el documento queda `cancelado`); por cada saldo a favor, una fila en `fin_saldo_favor_aplicacion` con destino `{ tipo: "fin.saldo_inicial_reversa", id: operacionId }`. Nada se borra ni se edita (BR-FIN-004). La carga completa pasa a `revertida`; revertir un documento deja la carga `aplicada`.
- **Corrección** = reversa del documento y una carga nueva con la fila correcta. La llave `saldo_inicial_vivo` excluye los cancelados, así que la misma referencia se puede volver a cargar.
- **Si se pierde la respuesta:** `GET /saldos-iniciales/{id}` o `GET /fin/por-cobrar/{id}`; mismo `operacionId` con otra clave es 409 con el registro.

## 8. Errores

| HTTP | Código | Cuándo |
|---|---|---|
| 403 | `core.permiso.denegado` | Sin `fin.saldo_inicial.cargar` |
| 422 | `fin.saldo_inicial.archivo_no_valido`, `.archivo_demasiado_grande` | Archivo, encabezado, columnas, filas o bytes |
| 422 | `fin.saldo_inicial.simulacion_requerida`, `.simulacion_obsoleta`, `.totales_requeridos`, `.totales_no_cuadran` | §3 y §6 |
| 422 | `fin.saldo_inicial.con_errores` | Aplicación con errores; trae `cargaId` y los primeros 100 |
| 422 | `fin.saldo_inicial.con_aplicaciones` | Reversa de algo ya tocado |
| 409 | `fin.saldo_inicial.transicion_invalida` | Revertir una carga no `aplicada` o un documento que no es saldo inicial o ya está cancelado |
| 428 | `requiere-autorizacion` | Reversa (§7) |

Por fila: `core.datos_invalidos` (fechas, importes, enumerados, largos), `fin.saldo_inicial.cliente_no_encontrado`, `.cliente_ambiguo` (el identificador fiscal es de dos fichas), `fin.credito.cliente_no_valido` (sin rol cliente o público en general), `.fecha_posterior_al_corte`, `.vence_anterior`, `.referencia_repetida` (en el archivo), `.ya_cargado`. El mensaje cita fila y columna; no repite identificadores fiscales.

## 9. Pantalla

En `app/credito`: «Saldos iniciales», asistente igual al de existencia inicial (`app/inventarios/apertura.ts`): plantilla, fecha de corte, archivo, simular, totales y resumen por cliente, errores y advertencias paginados, captura de los dos totales de control y aplicar (habilitado solo tras simular sin errores). Lista de cargas con su detalle y la acción «Revertir» cuando `acciones` la incluye. En el estado de cuenta y en «Por cobrar», marca «Saldo inicial» y la referencia. Teclado completo según el Design System.

## 10. Casos de prueba propuestos

Datos sintéticos generados por la prueba. Compleja (dinero, DEC-104): integración .NET obligatoria; mutaciones (DEC-110).

| # | Caso | Resultado esperado |
|---|---|---|
| 1 | Plantilla | Solo encabezados, con BOM, en el orden de §4 |
| 2 | Simular archivo correcto con 3 clientes, cargos y un saldo a favor | Totales y resumen; cero filas en `fin_documento_cobrar`, `fin_saldo_favor`, bitácora y eventos |
| 3 | Aplicar sin huella, con otro archivo, sin totales, con total distinto por 0.01 | 422 del código que corresponde; nada escrito |
| 4 | Aplicar correcto | Documentos con `origen_tipo` saldo inicial, `documento_venta_id` nulo, `folio` = referencia; saldos a favor; eventos en la misma transacción; bitácora una por carga |
| 5 | Una fila con error entre 1,000 correctas | Nada escrito; carga `fallida` con la fila señalada |
| 6 | Misma referencia del mismo cliente dos veces en el archivo; y ya cargada viva | `referencia_repetida`; `ya_cargado` |
| 7 | Abono por caja sin `aplicaciones` a un cliente con saldo inicial y una venta a crédito más nueva | Se aplica primero al de `vence` más antiguo (AC-FIN-03 por antigüedad) |
| 8 | Saldo inicial vencido más `fin.dias_gracia` | Venta a crédito con 428 `fin.credito.autorizar_excedente`; la tarea diaria publica `fin.credito.bloqueado` una vez |
| 9 | Cliente con límite 1,000.00 y saldo inicial 1,500.00 | Advertencia; aplicado; línea `excedido`; `disponible` 0 |
| 10 | Cliente sin línea | Advertencia; puede abonar; venta a crédito `fin.credito.sin_linea` |
| 11 | Público en general, sin rol cliente, cliente de otra empresa | Error de fila; 404 al consultar carga ajena |
| 12 | Venta a crédito del mismo cliente concurrente con la carga | Se serializan por el candado; suma de saldos correcta; sin interbloqueo |
| 13 | Reversa de carga intacta | 428; con autorización, documentos `cancelado`, saldos a favor agotados, carga `revertida`; eventos |
| 14 | Reversa con un abono aplicado | 422 `con_aplicaciones`; tras revertir el abono, procede |
| 15 | Reversa de un documento y recarga de la misma referencia | Procede; el nuevo vive, el anterior queda cancelado |
| 16 | Misma `Idempotency-Key` y cuerpo / otro cuerpo; mismo `operacionId` con otra clave | Respuesta guardada / 422 / 409 |
| 17 | Verificación diaria y `verificar-datos` después de 13 y 15 | Cero diferencias |
| 18 | Venta a crédito, devolución y cancelación siguen igual (regresión de `ICredito` con `documento_venta_id` nulo en otras filas) | Pruebas actuales de FIN, VEN y POS en verde |
| 19 | 5,000 filas sobre una base con volumen de cartera | Tiempo registrado; sin bloqueos largos a otras cajas (P10) |

**Mutaciones que deben morir:** quitar la comprobación de totales; aplicar con una fila en error; omitir el candado del cliente; permitir revertir con aplicaciones vigentes; tomar empresa del cuerpo; contar un saldo inicial fuera del bloqueo por vencido.

## 11. Fichas de iteración propuestas

Número, programador y fecha los asigna el coordinador. Ambas **complejas** (dinero). Antes: aprobación de este borrador como enmienda de SPEC-FIN-001 y respuesta a P1 a P10.

### Ficha FIN-SI-1 — Servidor de saldos iniciales

- **Objetivo:** cargar, conciliar y revertir saldos iniciales por la API, con el libro de FIN intacto.
- **Archivos a crear:** `refaccionarias-platform/database/migrations/fin/0003_saldos_iniciales.sql`; `src/backend/Modulos/Finanzas/Finanzas.Aplicacion/SaldosIniciales.cs` (lectura CSV propia, copiada del patrón de `Inventarios.Aplicacion/Apertura.cs`: un módulo no usa la aplicación de otro); `Finanzas.Api/RutasDeSaldosIniciales.cs`; `src/backend/Pruebas/Integracion/Finanzas/SaldosInicialesPruebas.cs`.
- **Archivos a modificar:** `Finanzas.Aplicacion/Libro.cs` (registro del documento con `DocumentoVentaId` nulo y origen), `Credito.cs` (insertar `origen_tipo` explícito), `Consultas.cs` (origen y referencia en documento y estado de cuenta), `VerificacionDeDatos.cs` y `Tareas.cs` (comprobaciones de §6), `Comun.cs` si ahí viven los eventos; `Finanzas.Contratos/DeclaracionFinanzas.cs` (permisos, eventos y versión), `TablasDeFinanzas.cs`; `Finanzas.Dominio/ErroresFinanzas.cs`; `Finanzas.Api/FinanzasModulo.cs`, `TiposDeMotivoDeFinanzas.cs`; cuentas de arquitectura (`Pruebas/Arquitectura/Cuentas/`, `PermisosDeclaradosPruebas.cs`, `DeclaracionDeTablasPruebas.cs` si cuentan tablas o rutas); `Modulos/Finanzas/LEEME.md`.
- **Documentación (al cierre):** SPEC-FIN-001 (enmienda), `04-architecture/catalogo-api.md` (rutas, errores, versión del evento), `05-data-model/catalogo-tablas.md` y `diccionario-datos.md`, `permisos.md`.
- **Migración compartida:** `fin/0003` es la única; nadie más debe tener reservado `database/migrations/fin/`.
- **Pruebas:** casos 2 a 19; integración filtrada a `Finanzas` y una corrida de `Ventas` y `Caja` por la regresión del caso 18, dentro de los 10 minutos.
- **Espera:** que ninguna iteración abierta tenga `Modulos/Finanzas` (hoy IT-144 solo crea pruebas en `Integracion/Finanzas`: disjunto si no toca `EscenarioFinanzas.cs`).

### Ficha FIN-SI-2 — Pantalla de saldos iniciales

- **Objetivo:** asistente de carga, lista y detalle con reversa; marca de saldo inicial en estado de cuenta y por cobrar.
- **Archivos a crear:** `src/frontend/aplicacion/src/app/credito/saldos-iniciales.ts` y `saldos-iniciales.spec.ts`, `saldo-inicial-detalle.ts` y su spec.
- **Archivos a modificar:** `app/credito/rutas.ts`, `rutas.spec.ts`, `permisos.ts`, `comun-fin.ts`, `estado-cuenta.ts`, `por-cobrar.ts`, `datos-de-prueba.ts`; el menú solo si la entrada no se arma desde `rutas.ts`.
- **Contrato antes de programar** (L5): el de §3, congelado al aprobar; puede ir en paralelo con FIN-SI-1 sobre un simulador de respuestas, como en IT-030.

## 12. Preguntas para el dueño

| # | Pregunta | Recomendación |
|---|---|---|
| P1 | ¿Cómo se guarda un saldo que no viene de una venta? | Opción A de §2: el mismo documento por cobrar, con origen «saldo inicial». Así cobra, bloquea y aparece igual que una venta a crédito |
| P2 | ¿Un saldo por documento anterior o uno por cliente? | Por documento anterior: conserva vencimientos, el bloqueo por vencido y el abono por antigüedad. Quien solo tenga el total por cliente pone una fila por cliente con su fecha y vencimiento |
| P3 | ¿Se cargan saldos a favor? | Sí, en el mismo archivo (`tipo = favor`): sin ellos un cliente pierde dinero a su favor al cambiar de sistema |
| P4 | ¿Con qué se reconoce al cliente en el archivo? | La `clave_externa` del borrador de importación de terceros (P15 de ese borrador); si no se aprueba, el identificador fiscal no genérico. Por eso esta carga va **después** de la de clientes |
| P5 | ¿La carga asigna límites y plazos? | No: N1 de SPEC-FIN-001 dice que los asigna una persona, uno por uno. Si son muchos, pedir aparte una carga de líneas |
| P6 | ¿Si falta el vencimiento, se calcula con el plazo de la línea? | No: se exige `vence`. Calcularlo inventaría un dato y podría bloquear o desbloquear clientes por error |
| P7 | ¿Volver a cargar el mismo archivo es inofensivo? | No: es error por documento ya cargado. La corrección es reversa y carga nueva |
| P8 | ¿Se guarda el importe original y lo ya abonado en el sistema anterior? | No: solo el saldo pendiente a la fecha de corte. El historial anterior se consulta en el sistema anterior |
| P9 | ¿Quién carga y quién autoriza una reversa? | Carga: permiso nuevo `fin.saldo_inicial.cargar`, solo «Administrador de empresa». Reversa: permiso nuevo `fin.saldo_inicial.autorizar_reversa` para gerente y administrador. Motivos de reversa: los da el negocio |
| P10 | ¿Cuántos documentos hay? | Dato del negocio (no va al repositorio). Se proponen 5,000 filas por archivo, siempre en la petición; con más, varios archivos. Medir con volumen (caso 19) |
| P11 | ¿Se carga antes de abrir o se admite con la operación andando? | Se admite en cualquier momento, con la advertencia `cliente_con_movimientos`. Recomendado: cargar el día de corte, antes de la primera venta a crédito |

**Técnicas (coordinador):** T1 versión del evento `fin.documento_cobrar.registrado` y qué hace el central (V1) con un documento sin venta; T2 si el lector CSV se copia en FIN o se mueve a `Compartido` (la copia evita tocar un archivo compartido); T3 `ConsultasCarteraParaReportes.cs` de REP no distingue origen: confirmar que los reportes de cartera deben sumarlos (recomendación: sí, con columna de origen).

## 13. Lo que habría que actualizar si se aprueba

SPEC-FIN-001 (§4, §5.1, N3 y pregunta 2), `catalogo-api.md`, `catalogo-tablas.md`, `diccionario-datos.md`, `permisos.md`, `checklist-liberacion.md` 8.4 (cómo se concilia), un requisito o criterio de aceptación propio (hoy solo FR-FIN-003 lo cubre de forma indirecta) y el registro de decisiones.
