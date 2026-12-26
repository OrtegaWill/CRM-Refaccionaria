# Cobertura de pruebas de recurso ajeno en rutas `{id}` de TAL y AUT (IT-1006)

Revisión sin código, 2026-12-26, base `origin/main` 885e808ff. Fuente: `Modulos/Taller/Taller.Api/Rutas*.cs`, `Modulos/Automotriz/Automotriz.Api/Rutas*.cs` y `Pruebas/Integracion/{Taller,Automotriz}`. Rutas contadas con `git grep` de `.Map{Get,Post,Put,Delete}(` con `{id}` (u otro parámetro de recurso); no se corrió ninguna prueba.

**Cantidad real: TAL 66 rutas, AUT 13** (el acta IT-998 decía 62 y 13). Las rutas de TAL con prefijo constante (`Actividad`, `Ruta` de Calidad) cuentan.

**Criterio.** Cubierta: una prueba pide el recurso de otra sucursal u otra empresa (o de un mecánico sin asignación) y espera 404. Parcial: solo prueba un id inexistente (Guid aleatorio) o solo cubre otro verbo de la misma ruta. Sin prueba: nada. Gravedad: alta = escribe o toca dinero, inventario o importes; media = escribe sin dinero, o lee importes; baja = lee sin importes.

**Resumen.** TAL: 25 Cubierta, 6 Parcial, 35 Sin prueba (17 Sin + 3 Parcial son de gravedad alta). AUT: 7 Cubierta, 3 Parcial, 3 Sin prueba (ninguna alta: AUT no maneja dinero). Salvo donde se indica, la prueba cubre otra sucursal (misma empresa), no otra empresa en TAL.

Abreviaturas: `S`=SeguridadYVolumenPruebas, `Asg`=AsignacionesPruebas, `Act`=ActividadesYTerminarTrabajoPruebas, `Pb`=PresupuestoBorradorPruebas (todo bajo `refaccionarias-platform/src/backend/Pruebas/Integracion/Taller/`).

## TAL (66)

| # | Método y ruta (permiso) | Veredicto | Evidencia o gravedad |
|---|---|---|---|
| 1 | GET `/ordenes/{id}` (orden.consultar) | Cubierta | `S.cs:25` NFR_PRO_04 (UPDATE sucursal_id, línea 36-41); `Asg.cs:350` mecánico sin asignación |
| 2 | GET `/ordenes/{id}/bitacora` | Cubierta | `S.cs:25` |
| 3 | PUT `/ordenes/{id}` (orden.abrir) | Cubierta | `S.cs:25` (ReemplazarAsync ruta) |
| 4 | GET `/ordenes/{id}/recepcion` | Cubierta | `S.cs:25`; `Asg.cs:339` |
| 5 | PUT `/ordenes/{id}/recepcion` | Cubierta | `S.cs:25` |
| 6 | POST `/ordenes/{id}/recepcion/aceptacion` | Cubierta | `S.cs:25` |
| 7 | GET `/ordenes/{id}/recepcion/pdf` | Cubierta | `S.cs:25` |
| 8 | GET `/ordenes/{id}/asignaciones` | Cubierta | `Asg.cs:412` AC10 `listaAjena` (434); `Asg.cs:339` |
| 9 | POST `/ordenes/{id}/asignaciones` | Cubierta | `Asg.cs:412` AC10 `ordenAjena` (433) |
| 10 | POST `/ordenes/{id}/asignaciones/{asignacionId}/retirar` | Parcial | `Asg.cs:320` solo asignación inexistente en orden propia. Alta (escribe asignaciones) no, media |
| 11 | PUT `/tecnicos/{id}` | Cubierta | `Asg.cs:412` `tecnicoAjenoPut` (435) |
| 12 | PUT `/bahias/{id}` | Cubierta | `Asg.cs:148` AC1/AC2 `ajenaDesdeAqui` (170) |
| 13 | GET `/ordenes/{id}/calidad` | Cubierta | `CalidadPruebas.cs:155` (UPDATE sucursal_id) |
| 14 | POST `/ordenes/{id}/calidad` | Cubierta | `CalidadPruebas.cs:156` |
| 15 | POST `/ordenes/{id}/cancelar` | Cubierta | `CancelarOrdenPruebas.cs:246` |
| 16 | POST `/ordenes/{id}/clasificar-consumo` | Sin prueba | ALTA (inventario/garantía): `RutasDeCancelacion.cs:21` |
| 17 | GET `/ordenes/{id}/condiciones-cierre` | Cubierta | `CierreTecnicoPruebas.cs:180` |
| 18 | POST `/ordenes/{id}/cerrar` | Cubierta | `CierreTecnicoPruebas.cs:181` |
| 19 | POST `/ordenes/{id}/cobro-complementario` | Sin prueba | ALTA (dinero): `RutasDeCierre.cs:24` |
| 20 | GET `/ordenes/{id}/actividades` | Cubierta | `Act.cs:332` (mecánico sin asignación) |
| 21 | POST `/ordenes/{id}/actividades` | Sin prueba | media: `RutasDeActividades.cs:25` |
| 22 | POST `.../actividades/{actId}/iniciar` | Sin prueba | media: `RutasDeActividades.cs:26` |
| 23 | POST `.../actividades/{actId}/pausar` | Cubierta | `Act.cs:335` (actividad ajena, OtroMecanico) |
| 24 | POST `.../actividades/{actId}/terminar` | Sin prueba | media: `RutasDeActividades.cs:28` |
| 25 | POST `.../actividades/{actId}/cancelar` | Sin prueba | media: `RutasDeActividades.cs:29` |
| 26 | POST `.../actividades/{actId}/tramos/{tramoId}/corregir` | Sin prueba | media (corrige horas; confirmar si alimenta mano de obra cobrable): `RutasDeActividades.cs:30` |
| 27 | POST `/ordenes/{id}/incidencias` | Sin prueba | media: `RutasDeActividades.cs:31` |
| 28 | POST `/ordenes/{id}/terminar-trabajo` | Cubierta | `Act.cs:255` (sin asignación, 404) |
| 29 | POST `/ordenes/{id}/lineas/{lineaId}/cancelar` | Sin prueba | ALTA (línea cobrable): `RutasDeActividades.cs:33` |
| 30 | GET `/ordenes/{id}/autorizaciones` | Sin prueba | media: `RutasDeAutorizacion.cs:21` |
| 31 | POST `/ordenes/{id}/autorizaciones` | Sin prueba | ALTA (autorización del cliente, base del cobro y reserva): `RutasDeAutorizacion.cs:22` |
| 32 | POST `/ordenes/{id}/presupuestos/{version}/calcular` | Sin prueba | media (lee importes): `RutasDeAutorizacion.cs:23` |
| 33 | GET `/ordenes/{id}/entrega` | Parcial | `CierreTecnicoPruebas.Entrega.cs:85` solo orden inexistente. Media (lee saldo) |
| 34 | POST `/ordenes/{id}/pasar-a-credito` | Sin prueba | ALTA (crédito): `RutasDeEntrega.cs:20` |
| 35 | POST `/ordenes/{id}/entregar` | Sin prueba | ALTA (entrega y saldo): `RutasDeEntrega.cs:21` |
| 36 | GET `/ordenes/{id}/entrega/pdf` | Parcial | `CierreTecnicoPruebas.Reingreso.cs:237` solo inexistente. Media |
| 37 | POST `/ordenes/{id}/reingresos` | Sin prueba | ALTA (inventario): `RutasDeEntrega.cs:26` |
| 38 | GET `/listas-verificacion/{id}` | Sin prueba | baja: `RutasDeConfiguracionYBorradores.cs:24` |
| 39 | PUT `/listas-verificacion/{id}` | Sin prueba | media: `RutasDeConfiguracionYBorradores.cs:26` |
| 40 | GET `/campos-recepcion/{tipoUnidadId}` | Sin prueba | baja: `RutasDeConfiguracionYBorradores.cs:27` |
| 41 | PUT `/campos-recepcion/{tipoUnidadId}` | Sin prueba | media: `RutasDeConfiguracionYBorradores.cs:28` |
| 42 | PUT `/recepciones-borrador/{id}` | Cubierta | `RecepcionYFirmaPruebas.cs:162` (borrador de otro usuario, 404; no hay prueba de otra sucursal) |
| 43 | DELETE `/recepciones-borrador/{id}` | Cubierta | `RecepcionYFirmaPruebas.cs:163` (mismo alcance) |
| 44 | GET `/ordenes/{id}/hallazgos` | Sin prueba | baja: `RutasDePresupuesto.cs:22` |
| 45 | POST `/ordenes/{id}/hallazgos` | Cubierta | `Pb.cs:310` (mecánico sin asignación, 404) |
| 46 | PUT `.../hallazgos/{hallazgoId}` | Sin prueba | media: `RutasDePresupuesto.cs:24` |
| 47 | POST `.../hallazgos/{hallazgoId}/descartar` | Sin prueba | media: `RutasDePresupuesto.cs:25` |
| 48 | POST `/hallazgos/{hallazgoId}/atender` | Sin prueba | ALTA (genera línea de presupuesto): `RutasDePresupuesto.cs:26` |
| 49 | POST `/ordenes/{id}/presupuestos` | Sin prueba | ALTA: `RutasDePresupuesto.cs:27` |
| 50 | POST `/ordenes/{id}/lineas` | Parcial | `Pb.cs:203` solo orden inexistente. ALTA: `RutasDePresupuesto.cs:28` |
| 51 | PUT `/ordenes/{id}/lineas/{lineaId}` | Sin prueba | ALTA: `RutasDePresupuesto.cs:29` |
| 52 | DELETE `/ordenes/{id}/lineas/{lineaId}` | Sin prueba | ALTA: `RutasDePresupuesto.cs:30` |
| 53 | POST `.../presupuestos/{version}/enviar` | Parcial | `PresupuestoEnvioPruebas.cs:224` solo inexistente. ALTA: `RutasDePresupuesto.cs:31` |
| 54 | POST `.../presupuestos/{version}/descartar` | Sin prueba | ALTA: `RutasDePresupuesto.cs:32` |
| 55 | GET `/ordenes/{id}/presupuestos` | Sin prueba | media (importes): `RutasDePresupuesto.cs:33` |
| 56 | GET `.../presupuestos/{version}` | Sin prueba | media (importes). `PresupuestoEnvioPruebas.cs:373` es versión 9 inexistente de orden propia, no ajeno: `RutasDePresupuesto.cs:34` |
| 57 | GET `.../presupuestos/{version}/pdf` | Sin prueba | media (importes): `RutasDePresupuesto.cs:35` |
| 58 | POST `/ordenes/{id}/solicitudes-surtido` | Sin prueba | ALTA (reserva de inventario): `RutasDeSurtido.cs:21` |
| 59 | GET `/ordenes/{id}/lineas` | Cubierta | `SustitucionYReservasPruebas.cs:469` (mecánico sin asignación) y `:476` (otra sucursal) |
| 60 | GET `.../lineas/{lineaId}/entregas` | Cubierta | `SurtidoDeRefaccionesPruebas.cs:234` (mecánico sin asignación) |
| 61 | POST `.../lineas/{lineaId}/entregas` | Parcial | `SurtidoDeRefaccionesPruebas.cs:230` solo orden inexistente. ALTA (salida de inventario): `RutasDeSurtido.cs:25` |
| 62 | POST `.../lineas/{lineaId}/devoluciones` | Sin prueba | ALTA (inventario): `RutasDeSurtido.cs:26` |
| 63 | POST `.../lineas/{lineaId}/ajustar-requerido` | Sin prueba | ALTA (cantidad y reserva): `RutasDeSurtido.cs:27` |
| 64 | POST `.../lineas/{lineaId}/sustituir` | Sin prueba | ALTA: `RutasDeSurtido.cs:28` |
| 65 | POST `/ordenes/{id}/completar-reservas` | Sin prueba | ALTA (reservas): `RutasDeSurtido.cs:29` |
| 66 | GET `/unidades/{unidadId}/expediente` | Cubierta | `BordesDeTallerPruebas.cs:31` (unidad real de otra empresa, 404; control propia 200) |

La fila 10 es de gravedad media (escribe asignaciones, sin dinero). Las filas 20 (GET actividades), 23 y 28 se cubrieron con mecánico sin asignación, que la ficha admite como ajeno. Nota: el expediente (66) y los GET con `LecturaHistorica` no se evaluaron aparte.

## AUT (13)

| # | Método y ruta | Veredicto | Evidencia o gravedad |
|---|---|---|---|
| 1 | GET `/aplicaciones/{id}` | Cubierta | `AplicacionesPruebas.cs:148` (fila de otra empresa creada en 139-143) |
| 2 | PUT `/aplicaciones/{id}` | Cubierta | `AplicacionesPruebas.cs:146` |
| 3 | POST `/aplicaciones/{id}/revisar` | Cubierta | `AplicacionesPruebas.cs:147` |
| 4 | GET `/configuraciones/{id}/partes` | Parcial | `BusquedaPruebas.cs:161,173` solo Guid inexistente. baja |
| 5 | GET `/partes/{conceptoId}/ficha` | Parcial | `BusquedaPruebas.cs:289` solo inexistente. baja |
| 6 | PUT `/referencias-cruzadas/{id}` | Cubierta | `ReferenciasYVinculosPruebas.cs:109` (otra empresa, INSERT en 95-97) |
| 7 | PUT `/vinculos/{id}` | Sin prueba | media: `RutasDeReferenciasYVinculos.cs:58`; `ReferenciasYVinculosPruebas.cs:160` solo propio |
| 8 | PUT `/numeros-alternos/{id}` | Sin prueba | media: `RutasDeReferenciasYVinculos.cs:79`; `ReferenciasYVinculosPruebas.cs:180` solo propio |
| 9 | GET `/unidades/{unidadId}/vehiculo` | Parcial | `NavegacionYUnidadPruebas.cs:123,143` Guid aleatorio, no una unidad real de otra empresa. media (VIN/placa) |
| 10 | PUT `/unidades/{unidadId}/vehiculo` | Sin prueba | media (escribe VIN/placa): `RutasDeVehiculoDeUnidad.cs:24`; `NavegacionYUnidadPruebas.cs:121` solo configuración ajena en el cuerpo |
| 11 | GET `/versiones/{id}` | Cubierta | `VersionesPruebas.cs:387` |
| 12 | POST `/versiones/{id}/activar` | Cubierta | `VersionesPruebas.cs:388` (más plataforma, 392) |
| 13 | POST `/versiones/{id}/descartar` | Cubierta | `VersionesPruebas.cs:389` |

## Control de 5 filas «Cubierta» leídas en su cuerpo
1. TAL 1-7: `SeguridadYVolumenPruebas.cs:25-52`: mueve orden, recepción y evento a `OtraSucursalId` y exige 404 `core.no_existe` en las 7 rutas; control de 200 antes. Válida.
2. TAL 13-14: `CalidadPruebas.cs:154-157`: cambia la sucursal de la orden y exige 404 en GET y POST. Válida.
3. TAL 15: `CancelarOrdenPruebas.cs:245-247`: orden2 pasa a otra sucursal, cancelar da 404. Válida.
4. TAL 9/11/8: `AsignacionesPruebas.cs:412-436` con técnico, bahía y orden creados en la segunda sucursal. Válida.
5. AUT 11-13: `VersionesPruebas.cs:379-392`: versión sembrada con `OtraEmpresaId`, 404 en GET, activar y descartar; control propio con la de plataforma. Válida.

## Fichas de programación que corresponderían (sin escribirlas), por prioridad
1. **Alta, dinero y cierre:** orden ajena (otra sucursal) en `cobro-complementario`, `pasar-a-credito`, `entregar`, `reingresos`, `autorizaciones` POST y `clasificar-consumo` (TAL 16, 19, 31, 34, 35, 37). Un solo archivo de prueba con la técnica de `S.cs:25` (UPDATE sucursal_id).
2. **Alta, presupuesto y líneas:** `presupuestos` POST, `lineas` POST/PUT/DELETE, `enviar`, `descartar`, `atender`, `cancelar-linea` (TAL 29, 48-54).
3. **Alta, inventario:** `solicitudes-surtido`, `entregas` POST, `devoluciones`, `ajustar-requerido`, `sustituir`, `completar-reservas` (TAL 58, 61-65).
4. **Media, escritura sin dinero:** actividades (iniciar, terminar, cancelar, corregir, incidencias), hallazgos PUT/descartar, listas y campos PUT, `retirar`; AUT `vinculos`, `numeros-alternos`, `unidades/vehiculo` PUT (TAL 10, 21-22, 24-27, 39, 41, 46-47; AUT 7, 8, 10).
5. **Media y baja, lecturas:** presupuestos GET/PDF, `calcular`, `entrega` GET/PDF, `autorizaciones` GET, hallazgos GET, listas/campos GET; AUT configuraciones/partes, ficha, vehículo GET con recurso real de otra empresa (TAL 30, 32-33, 36, 38, 40, 44, 55-57; AUT 4, 5, 9).
6. **Adicional:** las pruebas de TAL cubren otra sucursal; ninguna siembra un recurso de otra empresa salvo el expediente (66). Añadir otra empresa a las filas 1-9 sería una ficha aparte (PS-10).

Límites de esta revisión: cotejo por `git grep` de aserciones 404 (`NotFound`, `no_existe`, `404`) en las carpetas citadas; una prueba que verifique el aislamiento con otra forma de aserción no habría salido. No se corrió ninguna prueba.
