# Ola T1: lo que falta decidir o responder antes de programar

2026-12-05. Contra `origin/main` (`cd0dd43b`), DEC-182, DEC-222, DEC-224, `docs/hoja-decisiones-2026-12-05.md`,
`docs/hallazgos/2026-12-05-taller-cotejo.md`, `docs/borradores/plan-taller-e2.md`, `docs/cuestionario-taller.md`
y SPEC-TAL-001 a 005. Lo ya decidido no se repite. Ninguna recomendación de aquí rige hasta que decida quien
corresponde.

## 1. Del dueño del producto

| # | Qué falta | Bloquea | Si no llega |
|---|---|---|---|
| D-T1 | Constancia del **cierre de la Ola 1**: DEC-222 (D-4) levanta DEC-182 «a partir del cierre de la Ola 1» y no dice quién lo declara ni con qué acta | **Toda T1** (OC-06, 33, 07, 08, 22) | No se lanza nada. Recomendación: que el acta de cierre de la Ola 1 lo diga y el registro lo anote como hecho de DEC-222 |
| D-T2 | Alcance del taller en lo pactado con el cliente (B2 de `plan-taller-e2.md`, «antes de OC-06»). Es comercial y no va en el repositorio | Según el plan, OC-06. DEC-222 no lo pone como condición | Recomendación: no detener T1; confirmarlo antes de la demo de E2 |
| D-T3 | OC-33, P2: ¿la importación del catálogo admite filas `concepto`? | OC-33 (solo `Importaciones.cs`) | OC-33 se lanza sin importación; se agrega después con su propia ficha |
| D-T4 | OC-33, P3 y P4 (precio mínimo propio; comprar conceptos). La recomendación en ambos es «no», que es lo que ya hace el código | Nada en T1 | Rige lo que hay hoy; confirmar antes de OC-11 |
| D-T5 | Comprobante de recepción del taller: ¿se le aplica la conducta provisional de H-06 (comprobante configurable marcado como documento de prueba) mientras no lleguen los datos del comprobante y los textos de N4? | OC-07 (criterio 13) y OC-22 (paso 8) | Recomendación: sí, la misma marca; el comprobante sale sin condiciones, como dice N4 |

Ya resueltos y que no se vuelven a pedir: H-08, H-09, H-10 (SC-028, por aplicar); H-15 (30 días); D4 a D16
(DEC-209); C1 a C3 (DEC-169). H-11 a H-14 y H-16 son de T2 en adelante. H-18 (aviso de privacidad y plazo)
detiene la puesta en marcha, no T1: en T1 solo datos ficticios (DEC-224).

## 2. Del cliente (`docs/cuestionario-taller.md`)

Ninguna detiene T1. Se dejan con su iteración para no perderlas.

| Pregunta | Afecta en T1 | Antes de | Si no llega |
|---|---|---|---|
| 4. Firma en pantalla o papel | OC-22 (paso 8) | OC-22 | Ambas (N3) |
| 7. ¿Paga siempre el dueño? | Si «paga otro», es una columna nueva de `tal_orden` que `tal/0001` (OC-06) no trae | OC-09 (T2); conviene antes de OC-06 para no migrar dos veces | El cliente de la orden es el propietario |
| 1, 2, 3. Tamaño, campos obligatorios, lista de ingreso | Datos que se capturan en pantalla (OC-07, OC-22) | Puesta en marcha | Solo los mínimos; sin lista, el paso no aparece |
| 5. Textos del ingreso | Comprobante de OC-07 | Puesta en marcha | Comprobante sin condiciones (N4) |
| 6. Citas | — (OC-21 no está en T1) | OC-21 | OC-21 no se construye en E2 |
| 11. Vigencia del presupuesto | — | Primera prueba con datos (T2) | No se presenta ningún presupuesto |

## 3. Del coordinador (técnicas o documentales; no son de negocio)

| # | Qué falta | Bloquea | Recomendación |
|---|---|---|---|
| T1-1 | `IIntegracionOpcional`: copia propia en TAL o moverla a `Core.Contratos` (cuatro copias hoy) | OC-06 | Copia propia en OC-06, como dice la especificación; mover las cinco en una limpieza aparte cuando Core y los cuatro módulos estén libres |
| T3 | `aut` en el tipo de PC Taller (SPEC-TAL-001 T3): registrar la decisión | OC-06 | Sí, con `ter` y `cat` (DEC-128 punto 3) |
| T4 | Serie `S` y `SeCreaSola` para `tal.orden` | OC-06 | Sí (es un rótulo, no lógica de taller) |
| T8 | `tal` en los tipos Almacén y Caja (SPEC-TAL-003 T8; modelo común F) | OC-06 | Sí, en la misma migración de `syn/` |
| T-a | Que OC-06 declare **todos** los permisos `tal.*` de `permisos.md` §3.4 y todos los eventos `tal.*` de `catalogo-api.md` §7, aunque los usen T2 a T4 | OC-06 y, si no, cada iteración siguiente | Sí: así OC-07 y OC-08 no tocan `ModulosDeNegocioPruebas.cs` ni los documentos que leen las pruebas (L47) |
| T-b | `catalogo-api.md` §6 y §7 de TAL dicen «planeado» y la T7 de SPEC-TAL-001 pidió registrar sus cambios con una solicitud; comprobar al lanzar OC-06 qué falta frente a §6.1 | OC-06 | Lo aplica OC-06 dentro de su reserva |
| T-c | `tal_asignacion.actividad_id` lleva llave foránea a `tal_actividad`, que nace en OC-15 | OC-08 | Columna nula sin llave en OC-08; la llave la agrega la migración de OC-15 |
| T-d | `IProcesosAbiertos`, `IImpedimentoSuspension` e `IEntidadConArchivos` de TAL: ¿en OC-06 u OC-07? | OC-06 / OC-07 | En OC-07, donde nacen las órdenes y los archivos |
| T-e | Pruebas `Integracion.Taller.` en la CI: hoy caen en el grupo «modulos» | Ninguna | Dejarlas ahí en T1; valorar un grupo propio cuando crezcan (toca `backend.yml`, hoy de IT-354) |
| T-f | Alcance de los archivos de TAL (`AlcanceDeArchivos`, DEC-212 N-11, posterior a SPEC-TAL-001): `tal_orden_ingreso` y `tal_orden_firma_ingreso` | OC-07 | `Sucursal`: el detalle de una orden de otra sucursal es 404 (SPEC-TAL-001 §6.1, punto 4) |
| T-g | Código del rechazo de `retirar` sobre una asignación que no es `apoyo` (SPEC-TAL-003 §6.1 no lo fija) | OC-08 | Fijarlo en la ficha antes de lanzar |
| T6-1 | La purga de borradores de 30 días: ¿de toda la sucursal o solo del usuario que guarda? | OC-07 | De la sucursal (lectura literal de T6) |
| B7 | Fila TAL del diccionario de datos §18 (`docs/borradores/taller-ola0-datos-personales.md`, sin aprobar) y B7-4 (tiempos y personal como dato personal) | OC-07, según `plan-taller-e2.md` | Aprobarla y aplicarla con SC-028 o en una solicitud propia antes de OC-07 |
| SC | Aplicar SC-028 (este directorio) y registrarla con número | **OC-06** (H-08 la bloquea) | Carril de documentos, cuando IT-357 libere `criterios-aceptacion.md` |
| N | Números de migración: hoy el siguiente libre de `core/` es `0016` y el de `syn/` es `0010` (`plan-taller-e2.md` decía `syn/0009`, ya ocupada) | OC-06, OC-08 | Asignarlos al integrar (plan §5.2) |
| R | Reservas ajenas abiertas hoy que chocan (IT-357, IT-355, IT-338, IT-343, IT-334, IT-331, IT-346): ver `README.md` | OC-06, OC-33 | Lanzar solo con ellas cerradas |

No son de T1 (se anotan para no perderlos): C-17 (OC-29), H-1 del cotejo (OC-26), H-6 (OC-18), H-7 y la
fila de FR-TAL-033 (OC-12), B6 ya cerrada (SC-026).
