# SPEC-TAL-002 — Diagnóstico, presupuesto y autorización

| | |
|---|---|
| Módulo | TAL (usa VEN e INV por contrato) |
| Entrega | E2 |
| Estado | **Aprobada** (Ortega, 2026-12-03, DEC-182); construcción iniciada solo con los contratos |
| Depende de | SPEC-TAL-001, SPEC-VEN-001 (cálculo de precio), SPEC-INV-001 (reservas), SPEC-CAT-001 (servicios) |
| Decisiones | DEC-050, DEC-209 |

**Dependencia agregada (DEC-209, D20):** el cargo por diagnóstico y cualquier renglón de materiales usan el tipo «concepto» de CAT, que habilita OC-33 antes de OC-11.

## 1. Objetivo

Que ningún trabajo se ejecute ni ninguna refacción se surta sin que el cliente lo haya autorizado, y que quede evidencia de qué autorizó, cuándo, por qué medio y sobre qué versión del presupuesto.

## 2. Alcance

Incluye: hallazgos de inspección y diagnóstico; recomendaciones; líneas de la orden; mano de obra de catálogo y libre; presupuesto con versiones; presentación; autorización total, parcial y rechazo; reserva de refacciones autorizadas; presupuesto complementario por trabajo adicional.

No incluye: aprobación remota por liga (V1); catálogo de fallas (V2); servicios de terceros (V1).

## 3. Requisitos, reglas e historias

| Tipo | Identificadores |
|---|---|
| Requisitos | FR-TAL-015, 016, 018 a 020, 022, 023, 029, 031 |
| Reglas | BR-TAL-003, 004, 005, 006, 014, 019; BR-VEN-004, 005 |
| Historias | US-TAL-005 a 009, 017 |
| Casos de uso | UC-TAL-03, 04, 11 |
| Criterios de aceptación | AC-TAL-04, 05, 15, 16, 17; CP-TAL-55 a 59 |

## 4. Entidades y modelo de datos

`tal_hallazgo`, `tal_orden_linea`, `tal_presupuesto`, `tal_presupuesto_linea`, `tal_autorizacion`, `tal_autorizacion_linea`. Diccionario de datos §15 y §16.

| Tabla | Columnas propias |
|---|---|
| `tal_hallazgo` | `orden_id`, `descripcion`, `gravedad` (baja, media, alta), `clase` (necesario, recomendación), `estado`, `registro_id` |
| `tal_presupuesto` | `orden_id`, `version`, `es_complementario`, `estado`, `vigente_hasta`, `subtotal`, `descuento`, `impuestos`, `total`, `enviado_en` |
| `tal_presupuesto_linea` | `presupuesto_id`, `orden_linea_id`, `cantidad`, `precio_aplicado`, `descuento_porcentaje`, `importe` — copia inmutable de cómo estaba la línea en esa versión |
| `tal_autorizacion_linea` | `autorizacion_id`, `orden_linea_id`, `decision`, `cantidad_autorizada` |

Relación entre línea y versión: la línea de la orden es el registro vivo; cada versión del presupuesto guarda una copia de las líneas que la formaban. La autorización apunta a la versión y a las líneas.

## 5. Contratos

### 5.1 API

| Operación | Ruta | Permiso |
|---|---|---|
| Hallazgos | `POST`, `GET`, `PUT /tal/ordenes/{id}/hallazgos` | `tal.diagnostico.registrar` |
| Líneas en borrador | `POST`, `PUT`, `DELETE /tal/ordenes/{id}/lineas` | `tal.presupuesto.elaborar` |
| Nueva versión del presupuesto | `POST /tal/ordenes/{id}/presupuestos` | `tal.presupuesto.elaborar` |
| Presentar o enviar | `POST /tal/ordenes/{id}/presupuestos/{version}/enviar` | `tal.presupuesto.elaborar` |
| Imprimir | `GET /tal/ordenes/{id}/presupuestos/{version}/pdf` | `tal.orden.consultar` |
| Registrar autorización | `POST /tal/ordenes/{id}/autorizaciones` | `tal.presupuesto.registrar_autorizacion` |

El contrato de la autorización está en `04-architecture/catalogo-api.md` §6.

### 5.2 Contratos internos usados

| Módulo | Operación | Para |
|---|---|---|
| VEN | Calcular precio, descuento e impuestos para un cliente y unas líneas | Que el presupuesto use las mismas reglas que una venta (BR-VEN-004) |
| CAT | Servicio con precio y precio mínimo; equivalencias | Mano de obra y sustitutos |
| INV | Disponible; reservar | Mostrar existencia y reservar al autorizar |
| CORE | Autorización de excepción | Mano de obra bajo el precio mínimo |

## 6. Flujos

### 6.1 Contrato detallado para construir

Usa el «Modelo común de la orden» de SPEC-TAL-001 (estados, líneas, presupuesto, autorización, bloqueos) y las reglas comunes de su §6.1 (errores, permisos, archivos, estilo), sin repetirlos. **Donde difiera de §4, §5, §7, §8 o §11, prevalece esta sección.** Mientras una duda siga abierta, rige su recomendación, salvo donde diga «no se construye». Dudas al final (N = de negocio, T = técnica).

#### 1. Permisos y parámetros

| Permiso | Roles de origen | Qué permite aquí |
|---|---|---|
| `tal.diagnostico.registrar` | Jefe, Mecánico | Hallazgos; el mecánico, solo en órdenes con asignación vigente |
| `tal.presupuesto.elaborar` | Gerente, Asesor, Jefe | Borradores, líneas, enviar, descartar |
| `tal.presupuesto.registrar_autorizacion` | Gerente, Asesor, Jefe | Registrar y corregir la decisión del cliente |
| `tal.mano_obra.precio_bajo_minimo.autorizar` (admite límite, porcentaje) | Administrador y Gerente sin límite; Jefe con límite 0 hasta que el negocio dé la cifra | Autorizar mano de obra bajo el mínimo |
| `ven.descuento.manual`, `ven.descuento.autorizar`, `ven.margen.autorizar` | Los de VEN; Asesor con límite 0 en el primero | Descuento a mano y margen, con las reglas de VEN |

| Parámetro (`core_parametro_definicion`) | Nivel | Por omisión |
|---|---|---|
| `tal.presupuesto_vigencia_dias` (entero como texto, 1 a 365; cuenta hoy como primer día, igual que la cotización) | Empresa, sucursal | Vacío: sin él no se envía (422 `tal.presupuesto.vigencia_no_configurada`) |
| `tal.autorizacion_exigir_firma` | Empresa, sucursal | `true` |
| `tal.autorizacion_medios` (texto, claves separadas por coma) | Empresa | `presencial,telefono,mensaje` |
| `tal.almacen_surtido` | Sucursal | Vacío: se usa `ven.almacen_venta` y, si tampoco está, `IAlmacenes.UnicoVendibleAsync`; sin ninguno, 422 `tal.almacen.no_definido` |
| `tal.concepto_mano_obra_libre` | Empresa | Vacío: sin él no hay mano de obra libre (422 `tal.linea.mano_obra_libre_no_configurada`) |
| `tal.diagnostico_cobrar_al_rechazar` y `tal.concepto_diagnostico` | Empresa, sucursal | `false` y vacío |

#### 2. Tabla propia

**`tal_hallazgo`** (S; operar: leer, insertar, actualizar): `orden_id`, `numero`, `descripcion VARCHAR(1000)`, `gravedad` (`baja`, `media`, `alta`; nula si nació de un rechazo), `clase` (`necesario`, `recomendacion`), `origen` (`diagnostico`, `rechazo`), `estado` (`abierto`, `atendido`, `descartado`), `motivo_descarte VARCHAR(300)`, `registro_id`, `atendido_orden_id`. Única `(orden_id, numero)`; índice `(empresa_id, estado, clase, creado_en)`. Las recomendaciones pendientes de una unidad son los hallazgos `recomendacion` y `abierto` de sus órdenes: **una sola lista**, también para lo que el cliente rechazó.

Las demás tablas están en el modelo común D. Migración propia de TAL, después de la de técnicos: `tal_hallazgo`, presupuesto, autorización, llaves que cierran el ciclo entre línea y presupuesto, y parámetros.

#### 3. Precio e impuestos: los calcula VEN

TAL no suma, no redondea y no aplica impuestos ni descuentos: envía líneas a VEN y guarda lo que responde. `ICalculoPrecios` no basta: exige `ven.precio.modificar` para un precio a mano y pide `ven.precio.autorizar` si difiere de la lista, cuando BR-TAL-014 solo pide autorización **bajo el mínimo**; y no recalcula con precios ya autorizados. Contrato nuevo, en `Ventas.Contratos`, sin nada de taller:

```csharp
/// Cálculo para un documento de otro módulo. Solo lectura; nunca lanza RequiereAutorizacionException.
public interface ICalculoPorOrigen
{
    Task<Resultado<CalculoDePrecios>> CalcularAsync(CalcularPorOrigenPeticion peticion, CancellationToken cancelacion);
}

public sealed record CalcularPorOrigenPeticion(Guid ClienteId, IReadOnlyList<LineaPorCalcularDeOrigen> Lineas, bool IncluirExistencia);

// Exactamente una forma: de lista (con DescuentoManual opcional), con PrecioConvenido o con Firme.
public sealed record LineaPorCalcularDeOrigen(
    Guid LineaId, Guid ConceptoId, decimal Cantidad, Guid? AlmacenId, decimal? DescuentoManual, decimal? PrecioConvenido, CopiaFirme? Firme);

// Lo ya decidido y guardado: se recalcula la cantidad con esto, aunque el catálogo haya cambiado.
public sealed record CopiaFirme(
    Guid ListaPrecioId, decimal PrecioLista, decimal? PrecioConvenido, string DescuentoTipo, decimal DescuentoPorcentaje,
    bool PreciosConImpuesto, IReadOnlyList<ImpuestoFirme> Impuestos);

public sealed record ImpuestoFirme(string Clave, string Nombre, decimal Tasa);
```

| Forma | Cuándo la usa TAL | Qué hace VEN |
|---|---|---|
| De lista | Refacción, concepto y servicio de catálogo sin precio capturado | El algoritmo de la venta: lista del cliente, un solo descuento, el mayor (BR-VEN-004), límites y margen en `RequiereAutorizacion` |
| Precio convenido | Mano de obra con precio capturado, de catálogo o libre | Sustituye al de lista y excluye descuentos. No pide `ven.precio.modificar` ni su autorización: **de la política de ese precio responde el módulo que llama.** Solo para conceptos sin existencias; con un producto, 422 `ven.calculo.precio_convenido_no_valido`. No exige precio de lista vigente |
| Firme | Total de lo autorizado y, en SPEC-TAL-004, lo que se cobra | El mismo algoritmo con la copia. Sin excepciones ni consulta de precios |

Es el cálculo que VEN ya hace por dentro con `LineaFirme` para cotizaciones (`CalcularPrecios.PrepararAsync`): se publica, no se escribe otro. Los errores de VEN (`ven.precio.sin_precio`, `ven.concepto.inactivo`, `BR-VEN-004`…) suben tal cual.

Los demás contratos que usa están en el modelo común F. La forma de los dos de CAT es esta:
- **`IServicios.ObtenerVariosAsync(empresaId, conceptoIds)`** (K4) → `{ conceptoId, precioMinimo?, duracionEstimadaMinutos? }`.
- **`IConceptos.ImpuestosAsync(empresaId, conceptoIds)`** (K5) → los impuestos vigentes por concepto; la usa VEN cuando no hay precio de lista.

#### 4. Rutas

| Operación | Ruta (bajo `/tal`) | Permiso |
|---|---|---|
| Hallazgos | `GET` (consultar), `POST`, `PUT /{hallazgoId}` en `/ordenes/{id}/hallazgos`; `POST …/{hallazgoId}/descartar` | `tal.diagnostico.registrar` |
| Atender una recomendación anterior | `POST /hallazgos/{hallazgoId}/atender` | `tal.presupuesto.elaborar` |
| Crear versión | `POST /ordenes/{id}/presupuestos` | `tal.presupuesto.elaborar` |
| Líneas del borrador | `POST /ordenes/{id}/lineas`; `PUT` y `DELETE /ordenes/{id}/lineas/{lineaId}` | `tal.presupuesto.elaborar` |
| Enviar, descartar | `POST /ordenes/{id}/presupuestos/{version}/enviar`, `/descartar` | `tal.presupuesto.elaborar` |
| Consultar, imprimir | `GET /ordenes/{id}/presupuestos`, `/{version}`, `/{version}/pdf` | `tal.importe.consultar` |
| Autorización del cliente | `GET` (consultar) y `POST /ordenes/{id}/autorizaciones` | `tal.presupuesto.registrar_autorizacion` |

**Hallazgos.** `{ hallazgoId, descripcion, gravedad, clase }`; `PUT` agrega `version` (de la orden). Las fotografías se suben después con entidad `tal_hallazgo` y `entidadId` = hallazgo. Estados de la orden: desde `enDiagnostico` hasta `enControlCalidad`, sin `rechazada`. Se edita mientras esté `abierto` y ninguna línea enviada lo cite: 409 `tal.hallazgo.ya_presupuestado`. «Descartar» pide motivo. «Atender» pide `{ ordenId }` de otra orden de la misma unidad y saca la recomendación del expediente. Un mecánico sin asignación vigente recibe 404. Sin hallazgos se puede presupuestar igual (UC-TAL-03 FA1).

**Objeto presupuesto** (`PresupuestoDetalle`): `{ id, version, esComplementario, estado, vencido, vigenteHasta, moneda, preciosConImpuesto, subtotal, descuentoTotal, impuestos, total, observaciones, lineas: [ LineaOrden ], advertencias, huella, enviadoEn, enviadoPor, ordenVersion }`. **`LineaOrden`:** `{ id, numero, tipo, libre, conceptoId, codigo, descripcion, unidad: { clave, nombre }, cantidades: { presupuestada, autorizada, consumida, noRequerida, cobrada, reservada, porSurtir }, estado, almacenId, existencia?: { disponible }, precioLista, precioConvenido, precioAplicado, descuento: { tipo, porcentaje, monto }, descuentoManual? (el capturado a mano, aunque haya ganado otro; IT-540), impuestos: [ … ], importe, tecnicoId, tiempoEstimadoMin, hallazgoId, compatibilidad, autorizacionesInternas: [ … ] }`. `reservada` y `porSurtir` son las del modelo común B; salen de INV al leer, con K2, y no se guardan. Nunca viaja costo ni margen.

**Crear versión:** `{ presupuestoId, esComplementario, version }`, 201 con el objeto en `borrador`.

| Estado de la orden | `esComplementario` | Qué contiene al nacer |
|---|---|---|
| `recibida` (con C1), `enDiagnostico` | `false` | Vacía |
| `presupuestada` | `false` | Las líneas de la versión enviada, que pasa a `reemplazado` **en ese momento** (CP-TAL-56): desde ahí no se puede autorizar |
| `rechazada` (con C2) | `false` | Las líneas rechazadas, otra vez `propuesta` |
| `autorizada`, `enProceso`, `enEsperaRefaccion` | `true` | Vacía; o las líneas del complementario enviado que sustituye. Enciende `complementarioPendiente` |

En otro estado, o con el indicador equivocado: 409 `tal.presupuesto.estado_no_valido`. Si ya hay un borrador: 409 `tal.presupuesto.borrador_abierto` con su `version`. Lo autorizado no se edita: todo cambio posterior es un complementario (BR-TAL-005).

**Líneas.** Cuerpo `{ lineaId, tipo, conceptoId?, descripcion?, cantidad, almacenId?, precioConvenido?, descuentoManual?, tecnicoId?, tiempoEstimadoMin?, hallazgoId?, version }`. Sin borrador: 409 `tal.presupuesto.sin_borrador`.

| `tipo` | Concepto de CAT | Precio |
|---|---|---|
| `refaccion` | `producto`, obligatorio | De lista, con `descuentoManual` opcional. `precioConvenido`: 422 `tal.linea.precio_no_admitido` |
| `manoObra` de catálogo | `servicio`, obligatorio; la descripción se puede precisar | De lista o `precioConvenido` (mayor que cero) |
| `manoObra` libre | Sin `conceptoId`: se usa el del parámetro | `descripcion` y `precioConvenido` obligatorios |
| `concepto` | `concepto`, obligatorio | De lista |

- Cada cambio **recalcula todo el borrador** con `ICalculoPorOrigen`, guarda las copias y devuelve el presupuesto completo. `DELETE` retira la línea (`cancelada`, «Retirada del presupuesto»); no hay borrado físico. Agregar dos veces el mismo servicio da dos líneas (AC-TAL-16).
- `almacenId` por omisión, el del parámetro; otro debe ser activo y de la sucursal (`IAlmacenes.ObtenerAsync`). La existencia es informativa y **no reserva** (BR-INV-010).
- Compatibilidad, solo con AUT y con vehículo en la unidad: `EvaluarVariosAsync`; se muestra y no impide nada. La búsqueda por vehículo usa las rutas de AUT.
- `tecnicoId` debe ser un técnico activo (SPEC-TAL-003).

**Enviar o presentar:** `{ totalEsperado, observaciones?, autorizacionId?, version }`, 200 con el presupuesto `enviado`. En una transacción:
1. Bloquea la orden; valida la transición (filas 3, 4 o 7; un complementario no la cambia) y, en el principal, la aceptación de la recepción o su motivo.
2. Al menos una línea (422 `tal.presupuesto.sin_lineas`) y vigencia configurada.
3. Recalcula con los precios de hoy. Si el total no es `totalEsperado`, 422 `tal.presupuesto.desactualizado` con `calculo`: nadie presenta un total que no vio.
4. **Mano de obra bajo el mínimo:** `precioAplicado < precioMinimo` de CAT, sea por precio capturado o por descuento. Acción `tal.mano_obra.precio_bajo_minimo.autorizar`, valor = mayor porcentaje por debajo del mínimo, unidad `Porcentaje`, límite del solicitante 0, motivo obligatorio. Sin mínimo en CAT no hay revisión.
5. **Excepciones de VEN:** lo que venga en `RequiereAutorizacion` de las líneas (`ven.descuento.autorizar`, `ven.margen.autorizar`).
6. Los pasos 4 y 5 piden **una autorización por tipo de excepción en todo el presupuesto**, de una en una (DEC-137), con documento `tal.presupuesto` y el identificador derivado de la huella de las líneas amparadas, el cliente y la versión (DEC-147): cambiar una cantidad o un precio amparado la invalida. Son `IAutorizaciones.ExigirAsync` de CORE, con el mismo orden de intentos que `ConfirmarVenta.ExigirAutorizacionesAsync`.
7. Copia inmutable de líneas, impuestos y autorizaciones internas; huella; `vigenteHasta` por la fecha local; estado de la orden; renglón, bitácora y evento.

«Enviar» no manda nada por correo ni mensajería (V1): deja el presupuesto listo para imprimirse, enseñarse o compartirse a mano. **Descartar:** `{ motivo, version }`, para un borrador o un complementario sin respuesta; sus líneas pasan a `cancelada` y apaga `complementarioPendiente`. El principal enviado no se descarta: 409 `tal.presupuesto.estado_no_valido`; se rechaza, se reemplaza o se cancela la orden. Sin respuesta no es rechazo: un rechazo lleva evidencia.

**Autorizar, en todo o en parte, o rechazar** (precisa `catalogo-api.md` §6): `{ autorizacionId, presupuestoVersion, presupuestoHuella, resultado, lineasAutorizadas: [id], lineasRechazadas: [id], autorizo, medio, evidenciaArchivoId?, observaciones?, corrigeId?, motivoCorreccion?, version }`. `autorizacionId` es de este registro; no es una autorización de CORE.
- **Validaciones:**
  - versión `enviado` y la vigente: si no, 409 `tal.presupuesto.version_no_vigente` con `versionVigente`; `presupuestoHuella` distinta, la misma respuesta;
  - no vencida: 422 `tal.presupuesto.vencido`. Se actualiza creando otra versión (UC-TAL-04 EX2);
  - toda línea de la versión en una lista y solo en una, y `resultado` coherente con ellas: 422 `BR-TAL-004`;
  - `autorizo` de 3 a 200 caracteres; `medio` entre los del parámetro `tal.autorizacion_medios` (la `liga` es V1);
  - `presencial` exige evidencia si `tal.autorizacion_exigir_firma`; `mensaje` exige la captura; `telefono` exige `observaciones` (N5): 422 `BR-TAL-004` en el campo;
  - archivo vinculado a `tal_orden_autorizacion` de esta orden (`IArchivosVinculados`) y no usado por otra autorización: 422 `tal.archivo.no_valido`.
- **Efecto, una sola transacción:**
  1. Guarda la autorización y sus líneas. `total_autorizado` lo calcula VEN con la copia firme de las autorizadas.
  2. Líneas a `autorizada` (cantidad autorizada = la de la versión, `presupuesto_linea_id` = su copia) o `rechazada`; versión a `autorizado` (total o parcial) o `rechazado`.
  3. **Sustitución.** Si una línea autorizada tiene `sustituye_a_id`, aplica sobre la original `Sustitucion.Aplicar` (SPEC-TAL-003 §6.1, punto 6): suma a lo no requerido de la original la cantidad que la nueva reemplaza, con motivo «sustituida», y si ya no le queda nada pendiente ni consumido la pasa a `cancelada`. Si mientras el cliente decidía se entregó la original y ya no le queda esa cantidad pendiente, 422 `tal.sustitucion.excede_pendiente` con la línea y nada se guarda: primero se devuelve la pieza pidiendo reposición, o se descarta el complementario. Nunca quedan autorizadas las dos piezas para el mismo hueco.
  4. **Reserva**, con INV habilitado. Junta todas las líneas que cambiaron (las originales sustituidas bajan o liberan, las autorizadas suben) y llama a INV en orden de concepto y almacén: `IReservas.ReservarAsync(("tal.orden_linea", ordenId, lineaId), conceptoId, almacenId, objetivoDeReserva, vigenteHasta: null, admiteParcial: true)`. En una línea que nunca se ha surtido, el objetivo es la cantidad autorizada. Una reserva de orden no vence sola (diccionario §7). **No hay salida** (BR-TAL-007).
  5. Cada línea rechazada deja su recomendación: si tiene hallazgo, pasa a `recomendacion`; si no, nace uno con origen `rechazo`. Excepción: rechazar una sustituta no deja recomendación, porque la pieza original sigue autorizada y pendiente.
  6. Estado: todo rechazado en el principal → `rechazada`; algo autorizado → `autorizada`. En un complementario la orden sigue igual y se apaga `complementarioPendiente`. En los dos casos, al final, `RevisarEspera` (filas 8, 10 y 11): autorizar una sustituta con existencia puede sacar la orden de la espera.
  7. Renglones, bitácora con quién registró y desde qué equipo, y eventos.
- **Responde 201:** `{ autorizacion, ordenEstado, totalAutorizado?, lineas: [ { lineaId, estado, autorizada, noRequerida, reservada, porSurtir } ], version }`, con las originales sustituidas incluidas.
- **Precio:** rige el de la versión autorizada aunque después cambie la lista, el descuento o la tasa del catálogo (BR-CAT-002), hasta el documento comercial. Un cambio de tasa por ley se valida con FIS (T4).

**Corregir** una autorización mal registrada, o registrar que el cliente cambió de opinión: la misma ruta con `corrigeId` (la última de esa versión) y `motivoCorreccion`. No edita nada. Solo en `autorizada`, `enProceso` o `enEsperaRefaccion`, sin exigir vigencia.
- Lleva otra vez todas las líneas de la versión. Solo cambian las que traen una decisión distinta; una línea ya `realizada` o `cancelada`, o que tiene una sustituta viva que heredó su autorización, solo admite la decisión que tenía: si no, 422 `tal.autorizacion.linea_con_trabajo`. Para quitar una sustituta se ajusta lo requerido (SPEC-TAL-003).
- De autorizada a rechazada: consumo neto cero y sin actividad iniciada; si no, el mismo 422 con las líneas. Cantidad autorizada y `cantidad_no_requerida` quedan en cero y se libera su reserva (`LiberarReservaAsync`). Rechazar una sustituta no revive a la original: si todavía hace falta, se baja lo no requerido de la original o, si quedó `cancelada`, se presupuesta de nuevo.
- De rechazada a autorizada: `cantidad_no_requerida` empieza en cero, se aplica la sustitución si la línea reemplaza a otra y no se había aplicado ya, se reserva con `objetivoDeReserva` como arriba (pudo haberse entregado y devuelto antes) y su recomendación vuelve a `necesario`.
- **Todo lo autorizado vuelve a requerirse:** lo que se había ajustado a «ya no hace falta» en una línea que cambió no se conserva. En las que no cambiaron, sí.
- Si no quedaría ninguna línea autorizada en la orden: 422 `tal.autorizacion.sin_lineas`; lo que corresponde es cancelar. Al final, `RevisarEspera` (filas 8, 10 y 11).

**Rechazo y cargo por diagnóstico.** Con `tal.diagnostico_cobrar_al_rechazar` encendido y la orden en `rechazada`, la misma transacción agrega una línea `concepto` del `tal.concepto_diagnostico`, cantidad 1, con precio de VEN, ya `autorizada` y con renglón «Cargo por política». Sin concepto o sin precio, el rechazo se registra igual, la línea no se crea y la respuesta trae la advertencia `tal.diagnostico.cargo_no_configurado`. Si C2 regresa la orden a `presupuestada`, esa línea se cancela.

**Imprimir.** `application/pdf` con MigraDoc, como las cotizaciones (DEC-154), y el encabezado de `IDatosDelComprobante`. Sale de la copia enviada: reimprimir da el mismo documento. Folio y versión, fecha, vigencia, cliente, unidad, líneas con sus importes, impuestos, total y espacio para la firma. Un borrador lleva «Borrador»; uno reemplazado o vencido lo dice. Sin leyendas ni condiciones hasta que el negocio las dé (N6).

#### 5. Eventos

| Evento | Cuándo | Cuerpo |
|---|---|---|
| `tal.orden.presupuestada` | Enviar, también un complementario | `{ ordenId, folio, clienteId, unidadId, ordenEstado, presupuesto: { id, version, esComplementario, vigenteHasta, huella, totales, lineas completas con impuestos }, reemplazaA, version }` |
| `tal.orden.autorizada` | Al menos una línea autorizada | `{ ordenId, folio, ordenEstado, esComplementario, autorizacion: { id, presupuestoId, resultado, medio, autorizoNombre, evidenciaArchivoId, totalAutorizado, corrigeId, registroId, creadoEn }, lineas: [ { lineaId, decision, cantidadAutorizada } ], lineasSustituidas: [ { lineaId, noRequerida, estado } ], version }` |
| `tal.orden.rechazada` | Todas rechazadas | El mismo cuerpo, más `cargoDiagnosticoLineaId` |
| `tal.recomendacion.registrada` | Una por recomendación nueva | `{ hallazgoId, ordenId, folio, clienteId, unidadId, descripcion, gravedad, origen }` |
| `tal.hallazgo.guardado`, `tal.presupuesto.descartado` **(nuevos)** | Alta, cambio y cierre de hallazgo; descarte | La fila completa |

Los borradores de presupuesto no publican: sus líneas viajan completas al enviar (T5). Las reservas publican lo suyo desde INV.

#### 6. Concurrencia
- Dos asesores registran a la vez: la primera gana; la segunda recibe 409 `core.version_obsoleta` y **no reserva**. Con la misma clave, la misma respuesta; con otra clave y el mismo `autorizacionId`, 409 `tal.autorizacion.ya_registrada` con la existente.
- Dos órdenes piden la última pieza: INV serializa por saldo; una reserva y la otra queda `porSurtir` y en espera. Nunca hay reserva de más.
- Se envía otra versión mientras el cliente firma la anterior: la firma no sirve (`version_no_vigente`); el archivo queda como evidencia sin autorización.
- Falla de INV a medio camino: no queda autorización sin reserva ni reserva sin autorización.

#### 7. Pantallas

| Pantalla | Contenido y estados |
|---|---|
| Diagnóstico (pestaña de la ficha; tableta y teléfono) | Tarjetas de hallazgo con gravedad en texto, clase y fotografías; botón grande «Agregar hallazgo» que abre descripción, gravedad, clase y cámara. Sin precios para el mecánico |
| Editor de presupuesto | Búsqueda principal de conceptos (y por vehículo con AUT), líneas por tipo, existencia por línea con su faltante, total fijo. Estados: sin borrador, borrador, guardando, desactualizado (muestra qué cambió y pide confirmar), esperando autorización interna, enviado, vencido, reemplazado. En teléfono, solo lectura |
| Autorización del cliente | Vista para enseñar al cliente: versión, vigencia, líneas con interruptor «autoriza / no autoriza», total de lo autorizado **recalculado por el servidor** y firma en pantalla completa; o medio teléfono o mensaje con su evidencia. Al confirmar: qué se reservó y qué falta |
| Complementario | Aviso fijo en la ficha y el tablero: «Trabajo adicional por autorizar»; lo ya autorizado sigue operable |

El total parcial que ve el cliente antes de firmar sale de `POST /tal/ordenes/{id}/presupuestos/{version}/calcular` con `{ lineas: [id] }` (`tal.importe.consultar`; sin efecto ni idempotencia; copia firme en VEN): la pantalla no suma (L27). Respuesta perdida al autorizar: el envío se congela y se repite igual, con la misma clave. Un 409 vuelve a leer y enseña la versión vigente; nunca reenvía solo.

#### 8. Pruebas de aceptación y mutaciones

Además de §10, con datos ficticios, por HTTP:
1. Servicio de 500.00 con mínimo 400.00: a 450.00 se envía sin autorización; a 400.00, también; a 350.00, 428 con motivo y valor 12.5 % (AC-TAL-15). Autorizado y luego cambiado a 340.00: vuelve a pedirla.
2. Los totales del presupuesto son los de una venta de las mismas líneas y cliente, al centavo, con precios con y sin impuesto. Con descuento de cliente y manual gana el mayor.
3. Versión 2 con 3 líneas, dos autorizadas por teléfono (AC-TAL-04): evidencia completa y la tercera como recomendación en el expediente.
4. Existencia 5: se autoriza 2; disponible 3, existencia 5 y **ningún movimiento** (AC-TAL-05). Existencia 1 y 2 autorizadas: reserva 1, falta 1, orden en espera.
5. Autorizar versión reemplazada, vencida (el último día sí, el siguiente no, en la zona de la sucursal), con una línea en las dos listas, en ninguna, o con `resultado` que no corresponde.
6. Cambia el precio, el descuento o la tasa en CAT después de enviar: la autorización conserva la copia y el total.
7. Rechazo total: `rechazada`, sin reservas (CP-TAL-58); con el cargo apagado, encendido y mal configurado.
8. Complementario con la orden `enProceso`: no cambia el estado; su refacción no se surte antes de autorizarse (AC-TAL-17); rechazado, queda como recomendación y lo demás sigue (CP-TAL-59).
9. Corrección: línea sin consumo se rechaza y libera su reserva; con consumo, 422. Autorizadas 3, entregada 1, devuelta 1 que ya no hacía falta: se rechaza y se vuelve a autorizar; quedan no requerida 0 y reservadas 3, no 2. Autorizar una sustituta deja a la original sin pendiente y sin reserva; con la original ya entregada, 422.
10. Diez registros a la vez sobre la misma versión: una autorización y una reserva por línea. Dos órdenes por la última pieza.
11. INV deshabilitado: se autoriza sin reserva y sin espera. AUT deshabilitado: sin compatibilidad.
12. Mecánico: registra hallazgo si está asignado, 404 si no; ninguna respuesta le trae importes. Evidencia de otra orden: 422. `UPDATE` sobre `tal_autorizacion` y `tal_presupuesto_linea`: falla por privilegio.

**Deben morir:** aceptar una versión que no es la vigente; comparar el vencimiento con la fecha UTC; `<` por `<=` en el precio mínimo; reservar la cantidad presupuestada de líneas rechazadas; registrar una salida al autorizar; recalcular con el catálogo vivo al autorizar; sumar descuentos; permitir autorizar sin evidencia; no ligar la autorización interna a la huella; liberar la reserva de otra línea al corregir; no poner en cero lo no requerido al corregir; reservar la sustituta sin descontar la original; regresar la orden a `presupuestada` por un complementario.

#### 9. Iteraciones

Modelo común H: OC-04, OC-09 a OC-11, OC-13 y OC-23.

#### 10. Dudas

**Solo las puede contestar el cliente**
- **N1.** ¿Cómo autoriza hoy el cliente y qué firma? Recomendación: los tres medios (presencial con firma, teléfono, mensaje). Menos medios: más respaldo y más espera. Se cambia por parámetro, no detiene la construcción.
- **N2.** ¿Se cobra el diagnóstico cuando no autoriza la reparación, y cuánto? Recomendación: **apagado** hasta que lo decida. Encenderlo exige avisar al cliente antes, en lo que firma al dejar la unidad; si no, es un cobro que nunca aceptó.
- **N3.** Días que vale un presupuesto. Recomendación: que dé el número antes de la primera prueba; sin él no se puede enviar ninguno. Corto: más versiones. Largo: se respetan precios viejos.
- **N4.** ¿Quién puede autorizar por el cliente (chofer, encargado de flotilla)? Recomendación: guardar el nombre de quien autoriza y no validarlo contra una lista. Con lista de autorizados: más seguro para flotillas, pero hay que mantenerla y se agrega como cambio.
- **N5.** Evidencia sin firma. Recomendación: mensaje con captura obligatoria; teléfono con una nota de lo conversado. Sin exigirla, es la palabra del asesor contra la del cliente.
- **N6.** Leyendas y condiciones del presupuesto impreso. Recomendación: las da el negocio con su asesor legal; sin ellas, solo datos.
- **N7.** Precio mínimo de cada servicio, límite del jefe para autorizar por debajo y límite de descuento del asesor. Recomendación: límites en 0 (todo lo que exceda pide autorización). Sin precios mínimos, cualquier precio de mano de obra pasa sin revisión.
- **N8.** ¿El taller surte del almacén de venta o de uno propio? Recomendación: **el de venta**. Uno propio evita que el mostrador venda lo del taller, pero obliga a traspasar.
- **N9 (resuelta, DEC-209, D21).** Piezas que trae el cliente e insumos generales (FR-TAL-036). Recomendación: **no se construye en la primera parte de E2**; la pieza del cliente se anota en la descripción de la mano de obra y los insumos, como un concepto con precio. Construirlo pide definir garantía y control de esas piezas. **Resuelto:** las piezas del cliente y el control de insumos quedan fuera de E2: la pieza se anota en la mano de obra y los insumos van como concepto con precio. Si el cliente pide control (pregunta 16 del cuestionario), será historia de V1.

**Las decide Ortega**
- **N10 (resuelta, DEC-209, D9).** ¿El mecánico propone líneas o solo hallazgos? Recomendación: **solo hallazgos**; el asesor arma el presupuesto. Si propone líneas, ahorra captura pero ve conceptos y cantidades que después alguien debe revisar. **Resuelto:** el mecánico solo registra hallazgos; no propone renglones del presupuesto.
- **N11 (resuelta, DEC-209, D10).** Con una sola pieza faltante, ¿la orden se marca en espera aunque se pueda avanzar en lo demás? CP-TAL-68 dice que sí; `procesos-taller.md` §2 dice «falta una refacción para iniciar». Recomendación: **sí**, porque la marca no detiene el trabajo. Si no: la falta solo se ve abriendo la orden. **Resuelto:** la orden se marca en espera aunque se pueda avanzar; la marca avisa, no detiene.
- **N12 (resuelta, DEC-209, D11).** El cliente cambia de opinión sobre una línea ya autorizada. Recomendación: se permite mientras no se haya entregado la pieza ni iniciado el trabajo, con motivo. Si no se permite: hay que cancelar la orden completa. **Resuelto:** se permite, con motivo, mientras no se haya entregado la pieza ni iniciado el trabajo.

**Técnicas (decide el coordinador)**
- **T1.** `ICalculoPorOrigen` en lugar de ampliar `ICalculoPrecios`. Recomendación: contrato aparte, para no abrir un precio sin permiso en la ruta del mostrador.
- **T2.** Mano de obra libre con un concepto genérico, porque `ven_documento_linea.concepto_id` es obligatorio y de él salen los impuestos. El diccionario §15 decía «nulo». Recomendación: parámetro y corregir el diccionario.
- **T3.** El precio mínimo de CAT se compara en la misma forma que el precio de la empresa (con o sin impuesto). Recomendación: sí; es como se captura.
- **T4.** Para cobrar lo autorizado al centavo, `LineaPorOrigen` debe llevar la `CopiaFirme`. `IDocumentosPorOrigen` aún no tiene implementación: se amplía antes de escribirla (K10). Recomendación: sí; la tasa que cambia por ley la resuelve FIS (BR-FIS-005).
- **T5.** Los borradores no viajan a la central. Recomendación: sí, es excepción a «cada versión viaja», y se anota en `catalogo-api.md` §7.
- **T6.** Ruta `calcular` de una versión, dos eventos y `tal_hallazgo.origen` no estaban en el expediente. Recomendación: registrarlos en la misma solicitud de cambio que SPEC-TAL-001 T7.

### 6.2 Autorización

```mermaid
sequenceDiagram
    participant As as Asesor
    participant T as TAL
    participant I as INV
    As->>T: Registrar autorización (versión, líneas autorizadas y rechazadas, quién, medio, evidencia)
    T->>T: Valida estado, versión vigente, cobertura de todas las líneas, evidencia
    T->>T: Guarda autorización y sus líneas (solo inserción)
    T->>T: Líneas → autorizada o rechazada; cantidad autorizada
    loop Por cada refacción autorizada
        T->>I: Reservar (origen: línea de la orden)
        I-->>T: Cantidad reservada, cantidad pendiente
    end
    T->>T: Orden → Autorizada, En espera de refacción o Rechazada
    T-->>As: Resultado con reservado y pendiente por línea
    Note over As,I: Una sola transacción; publica tal.orden.autorizada o tal.orden.rechazada
```

### 6.3 Versiones

- Mientras el presupuesto es borrador, las líneas se editan libremente.
- Al enviar, se congela la versión con copia de las líneas.
- Un cambio posterior crea la versión siguiente y marca la anterior como reemplazada. Una autorización sobre una versión reemplazada se rechaza.

### 6.4 Trabajo adicional

Con la orden Autorizada, En proceso o En espera de refacción, el técnico registra un hallazgo; el asesor crea líneas nuevas en estado propuesta y un presupuesto con `es_complementario`. La orden conserva su estado y enciende `complementario_pendiente`. La autorización del complementario sigue el flujo 6.2 solo sobre sus líneas. Mientras tanto, las líneas ya autorizadas siguen su curso.

### 6.5 Rechazo y cargo por diagnóstico

Rechazo total: la orden pasa a Rechazada sin reservas. Si el parámetro "cobrar diagnóstico al rechazar" está encendido, se agrega una línea de tipo concepto con el cargo configurado, autorizada por política, para que el cierre (SPEC-TAL-004) genere su documento. Parámetro apagado por defecto: decisión pendiente del negocio.

## 7. Validaciones

| Validación | Regla | Respuesta |
|---|---|---|
| Hallazgos solo por un técnico asignado o por el jefe de taller | Permiso | 403 o 404 |
| Presupuesto con al menos una línea y vigencia | — | 422 |
| Un solo descuento por línea, el mayor | BR-VEN-004 | Calculado por VEN |
| Mano de obra por debajo del precio mínimo exige autorización interna | BR-TAL-014 | 428 |
| El mismo servicio dos veces crea dos líneas | BR-TAL-014 | — |
| La orden está Presupuestada; o Autorizada, En proceso o En espera de refacción con complementario enviado | BR-TAL-002 | 409 |
| La versión es la vigente y no está vencida | — | 422 |
| Toda línea de la versión está en autorizadas o en rechazadas | BR-TAL-004 | 422 |
| Medio presencial exige archivo de firma, salvo parámetro | BR-TAL-004 | 422 |
| `autorizo` (nombre) no vacío | BR-TAL-004 | 422 |

## 8. Excepciones y recuperación

| Situación | Tratamiento |
|---|---|
| Autorización registrada con un error | No se edita: se registra otra autorización que la corrige; la bitácora conserva ambas. Si ya hubo entregas de una línea que ahora se rechaza, se exige la devolución antes |
| Sin existencia de una refacción autorizada | Reserva parcial o nula; la línea queda pendiente de surtir y la orden pasa a En espera de refacción, que avisa y no detiene (N11) |
| El precio de lista cambió entre el envío y la autorización | Rige el precio de la versión, mientras esté vigente (misma idea que BR-CAT-002) |
| El cliente autoriza después del vencimiento | El asesor genera una versión nueva con precios actuales |
| Dos asesores registran a la vez | Control de versión de la orden: el segundo recibe 409 |

## 9. Seguridad

- La autorización del cliente y sus líneas son de solo inserción.
- El mecánico registra hallazgos y no ve importes.
- La evidencia (firma, captura de mensaje) se guarda como archivo con acceso restringido.
- Toda autorización queda además en la bitácora general con el usuario que la registró y la terminal.

## 10. Pruebas

| Nivel | Casos |
|---|---|
| Unitarias | Cálculo de totales; versionado; cobertura de líneas en la autorización; decisión de estado resultante (Autorizada, En espera, Rechazada) |
| Integración | Autorización total con reserva; parcial; rechazo; reserva parcial por falta de existencia; versión reemplazada; complementario sin detener la orden; mano de obra bajo mínimo con y sin autorización interna |
| Aceptación | AC-TAL-04, 05, 15, 16, 17 |
| Seguridad | Mecánico no ve importes; autorización inmutable |

## 11. Plan técnico

| Elemento | A crear |
|---|---|
| Entidades | `Hallazgo`, `OrdenLinea` (con las cuatro cantidades), `Presupuesto`, `PresupuestoLinea`, `AutorizacionCliente`, `AutorizacionLinea`; métodos de `Orden`: `AgregarLinea`, `EnviarPresupuesto`, `RegistrarAutorizacion`, `AbrirComplementario` |
| Contratos de entrada y salida | `HallazgoPeticion`, `LineaOrdenPeticion`, `PresupuestoRespuesta`, `RegistrarAutorizacionPeticion`, `AutorizacionRespuesta` (con reservado y pendiente por línea) |
| Casos de uso | `RegistrarHallazgo`, `AgregarLinea`, `CrearVersionPresupuesto`, `EnviarPresupuesto`, `RegistrarAutorizacion`, `AbrirPresupuestoComplementario` |
| Contratos usados | `Ventas.Contratos.ICalculoPorOrigen`, `Inventarios.Contratos.IReservas`, `Catalogo.Contratos.IConceptos`, `Core.Contratos.IAutorizaciones` |
| Rutas (DEC-067) | grupo `Hallazgos`, grupo `LineasOrden`, grupo `Presupuestos`, grupo `AutorizacionesCliente` |
| Eventos | `tal.orden.presupuestada`, `tal.orden.autorizada`, `tal.orden.rechazada`, `tal.recomendacion.registrada` |
| Migraciones | Las seis tablas; restricciones `autorizada <= presupuestada`; parámetros (vigencia, exigir firma, cobrar diagnóstico) |
| Interfaz | Captura de hallazgos con fotografías (tableta); editor de presupuesto con existencia por línea; vista imprimible; diálogo de autorización línea por línea con captura de firma; indicador de complementario pendiente |
| Pruebas | Las de la sección 10 |

Orden de implementación: modelo común H.

## 12. Preguntas abiertas

1. ¿Cómo autoriza hoy el cliente y qué se firma? (pregunta 2 al negocio).
2. ¿Se cobra el diagnóstico rechazado? (pregunta 4).
3. Vigencia del presupuesto.
4. ¿El técnico puede proponer líneas o solo hallazgos? **Resuelta (DEC-209, D9): solo hallazgos.**

Con recomendación y consecuencia: N1 a N12 y T1 a T6 de §6.1, y C1 a C3 del modelo común (SPEC-TAL-001). Las que contesta el cliente, sin repetir: `docs/cuestionario-taller.md`.

## 13. Aprobación

| Aprobador | Fecha | Decisión |
|---|---|---|
| Dueño del producto | 2026-12-03 | Aprobada (DEC-182) |
| Dueño del producto | 2026-12-04 | Aceptadas las recomendaciones de las dudas D4 a D22 que tocan esta especificación (DEC-209; SC-025). DEC-182 sigue vigente |
