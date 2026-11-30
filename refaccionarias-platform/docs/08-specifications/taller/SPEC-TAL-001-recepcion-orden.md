# SPEC-TAL-001 — Citas, recepción, orden de servicio y expediente

| | |
|---|---|
| Módulo | TAL |
| Entrega | E2 |
| Estado | Borrador — pendiente de aprobación del dueño del producto |
| Depende de | SPEC-TER-001 (terceros y unidades), SPEC-CORE-001, SPEC-CORE-002 (folios, archivos) |
| Decisiones | DEC-036, DEC-041, DEC-054 |

## 1. Objetivo

Recibir la unidad de un cliente dejando constancia de cómo llegó, abrir la orden de servicio que gobernará todo el trabajo y dar acceso a la historia de la unidad.

## 2. Alcance

Incluye: catálogos del taller (listas de verificación; técnicos y bahías se definen en SPEC-TAL-003); cita simple; recepción con ficha, lista de verificación, pertenencias, daños, fotografías y aceptación; apertura de la orden con folio; máquina de estados y bitácora de la orden; cancelación; expediente de la unidad; tablero.

No incluye: agenda con capacidad, órdenes de garantía e internas (V1); diagnóstico y presupuesto (SPEC-TAL-002).

## 3. Requisitos, reglas e historias

| Tipo | Identificadores |
|---|---|
| Requisitos | FR-TAL-001, 003 a 014, 045, 048, 051 |
| Reglas | BR-TAL-001, 002, 017, 020; BR-TER-004; BR-CORE-006 |
| Historias | US-TAL-001 a 004, 022, 024 a 027, 031 |
| Casos de uso | UC-TAL-01, 02, 12, 14, 15 |
| Criterios de aceptación | AC-TAL-01, 02, 03, 19, 21, 22; CP-TAL-50 a 54, 71, 72 |

## 4. Entidades y modelo de datos

`tal_cita`, `tal_orden`, `tal_orden_evento`, `tal_recepcion`, `tal_lista_verificacion`, `tal_lista_verificacion_punto`, `tal_verificacion_respuesta`, `tal_pertenencia`. `tal_orden` está en el diccionario de datos §14.

| Tabla | Columnas propias |
|---|---|
| `tal_cita` | `cliente_id`, `unidad_id` (opcional), `motivo`, `momento`, `duracion_min`, `estado`, `motivo_cancelacion`, `orden_id` |
| `tal_orden_evento` | `orden_id`, `accion`, `estado_anterior`, `estado_nuevo`, `usuario_id`, `dispositivo_id`, `momento`, `nota` — solo inserción |
| `tal_recepcion` | `orden_id`, `lectura_uso`, `nivel_combustible`, `condiciones`, `observaciones`, `recibio_id`, `aceptacion_archivo_id`, `aceptacion_nombre`, `aceptacion_momento`, `sin_aceptacion_motivo` |
| `tal_lista_verificacion` | `nombre`, `momento` (ingreso o calidad), `tipo_unidad_id`, `activa` |
| `tal_lista_verificacion_punto` | `lista_id`, `orden`, `texto`, `tipo_respuesta` (sí o no, bien-regular-mal, texto), `obligatorio` |
| `tal_verificacion_respuesta` | `orden_id`, `punto_id`, `respuesta`, `nota`, `archivo_id` |
| `tal_pertenencia` | `orden_id`, `clase` (pertenencia o daño), `descripcion`, `archivo_id` |

Las fotografías usan el servicio de archivos del núcleo, vinculadas a la orden con una etiqueta de momento (recepción, proceso, terminado, entrega).

## 5. Contratos de API

| Operación | Ruta | Permiso |
|---|---|---|
| Citas | `POST`, `GET ?fecha=`, `PUT /tal/citas`; `POST /{id}/cancelar`, `/recibir` | `tal.cita.administrar` |
| Abrir orden (recepción) | `POST /tal/ordenes` | `tal.orden.abrir` |
| Borrador de recepción | `PUT /tal/recepciones-borrador/{id}` | `tal.orden.abrir` |
| Ficha, lista, pertenencias | `GET`, `PUT /tal/ordenes/{id}/recepcion` | `tal.orden.abrir` |
| Aceptación del cliente | `POST /tal/ordenes/{id}/recepcion/aceptacion` | `tal.orden.abrir` |
| Consultar orden y bitácora | `GET /tal/ordenes/{id}`, `/bitacora` | `tal.orden.consultar` |
| Cancelar | `POST /tal/ordenes/{id}/cancelar` | `tal.orden.cancelar` |
| Expediente | `GET /tal/unidades/{unidadId}/expediente` | `tal.orden.consultar` |
| Tablero | `GET /tal/tablero` | `tal.orden.consultar` |
| Listas de verificación | `GET`, `POST`, `PUT /tal/listas-verificacion` | `tal.asignacion.administrar` |

Cuerpo de `POST /tal/ordenes`:

```json
{
  "clienteId": "…", "unidadId": "…", "citaId": null,
  "motivoIngreso": "Ruido en suspensión trasera",
  "sintomas": "Al pasar topes",
  "recepcion": {
    "lecturaUso": 182340, "nivelCombustible": "1/2",
    "condiciones": "Golpe en salpicadera derecha",
    "respuestasVerificacion": [{ "puntoId": "…", "respuesta": "bien" }],
    "pertenencias": [{ "clase": "pertenencia", "descripcion": "Gato y llave de cruz" }]
  },
  "fechaPrometida": null
}
```

Respuesta 201: `id`, `folio`, `estado: "recibida"`, `version`. Errores: 422 `BR-TAL-020` con la lista de campos faltantes; 409 si la unidad tiene otra orden abierta y no se envía `confirmarOrdenAbierta: true`.

Respuesta del tablero: una lista por estado abierto; cada tarjeta con `ordenId`, `folio`, `unidad`, `cliente`, `tecnico`, `bahia`, `fechaPrometida`, `diasEnEstado`, `alertas[]`.

## 6. Flujos

- Recepción: `03-business-processes/procesos-taller.md` §1 y UC-TAL-02.
- Máquina de estados: `procesos-taller.md` §2. Se implementa en un solo lugar del dominio (`Orden.CambiarEstado`), que valida la transición y su condición, y escribe el evento de la orden. Ningún otro código asigna el estado.
- Cancelación: UC-TAL-12. Llama a "liberar reservas" de INV; exige que el consumo neto de cada línea sea cero o esté clasificado (SPEC-TAL-004 §4).

## 7. Validaciones

| Validación | Regla | Respuesta |
|---|---|---|
| Cliente activo y no bloqueado para ventas | BR-TER-002 | 422 |
| La unidad pertenece al cliente o se registra el cambio de propietario | BR-TER-004 | 422 con sugerencia |
| Campos mínimos y campos obligatorios configurados para el tipo de unidad | BR-TAL-020 | 422 `BR-TAL-020` |
| Puntos obligatorios de la lista de verificación respondidos | BR-TAL-020 | 422 |
| Lectura de uso no menor que la última registrada, salvo confirmación con nota | — | Advertencia |
| Transición válida | BR-TAL-002 | 409 |
| Cancelación solo desde Recibida, En diagnóstico, Presupuestada o Autorizada | BR-TAL-017 | 409 |

## 8. Excepciones y recuperación

| Situación | Tratamiento |
|---|---|
| Captura interrumpida | El borrador de recepción se guarda en el servidor por usuario; no consume folio |
| El cliente no firma | Orden con `sin_aceptacion` y motivo; visible en el tablero |
| Unidad sin placa ni número de serie | Identificador interno generado; descripción obligatoria |
| Fotografía que no sube por red inestable | La terminal reintenta; la orden puede abrirse y las fotografías agregarse después |
| Orden abierta por error | Cancelación con motivo; el folio se conserva |

## 9. Seguridad

Permisos de la sección 5. El expediente respeta el aislamiento por empresa: una unidad atendida en otra sucursal de la misma empresa se ve; de otra empresa, no. Firmas y fotografías, solo con permiso sobre la orden (NFR-PRO-04).

## 10. Pruebas

| Nivel | Casos |
|---|---|
| Unitarias | Todas las transiciones válidas y todas las inválidas de la máquina de estados (tabla completa); validación de campos obligatorios por configuración |
| Integración | Apertura con folio consecutivo en concurrencia; cita convertida en recepción; cancelación con liberación de reservas; expediente tras cambio de propietario; tablero con 100 órdenes en 2 segundos o menos (NFR-REN-05) |
| Aceptación | AC-TAL-01, 02, 03, 19, 21, 22 |
| Interfaz | Recepción completa en tableta con cámara |

## 11. Plan técnico

| Elemento | A crear |
|---|---|
| Entidades | `Cita`, `Orden` (raíz del agregado, con `CambiarEstado`), `OrdenEvento`, `Recepcion`, `ListaVerificacion`, `PuntoVerificacion`, `RespuestaVerificacion`, `Pertenencia`; tipo `EstadoOrden` con su tabla de transiciones |
| Contratos de entrada y salida | `AbrirOrdenPeticion`, `OrdenResumen`, `OrdenDetalle`, `RecepcionDatos`, `AceptacionPeticion`, `CancelarOrdenPeticion`, `ExpedienteUnidad`, `TableroRespuesta`, `CitaPeticion` |
| Casos de uso | `AgendarCita`, `ReprogramarCita`, `CancelarCita`, `AbrirOrden`, `GuardarBorradorRecepcion`, `RegistrarAceptacion`, `CancelarOrden`, `ConsultarExpediente`, `ConsultarTablero` |
| Acceso a datos | Repositorio de órdenes; consultas de lectura para tablero y expediente |
| Controladores | `CitasController`, `OrdenesController`, `RecepcionController`, `TableroController`, `ExpedienteController`, `ListasVerificacionController` |
| Eventos | `tal.orden.abierta`, `tal.orden.cancelada` |
| Migraciones | Las ocho tablas de la sección 4; serie de folios para órdenes; permisos; parámetros del taller |
| Semilla | Listas de verificación base por tipo de unidad |
| Interfaz | Calendario de citas; asistente de recepción en pasos (cliente y unidad, motivo, ficha, verificación, pertenencias y fotos, firma); detalle de la orden con línea de tiempo; tablero por columnas; expediente de la unidad |
| Contrato publicado | Sección "órdenes de servicio" para la vista única del tercero (TER) |
| Pruebas | Las de la sección 10 |

Orden de implementación: 1) entidad `Orden` con máquina de estados y sus pruebas; 2) apertura con recepción mínima; 3) ficha, verificación y pertenencias; 4) fotografías y aceptación; 5) bitácora y detalle; 6) tablero; 7) expediente; 8) citas; 9) cancelación; 10) ajuste a tableta.

## 12. Preguntas abiertas

1. Campos obligatorios por tipo de unidad del cliente de validación.
2. ¿Firma en pantalla, en papel digitalizado, o ambas?
3. ¿Citas o atención por orden de llegada? (pregunta 9 al negocio).

## 13. Aprobación

| Aprobador | Fecha | Decisión |
|---|---|---|
| Dueño del producto | Pendiente | Pendiente |
