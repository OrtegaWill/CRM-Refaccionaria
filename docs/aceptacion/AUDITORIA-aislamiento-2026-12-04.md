# Auditoría de aislamiento, permisos y bitácora (2026-12-04)

Revisor (Opus), solo lectura, sobre `main`. Módulos: Ventas, Caja, Inventarios, Compras, Fiscal y Finanzas.

**Hallazgos comprobados: ninguno.**

- Las escrituras exigen permiso; cinco rutas (`pos/cajas`, `inv/almacenes` y `ubicaciones`, `ven/reglas-descuento`, `pos/ventas-espera`, `pos/reembolsos`) lo comprueban dentro del caso de uso.
- Las consultas por identificador filtran empresa y sucursal; ninguna ruta las toma de la petición.
- Cambios sensibles quedan en bitácora; cancelar una venta exige autorización.
- Riesgo de diseño: el verificador de arranque no ve el permiso de las rutas que lo comprueban dentro; conviene una prueba de 403 por cada una.

**Sin revisar:** Core, Terceros, Catálogo, Automotriz, CRM, Reportes y Sincronización; autorizaciones de movimientos manuales, ajustes y reapertura de turno; bitácora de Finanzas; contratos y eventos; sin pruebas ni mutaciones.

## Segunda parte (revisor, Sonnet)

Core, Terceros, Catálogo, Automotriz, CRM, Reportes y Sincronización: sin fugas entre empresas ni escrituras sin permiso en lo revisado.

1. Baja-media: la autorización de un movimiento manual no queda ligada al motivo (`MovimientoManual.cs:28-30`). Se corrige en IT-129.
2. Baja (diseño): quien edita parámetros con alcance de empresa puede escribir a nivel organización (`Parametros.cs:119-150`). Pregunta 20 para el dueño.

Sin revisar: consultas de Terceros, Catálogo y Automotriz una por una; SQL de cada reporte; activación y eventos de Sincronización; sesiones; bitácora de Finanzas; contratos entre módulos.
