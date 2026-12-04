IT-158, ciclo 1 (774342de, f3aa9653): PASA en revisión estática; no compilé ni corrí pruebas (CP-CORE-59, mutación y CI no verificados por mí).
Costos: la única ruta de la bitácora (GET /core/bitacora, `Core.Api/RutasTransversales.cs:34`; sin detalle ni exportación aparte) oculta antes de responder (`Bitacora.cs:109-131`); los filtros no buscan por valor.
Escritores revisados (CAT, COM, INV, VEN): solo hallé costo como `costoReferencia` (`Conceptos.cs:464,488`), declarado en `CatalogoModulo.cs:21`; el otro lector, el historial de concepto, tiene su ocultamiento previo (no cambia aquí). Margen mínimo queda visible, como dice la ficha.
Núcleo: sigue sin conocer el giro; CORE recibe permiso y nombres de campo genéricos (`DeclaracionCore.cs:30`) y no lee tablas de otro módulo. Archivos dentro de la reserva.
Observación no bloqueante: la protección es por nombre de campo; todo costo nuevo que se anote en bitácora debe declararse en su módulo.
