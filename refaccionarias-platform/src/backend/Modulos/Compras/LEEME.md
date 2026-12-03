# COM (compras) — resumen de la parte 1 (IT-046)

SPEC-COM-001 §5.1 y sus precisiones (DEC-145). Servidor: `Compras.Api` (rutas), `Compras.Aplicacion` (casos de uso, SQL directo), `Compras.Dominio` (errores, validación, reglas), `Compras.Contratos` (permisos, eventos, parámetros, tipos de origen).

## Rutas (13, `/api/v1/com`)
- `productos-proveedor`: `GET`, `GET /{id}`, `POST`, `PUT /{id}` (`com.compra.registrar`). Un solo principal por concepto; se desactiva, no se borra.
- `compras`: `POST` (con `recepcionInmediata`), `GET`, `GET /{id}` (cualquiera de `com.compra.registrar` o `com.recepcion.registrar`), `PUT /{id}`, `POST /{id}/cancelar`, `POST /{id}/cerrar`.
- Recepciones: `POST` y `GET /compras/{id}/recepciones`, `GET /recepciones/{id}` (`com.recepcion.registrar`). Sin `PUT`, `PATCH` ni `DELETE` (405).
- Escribir un costo exige `cat.costo.consultar`; sin él ningún costo sale (el campo se omite, no va en `null`).

## Contratos
Usa: `IMovimientosPorDocumento` y `IExistencias` (INV, opcionales: sin INV, 422 `com.inventarios.modulo_no_disponible`), `ITerceros`, `IConceptos`, `IFolios`, `IAutorizaciones`, `IParametros`, `IUsuarios`, `IPermisos`. No ofrece ninguno.

## Tablas (`database/migrations/com/0001`, completa para la parte 2)
`com_producto_proveedor`, `com_compra`, `com_compra_linea`, `com_recepcion`, `com_recepcion_linea`, `com_devolucion`, `com_devolucion_linea`, `com_costo_historial`. `huella` (SHA-256 del contenido) en compra, recepción y devolución. Una corrección guarda la diferencia en negativo y `corrige_a_id`. Sin llaves foráneas a `inv_` (las prohíbe modelo-logico §8).
Parámetros sin valor del negocio: `com.tolerancia_recepcion` (0), `com.danados_destino` (`soloDiferencia`), `com.almacen_danados`.

## Orden de bloqueos
Compra (`FOR UPDATE`), INV (costo y saldo por id, dentro de `RegistrarEntradas`), folio, inserciones. Lo recibido acumulado, el exceso y el estado se calculan con la compra bloqueada. Crear una compra: existencia por id, folio de compra, inserción, INV, folio de recepción. Toda operación va dentro de `Reintento` (repite ENTERA ante 1213 o 1205; nunca SAVEPOINT).

## Idempotencia
Mismo identificador y mismo contenido (huella) devuelve lo guardado; con otro contenido, 409 `com.*.ya_registrada` con `id`. La respuesta guardada por clave la maneja CORE. Recibir de más: una autorización por recepción (`autorizacionId` en la raíz), ligada al `recepcionId` y a la huella de las líneas excedidas; la consume COM.

## Trampas
- `.ya_registrada` no es un 409 de `RespuestasApi`: las rutas lo mapean (`ErrorDeCompras`).
- La unidad de medida viaja solo como `id`: CAT no ofrece contrato con clave y nombre.
- Sin contrato de INV para el tipo de almacén ni para «el único almacén vendible»: la recepción exige almacén (en la línea, la compra o la recepción).
- Pruebas: `Pruebas/Integracion/Compras`. Las carreras retienen el bloqueo de la compra con otra conexión.
