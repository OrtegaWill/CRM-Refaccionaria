# AsignacionFiscal (IT-451; DEC-245, DEC-252)

Herramienta de consola para llenar `clave_prod_serv_sat`, `clave_unidad_sat` y `tasa_iva` **por familia** en los 389 productos del cliente. Solo lee y escribe CSV: no toca la base ni el servidor y no viaja en el paquete de producción. **No trae ninguna clave ni tasa**: lo que falta es un hueco. El catálogo real, las hojas y las salidas viven **fuera del repositorio** (público; DEC-126, DEC-128). Todo CSV es UTF-8 (con o sin BOM), con comillas y comas válidas.

Ejecutar: `dotnet run --project herramientas-fiscal/AsignacionFiscal -c Release -- <comando> ...`

## Flujo
1. `hoja-contador --catalogo <csv> --salida <carpeta>`. Catálogo: `codigo,nombre` y opcionales `familia,tipo,unidad`. Sin `familia`, agrupa por la primera palabra del nombre (sin acentos ni mayúsculas) y marca `familia inferida, revisar` en la columna `nota`. Escribe `hoja-por-familia.csv` (`familia,cantidad,ejemplo1..3,clave_prod_serv_sat,clave_unidad_sat,tasa_iva,nota`; las tres fiscales vacías) y `excepciones-por-producto.csv` (solo encabezado `codigo,clave_prod_serv_sat,clave_unidad_sat,tasa_iva`).
2. El contador llena la hoja (y, para un producto distinto de su familia, el archivo de excepciones: una celda vacía deja la de la familia).
3. `expandir --catalogo <csv> --hoja <csv> --excepciones <csv> --catalogo-sat-productos <csv> --catalogo-sat-unidades <csv> --salida <carpeta> [--fecha AAAA-MM-DD]`. La excepción manda sobre la familia, campo por campo. Escribe `catalogo-con-datos-fiscales.csv` (columnas de `docs/propuestas/fis/plantilla-captura-productos.csv`; precio, costo y existencia vacíos), `familia-por-producto.csv` y `problemas-de-expansion.csv`. Una clave inválida **no se escribe** (queda vacía y se lista). Código 0 sin problemas, 1 con problemas.
4. `reporte --catalogo-con-datos-fiscales <csv> [--catalogo-sat-productos <csv> --catalogo-sat-unidades <csv>] [--familias <familia-por-producto.csv>] [--salida <carpeta>] [--fecha AAAA-MM-DD]`. Cuenta huecos, claves inválidas o vencidas, tasas fuera de lista y códigos duplicados. Con `--salida` escribe `reporte-detalle.csv` y `reporte-por-familia.csv`. Sin catálogos SAT solo valida el formato.

## Códigos de salida
`0` correcto · `1` hay huecos, inválidas, tasas fuera de lista o duplicados · `2` uso incorrecto (opción desconocida o repetida, archivo ausente o sin las columnas, comillas sin cerrar, fecha mal escrita, llave repetida en la hoja o en las excepciones).

## Reglas
- Clave de producto: 8 dígitos. Clave de unidad: 2 o 3 letras o dígitos (`H87`). Tasa: `16`, `0` o `exento` (sin mayúsculas ni `%`). Sin valores por omisión.
- Catálogos SAT: los aporta la persona (no se descargan ni se incluyen). Formato `clave,descripcion,fecha_inicio,fecha_fin`, fechas `AAAA-MM-DD`, `fecha_fin` vacía = sin fin. Se valida que la clave exista y esté vigente en `--fecha` (por omisión, hoy).
- Salidas reproducibles: misma entrada, mismos bytes. La consola muestra solo conteos, nunca nombres ni códigos de productos.

## Trampas
- Las familias inferidas por la primera palabra pueden partir una familia real (`Balata` / `Balatas`): se revisan en la hoja.
- La normalización de acentos es propia (la globalización invariante no trae ICU).
- Pruebas: `AsignacionFiscal.Pruebas`, sin base de datos, con datos ficticios marcados DEMO y un catálogo SAT mínimo de prueba.
