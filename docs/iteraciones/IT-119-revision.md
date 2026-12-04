# IT-119 — Revisión (revisor, Opus, por lectura, 2026-12-04)

**Ciclo 1: FALLA.** Bloqueante (`CancelarComprobante.cs:106`): se puede cancelar con 02 un sustituto mientras el original espera el acuse de la 01; si el receptor rechaza la 02 tras el acuse, el sustituto queda sin amparar y la venta admite un segundo ingreso (BR-FIS-002). El resto del foco pasa. Para decidir: `autorizacionId` y límite en «sustituir». **Decisión del coordinador (DEC-190):** se conservan (sin ellos se cancela por encima del tope del rol) y se anotan en la especificación, por confirmar. En corrección.

**Ciclo 2: PASA** (`bbf2ebe2`; Arquitectura 349/349, Fiscal 303 unitarias y 84/84 de integración); fusionar exige la CI. Menor: cancelar un sustituto mientras la cola lo timbra toma los bloqueos en orden inverso; MySQL abortaría una de las dos transacciones; falta confirmar que la cola reintenta.
