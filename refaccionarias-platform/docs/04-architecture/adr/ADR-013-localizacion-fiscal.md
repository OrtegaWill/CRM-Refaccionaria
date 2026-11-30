# ADR-013: Lo fiscal como módulo de localización con adaptador de PAC

- **Estado**: Propuesto (pendiente de aceptación por el dueño del producto y el responsable técnico)
- **Fecha**: 2026-11-29
- **Origen**: DEC-018; BR-FIS-001 a BR-FIS-005; DP-15

## Contexto

La plataforma debe servir fuera del régimen fiscal mexicano y la venta no debe detenerse por el timbrado. El PAC no está elegido.

## Decisión

Ventas emite un documento comercial sin conocer el CFDI. El módulo FIS escucha y, a solicitud, genera el comprobante fiscal, lo encola y lo timbra por medio de un adaptador que oculta al proveedor. Las claves fiscales de los conceptos y los datos fiscales del receptor viven en tablas de FIS enlazadas a CAT y TER.

## Alternativas consideradas

| Alternativa | Por qué no |
|---|---|
| Campos fiscales dentro de ventas, catálogo y terceros | Ata los módulos generales a México. |
| Timbrar dentro de la transacción de la venta | Una falla del PAC o de internet detendría la caja. |

## Consecuencias

- Otro país se atiende con otro módulo de localización.
- Cambiar de PAC es cambiar un adaptador.
- Entre la venta y su factura hay un intervalo: la cola de timbrado debe ser visible y vigilada.
- El contrato del adaptador solo puede cerrarse cuando se elija el PAC.
