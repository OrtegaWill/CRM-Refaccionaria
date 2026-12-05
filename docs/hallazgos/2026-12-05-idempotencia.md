# Auditoría por lectura: idempotencia y eventos (regla dura 11)

Fecha: 2026-12-05. Rama `main`. Solo lectura: no se compiló ni se corrió ninguna prueba.

Alcance: escrituras de VEN, POS, FIN, COM, INV, TER, CRM, CAT y AUT contra las especificaciones y `catalogo-api.md`.
No se repiten los demás archivos de `docs/hallazgos/` ni la reserva repetida de INV, ya anotada.

Cómo se verificó:
- Idempotencia: guion sobre cada `MapPost`, `MapPut` y `MapDelete` de los `*.Api`, buscando `.Idempotente()`.
- Eventos: cada tipo de la lista de `catalogo-api.md` §7 (sin `tal.*`) tiene su literal en el código, y los casos de uso publican dentro de la operación. No se siguió ruta por ruta hasta cada llamada; la tabla agrupa por recurso.
- Filtro común (`Anfitrion.Sucursal/Idempotencia/IdempotenciaMiddleware.cs`): misma clave y otro cuerpo da 422; clave, negocio y evento se confirman en una sola transacción.

## Resultado

- Sin hueco de código en la marca de idempotencia: todas las escrituras del alcance la tienen. Las únicas sin marca no tienen efecto: `/ven/precios/calcular`, `/ven/devoluciones/calcular`, `/ven/cotizaciones/{id}/convertir` (SPEC-VEN-002 línea 90) y `/ter/terceros/buscar-duplicados`.
- No se halló evento exigido y ausente, ni repetición con otro contenido aceptada por la API.
- Un hueco demostrable (H1): el código y sus pruebas contradicen el texto aprobado. No duplica datos.

## H1. Clave nueva con identificador ya usado y mismo contenido: responde éxito; el texto exige 409

Texto aprobado:
- `catalogo-api.md:257`: en VEN, POS, FIN y COM un identificador ya usado responde 409 con el registro, sea cual sea la clave.
- `SPEC-VEN-001-venta-mostrador.md:84` y `:160`: 409 `ven.documento.ya_confirmado`.
- `SPEC-COM-001` línea 52 (compra, recepción y devolución con otra clave: 409), línea 135 (recepción), línea 138 (corrección) y precisión 4 de DEC-145 (línea 228).

Código (en `refaccionarias-platform/src/backend/Modulos/`), devuelve lo guardado si la huella coincide:

| Operación | Archivo y línea |
|---|---|
| `POST /ven/documentos` | `Ventas/Ventas.Aplicacion/ConfirmarVenta.cs:70-75` |
| `POST /pos/ventas` | `Caja/Caja.Aplicacion/Cobros.cs:92-111` |
| `POST /com/compras` | `Compras/Compras.Aplicacion/Compras.cs:405-423` |
| `POST /com/compras/{id}/recepciones` | `Compras/Compras.Aplicacion/Recepciones.cs:66-77` |
| `POST /com/recepciones/{id}/corregir` | `Compras/Compras.Aplicacion/Correcciones.cs:75-84` |
| `POST /com/devoluciones` | `Compras/Compras.Aplicacion/Devoluciones.cs:95-106` |

El resto de la familia sí cumple el 409: anticipos, devolución de venta, abono, cobro, reembolso, corte y arqueo.

Las pruebas fijan la conducta actual: `Pruebas/Integracion/Caja/CobroPruebas.cs:105-111`, `Ventas/ConfirmacionDeVentaPruebas.cs:112-119`, `Compras/ComprasPruebas.cs:41-44` y `Compras/CorreccionesYDevolucionesPruebas.cs:80-83` y `:158-163`.
Para COM hay una respuesta del coordinador en `docs/iteraciones/IT-046.md:41` («Precisa DEC-145, punto 4»), que no llegó a la especificación, al catálogo ni al registro de decisiones. Para VEN y POS no se encontró una equivalente en lo buscado.

Corrección mínima (recomendada, solo documentos): registrar una decisión y ajustar `catalogo-api.md:257`, SPEC-VEN-001 líneas 84 y 160 y SPEC-COM-001 líneas 52, 135, 138 y 228: «mismo identificador y mismo contenido devuelve lo guardado; con otro contenido, 409». La decisión corresponde al coordinador.
Alternativa (código): responder 409 también con huella igual en los seis puntos.

Prueba: con la recomendada, bastan las citadas; falta, si no existe, el caso `POST /com/compras` con clave nueva y cuerpo idéntico (200 o 201, mismo folio, un solo `com.compra.registrada`; no se revisó toda la batería). Con la alternativa, cambiar esas aserciones a 409 y comprobar un solo folio, movimiento y evento.

## Observación documental (no es hueco de código)

`catalogo-api.md:20` dice que `Idempotency-Key` es obligatorio. SPEC-CORE-002 línea 58, las especificaciones de los módulos y `catalogo-api.md:257` dicen «acepta», y el filtro deja pasar la petición sin encabezado. Corrección mínima: cambiar «obligatorio» por «aceptado» en la línea 20, o decidir exigirlo.

## Tabla ruta, idempotencia y evento

«Clave» significa `.Idempotente()`. «Id» significa identificador de la terminal revisado en el caso de uso.

| Rutas | Idempotencia | Evento |
|---|---|---|
| `/ven/documentos` | Clave e id (H1) | `ven.documento.confirmado` y los de INV |
| `/ven/documentos/{id}/cancelar` | Clave e id; repetir `cancelacionId` devuelve lo guardado (SPEC-VEN-003 línea 83) | `ven.documento.cancelado` |
| `/ven/documentos/{id}/aplicar-saldo-favor` | Clave e id (409) | `ven.documento.*`, `fin.saldo_favor.movido` |
| `/ven/devoluciones` | Clave e id (409) | `ven.devolucion.registrada` |
| `/ven/anticipos/{id}/aplicar`, `/devolver` | Clave e id (409) | `ven.anticipo.*` |
| `/ven/cotizaciones`, `/{id}`, `/{id}/perder` | Clave | `ven.cotizacion.creada`, `.actualizada`, `.perdida` |
| `/ven/reglas-descuento`, `/{id}` | Clave | Sin evento (dato de empresa, §7) |
| `/pos/ventas` | Clave e id (H1) | `pos.pago.registrado` y los de VEN |
| `/pos/cobros`, `/pos/reembolsos` | Clave e id | `pos.pago.registrado`, `.devuelto` |
| `/pos/cajas`, `/{id}` | Clave | `pos.caja.registrada`, `.actualizada` |
| `/pos/turnos` y subrutas | Clave; id en movimiento, arqueo y corte | `pos.turno.*`, `pos.movimiento.registrado`, `pos.arqueo.registrado` |
| `/pos/ventas-espera`, `/{id}` | Clave | Sin evento (§7) |
| `/fin/creditos/{terceroId}` | Clave | `fin.linea_credito.actualizada` |
| `/fin/saldos-iniciales` y reversas | Clave; id de la reversa (409) | `fin.*` |
| `/com/productos-proveedor`, `/{id}` | Clave | Sin evento (§7) |
| `/com/compras`, recepciones, corregir, `/com/devoluciones` | Clave e id (H1) | `com.compra.*`, `com.recepcion.*`, `com.devolucion.registrada` |
| `/com/compras/{id}` (editar, cancelar, cerrar) | Clave | `com.compra.actualizada`, `.cancelada`, `.cerrada` |
| `/inv/almacenes`, `/ubicaciones`, `/productos-almacen` | Clave | `inv.almacen.*`, `inv.ubicacion.*`, `inv.producto_almacen.actualizado` |
| `/inv/aperturas`, `/movimientos` | Clave | `inv.movimiento.registrado` |
| `/inv/reservas/{id}/liberar` | Clave | `inv.reserva.liberada` |
| `/inv/conteos`, `/ajustes`, `/traspasos` y acciones | Clave; id en ajustes y traspasos | `inv.conteo.*`, `inv.ajuste.*`, `inv.traspaso.*` |
| `/ter/terceros` y subrecursos (roles, estado, condiciones, contactos, direcciones) | Clave | `ter.tercero.creado`, `.actualizado` con el registro completo |
| `/ter/importaciones` | Clave; repetir el archivo no duplica | `ter.tercero.*` por tercero, después de escribir todas sus filas |
| `/ter/unidades` y cambio de propietario | Clave | `ter.unidad.*` |
| `/ter/clasificaciones`, `/tipos-unidad` | Clave | Sin tipo en §7 |
| `/crm/interacciones`, `/crm/tareas` y acciones | Clave | `crm.*` |
| `/cat/conceptos` y acciones, `/cat/precios`, `/importaciones` | Clave | `cat.concepto.*`, `cat.precio.cambiado` |
| `/cat` clasificaciones, listas, márgenes, equivalencias | Clave | Datos de empresa; viajan como versión (SPEC-SYN-002 §5) |
| `/aut` aplicaciones, referencias, vínculos, números, vehículo, versiones | Clave | `aut.*`; no se comprobó ruta por ruta la carga de versiones |

FIS no estaba en el alcance. CORE y SYN tampoco: varias de sus rutas no llevan la marca y no se evaluaron.
