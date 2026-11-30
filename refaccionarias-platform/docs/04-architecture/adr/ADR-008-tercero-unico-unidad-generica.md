# ADR-008: Tercero único con roles y unidad genérica del cliente

- **Estado**: Aceptado el 2026-11-30 por el dueño del producto, que también actúa como responsable técnico (DEC-059)
- **Fecha**: 2026-11-29
- **Origen**: DEC-054 (confirmado, DEC-058); D-15 §3.2 C; BR-TER-001

## Contexto

Las fuentes tratan clientes y proveedores por separado y colocan los vehículos dentro del cliente. D-15 pide una entidad común y que el núcleo no conozca el giro. El cliente de validación atiende vehículos pesados y maquinaria.

## Decisión

Un tercero por persona o empresa, con roles (cliente, proveedor, prospecto) y datos propios de cada rol en tablas de condiciones. La unidad del cliente es una entidad general de TER: tipo, identificadores, descripción y propietario con historial. La extensión automotriz le agrega los datos de vehículo en una tabla propia con la misma llave.

## Alternativas consideradas

| Alternativa | Por qué no |
|---|---|
| Tablas separadas de clientes y proveedores | Duplica a quien es ambas cosas y obliga al CRM a elegir. |
| Vehículo como entidad de la extensión automotriz | Obliga al taller a depender de ella y deja fuera maquinaria y equipo. |
| Unidad como entidad del taller | El mostrador también registra la unidad del cliente para buscar y cotizar. |

## Consecuencias

- El taller sirve para giros no automotrices.
- El CRM trabaja sobre terceros sin conocer ventas ni taller.
- La unicidad del tercero requiere detección de duplicados y, en V1, fusión.
