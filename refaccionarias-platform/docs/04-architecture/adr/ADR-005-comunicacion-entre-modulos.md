# ADR-005: Comunicación entre módulos: contratos en proceso y eventos

- **Estado**: Aceptado el 2026-11-30 por el dueño del producto, que también actúa como responsable técnico (DEC-059)
- **Fecha**: 2026-11-29
- **Origen**: D-15 §3.3, §7 (7)

## Contexto

Los módulos deben colaborar sin conocerse por dentro y sin ciclos. Algunas colaboraciones deben ser atómicas (venta e inventario); otras son opcionales (CRM escucha al taller).

## Decisión

Dos mecanismos. (1) Llamada en proceso a una interfaz del paquete de contratos del módulo proveedor, dentro de la misma transacción, para dependencias obligatorias y para efectos que deben ser atómicos. (2) Evento publicado en la transacción y entregado después de confirmarla, para integraciones opcionales. Las llaves foráneas entre módulos solo siguen el sentido de una dependencia obligatoria; las referencias a documentos de origen son genéricas (tipo e identificador).

## Alternativas consideradas

| Alternativa | Por qué no |
|---|---|
| Solo eventos | Desacopla más; hace eventual lo que debe ser inmediato, como la existencia tras una venta. |
| Acceso directo a tablas de otros módulos | Rápido de programar; destruye las fronteras. |
| Llamadas HTTP entre módulos | Costo de red y de fallas parciales sin beneficio dentro de un mismo proceso. |

## Consecuencias

- Las reglas de dependencia son verificables automáticamente.
- Un módulo opcional ausente se resuelve con una implementación nula de su contrato o con la ausencia de quien escucha.
- Las referencias genéricas no tienen integridad referencial en la base: se validan en la aplicación y se revisan con una verificación periódica.
