# ADR-001: Monolito modular como arquitectura de aplicación

- **Estado**: Aceptado el 2026-11-30 por el dueño del producto, que también actúa como responsable técnico (DEC-059)
- **Fecha**: 2026-11-29
- **Origen**: DEC-024; D-15 §4; D-01 §3

## Contexto

El producto tiene 14 módulos, un equipo pequeño y debe correr en un servidor de oficina dentro de cada sucursal. D-15 pide evaluar el monolito modular como primera alternativa y evitar microservicios innecesarios.

## Decisión

Una sola aplicación desplegable por sucursal que contiene todos los módulos. Cada módulo es un conjunto de proyectos con fronteras verificadas: solo sus contratos son visibles para los demás. Una sola base de datos por sucursal, con tablas prefijadas por módulo.

## Alternativas consideradas

| Alternativa | Por qué no |
|---|---|
| Microservicios | Imposibles de operar en un servidor de sucursal sin personal técnico; la venta atómica (venta, pago, inventario) exigiría transacciones distribuidas. |
| Monolito sin fronteras | Más rápido al inicio; a los pocos meses el núcleo conocería al taller y el producto dejaría de ser una plataforma. |
| Módulos como complementos cargados en caliente | Flexibilidad que nadie ha pedido; complica pruebas y migraciones. |

## Consecuencias

- Una instalación, un respaldo y una actualización por sucursal.
- Las operaciones que cruzan módulos pueden ser atómicas.
- Las fronteras dependen de disciplina: se compensa con pruebas automáticas de arquitectura (NFR-MAN-01).
- Un módulo puede extraerse después, porque sus contratos ya son su frontera.
