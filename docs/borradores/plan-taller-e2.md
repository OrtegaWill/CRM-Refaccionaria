# Taller (E2): plan de iteraciones, segunda versión del borrador

Borrador de IT-240, 2026-12-04. Pone al día `docs/borradores/plan-taller.md` con el estado de la
rama principal y del expediente. **No autoriza programar:** DEC-182 sigue vigente. DEC-208 y
DEC-209 permiten documentar el taller y programar solo lo que no es taller. Solo una decisión
nueva del dueño del producto levanta DEC-182.

Fuentes: SPEC-TAL-001 §F y §H (orden único), SPEC-TAL-002 a 005, `07-backlog/roadmap.md`
(Etapa 6), `04-architecture/arquitectura-modular.md`, `02-requirements/casos-uso.md` §2,
registro de decisiones (DEC-182, 208, 209), SC-024, SC-025 y `docs/borradores/`.

## 1. Dónde estamos

| Punto | Estado |
|---|---|
| OC-01 a OC-05 (K1 a K11) y K12 | En el código: `IReservasDesatendidas`, `ConsultarDeDocumentosAsync`, `ICalculoPorOrigen`, `IAnticipos`, `IDocumentosPorOrigen`, `ISaldoDeDocumentos`, `IArchivosVinculados` |
| Módulo `tal` | No existen `Modulos/Taller`, `database/migrations/tal` ni `app/taller` |
| SC-024 y SC-025 | Cerradas y aplicadas; T5 (teléfono) ya no detiene OC-22 |
| Tipo «concepto» de CAT (OC-33) | El código lo rechaza a propósito. Contrato aprobado (DEC-212, N-14); no se programa mientras siga DEC-182 |
| `IConsultasTaller` (OC-30) | No existe |
| Cuestionario del cliente | Sin respuestas |

## 2. Orden de iteraciones

Todas son complejas (DEC-104). El orden respeta SPEC-TAL-001 §H; solo fija el lugar de OC-20 y
OC-29 en la fila del servidor.

**Ola 0, documental (se puede hoy):** las decisiones y correcciones de §5 y §6.

**Ola 1, en paralelo:** OC-06 (módulo `tal`, `tal/0001`, estados, permisos y roles, folio con la
letra `S`, tipos de PC) y OC-33 (tipo «concepto» de CAT, integrado antes de OC-11).

**Fila del servidor de TAL (una a la vez):**

| Paso | OC | Contenido | Depende | Desbloquea |
|---|---|---|---|---|
| 1 | 07 | Abrir, recepción, borradores, aceptación, archivos, comprobante | 06 | 22 |
| 2 | 08 | Técnicos, bahías, asignación, visibilidad | 07 | — |
| 3 | 09 | Hallazgos y líneas con `ICalculoPorOrigen` | 08 | — |
| 4 | 10 | Enviar presupuesto, versiones, impresión | 09 | — |
| 5 | 11 | Autorización, reservas, espera, cargo por diagnóstico | 10, 33 | 20 |
| 6 | 12 | Solicitar, entregar, devolver; también sin INV | 11 | — |
| 7 | 13 | Complementario y corrección | 12 | 23, 29 |
| 8 | 29 | `IDocumentosPorSeguir`, dos fuentes (SPEC-TAL-005 §5.1) | 11, 13 | 31 |
| 9 | 14 | Sustitución y tarea de reservas | 13 | 24 (con 16) |
| 10 | 15 | Actividades, tramos, incidencias | 12 | 25 |
| 11 | 20 | Tablero y expediente | 11 | 27 |
| 12 | 16 | Cancelar y consumo no cobrado | 15 | 24 |
| 13 | 17 | Control de calidad | 15 | — |
| 14 | 18 | Cierre y nuevo cierre | 14 a 17 | — |
| 15 | 19 | Crédito, entrega, garantías, reingreso | 18 | 26, 30 |
| 16 | 30 | `IConsultasTaller` (SPEC-TAL-005 §5.2) | 19 | 32 |

OC-29 y OC-20 se adelantan porque la fila mide lo mismo en cualquier orden y así dan trabajo antes
a CRM (OC-31) y a pantallas (OC-27). OC-16 y OC-17 se pueden intercambiar.

**Pantallas:** OC-22 (tras OC-07) → OC-23 (tras 13) → OC-25 (tras 15) → OC-24 (tras 14 y 16) →
OC-27 (tras 20) → OC-26 (tras 19). Dos a la vez si sus carpetas de `app/taller/` son distintas.

**De otros módulos:** OC-31 (CRM, tras OC-29) y OC-32 (REP e interfaz, tras OC-30).

**Cierre:** OC-28 (PI-TAL-01 a 11, recorridos de SPEC-TAL-004 §14 y demo de E2), tras todas salvo
OC-21.

**Ruta crítica corregida:** OC-06 → 07 → 08 → 09 → 10 → 11 → 12 → 13 → 14 → 18 → 19 → 30 → 32 →
28. OC-33 antes del paso 5; OC-15 a OC-17 antes de OC-18.

## 3. Reservas de archivos

| OC | Reserva | Nota |
|---|---|---|
| 06 | `Modulos/Taller/**`, sus pruebas, `tal/0001`, el **siguiente número libre de `core/`** (`0015` ya está ocupado), `syn/0009`, `Core.Dominio/SeriesDeFolio.cs`, la solución, `Anfitrion.Sucursal/ModulosDeSucursal.cs`, el anfitrión, cuentas de BD y csproj de pruebas | Choca con lo abierto en `Modulos/Core/` |
| 07 a 20, 29, 30 | `Modulos/Taller/**`, sus pruebas y su `tal/000N` | El número lo fija el orden de integración |
| 33 | `Catalogo.Aplicacion/Conceptos.cs` e `Importaciones.cs`, pruebas de conceptos (CP-CAT-53), `app/catalogo/concepto-formulario.ts`, `conceptos.ts`, `cambio-masivo.ts` y sus pruebas | Sin migración. Choca con IT-215 e IT-227 mientras sigan abiertas |
| 22 | `app/taller/**` (nuevo), `app.routes.ts`, `entorno.ts`, `entorno.desarrollo.ts`, menú | Un archivo por pestaña y un servicio por área |
| 23 a 25, 27 | `app/taller/<área>/` | Dos a la vez si las áreas son distintas |
| 26 | `app/taller/entrega/` y la insignia y el anticipo en la caja | Toca el POS (DEC-200): coordinar |
| 31 / 32 | Módulo CRM (US-CRM-004) / módulo REP y su panel | — |

## 4. Paralelismo

Hasta cuatro a la vez: fila del servidor de TAL, una o dos pantallas, y una de CAT, CRM o REP.
OC-06 y OC-33 pueden ir juntas al liberarse Núcleo y Catálogo. No se paralelizan dos iteraciones
del servidor de TAL ni dos que creen `tal/000N`.

## 5. Bloqueos

| # | Qué detiene | Qué lo levanta | Antes de |
|---|---|---|---|
| B1 | Todo el módulo `tal` | Decisión del dueño que levante DEC-182 | OC-06 |
| B2 | El taller como trabajo para el cliente | Conciliar el alcance contractual (DP-01) | OC-06 |
| B3 | OC-33 y OC-11 | Contrato aprobado (DEC-212, N-14); falta que se levante DEC-182 | OC-33 |
| B4 | OC-06 y OC-33 por archivos | Integrar IT-233, IT-215 e IT-227 | OC-06, OC-33 |
| B5 | OC-21 (citas) | Pregunta 6 del cliente; si no usa citas, no va en E2 | OC-21 |
| B6 | Coherencia del expediente | `arquitectura-modular.md` §5 dice que TAL «escucha» el documento pagado; SPEC-TAL-001 §F no admite reaccionar a eventos en E2. Corregir también UC-TAL-09 RE1 y SPEC-VEN-003 §5.1 | OC-19 |
| B7 | Datos personales | Inventario del diccionario §18: placa, número de serie, firmas, borradores | OC-07 |
| B8 | Puesta en marcha | Plazo de conservación de fotografías y firmas con asesoría legal (D7) | Operación real |

## 6. Preguntas

**Al dueño del producto**
1. ¿Levanta DEC-182? ¿Solo la Ola 1 o todo el plan?
2. ¿Cómo queda el taller en el acuerdo con el cliente (DP-01)?
3. Contestada: contrato de OC-33 aprobado (DEC-212, N-14); no se programa mientras siga DEC-182.
4. ¿Acepta el orden de la fila del servidor de §2?

**Al coordinador**
5. Aceptar la ruta crítica y el número de migración de `core/` de OC-06.
6. T1, T3, T4 y T6 de SPEC-TAL-001.
7. Quién aplica B6 y B7, con solicitud de cambio.
8. Estado de las historias de E2 (H8 de `taller-huecos-y-preguntas.md`).

**Al cliente (`docs/cuestionario-taller.md`), por urgencia**

| Pregunta | Antes de | Si no llega |
|---|---|---|
| 7. ¿Paga siempre el dueño de la unidad? | OC-09 | El cliente de la orden es el propietario |
| 11. Días de vigencia del presupuesto | Primera prueba con datos | No se presenta ningún presupuesto |
| 6. ¿Citas u orden de llegada? | OC-21 | OC-21 no se construye en E2 |
| 8 y 9. Cómo autoriza y quién | OC-11 | Rige la recomendación |
| 15. ¿Se entrega alguna pieza antes de autorizar? | OC-12 | No se entrega sin autorización |
| 18 y 19. Turno de la pieza que llega; un trabajo a la vez | OC-14, OC-15 | Rige la recomendación |
| 24 y 4. Piezas usadas; firma en pantalla o papel | OC-19, OC-22 | Ambas firmas |
| 14 y 25. Almacén compartido; garantías | Puesta en marcha | Garantías sin plazo |
