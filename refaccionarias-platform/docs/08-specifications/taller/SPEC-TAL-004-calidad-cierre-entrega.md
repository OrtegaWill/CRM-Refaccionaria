# SPEC-TAL-004 — Control de calidad, cierre técnico, documento comercial, entrega y garantía

| | |
|---|---|
| Módulo | TAL (usa VEN por contrato; escucha a POS) |
| Entrega | E2 |
| Estado | Borrador — pendiente de aprobación del dueño del producto |
| Depende de | SPEC-TAL-003, SPEC-VEN-001, SPEC-VEN-003 (anticipos y documentos de otro origen), SPEC-POS-001 |
| Decisiones | DEC-050, DEC-051 |

## 1. Objetivo

Entregar la unidad con el trabajo revisado, cobrar exactamente lo que corresponde, una sola vez, y sin que el cobro altere el inventario.

## 2. Alcance

Incluye: control de calidad con lista de verificación y pruebas; cierre técnico con condiciones obligatorias; clasificación de lo consumido y no cobrado; generación del documento comercial; aplicación de anticipos; entrega con lectura de salida, fotografías y aceptación; registro de garantías.

No incluye: reclamaciones de garantía y órdenes ligadas (V1); comisiones (V1); el cobro mismo (SPEC-POS-001) y la factura (SPEC-FIS-001).

## 3. Requisitos, reglas e historias

| Tipo | Identificadores |
|---|---|
| Requisitos | FR-TAL-024, 039 a 043; FR-VEN-014, 015; FR-POS-011 |
| Reglas | BR-TAL-010 a 013, 015, 018, 019, 021; BR-VEN-011, 012 |
| Historias | US-TAL-018 a 021, 023, 030; US-VEN-012; US-POS-007 |
| Casos de uso | UC-TAL-08, 09, 10 |
| Criterios de aceptación | AC-TAL-10 a 14, 18, 20; AC-VEN-10; CP-TAL-60, 69, 70 |

## 4. Entidades y modelo de datos

`tal_control_calidad`, `tal_consumo_no_cobrado`, `tal_entrega`, `tal_garantia`. Modifica `tal_orden` (`documento_venta_id`, estados, momentos) y `tal_orden_linea.cantidad_cobrada`.

| Tabla | Columnas propias |
|---|---|
| `tal_control_calidad` | `orden_id`, `resultado`, `reviso_id`, `observaciones`, `momento`; las respuestas usan `tal_verificacion_respuesta` con una lista de momento "calidad" |
| `tal_consumo_no_cobrado` | `orden_linea_id`, `cantidad`, `clasificacion`, `motivo`, `autorizacion_id` |
| `tal_entrega` | `orden_id`, `lectura_uso_salida`, `recibio_nombre`, `aceptacion_archivo_id`, `autorizacion_saldo_id`, `entrego_id`, `momento` |
| `tal_garantia` | `orden_linea_id`, `tipo`, `vigente_hasta_fecha`, `vigente_hasta_uso`, `condiciones` |

## 5. Contratos

### 5.1 API

| Operación | Ruta | Permiso |
|---|---|---|
| Registrar control de calidad | `POST /tal/ordenes/{id}/calidad` | `tal.calidad.liberar` |
| Consultar condiciones de cierre | `GET /tal/ordenes/{id}/condiciones-cierre` | `tal.orden.consultar` |
| Cierre técnico | `POST /tal/ordenes/{id}/cerrar` | `tal.orden.cerrar` |
| Entregar | `POST /tal/ordenes/{id}/entregar` | `tal.orden.entregar` |
| Garantías | `GET /tal/garantias?unidadId=&activas=` | `tal.orden.consultar` |

Contrato del cierre en `catalogo-api.md` §6. `GET …/condiciones-cierre` se agrega al catálogo con esta especificación: devuelve la misma lista que el error de cierre, para mostrarla antes de intentarlo.

Cuerpo de `POST …/entregar`:

```json
{
  "lecturaUsoSalida": 182355,
  "recibioNombre": "Nombre de quien recibe",
  "aceptacionArchivoId": "…",
  "garantias": [
    { "lineaId": "…", "dias": 30, "uso": 5000, "condiciones": "No cubre mal uso" }
  ],
  "autorizacionSaldoId": null
}
```

### 5.2 Contrato interno que TAL usa de VEN

"Crear documento de venta por cuenta de otro módulo":

| Entrada | Descripción |
|---|---|
| Cliente | El de la orden |
| Origen | Tipo `tal.orden`, identificador de la orden, clase `principal` |
| Líneas | Concepto, descripción, cantidad, precio aplicado, descuento, `surtidaPorOrigen` (verdadero para refacciones), identificador de la línea de la orden |
| Anticipos a aplicar | Los ligados a la orden |
| Clave de idempotencia | Derivada de la orden y la clase |

Salida: identificador y folio del documento, total y saldo por pagar. VEN aplica sus propias reglas de impuestos y redondeo, valida que no exista otro documento principal con el mismo origen (BR-TAL-012) y **no** llama a INV para las líneas surtidas por origen (BR-VEN-011).

## 6. Flujos

### 6.1 Condiciones de cierre (BR-TAL-011)

| Condición | Cómo se verifica |
|---|---|
| Líneas autorizadas realizadas o canceladas con motivo | Estado de cada línea |
| Actividades terminadas o canceladas | `tal_actividad` |
| Sin reservas vivas | Consulta a INV por origen; las no surtidas se liberan en el cierre solo si su línea está cancelada |
| Consumo conciliado | Para cada refacción: consumida = cobrada + no cobrada clasificada |
| Control de calidad aprobado | Último registro con resultado "pasa", por persona distinta del ejecutor si el parámetro lo exige |
| Sin complementario pendiente | Indicador de la orden |

### 6.2 Cierre técnico y documento

```mermaid
sequenceDiagram
    participant J as Jefe de taller o asesor
    participant T as TAL
    participant V as VEN
    J->>T: Cerrar (con clasificación de consumos no cobrados)
    T->>T: Verifica condiciones
    alt Falta alguna
        T-->>J: 422 con la lista de pendientes
    else Cumple
        T->>T: Orden → Terminada; fija cantidad cobrada por línea
        T->>V: Crear documento (origen: orden; refacciones como surtidas por origen; anticipos)
        V-->>T: Documento y saldo por pagar
        T->>T: Guarda referencia; Orden → Lista para entrega
        T-->>J: Documento generado
    end
    Note over J,V: Una sola transacción. Sin movimientos de inventario.
```

Qué entra al documento:

| Línea de la orden | Cantidad cobrada |
|---|---|
| Mano de obra realizada | La autorizada y realizada |
| Refacción | Consumida neta menos lo clasificado como no cobrado |
| Concepto (cargo por diagnóstico) | La autorizada |
| Línea rechazada o cancelada | Cero; no entra |

Si no hay nada que cobrar (rechazo sin cargo, garantía total), no se crea documento y la orden pasa directamente a Lista para entrega.

### 6.3 Pago y entrega

VEN o POS publican `ven.documento.pagado`. TAL lo escucha y marca la orden como pagada. La entrega procede si: el documento no tiene saldo; o el saldo está a crédito en FIN; o existe una autorización de entrega con saldo (`tal.entrega.sin_pago.autorizar`); o no hubo documento. Al entregar se crean las garantías, la orden pasa a Entregada y se publica `tal.orden.entregada`.

## 7. Validaciones

| Validación | Regla | Respuesta |
|---|---|---|
| Orden En control de calidad para registrar la revisión | BR-TAL-002 | 409 |
| Quien revisa no ejecutó, si el parámetro lo exige | BR-TAL-018 | 422 `BR-TAL-018` |
| Condiciones de cierre | BR-TAL-011 | 422 `BR-TAL-011` con detalle |
| Clasificación obligatoria de todo consumo no cobrado; cortesía y cargo interno con autorización | BR-TAL-021 | 422 o 428 |
| Documento principal único por orden | BR-TAL-012 | Se devuelve el existente |
| Condición de pago para entregar | BR-TAL-013 | 422 `BR-TAL-013` o 428 |
| Lectura de salida no menor que la de ingreso | — | 422 |
| Aceptación del cliente en la entrega, salvo motivo registrado | — | 422 |

## 8. Excepciones y recuperación

| Situación | Tratamiento |
|---|---|
| Cierre solicitado dos veces | Idempotente: devuelve el documento existente |
| Tras el cierre se descubre un trabajo o pieza sin cobrar | Documento **complementario** con el mismo origen y clase `complementario`, con autorización; nunca se edita el principal |
| Tras el cierre se descubre algo cobrado de más | Devolución sobre el documento de venta (SPEC-VEN-003). Para refacciones surtidas por origen, la devolución comercial no reingresa inventario; el reingreso físico, si existe, es una devolución de taller |
| El cliente paga y no recoge | La orden sigue en Lista para entrega, con alerta en el tablero |
| Cancelación del documento de venta de una orden | Solo antes de la entrega y con autorización; la orden regresa a Terminada y puede generar un documento nuevo, porque el anterior ya no está vigente |
| Calidad no pasa | La orden vuelve a En proceso; se crea una actividad de retrabajo |

## 9. Seguridad

Los permisos de la sección 5.1. La autorización de entrega con saldo y la clasificación como cortesía exigen un autorizador distinto del solicitante (BR-CORE-011). Todo queda en la bitácora de la orden y en la general.

## 10. Pruebas

| Nivel | Casos |
|---|---|
| Unitarias | Cada condición de cierre por separado; cálculo de cantidad cobrada; decisión de generar o no documento; vigencia de garantías |
| Integración | Cierre con documento y anticipo aplicado; cierre repetido; ningún movimiento de inventario en cierre ni en cobro; entrega bloqueada sin pago; entrega a crédito; documento complementario; cancelación del documento y regeneración |
| Aceptación | AC-TAL-10, 11, 12, 13, 14, 18, 20; AC-VEN-10 |
| De extremo a extremo | Los dieciocho pasos de D-15 §8 (`09-testing/pruebas-integracion.md`, PI-TAL-01) |

## 11. Plan técnico

| Elemento | A crear |
|---|---|
| Entidades | `ControlCalidad`, `ConsumoNoCobrado`, `EntregaUnidad`, `Garantia`; métodos de `Orden`: `VerificarCondicionesCierre`, `CerrarTecnicamente`, `MarcarPagada`, `Entregar` |
| Contratos de entrada y salida | `ControlCalidadPeticion`, `CondicionesCierreRespuesta`, `CerrarOrdenPeticion`, `CerrarOrdenRespuesta`, `EntregarOrdenPeticion`, `GarantiaElemento` |
| Casos de uso | `RegistrarControlCalidad`, `ConsultarCondicionesCierre`, `CerrarOrden`, `EntregarOrden`, `AlPagarseDocumento` (manejador de evento) |
| Contratos usados | `Ventas.Contratos.IDocumentosPorOrigen`, `IAnticipos`; `Inventarios.Contratos.IReservas`; `Finanzas.Contratos.ICredito` (opcional) |
| Modifica en VEN | Operación de creación por origen, líneas surtidas por origen, clase de documento, evento `ven.documento.pagado` (SPEC-VEN-003) |
| Controladores | `CalidadController`; acciones `cerrar` y `entregar` en `OrdenesController`; `GarantiasController` |
| Eventos | `tal.orden.terminada`, `tal.orden.entregada`, `tal.garantia.otorgada` |
| Migraciones | Las cuatro tablas; lista de verificación de calidad semilla; parámetros (revisión independiente, garantías por defecto) |
| Interfaz | Pantalla de control de calidad; panel "listo para cerrar" con condiciones en verde o rojo; clasificación de consumos no cobrados; pantalla de entrega con firma; sección de garantías en el expediente; en caja, las órdenes aparecen en pendientes de cobro |
| Pruebas | Las de la sección 10 |

Orden de implementación: 1) control de calidad; 2) condiciones de cierre; 3) contrato con VEN (requiere SPEC-VEN-003); 4) cierre con documento; 5) evento de pago; 6) entrega; 7) garantías; 8) complementario y casos de corrección; 9) prueba de extremo a extremo.

## 12. Preguntas abiertas

1. ¿Quién revisa antes de entregar? (pregunta 10 al negocio).
2. Garantías por defecto en mano de obra y refacciones (pregunta 7).
3. ¿Se entregan unidades con saldo? ¿Quién lo autoriza?
4. ¿La factura se emite siempre al entregar o a solicitud?

## 13. Aprobación

| Aprobador | Fecha | Decisión |
|---|---|---|
| Dueño del producto | Pendiente | Pendiente |
