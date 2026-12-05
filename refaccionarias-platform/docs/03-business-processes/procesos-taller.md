# Procesos del taller

Fase 2 — 2026-11-29 — Estado: PROPUESTO (el ciclo parte de los ocho estatus confirmados en D-02 §5.1 y agrega lo que pide D-15 §3.2 H)

## 1. Proceso de extremo a extremo

```mermaid
flowchart TD
    A[Cita o llegada sin cita] --> B[Recepción: ficha, lista de verificación, fotos, firma]
    B --> C[Diagnóstico con hallazgos]
    C --> D[Presupuesto]
    D --> E{¿Autoriza el cliente?}
    E -- Todo o parte --> F[Reserva de refacciones autorizadas]
    E -- Nada --> R[Cargo por diagnóstico si aplica]
    F --> G[Asignación de técnico y bahía]
    G --> H[Ejecución de actividades]
    H --> I{¿Refacción disponible?}
    I -- Sí --> J[Almacén entrega al técnico: salida por consumo]
    I -- No --> K[En espera de refacción]
    K --> J
    J --> H
    H --> L{¿Hallazgo nuevo?}
    L -- Sí --> D2[Presupuesto complementario] --> E
    L -- No --> M[Control de calidad]
    M -- No pasa --> H
    M -- Pasa --> N[Cierre técnico: se verifican condiciones]
    N --> O[Documento comercial]
    R --> O
    O --> P[Cobro en caja o crédito]
    P --> Q[Entrega: lectura de salida, firma, garantías]
    Q --> S[Expediente de la unidad e historial del cliente actualizados]
```

Actores por tramo: asesor de servicio (A, B, D, E, O, Q), mecánico (C, H), jefe de taller (G, M, N), almacenista (J), cajero (P).

## 2. Ciclo de vida de la orden de servicio

```mermaid
stateDiagram-v2
    [*] --> Recibida
    Recibida --> EnDiagnostico: se asigna el diagnóstico
    Recibida --> Presupuestada: sin diagnóstico (DEC-169)
    Recibida --> Cancelada
    EnDiagnostico --> Presupuestada: presupuesto enviado
    EnDiagnostico --> Cancelada
    Presupuestada --> Autorizada: autorización total o parcial
    Presupuestada --> Rechazada: rechazo total
    Presupuestada --> Cancelada
    Rechazada --> Presupuestada: versión nueva (DEC-169)
    Autorizada --> EnProceso: primera actividad iniciada
    Autorizada --> EnEsperaRefaccion: alguna línea con faltante por surtir
    Autorizada --> Cancelada: sin consumo
    EnProceso --> EnEsperaRefaccion: alguna línea con faltante por surtir
    EnEsperaRefaccion --> Cancelada: sin actividad de trabajo iniciada (DEC-169)
    EnProceso --> Cancelada: sin actividad de trabajo iniciada (DEC-169)
    EnEsperaRefaccion --> EnProceso: refacción disponible
    EnProceso --> EnControlCalidad: actividades terminadas
    EnControlCalidad --> EnProceso: no pasa
    EnControlCalidad --> Terminada: pasa y cumple condiciones de cierre
    Rechazada --> Terminada: sin trabajo que ejecutar
    Terminada --> ListaParaEntrega: documento comercial generado o no requerido
    ListaParaEntrega --> Entregada: pago, crédito o autorización; firma
    ListaParaEntrega --> Terminada: documento cancelado antes de entregar
    Entregada --> [*]
    Cancelada --> [*]
```

### Transiciones y condiciones

| De | A | Quién | Condición |
|---|---|---|---|
| — | Recibida | Asesor | Datos mínimos de recepción (BR-TAL-020) |
| Recibida | En diagnóstico | Jefe de taller | Técnico asignado al diagnóstico |
| En diagnóstico | Presupuestada | Asesor | Al menos una línea; presupuesto con vigencia |
| Presupuestada | Autorizada | Asesor (registra) | Autorización con evidencia de al menos una línea (BR-TAL-004) |
| Presupuestada | Rechazada | Asesor (registra) | Rechazo con evidencia |
| Autorizada | En proceso | Mecánico | Técnico y bahía asignados |
| Autorizada, En proceso | En espera de refacción | Sistema | Alguna línea autorizada con faltante por surtir, aunque se pueda avanzar en lo demás; la marca avisa y no detiene (DEC-209, D10) |
| En espera de refacción | En proceso | Sistema | Reserva completada |
| En proceso | En control de calidad | Mecánico o jefe | Todas las actividades terminadas o canceladas con motivo |
| En control de calidad | En proceso | Jefe de taller | Resultado "no pasa" con motivo |
| En control de calidad | Terminada | Asesor, jefe de taller o gerente | Condiciones de cierre (BR-TAL-011) (DEC-209, D15) |
| Rechazada | Terminada | Asesor, jefe de taller o gerente | Sin reservas ni consumos (DEC-209, D15) |
| Terminada | Lista para entrega | Sistema | Documento comercial generado, o nada que cobrar |
| Lista para entrega | Entregada | Asesor | Condición de pago cumplida (BR-TAL-013), lectura de salida, aceptación |
| Recibida, En diagnóstico, Presupuestada, Autorizada | Cancelada | Jefe de taller; asesor, con autorización (DEC-209, D5) | Motivo; sin consumo pendiente de devolver o declarar (BR-TAL-017) |

La tabla completa de transiciones y sus condiciones es la del modelo común B de SPEC-TAL-001, que manda. Incluye las que aquí solo están en el diagrama: presupuestar sin diagnóstico, versión nueva tras un rechazo y cancelar desde En espera de refacción o En proceso sin actividad de trabajo iniciada (DEC-169), y volver a Terminada cuando el documento se canceló antes de entregar (SPEC-TAL-004, DEC-182).

El trabajo adicional **no** regresa la orden a Presupuestada: la orden sigue En proceso con la marca "complementario pendiente" y solo las líneas nuevas esperan autorización. Es un ajuste respecto del diagrama preliminar de la Fase 1, para no detener lo ya autorizado.

Una orden Entregada no se reabre. Un regreso de la unidad es una orden nueva; en E2, de tipo cliente (la orden de garantía ligada es V1; SPEC-TAL-004 §6.1, DEC-182).

## 3. Subproceso de refacciones: la orden, el inventario y el cobro

| Momento | Orden de servicio (TAL) | Inventario (INV) | Documento comercial (VEN) |
|---|---|---|---|
| Línea agregada al presupuesto | Cantidad presupuestada | Consulta de disponible | — |
| Cliente autoriza | Cantidad autorizada | Reserva a nombre de la línea | — |
| Almacén entrega al técnico | Cantidad consumida aumenta | Salida por consumo; la reserva se consume | — |
| El técnico devuelve sobrante; almacenista o jefe de taller registra la entrada (DEC-209, D12) | Cantidad consumida disminuye | Entrada por devolución de taller | — |
| Cierre técnico | Se exige que no haya reservas vivas (SPEC-TAL-004 §6.1) | El cierre no libera ninguna | Nace con cantidad consumida neta, como línea surtida por taller |
| Cobro | — | Ningún movimiento | Pago o saldo |
| Entrega | Garantías registradas | — | — |

Cada fila deja un registro distinto. Con ellos se responde, por línea: qué se presupuestó, qué se autorizó, qué salió del almacén y qué se cobró (BR-TAL-019).

## 4. Tablero de control

Columnas (una por estado abierto): Recibidas, En diagnóstico, Presupuestadas por autorizar, Autorizadas por iniciar, En proceso, En espera de refacción, En control de calidad, Listas para entrega. Tarjeta: folio, unidad, cliente, técnico, bahía, fecha prometida, días en el estado, alertas (retraso, complementario pendiente, sin aceptación). El tablero es una consulta; no captura datos (FR-TAL-045).

## 5. Procesos complementarios

| Proceso | Disparador → resultado | Entrega |
|---|---|---|
| Cita | Solicitud del cliente → cita agendada; el día de la cita se convierte en recepción | E2 simple; V1 con capacidad |
| Garantía | Reclamación → validación de vigencia → orden de garantía ligada → clasificación del costo | E2 registro; V1 reclamación y orden ligada |
| Seguimiento de lo no autorizado | Presupuesto rechazado o recomendación → lista de seguimiento en CRM; la tarea se crea a mano (DEC-209, D19) | E2 |
| Servicio preventivo | Fecha o uso alcanzado → aviso y actividad | V1 |
| Trabajo con terceros | Trabajo que el taller no hace → envío a proveedor → costo → línea de la orden | V1 |
| Liquidación de comisiones | Periodo cerrado → cálculo por mano de obra realizada | V1 (reglas pendientes, DP-29) |

## 6. Preguntas abiertas que cambian el proceso

Las diez de `01-discovery/analisis-taller.md` §9 siguen sin respuesta del cliente (DEC-041); las preguntas al cliente están en `docs/cuestionario-taller.md`. DEC-169 y DEC-209 contestan otras dudas, del dueño del producto (C1 a C3 y D4 a D22). Las que alteran el flujo y no solo los datos: si se cobra el diagnóstico rechazado; si se piden anticipos; si las refacciones del taller salen del almacén de mostrador o de uno propio; y quién revisa antes de entregar.
