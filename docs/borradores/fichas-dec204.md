# Fichas en borrador para lo aceptado en DEC-204

| | |
|---|---|
| Estado | **Borrador.** No asigna número, programador ni reserva, y no autoriza a programar (DEC-032). Cuando se lance, cada ficha pasa a `docs/iteraciones/IT-nnn.md` con la plantilla completa |
| Fecha | 2026-12-04 (IT-181) |
| Base | DEC-203, DEC-204, DEC-206; `docs/hoja-de-decisiones-2026-12-04.md`; SC-021 a SC-023; SPEC-FIS-001, SPEC-CORE-002, SPEC-TER-001, SPEC-CRM-001, SPEC-INS-001, SPEC-FIN-001 §14; `07-backlog/definition-of-ready.md` |
| Código revisado | rama `iter/IT-181-doc-fichas-cola` sobre `d3605802`. Rutas relativas a `refaccionarias-platform/`. No se compiló ni se corrió ninguna prueba |

Abreviaturas: `BE` = `src/backend`; `FE` = `src/frontend`; `MOD` = `BE/Modulos`; `INT` = `BE/Pruebas/Integracion`; `APP` = `FE/aplicacion/src/app`. «(nuevo)» = no existe hoy; el nombre es propuesta.

## 0. Resumen

| Ficha | Qué es | ¿Cumple Definition of Ready hoy? | Falta | Clase | Tamaño |
|---|---|---|---|---|---|
| A (D-06) | Factura a quien la pide en venta a público en general | **Casi.** La regla ya está en la especificación aprobada (F15, §6.1 puntos 5 y 6) | Caso de prueba propio (condición 6) y tres precisiones (A.2). Se cierran en la ficha | Compleja (fiscal) | Servidor S, pantalla S-M |
| B (D-20) | Parámetros de nivel organización | **No** | Responder la pregunta del choque con DEC-080 y DEC-099 y aprobar la enmienda de SPEC-CORE-002 | Compleja (seguridad) | S |
| C1 (D-12) | Sección de un módulo apagado en la ficha del tercero | **No** | Aprobar la enmienda | Compleja (autorización) | S |
| C2 (D-12) | Lecturas históricas en el canal | **No** | Lo de C1 y aprobar la lista de rutas de lectura | Compleja (seguridad, contrato) | M-L (SC-022 dice S para todo D-12; no cuenta el marcado de rutas) |
| D (D-23) | Instalar sobre una base con datos | **No** | Aprobar SPEC-INS-001 §5.1, cerrar D.2 e integrar PR 111 | Compleja (datos reales) | M |
| E (previa de §14) | `clave_externa` y `ITerceros.BuscarPorClavesExternasAsync` | **No** | Aprobar SPEC-TER-001 §14; para FIN, además SPEC-FIN-001 §14 con P-SI-7 y P-SI-9. T-SI-1 a 5 sí se pueden resolver hoy | Compleja (migración, contrato) | S |

**Solo A se puede programar sin una nueva aprobación del dueño del producto.** Las demás esperan una respuesta (texto en §8).

D-13 no está aquí: su especificación la redacta IT-180.

Iteraciones abiertas que reservan algo cercano (`docs/estado.md` y sus ramas): IT-167 e IT-174 (`MOD/Inventarios`, `catalogo-api.md`, SPEC-INV-002, pantallas de inventarios), IT-168 / PR 111 (`instalador/`, `.github/workflows/instalador.yml`), IT-171 / PR 112 (`DeclaracionVentas.cs`, `entorno.ts`, `permisos.md`), IT-173 (`HistorialDeDocumentos.cs`, `database/migrations/ven/`, sus pruebas), IT-180 (SPEC-VEN-002, SPEC-AUT-001). **`catalogo-api.md` está ocupado:** ninguna ficha de aquí lo reserva; se actualiza al cierre.

---

## Ficha A — D-06: facturar a quien la pide en venta a «público en general»

### A.1 Entrada y alcance

- Especificación: SPEC-FIS-001, aprobada para construir sin PAC (DEC-167). F15; `receptorTerceroId` en `revisar`, `POST /comprobantes` y `sustituir` (§6.1, rutas).
- Reglas: BR-FIS-001, BR-FIS-002, BR-FIS-003, BR-TER-005. Historias: EP-FIS-01 (la ficha fija la historia).
- DoR fiscal («PAC elegido; validado por el contador»): PAC elegido (DEC-189); CO-5 sin respuesta. Se construye contra el simulador (DEC-167) y `fis` sigue apagada.
- **Sí:** si el cliente de la venta es el público en general, se admite otro tercero como receptor, con sus datos fiscales y su `versionReceptor`; el comprobante guarda ese `receptor_tercero_id`; pantalla para elegirlo y capturar sus datos.
- **No:** venta a un cliente nominal (sigue 422 `fis.receptor.no_es_el_cliente`); extranjeros; venta ya incluida en la global (F7); encender `fis`.

### A.2 Hallazgos en el código y precisiones por cerrar en la ficha

- El rechazo está en dos lugares: `SolicitarComprobante.cs` y `RevisarComprobante.cs` (`pedido != doc.Cliente.Id`). Ambos leen `fis_receptor` y guardan o devuelven `doc.Cliente.Id`.
- **No hace falta contrato nuevo con TER:** `ITerceros.ObtenerAsync` ya devuelve `EsPublicoGeneral`. No usar `PublicoEnGeneralAsync` en `revisar`: crea el registro si falta y `revisar` no guarda nada.
- La nota de crédito copia el receptor de la factura (`EmisionDeNotasDeCredito.cs`): no se prevé cambio; se prueba.
- El historial «Facturas» filtra por `receptor_tercero_id`: la factura aparecerá en la ficha de quien la pidió.

| # | Precisión | Recomendación |
|---|---|---|
| A-P1 | `sustituir` sin `receptorTerceroId` sobre una factura emitida a un tercero distinto: hoy tomaría el cliente de la venta (el público) | Conservar el receptor del original |
| A-P2 | ¿Qué tercero puede pedirla (rol cliente, activo)? La especificación no lo dice | No crear regla nueva: de la empresa, distinto del público en general y con datos fiscales válidos; de otra empresa, 404 |
| A-P3 | `Receptores.cs` no parece impedir guardar datos fiscales (RFC no genérico) en el propio público en general (no hay referencia a esa marca) | Confirmar con prueba; si pasa, anotarlo como hallazgo y preguntar. No ampliar alcance |

A-P2 toca lo fiscal: no se adopta por omisión (DEC-076 B). Si el coordinador la ve como regla nueva, va a Ortega; la recomendación no agrega ninguna.

### A.3 Tareas, archivos a reservar, migraciones

| # | Tarea | Crear | Modificar |
|---|---|---|---|
| A1 | Servidor: reconocer al público en general en revisar, solicitar y sustituir | `INT/Fiscal/FacturarAQuienLaPidePruebas.cs` (nuevo) | `MOD/Fiscal/Fiscal.Aplicacion/Comprobantes/SolicitarComprobante.cs`, `RevisarComprobante.cs`, `SustituirComprobante.cs`; `MOD/Fiscal/Fiscal.Aplicacion/ErroresFiscales.cs` (solo si cambia el mensaje); `MOD/Fiscal/LEEME.md` |
| A2 | Pantalla: elegir receptor en «Facturar» y en «Corregir y sustituir» | `APP/fiscal/elegir-receptor.ts` y su spec (nuevos) | `FE/bibliotecas/nucleo/fiscal/fiscal.tipos.ts`, `fiscal.mensajes.ts`; `APP/fiscal/facturar-dialogo.ts`, `facturar.spec.ts`, `cancelar-sustituir.ts`, `cancelar-sustituir.spec.ts`, `LEEME.md` |

- Migraciones: **ninguna**. Rutas y permisos nuevos: ninguno (`CuentasDeFiscal.cs` no cambia).
- La búsqueda de terceros se consume de `nucleo/terceros` sin modificarlo.
- Contrato primero (L5): congelar antes de A2 los campos `receptorTerceroId` y `versionReceptor`.
- Documentos al cierre (coordinador): `09-testing/casos-prueba.md` (caso nuevo; el número lo asigna quien lo edite) y matriz.

### A.4 Pruebas y mutaciones

Integración (filtrada a `Fiscal`): venta al público con receptor elegido → `revisar` sin impedimentos y comprobante con RFC y `receptor_tercero_id` del elegido; sin `receptorTerceroId` → como hoy; venta nominal con otro receptor → 422; receptor de otra empresa → 404; receptor sin datos fiscales y versión vieja → su error; repetir con otro receptor → `ya amparado`; sustituir con y sin receptor; devolución → egreso al mismo receptor; la venta ya facturada no entra a la global. Pantalla: Vitest y teclado.

**Mutaciones que deben morir:** admitir receptor distinto en venta nominal; guardar `doc.Cliente.Id` en lugar del elegido; leer los datos fiscales del cliente de la venta; omitir la comparación de `versionReceptor`; sustituir y perder el receptor del original.

---

## Ficha B — D-20: parámetros de nivel organización

### B.1 El choque (pregunta para Ortega)

- D-20 (DEC-204): cambiar o quitar un valor de nivel `organizacion` exige alcance de organización.
- DEC-080: un rol de empresa solo se asigna dentro de su empresa. DEC-099: no hay rol de origen con alcance de organización. En código, `AsignarRol` (`CasosDeUsoDeUsuario.cs`, `AlcanceDeLaEmpresaAsync`) rechaza ese alcance y `PrimeraConfiguracion` asigna alcance de empresa.
- Con la regla tal cual, **nadie puede cambiar esos valores por la API**.
- Hoy solo dos parámetros admiten el nivel: `core.autorizacion.vigencia_minutos` y `core.archivo.tamano_maximo_mb` (`core/0005`). Hay una empresa y su valor propio o de sucursal prevalece sobre el de organización.

| Opción | Qué implica |
|---|---|
| 1 (recomendada) | La API exige alcance de organización, como dice D-20. No se crea rol ni se cambia DEC-080 o DEC-099. En la práctica el nivel queda cerrado en pantalla; los valores ya guardados siguen rigiendo; la empresa y la sucursal configuran su propio valor. Se revisa con el portal central |
| 2 | Lo de 1 más un comando del servidor para fijar el valor de organización (lo corre quien administra el equipo, queda en bitácora). Más una tarea S en `Anfitrion.Sucursal/Comandos/ComandosDelServidor.cs` |
| 3 | Rol o comando que concede alcance de organización a un usuario. Exige reabrir DEC-080 y DEC-099 y diseñar quién administra varias empresas |

**Pregunta:** ¿se acepta la opción 1 (nadie cambia el nivel organización desde la aplicación mientras no exista quién tenga ese alcance)? **Recomendación: sí.** El comando de la opción 2 se pide solo si aparece la necesidad.

### B.2 Ficha

- Especificación: SPEC-CORE-002, aprobada (DEC-060); su enmienda de D-20 **sin aprobar**. FR-CORE-011, US-CORE-007, BR-CORE-013, CP-CORE-60.
- DoR: fallan las condiciones 5 y 8.
- **Sí:** `PUT /core/parametros/{codigo}` con `nivel: "organizacion"`, también con `valor: null`, exige `core.parametro.editar` con alcance de organización. **No:** roles, semillas, migraciones.
- Hoy `IPermisos` no dice con qué alcance se concedió: en `Parametros.cs` hay que consultar las asignaciones evaluables del usuario (`EvaluablesDelUsuarioAsync`, ya existe) y filtrar alcance de organización.

| # | Tarea | Crear | Modificar |
|---|---|---|---|
| B1 | Regla en servidor | `INT/Transversales/ParametrosDeOrganizacionPruebas.cs` (nuevo) | `MOD/Core/Core.Aplicacion/Transversales/Parametros.cs`; `MOD/Core/Core.Dominio/ErroresTransversales.cs` (si hay código propio; si no, `core.permiso.denegado`); `INT/Transversales/ParametrosYCatalogosPruebas.cs` (hoy fija el nivel organización con un usuario de empresa); `MOD/Core/LEEME.md` |
| B2 | Pantalla: no ofrecer el nivel o explicar el rechazo | — | `APP/administracion/parametros/parametro-edicion.ts`, `parametros.ts`, `parametros.spec.ts` |

- Migraciones: ninguna. Tamaño: S.
- Pruebas: alcance de empresa → 403 al poner, cambiar y quitar, sin cambio ni bitácora; una asignación de alcance de organización sembrada por la prueba → 200; empresa y sucursal sin cambio; el valor de organización existente sigue resolviendo.
- **Mutaciones:** quitar la comprobación; saltarla con `valor: null`; aceptar alcance de empresa; mirar el permiso sin el código `core.parametro.editar`.
- Documentos: SPEC-CORE-002 (cerrar «Por resolver»), `permisos.md` (ocupado por PR 112), CP-CORE-60, registro de decisiones.

---

## Ficha C — D-12: historial con el módulo apagado

- Especificación: composición corregida en SPEC-TER-001 (IT-176); SPEC-CRM-001 §10, §11 y T4; enmienda de SPEC-CORE-002 **sin aprobar** (SC-022: las enmiendas se aprueban antes de programar). BR-CORE-008, FR-TER-009, US-TER-004, CP-TER-52.
- DoR: fallan la 8 y, para C2, la 9 (no hay lista de rutas).
- Se divide: C1 cumple CP-TER-52 y es independiente; C2 toca el canal y casi todos los módulos.

### C1 — La sección se entrega en solo lectura

| # | Tarea | Crear | Modificar |
|---|---|---|---|
| C1a | TER compone también las secciones de módulos apagados, con `soloLectura` | `INT/Terceros/HistorialConModuloApagadoPruebas.cs` (nuevo) | `MOD/Terceros/Terceros.Aplicacion/Unidades.cs` (`SeccionDeHistorial` y `ConsultarHistorialDeTercero`); `MOD/Terceros/LEEME.md`; `INT/Terceros/TercerosPruebas.cs` si cambia la forma comprobada |
| C1b | La ficha lo dice | — | `FE/bibliotecas/nucleo/terceros/terceros.tipos.ts`; `APP/terceros/ficha-historial.ts`, `tercero-ficha.spec.ts`, `LEEME.md` |

- Migraciones: ninguna. `IModulosHabilitados` deja de usarse para omitir; el permiso se sigue exigiendo. Un módulo no instalado no aporta sección.
- Precisión por confirmar en el plan (SPEC-TER-001): `soloLectura` por sección; sección apagada sin elementos con `total: 0`.
- `Terceros.Contratos/Contratos.cs`: solo cambiaría un comentario; se deja fuera de la reserva para no chocar con E.
- No reservar `INT/Ventas/HistorialDeDocumentosPruebas.cs` (IT-173).
- Revisar en la ficha las pruebas que lean secciones (`INT/Crm/SeguimientoPruebas.cs`, `INT/Ventas/FlujoComercialDeExtremoAExtremoPruebas.cs`).
- **Mutaciones:** volver a omitir la sección apagada; entregarla sin permiso; `soloLectura` siempre falso; traer elementos de otra empresa o sucursal.

### C2 — El canal permite las lecturas históricas

- Hoy `Anfitrion.Sucursal/Canal/CanalDePeticionesMiddleware.cs` (paso 5) niega todo. Hay del orden de 170 `MapGet` en las rutas de los módulos.
- **Propuesta (cerrado por omisión):** una marca explícita por ruta; no «todo GET pasa», que abriría vistas previas, plantillas, búsquedas operativas y preparación.
- **Lista por aprobar** (propuesta inicial): listas y detalles de documentos ya registrados de VEN, POS, INV, COM, FIN, FIS (incluidas sus descargas) y CRM. Quedan negadas: escrituras, AUT, plantillas, preparación y configuración, y reportes (REP ya responde 403 propio por módulo apagado; confirmar). La ficha enumera ruta por ruta.

| Crear | Modificar |
|---|---|
| `INT/Core/LecturaHistoricaPruebas.cs` (nuevo) | `BE/Compartido/Modulos/AccesoPorRuta.cs`; `BE/Anfitrion.Sucursal/Canal/CanalDePeticionesMiddleware.cs`; los `Rutas*.cs` de `Ventas.Api`, `Caja.Api`, `Inventarios.Api`, `Compras.Api`, `Finanzas.Api`, `Fiscal.Api`, `Crm.Api`; `INT/Transversales/ModulosApagados.cs`, `ModulosPruebas.cs`, `PlataformaSinExtensionesPruebas.cs`; `INT/Core/CanalDePeticionesPruebas.cs`, `ModuloDeCanalPrueba.cs`; `INT/Fiscal/AislamientoPruebas.cs` |

- Revisar además: `INT/Crm/TareasPruebas.cs` e `INT/Reportes/*` (esperan `core.modulo.deshabilitado`). Las pantallas (menú y acciones de escribir) son una tercera parte que se define al aprobar la lista.
- Mejor partir C2 en canal con un módulo y luego el resto.
- Migraciones: ninguna. Pruebas: por cada módulo, lectura marcada 200 con permiso y 403 sin él; escrituras y lecturas no marcadas 403; aislamiento.
- **Mutaciones:** dejar pasar cualquier método; dejar pasar todo GET; saltar el permiso o el tipo de PC en la lectura histórica; marcar una escritura (una prueba de arquitectura o de rutas debe rechazarla).

---

## Ficha D — D-23: instalar sobre una base con datos

### D.1 Entrada

- SPEC-INS-001, aprobada (DEC-111); **§5.1 se aprueba antes de programar**. SPEC-INS-001 no está numerada con US: la ficha cita §5.1 y §7.
- DoR: fallan la 5, la 8 y la 9. Mientras, con un cliente se usa el MySQL del instalador.

### D.2 Por cerrar en el plan (propuestas)

| # | Hallazgo | Propuesta |
|---|---|---|
| D-P1 | `preparar_base` / `Preparar-Base` crean base, cuentas y privilegios antes de mirar el contenido, y regresan sin más si la cuenta de migrar ya conecta | Clasificar **antes** de crear nada, con la cuenta administradora (o la de migrar si ya existe): «se niega sin cambiar nada» incluye cuentas y privilegios |
| D-P2 | Reconocer cada caso | Vacía: como `base_vacia`. Otra aplicación: tiene objetos y no el historial de migraciones y `core_sucursal` de la plataforma. Misma sucursal: `core_sucursal` contiene el código dado; si no, otra sucursal |
| D-P3 | No se puede determinar (sin permisos, error) | Negarse sin cambiar nada |
| D-P4 | El código de sucursal no es único entre empresas distintas | **Pregunta:** ¿exigir también el mismo identificador fiscal para tratarla como «la misma»? Recomendación: sí; es más estricto que §5.1 y se escribe en la enmienda |
| D-P5 | Repetir una instalación limpia que falló a medias ya encuentra datos propios (el LEEME promete que es repetible) y reinstalar tras desinstalar conserva la base | Definir «instalación nueva» por la ausencia de la configuración guardada de esta carpeta; con ella, no pide confirmación. Confirmarlo con pruebas de ambos casos |
| D-P6 | Nombres de la confirmación (PD7) | `--confirmo-base-con-datos` y `-ConfirmoBaseConDatos`; no salta las negativas |

### D.3 Tareas y archivos

| # | Tarea | Modificar |
|---|---|---|
| D1 | Linux | `instalador/linux/instalar.sh`, `linux/lib/comun.sh`; `instalador/pruebas/probar-existente-linux.sh`, `probar-linux.sh` |
| D2 | Windows | `instalador/windows/instalar.ps1`, `windows/lib/comun.ps1`; `instalador/pruebas/probar-windows.ps1` |
| D3 | Comunes | `instalador/LEEME.md`; `.github/workflows/instalador.yml` (si hace falta un paso); SPEC-INS-001 §5.1 y §7 |

- `restaurar.sh` y `restaurar.ps1` ya exigen base vacía: no cambian; la regresión se corre.
- Sin migraciones ni cambio de servidor. Un solo programador para Linux y Windows. Tamaño: M.
- Pruebas: los cuatro casos de §5.1 en ambos sistemas; en las negativas, volcado de la base y lista de cuentas idénticos antes y después; reinstalación, actualización y restauración sin cambio. Windows exige el PR marcado listo (DEC-109).
- **Mutaciones:** tratar «otra aplicación» como vacía; aceptar la confirmación en las negativas; seguir sin confirmación con la misma sucursal; seguir cuando la comprobación falla; crear las cuentas antes de clasificar.

---

## Ficha E — Previa de la enmienda SPEC-FIN-001 §14: claves externas de TER

### E.1 Estado

- §14.4 pide `ITerceros.BuscarPorClavesExternasAsync(empresaId, claves)` y dice que depende de `clave_externa`, que **no existe** (solo `ter/0001`) y la define SPEC-TER-001 §14.5, **Propuesta, pendiente de aprobación**. §14.9 exige además §14 aprobada.
- DoR: no (condiciones 3, 8 y 14).
- **Hoy sí se puede, sin código:** el coordinador resuelve T-SI-1 a T-SI-5 con las recomendaciones de §14.10 (columna de origen y tabla de partidas; versión 2 del evento; copiar el lector CSV; REP suma y expone el origen; una carga por empresa) y lo registra. Eso no aprueba §14. T-SI-2 cambia un evento publicado: queda en el registro de decisiones.
- Orden: SPEC-TER-001 §14 aprobada → E → importación de terceros (resto de §14 de TER) → FIN-SI-1 y FIN-SI-2. FIN-SI además necesita SPEC-FIN-001 §14, P-SI-9 y, para la reversa, P-SI-7.
- Alternativa: no separar E y hacerla como primer paso de la importación, con el mismo programador. Separarla solo conviene si se quiere congelar el contrato para adelantar FIN-SI-1.

### E.2 Ficha

| # | Tarea | Crear | Modificar |
|---|---|---|---|
| E1 | Columna, unicidad por empresa y consulta en lote | `database/migrations/ter/0002_clave_externa.sql` (nuevo); `INT/Terceros/ClavesExternasPruebas.cs` (nuevo) | `MOD/Terceros/Terceros.Contratos/Contratos.cs`; `MOD/Terceros/Terceros.Aplicacion/Terceros.cs` (`TercerosEnProceso`, único que implementa `ITerceros`); `BE/Pruebas/Arquitectura/Cuentas/CuentasDeTerceros.cs`; `MOD/Terceros/LEEME.md` |

- La columna: opcional, sin distinguir mayúsculas, hasta 50, única por empresa. Exponer `claveExterna` en el objeto Tercero y en sus eventos queda para la importación (§14.2), salvo que la ficha la incluya y entonces suma `FotoDeRegistro.cs` y sus pruebas.
- El resultado de §14.4 usa `TerceroResumen`, que ya trae rol, estado y público en general: sin tipo nuevo.
- Pruebas: lote vacío, repetidos, mayúsculas, más de 500 claves, inexistentes ausentes, otra empresa ausente; unicidad en la base; migración repetible. Tamaño: S.
- **Mutaciones:** quitar el filtro por empresa; comparar distinguiendo mayúsculas; quitar la unicidad; cortar en el primer lote.
- Documentos: `05-data-model/catalogo-tablas.md` (IT-173 lo tiene modificado sin integrar) y diccionario.

---

## 6. Choques

| | A | B | C1 | C2 | D | E |
|---|---|---|---|---|---|---|
| A | — | no | no | **sí** (`MOD/Fiscal`, `INT/Fiscal`) | no | no |
| B | no | — | no | sin archivos comunes; ambas tocan pruebas de plataforma: no juntas si se amplía | no | no |
| C1 | no | no | — | menor | no | **sí** (módulo TER y sus pantallas no; la reserva de servidor es por módulo) |
| C2 | **sí** | cuidado | menor | — | no | no |
| D | no | no | no | no | — | no |
| E | no | no | **sí** | no | no | — |

Con lo abierto: A, B, C1 y E no comparten archivos de código con IT-167, 168, 171, 173, 174 ni 180. C2 choca con IT-167 e IT-174 (`MOD/Inventarios`) y roza IT-171 e IT-173 (`MOD/Ventas`). D choca con IT-168 / PR 111 (`instalador/pruebas/probar-windows.ps1`). Si IT-180 deriva en código de D-13 en Ventas, C2 vuelve a esperar.

## 7. Orden recomendado en paralelo

POS va primero (DEC-206); esto llena los huecos, dentro de las dos filas de compilación y los cortes de uso.

| Tanda | Condición | En paralelo |
|---|---|---|
| 1 (ya) | Cerrar A-P1 a A-P3 | **A1** (servidor) y, congelado el contrato, **A2** (pantalla). El coordinador resuelve T-SI-1 a 5 (documento) |
| 2 | Aprobación de §8; PR 111 integrado para D | **B**, **C1** y **D** a la vez (CORE, TER e instalador: disjuntos), junto a A si sigue abierta |
| 3 | C1 integrada; SPEC-TER-001 §14 aprobada | **E** y luego la importación de terceros |
| 4 | Lista de rutas aprobada; IT-167, 171, 173, 174 y A integradas | **C2** sola en servidor |
| 5 | Importación integrada y SPEC-FIN-001 §14 aprobada | FIN-SI-1 y FIN-SI-2 |

## 8. Texto para copiar

Aprueba solo lo que nombra. SPEC-TER-001 §14 y SPEC-FIN-001 §14 se piden aparte.

```text
Apruebo la enmienda de SPEC-CORE-002 (D-20 y D-12) con la opción 1 de la ficha B de docs/borradores/fichas-dec204.md: cambiar un parámetro de nivel organización exige alcance de organización, no se crea rol ni se cambia DEC-080 o DEC-099, y mientras tanto ese nivel no se cambia desde la aplicación. Apruebo la composición en solo lectura de la ficha del tercero (ficha C1). Apruebo SPEC-INS-001 §5.1 (D-23) con las propuestas D-P1 a D-P6 de la ficha D, incluido exigir el mismo identificador fiscal y el mismo código para tratar una base como de la misma sucursal. La lista de rutas de lectura de la ficha C2 se me presenta aparte. Regístralo como decisión. No acepto con esto ningún otro punto.
```
