# IT-280 — Revisión acotada (ciclo 1 de 2)

Commit revisado: `862a00bf`. **Veredicto: PASA.**

## Comprobaciones
- Reserva: `credito/estado-cuenta.ts`, su spec nuevo y la ficha. Nada fuera.
- Tarea 1: pantalla e impreso dicen el día del equipo; `vence` y `fechaDocumento` sin cambio.
- `**/credito/*.spec.ts` con `TZ=UTC`: 125/125. `estado-cuenta.spec.ts` con `America/Mexico_City`: 3/3. Prettier de los dos archivos: limpio.
- Mutación 1 (volver a cortar el texto en lo impreso): muere. Mutación 2 (lo mismo en pantalla): muere. Ambas con `TZ=UTC`.
- Tarea 2: detenerse sin cambiar las reglas es lo que pide la ficha.
- No verificado: lint (solo lo reporta el programador) y CI (el commit no tiene pull request). La rama está 2 commits detrás de `origin/main`.

## Hallazgo: vigencia de las reglas de descuento (fuera de este cambio, abierto)

**Confirmado por lectura.**
- `ventas/regla-formulario.ts:272-273` y `283-286` mandan `AAAA-MM-DD` sin zona; `:164-165` carga cortando el texto UTC. `ventas/reglas.ts:133` muestra el día del equipo.
- El servidor recibe `DateTimeOffset` (`ReglasDeDescuento.cs:19`). Comprobado con un programa aparte de `System.Text.Json` (.NET 10), no contra la API: una fecha sin hora toma la zona del proceso. `"2026-12-05"` es `00:00Z` con `TZ=UTC` y `06:00Z` con `America/Mexico_City`. No encontré un convertidor propio que lo cambie.
- `CalcularPrecios.cs:518` compara `vigente_desde <= @f` y `vigente_hasta >= @f`, con `@f` el instante de la operación (`:141`). «Hasta D» termina a las 00:00 de D: **el descuento no se aplica el último día**. «Desde D, hasta D» se acepta (`ReglasDeDescuento.cs:224`) y solo vale un instante.
- Servidor en la zona de la sucursal: formulario y lista coinciden; falla solo el último día. Servidor en UTC y equipo en UTC-6: la regla empieza a las 18:00 de D-1, termina a las 18:00 del día anterior al «hasta», la lista dice un día menos y el formulario no.

**Qué exige la especificación.**
- SPEC-VEN-001 (las reglas de descuento son suyas; SPEC-CAT-001 §1 las excluye), línea 73: fechas ISO 8601 **con zona**. §5, líneas 170-172: `vigenteDesde`, `vigenteHasta?`, y `vigenteHasta` no anterior a `vigenteDesde`.
- BR-CORE-007 (precisada por DEC-194): instante universal más zona de la sucursal. Habla del origen de las operaciones, no de vigencias; sirve de criterio, no de regla directa.
- Ningún texto leído dice literalmente que «hasta D» incluya todo D. La línea 97 escribe como intervalo cerrado la vigencia del descuento de cliente.

**Juicio.** Es defecto y no requiere decisión de negocio nueva: la pantalla incumple la línea 73 al mandar fecha sin zona, y un «hasta» capturado como día que excluye ese día contradice lo que la propia pantalla pide. Que «hasta» incluya el día es la única lectura útil de una captura por día; conviene que el coordinador lo anote como precisión.

**Corrección mínima (solo pantalla, `regla-formulario.ts` y su spec; ya reservados).**
1. Enviar instantes con desfase del equipo (se supone igual a la zona de la sucursal): «desde» = D `00:00:00.000`; «hasta» = D `23:59:59.999`. El servidor ya compara inclusivo y trunca a milisegundos: no cambia.
2. Cargar y comparar con el día del equipo (`mostrarFecha(x).slice(0, 10)`), no con el texto UTC; lo no tocado no se envía.
3. Pruebas independientes de la zona del ejecutor: cuerpo del alta y de la edición, y carga de un instante cuyo texto UTC cae en otro día.
4. Las reglas ya guardadas no se corrigen solas: hay que volver a capturar su «hasta» (comparar sin cambio no lo reenvía).

**Aparte, no verificado.** El descuento de cliente parece tener el mismo patrón (`terceros/ficha-condiciones.ts:194` y `225`; `CalcularPrecios.cs:507`, `fecha > hasta`). Conviene revisarlo en otra iteración.

Limpieza: sin procesos ni contenedores propios. Quedan sin borrar, por instrucción, `/tmp/claude-0/rev280` y el scratchpad de la sesión.

---

# IT-280 — Revisión acotada, ciclo 2 de 2 (dinero: descuentos, DEC-170)

Commits revisados: `724c9863` y `a1c4f0d2`, contra DEC-218 y la ampliación de la ficha. Copia propia actualizada con `origin/main` (fusión limpia; la rama va 42 commits detrás). **Veredicto: PASA.**

## Comprobaciones
- **Reserva:** `ventas/regla-formulario.ts` y spec (reserva original); `terceros/ficha-condiciones.ts` y spec (ampliación 00:01, defecto real: `CalcularPrecios.cs:507`, `DateTimeOffset` en `Condiciones.cs`); `ventas/administracion-caja.spec.ts` (ampliación 00:08); SPEC-VEN-001 (precisión pedida); la ficha. Nada fuera.
- **Desde y hasta:** `regla-formulario.ts:26-31` arma D 00:00:00.000 y D 23:59:59.999 con `new Date(a, m-1, d, …)` en la hora del equipo; `ficha-condiciones.ts:31-37` igual para «hasta» (`aFechaIso` ya daba 00:00 local en «desde»). Cambio de horario comprobado con `TZ=America/Tijuana`: 2026-03-08 va de `08:00Z` a `06:59:59.999Z` del 9 y 2026-11-01 de `07:00Z` a `07:59:59.999Z` del 2. Las columnas son `DATETIME(3)` (`ven/0001…sql:212-213`, `ter/0001…sql:190-191`): el .999 no redondea al día siguiente.
- **Editar y guardar:** reglas cargan y comparan con `diaDelEquipo` (`:24`, `:294-296`); sin tocar fechas no se mandan. Cliente: `soloFecha` carga el día del equipo y reguardar no corre el día (prueba «volver a guardar»).
- **Validaciones:** reglas comparan `AAAA-MM-DD` contra `AAAA-MM-DD` (`:241`); cliente compara dos `toISOString()` (`ficha-condiciones.ts:227`). Servidor: `ReglasDeDescuento.cs:224` acepta «desde D hasta D».
- **Vigencias ya guardadas:** reglas a las 00:00 conservan lo que tienen y se muestran en su día (DEC-218: se recapturan). Cliente: al guardar, «hasta» pasa a 23:59:59.999 de su día; solo extiende.
- **Pruebas:** `regla-formulario`, `ficha-condiciones`, `administracion-caja`, `reglas*` y `terceros/*`: 103/103 con `TZ=UTC` y con `TZ=America/Tijuana`. Prettier y ESLint de lo tocado: limpios.
- **Mutaciones (3/3 mueren):** M1 «hasta» de reglas a 00:00: mueren 2. M2 cargar cortando el texto UTC: muere 1 («carga el día del equipo»). M3 «hasta» de cliente a 00:00 (`TZ=America/Tijuana`): mueren 2.
- **SPEC-VEN-001 §5:** la precisión dice instantes con zona, D 00:00:00.000 a D 23:59:59.999 del equipo y carga por día. Correcta y dentro de DEC-218.

## Menores (no bloquean)
- Recapturar una regla guardada a las 00:00 exige cambiar «hasta», guardar y regresarlo (comparar sin cambio no lo reenvía). Conforme a DEC-218; conviene decirlo en la ayuda o corregirlo en otra iteración.
- En el descuento de cliente, reguardar reescribe una hora puesta por la API (antes ya pasaba con «desde»).

## Otras pantallas con el mismo patrón (solo señalar)
- `ventas/cotizacion-flujo.ts:79`: `vigenteHasta.slice(0, 10) < hoy` compara el día UTC del texto, no el del equipo.
- `inventarios/kardex.ts:201`: filtro «hasta» con `23:59`; deja fuera el último minuto.
- Los demás campos «Hasta (AAAA-MM-DD)» son filtros de consulta, no vigencias; `catalogo/precio-formulario.ts:128` y `cambio-masivo.ts:281` solo capturan «desde» (00:00 local, correcto).

**No verificado:** CI (sin pull request revisado aquí); pruebas de integración .NET (el cambio es solo de pantalla y documento).

Limpieza: sin procesos ni contenedores propios. Por instrucción no borré nada: quedan `/tmp/claude-0/rev280` y `/tmp/claude-0/rev280c` (worktree de revisión).
