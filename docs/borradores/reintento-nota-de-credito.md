# Reintento de una nota de crédito rechazada o descartada — contrato propuesto

| | |
|---|---|
| Estado | **Aprobado** el 2026-12-04 (DEC-195) e incorporado como enmienda a SPEC-FIS-001 (SC-020); vale la enmienda |
| Módulo | FIS |
| Base | Pregunta 30 de `docs/huecos-pos-2026-12-03.md`; SPEC-FIS-001 §6.1 puntos 4 (estados), 5 (tablas), 6 (rutas y `acciones`), 8 (cola), 13 (nota de crédito) y §8 («rechazo por datos: no se reintenta; se corrige y se vuelve a solicitar»); BR-FIS-003; F13 y DEC-179 |
| Fecha | 2026-12-04 |

Todo es propuesta. (P*n*) remite a §9. No se fija ningún valor del contador (F13 sigue [CONT]) ni se supone un PAC.

## 1. El hueco

- La nota de crédito (egreso) **nace sola**: la tarea `EmisionDeNotasDeCredito` crea un egreso por devolución de un documento amparado por un comprobante `timbrado` (punto 13).
- Si ese egreso termina `rechazado` (el PAC lo rechazó por sus datos) o `descartado` (una persona lo retiró antes de enviarse), `fis_comprobante_documento.activo` pasa a 0 y la llave `devolucion_activa` queda libre. Pero la tarea **excluye toda devolución que ya tenga una fila `papel = 'corrige'`, viva o no** (`CandidatasAsync`, `Fiscal.Aplicacion/NotasDeCredito/EmisionDeNotasDeCredito.cs`, l. 219-228). Resultado: la devolución se queda sin nota de crédito para siempre. La revisión diaria lo detecta (devuelto contra egresos vivos) y solo lo deja en la bitácora de tareas.
- §8 dice «se corrige y se vuelve a solicitar», pero ninguna ruta permite solicitar un egreso: `POST /comprobantes` es solo de ingreso.
- BR-FIS-003 exige que la devolución facturada genere nota de crédito. Hoy un solo rechazo la incumple sin salida.

## 2. Propuesta

**Una ruta de reintento con permiso, sobre el egreso fallido, que arma un egreso nuevo con la configuración vigente.** No se repite de forma automática (P1): un rechazo por datos se repetiría idéntico hasta corregir la causa, y repetir sin una persona gasta timbres y esconde el problema.

### 2.1 Ruta

`POST /api/v1/fis/comprobantes/{id}/reintentar` — permiso `fis.factura.emitir` (P2). Idempotente.

- **Cuerpo:** `{ comprobanteId, motivo, version }`. `comprobanteId` es el identificador del egreso nuevo, generado por la terminal (UUID versión 7, como en `POST /comprobantes`). `motivo` de 1 a 300 caracteres: qué se corrigió. `version` es la del egreso fallido.
- **201** con `Location` y el egreso nuevo en `pendiente`. No espera al PAC: entra a la cola como cualquier comprobante.
- **200** `{ yaExistia: true, comprobante }` con el mismo `comprobanteId` (respuesta perdida), con cualquier clave.
- Empresa y sucursal de la sesión; un comprobante ajeno es 404 `core.no_existe`.

### 2.2 Cuándo se admite

1. El comprobante `{id}` es `tipo = 'egreso'`, con estado `rechazado` o `descartado` (P3 sobre `cancelado`). Si no: 409 `fis.comprobante.transicion_no_valida`.
2. Es el **último intento** de su devolución: no tiene ya un reintento (columna `reintento_de_id`, §3). Si lo tiene: 409 `fis.nota_credito.ya_reintentada` con el reintento al nivel del error (se reintenta el último, no uno viejo).
3. La devolución **no tiene otro egreso vivo**: si lo tiene, 409 `fis.nota_credito.ya_viva` con el comprobante. Lo sostiene la llave única `devolucion_activa` aunque dos personas reintenten a la vez.
4. Se cumplen las mismas condiciones con que la tarea emite (punto 13). Si alguna falta, **no se guarda nada** y se responde 422 `fis.nota_credito.en_espera` con `motivo` al nivel del error:

| `motivo` | Cuándo | Qué hacer (texto para la pantalla) |
|---|---|---|
| `facturaNoTimbrada` | La factura o global que ampara el documento no está `timbrado` | Esperar el timbrado |
| `cancelacionEnCurso` / `sustitucionEnCurso` | La base tiene una cancelación o un sustituto vivo | Esperar su resultado |
| `configuracionIncompleta` | Falta alguno de los tres valores de F13 | El contador fija tipo de relación, uso y forma |
| `formaNoDefinida` | Factura no pagada sin forma (F13) | Igual |
| `topeExcedido` | Los egresos vivos más este pasan del total amparado | Revisar las notas vivas del documento |
| `importeCero` | La devolución vale 0.00 (DEC-179) | Ninguna, hasta que el contador decida |
| `clavesIncompletas` | Falta clave, unidad o impuesto de alguna línea | Completar claves |
| `preparacion` | Emisor, certificado, catálogo o proveedor no listos | Los `faltantes` de `GET /preparacion` |

5. La categoría del rechazo no impide reintentar: es la persona quien dice que ya corrigió la causa (P4).

### 2.3 Efecto (una transacción, sin llamar al PAC)

- Se arma y se sella el egreso **con los datos vigentes** (receptor y relación tomados de la factura, como en el punto 13; claves, correspondencias, F13, certificado y catálogo del momento). Mismo armado que la tarea: no hay un segundo camino de armado.
- Folio interno nuevo de la serie `fis.egreso` (un hueco por rechazo o descarte es válido, T4).
- Filas: `fis_comprobante` con `reintento_de_id = {id}`; `fis_comprobante_documento` con `papel = 'corrige'`, la misma `devolucion_id` y `activo = 1`; conceptos, impuestos, XML sellado; entrada `timbrar` en `fis_cola`; `fis_bitacora` con `operacion: "reintentar"` y el motivo; bitácora de CORE (acción sensible, BR-CORE-003).
- Evento `fis.comprobante.registrado` del egreso nuevo, en la misma transacción, con `reintentoDeId` (campo nuevo, aditivo).
- La carrera con «Cancelar» y «Sustituir» de la base se resuelve igual que en la tarea (relectura con bloqueo compartido de la factura; si ya no está `timbrado` o tiene sustituto vivo, se revierte todo y responde `en_espera`).
- El egreso fallido **no cambia**: sigue `rechazado` o `descartado`, con su motivo.

### 2.4 `acciones` y consulta

- `acciones` del comprobante agrega `reintentar` cuando: tipo `egreso`, estado `rechazado` o `descartado`, sin reintento propio, sin egreso vivo de la misma devolución y el usuario tiene `fis.factura.emitir`. Es una ayuda para la pantalla; la ruta vuelve a comprobar todo.
- El detalle del comprobante agrega `reintentoDe?: { id, folio, estado }` y `reintentadoPor?: { id, folio, estado }`.
- `GET /comprobantes` admite `reintentable=true`: egresos con la acción disponible. Sirve de bandeja de «notas por rehacer».
- La revisión diaria agrega a su texto cuántas devoluciones tienen diferencia y cuántas son reintentables.
- La tarea automática **no cambia**: sigue sin tocar devoluciones con alguna fila `corrige`.

## 3. Modelo de datos

Migración `fis/0006_reintento_de_nota_de_credito.sql`:

- `fis_comprobante.reintento_de_id BINARY(16) NULL`, llave a `fis_comprobante (id)`, índice, y **única**: un fallido tiene a lo más un reintento. Verificación: `reintento_de_id IS NULL OR tipo = 'egreso'`.
- Sin tablas nuevas. `devolucion_activa` (de `fis/0002`) ya impide dos egresos vivos por devolución.
- La declaración de tablas no cambia de privilegios (L I A ya en `fis_comprobante`).

## 4. Errores

| HTTP | Código | Cuándo |
|---|---|---|
| 403 | `core.permiso.denegado`, `core.modulo.deshabilitado` | Sin `fis.factura.emitir`; FIS apagado |
| 404 | `core.no_existe` | Comprobante ajeno o inexistente |
| 409 | `core.version_obsoleta` | `version` distinta |
| 409 | `fis.comprobante.transicion_no_valida` | No es egreso o su estado no admite reintento |
| 409 | `fis.nota_credito.ya_reintentada`, `fis.nota_credito.ya_viva` | §2.2 puntos 2 y 3 |
| 409 | `fis.comprobante.ya_registrado` | `comprobanteId` repetido con otros datos |
| 422 | `core.datos_invalidos` | Falta motivo o es largo |
| 422 | `fis.nota_credito.en_espera` | §2.2 punto 4, con `motivo` |
| 422 | `fis.emisor.incompleto`, `fis.certificado.no_disponible`, `fis.proveedor.no_configurado`, `fis.catalogo.no_cargado` | Falta preparación, con `faltantes` |

## 5. Pantalla

En `app/fiscal`: en el detalle de un egreso con la acción `reintentar`, el botón «Volver a emitir la nota de crédito», que abre un diálogo con el rechazo en palabras («qué pasó» y «qué hacer», punto 17), el campo de motivo y la confirmación. Con `en_espera`, el diálogo muestra el `motivo` traducido y no deja confirmar. En la lista de comprobantes, el filtro «Notas por rehacer» (`reintentable=true`). Teclado completo según el Design System.

## 6. Casos de prueba propuestos

Con el adaptador simulado (punto 8) y datos ficticios generados por la prueba. **Compleja** (facturación, DEC-104): integración .NET; segunda revisión con Opus por ser facturación (DEC-170).

| # | Caso | Resultado esperado |
|---|---|---|
| 1 | Egreso rechazado por el simulador (categoría `concepto`); se corrige la clave y se reintenta | 201; egreso nuevo `pendiente` con `reintento_de_id`; timbra; revisión diaria sin diferencia |
| 2 | Egreso descartado y reintentado | Igual que 1 |
| 3 | La tarea corre varias veces después del rechazo | No crea ningún egreso por su cuenta (sin repetición automática) |
| 4 | Dos reintentos simultáneos del mismo fallido, con distinto `comprobanteId` | Uno 201; el otro 409 `ya_reintentada` o `ya_viva`; un solo egreso vivo |
| 5 | Reintentar un reintento que también se rechazó | Procede sobre el último; sobre el primero, 409 `ya_reintentada` |
| 6 | Mismo `comprobanteId` y clave / otra clave | 200 `yaExistia` en ambos; sin segundo egreso |
| 7 | Factura base con cancelación en curso o sustituto vivo | 422 `en_espera` con su motivo; nada escrito, sin folio consumido |
| 8 | F13 sin uno de sus tres valores | 422 `en_espera`, `configuracionIncompleta` |
| 9 | Egreso `timbrado`, `pendiente`, `porConfirmar` o un ingreso | 409 `transicion_no_valida` |
| 10 | Sin `fis.factura.emitir`; comprobante de otra sucursal | 403; 404 |
| 11 | Carrera: reintento contra «Cancelar» de la factura base | O el egreso nace y la cancelación ve `con_relacionados`, o el reintento responde `en_espera`; nunca un egreso relacionado con una factura cancelada |
| 12 | Devolución de una venta en la global (F6) | El reintento arma el egreso al público en general relacionado con la global, como la tarea |
| 13 | Evento y bitácoras | `fis.comprobante.registrado` con `reintentoDeId` en la misma transacción; `fis_bitacora` y bitácora de CORE con el motivo |
| 14 | `acciones` y `reintentable=true` | Solo en los egresos de §2.4 |

**Mutaciones que deben morir:** quitar la comprobación de egreso vivo (depender solo de la llave); permitir reintentar `cancelado` o `timbrado`; omitir la relectura con bloqueo de la factura base; dejar que la tarea tome devoluciones con egreso inactivo; no exigir el permiso.

## 7. Ficha de iteración propuesta

Número y programador los asigna el coordinador. **Compleja.**

### Ficha FIS-NC-1 — Reintento de nota de crédito (servidor y pantalla)

- **Objetivo:** una devolución cuyo egreso se rechazó o se descartó puede volver a tener nota de crédito por decisión de una persona con permiso.
- **Archivos a crear:** `refaccionarias-platform/database/migrations/fis/0006_reintento_de_nota_de_credito.sql`; `src/backend/Modulos/Fiscal/Fiscal.Aplicacion/NotasDeCredito/ReintentarNotaDeCredito.cs`; `src/backend/Pruebas/Integracion/Fiscal/ReintentoDeNotaDeCreditoPruebas.cs`; `src/frontend/aplicacion/src/app/fiscal/reintentar-nota.ts` y `reintentar-nota.spec.ts`.
- **Archivos a modificar:** `Fiscal.Aplicacion/NotasDeCredito/EmisionDeNotasDeCredito.cs` (que `EmitirAsync` devuelva **por qué** espera en lugar de un `EnEspera` mudo, y que se pueda llamar desde la ruta con sesión; la tarea sigue igual), `Fiscal.Aplicacion/Comprobantes/AccionesDelComprobante.cs` (acción y situación), `Comprobantes/LecturaDeComprobantes.cs` (`reintentoDe`, `reintentadoPor`, filtro `reintentable`), `Fiscal.Aplicacion/ErroresFiscales.cs`, `Fiscal.Api/RutasDeFiscal.cs`, `Fiscal.Api/FiscalModulo.cs` si registra el caso de uso, `Fiscal.Contratos/DeclaracionFiscal.cs` (evento con el campo nuevo), `Pruebas/Integracion/Fiscal/EscenarioFiscal.cs` solo si hace falta un ayudante (preferible no tocarlo); `app/fiscal/comprobante-panel.ts`, `comprobante-comun.ts`, `facturas.ts` (filtro); `Modulos/Fiscal/LEEME.md`.
- **Documentación (al cierre):** SPEC-FIS-001 (§6.1 puntos 5, 6 y 13; §8) como precisión, `catalogo-api.md`, `catalogo-tablas.md` si lista columnas.
- **Pruebas:** casos 1 a 14; integración filtrada a `Fiscal`.
- **Espera:** IT-149 e IT-152 tienen reservado `Modulos/Fiscal`; IT-148 tiene `app/fiscal`. Se lanza cuando se integren. Si se quiere en paralelo, dividir en servidor (tras IT-152) y pantalla (tras IT-148).

## 8. Fuera de alcance

Reintento automático; reintentar facturas de ingreso o globales rechazadas (ya tienen camino: la siguiente factura arrastra las devoluciones o se vuelve a facturar con `POST /comprobantes`); cambiar receptor o relación del egreso (son los de la factura, punto 13); notas de crédito que no vienen de una devolución.

## 9. Preguntas para el dueño

| # | Pregunta | Recomendación |
|---|---|---|
| P1 | ¿Repetir sola la nota rechazada o que lo pida una persona? | Una persona, con permiso y motivo: un rechazo por datos se repetiría igual hasta corregir la causa |
| P2 | ¿Qué permiso? | `fis.factura.emitir`, el mismo de facturar y descartar; sin autorización, porque emitir la nota es obligación (BR-FIS-003), no excepción a una política |
| P3 | ¿Y un egreso **cancelado** (motivo 02, emitido por error)? | Incluirlo también: si se canceló por error, la devolución sigue sin nota válida. Confirmar con el contador antes de encender facturación |
| P4 | ¿Se bloquea el reintento según la categoría del rechazo? | No: quien reintenta declara qué corrigió en el motivo. Si se rechaza otra vez, queda otro intento visible |
| P5 | ¿Se avisa de las notas pendientes de rehacer? | Sí, con el filtro de la lista y en el texto de la revisión diaria. Un aviso en `GET /preparacion` (como `fis.cola.requiere_atencion`) se puede sumar si el negocio lo pide |
