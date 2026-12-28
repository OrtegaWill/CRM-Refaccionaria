# Acta de cotejo de las rutas de TAL (IT-990)

Fecha: 2026-12-26. Revisión sin código (seguridad). Base: `origin/main` (4d2daf468). El PR 800 (IT-982) seguía abierto: se cotejó contra la versión del catálogo que hay en `main`.

## Resultado

**PASA, sin hallazgos de gravedad alta.** Las 80 rutas de `Taller.Api` declaran con `ConPermiso` el permiso y la idempotencia que dicen `catalogo-api.md` §10 y la tabla de §6. Ninguna ruta de TAL pide solo sesión. Las rutas de dinero e inventario (entregas, devoluciones, reingresos, cerrar, cobro complementario, pasar a crédito, entregar, cancelar, clasificar consumo) exigen el permiso del catálogo. Hay cuatro hallazgos documentales (gravedad baja y media) y un punto no verificado.

## Cuenta

- Rutas en `Taller.Api/Rutas*.cs`: 80 (12 archivos). `CuentasDeTaller.cs`: `Rutas: 80`. Igual.
- Filas de la tabla «TAL» de §10 del catálogo: 80. Igual.
- Escrituras sin idempotencia: 1 (`POST …/presupuestos/{version}/calcular`), igual que `EscriturasSinIdempotencia` de `CuentasDeTaller.cs`. Las otras 38 escrituras llevan `.Idempotente()`.
- Permisos de TAL: 22 declarados en `DeclaracionTaller.cs` y 22 filas en `permisos.md` §3.4 (TAL; las de CRM aparte). Los roles semilla coinciden fila por fila con las columnas de `permisos.md`, salvo la columna AE (ver H-4).

## Método y control de la prueba

1. Se extrajo, con un guion temporal fuera del repositorio, de cada `Map*` el método, la ruta, el permiso de `ConPermiso` y la marca `Idempotente`; se comparó con las filas de §10. Resultado: 80 contra 80, cero diferencias.
2. Control: en una copia temporal del catálogo se quitó la fila `GET /ordenes/{id}/calidad`. El cotejo dio 80 contra 79 y listó exactamente esa ruta como diferencia (`DIF ('GET','/ordenes/{id}/calidad')`). El control pasa.
3. Casos de uso: no hubo rutas que solo pidan sesión; se revisaron en cambio los permisos secundarios del caso de uso de las rutas de dinero e inventario (ver H-1).

## Tabla ruta por ruta

Columna final: «=» significa que el permiso y la idempotencia coinciden con §10, y el permiso con `permisos.md` §3.4. Marcas: `Idem` idempotente, `LecHist` lectura histórica, `SuspEmerg` suspendible en emergencia.

| # | Archivo:línea | Método | Ruta | Permiso en código | Marcas | Catálogo §10 / permisos.md |
|---|---|---|---|---|---|---|
| 1 | RutasDeActividades.cs:23 | GET | `/ordenes/{id}/actividades` | `tal.orden.consultar` | LecHist | = |
| 2 | RutasDeActividades.cs:24 | GET | `/mis-actividades` | `tal.actividad.registrar` | - | = |
| 3 | RutasDeActividades.cs:25 | POST | `/ordenes/{id}/actividades` | `tal.actividad.registrar` | Idem | = |
| 4 | RutasDeActividades.cs:26 | POST | `/ordenes/{id}/actividades/{actId}/iniciar` | `tal.actividad.registrar` | Idem | = |
| 5 | RutasDeActividades.cs:27 | POST | `/ordenes/{id}/actividades/{actId}/pausar` | `tal.actividad.registrar` | Idem | = |
| 6 | RutasDeActividades.cs:28 | POST | `/ordenes/{id}/actividades/{actId}/terminar` | `tal.actividad.registrar` | Idem | = |
| 7 | RutasDeActividades.cs:29 | POST | `/ordenes/{id}/actividades/{actId}/cancelar` | `tal.actividad.registrar` | Idem | = |
| 8 | RutasDeActividades.cs:30 | POST | `/ordenes/{id}/actividades/{actId}/tramos/{tramoId}/corregir` | `tal.asignacion.administrar` | Idem | = |
| 9 | RutasDeActividades.cs:31 | POST | `/ordenes/{id}/incidencias` | `tal.actividad.registrar` | Idem | = |
| 10 | RutasDeActividades.cs:32 | POST | `/ordenes/{id}/terminar-trabajo` | `tal.actividad.registrar` | Idem | = |
| 11 | RutasDeActividades.cs:33 | POST | `/ordenes/{id}/lineas/{lineaId}/cancelar` | `tal.presupuesto.elaborar` | Idem | = |
| 12 | RutasDeAsignaciones.cs:21 | GET | `/tecnicos` | `tal.asignacion.administrar` | LecHist | = |
| 13 | RutasDeAsignaciones.cs:22 | GET | `/tecnicos/usuarios-asignables` | `tal.asignacion.administrar` | LecHist | = |
| 14 | RutasDeAsignaciones.cs:23 | POST | `/tecnicos` | `tal.asignacion.administrar` | Idem | = |
| 15 | RutasDeAsignaciones.cs:24 | PUT | `/tecnicos/{id}` | `tal.asignacion.administrar` | Idem | = |
| 16 | RutasDeAsignaciones.cs:25 | GET | `/bahias` | `tal.asignacion.administrar` | LecHist | = |
| 17 | RutasDeAsignaciones.cs:26 | POST | `/bahias` | `tal.asignacion.administrar` | Idem | = |
| 18 | RutasDeAsignaciones.cs:27 | PUT | `/bahias/{id}` | `tal.asignacion.administrar` | Idem | = |
| 19 | RutasDeAsignaciones.cs:28 | GET | `/ordenes/{id}/asignaciones` | `tal.orden.consultar` | LecHist | = |
| 20 | RutasDeAsignaciones.cs:29 | POST | `/ordenes/{id}/asignaciones` | `tal.asignacion.administrar` | Idem | = |
| 21 | RutasDeAsignaciones.cs:30 | POST | `/ordenes/{id}/asignaciones/{asignacionId}/retirar` | `tal.asignacion.administrar` | Idem | = |
| 22 | RutasDeAutorizacion.cs:21 | GET | `/ordenes/{id}/autorizaciones` | `tal.orden.consultar` | LecHist | = |
| 23 | RutasDeAutorizacion.cs:22 | POST | `/ordenes/{id}/autorizaciones` | `tal.presupuesto.registrar_autorizacion` | Idem | = |
| 24 | RutasDeAutorizacion.cs:23 | POST | `/ordenes/{id}/presupuestos/{version}/calcular` | `tal.importe.consultar` | - | = |
| 25 | RutasDeCalidad.cs:22 | GET | `/ordenes/{id}/calidad` | `tal.orden.consultar` | LecHist | = |
| 26 | RutasDeCalidad.cs:23 | POST | `/ordenes/{id}/calidad` | `tal.calidad.liberar` | Idem | = |
| 27 | RutasDeCancelacion.cs:20 | POST | `/ordenes/{id}/cancelar` | `tal.orden.cancelar` | Idem | = |
| 28 | RutasDeCancelacion.cs:21 | POST | `/ordenes/{id}/clasificar-consumo` | `tal.orden.cancelar` | Idem | = |
| 29 | RutasDeCierre.cs:22 | GET | `/ordenes/{id}/condiciones-cierre` | `tal.orden.consultar` | - | = |
| 30 | RutasDeCierre.cs:23 | POST | `/ordenes/{id}/cerrar` | `tal.orden.cerrar` | Idem SuspEmerg | = |
| 31 | RutasDeCierre.cs:24 | POST | `/ordenes/{id}/cobro-complementario` | `tal.orden.cerrar` | Idem SuspEmerg | = |
| 32 | RutasDeConfiguracionYBorradores.cs:23 | GET | `/listas-verificacion` | `tal.orden.consultar` | LecHist | = |
| 33 | RutasDeConfiguracionYBorradores.cs:24 | GET | `/listas-verificacion/{id}` | `tal.orden.consultar` | LecHist | = |
| 34 | RutasDeConfiguracionYBorradores.cs:25 | POST | `/listas-verificacion` | `tal.asignacion.administrar` | Idem | = |
| 35 | RutasDeConfiguracionYBorradores.cs:26 | PUT | `/listas-verificacion/{id}` | `tal.asignacion.administrar` | Idem | = |
| 36 | RutasDeConfiguracionYBorradores.cs:27 | GET | `/campos-recepcion/{tipoUnidadId}` | `tal.orden.consultar` | LecHist | = |
| 37 | RutasDeConfiguracionYBorradores.cs:28 | PUT | `/campos-recepcion/{tipoUnidadId}` | `tal.asignacion.administrar` | Idem | = |
| 38 | RutasDeConfiguracionYBorradores.cs:29 | GET | `/recepciones-borrador` | `tal.orden.abrir` | LecHist | = |
| 39 | RutasDeConfiguracionYBorradores.cs:30 | PUT | `/recepciones-borrador/{id}` | `tal.orden.abrir` | Idem | = |
| 40 | RutasDeConfiguracionYBorradores.cs:31 | DELETE | `/recepciones-borrador/{id}` | `tal.orden.abrir` | Idem | = |
| 41 | RutasDeEntrega.cs:19 | GET | `/ordenes/{id}/entrega` | `tal.orden.consultar` | - | = |
| 42 | RutasDeEntrega.cs:20 | POST | `/ordenes/{id}/pasar-a-credito` | `tal.orden.entregar` | Idem SuspEmerg | = |
| 43 | RutasDeEntrega.cs:21 | POST | `/ordenes/{id}/entregar` | `tal.orden.entregar` | Idem | = |
| 44 | RutasDeEntrega.cs:24 | GET | `/ordenes/{id}/entrega/pdf` | `tal.orden.consultar` | LecHist | = |
| 45 | RutasDeEntrega.cs:25 | GET | `/garantias` | `tal.orden.consultar_todas` | - | = |
| 46 | RutasDeEntrega.cs:26 | POST | `/ordenes/{id}/reingresos` | `tal.refaccion.devolver` | Idem | = |
| 47 | RutasDeOrdenes.cs:24 | POST | `/ordenes` | `tal.orden.abrir` | Idem | = |
| 48 | RutasDeOrdenes.cs:25 | GET | `/ordenes` | `tal.orden.consultar` | LecHist | = |
| 49 | RutasDeOrdenes.cs:26 | GET | `/ordenes/{id}` | `tal.orden.consultar` | LecHist | = |
| 50 | RutasDeOrdenes.cs:27 | GET | `/ordenes/{id}/bitacora` | `tal.orden.consultar` | LecHist | = |
| 51 | RutasDeOrdenes.cs:28 | PUT | `/ordenes/{id}` | `tal.orden.abrir` | Idem | = |
| 52 | RutasDeOrdenes.cs:29 | GET | `/ordenes/{id}/recepcion` | `tal.orden.consultar` | LecHist | = |
| 53 | RutasDeOrdenes.cs:30 | PUT | `/ordenes/{id}/recepcion` | `tal.orden.abrir` | Idem | = |
| 54 | RutasDeOrdenes.cs:31 | POST | `/ordenes/{id}/recepcion/aceptacion` | `tal.orden.abrir` | Idem | = |
| 55 | RutasDeOrdenes.cs:32 | GET | `/ordenes/{id}/recepcion/pdf` | `tal.orden.consultar` | LecHist | = |
| 56 | RutasDePresupuesto.cs:22 | GET | `/ordenes/{id}/hallazgos` | `tal.orden.consultar` | LecHist | = |
| 57 | RutasDePresupuesto.cs:23 | POST | `/ordenes/{id}/hallazgos` | `tal.diagnostico.registrar` | Idem | = |
| 58 | RutasDePresupuesto.cs:24 | PUT | `/ordenes/{id}/hallazgos/{hallazgoId}` | `tal.diagnostico.registrar` | Idem | = |
| 59 | RutasDePresupuesto.cs:25 | POST | `/ordenes/{id}/hallazgos/{hallazgoId}/descartar` | `tal.diagnostico.registrar` | Idem | = |
| 60 | RutasDePresupuesto.cs:26 | POST | `/hallazgos/{hallazgoId}/atender` | `tal.presupuesto.elaborar` | Idem | = |
| 61 | RutasDePresupuesto.cs:27 | POST | `/ordenes/{id}/presupuestos` | `tal.presupuesto.elaborar` | Idem | = |
| 62 | RutasDePresupuesto.cs:28 | POST | `/ordenes/{id}/lineas` | `tal.presupuesto.elaborar` | Idem | = |
| 63 | RutasDePresupuesto.cs:29 | PUT | `/ordenes/{id}/lineas/{lineaId}` | `tal.presupuesto.elaborar` | Idem | = |
| 64 | RutasDePresupuesto.cs:30 | DELETE | `/ordenes/{id}/lineas/{lineaId}` | `tal.presupuesto.elaborar` | Idem | = |
| 65 | RutasDePresupuesto.cs:31 | POST | `/ordenes/{id}/presupuestos/{version}/enviar` | `tal.presupuesto.elaborar` | Idem | = |
| 66 | RutasDePresupuesto.cs:32 | POST | `/ordenes/{id}/presupuestos/{version}/descartar` | `tal.presupuesto.elaborar` | Idem | = |
| 67 | RutasDePresupuesto.cs:33 | GET | `/ordenes/{id}/presupuestos` | `tal.importe.consultar` | LecHist | = |
| 68 | RutasDePresupuesto.cs:34 | GET | `/ordenes/{id}/presupuestos/{version}` | `tal.importe.consultar` | LecHist | = |
| 69 | RutasDePresupuesto.cs:35 | GET | `/ordenes/{id}/presupuestos/{version}/pdf` | `tal.importe.consultar` | LecHist | = |
| 70 | RutasDeSurtido.cs:21 | POST | `/ordenes/{id}/solicitudes-surtido` | `tal.refaccion.solicitar` | Idem | = |
| 71 | RutasDeSurtido.cs:22 | GET | `/ordenes/{id}/lineas` | `tal.orden.consultar` | LecHist | = |
| 72 | RutasDeSurtido.cs:23 | GET | `/surtido-pendiente` | `tal.refaccion.entregar` | - | = |
| 73 | RutasDeSurtido.cs:24 | GET | `/ordenes/{id}/lineas/{lineaId}/entregas` | `tal.orden.consultar` | LecHist | = |
| 74 | RutasDeSurtido.cs:25 | POST | `/ordenes/{id}/lineas/{lineaId}/entregas` | `tal.refaccion.entregar` | Idem | = |
| 75 | RutasDeSurtido.cs:26 | POST | `/ordenes/{id}/lineas/{lineaId}/devoluciones` | `tal.refaccion.devolver` | Idem | = |
| 76 | RutasDeSurtido.cs:27 | POST | `/ordenes/{id}/lineas/{lineaId}/ajustar-requerido` | `tal.presupuesto.elaborar` | Idem | = |
| 77 | RutasDeSurtido.cs:28 | POST | `/ordenes/{id}/lineas/{lineaId}/sustituir` | `tal.presupuesto.elaborar` | Idem | = |
| 78 | RutasDeSurtido.cs:29 | POST | `/ordenes/{id}/completar-reservas` | `tal.refaccion.solicitar` | Idem | = |
| 79 | RutasDeTablero.cs:20 | GET | `/tablero` | `tal.orden.consultar_todas` | - | = |
| 80 | RutasDeTablero.cs:21 | GET | `/unidades/{unidadId}/expediente` | `tal.orden.consultar_todas` | - | = |

Las rutas de actividades (23 a 33 de `RutasDeActividades.cs`), calidad (22 y 23 de `RutasDeCalidad.cs`), incidencias y `terminar-trabajo` (31 y 32 de `RutasDeActividades.cs`), que IT-982 dejó sin cotejar, quedan cotejadas y coinciden: actividades `tal.actividad.registrar` salvo el listado (`tal.orden.consultar`) y la corrección de tramo (`tal.asignacion.administrar`); calidad GET `tal.orden.consultar` y POST `tal.calidad.liberar`.

## Hallazgos

| Id | Gravedad | Dónde | Qué | Destino propuesto |
|---|---|---|---|---|
| H-1 | Media (documental) | `catalogo-api.md` §10 (filas de `entregar`, `cerrar`, `cobro-complementario`, `cancelar`, `clasificar-consumo`, `presupuestos/{version}/enviar`) | El código exige además permisos secundarios que el catálogo no lista: `tal.entrega.sin_pago.autorizar` y `tal.garantia.registrar` al entregar (`EntregaDeUnidad.cs:298`, `:311`); `tal.consumo_no_cobrado.autorizar` al cerrar, cobrar complemento y clasificar (`CierreTecnico.cs:225`, `CobroComplementario.cs:165`, `CancelarOrden.cs:108`); `tal.orden.cancelacion.autorizar` al cancelar (`CancelarOrden.cs:209`); `tal.mano_obra.precio_bajo_minimo.autorizar` al enviar (`EnviarPresupuesto.cs:300`). El control existe; solo falta documentarlo. | Ficha de documentación del catálogo (cuando se fusione el PR 800, que reserva el archivo) |
| H-2 | Baja | `catalogo-api.md` §6 (tabla de TAL, ~líneas 392 a 430) | No trae `GET /ordenes/{id}/entrega`, `POST /ordenes/{id}/reingresos` ni `GET /tecnicos/usuarios-asignables`, que sí están en §10 y en el código. Además `/actividades` dice que crear trabajo y retrabajo pide también `tal.asignacion.administrar`: es cierto (`RegistrarActividades.cs:134`) y §10 lo dice. | Misma ficha que H-1 |
| H-3 | Baja | `catalogo-api.md` ~línea 1270 («Planeado, sin rutas en el código») | Dice que tablero, expediente de unidad y garantías no están en la tabla de TAL; ya están (§10, 80 rutas). Solo las citas siguen sin ruta. | Misma ficha que H-1 |
| H-4 | Baja | `DeclaracionTaller.cs:100 a 121` contra `permisos.md` §3.4 | La semilla incluye al Administrador de empresa (AE) en filas donde `permisos.md` deja la columna AE vacía (p. ej. `tal.cita.administrar`, `tal.orden.abrir`, `tal.refaccion.entregar`). Los demás roles coinciden. Parece la convención de que el AE tiene todo, pero la tabla no lo dice. | Decisión del coordinador: aclarar en `permisos.md` o quitar AE de la semilla |

Observación sin gravedad: `SuspendibleEnEmergencia` está en `cerrar`, `cobro-complementario` y `pasar-a-credito` pero no en `entregar` (`RutasDeCierre.cs:23-24`, `RutasDeEntrega.cs:20-21`); el catálogo no trata la marca de TAL. Se deja a la ficha de emergencia (ADR-015, DEC-093), no se afirma error.

## No verificado

- Que los permisos secundarios de H-1 se rechacen en la práctica con 403 o 422: solo se leyó el código, no se corrió ninguna prueba (modo acotado, sin baterías).
- Que `pasar-a-credito` exija en su caso de uso un permiso de crédito de FIN o VEN además de `tal.orden.entregar`: no se rastreó la llamada entre módulos.

Limpieza: sin procesos ni contenedores propios.
