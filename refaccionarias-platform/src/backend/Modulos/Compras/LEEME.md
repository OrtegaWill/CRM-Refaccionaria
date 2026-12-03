# COM (compras) — resumen (IT-046, partes 1 y 2)

SPEC-COM-001 §5.1 y sus precisiones (DEC-145). Servidor: `Compras.Api` (rutas), `Compras.Aplicacion` (casos de uso, SQL directo), `Compras.Dominio` (errores, validación, reglas), `Compras.Contratos` (permisos, eventos, parámetros, tipos de origen).

## Rutas (18, `/api/v1/com`)
- `productos-proveedor`: `GET`, `GET /{id}`, `POST`, `PUT /{id}` (`com.compra.registrar`). Un solo principal por concepto; se desactiva, no se borra.
- `compras`: `POST` (con `recepcionInmediata`), `GET`, `GET /{id}` (cualquiera de `com.compra.registrar` o `com.recepcion.registrar`), `PUT /{id}`, `POST /{id}/cancelar`, `POST /{id}/cerrar`.
- Recepciones: `POST` y `GET /compras/{id}/recepciones`, `GET /recepciones/{id}` (`com.recepcion.registrar`). Sin `PUT`, `PATCH` ni `DELETE` (405).
- `POST /recepciones/{id}/corregir` (`com.recepcion.registrar` + autorización `com.recepcion.autorizar`, 428 si falta): recepción correctiva (`tipo: correccion`, `corrige_a_id`), cantidades en negativo, `recepcionLineaOrigenId` en cada línea. Solo hacia menos; no baja de lo ya devuelto (422 `BR-COM-003`). `version` es la de la compra. Compensa en INV cada movimiento original (`salida_ajuste`, promedio vigente, sin cambiar el promedio); sin existencia, 422 `com.recepcion.correccion_sin_existencia` con `disponible`.
- `POST|GET /devoluciones`, `GET /devoluciones/{id}` (`com.devolucion.registrar`): una sola llamada `RegistrarSalidas` (`salida_devolucion_proveedor`, al promedio vigente); `importeAFavor` = cantidad × costo de la recepción (informativo). Tope por línea y origen: recibido − corregido − devuelto (`BR-COM-003`, con `lineas` al nivel del error); sin existencia 422 `com.devolucion.sin_existencia` (nunca ofrece autorización de negativo). Lo dañado solo se devuelve si entró a un almacén (`danadosDestino = noVendible`).
- `GET /costos-historial` (`cat.costo.consultar`, comprobado en el caso de uso: 403 sin él): lo más reciente primero; una corrección marca `corregido`, nunca borra.
- Escribir un costo exige `cat.costo.consultar`; sin él ningún costo sale (el campo se omite, no va en `null`).

## Contratos
Usa: `IMovimientosPorDocumento`, `IExistencias` e `IAlmacenes` (INV, opcionales: sin INV, 422 `com.inventarios.modulo_no_disponible`), `ITerceros`, `IConceptos`, `IFolios`, `IAutorizaciones`, `IParametros`, `IUsuarios`, `IPermisos`, `IMotivos`. No ofrece ninguno.
`IAlmacenes` (nuevo, `Inventarios.Contratos/Almacenes.cs`): `ObtenerAsync(id)` → existe / activo / vendible (de la sucursal de la sesión) y `UnicoVendibleAsync()`. Sin almacén en la recepción ni en la compra, se usa el único vendible activo; si no es uno solo, 422 `com.almacen.no_definido`. Con `com.danados_destino = noVendible`, el destino de lo dañado debe ser un almacén activo no vendible (`com.almacen.no_valido`).

## Tablas (`database/migrations/com/0001`, completa para la parte 2)
`com_producto_proveedor`, `com_compra`, `com_compra_linea`, `com_recepcion`, `com_recepcion_linea`, `com_devolucion`, `com_devolucion_linea`, `com_costo_historial`. `huella` (SHA-256 del contenido) en compra, recepción y devolución. Una corrección guarda la diferencia en negativo y `corrige_a_id`. Sin llaves foráneas a `inv_` (las prohíbe modelo-logico §8).
Parámetros sin valor del negocio: `com.tolerancia_recepcion` (0), `com.danados_destino` (`soloDiferencia`), `com.almacen_danados`.

## Orden de bloqueos
Corregir y devolver: la compra de la recepción (se lee sin bloqueo solo qué compra es; no cambia nunca), `FOR UPDATE`, y con ella bloqueada se leen lo corregido y lo devuelto, la autorización y INV (`Compensar` o `RegistrarSalidas`, por concepto en orden). Compra (`FOR UPDATE`), INV (costo y saldo por id, dentro de `RegistrarEntradas`), folio, inserciones. Lo recibido acumulado, el exceso y el estado se calculan con la compra bloqueada. Crear una compra: existencia por id, folio de compra, inserción, INV, folio de recepción. Toda operación va dentro de `Reintento` (repite ENTERA ante 1213 o 1205; nunca SAVEPOINT).

## Idempotencia
Mismo identificador y mismo contenido (huella) devuelve lo guardado; con otro contenido, 409 `com.*.ya_registrada` con `id`. La respuesta guardada por clave la maneja CORE. Recibir de más: una autorización por recepción (`autorizacionId` en la raíz), ligada al `recepcionId` y a la huella de las líneas excedidas; la consume COM.

## Trampas
- `.ya_registrada` ya es 409 en `RespuestasApi`.
- La unidad sale de `IConceptos.ObtenerVariosAsync` (`UnidadClave` y `UnidadNombre`, una consulta por lote). El promedio de cada fila del historial y de cada línea de recepción es `ResultadoMovimiento.CostoPromedioResultante` de su entrada (INV lo guarda por movimiento; la repetición idempotente devuelve el mismo). Dos líneas del mismo producto: cada una su promedio.
- El tipo de movimiento de la compensación de una corrección (`salida_ajuste`) lo eligió COM: SPEC-INV-001 deja el tipo al llamador y no fija cuál.
- La ruta del historial no declara `cat.costo.consultar` (el arranque exige que el módulo declare los permisos de sus rutas): lo comprueba el caso de uso.
- Un `RecepcionDto.version` es la de la compra (cambia con cada recepción o corrección).
- Pruebas: `Pruebas/Integracion/Compras`. Las carreras retienen el bloqueo de la compra con otra conexión.
