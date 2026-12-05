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
