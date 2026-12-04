# Auditoría de aislamiento, permisos y bitácora (2026-12-04)

Revisor (Opus), solo lectura, sobre `main`. Módulos: Ventas, Caja, Inventarios, Compras, Fiscal y Finanzas.

**Hallazgos comprobados: ninguno.**

- Las escrituras exigen permiso; cinco rutas (`pos/cajas`, `inv/almacenes` y `ubicaciones`, `ven/reglas-descuento`, `pos/ventas-espera`, `pos/reembolsos`) lo comprueban dentro del caso de uso.
- Las consultas por identificador filtran empresa y sucursal; ninguna ruta las toma de la petición.
- Cambios sensibles quedan en bitácora; cancelar una venta exige autorización.
- Riesgo de diseño: el verificador de arranque no ve el permiso de las rutas que lo comprueban dentro; conviene una prueba de 403 por cada una.

**Sin revisar:** Core, Terceros, Catálogo, Automotriz, CRM, Reportes y Sincronización; autorizaciones de movimientos manuales, ajustes y reapertura de turno; bitácora de Finanzas; contratos y eventos; sin pruebas ni mutaciones.
