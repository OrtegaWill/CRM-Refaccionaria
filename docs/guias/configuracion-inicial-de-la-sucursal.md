# Configuración inicial de la sucursal (después del instalador, modo 2)

> Guía para el dueño del proyecto y para quien arranca una sucursal (refaccionaria con taller).
> Elaborada el 2026-12-18 leyendo el código de `main` (servidor `src/backend/Modulos/*`,
> migraciones `database/migrations/*`, aplicación `src/frontend/aplicacion`) y las
> especificaciones de `refaccionarias-platform/docs/08-specifications/`. Si el código cambia,
> regenere las plantillas: el guion se detiene si un importador cambió sus columnas.
> Sin datos reales: todo ejemplo es inventado y lleva la palabra EJEMPLO.

## 0. Punto de partida: qué deja hecho el instalador (modo 2)

| Ya queda | Evidencia |
|---|---|
| Organización, empresa (razón social, identificador fiscal, moneda, zona horaria, precios con o sin impuesto) y sucursal | `PrimeraConfiguracion.cs:60-106`; `instalador/LEEME.md` «Instalar» |
| Primer administrador con rol «Administrador de empresa» (copia del semilla), alcance empresa, contraseña temporal de 48 h | `PrimeraConfiguracion.cs:114-170` |
| **Todas las series de folio** de la sucursal (prefijo con el código de sucursal, longitud por omisión) | `PrimeraConfiguracion.cs:108-112`, `Core.Aplicacion/Transversales/SeriesDeSucursal.cs:17-48` |
| Catálogos del SAT (si salió con código 0; con 4, repetir `comando cargar-catalogos-fiscales`) | `instalador/LEEME.md` «Modos de instalación» |
| Código de activación de la primera PC (15 min, un solo uso) y respaldo programado (si se dieron `--respaldo-*`) | `instalador/LEEME.md` «Qué hace, en orden» y «Respaldo programado» |
| Semillas de la plataforma: 12 roles semilla, monedas MXN y USD, formas de pago `efectivo`, `tarjeta`, `transferencia` (con su nombre llano desde `core/0030`), tipos de PC, el cliente «Público en general», definiciones de parámetros con su valor por omisión | `core/0003`, `core/0012`, `core/0016` (roles); `core/0005_…sql:426-433` y `core/0030` (monedas y formas de pago); `syn/0001_…sql:38-43` (tipos de PC); `ter/0001_…sql:345-349` (público en general) |

**Lo que NO trae una base limpia y hay que cargar:** usuarios, PCs adicionales, almacenes,
cajas, **motivos** (catálogo vacío), unidades de medida, categorías, marcas, impuestos, listas
de precio, clientes y proveedores, productos, precios, existencias, crédito, catálogo
automotriz, taller y configuración fiscal.

**Dos pantallas están apagadas en la instalación limpia** (`aplicacion/src/app/entorno.ts`:
`fis: false`, `taller: false`): Configuración fiscal y Taller. Solo la demostración (modo 3)
las enciende con `wwwroot/banderas.json` (`instalador/LEEME.md` «Banderas de la demo»).
Encenderlas en una sucursal productiva es decisión del dueño (ver §4).

**Sucursal sin central:** las rutas marcadas «escritura del central» (catálogo, importación de
conceptos) solo se cierran si hay un enlace vigente con el central
(`Core.Contratos/DatosDelCentral.cs:42-49`). Una sucursal sola las escribe con normalidad.

## 1. Tabla resumen

| Paso | Qué | Plantilla (`plantillas-importacion/`) | ¿Importable hoy? | Módulo |
|---|---|---|---|---|
| 1 | Revisar empresa, sucursal, series; cambiar contraseña | — | No aplica | CORE |
| 2 | Roles y usuarios | `04-usuarios-y-roles.xlsx` | No (captura) | CORE |
| 3 | PCs (dispositivos) | `05-pcs-y-cajas.xlsx` (hoja PCs) | No (captura) | SYN |
| 4 | Parámetros generales | — (ver tabla §2.4) | No (captura) | CORE y todos |
| 5 | Motivos, formas de pago, monedas | `06-motivos-y-formas-de-pago.xlsx` | No (captura) | CORE |
| 6 | Almacenes y ubicaciones | `03-almacenes-y-ubicaciones.xlsx` | No (captura) | INV |
| 7 | Unidades, categorías, marcas | `01-unidades-categorias-marcas.xlsx` | No (captura) | CAT |
| 8 | Impuestos y listas de precio | `02-impuestos-y-listas-de-precio.xlsx` | No (captura) | CAT |
| 9 | Productos, servicios y precios | `08-catalogo-conceptos-y-precios.xlsx` | **Sí** (CSV) | CAT |
| 10 | Clientes y proveedores | `07-terceros-clientes-proveedores.xlsx` | **Sí** (CSV) | TER |
| 11 | Existencia inicial | `09-existencia-inicial.xlsx` | **Sí** (CSV) | INV |
| 12 | Crédito de clientes y saldos iniciales | `11-lineas-de-credito.xlsx` / `10-saldos-iniciales-clientes.xlsx` | Línea: No · Saldos: **Sí** (CSV) | FIN |
| 13 | Cajas | `05-pcs-y-cajas.xlsx` (hoja Cajas) | No (captura) | POS |
| 14 | Catálogo automotriz | `12-catalogo-automotriz-paquete.xlsx` | **Sí** (ZIP de CSV) | AUT |
| 15 | Taller | `13-taller-tecnicos-bahias.xlsx` | No (captura; pantalla apagada) | TAL |
| 16 | Fiscal | `14-datos-fiscales-para-el-contador.xlsx` | No (captura; pantalla apagada, sin PAC) | FIS |
| 17 | Respaldo, licencia y verificación final | — | No aplica | INS, SYN |

Opcionales que pueden ir después del arranque: productos por proveedor (`/compras/productos-proveedor`),
mínimos y máximos (`/existencias/minimos`), margen mínimo (`/catalogo/margenes`), reglas de
descuento (`/ventas/reglas`), política y precios por sucursal, clasificaciones y etapas de CRM.
Ninguno tiene importador.

## 2. Pasos en orden

Formato de cada paso: **qué es · por qué aquí · dónde · importación · obligatorio · pregunta al cliente.**

### 2.1 Paso 1 — Revisar lo que creó el instalador
- **Qué:** entrar con el administrador, cambiar la contraseña temporal y revisar empresa, sucursal y series.
- **Por qué aquí:** todo dato posterior pertenece a esa empresa y sucursal, que salen de la sesión (BR-CORE-001/002).
- **Dónde:** `/administracion/sucursales` (Sucursales y empresa), `/administracion/series` (Series de folios).
- **Importación:** no. **Obligatorio:** sí.
- **Pregunta:** ¿la razón social, el código de sucursal, la zona horaria y «precios con impuesto» son correctos? ¿Desea un prefijo de folio distinto al generado?

### 2.2 Paso 2 — Roles y usuarios
- **Qué:** usuarios con sus roles y alcance (empresa o sucursal).
- **Por qué aquí:** cada carga posterior exige permisos (importar terceros, administrar productos, consultar costo, registrar movimientos, cargar saldos); el técnico de taller es un usuario. Depende solo del paso 1.
- **Dónde:** `/administracion/roles` (los 12 roles semilla no se asignan: se copian y se asigna la copia, `PrimeraConfiguracion.cs:148-161`) y `/administracion/usuarios`. Campos de la API: nombre de acceso, nombre; asignación: rol, tipo de alcance, alcance (`Core.Api`, `PeticionDeUsuario`, `PeticionDeAsignacion`). La contraseña inicial la genera el servidor.
- **Importación:** no hay. Plantilla para entrega: `04-usuarios-y-roles.xlsx`.
- **Obligatorio:** sí (al menos cajero, vendedor y almacenista, o los roles que use).
- **Pregunta:** ¿quién trabaja en la sucursal y con qué puesto? ¿Quién autoriza excepciones (descuentos, precio bajo costo, negativos)? ¿Límites de descuento por rol?

### 2.3 Paso 3 — PCs
- **Qué:** activar cada PC (caja, mostrador, almacén, administración, taller) con su código.
- **Por qué aquí:** sin PC activada no se entra (la PC firma con su par de claves); la caja (paso 13) se liga a una PC; el tipo de PC decide qué módulos abre (`syn/0001_…sql:38-43`).
- **Dónde:** `/administracion/pcs` (código nuevo) o `comando codigo-primera-pc` (`instalador/LEEME.md`); antes, `confiar-pc` en cada equipo (`docs/guias/lista-verificacion-post-instalacion.md` §C).
- **Importación:** no. **Obligatorio:** sí.
- **Pregunta:** ¿cuántas PCs y de qué tipo? ¿Cuál es la caja?

### 2.4 Paso 4 — Parámetros generales
- **Qué:** valores de operación por organización, empresa o sucursal. Varios vienen **vacíos** y, mientras lo estén, la función queda apagada.
- **Por qué aquí:** algunos se llenan después de crear su dato (almacén, lista, concepto); conviene revisarlos ahora y volver al terminar los pasos 6, 8, 9 y 15.
- **Dónde:** `/administracion/parametros`. **Importación:** no.
- **Pregunta:** cada valor de la tabla es del negocio; no se inventa.

| Parámetro | Por omisión | Efecto si se deja así | Se llena después de |
|---|---|---|---|
| `ven.almacen_venta` | vacío | la venta debe indicar almacén por línea | paso 6 |
| `ven.almacen_no_vendible` | vacío | la devolución no vendible debe indicar almacén | paso 6 |
| `ven.lista_precio_por_omision` | vacío | el cliente sin lista propia no tiene precio de referencia | paso 8 |
| `ven.cotizacion_vigencia_dias` | vacío | **no se cotiza** | — |
| `ven.cancelacion_dias` / `ven.devolucion_dias` | vacío | cancelar solo el mismo día / no se revisa plazo de devolución | — |
| `inv.negativo_permitido` | false | sin existencia no se vende (BR-INV-006) | — |
| `pos.tolerancia_diferencia` | 0 | toda diferencia en el corte pide autorización | — |
| `com.tolerancia_recepcion`, `com.danados_destino`, `com.almacen_danados`, `com.tolerancia_documento_proveedor` | 0 / vacío | recepción estricta | paso 6 |
| `fin.dias_gracia` | 0 | bloqueo de crédito al vencer | — |
| `rep.antiguedad.rangos` | vacío | el reporte de antigüedad no se emite | — |
| `tal.presupuesto_vigencia_dias`, `tal.almacen_surtido`, `tal.concepto_mano_obra_libre`, `tal.concepto_diagnostico`, `tal.garantia_*` | vacío | no se envían presupuestos ni se proponen garantías | pasos 6, 9, 15 |
| `fis.*` (global, egreso, tolerancias, facturar crédito) | vacío / false | sin factura global ni egreso | paso 16 |

Fuente: inserciones en `core_parametro_definicion` de `database/migrations/{ven,inv,pos,com,fin,rep,tal,fis,crm}/*.sql` (p. ej. `ven/0001_…sql:247-251`, `ven/0002_…sql:142-146`, `inv/0001_…sql:331-333`).

### 2.5 Paso 5 — Motivos, formas de pago y monedas
- **Qué:** catálogos generales. Los **motivos** están vacíos y los piden: ajuste de inventario, cancelación y devolución de venta, devolución de anticipo, movimiento de caja, pérdida de cotización, reversas de abono, de saldo inicial y de pago a proveedor, y los de compras (tipos declarados por cada módulo en sus clases `IDeclaraTiposDeMotivo`, p. ej. `Compras.Api/TiposDeMotivoDeCompras.cs`).
- **Por qué aquí:** sin motivo no se puede ajustar el inventario ni revertir una carga de saldos (pasos 11 y 12). Formas de pago y monedas las usan caja, condiciones de proveedor (paso 10) y listas (paso 8).
- **Dónde:** `/administracion/catalogos` (monedas, formas de pago, motivos, divisiones territoriales).
- **Importación:** no. Plantilla: `06-motivos-y-formas-de-pago.xlsx`.
- **Obligatorio:** sí (al menos motivos de inventario, caja, cancelación y devolución).
- **Pregunta:** ¿qué formas de pago acepta (las tres semilla son de la plataforma: efectivo, tarjeta y transferencia)? ¿Qué motivos usa hoy para mermas, cancelaciones y retiros de caja?

### 2.6 Paso 6 — Almacenes y ubicaciones
- **Qué:** almacenes `vendible` o `noVendible` (`Inventarios.Aplicacion/Almacenes.cs:96`) y, opcional, ubicaciones con nivel `zona|pasillo|anaquel|nivel|posicion` (`Almacenes.cs:34`).
- **Por qué aquí:** la instalación no crea almacén; la existencia inicial se carga **a un almacén** (`Apertura.cs:228-254`), y venta, compras, devoluciones y taller lo citan por parámetro.
- **Dónde:** `/existencias/almacenes`. **Importación:** no. Plantilla: `03-almacenes-y-ubicaciones.xlsx`.
- **Obligatorio:** sí (al menos uno vendible; uno no vendible si recibe dañados o devoluciones).
- **Pregunta:** ¿cuántos almacenes físicos hay? ¿Dónde va lo dañado? ¿Ubica por pasillo y anaquel?

### 2.7 Paso 7 — Unidades de medida, categorías y marcas
- **Qué:** clasificaciones del catálogo (clave hasta 50, nombre hasta 200; la unidad admite conversiones; la categoría, padre).
- **Por qué aquí:** el importador de conceptos las busca **por clave exacta y activas** (`Catalogo.Aplicacion/Importaciones.cs:390-392` y `:626-628`): sin ellas cada fila falla.
- **Dónde:** `/catalogo/clasificaciones` (API `/cat/unidades`, `/cat/categorias`, `/cat/marcas`; `Catalogo.Api/RutasDeClasificaciones.cs:22-52`).
- **Importación:** no. Plantilla: `01-unidades-categorias-marcas.xlsx`.
- **Obligatorio:** unidades sí; categorías y marcas opcionales (recomendadas para buscar y para claves SAT por categoría).
- **Pregunta:** ¿qué unidades usa (pieza, juego, litro…)? ¿Cómo agrupa su inventario? ¿Qué marcas maneja?

### 2.8 Paso 8 — Impuestos y listas de precio
- **Qué:** impuestos (clave, nombre, tasa; `RutasDeClasificaciones.cs:55-63`) y listas de precio (clave, nombre, descripción, moneda, impuesto incluido, activa; `ListasYPrecios.cs:16`).
- **Por qué aquí:** la columna `lista` del catálogo exige una lista activa (`Importaciones.cs:553-556`); TER valida `lista_precio` igual. El impuesto se asigna con la columna `impuesto` de la importación de productos (paso 9) o con el impuesto por omisión de la empresa (DEC-296 punto 4); también se puede asignar en la ficha del concepto.
- **Dónde:** `/catalogo/impuestos`, `/catalogo/listas`. Luego el parámetro `ven.lista_precio_por_omision`.
- **Importación:** no. Plantilla: `02-impuestos-y-listas-de-precio.xlsx`.
- **Obligatorio:** sí (al menos una lista de mostrador y los impuestos que dé el contador).
- **Pregunta:** ¿cuántas listas (mostrador, mayoreo, taller…)? ¿Sus precios incluyen impuesto? Tasas: las confirma el contador.

### 2.9 Paso 9 — Productos, servicios y precios (IMPORTABLE)
- **Qué:** conceptos (producto o servicio) y un precio por fila en una lista.
- **Por qué aquí:** depende de 7 y 8; de él dependen existencia inicial (11), catálogo automotriz (vinculos, 14), taller (conceptos de mano de obra, 15) y claves SAT (16).
- **Dónde:** `/catalogo/importacion`; plantilla vacía: `GET /api/v1/cat/importaciones/plantilla` (`Catalogo.Api/RutasDeImportaciones.cs:19-20`). Permiso administrar productos; con precios, administrar precios; con costo, consultar costo (`Importaciones.cs:260-266`).
- **Formato real:** solo **CSV**; un `.xlsx` se rechaza (`Importaciones.cs:180`, `:196-206`). UTF-8 con o sin BOM o Windows-1252 (`:44-59`); separador coma o punto y coma según el encabezado (`:69-70`).
- **Columnas (orden libre, nombres exactos):** `codigo,nombre,tipo,unidad,categoria,marca,descripcion,costo_referencia,codigo_barras,lista,precio,impuesto` (`Importaciones.cs`, `LectorDePlantilla.Columnas`). Solo `codigo` es obligatoria en el encabezado y una columna desconocida rechaza el archivo.
- **Impuestos (columna `impuesto`, opcional; DEC-296 punto 4):** claves de impuestos activos de la empresa (`/catalogo/impuestos`) separadas por `|`, escritas exactas (mayúsculas y minúsculas cuentan), sin tasas y hasta 500 caracteres; una clave que contenga `|` no se puede citar. Una celda con claves **reemplaza** los impuestos del concepto; `-` lo deja **sin impuestos** (no es «exento»: exento es un impuesto del catálogo). Celda vacía: un concepto existente no cambia; uno nuevo recibe los impuestos por omisión si la empresa los configuró y, si no, la fila es error cuando la columna está presente (escriba `-` si no lleva) o nace sin impuestos cuando el archivo no trae la columna.
- **Impuesto por omisión:** parámetro de empresa `cat.importacion.impuestos_por_omision` (Administración > Parámetros): claves separadas por `|`, vacío por omisión (ninguno). Solo lo usa la importación y solo para conceptos nuevos. Quien configura es la empresa con su contador: el sistema no trae ninguna clave ni tasa. Si el parámetro cambia entre simular y aplicar, la simulación queda obsoleta y hay que simular otra vez. Aplicar exige simulación cuando una celda `impuesto` trae algo o cuando el parámetro se aplicaría a un concepto nuevo.
- **Resumen de la importación:** `impuestosAsignados`, `impuestosPorOmision` y `conceptosNuevosSinImpuesto`. Reimportar el mismo archivo no escribe nada. Lo ya vendido o cotizado conserva su copia de impuestos y los precios guardados no se recalculan.
- **Reglas:** concepto nuevo exige `nombre`, `tipo` (`producto|servicio`) y `unidad` (`:452-468`); el tipo no cambia (`:469-472`); `codigo` ≤ 50, `nombre` ≤ 200, `descripcion` ≤ 5 000 (`:434-443`); código no repetido en el archivo (`:445-449`); costo ≥ 0, hasta 4 decimales; precio hasta 2 cifras tras el punto; punto decimal sin separador de miles (`:166-170`, `:510-521`, `:563-566`); `lista` y `precio` van juntos (`:547-550`); precio bajo costo no se importa (`:579-583`); código de barras distinto del código y único (`:523-540`). Si el código existe, la fila lo actualiza.
- **Tamaño:** 5 MB, hasta 50 000 filas; más de 5 000 se aplican en segundo plano (`:157-160`, `:335-346`). Con precios o más de 5 000 filas, aplicar exige la huella de una simulación (`:268-280`). Todo o nada (`:292-328`).
- **Plantilla:** `08-catalogo-conceptos-y-precios.xlsx`. **Obligatorio:** sí.
- **Pregunta:** ¿de qué sistema sale su catálogo y puede exportarlo con código, nombre, unidad, costo y precio? ¿Usa código de barras? ¿Cuántos artículos?

### 2.10 Paso 10 — Clientes y proveedores (IMPORTABLE)
- **Qué:** terceros con roles, un contacto, una dirección y condiciones de venta o de compra.
- **Por qué aquí:** depende de listas (8), monedas (5) y clasificaciones de terceros; de él dependen saldos iniciales y crédito (12), compras y CRM. Puede ir antes del paso 9 si no usa `lista_precio`.
- **Dónde:** `/clientes/importacion`; plantilla vacía `GET /api/v1/ter/importaciones/plantilla` (`Terceros.Api/RutasDeImportaciones.cs:19-20`); permiso importar terceros. Clasificaciones previas en `/clientes/clasificaciones`.
- **Formato real:** CSV; `.xlsx` rechazado (`LectorDePlantillaDeTerceros.cs:32`, `:151-161`); UTF-8/Windows-1252, coma o punto y coma.
- **Columnas:** las 30 de `LectorDePlantillaDeTerceros.cs:34-41`; obligatorias en el encabezado `clave_externa, nombre, roles` (`:46`); desconocida o repetida rechaza (`:176-189`).
- **Reglas** (`PlanDeImportacion.cs`): `clave_externa` ≤ 50 obligatoria (`:228-232`); `tipo_persona` `fisica|moral` (`:235-239`); `roles` `cliente`, `proveedor` o ambos con `|` (`:243-247`); longitudes (`:249-256`); `direccion_tipo` `fiscal|entrega|cobranza`, obligatorio si hay dirección (`:258-265`); `descuento_porcentaje` 0–100, `descuento_tope` >0–100, hasta 4 decimales (`:268-307`); fechas `AAAA-MM-DD` (`:290-304`); `plazo_entrega_dias` entero ≥ 0 (`:311-321`); en tercero nuevo `nombre` y `roles` obligatorios (`:440-448`); contacto con al menos teléfono o correo (`:502`); condiciones de cliente exigen rol cliente y de proveedor rol proveedor (`:535-582`); el público en general no se toca (`:434`). La clave externa manda; si no existe, el identificador fiscal; si no, se crea (`:136-168`).
- **Tamaño:** 5 MB y 50 000 filas (`LectorDePlantillaDeTerceros.cs:29-30`); más de 5 000 en segundo plano (`Terceros.Aplicacion/Importaciones.cs:37`, `:122`). Aplicar exige una simulación previa del mismo archivo (`Importaciones.cs:103-117`).
- **Plantilla:** `07-terceros-clientes-proveedores.xlsx`. **Obligatorio:** no para vender al público en general; sí para crédito, compras, facturación nominativa y taller.
- **Pregunta:** ¿puede exportar clientes y proveedores con una clave propia? ¿Qué clientes tienen lista o descuento especial? ¿Condiciones de pago de cada proveedor?

### 2.11 Paso 11 — Existencia inicial (IMPORTABLE)
- **Qué:** entradas de apertura con cantidad y costo, por almacén.
- **Por qué aquí:** depende de 6 y 9; debe estar antes de vender (sin existencia no se vende, BR-INV-006). Solo entra a un producto **sin movimientos** en ese almacén (`Apertura.cs:390-395`): hágala antes de la primera compra o venta.
- **Dónde:** `/existencias/apertura` («Existencia inicial»); plantilla `GET /api/v1/inv/aperturas/plantilla` (`Inventarios.Api/RutasDeApertura.cs:22-23`). Permisos registrar movimientos y consultar costo (`Apertura.cs:243-247`).
- **Formato real:** CSV; encabezado **exacto y en orden** `codigo,cantidad,costo_unitario` (`Apertura.cs:32`, `:132-135`); datos de más en la fila = error (`:175-179`).
- **Reglas:** `codigo` es código interno, de barras o secundario de un producto que maneja existencias (`:336-357`); cantidad > 0 y costo ≥ 0, hasta 4 decimales (`Inventarios.Dominio/Validacion.cs:45-60`, `:97-111`); costo obligatorio (`Apertura.cs:370-373`); producto no repetido (`:382-388`).
- **Tamaño:** 2 MB y 5 000 filas (`:29-30`). Simular, luego aplicar con la huella (`:264-277`).
- **Plantilla:** `09-existencia-inicial.xlsx`. **Obligatorio:** sí.
- **Pregunta:** ¿cuándo hará el conteo físico de arranque? ¿Con qué costo unitario valúa hoy? (No se inventan existencias.)

### 2.12 Paso 12 — Crédito de clientes y saldos iniciales
**Líneas de crédito**
- **Qué:** límite, días de plazo y estado `activa|cancelada` por cliente (`fin/0001_…sql:14-35`; `Finanzas.Aplicacion/Lineas.cs:56`).
- **Por qué aquí:** depende de 10; sin línea activa el cliente abona pero no compra a crédito (aviso de la carga, `SaldosIniciales.cs:686`).
- **Dónde:** `/credito/clientes` (API `PUT /fin/creditos/{terceroId}`, `RutasDeCreditos.cs:21`). **Importación:** no. Plantilla: `11-lineas-de-credito.xlsx`.

**Saldos iniciales (IMPORTABLE)**
- **Qué:** lo que cada cliente debía (`cargo`) o tenía a favor (`favor`) a la fecha de corte.
- **Dónde:** `/credito/saldos-iniciales`; plantilla `GET /api/v1/fin/saldos-iniciales/plantilla` (`RutasDeSaldosIniciales.cs:30`). Campos del formulario: `fechaCorte` (no futura), `simular`, `huella` y totales de control opcionales (`RutasDeSaldosIniciales.cs:72-73`; `SaldosIniciales.cs:392-394`).
- **Formato real:** CSV (xlsx rechazado, `SaldosIniciales.cs:92-95`); encabezado **exactamente** `cliente,tipo,referencia,fecha_documento,vence,saldo,observaciones` (`:80`, `:115-118`).
- **Reglas** (`:481-563`): `cliente` = clave externa de un cliente identificado (`:566-583`); `tipo` `cargo|favor`; `referencia` ≤ 40, única por cliente y tipo (`:591-619`); `saldo` > 0, 2 decimales; cargo exige ambas fechas `AAAA-MM-DD`, documento no posterior al corte, vence no anterior al documento; favor con fechas vacías; observaciones ≤ 200.
- **Tamaño:** 5 MB y 5 000 filas (`:77-78`). Se puede revertir una carga con motivo (paso 5).
- **Plantilla:** `10-saldos-iniciales-clientes.xlsx`. **Obligatorio:** solo si hay cartera viva.
- **No existe** carga de saldos iniciales **de proveedores** (por pagar): se registran como documentos del proveedor o se decide otra vía (ver §4).
- **Pregunta:** ¿qué clientes tienen crédito, con qué límite y plazo? ¿Fecha de corte del sistema anterior y reporte de cartera por documento?

### 2.13 Paso 13 — Cajas
- **Qué:** caja con clave, nombre y la PC donde cobra (`PeticionDeCaja`, `Caja.Api/RutasDeCajas.cs:21`).
- **Por qué aquí:** depende de la PC (3); el turno se abre con fondo inicial en la caja y cobra con las formas de pago (5).
- **Dónde:** `/caja/cajas`. **Importación:** no. Plantilla: `05-pcs-y-cajas.xlsx`. **Obligatorio:** sí para cobrar.
- **Pregunta:** ¿cuántas cajas y fondo inicial habitual? ¿Qué diferencia de corte tolera (parámetro `pos.tolerancia_diferencia`)?

### 2.14 Paso 14 — Catálogo automotriz (IMPORTABLE como paquete)
- **Qué:** marcas y modelos de vehículo, configuraciones (año, motor, región), tipos de parte, partes, aplicaciones (compatibilidad), referencias cruzadas, sinónimos, vínculos parte–producto y números alternos.
- **Por qué aquí:** `vinculos` y `numerosAlternos` citan el código del concepto (paso 9) (`CargaDePaquete.cs`, «CAT no tiene un producto activo con ese código»). La compatibilidad solo existe por tabla de aplicaciones (BR-AUT-001).
- **Dónde:** `/catalogo/versiones` («Versiones del catálogo», bandera `aut` encendida); API `POST /aut/versiones` con permiso importar catálogo (`Automotriz.Api/RutasDeVersiones.cs:23-25`); la versión se **activa** o **descarta** (`:32-37`). Captura una por una: `/catalogo/aplicaciones`, `/catalogo/referencias-cruzadas`, `/catalogo/vinculos`.
- **Formato real (distinto):** un **ZIP** con un CSV por sección llamado `<sección>.csv`, sin carpetas (`PaqueteDeCatalogo.cs:101-110`); **UTF-8 estricto** (`:88`, `:125`) y separador **coma** (`:267`); encabezados que distinguen mayúsculas. Secciones y columnas: `PaqueteDeCatalogo.cs:41-65`.
- **Reglas:** `nivel` `categoria|grupo|tipo` (`CargaDePaquete.cs:171`); `dependeDeMotor` `true|false`; `posicion` `delantera|trasera|noAplica`, `lado` `izquierdo|derecho|ambos|noAplica` (`CatalogosDeAutomotriz.cs:9-11`; `CargaDePaquete.cs:340-348`); motor obligatorio si el tipo depende del motor (`:382-385`, BR-AUT-002); `tipo` de referencia `equivalente|sustitucion`, sin ciclos de sustitución (`:396-419`); `tipoOpcion` `original|equivalente|generica` (`:285`); `anio` 1900–2100 (`:462`); región vacía = `MX` (`:337`); `fuente` obligatoria en aplicaciones y referencias (`:351`, `:402`).
- **Tamaño:** 10 MB comprimido, 30 MB descomprimido, 20 archivos, celdas ≤ 1 000; 5 000 filas en línea, hasta 200 000 en segundo plano (`PaqueteDeCatalogo.cs:9-26`).
- **Plantilla:** `12-catalogo-automotriz-paquete.xlsx` (una hoja por sección). **Obligatorio:** no para vender; es lo que más tarda (skill «catalogo-partes»).
- **Pregunta:** ¿de dónde saldrán las aplicaciones (catálogo del fabricante, proveedor) y con qué fuente se citan? ¿Qué líneas de vehículo pesado prioriza? (No se inventan compatibilidades.)

### 2.15 Paso 15 — Taller
- **Qué:** técnicos (usuario + especialidades), bahías (código, nombre, tipos de unidad), listas de verificación, campos de recepción por tipo de unidad, y los parámetros `tal.*`.
- **Por qué aquí:** depende de usuarios (2), tipos de unidad (`/clientes/clasificaciones`), almacén (6) y conceptos de servicio (9).
- **Dónde:** `/taller/tecnicos-bahias`, `/taller/configuracion` (API `Taller.Api/RutasDeAsignaciones.cs:21-27`, `RutasDeConfiguracionYBorradores.cs:23-28`). **La pantalla está apagada** en la instalación limpia (`entorno.ts`, `taller: false`).
- **Importación:** no. Plantilla: `13-taller-tecnicos-bahias.xlsx`. **Obligatorio:** solo para operar taller (segunda entrega).
- **Pregunta:** ver `docs/cuestionario-taller.md`: técnicos, bahías, vigencia de presupuesto, si cobra diagnóstico, garantías.

### 2.16 Paso 16 — Fiscal
- **Qué:** emisor (RFC, nombre, régimen, ambiente), CP de la sucursal, claves SAT por categoría o concepto, equivalencias SAT de unidades, impuestos y formas de pago, proveedor de timbrado y certificado (`Fiscal.Aplicacion`: `PeticionDeEmisor`, `PeticionDeSucursalFiscal`, `PeticionDeClaveConcepto`, `PeticionDeUnidad`, `PeticionDeImpuesto`, `PeticionDeFormaPago`, `PeticionDeProveedor`).
- **Por qué aquí, al final:** no bloquea vender (sin datos fiscales la venta va a la global, BR-FIS-001); depende de catálogo (9), unidades e impuestos (7, 8).
- **Dónde:** `/administracion/fiscal` (apagada: `fis: false`). **El PAC no está elegido**: no se timbra.
- **Importación:** no. Plantilla para el contador: `14-datos-fiscales-para-el-contador.xlsx` (sin llaves ni contraseñas). Ver también `docs/cuestionario-contador.md`.
- **Pregunta:** al contador: régimen, CP de expedición, claves de producto y unidad por familia, periodicidad de la global, uso del CFDI de egreso.

### 2.17 Paso 17 — Respaldo, licencia y verificación final
- **Respaldo:** si no se programó al instalar, repetir el instalador con `--respaldo-destino` (otra unidad) y guardar la clave de recuperación (`instalador/LEEME.md` «Respaldo programado»).
- **Licencia:** opcional; una instalación nueva opera sin licencia y sin límites (`SPEC-SYN-004-licencias.md`, líneas 43 y 190). Pantalla `/administracion/licencia`.
- **Verificación:** `comando verificar-datos` = `Resultado: PASA`; venta de prueba con un producto cargado, cobro, corte y devolución; revisar existencias tras la venta.

## 3. Cómo usar las plantillas

- Cada `.xlsx` tiene **Instrucciones**, **Datos** (o una hoja por sección/tema) y **Listas** (valores permitidos con validación de datos). Encabezado naranja = obligatoria, azul = opcional; comentario en cada encabezado. La fila gris en cursiva es un **EJEMPLO** inventado: bórrela.
- **Importables (07, 08, 09, 10, 12):** el sistema **no lee `.xlsx`**. Guardar la hoja como CSV (07–10: «CSV UTF-8» o «CSV (delimitado por comas)»; 12: «CSV UTF-8» con coma, cada hoja con su nombre, y comprimir en un ZIP). Fechas como texto `AAAA-MM-DD` y números con punto decimal sin miles.
- **Para captura (01–06, 11, 13, 14):** el cliente la llena y alguien la captura en la pantalla indicada. Sus encabezados son los campos de la pantalla o de la API, no un formato de archivo.
- **Regenerar:** `python3 docs/guias/plantillas-importacion/generar-plantillas.py` (requiere `openpyxl`). El guion lee los encabezados de los importadores en el código (`Importaciones.cs`, `LectorDePlantillaDeTerceros.cs`, `Apertura.cs`, `SaldosIniciales.cs`, `PaqueteDeCatalogo.cs`), se detiene si cambiaron y vuelve a abrir cada archivo para comprobar los encabezados.

## 4. Huecos y decisiones para el dueño

1. **No hay importador** de unidades, categorías, marcas, impuestos, listas, almacenes, usuarios, motivos, líneas de crédito, productos por proveedor, mínimos y máximos, técnicos ni configuración fiscal. Con catálogos grandes de marcas o categorías, la captura manual es lenta: ¿se pide un importador (necesita especificación aprobada)?
2. **Resuelto (DEC-296 punto 4, IT-752):** la importación de conceptos asigna impuestos con la columna opcional `impuesto` y con el impuesto por omisión configurable (`cat.importacion.impuestos_por_omision`; paso 9). Sigue pendiente que la empresa y su contador capturen las claves y decidan el valor por omisión. «Maneja existencias» queda en su valor por omisión (sí para productos, `Conceptos.cs:214`).
3. **Una fila = un precio en una lista**: varias listas implican varios archivos con el mismo código.
4. **No hay saldos iniciales de proveedores** (por pagar): definir cómo se cargan.
5. **Motivos vacíos** en base limpia: ¿se siembra un juego mínimo o lo define siempre el cliente?
6. ~~**Formas de pago semilla dicen «valor de prueba»**; también monedas y algunos parámetros~~. Resuelto por IT-1339 (`core/0030`): se ven con su nombre llano y con acentos.
7. **Taller y facturación apagados** en la instalación limpia (`entorno.ts`): encenderlos en productiva no tiene comando ni opción del instalador (solo la demo escribe `banderas.json`). Falta decidir el mecanismo. Además, el PAC no está elegido.
8. **Paquete automotriz exige UTF-8 estricto y coma**; los otros importadores aceptan Windows-1252 y punto y coma. Excel en español puede guardar con `;`: conviene unificar o documentarlo en pantalla.
9. La **apertura** solo entra a productos sin movimientos: el orden (existencia inicial antes de la primera compra o venta) es obligatorio, no recomendado.
