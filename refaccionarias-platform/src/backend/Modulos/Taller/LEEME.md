# Módulo TAL (taller y servicio): base habilitadora

Contrato: SPEC-TAL-001 (modelo común A a F y §6.1 puntos 1 a 3), SPEC-TAL-002 a 004 donde dan permisos, eventos y tablas. IT-388 (OC-06), DEC-182 levantada por DEC-235. OC-07 (IT-398) agrega 18 rutas: órdenes, recepción, listas, campos y borradores. OC-08 (técnicos, asignaciones) sigue pendiente.

## Qué trae
| Pieza | Dónde |
|---|---|
| Código `tal`; dependencias `ter`, `cat`, `ven`; opcionales `inv`, `aut` (con su «Si falta») | `Taller.Contratos/DeclaracionTaller.cs` |
| 22 permisos de `permisos.md` §3.4 y 28 eventos `tal.*` de `catalogo-api.md` §7, todos declarados aunque los usen T2 a T4 | ídem |
| Máquina de estados: `Orden.CambiarEstado` con la tabla B (21 filas, 24 pares) y `tal.orden.transicion_invalida` (409, con `estado` y `destino` al nivel del error) | `Taller.Dominio/Orden.cs`, `ErroresTaller.cs` |
| `IIntegracionOpcional<T>` (copia propia, T1-1) registrada para `IExistencias` (inv) y `ICompatibilidad` (aut) | `Taller.Aplicacion/IntegracionOpcional.cs`, `Taller.Api/TallerModulo.cs` |
| Privilegios por tabla (`tal_orden_evento` solo L I; `tal_recepcion_borrador` es lo único que se borra) | `Taller.Contratos/TablasDeTaller.cs` |

## Tablas (`database/migrations/tal/0001`)
`tal_orden`, `tal_orden_evento`, `tal_recepcion`, `tal_verificacion_respuesta`, `tal_pertenencia`, `tal_recepcion_borrador`, `tal_cita`, `tal_lista_verificacion`, `tal_lista_verificacion_punto`, `tal_recepcion_campo`. Sin datos sembrados. Lo ajeno (cliente, unidad, archivo, documento, autorización, dispositivo) va como identificador sin llave foránea; `tal_orden.cita_id` tampoco la lleva (evita el ciclo con `tal_cita.orden_id`). Línea, presupuesto, autorización, técnicos, bahías y actividades las crean SPEC-TAL-002 a 004 (`tal_asignacion.actividad_id` sin llave hasta OC-15, T-c).

## Fuera de TAL pero parte de esta iteración
- `core/0016`: roles de origen Asesor de servicio, Jefe de taller y Mecánico (patrón de `core/0012`). Sus nombres están en `RolesSemilla` de TAL, TER, CAT, INV, VEN, FIS y CRM. La regla del núcleo sin giro admite esos dos nombres solo en ese guion (`ReglasArquitectura.RolesDeOrigenDelGiro`).
- `syn/0010`: tipo Taller = aut, cat, tal, ter; Almacén y Caja suman `tal`.
- `SeriesDeFolio`: `("tal.orden", 'S')`; se crea sola.

## Orden de bloqueo (modelo común E)
`tal_orden` (raíz, `FOR UPDATE` y `version`), sus líneas por `numero`, CORE (autorización), INV, VEN, folio y al final eventos y bitácora. Un 1205 o 1213 repite la operación completa.

## Trampas
- Un permiso nuevo exige actualizar `Pruebas/Arquitectura/Cuentas/CuentasDeTaller.cs`, y una migración nueva su huella (no se edita una integrada).
- Solo `tal_cita` sigue `NoContrastable` (hasta OC-21); las demás ya se contrastan con el SQL de OC-07.
- `tal_orden_evento.detalle` va sin importes ni datos personales; su `nota` es texto libre.
- La orden de servicio, el consumo de inventario y el documento comercial son tres objetos distintos (CLAUDE.md, regla 10).

## OC-07 (IT-398): rutas (prefijo `/api/v1/tal`)
| Ruta | Permiso |
|---|---|
| `POST /ordenes`; `PUT /ordenes/{id}`; `PUT /ordenes/{id}/recepcion`; `POST /ordenes/{id}/recepcion/aceptacion` | `tal.orden.abrir` (idempotentes) |
| `GET /ordenes`, `/{id}`, `/{id}/bitacora`, `/{id}/recepcion`, `/{id}/recepcion/pdf` | `tal.orden.consultar` |
| `GET/POST/PUT /listas-verificacion`; `GET/PUT /campos-recepcion/{tipoUnidadId}` | leer: consultar; escribir: `tal.asignacion.administrar` |
| `GET/PUT/DELETE /recepciones-borrador` | `tal.orden.abrir`, por usuario |

Archivos: entidades `tal_orden_ingreso` (carga abrir, lectura consultar) y `tal_orden_firma_ingreso` (carga abrir, lectura consultar_todas), ambas con alcance de sucursal. Implementa además `IProcesosAbiertos` e `IImpedimentoSuspension` («Hay N órdenes de servicio abiertas.»).
Usa: ITerceros, IUnidades (lectura de uso), IFolios (`tal.orden`, serie S), IArchivosVinculados, ICompatibilidad opcional, IBitacora, IEventos.

## Trampas de OC-07
- Una orden abierta por unidad: la base va en READ COMMITTED, así que el `FOR UPDATE` previo al folio no ve a la apertura concurrente. Se vuelve a leer **después del folio** (la fila del contador serializa) y, si aparece, se revierte todo.
- Antes de pedir folio se valida todo (el folio es lo último); una falla posterior lo revierte con la transacción.
- La huella (SHA-256 del contenido canónico) se compara al firmar; tras la firma la recepción queda congelada (409 `tal.recepcion.ya_aceptada`).
- Los borradores son lo único que se borra; se purgan los de más de 30 días al guardar (T6, H-15). No publican eventos.
- `campo` y `tipoRespuesta` viajan en snake_case (alineado a las pantallas); el resto, camelCase.
- El comprobante PDF lleva la marca «DOCUMENTO DE PRUEBA» (D-T5, H-06 provisional) y ningún texto de condiciones.
- Un cambio de rutas obliga a subir `Rutas` en `CuentasDeTaller.cs`.
