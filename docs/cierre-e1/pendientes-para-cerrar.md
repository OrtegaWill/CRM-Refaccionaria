# Pendientes para el cierre técnico de E1 (corte 2026-12-05, tarde)

Estado verificado contra `origin/main` `cd0dd43b` con `git grep`, `git log`, las fichas y `gh`. **No se compiló ni se
corrió ninguna prueba.** Este documento propone: no acepta nada, no reserva nada y no lanza trabajo. Los números de
iteración (la siguiente libre según el coordinador) los asigna él; aquí las fichas se llaman `P-nn`.

Tamaño: **S** hasta medio día de un programador; **M** un día; **L** varias iteraciones.
`B/` = `refaccionarias-platform/src/backend/`; `A/` = `refaccionarias-platform/src/frontend/aplicacion/src/app/`;
`N/` = `refaccionarias-platform/src/frontend/bibliotecas/nucleo/`; `D/` = `refaccionarias-platform/docs/`;
`M/` = `refaccionarias-platform/database/migrations/`.

«Cierre técnico» no es aceptación: E1 no se acepta sin factura real (adaptador del proveedor, `plan-terminacion.md`
§4.2), prueba con equipo real, datos del cliente y la firma de Ortega y del cliente. Nada de eso está en esta lista.

## 1. En vuelo (reservas que condicionan lo demás)

| Iteración | Estado al corte | Archivos que tiene (los que chocan) |
|---|---|---|
| IT-357 (H-39 y DEC-220, servidor) | PR 211 abierto; revisión PASA | `B/Modulos/Core/`, pruebas de Core, `CuentasDeCore.cs`, SPEC-CORE-001 y 002, `D/02-requirements/criterios-aceptacion.md`, `D/09-testing/casos-prueba.md` |
| IT-358 (pantallas H-46, H-39, mensaje H-45) | PR 210 abierto; revisión PASA | `A/inventarios/{conteo-detalle*,LEEME.md}`, `A/administracion/usuarios/`, `N/administracion/`, `N/inventarios/inventarios.mensajes.ts`, `N/finanzas/{finanzas.mensajes.ts,finanzas.servicio.spec.ts}` |
| IT-359 (H-03 B) | rama local, en revisión | `A/credito/{abono-formulario.ts,abono-formulario.spec.ts,LEEME.md}`, SPEC-FIN-001 |
| IT-343 (costo sin impuesto) | en curso, sin commit | `B/Modulos/Catalogo/Catalogo.Aplicacion/{ListasYPrecios,Importaciones}.cs`, `D/04-architecture/catalogo-api.md`, prueba nueva de Catálogo |
| IT-344 (hora de sucursal en exportados) | en curso, sin commit | `B/Modulos/Reportes/Reportes.Aplicacion/GeneradorDeArchivoDeReporte.cs`, `B/Pruebas/Integracion/Reportes/` |

Con más de un programador de servidor la reserva es por módulo (CLAUDE.md): mientras IT-343 esté abierta no se lanza
otra cosa de `Catalogo`; IT-357 ocupa `Core`; IT-344, `Reportes`.

## 2. Orden propuesto

| Orden | Qué | Tam. | Espera a |
|---|---|---|---|
| 0 | Integrar PR 210 y 211, IT-359, IT-343 e IT-344 | S cada una | CI, revisión |
| 1 | P-01 enmienda H-40 (SPEC-INV-001, T7) | S (documento) | PR 211 (criterios y casos) |
| 1 | P-04 H-28 rol cliente | S | IT-343 solo para la fila de `catalogo-api.md` |
| 1 | P-11 pruebas frágiles F-1 y F-2; P-17 control del guion previo | S, S | — |
| 2 | P-02 H-40 servidor, luego P-03 H-40 pantalla | M, M | P-01; P-03 además PR 210 |
| 2 | P-08 H-19 (COM), P-09 H-23 (FIN), P-06 H-31 (mostrador), P-13 C3 | S cada una | — |
| 2 | P-10 H-05 y H-06 conducta provisional | M | P-01 no; precisar SPEC-POS-001 |
| 3 | P-07 H-32; P-12 C1; luego C2 (P-12b) | S, M, M | IT-343 |
| 3 | P-14 C4; P-15 C5 | M, M | — |
| 3 | P-05 H-29 permiso limitado | M | P-04 y precisión de SPEC-TER-001 |
| 3 | P-16 H-37 reserva en el movimiento | M | P-02 (mismo módulo y numeración) |
| 4 | P-18 a P-22 controles de §6.2; P-23 pruebas frágiles F-3 a F-5 | S cada una | P-19 espera a PR 210 |
| 4 | P-24 textos de `catalogo-api.md`; documentos de §5 | S | IT-343 y PR 211 |
| 5 | Verificación final de §6 | M | todo lo anterior |

Camino más largo: P-01 → P-02 → P-03 (H-40), la que la hoja de decisiones señala como la que podría impedir cerrar E1.

## 3. Pendientes funcionales: estado verificado y ficha propuesta

### H-40 / FR-INV-005 (DEC-219 H-40 A)

**Estado en `main`:** no está. La tarea diaria guarda el resultado en `inv_verificacion` (`Inventarios.Aplicacion/Tareas.cs`)
y solo deja aviso en el registro; SPEC-INV-001 sigue con la duda T7 abierta (líneas 137 y 172) y `catalogo-api.md` no
tiene ruta de verificación ni de recálculo.

| Ficha | Alcance | Reserva | Choques |
|---|---|---|---|
| **P-01** (documento, S) | Resolver T7: rutas de consulta y recálculo, permiso, bitácora, evento, criterio y casos. El permiso y quién lo tiene se escriben en la enmienda; no los decide quien programa | SPEC-INV-001, `D/02-requirements/{permisos,criterios-aceptacion}.md`, `D/09-testing/casos-prueba.md`, solicitud de cambio en `D/00-governance/cambios/` | IT-357 (criterios y casos) |
| **P-02** (compleja, inventario, M) | Servidor: consultar diferencias y recalcular el saldo desde los movimientos sin editarlos (BR-INV-001, BR-INV-002), con idempotencia, bitácora y evento. Mutaciones y segunda revisión | `B/Modulos/Inventarios/`, `B/Pruebas/Integracion/Inventarios/`, `B/Pruebas/Arquitectura/Cuentas/CuentasDeInventarios.cs`, `M/inv/` si hace falta, `catalogo-api.md` | IT-343 (`catalogo-api.md`); P-16 (módulo) |
| **P-03** (compleja, pantallas, M) | Pantalla en Existencias con teclado completo y mensajes | `A/inventarios/` (archivos nuevos, `rutas.ts`, `permisos.ts`, `LEEME.md`), `N/inventarios/`, `A/cascaron/secciones.ts` | IT-358 (`inventarios.mensajes.ts`, LEEME) |

### H-28 / AC-TER-01 (DEC-219 H-28 A)

**Estado en `main`:** no está. `POST /ter/terceros/{id}/roles` pide `ter.tercero.editar`
(`Terceros.Api/RutasDeTerceros.cs`), el rol «Vendedor» no lo tiene y la prueba literal sigue con `Skip`
(`Terceros/CriteriosLiteralesE1TercerosPruebas.cs`).

**P-04** (compleja, permisos, S). Agregar el rol «cliente» pide `ter.tercero.crear`; los demás roles y quitar roles siguen
con `editar`. Quitar el `Skip`; la pantalla ofrece la acción a quien puede.
Reserva: `B/Modulos/Terceros/`, `B/Pruebas/Integracion/Terceros/`, `A/terceros/{tercero-formulario,tercero-ficha}.ts` y sus
spec, SPEC-TER-001, `permisos.md`, fila de terceros de `catalogo-api.md`. Choques: IT-343 (`catalogo-api.md`).

### H-29 (DEC-219 H-29 A)

**Estado en `main`:** no está. `ter.tercero.editar` se siembra solo en Administrador, Gerente, Supervisor y Administrativo
(`DeclaracionTerceros.cs`); `permisos.md` marca «L» para vendedor, comprador y asesor.

**P-05** (compleja, permisos, M). Primero, precisar en SPEC-TER-001 los campos (la decisión dice solo contactos y
direcciones) y cómo se declara el límite; después programar. Prever que las copias de rol ya hechas no reciben permisos
nuevos solas. Reserva: `B/Modulos/Terceros/`, sus pruebas, `CuentasDeTerceros.cs`, `A/ter-cat/permisos.ts`,
`A/terceros/{tercero-ficha,ficha-contactos,ficha-direcciones}.ts` y spec, SPEC-TER-001, `permisos.md`,
`catalogo-api.md`. Choques: P-04 (mismos archivos: en serie), IT-343.

### H-31 (DEC-219 H-31 B)

**Estado en `main`:** no está; en `A/ventas/` y `N/ventas/` no se halló límite de 8 dígitos en «Cantidad».

**P-06** (pantalla del mostrador; ante la duda compleja, S). Un entero de 8 dígitos o más no se acepta como cantidad: avisa
y deja el texto seleccionado. Reserva: `A/ventas/{venta-mostrador,carrito}.ts` y spec, `N/ventas/` (mensaje),
SPEC-VEN-001 §6.1. Choques: ninguno con lo que está en vuelo.

### H-32 (DEC-219 H-32 B)

**Estado en `main`:** no está. El precio se valida con `Math.Round(p, 2) != p`
(`Catalogo.Aplicacion/Importaciones.cs`, cerca de la línea 560), así que `1.250` pasa como 1.25.

**P-07** (compleja, precios, S). Más de dos cifras tras el punto en columnas de precio es error de fila, aunque sean
ceros; el costo (cuatro decimales) no cambia. Reserva: `Importaciones.cs`, pruebas de Catálogo, SPEC-CAT-001.
Choques: **IT-343** (`Importaciones.cs`): después.

### H-37 (DEC-219 H-37 A; antes del consumo del taller)

**Estado en `main`:** no está. `M/inv/` llega a `0004` sin columna de reserva en el movimiento y el LEEME de inventarios
lo anota como limitación.

**P-16** (compleja, inventario, M). Columna y migración; repetir con otra reserva se distingue. Reserva:
`B/Modulos/Inventarios/`, sus pruebas, `CuentasDeInventarios.cs`, `M/inv/000x` (número al integrar), SPEC-INV-001,
`D/05-data-model/diccionario-datos.md`. Choques: P-02 (mismo módulo). Ningún flujo de E1 lo usa: no bloquea la demo.

### Programación pendiente de DEC-224

| Decisión | Estado en `main` | Qué sigue |
|---|---|---|
| H-03 B (segundo abono) | No está; IT-359 en rama, en revisión | Integrar IT-359 |
| H-19 A (recepción corregida a cero y último costo) | No está: `ProductosProveedor.cs` toma el último registro de `com_costo_historial` por fecha, sin mirar la cantidad vigente | **P-08** (compleja, costos, S). `B/Modulos/Compras/`, sus pruebas, SPEC-COM-001. Revisar también `CostosHistorial.cs`. Sin choques |
| H-23 A (saldos iniciales con FIN apagado) | No está: los `GET /saldos-iniciales*` de `RutasDeSaldosIniciales.cs` no llevan `.LecturaHistorica()` | **P-09** (permisos, S). Esa ruta, `LecturaHistoricaFinanzasPruebas.cs` (hoy afirma siete rutas), SPEC-FIN-001. Choque: IT-359 (SPEC-FIN-001) |
| H-05 provisional (tolerancia cero y retiros con autorización) | La tolerancia sin valor ya pide autorización; **los retiros no**: `Caja.Aplicacion/Movimientos.cs` no pide ninguna y SPEC-POS-001 deja N7 abierto | **P-10a** (compleja, dinero, M). Precisar N7 en SPEC-POS-001 (acción y quién autoriza) y programar. `B/Modulos/Caja/`, pruebas, `A/ventas/turno*`, `permisos.md`. Conviene que el coordinador confirme el alcance antes de lanzar |
| H-06 provisional (comprobante configurable marcado como documento de prueba) | No se halló la marca en `A/ventas/comprobante.ts` (búsqueda por texto) | **P-10b** (S). Confirmar contra SPEC-POS-001 qué es configurable; `A/ventas/comprobante*.ts` y spec |
| H-26 provisional (devolución dentro de dos semanas, sin excepciones) | El plazo es el parámetro `ven.devolucion_dias`; vacío no revisa y avisa | Sin programar: capturar el valor en la instalación de prueba y no conceder `ven.devolucion.autorizar_fuera_de_plazo`. Que «sin excepciones» deba impedirlo el sistema lo confirma el coordinador |
| H-20 A, H-21 A, H-24 A | Sin anotar en especificaciones (no se halló «DEC-224» en `D/08-specifications/`) | Documentos (§5) |
| H-22 A | Es inventario de pantallas, sin programar | Documento |
| H-25, H-18 provisionales | Nota de crédito y taller: sin cambio en E1 | Nada que programar |
| H-08 a H-16 | Taller (E2) | Fuera de este cierre |

## 4. Rendimiento y controles

### Rendimiento C1 a C5 (`docs/hallazgos/2026-12-05-consultas-pos.md`)

Los cinco siguen en `main` (comprobado por lectura del código citado). Los hallazgos son por lectura: cada ficha mide
antes y después con volumen y `EXPLAIN`.

| Ficha | Hallazgo y evidencia de hoy | Reserva | Choques |
|---|---|---|---|
| **P-12** (C1, alto, M) | `ORDER BY c.nombre, c.id` en `Conceptos.cs` sin índice; `M/cat/` solo `0001` y `0002`. Incluir el filtro de texto de existencias, que sigue en `BuscarIdsAsync` (`Inventarios.Aplicacion/Consultas.cs:80`; IT-334 cambió la búsqueda de mostrador) | `Conceptos.cs`, `M/cat/000x`, pruebas de volumen de Catálogo; `Inventarios.Aplicacion/Consultas.cs` si cambia el contrato | IT-343 (módulo CAT); P-02 (INV) |
| **P-12b** (C2, M) | `CalcularPrecios.cs` pide copia y mínimo producto por producto | `Catalogo.Contratos/Contratos.cs`, `ListasYPrecios.cs`, `Ventas.Aplicacion/CalcularPrecios.cs`, pruebas, arquitectura | **IT-343** (`ListasYPrecios.cs`); P-12 |
| **P-13** (C3, S) | `ConsultaDeNumeros.cs:111` conserva `IN (…) OR … IN (…)` | `Automotriz.Aplicacion/ConsultaDeNumeros.cs`, pruebas de Automotriz | Ninguno |
| **P-14** (C4, M) | `Turnos.cs:146` llama `ComoDtoAsync` por renglón | `Caja.Aplicacion/{Turnos,AccesoATurnos}.cs`, contrato de VEN, `M/ven/000x`, pruebas | P-10a (Caja) |
| **P-15** (C5, M) | `Finanzas.Aplicacion/Consultas.cs` conserva `DATE_ADD(vence, …) < @hoy` y los órdenes sin índice | `Consultas.cs` y `Abonos.cs` de FIN, `M/fin/0007`, pruebas | P-09 (FIN, en serie) |

C6 (clientes por texto, bajo) cambia la semántica de búsqueda: requiere revisar la especificación; no se propone ficha.

### Pruebas frágiles (`docs/hallazgos/2026-12-05-pruebas-fragiles.md`)

| Ficha | Estado hoy | Reserva |
|---|---|---|
| **P-11** (F-1 y F-2, S) | `VolumenDeCrmPruebas.cs` sigue sembrando con `UTC_DATE()` y mide una sola muestra. La corrida de volumen 47555917736 pasó, pero F-1 puede aprobar en falso | Esa prueba |
| **P-23** (F-3 a F-5, S) | `app.spec.ts` espera 50 ms; `VersionesPruebas.cs` espera 300 ms; `indicadores.spec.ts` calcula el mes con el reloj real | `A/app.spec.ts`, `A/app.superposiciones.spec.ts`, `B/Pruebas/Integracion/Automotriz/VersionesPruebas.cs`, `A/crm/indicadores.spec.ts` |

### Controles de §6.2 de `plan-terminacion.md` (aprobados en DEC-222, D-3)

Revisado en `main`: `docs/herramientas/antes-de-revisar.sh` solo compara reservas; no se halló componente común de diálogo
en vuelo ni fixture común de aislamiento. Hay piezas parciales: `N/comun/{decimal,importe}.ts` (lectura de números) y
`N/administracion/administracion.errores.spec.ts` (textos de una lista de códigos).

| Ficha | Familia | Entregable | Reserva | Choques |
|---|---|---|---|---|
| **P-17** (simple, S) | Reloj real, analizadores solo de la CI, LEEME fuera de reserva | Búsquedas en el guion previo (`DateTime.Now`, `UTC_DATE()` y reloj real en pruebas; `JsonDocument.Parse`) | `docs/herramientas/antes-de-revisar.sh` | Ninguno |
| **P-18** (S) | Diálogo cerrado en vuelo, lista sin releer | Componente o función común y regla en la skill de pantallas; sin migrar lo ya corregido | `refaccionarias-platform/src/frontend/bibliotecas/ui/superposicion/` | Ninguno |
| **P-19** (S) | Mensajes de error faltantes | Prueba que enumera los códigos del contrato y exige texto | prueba nueva en `N/`; los `*.mensajes.ts` que falten | PR 210 (`finanzas` e `inventarios.mensajes.ts`) |
| **P-20** (S) | Duplicado tras respuesta perdida | Ayuda común «repetir con la misma clave» y regla para fichas | archivo nuevo en `B/Pruebas/Integracion/Base/` | Ninguno |
| **P-21** (S) | Aislamiento entre empresa y sucursal | Fixture común «otra sucursal no ve» | archivo nuevo en `B/Pruebas/Integracion/Base/` | P-20 (misma carpeta, archivos distintos) |
| **P-22** (S) | Decimales y formatos | Búsqueda que prohíbe leer números fuera de `leerDecimal` y `leerImporte`; pruebas de coma, punto y miles | `antes-de-revisar.sh`, `N/comun/{decimal,importe}.spec.ts` | P-17 (mismo guion: en serie) |

Teclado por pantalla, prueba de carrera, `EXPLAIN` en volumen y pruebas por tiempos se aplican por ficha, no como
iteración propia. La skill `pantalla-frontend` está fuera del código del producto: la cambia el coordinador.

## 5. Documentos pendientes

### `catalogo-api.md` (P-24, documento, S; choca con IT-343, P-02, P-04 y P-05: la tiene uno a la vez)

| Texto | Estado en `main` | Origen |
|---|---|---|
| `movimientosDurante` y 422 `inv.conteo.recaptura_requerida` junto a `/inv/conteos` | Falta; texto listo en la ficha IT-356 | IT-356 |
| `GET /core/usuarios/{id}/accesos` y alcance de `/core/bitacora` | Falta; texto listo en la ficha IT-357 (en su rama) | IT-357, al integrarse PR 211 |
| Idempotencia: mismo identificador y contenido devuelve lo guardado; distinto se rechaza | La nota bajo el contrato de venta dice «409 con el registro existente, sea cual sea la clave»; revisar también la fila `Idempotency-Key` de convenciones | DEC-219 H-34 A |

### Otros

| Documento | Cambio | Origen |
|---|---|---|
| SPEC-AUT-001 | Filas nuevas de un paquete visibles antes de activarlo (E1) | H-33 A |
| SPEC-INV-001 | Consultar almacenes pide `inv.existencia.consultar` | H-35 A |
| SPEC-VEN-001 | Redacción de `rep.ventas.consultar_propias` | H-36 A |
| Solicitudes de cambio | Cierre remoto de sesiones y por turno fuera de E1; baja rotación a V1 | H-30 B, H-42 A |
| SPEC-INV-002, SPEC-VEN-002, cobertura E1 | Reporte «por agotarse» basta; PDF de cotización basta; cambio en dos pasos | H-41 A, H-43 A, H-44 A |
| SPEC-COM-001; solicitud de cambio de FR-VEN-006; alta de «público en general» | Anotar lo decidido | H-20 A, H-21 A, H-24 A |
| SPEC-VEN-002 §5.1, SPEC-TAL-001 (K12), SPEC-TER-001 §5.1, SPEC-AUT-001 §5.1, `ter_importacion` en el modelo | Precisiones listadas en `plan-terminacion.md` §4.1 #20 y `relevo-refac.md` §7; no se cotejaron una por una aquí | plan |

### Para decidir (no los decide quien programa)

- IT-357: `core.bitacora.consultar` exige alcance de empresa, así que el filtro por sucursal de DEC-220 no cambia nada
  con asignaciones reales; y DEC-220 no fija el permiso de costo en registros sin sucursal.
- H-47 C (precio convenido con o sin impuesto) está decidido; se programa antes del taller, fuera de E1.
- IT-356: hay que avisar a quien instale que cancele y repita los conteos cerrados con la regla anterior.

## 6. Verificación final (después de todo lo anterior)

| Punto | Estado al corte |
|---|---|
| `recorridos` en verde | Última corrida vista 47524103733 (`9fbbbbc8`): falló en «tienda» y «todos» |
| `volumen` en verde sobre la rama principal final | 47555917736 pasó a pedido en la rama de la tanda H (`adce13d0`); repetir al final |
| Paquete nuevo desde la rama principal y guías | `guia-prueba-pos.md` apunta a `b72ef2e7`. La corrida 47566452486 (`70f91307`) seguía en curso |
| Actualización real desde un paquete anterior, Linux y Windows, con datos y falla forzada | Sin verificar |
| Matriz: IT-357 en adelante | Puesta al día hasta IT-356 |
| Demo de 10 minutos | `docs/cierre-e1/guion-demo-e1.md`, sin recorrer en pantalla |
| Observaciones de revisión sin atender y hallazgos medios y bajos (`plan-terminacion.md` §4.1 #13 y #15) | No se re-verificaron uno por uno: no tienen ficha aquí |
| Acta de E1 | Por escribir al cierre |

## Pendiente de decisión de negocio (IT-381)

El filtro de texto de existencias (`BuscarIdsAsync`, `LIKE '%…%'`) no usa índice y ninguna reescritura probada lo mejora de forma medible (unos 40 ms con 30,000 conceptos; 150 ms con 50,000). Una mejora de fondo exige búsqueda por prefijo o FULLTEXT, que cambia el comportamiento de la búsqueda: decide el negocio. Medición en `docs/iteraciones/IT-381.md`.
