# Decisiones para Ortega (propuesta del coordinador, 2026-12-06)

Cada fila trae mi recomendación. Si autorizas todo, responde «autorizo la propuesta»; para cambiar una, indica su número.

| # | Decisión | Qué desbloquea | Recomendación |
|---|---|---|---|
| 1 | **Delegación hasta el 19-dic** para aprobar lo necesario de tu parte (especificaciones, dudas de negocio con recomendación escrita, ratificaciones), con las exclusiones de DEC-237 y un resumen diario en CHECKPOINT. Reemplaza a DEC-240, vencida | Evita lagunas nocturnas (7 h el 6-dic) | **Sí** |
| 2 | DN-I-07: permiso nuevo `inv.existencia.consultar_red_cantidad` (Administrador de empresa, Gerente de sucursal y Almacenista) que separa la cantidad exacta de «hay / no hay» | IN1 completa (campo `disponible`) | **Sí** |
| 3 | `rep.crm.consultar` con los mismos roles que `crm.actividad.consultar_todas` | RP1 (reportes) | **Sí** |
| 4 | Aviso crítico fuera de «leer todos»: mantener lo aprobado (DEC-238) | AV1 sin SC | **Mantener** |
| 5 | Monto ponderado del embudo: mantener lo aprobado | CR1 a CR4 | **Mantener** |
| 6 | El asesor de servicio ve lo que tiene a cargo (como el vendedor) hasta CR6; «lo del taller» llega con CR6 | CR1 | **Sí** |
| 7 | Lecturas de requisición y cotización con COM apagado: no entran a la lista de DEC-212 (quedan negadas) | Cierra V1-b | **No entran** |
| 8 | `fechaPago` de pago a proveedor: solo hasta hoy local, sin tope hacia atrás (T5, ya ratificada) | Nada; confirma | **Mantener** |
| 9 | V2: DV2-01 = A (solo servidor caído con internet), DV2-06 = B (credencial de emergencia propia), DV2-19 = B (posponer lotes y series). Con eso se aprueban ADR-015 y las SPEC V2 | Arranque de V2 al cerrar V1 | **Sí** |
| 10 | Punto 5 del plan 19-dic: tus fechas de proveedor, contador, demo y equipo real | Calendario real de lo operado | **Dame las fechas** |
| 11 | Datos del cliente «pendiente de dato» (fuera del repositorio): formas de pago a proveedor, motivos de reversa, cancelación y cierre, límites de autorización de compra y traspaso, tolerancias, rangos de antigüedad, calendario laboral del taller, umbrales del tablero | Quitar avisos «pendiente de dato» en pantallas | **Pídelos al cliente** |
| 12 | Fiscal real y SPEC-FIS-002 (sin PAC): seguir excluido | Nada del 19-dic | **Dejar fuera** |
| 13 | Opcional: más memoria para el servidor de pruebas (hoy 8 GB; carga 10-12, MySQL 3 GB) | Más programadores a la vez | **Recomendado si es posible** |
