# Análisis especializado del módulo de taller

Fase 1 — 2026-11-29

## 1. Punto de partida

Las fuentes definen el taller en tres módulos tomados de SIRE ERP: M-19 Órdenes de servicio (27 opciones), M-20 Expediente por unidad (12) y M-21 Diagnóstico, evidencia y WhatsApp (16) [D-02 §5]. Además hay funciones de taller incrustadas en cinco módulos del MVP: cobrar la orden en el POS (M-10), reservar o descargar refacciones (M-11), facturar la orden (M-12), catálogo de servicios y precio mínimo (M-17), expediente y garantías del cliente (M-18).

El flujo declarado es "Recepciona, Notifica, Repara, Entrega". Es una lista de funciones, no un proceso: no hay transiciones, condiciones de avance ni reglas de integración con inventario y ventas.

Dato de contexto: el cliente de validación vende muelles y refacciones de tractocamión, la orden admite "vehículo, maquinaria o equipo" y registra "horas de uso", y el único catálogo de servicios citado es de muelles. El taller debe diseñarse para **unidades**, no solo para automóviles (DP-08).

## 2. Cobertura frente a los componentes H.1 a H.13

Cobertura: **Alta** = lo esencial está en las fuentes; **Parcial**; **Nula**.

| Componente (D-15 §3.2 H) | Lo que hay en las fuentes | Cobertura | Lo que falta |
|---|---|---|---|
| H.1 Recepción | Unidad, VIN, placa, kilometraje, horas, gasolina, condiciones, fallas reportadas, checklist dinámico, pertenencias, firma digital, comprobante, fotos | **Alta** | Qué campos son obligatorios y cuáles configurables; versión y motor; quién recibe; recepción sin cita o con cita; recepción de unidad de un cliente nuevo |
| H.2 Expediente | Búsqueda por placa, VIN, serie, cliente o folio; historial de servicios, refacciones, costos, observaciones | **Alta** | Cambio de propietario; unidad sin placa o sin VIN (maquinaria); fusión de expedientes duplicados |
| H.3 Orden de servicio | Folio, ocho estatus, bitácora | Parcial | Máquina de estados con transiciones válidas; cancelación; rechazo del presupuesto; reapertura; condiciones obligatorias de cierre |
| H.4 Diagnóstico e inspección | Fallas reportadas, diagnóstico con fotos por hallazgo, observaciones técnicas | Parcial | Inspección inicial separada del diagnóstico; recomendaciones y trabajos sugeridos no autorizados; catálogo de fallas (opcional) |
| H.5 Cotización y autorización | Presupuesto desglosado, aprobación remota, presupuestos complementarios, "trabajos autorizados" | Parcial | Autorización parcial por concepto; rechazo; vigencia; versiones del presupuesto; evidencia de la autorización (quién, cuándo, por qué medio, qué versión); anticipos; servicios externos; cargo por diagnóstico si se rechaza |
| H.6 Mecánicos y técnicos | Mecánico responsable, técnicos asignados, tiempos, control de tiempos de respuesta, comisiones | Parcial | Catálogo de técnicos con especialidades; disponibilidad; varios técnicos por orden y por actividad; tiempo estimado frente a real; reglas de comisión |
| H.7 Refacciones | "Cargar refacciones e insumos; quedan reservados o descargados" | **Baja y contradictoria** | Todo el ciclo: solicitud, disponibilidad, reserva, surtido, entrega al técnico, consumo, devolución de sobrante, sustitución, refacción que no hay y se debe comprar, refacción que trae el cliente |
| H.8 Ejecución | Actividades realizadas, bitácora con fecha, hora, técnico y acción | Parcial | Actividades planeadas frente a realizadas; incidencias; trabajos pendientes; validación del supervisor |
| H.9 Calidad y entrega | Estatus "concluido" y "listo para entrega"; notificación; fotos del trabajo terminado | **Baja** | Lista de verificación de calidad; pruebas; autorización de salida; kilometraje de salida; firma de entrega; entrega con saldo pendiente |
| H.10 Garantías | Controlar garantías otorgadas; consultar activas en refacciones y mano de obra; garantía por línea de mano de obra | Parcial | Vigencia por tiempo o kilometraje; condiciones; reclamación; orden de reingreso ligada a la original; quién absorbe el costo; garantía del proveedor de la refacción |
| H.11 Agenda y capacidad | Asignar bahía "en tiempo real"; alerta de próximo servicio | **Nula** | Citas, calendario, capacidad por bahía y técnico, reprogramación, cancelación, prioridad, compatibilidad bahía–tipo de unidad |
| H.12 Integración comercial y financiera | Cobrar la orden sin recapturar; facturar con un clic | Parcial y ambigua | Momento exacto en que nace el documento comercial; anticipos; crédito; cómo se evita duplicar importes y movimientos |
| H.13 Indicadores | Servicios más solicitados; rentabilidad por taller; tiempos por mecánico | Baja | Los doce indicadores de D-15 con fórmula, fuente y periodicidad |

Funciones existentes que D-15 **no** menciona y que deben conservarse: comisiones a mecánicos (CAP-126), checklist dinámico por tipo de equipo (CAP-121), inventario de pertenencias, comunicación por WhatsApp con el cliente (CAP-135), recepción móvil (CAP-136), mantenimiento preventivo programado para flotillas (CAP-132) y catálogo de servicios de muelles (CAP-128).

## 3. Los tres conceptos que deben quedar separados

Las fuentes los mezclan ("cerrar la orden: cobro, facturación y guardado en el historial"). La propuesta es tratarlos como tres objetos con ciclo de vida propio, enlazados por referencias.

| Concepto | Qué representa | Módulo dueño | Nace cuando | Termina cuando |
|---|---|---|---|---|
| Orden de servicio | El trabajo que debe hacerse a la unidad | TAL | Se recibe la unidad | Se entrega la unidad (o se cancela) |
| Consumo de inventario | La refacción que salió físicamente del almacén | INV | El almacén entrega la pieza al técnico | Es inmutable; un sobrante se devuelve con otro movimiento |
| Documento comercial | Lo que se cobra al cliente | VEN | Se cierra técnicamente la orden (o antes, como anticipo) | Se paga o queda como saldo en cuentas por cobrar |

Consecuencias de la separación:

- Una orden puede consumir refacciones que no se cobran (garantía, cortesía, error del taller) y cobrar conceptos que no consumen inventario (mano de obra, servicio externo).
- Lo presupuestado, lo autorizado, lo consumido y lo cobrado son cuatro cantidades distintas y las cuatro deben poder consultarse por línea.
- El historial del vehículo se alimenta de la orden; el historial comercial del cliente, del documento comercial.

## 4. Propuesta de integración con inventario (PROPUESTO — resuelve C-22)

Las fuentes dan dos momentos incompatibles para la salida de inventario. Se propone un solo esquema, apoyado en las reglas ya confirmadas (inventario append-only, apartado que no es salida, todo movimiento nace de un documento):

| Paso | Evento en el taller | Efecto en inventario | Efecto comercial |
|---|---|---|---|
| 1 | Se agrega una refacción al presupuesto | Ninguno (solo consulta de disponibilidad) | Ninguno |
| 2 | El cliente autoriza la línea | **Reserva** a nombre de la línea de la orden | Ninguno |
| 3 | El almacén entrega la pieza al técnico | **Salida por consumo de orden de servicio**; se libera la reserva | Ninguno |
| 4 | El técnico devuelve un sobrante | **Entrada por devolución de taller**, referenciada a la salida | Ninguno |
| 5 | Se sustituye una pieza | Devolución de la original (paso 4) y nueva salida (paso 3) | La línea del presupuesto cambia y puede requerir nueva autorización |
| 6 | Cierre técnico de la orden | Se liberan reservas no surtidas | Se genera el documento comercial con las líneas a cobrar |
| 7 | Cobro en caja | **Ninguno** | Pago o saldo pendiente |

Controles contra el doble descuento:

1. Cada movimiento de salida lleva la referencia de la línea de la orden y una clave de idempotencia; no puede existir más salida neta que la cantidad autorizada sin una nueva autorización.
2. Las líneas de un documento comercial originado en una orden de servicio se marcan como "surtidas por taller": el proceso de venta no genera movimiento de inventario para ellas.
3. La orden no puede cerrarse con reservas vivas ni con salidas no conciliadas contra lo cobrado, lo cubierto por garantía o lo declarado como merma.

Casos que deben decidirse con el negocio: refacción que trae el cliente, refacción sin existencia que se compra para la orden (compra dirigida), insumos de consumo general que no se cargan pieza por pieza (grasa, estopa), y si se permite entregar piezas al técnico antes de la autorización.

## 5. Ciclo de vida propuesto de la orden (PROPUESTO — base para la Fase 2)

Se parte de los ocho estatus de D-02 y se agregan los que faltan para cubrir D-15. Los nombres definitivos y las transiciones se fijan en la Fase 2.

```mermaid
stateDiagram-v2
    [*] --> Recibida
    Recibida --> EnDiagnostico
    EnDiagnostico --> Presupuestada
    Presupuestada --> Autorizada: autorización total o parcial
    Presupuestada --> Rechazada: el cliente no autoriza
    Autorizada --> EnProceso: técnico y bahía asignados
    EnProceso --> EnEsperaRefaccion
    EnEsperaRefaccion --> EnProceso
    EnProceso --> Presupuestada: trabajo adicional requiere autorización
    EnProceso --> EnControlCalidad: actividades terminadas
    EnControlCalidad --> EnProceso: no pasa
    EnControlCalidad --> Terminada: pasa (cierre técnico)
    Terminada --> ListaParaEntrega: documento comercial generado
    ListaParaEntrega --> Entregada: pago o crédito aprobado, firma
    Rechazada --> ListaParaEntrega: se cobra diagnóstico si aplica
    Recibida --> Cancelada
    EnDiagnostico --> Cancelada
    Entregada --> [*]
    Cancelada --> [*]
```

Diferencias respecto de las fuentes: se agregan Autorizada, Rechazada, En control de calidad y Cancelada; "Cotizado" pasa a llamarse Presupuestada para no confundirla con la cotización de ventas; "Concluido" se precisa como Terminada (cierre técnico).

Condiciones de cierre que las fuentes no definen y que deberán convertirse en reglas BR-TAL: todas las líneas autorizadas están realizadas o canceladas con motivo; no hay reservas vivas; el consumo está conciliado; el control de calidad está aprobado; hay kilometraje de salida; el documento comercial existe; y la entrega solo procede con pago, crédito aprobado o autorización expresa.

La garantía no es un estado de la orden: es un periodo que nace en la entrega. Una reclamación abre una **nueva orden de tipo garantía** ligada a la original.

## 6. Tablero de control del taller (PROPUESTO)

D-15 lo recomienda y ninguna fuente lo contiene. Columnas mínimas, alineadas con el ciclo anterior: unidades recibidas, diagnósticos pendientes, presupuestos por autorizar, en proceso (con técnico y bahía), en espera de refacción, en control de calidad, listas para entregar. Cada tarjeta muestra folio, unidad, cliente, fecha prometida y alerta de retraso. Es una consulta sobre las órdenes; no agrega datos.

## 7. Dependencias del taller con otros módulos

| Necesita de | Qué | Tipo |
|---|---|---|
| CORE | Usuarios, permisos, autorizaciones, folios, archivos (fotos, firmas), bitácora | Obligatoria |
| TER | Cliente y contactos | Obligatoria |
| AUT | Vehículo o unidad del cliente | Obligatoria (o TAL define su propia "unidad" si el giro no es automotriz) |
| CAT | Servicios de mano de obra, productos, precios | Obligatoria |
| INV | Disponibilidad, reserva, salida, devolución | Obligatoria si el taller usa refacciones del almacén |
| VEN | Documento comercial, anticipos, cobro | Obligatoria para cobrar |
| FIN | Saldo pendiente, crédito | Opcional |
| FIS | Factura de la orden | Opcional |
| CRM | Recordatorios de servicio, seguimiento de presupuestos no autorizados | Opcional |
| Mensajería | Avisos y aprobación remota | Opcional |

El taller depende de ventas, no al revés: ventas no debe conocer la orden de servicio más allá de una referencia de origen en el documento. Así se evita la dependencia circular que hoy insinúan M-10 y M-19.

## 8. Qué entraría en la primera entrega de taller

Propuesta para discutir en DP-02. "Sí" significa necesario para validar el flujo de 18 pasos de D-15 §8.

| Función | Primera entrega de taller | Después |
|---|---|---|
| Recepción con checklist, fotos y firma | Sí | |
| Expediente e historial por unidad | Sí | Cambio de propietario |
| Orden con ciclo de vida completo | Sí | |
| Diagnóstico con evidencia | Sí | Catálogo de fallas |
| Presupuesto, autorización total o parcial con evidencia, adicionales | Sí | Aprobación remota por liga o WhatsApp |
| Asignación de técnico y bahía | Sí (asignación simple) | Especialidades, carga de trabajo |
| Refacciones: reserva, entrega, consumo, devolución | Sí | Compra dirigida, sustitución asistida |
| Mano de obra de catálogo y libre | Sí | |
| Registro de actividades y tiempos | Sí (inicio y fin) | Productividad |
| Control de calidad con lista de verificación | Sí (lista simple) | Pruebas configurables |
| Documento comercial, pago o saldo, entrega | Sí | |
| Garantía | Registro de vigencia en la entrega | Reclamaciones y reingresos |
| Citas | Cita simple (fecha, cliente, unidad, motivo) | Agenda con capacidad |
| Tablero de control | Sí | |
| Comisiones a mecánicos | | Sí |
| WhatsApp, app móvil nativa | | Sí |
| Indicadores | Órdenes abiertas y terminadas, cumplimiento de fecha prometida | El resto |

## 9. Preguntas al negocio

1. ¿El cliente opera hoy un taller? ¿Cuántas bahías y cuántos mecánicos? ¿Qué unidades atiende (tractocamión, remolque, camioneta, maquinaria)?
2. ¿Cómo autoriza hoy el cliente un trabajo: en persona, por teléfono, por WhatsApp? ¿Se firma algo?
3. ¿Las refacciones del taller salen del mismo almacén que el mostrador o hay un almacén de taller?
4. ¿Se cobra el diagnóstico cuando el cliente no autoriza la reparación?
5. ¿Se piden anticipos? ¿En qué casos?
6. ¿Se envían trabajos a terceros (torno, rectificado, alineación)?
7. ¿Qué garantía se da en mano de obra y en refacciones, y cómo se atiende una reclamación?
8. ¿Cómo se pagan las comisiones a los mecánicos?
9. ¿Se trabaja con citas o por orden de llegada?
10. ¿Quién revisa el trabajo antes de entregar?
