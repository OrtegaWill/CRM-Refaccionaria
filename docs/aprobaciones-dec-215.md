# Aprobado por el coordinador bajo DEC-215

Corte: 2026-12-05 8:00. Ventana: desde el commit de DEC-215 (`5982358d`, 2026-12-04 22:17) hasta las 8:00 del 5, hora en que vence la delegación. Las secciones 1 a 7 cubren la ventana; la sección 8 detalla el tramo de 7:14 a 8:00 y la sección 9 separa lo posterior a las 8:00. Fuentes: `git log`, fichas y revisiones (en `main` y en sus ramas), `docs/estado.md`, `docs/CHECKPOINT.md`, las hojas de decisiones, registro de decisiones y `gh pr list`. No se compiló ni se probó nada.

Alcance de la lectura: se lista lo hecho o integrado durante la delegación. No todo necesitó DEC-215: parte venía aprobada por DEC-207, 209, 212, 213 y 214 o por la delegación de planes (DEC-071, DEC-076). Los PR no llevan anotada una a una la frase «bajo DEC-215», así que no se puede confirmar con qué autoridad se integró cada uno. Revertir esto no es aceptar ni rechazar: la aceptación final sigue pendiente.

## Cómo revertir sin comandos destructivos (regla común)

- Siempre en una rama nueva y con PR (CI en Linux y Windows). Nada de `reset --hard`, push forzado ni borrar ramas.
- Un PR integrado: `git revert -m 1 <merge>`. Un commit de documentos: `git revert <commit>`.
- Revertir del más nuevo al más viejo: hay iteraciones encadenadas y archivos tocados después; esperar conflictos y revisar dependientes. No se comprobó que ningún revert aplique limpio.
- Para volver a meter algo revertido hay que revertir el revert (volver a fusionar la rama no basta).
- Migraciones: no editar ni borrar la ya publicada; si el PR la trae, conservar el archivo al revertir y deshacer el esquema con una migración nueva compensatoria.

## 1. Decisiones registradas y otras decisiones del coordinador

| Qué | Dónde | Cómo revertir |
|---|---|---|
| DEC-216: mercancía dañada (tres lecturas de IT-259 y `danadosDestino` en el detalle de compra) | PR 157 (IT-256, 259, 271, 277, 279) | Decisión nueva en el registro que la sustituya, indicando la lectura; cambio nuevo en Compras. Revertir el PR 157 entero arrastra reportes y último costo |
| DEC-217: el almacén de destino entra en la autorización de recibir de más | `42341b0b`, dentro del PR 157 | Decisión nueva; `git revert 42341b0b` (quita huella, prueba y precisión) y revisar conflictos. Autorizaciones aprobadas sin usar: se vuelven a pedir en cada cambio de huella |
| DEC-218: vigencias capturadas por día | `724c9863`, `a1c4f0d2`; PR 155 (IT-280) y 156 (IT-282) | Decisión nueva; `git revert -m 1` del PR 155. Las reglas guardadas mientras rigió conservan su instante: recapturar |
| SC-026 cerrada, anotada «bajo DEC-215» | `a42795eb` | `git revert a42795eb` |
| IT-267 no se integra tras el segundo ciclo y se corrige N1 (DEC-105) | ficha IT-267; luego PR 152 | `git revert -m 1 3a9f1cf5` si se rechaza el resultado; antes revisar PR 154 y 162, que dependen |

El registro no tiene otra decisión tomada bajo DEC-215 después de DEC-218. Siguiente número libre: DEC-219. La hoja `docs/hoja-decisiones-2026-12-05.md` (H-02) ya pide ratificar o revertir DEC-216 a 218 y SC-026.
| IT-328 ciclo 2 (T3): el saldo a favor en vuelo o sin respuesta se cierra solo tras confirmar que no se sabe si quedó aplicado (6:44) | ficha IT-328 en su rama; PR 186 | No fusionar el PR 186; si ya entró, `git revert -m 1` de su merge o cambio nuevo solo sobre T3 |
| IT-342: el precio convenido sin precio en la lista queda fuera del rechazo por formas mezcladas (tras la revisión que falló a las 7:55; ver sección 8) | H-47 en `docs/hoja-decisiones-2026-12-05-manana.md` (`280ff2bb`) | No integrar la rama; la regla definitiva la decide el dueño en H-47. `git revert 280ff2bb` solo quita el texto de la hoja |

Acta: `docs/aceptacion/OLA-POS-NOCHE-2026-12-05.md` aprueba por trazabilidad, con condiciones (no es aceptación). CI: PR 168 (IT-306) agrega `.github/workflows/recorridos.yml` y `volumen.yml` (corridas programadas); se revierte con `git revert -m 1 cdc67f51`. Lección L65 (máximo dos agentes con integración .NET a la vez).

No confirmado: el checkpoint de las 11:30 p.m. anotó «decidir bajo DEC-215» el marcado de lecturas `/fin/saldos-iniciales*` y `/ter/importaciones*`; las fichas dicen que marcarlas requiere aprobación del dueño y no se halló decisión registrada.

## 2. Precisiones y cambios en el expediente (commits en main)

(*) = escrito antes de DEC-215 (con otra aprobación) e integrado después. Revertir: `git revert <commit>`; si el commit también trae código, se revierte con él. Las secciones «Estado de implementación» (IT-307, IT-314) son descriptivas.

| Commit | Día y hora | Documentos | Asunto |
|---|---|---|---|
| `f385851b` | 04 19:11 (*) | catalogo-api.md | IT-231 FIN-SI-1: pruebas de CA-SI-1 a CA-SI-4 y rutas en el catálogo (SPEC-FIN-001 §14) |
| `438b455f` | 04 19:45 (*) | SPEC-SYN-001, catalogo-api.md | IT-246 N-06 N-07 (SPEC-SYN-001, DEC-212): límite de desafíos por origen, intentos de activación por código y purga |
| `e723944f` | 04 20:32 (*) | catalogo-tablas.md, diccionario-datos.md | IT-246: modelo de datos al día (syn/0009) |
| `f644c169` | 04 20:52 (*) | SPEC-INS-001 | IT-255 (SPEC-INS-001): IN-6 conservar la base antes de volver atrás e IN-8 borrar-todo solo en una instalación, Linux y Windows |
| `ea026bca` | 04 20:53 (*) | SPEC-CORE-002, permisos.md | IT-252 C2-a: pruebas de lectura histórica de VEN y enmiendas de SPEC-CORE-002 y permisos.md (DEC-212) |
| `62ab3e3d` | 04 21:04 (*) | SPEC-FIN-001 | IT-231: SPEC-FIN-001, eventos de saldo a favor uno por cliente |
| `71671261` | 04 21:48 (*) | SPEC-TER-001 | IT-265: caso 19 de importación y medición de IT-173 en SPEC-TER-001 y matriz |
| `739467b5` | 04 21:49 (*) | SPEC-COM-001, catalogo-api.md | IT-259 SPEC-COM-001, catálogo de API y LEEME: precisiones de C-02 y C-04 (DEC-213) |
| `7d2f8812` | 04 21:52 (*) | SPEC-AUT-001, catalogo-tablas.md, diccionario-datos.md | IT-257 C-01 SPEC-AUT-001: enmienda, modelo de datos y resumen del módulo (DEC-213) |
| `136365d2` | 04 21:54 (*) | SPEC-CORE-002 | IT-261: arreglo de la prueba de CAT, LEEME y nota pendiente de SPEC-CORE-002 (D-12, DEC-212) |
| `6e031e7b` | 04 21:55 (*) | SPEC-FIN-001 | IT-263: SPEC-FIN-001 §14 aprobada (DEC-207) y fin.aplicacion.registrada en la reversa de saldos iniciales (§5.1, §14.4) |
| `3b62d3ab` | 04 22:04 (*) | SPEC-INS-001 | IT-270 SPEC-INS-001: con volcado fallido al volver atrás el servicio queda detenido (DEC-214) |
| `dc1d3fe6` | 04 22:07 (*) | SPEC-INS-001 | IT-270 SPEC-INS-001: quitar el arranque automático antes de volcar (DEC-214, ciclo 2) |
| `3f5bf96e` | 04 22:25 | SPEC-AUT-001 | IT-257 C-01 SPEC-AUT-001: padre nuevo posterior, llave de repetidos por concepto y decisión pendiente en §5.1 |
| `e9b46694` | 04 22:29 | SPEC-CORE-002, catalogo-api.md | IT-268: enmienda de SPEC-CORE-002 §5.1 y catálogo de API (DEC-214) |
| `28c0d49d` | 04 22:38 | SPEC-COM-001, catalogo-api.md | IT-271: aviso previo de exceso con dañadas; danadosDestino en el detalle de compra (SPEC-COM-001, C-02, DEC-216) |
| `c7801f86` | 04 22:43 | SPEC-COM-001, catalogo-api.md | IT-271: lecturas históricas de COM con el módulo apagado, 9 rutas (SPEC-CORE-002 D-12, SPEC-COM-001, DEC-212, DEC-216) |
| `78474f81` | 04 22:51 | SPEC-CORE-002 | IT-267: precisión de SPEC-CORE-002 §5.1, sonda de la clave (DEC-214) |
| `da5a34cf` | 04 22:59 | SPEC-POS-001 | IT-267 (SPEC-POS-001 §5.1): el 404 de la consulta no basta para «no»; decide la sonda en la ruta del envío |
| `2772018c` | 04 23:32 | SC-026 | IT-274: matriz de trazabilidad según SC-026 |
| `5926542c` | 04 23:44 | SPEC-REP-001, catalogo-api.md | IT-277 T-SI-4: documentos y reporte (SPEC-REP-001 §2.4, SPEC-FIN-001 §14) |
| `6a7ec2d8` | 05 00:02 | SPEC-FIN-001 | IT-281: precisión del cuerpo del 428 en SPEC-FIN-001 |
| `42341b0b` | 05 00:04 | SPEC-COM-001 | IT-279: la autorización de recibir de más queda ligada al almacén de destino (DEC-217; SPEC-COM-001) |
| `724c9863` | 05 00:04 | SPEC-VEN-001 | IT-280: la vigencia capturada por día cubre el día completo del equipo (SPEC-VEN-001 §5, BR-VEN-005, DEC-218) |
| `e3e2f9d6` | 05 00:45 | catalogo-api.md | IT-283: catálogo y resúmenes de Caja y crédito con la reversa de abono; SPEC-FIN-001 |
| `a42795eb` | 05 01:09 | SC-026 | SC-026 cerrada |
| `11a55990` | 05 01:41 | SPEC-FIS-001 | IT-286: el resumen de la revisión diaria va al principio del detalle (SPEC-FIS-001, BR-FIS-003) |
| `b123f151` | 05 01:47 | SPEC-FIN-001, catalogo-api.md | IT-285 (SPEC-FIN-001, DEC-214): formato, C3 en la prueba del 428, SPEC, catálogo y LEEME |
| `044b335b` | 05 02:01 | SPEC-FIN-001, catalogo-tablas.md, diccionario-datos.md | IT-288: la reversa de una carga guarda su operacion y repetirla se reconoce (SPEC-FIN-001 14.4, fin/0004) |
| `a45e0fd3` | 05 02:04 | SPEC-CORE-002, catalogo-api.md | IT-287 N-11: enmienda de SPEC-CORE-002, catálogo de API y LEEME (DEC-212) |
| `ad17f49b` | 05 02:22 | catalogo-tablas.md | IT-287: nivel de los archivos en el catálogo de tablas (DEC-212) |
| `54c4f139` | 05 02:41 | SPEC-VEN-003 | IT-289: matriz de trazabilidad de IT-243 a IT-286; SPEC-VEN-003, datos de la autorización fuera del 428 (SPEC-CORE-002 §5.1) |
| `f0318c88` | 05 04:50 | SPEC-TAL-001, SPEC-TAL-004, casos-uso.md | IT-301: traslado al expediente del taller (C-1 a C-7, C-9 a C-12; DEC-169, DEC-209, DEC-212) |
| `470e8b71` | 05 04:51 | SPEC-TAL-001 | IT-301: corrige C-5 y precisa SPEC-TAL-001 §H (DEC-041, DEC-182) |
| `b2ca4196` | 05 04:52 | SPEC-VEN-001, SPEC-VEN-002, SPEC-VEN-003 | IT-307: estado de implementación en SPEC-VEN-001, 002 y 003 |
| `1a246fc8` | 05 05:17 | SPEC-AUT-001, SPEC-CAT-001, SPEC-CRM-001, SPEC-REP-001, SPEC-TER-001 | IT-314: estado de implementación en SPEC-CAT-001, SPEC-AUT-001, SPEC-TER-001, SPEC-CRM-001 y SPEC-REP-001 |

Integrado después de las 7:14: `70930ec3` (matriz de trazabilidad, IT-303 e IT-304; `git revert 70930ec3`) y, con el PR 185 (IT-293, `640e722f`), SPEC-FIN-001, `catalogo-tablas.md` y `diccionario-datos.md` (`git revert -m 1 640e722f`, con la regla de migraciones).

Pendiente de integrar con cambios de expediente: `catalogo-api.md` (409 `core.operacion.reintentable`, IT-338). Para revertirlo basta no integrar esa rama.

## 3. Migraciones nuevas

| Migración | Iteración / PR | Estado | Compensación si se revierte |
|---|---|---|---|
| `syn/0009_limites_por_origen_y_por_codigo` | IT-246, PR 147 | integrada (escrita antes de DEC-215, DEC-212) | migración `syn` nueva que quite columnas, índices y restricción |
| `fin/0003_saldos_iniciales` | IT-231, PR 148 | integrada (escrita antes, DEC-207) | migración `fin` nueva; antes comprobar que no haya cargas ni documentos de saldo inicial: volver `documento_venta_id` a obligatorio falla o pierde datos |
| `aut/0003_cambios_pendientes_de_version` | IT-257, PR 165 | integrada (escrita antes, DEC-213) | migración `aut` nueva que elimine `aut_version_pendiente`; antes revisar versiones sin activar |
| `fin/0004_operacion_de_reversa_de_la_carga` | IT-288, PR 163 | integrada | migración `fin` nueva que quite la llave única y la columna |
| `fin/0005_operaciones_de_reversa_de_saldos_iniciales.sql` | IT-293, PR 185 | integrada a las 7:46 | migración `fin` nueva que deshaga su esquema; conservar el archivo publicado |
| `crm/0002_indices_del_historial_por_sucursal.sql` | `iter/IT-318-crm-historial` | NO integrada | no integrar la rama |

Quitar tablas o columnas en una base con datos es pérdida de datos: requiere decisión expresa y respaldo. No hay evidencia aquí de en qué equipos ya se aplicaron.

## 4. Ampliaciones de reserva

Texto tomado de las fichas (recortado). Una reserva ya usada se deshace revirtiendo el PR de la iteración (sección 6); en una abierta, el coordinador la retira en la ficha y en `docs/estado.md` y no se integra ese archivo. Puede haber ampliaciones anotadas solo en `docs/estado.md` o en commits.

- IT-268: Ampliación (coordinador, L63): `Modulos/Core/LEEME.md` (resumen del módulo, DEC-151).
- IT-267: Ampliación (coordinador, L63): `bibliotecas/nucleo/comun/diario-de-envios.ts` y sus pruebas (N1). Ninguna otra rama abierta lo toca. Pendiente: verificación de N1 con Opus.
- IT-267: Ampliación (coordinador): `aplicacion/src/app/credito/adaptador-de-pos.ts` y sus pruebas, para agregar `sondar` (reversa de abono a `/pos/reembolsos`). IT-263 no lo modificó y ya entregó.
- IT-271: Ampliación (coordinador, 10:31 p.m., DEC-216; IT-259 ya revisada): (1) `GET /com/compras/{id}` manda `danadosDestino` (`soloDiferencia` si no hay valor) y la pantalla avisa; (2) parte COM de C2-c: marcar las 9 rutas de lectura de ...
- IT-273: Ampliación (coordinador, 11:41 p.m.): `app/credito/abonos.spec.ts`; libre.
- IT-279: Ampliación (coordinador, 11:57 p.m., DEC-217): incluir `almacenId` resuelto en la huella de la autorización (`Recepciones.cs`), prueba gemela y mutación, caso mixto del título, y precisión de ambas cosas en SPEC-COM-001 (reservada...
- IT-280: Ampliación (coordinador, 00:01 del 5, DEC-218): corregir la vigencia en `ventas/regla-formulario.ts`: desde = D 00:00:00.000 y hasta = D 23:59:59.999 con desfase del equipo; cargar y comparar por día del equipo. Comprobar `tercero...
- IT-280: Ampliación (coordinador, 00:08): `ventas/administracion-caja.spec.ts`; libre.
- IT-284: Ampliación (coordinador, 01:35): `app/ventas/envio-sin-respuesta.ts` y su spec; libre.
- IT-286: Ampliación (coordinador, 01:45, bajo DEC-215): sobre IT-261 (que tiene el módulo Fiscal). El detalle de la tarea se corta a 500 caracteres y pierde el resumen: poner el resumen al principio, sin migración ni cambiar el ancho. Rese...
- IT-287: Coordinador (02:20): revisión PASA; reserva ampliada a `catalogo-tablas.md` (nivel de `core_archivo` y `core_archivo_vinculo`). Pendiente anotado: alinear `IArchivosVinculados` antes de que lo use una entidad de empresa.
- IT-310: Módulo CRM y sus pruebas. Ampliada por el coordinador: `aplicacion/src/app/crm/tareas.ts` y `tareas.spec.ts` (pantalla de tareas).
- IT-320: Coordinador (bajo DEC-215): reserva ampliada a `app/credito/LEEME.md` (L53/L63; estaba libre). Con esto se cumple la única observación de la revisión.
- IT-334: Coordinador (bajo DEC-215): reserva ampliada a los `LEEME.md` de CAT y AUT (L53/L63).
- IT-346: Ampliación: `app/confirmar-cierre/confirmar-cierre.{ts,html,spec.ts}`, para que el diálogo lo diga.
- IT-292 (5:45, faltaba en el corte anterior): `Core.Aplicacion/Transversales/Catalogos.cs` y `ParametrosYCatalogosPruebas.cs`, para H-1 de aislamiento («moneda en uso»). Rama sin PR.
- IT-348 (7:31): `app/ventas/{turno-actual,cierre-ajeno}.spec.ts` y `herramientas/recorrido/navegador/{venta,devoluciones,anticipos,tienda}.mjs` (`2dccd48a`).
- IT-350 (7:54): `bibliotecas/nucleo/ventas/devoluciones.mensajes.ts` y su spec (`6b7b42ef`).
- IT-273: además `app/credito/abonos.spec.ts` (`docs/estado.md`, 11:48 p.m.).
- IT-279: además SPEC-COM-001 (`47c53851`).
- IT-328 e IT-346: ampliadas al diálogo de autorización y de cierre (`f3d81cf4`, `051e40d0`).

## 5. Iteraciones lanzadas o llevadas durante la delegación (IT-271 en adelante)

IT-271 se lanzó a las 22:16 y se amplió ya con DEC-215. De IT-257 a IT-270, lanzadas antes, varias se integraron en la ventana (sección 6). Para detener una no integrada: no abrir o no fusionar su PR (la rama se conserva). Las de solo documentos entraron a main sin PR: `git log main --grep=IT-nnn` y `git revert` (`-m 1` si es merge). «Sin PR propio» no confirma por sí solo que el trabajo esté terminado.

| Iteración | Estado al corte |
|---|---|
| IT-271 — Compras: aviso previo de exceso con mercancía dañada | PR 157 integrado 41bb57ab |
| IT-272 — Prueba de propiedad del libro: rechazo por reservas | sin PR propio; su rama no tiene commits fuera de main |
| IT-273 — Caja: abonos y reversas comprueban la clave (O1 de IT-267) | PR 154 integrado e47f0a61 |
| IT-274 — Matriz de trazabilidad según SC-026 | sin PR propio; su rama no tiene commits fuera de main |
| IT-275 — Guía de prueba del POS: textos «sin verificar» cotejados con el código | sin PR propio; su rama no tiene commits fuera de main |
| IT-276 — Huecos del POS: cotejo de preguntas sin marca | sin PR propio; su rama no tiene commits fuera de main |
| IT-277 — Reportes de cartera con saldos iniciales (T-SI-4) | PR 157 integrado 41bb57ab |
| IT-278 — Hora del comprobante impreso | PR 153 integrado a8f5c571 |
| IT-279 — Menores de las revisiones de IT-259 e IT-277 | PR 157 integrado 41bb57ab |
| IT-280 — Fechas que salen en UTC fuera del comprobante | PR 155 integrado c738cb20 |
| IT-281 — Menores de las revisiones de saldos iniciales (IT-231) | PR 158 integrado 5821d3e5 |
| IT-282 — Fechas en cotización y filtro del kárdex | PR 156 integrado 3f1ea9f8 |
| IT-283 — La reversa de abono no se puede hacer desde la pantalla | PR 158 integrado 5821d3e5 |
| IT-284 — Venta muestra como venta un abono o una reversa recuperados | PR 159 integrado 08cb4605 |
| IT-285 — Abono y reversa: límite de espera, aviso al reabrir y versión | PR 162 integrado 0249d814 |
| IT-286 — Medida con volumen de la revisión diaria de devoluciones | PR 161 integrado 05dc89b3 |
| IT-287 — Archivo de una entidad de empresa (N-11, DEC-212) | PR 164 integrado 9ee880c0 |
| IT-288 — Repetir la reversa de una carga de saldos iniciales se reconoce | PR 163 integrado 192d4de1 |
| IT-289 — Matriz de trazabilidad de la noche del 4 al 5 | sin PR propio; su rama no tiene commits fuera de main |
| IT-290 — Condiciones C1 y C2 del acta de la ola nocturna | PR 166 integrado b72ef2e7 |
| IT-291 — Buscar la pieza con Enter en la regla de descuento (C7) | PR 167 integrado 83abfa31 |
| IT-292 — Archivos de una entidad de empresa (pendiente de IT-287) | rama `iter/IT-292-core-archivos-empresa` con 4 commits fuera de main, sin PR (toca código) |
| IT-293 — Reversas simultáneas de una partida de saldos iniciales (pendiente de IT-288) | PR 185 integrado 640e722f (7:46) |
| IT-294 — Menores de pantalla: «En espera» con cantidad mal escrita y versión del abono | PR 172 integrado 742b6dfb |
| IT-295 — Matriz y LEEME del instalador tras la noche | sin PR propio; su rama no tiene commits fuera de main |
| IT-296 — Cliente de búsqueda vieja y arqueo trabado | PR 170 integrado 88a6cc03 |
| IT-297 — Doble «Agregar» y aviso de compra ya registrada | PR 171 integrado b1dd7a15 |
| IT-298 — Compras en el servidor: hallazgos H1, H5, H7, H8 y H9 | PR 174 integrado 319901d3 |
| IT-299 — Compras en pantalla: hallazgos H1 a H4 y H6 | PR 173 integrado c8702452 |
| IT-300 — Instalador y respaldo: hallazgos H1 a H4 | PR 169 integrado c5416c10 |
| IT-301 — Trasladar al expediente lo ya aceptado del taller | sin PR propio; su rama no tiene commits fuera de main |
| IT-302 — Importación de catálogo: H2, H3, H7 y H9 | PR 188 ABIERTO (7:36) |
| IT-303 — Compatibilidad automotriz: H1, H4, H5, H6, H8 y H10 | PR 181 integrado 190cab9e |
| IT-304 — Inventario: cierre de traspaso completo y eventos de reserva | PR 182 integrado 3ffb6038 |
| IT-305 — Recorridos por interfaz: contado solo con teclado y «sin respuesta» | PR 184 integrado cedeb475 (7:44) |
| IT-306 — Recorridos y pruebas de volumen en la CI | PR 168 integrado cdc67f51 |
| IT-307 — Estado de implementación de las SPEC-VEN | sin PR propio; su rama no tiene commits fuera de main |
| IT-308 — Pantallas de reportes: H-1 y H-2 | PR 178 integrado 00f6d030 |
| IT-309 — Servidor de reportes: H-3 a H-6 | rama `iter/IT-309-rep-servidor` con 3 commits fuera de main, sin PR (toca código) |
| IT-310 — CRM: «sin responsable activo»: H-7 | PR 180 integrado dcd9fa17 |
| IT-311 — Matriz atrasada en filas de E1 | sin PR propio; su rama no tiene commits fuera de main |
| IT-312 — Pantallas de inventario: autorización de conteo y escáner | PR 177 integrado d9203eba |
| IT-313 — Cotización que se da por guardada y estado de cuenta de otro cliente | PR 175 integrado 0d83f251 |
| IT-314 — Estado de implementación de las especificaciones de catálogo, terceros, CRM y reportes | sin PR propio; su rama no tiene commits fuera de main |
| IT-315 — Pantallas de catálogo y terceros: segunda auditoría | PR 179 integrado 56407be0 |
| IT-316 — Los recorridos «todos» y «tienda» fallan en la CI | PR 176 integrado e09d844c |
| IT-317 — La corrida de volumen falla en la CI | sin PR propio; su rama no tiene commits fuera de main |
| IT-318 — Historial del tercero fuera de meta con volumen | rama `iter/IT-318-crm-historial` con 6 commits fuera de main, sin PR (toca código) |
| IT-319 — Dos defectos que hallaron los recorridos | rama `iter/IT-319-pendientes-y-ficha` con 4 commits fuera de main, sin PR (toca código) |
| IT-320 — Aviso al abonar con otro abono sin respuesta en otra pestaña | rama `iter/IT-320-abono-otra-pestana` con 3 commits fuera de main, sin PR (toca código) |
| IT-321 — Importación simulada en segundo plano no habilita «Aplicar» | rama `iter/IT-321-importacion-aplicar` con 2 commits fuera de main, sin PR (toca código) |
| IT-322 — Pruebas literales de E1: AC-CORE-02, AC-VEN-08 y AC-CORE-03 | rama `iter/IT-322-e1-literales` con 2 commits fuera de main, sin PR (toca código) |
| IT-323 — Matriz de trazabilidad puesta al día | sin PR propio; su rama no tiene commits fuera de main |
| IT-324 — Inventario en pantalla: errores sin capturar | rama `iter/IT-324-inv-errores` con 3 commits fuera de main, sin PR (toca código) |
| IT-325 — Cotizaciones: texto de «ya creada» | rama `iter/IT-325-cot-texto` con 4 commits fuera de main, sin PR (toca código) |
| IT-326 — Indicadores de CRM con cambio de contraseña pendiente | rama `iter/IT-326-crm-indicadores` con 6 commits fuera de main, sin PR (toca código) |
| IT-327 — Pruebas literales de E1: AC-CORE-06, AC-COM-01, AC-TER-01 y AC-SYN-01 | rama `iter/IT-327-e1-literales-2` con 2 commits fuera de main, sin PR (toca código) |
| IT-328 — Mostrador: escáner, venta en espera y diálogos | PR 186 ABIERTO (7:31) |
| IT-329 — Cobro: recuperar sin esperar tres minutos cuando la pestaña dueña ya se cerró | rama `iter/IT-329-cobro-recupera` con 6 commits fuera de main, sin PR (toca código) |
| IT-330 — Inventario y compras: Enter, lecturas y diálogos en vuelo | rama `iter/IT-330-inv-teclado` con 9 commits fuera de main, sin PR (toca código) |
| IT-331 — Precios y terceros: diálogos que se cierran en vuelo | rama `iter/IT-331-dialogos-precios` con 3 commits fuera de main, sin PR (toca código) |
| IT-332 — La consulta de una operación sin respuesta no debe llevar la autorización | PR 183 integrado 244aef72 (7:34) |
| IT-333 — Cotejo de 18 criterios AC de E1 contra el contenido de sus pruebas (simple, solo documentos) | sin rama local; solo ficha en main |
| IT-334 — Catálogo: búsqueda por descripción y ciclo de sustitutos | rama `iter/IT-334-cat-busqueda-ciclo` con 10 commits fuera de main, sin PR (toca código) |
| IT-335 — Diálogos de CRM, línea de crédito y administración que pierden o duplican capturas | rama `iter/IT-335-dialogos-admin-crm` con 7 commits fuera de main, sin PR (toca código) |
| IT-336 — Prueba literal de AC-AUT-04: carga de versión interrumpida | rama `iter/IT-336-aut-carga` con 1 commits fuera de main, sin PR (toca código) |
| IT-337 — Dos pestañas no pueden tomar la misma operación abandonada | rama `iter/IT-337-diario-una-pestana` con 2 commits fuera de main, sin PR (toca código) |
| IT-338 — Interbloqueo o espera agotada sin clave: 409 reintentable, no 500 | rama `iter/IT-338-reintentable` con 2 commits fuera de main, sin PR (toca código) |
| IT-339 — Usuarios y PCs: releer la lista tras cerrar sin confirmar | rama `iter/IT-339-admin-listas` con 8 commits fuera de main, sin PR (toca código) |
| IT-340 — Corte, reversa y abono: releer la pantalla al cerrar con Esc o la X | rama `iter/IT-340-releer-al-cerrar` con 6 commits fuera de main, sin PR (toca código) |
| IT-341 — Reenviar una versión de compatibilidad incompleta la reanuda | rama `iter/IT-341-aut-reanudar` con 3 commits fuera de main, sin PR (toca código) |
| IT-342 — Convertir cotización: una sola lista y forma de precio | lanzada 7:21; revisión ciclo 1 FALLA (7:55); sin PR |
| IT-343 — Catálogo: comparar contra costo sin impuesto y no reinterpretar precios | en cola: solo ficha en main, sin rama (espera cupo de integración, L65) |
| IT-344 — Reportes exportados en la hora de la sucursal | en cola: solo ficha en main, sin rama (espera cupo de integración, L65) |
| IT-345 — Mensajes de error que faltan o están mal escritos | rama `iter/IT-345-mensajes` con 1 commits fuera de main, sin PR (toca código) |
| IT-346 — Cerrar sesión con un cambio masivo sin respuesta pregunta antes | rama `iter/IT-346-captura-congelada` con 6 commits fuera de main, sin PR (toca código) |
| IT-347 — Sesión: el dueño de un envío pendiente y el 401 tardío | revisión PASA (7:32); PR 187 ABIERTO |
| IT-348 — Corte de caja: Enter no cierra el turno, y avisos que faltan | lanzada 7:16; revisión ciclo 1 FALLA, ciclo 2 PASA (7:42); sin PR |
| IT-349 — Devolución: el almacén debe corresponder al destino de la pieza | ficha en cola 7:26, lanzada 7:37; commit de código 7:54; sin revisión vista ni PR |
| IT-350 — Devolución en pantalla: almacén y destinos de servicios | lanzada (ficha 7:43); reporte del programador 7:56; sin revisión vista ni PR |
| IT-351 — Mostrador: total anunciado y «Quitar» con deshacer | lanzada (ficha 7:43); revisión PASA (7:50); sin PR |
| IT-352 — Devolución a proveedor: no sacar la mercancía dos veces | lanzada 7:49; commit de código 7:55; sin revisión vista ni PR |
| IT-353 — La autorización de crédito excedido queda ligada al cliente | lanzada 7:56; rama sin commits propios |

## 6. PR integrados durante la delegación (39)

Revertir cada uno: `git revert -m 1 <merge>` (regla común). Un PR con varias iteraciones se revierte entero o con un cambio nuevo que deshaga solo una.

| PR | Merge | Título | Migraciones que agrega |
|---|---|---|---|
| 147 | `f99e1f3d` | IT-246: sincronización, límite de desafíos y de intentos por código | syn/0009_limites_por_origen_y_por_codigo.sql |
| 148 | `fb0b5f6e` | IT-231, IT-225 e IT-263: saldos iniciales de cartera, servidor y pantallas | fin/0003_saldos_iniciales.sql |
| 149 | `cc09d8bd` | IT-252 e IT-212: consulta con módulo apagado (VEN) y rotación de contraseña | - |
| 150 | `5b4cc7c1` | IT-255 e IT-270: instalador, no perder lo capturado y detener el servicio si falla la copia | - |
| 151 | `6337f01b` | IT-235, IT-251 e IT-253: pruebas de ventas, de la sonda de clave y de volumen | - |
| 152 | `3a9f1cf5` | IT-267: límite de espera en caja y venta con comprobación de la clave (DEC-214) | - |
| 153 | `a8f5c571` | IT-278: la fecha del comprobante impreso sale en la hora del equipo, no en UTC | - |
| 154 | `e47f0a61` | IT-273: abonos y reversas comprueban la clave en caja (DEC-214) | - |
| 155 | `c738cb20` | IT-280: fechas del estado de cuenta y vigencias de descuento por día completo (DEC-218) | - |
| 156 | `3f1ea9f8` | IT-282: el filtro hasta del kárdex incluye el día completo | - |
| 157 | `41bb57ab` | IT-256, IT-259, IT-271, IT-277 e IT-279: reportes y compras, mercancía dañada, último costo, cartera con saldos iniciales y autorización ligada al almacén (DEC-217) | - |
| 158 | `5821d3e5` | IT-260, IT-281 e IT-283: reversa de abono por caja, consulta con módulo apagado en caja, finanzas y CRM, y menores de saldos iniciales | - |
| 159 | `08cb4605` | IT-284: Venta avisa según la clase de la operación recuperada | - |
| 160 | `3feaa042` | IT-262: consulta con módulo apagado en inventarios | - |
| 161 | `05dc89b3` | IT-261 e IT-286: consulta con módulo apagado en fiscal, terceros y catálogo; medida y resumen de la revisión de notas de crédito | - |
| 162 | `0249d814` | IT-285: límite de espera en abonos y reversas, aviso al reabrir y versión obligatoria | - |
| 163 | `192d4de1` | IT-288: repetir la reversa de una carga de saldos iniciales se reconoce (migración fin/0004) | fin/0004_operacion_de_reversa_de_la_carga.sql |
| 164 | `9ee880c0` | IT-268 e IT-287: aviso de vencimiento del certificado y archivo de una entidad de empresa (N-04 y N-11) | - |
| 165 | `ec1139f4` | IT-257: catálogo automotriz, lo no versionado se aplica al activar | aut/0003_cambios_pendientes_de_version.sql |
| 166 | `b72ef2e7` | IT-290: avisos de la reversa de abono y consulta desde Abonos | - |
| 167 | `83abfa31` | IT-291: buscar la pieza con Enter en la regla de descuento | - |
| 168 | `cdc67f51` | IT-306: recorridos nocturnos y pruebas de volumen semanales en la CI | - |
| 169 | `c5416c10` | IT-300: instalador y respaldo, cuatro defectos de recuperación | - |
| 170 | `88a6cc03` | IT-296: cliente de búsqueda vieja y arqueo trabado | - |
| 171 | `b1dd7a15` | IT-297: doble «Agregar» y aviso de compra ya registrada | - |
| 172 | `742b6dfb` | IT-294: «En espera» con cantidad mal escrita y versión del abono | - |
| 173 | `c8702452` | IT-299: compras en pantalla, cinco defectos | - |
| 174 | `319901d3` | IT-298: compras en el servidor, cinco defectos | - |
| 175 | `0d83f251` | IT-313: cotización que no se guardó y estado de cuenta de otro cliente | - |
| 176 | `e09d844c` | IT-316: recorridos de la CI, tres fallas de guion y flujo | - |
| 177 | `d9203eba` | IT-312: autorización de conteo y escáner en inventario | - |
| 178 | `00f6d030` | IT-308: pantallas de reportes, agrupación y exportación ordenadas | - |
| 179 | `56407be0` | IT-315: selector de concepto, importación y condiciones de tercero | - |
| 180 | `dcd9fa17` | IT-310: CRM, «sin responsable activo» solo en tareas abiertas | - |
| 181 | `190cab9e` | IT-303: compatibilidad automotriz, cuatro defectos | - |
| 182 | `3ffb6038` | IT-304: traspaso completo sin error y reservas | - |
| 183 | `244aef72` | IT-332: la consulta tras un envío sin respuesta no lleva la autorización | - |
| 184 | `cedeb475` | IT-305: recorridos del mostrador por teclado y sin respuesta | - |
| 185 | `640e722f` | IT-293: reversas simultáneas de saldos iniciales | fin/0005_operaciones_de_reversa_de_saldos_iniciales.sql |

## 7. Pendientes de integrar

PR abiertos al corte (revertir: no fusionarlos o cerrarlos sin borrar la rama):

| PR | Rama | Estado | Título |
|---|---|---|---|
| 186 | `iter/IT-328-pos-teclado` | listo | IT-328: mostrador, escáner, venta en espera y diálogos |
| 187 | `iter/IT-347-sesion-diarios` | listo | IT-347: el envío pendiente se recupera y un 401 tardío no se reenvía |
| 188 | `iter/IT-302-cat-importacion` | listo | IT-302: importación y historial de catálogo |

El resto de lo no integrado son las filas de la sección 5 sin PR integrado. El punto de control de las 7:50 menciona una fila de subida (`fila.sh`, en el scratchpad). **Que algo se haya lanzado o revisado bajo DEC-215 no autoriza por sí solo integrarlo después de las 8:00:** desde entonces las aprobaciones se le preguntan a Ortega (punto de control).

## 8. Tramo de 7:14 a 8:00

**Lanzadas** (aprobadas bajo DEC-215 según fichas y punto de control de las 7:50): IT-342 (7:21), IT-348 (7:16), IT-349 (7:37), IT-350 e IT-351 (fichas 7:43), IT-352 (7:49) e IT-353 (7:56). IT-345 a IT-347 se lanzaron antes de las 7:14. IT-343 e IT-344 siguen en cola. Revertir: no integrar la rama; si se integra, `git revert -m 1` del merge de su PR. IT-348 y IT-350 están encadenadas (350 sobre 348); IT-351 va sobre IT-328 e IT-325, e IT-352 sobre IT-330: detener una base detiene lo que va encima.

**Ampliaciones de reserva:** IT-348 (7:31) e IT-350 (7:54), en la sección 4.

**Decisiones y veredictos:**

| Qué | Dónde | Cómo revertir |
|---|---|---|
| IT-342: revisión FALLA porque el rechazo nuevo bloquea documentos por origen con precio convenido sin precio en la lista; la hoja anota que IT-342 deja esas líneas fuera del rechazo y abre H-47. Al corte no se vio commit de la corrección en la rama | `docs/iteraciones/IT-342-revision.md` (rama), H-47 | No integrar la rama |
| IT-342: precisar SPEC-VEN-002 §5.1 (la línea nueva usa la lista cotizada) y `Modulos/Ventas/LEEME.md` | punto de control 7:50, «Por precisar» | Pendiente, nada que revertir |
| IT-348: tras el FALLA del ciclo 1 (doble envío sin prueba) se corrige y el ciclo 2 pasa | `bb4764cb` (ciclo 1, en main); ciclo 2 en la rama (`9425e5d5`) | No integrar la rama |
| Lección L66: el apagado del servidor de compilación es global; es propuesta para el cierre de ola | `docs/lecciones.md` (`3878f6a8`) | `git revert 3878f6a8` |
| H-45 (reversa de abono tras devolución) y H-46 (conteo físico) se dejan al dueño sin programar; H-47 igual | hoja de la mañana (`b9ed07b3`, `49ef2dfa`, `280ff2bb`) | Nada rige hasta decidir |

**PR integrados:** 183 (7:34), 184 (7:44) y 185 (7:46, con la migración `fin/0005`). **PR abiertos:** 186, 187 y 188. El PR 182 entró a las 7:11, antes de este tramo.

**Solo documentos en main** (revertir con `git revert <commit>`, del más nuevo al más viejo):

- Auditorías en `docs/hallazgos/`: `a207600b` (interfaz del POS), `9fbbbbc8` (pruebas frágiles), `4b2489b7` (consultas del mostrador), `993cdc7e` (devoluciones y ficha IT-349), `b9ed07b3` (anticipos, H-45), `f3fb1639` (resumen de abiertos), `49ef2dfa` (conteos, H-46), `2a1f79b2` (compras, H10), `fd31f657` (pantallas de compras), `cccd9177` (arranque; también `docs/preparacion-instalacion-prueba.md`), `09555b51` (autorizaciones).
- Fichas y reservas: `849187ed` (IT-348), `6bf5ac6d` (IT-342), `2dccd48a` (ampliación IT-348), `8eae53e6` (IT-349), `c3b4b812` (IT-350 e IT-351), `22ebe30a` (IT-352), `ce57a59b` (IT-353), `6b7b42ef` (ampliación IT-350).
- Otros: `f96e03d3` (la versión de este registro con corte 7:14), `5f60aa98` (guía de prueba del POS), `3538460e` y `2eeb7ccc` (puntos de control), `280ff2bb` (H-47).

## 9. Después de las 8:00

Consulta hecha a las 08:00: no se vieron commits (en ninguna rama local) ni PR creados o integrados después de las 8:00. Lo que ocurra después de esa consulta no está aquí.
