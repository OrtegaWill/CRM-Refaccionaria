# Plantilla de captura de productos (con datos fiscales)

Archivo: `plantilla-captura-productos.csv` (UTF-8, con encabezado; una fila por producto). Los primeros cuatro campos son
los de la importación de catálogo vigente (`codigo,nombre,tipo,unidad`); el resto se agrega para facturar y arrancar.

| Columna | Qué lleva | Obligatoria para |
|---|---|---|
| `codigo`, `nombre`, `tipo`, `unidad` | Como hoy en la importación | Importar |
| `clave_prod_serv_sat` | Clave de producto o servicio del catálogo SAT (8 dígitos), la más específica que describa la refacción | **Timbrar** |
| `clave_unidad_sat` | Clave de unidad del SAT (habitual `H87` pieza) | **Timbrar** |
| `tasa_iva` | `16`, `0` o `exento` | **Timbrar** |
| `precio_lista`, `costo`, `existencia_inicial` | Datos reales del negocio | Operar |

Regla (DEC-245): si a un producto le falta `clave_prod_serv_sat`, `clave_unidad_sat` o `tasa_iva`, **se puede vender pero
no se puede timbrar**: el sistema bloquea el timbrado con un mensaje que nombra el producto y lo que falta. La venta
va a la cola de facturación pendiente (BR-FIS-001).

## Pendientes del negocio (no los inventa el equipo)
1. Claves SAT y tasa de los 389 productos, por familia y con el criterio del contador.
2. Precios, costos y existencia inicial reales.
3. Texto final del aviso de privacidad (borrador en este directorio).
4. Plazo del portal para pedir factura (recomendado: hasta el último día del mes).
5. Periodicidad de la global confirmada por el contador (inicial mensual).

Los datos reales se llenan en un archivo fuera del repositorio; esta plantilla va vacía.
Herramienta para asignar las tres claves por familia, validarlas contra el catálogo SAT del contador y reportar huecos: `refaccionarias-platform/src/backend/herramientas-fiscal/AsignacionFiscal/LEEME.md` (IT-451).
