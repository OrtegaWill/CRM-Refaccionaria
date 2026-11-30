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
    Recibida --> Cancelada
    EnDiagnostico --> Presupuestada: presupuesto enviado
    EnDiagnostico --> Cancelada
    Presupuestada --> Autorizada: autorización total o parcial
    Presupuestada --> Rechazada: rechazo total
    Presupuestada --> Cancelada
    Autorizada --> EnProceso: primera actividad iniciada
    Autorizada --> EnEsperaRefaccion: falta una refacción para iniciar
    Autorizada --> Cancelada: sin consumo
    EnProceso --> EnEsperaRefaccion: falta una refacción
    EnEsperaRefaccion --> EnProceso: refacción disponible
    EnProceso --> EnControlCalidad: actividades terminadas
    EnControlCalidad --> EnProceso: no pasa
    EnControlCalidad --> Terminada: pasa y cumple condiciones de cierre
    Rechazada --> Terminada: sin trabajo que ejecutar
    Terminada --> ListaParaEntrega: documento comercial generado o no requerido
    ListaParaEntrega --> Entregada: pago, crédito o autorización; firma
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
| En proceso | En espera de refacción | Sistema o asesor | Línea autorizada sin existencia |
| En espera de refacción | En proceso | Sistema | Reserva completada |
| En proceso | En control de calidad | Mecánico o jefe | Todas las actividades terminadas o canceladas con motivo |
| En control de calidad | En proceso | Jefe de taller | Resultado "no pasa" con motivo |
| En control de calidad | Terminada | Jefe de taller | Condiciones de cierre (BR-TAL-011) |
| Rechazada | Terminada | Asesor | Sin reservas ni consumos |
| Terminada | Lista para entrega | Sistema | Documento comercial generado, o nada que cobrar |
| Lista para entrega | Entregada | Asesor | Condición de pago cumplida (BR-TAL-013), lectura de salida, aceptación |
| Recibida, En diagnóstico, Presupuestada, Autorizada | Cancelada | Asesor con autorización | Motivo; sin consumo pendiente de devolver o declarar (BR-TAL-017) |

El trabajo adicional **no** regresa la orden a Presupuestada: la orden sigue En proceso con la marca "complementario pendiente" y solo las líneas nuevas esperan autorización. Es un ajuste respecto del diagrama preliminar de la Fase 1, para no detener lo ya autorizado.

Una orden Entregada no se reabre. Un regreso de la unidad es una orden nueva, de garantía o normal, ligada a la anterior.

## 3. Subproceso de refacciones: la orden, el inventario y el cobro

| Momento | Orden de servicio (TAL) | Inventario (INV) | Documento comercial (VEN) |
|---|---|---|---|
| Línea agregada al presupuesto | Cantidad presupuestada | Consulta de disponible | — |
| Cliente autoriza | Cantidad autorizada | Reserva a nombre de la línea | — |
| Almacén entrega al técnico | Cantidad consumida aumenta | Salida por consumo; la reserva se consume | — |
| Técnico devuelve sobrante | Cantidad consumida disminuye | Entrada por devolución de taller | — |
| Cierre técnico | Se verifica que no haya reservas vivas | Reservas no surtidas liberadas | Nace con cantidad consumida neta, como línea surtida por taller |
| Cobro | — | Ningún movimiento | Pago o saldo |
| Entrega | Garantías registradas | — | — |

Cada fila deja un registro distinto. Con ellos se responde, por línea: qué se presupuestó, qué se autorizó, qué salió del almacén y qué se cobró (BR-TAL-019).

## 4. Tablero de control

Columnas (una por estado abierto): Recibidas, En diagnóstico, Presupuestadas por autorizar, Autorizadas por iniciar, En proceso, En espera de refacción, En control de calidad, Listas para entrega. Tarjeta: folio, unidad, cliente, técnico, bahía, fecha prometida, días en el estado, alertas (retraso, complementario pendiente, sin aceptación). El tablero es una consulta; no captura datos (FR-TAL-045).

## 5. Procesos complementarios

| Proceso | Disparador → resultado | Entrega |
|---|---|---|
| Cita | Solicitud del cliente → cita agendada; el día de la cita se convierte en recepción | E2 simple; V1 con capacidad |
| Garantía | Reclamación → validación de vigencia → orden de garantía ligada → clasificación del costo | E2 registro; V1 reclamación |
| Seguimiento de lo no autorizado | Presupuesto rechazado o recomendación → actividad de seguimiento en CRM | E2 |
| Servicio preventivo | Fecha o uso alcanzado → aviso y actividad | V1 |
| Trabajo con terceros | Trabajo que el taller no hace → envío a proveedor → costo → línea de la orden | V1 |
| Liquidación de comisiones | Periodo cerrado → cálculo por mano de obra realizada | V1 (reglas pendientes, DP-29) |

## 6. Preguntas abiertas que cambian el proceso

Las diez de `01-discovery/analisis-taller.md` §9 siguen abiertas (DEC-041). Las que alteran el flujo y no solo los datos: si se cobra el diagnóstico rechazado; si se piden anticipos; si las refacciones del taller salen del almacén de mostrador o de uno propio; y quién revisa antes de entregar.
