# SPEC-TAL-002 — Diagnóstico, presupuesto y autorización

| | |
|---|---|
| Módulo | TAL (usa VEN e INV por contrato) |
| Entrega | E2 |
| Estado | Borrador — pendiente de aprobación del dueño del producto |
| Depende de | SPEC-TAL-001, SPEC-VEN-001 (cálculo de precio), SPEC-INV-001 (reservas), SPEC-CAT-001 (servicios) |
| Decisiones | DEC-050 |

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

### 6.1 Autorización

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

### 6.2 Versiones

- Mientras el presupuesto es borrador, las líneas se editan libremente.
- Al enviar, se congela la versión con copia de las líneas.
- Un cambio posterior crea la versión siguiente y marca la anterior como reemplazada. Una autorización sobre una versión reemplazada se rechaza.

### 6.3 Trabajo adicional

Con la orden En proceso, el técnico registra un hallazgo; el asesor crea líneas nuevas en estado propuesta y un presupuesto con `es_complementario`. La orden conserva su estado y enciende `complementario_pendiente`. La autorización del complementario sigue el flujo 6.1 solo sobre sus líneas. Mientras tanto, las líneas ya autorizadas siguen su curso.

### 6.4 Rechazo y cargo por diagnóstico

Rechazo total: la orden pasa a Rechazada sin reservas. Si el parámetro "cobrar diagnóstico al rechazar" está encendido, se agrega una línea de tipo concepto con el cargo configurado, autorizada por política, para que el cierre (SPEC-TAL-004) genere su documento. Parámetro apagado por defecto: decisión pendiente del negocio.

## 7. Validaciones

| Validación | Regla | Respuesta |
|---|---|---|
| Hallazgos solo por un técnico asignado o por el jefe de taller | Permiso | 403 o 404 |
| Presupuesto con al menos una línea y vigencia | — | 422 |
| Un solo descuento por línea, el mayor | BR-VEN-004 | Calculado por VEN |
| Mano de obra por debajo del precio mínimo exige autorización interna | BR-TAL-014 | 428 |
| El mismo servicio dos veces crea dos líneas | BR-TAL-014 | — |
| La orden está Presupuestada, o En proceso con complementario pendiente | BR-TAL-002 | 409 |
| La versión es la vigente y no está vencida | — | 422 |
| Toda línea de la versión está en autorizadas o en rechazadas | BR-TAL-004 | 422 |
| Medio presencial exige archivo de firma, salvo parámetro | BR-TAL-004 | 422 |
| `autorizo` (nombre) no vacío | BR-TAL-004 | 422 |

## 8. Excepciones y recuperación

| Situación | Tratamiento |
|---|---|
| Autorización registrada con un error | No se edita: se registra otra autorización que la corrige; la bitácora conserva ambas. Si ya hubo entregas de una línea que ahora se rechaza, se exige la devolución antes |
| Sin existencia de una refacción autorizada | Reserva parcial o nula; la línea queda pendiente de surtir y la orden pasa a En espera de refacción si nada puede iniciarse |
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
| Contratos usados | `Ventas.Contratos.ICalculoPrecios`, `Inventarios.Contratos.IReservas`, `Catalogo.Contratos.IConceptos`, `Core.Contratos.IAutorizaciones` |
| Controladores | `HallazgosController`, `LineasOrdenController`, `PresupuestosController`, `AutorizacionesClienteController` |
| Eventos | `tal.orden.presupuestada`, `tal.orden.autorizada`, `tal.orden.rechazada`, `tal.recomendacion.registrada` |
| Migraciones | Las seis tablas; restricciones `autorizada <= presupuestada`; parámetros (vigencia, exigir firma, cobrar diagnóstico) |
| Interfaz | Captura de hallazgos con fotografías (tableta); editor de presupuesto con existencia por línea; vista imprimible; diálogo de autorización línea por línea con captura de firma; indicador de complementario pendiente |
| Pruebas | Las de la sección 10 |

Orden de implementación: 1) hallazgos; 2) líneas y cálculo con VEN; 3) versiones y envío; 4) autorización total; 5) reserva; 6) parcial y rechazo; 7) complementario; 8) impresión; 9) interfaz de tableta.

## 12. Preguntas abiertas

1. ¿Cómo autoriza hoy el cliente y qué se firma? (pregunta 2 al negocio).
2. ¿Se cobra el diagnóstico rechazado? (pregunta 4).
3. Vigencia del presupuesto.
4. ¿El técnico puede proponer líneas o solo hallazgos?

## 13. Aprobación

| Aprobador | Fecha | Decisión |
|---|---|---|
| Dueño del producto | Pendiente | Pendiente |
