# IT-nnn (OC-07) — Abrir la orden: recepción, borradores, listas y campos, aceptación, archivos y comprobante (borrador)

- Estado: **Borrador.** Se lanza cuando OC-06 esté integrada en `main` (misma reserva de módulo).
- Programador: uno, carril P1 (servidor TAL). Modelo: Sonnet.
- Rama / worktree: `iter/IT-nnn-tal-recepcion` / `/root/wt/IT-nnn`
- Clasificación: **compleja** (folios, concurrencia, aislamiento, archivos con datos personales). Integración .NET obligatoria.

## Entrada
- Especificación: SPEC-TAL-001 §6.1 puntos 1, 3, 4 (Abrir, Listar, detalle, bitácora, Editar encabezado, Editar recepción, Aceptación, Listas y campos, borradores), 5, 6 y 7; modelo común B (fila 1), D y E.
- Historias: US-TAL-001, US-TAL-003, US-TAL-004, US-TAL-027 (listas y campos).
- Decisiones: DEC-209 (D4: empezar sin firma con motivo; D7: no se borra ninguna fotografía ni firma), DEC-224 (H-15: borradores a 30 días; H-18: sin datos reales en el taller hasta la opinión legal).
- Contratos usados (existen en `origin/main`): `ITerceros.ObtenerAsync` (`BloqueadoVentas`), `IUnidades.ObtenerAsync` (`PropietarioActualId`) y `IUnidades.RegistrarLecturaAsync` (K7), `ICompatibilidad.ConfiguracionDeUnidadAsync` (opcional, AUT), `IFolios`, `IArchivosVinculados` (K12), `IEntidadConArchivos`, `IProcesosAbiertos`, `IImpedimentoSuspension`, `IBitacora`, `IEventos`.
- Datos del negocio: ninguno para programar. Listas de verificación, campos obligatorios y textos del comprobante los captura el negocio después (N1, N2, N4; preguntas 2, 3 y 5).

## Objetivo
Un asesor abre una orden de servicio con folio `S`, deja constancia de cómo llegó la unidad (ficha, lista, pertenencias, fotografías, firma o motivo) y entrega el comprobante de recepción.

## Alcance
- **Sí:** `POST /tal/ordenes` con sus seis validaciones en orden y su efecto en una transacción (folio al final); `GET /tal/ordenes` (`q`, filtros, página), `GET /{id}`, `GET /{id}/bitacora`; `PUT /{id}` (encabezado); `GET` y `PUT /{id}/recepcion`; `POST /{id}/recepcion/aceptacion`; `GET /{id}/recepcion/pdf`; borradores `GET`, `PUT`, `DELETE /tal/recepciones-borrador/{id}` con la purga de 30 días al guardar (H-15); listas de verificación y campos obligatorios (`/tal/listas-verificacion`, `/tal/campos-recepcion/{tipoUnidadId}`); entidades de archivo `tal_orden_ingreso` y `tal_orden_firma_ingreso`; `IProcesosAbiertos` e `IImpedimentoSuspension` («Hay N órdenes de servicio abiertas»); eventos `tal.orden.abierta` y `tal.orden.actualizada`; `acciones` de esta especificación en `OrdenDetalle` (`editarRecepcion`, `aceptar`).
- **No:** cancelar (OC-16), tablero, expediente y vista única del cliente (OC-20), citas (OC-21; `citaId` se valida con la validación 6 de la especificación y, como en T1 no se crean citas, uno no nulo responde 422 `tal.cita.no_valida`), asignaciones y alcance del mecánico (OC-08), pantallas (OC-22), textos legales en el comprobante (N4), `catalogo-api.md` y `permisos.md` (los dejó OC-06).

## Reglas y criterios que aplica
BR-TAL-001, BR-TAL-020, BR-TER-002, BR-TER-004, BR-CORE-001/002/003/006; AC-TAL-01, AC-TAL-02; CP-TAL-50, CP-TAL-51; NFR-PRO-04.

## Archivos reservados
`src/backend/Modulos/Taller/**`, `Pruebas/Integracion/Taller/**`, `Pruebas/Unitarias/Taller/**` y esta ficha. Migración nueva de `tal/` solo si `tal/0001` no alcanza (número al integrar). Ningún archivo de otro módulo ni compartido; si hace falta, detenerse y avisar.

## Criterios comprobables (integración por HTTP con un `EscenarioTaller` ficticio; literales propios, L4)
1. **AC-TAL-01:** abrir con los mínimos → 201 con `Location`, folio con serie `S`, estado `recibida`, `sinAceptacion: true`, quien recibe y fecha; renglón `abrir` en la bitácora de la orden y evento `tal.orden.abierta` en la misma transacción.
2. **AC-TAL-02:** con un campo configurado como obligatorio para el tipo de unidad y sin capturar → 422 `BR-TAL-020` con un renglón de `detalle` por faltante; la siguiente apertura válida toma el folio inmediato (no se salta).
3. Cincuenta aperturas a la vez → 50 folios consecutivos sin huecos. Dos a la vez de la misma unidad sin `confirmarOrdenAbierta` → una 201 y otra 409 `tal.unidad.con_orden_abierta` con la lista de órdenes.
4. Misma `Idempotency-Key` y mismo cuerpo → una sola orden y la misma respuesta; otra clave con el mismo `ordenId` → 409 `tal.orden.ya_abierta` con `ordenId` y folio.
5. Validaciones, cada una con su código: cliente «público en general», inactivo o sin rol cliente → 422 `tal.cliente.no_valido`; cliente bloqueado → 422 `tal.cliente.bloqueado`; unidad de baja → 422 `tal.unidad.no_valida`; unidad de otro propietario → 422 `BR-TER-004` con `propietarioActual`; lista no vigente → 422 `tal.lista.no_vigente`; punto obligatorio sin respuesta → 422 `BR-TAL-020` con `recepcion.respuestas[puntoId]`.
6. Lectura menor que la última sin nota → 422 `tal.recepcion.lectura_menor` con `ultimaLectura`; con nota, 201 y la nota en la bitácora; la lectura llega a la unidad (`RegistrarLecturaAsync`).
7. Falla inyectada después de reservar el folio y antes de confirmar → ni orden, ni folio consumido, ni evento, ni borrador borrado.
8. Firma (CP-TAL-51): con huella vieja → 409 `tal.recepcion.cambio`; con un archivo subido a otra orden → 422 `tal.archivo.no_valido`; después de firmar, editar la recepción → 409 `tal.recepcion.ya_aceptada`; sin firma y con motivo → `sinAceptacion` sigue verdadero y queda el motivo; firma y motivo juntos o ninguno → 422 `core.datos_invalidos`.
9. Borradores: cada usuario ve solo los suyos; abrir con `borradorId` lo borra en la misma transacción; al guardar uno, se borran los no tocados en más de 30 días (alcance según T6-1); los borradores no publican eventos.
10. Listas: otra activa del mismo tipo y momento → 422 `tal.lista.repetida`; un punto que deja de venir queda inactivo; la respuesta guardada conserva el texto del punto aunque la lista cambie después.
11. Aislamiento: orden, bitácora, recepción y fotografía de otra sucursal → 404 `core.no_existe`; una fotografía de una orden ajena → 404 aunque se conozca su identificador.
12. Sin `tal.orden.abrir` → 403 en abrir, editar, aceptar y borradores; con `tal.orden.consultar` se lee.
13. `GET …/recepcion/pdf` → 200 `application/pdf` con el folio y los datos capturados, sin textos de condiciones (N4 sin respuesta).
14. Con una orden abierta, deshabilitar `tal` o suspender la sucursal se rechaza con el motivo «Hay N órdenes de servicio abiertas» (SPEC-TAL-001 §6.1, punto 1) con N = 1; sin órdenes abiertas, no hay impedimento.
15. Volumen: con 20,000 órdenes ficticias, `GET /tal/ordenes?q=` hace un número fijo de consultas por página (no una por orden). La especificación no fija tiempo para esta ruta: no se inventa uno.

## Mutaciones que deben morir (DEC-110: seguridad y contratos)
Quitar `sucursal_id` de una consulta; asignar el folio antes de validar; no comparar la huella al firmar; aceptar un archivo de otra orden; publicar el evento fuera de la transacción.

## Pendiente antes de lanzar (ver `pendientes-antes-de-t1.md`)
T6-1 (purga de la sucursal o del usuario), T-d (puertos en esta iteración), T-f (alcance de los archivos de TAL), B7 (fila del diccionario §18) y la conducta del comprobante (H-06 aplicado al taller).

## Aprobación del plan
| Responsable técnico | Fecha | Decisión |
|---|---|---|
| | | |
