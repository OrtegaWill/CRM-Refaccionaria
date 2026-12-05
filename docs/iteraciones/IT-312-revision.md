# IT-312 — Revisión (inventario y autorizaciones, DEC-170; cubre la acotada)

**Veredicto: PASA.** Ciclo 1 de 2. Commits 0e4c69e2 y 9004e436.

- **Reserva:** PASA. Los 10 archivos del diff están en `app/inventarios/` (y sus spec) más la ficha.
- **A1, contrato:** PASA. `conteo-detalle.ts:1023` omite `lineaIds` solo si no hay nada desmarcado en todo el conteo; si no, envía las marcadas de todas las páginas, más `version` (SPEC-INV-002 l. 80 y l. 53). El servidor no cambió.
- **A1, líneas no vistas:** PASA. Que vengan marcadas por omisión coincide con la especificación («sin `lineaIds` autoriza todas») y con la corrección que pide el hallazgo. La confirmación dice cuántas se autorizan y cuántas se descartan de todas las páginas. Lo desmarcado se guarda por id a través de páginas y búsquedas.
- **A1, conteos grandes:** PASA. `leerTodasLasLineas` (`:1051-1072`) recorre todas las páginas sin `q`, de 100 en 100 (el tope del servidor es 200, `Compartido/Rutas/RespuestasApi.cs:13`). Si falla una página, no se autoriza nada.
- **A1, cambios concurrentes:** PASA. Si cambia la versión entre páginas, `:1057` relee y no pregunta. Entre la lectura y la confirmación viaja `version: c.version` y el servidor responde 409 a una versión vieja.
- **A2, cola del escáner:** PASA. Los campos se vacían antes del `await`. Las lecturas se procesan en orden (`:771-786`), cada una con su época, y la que falla queda con «Reintentar» y «Descartar». Guardar y Cerrar se bloquean mientras quede alguna lectura pendiente.
- **A3, C1 y D1:** PASA. Hay contador de consulta, «Agregar» bloquea mientras corre, y en mínimos se limpia al cambiar de pareja y no se guarda sin el valor vigente.
- **Pruebas:** `ng test --include app/inventarios/**`: 256 de 256 en una copia propia de 9004e436.
- **Mutaciones (3 de 3 detectadas):**
  - M1, `todas` sin contar lo descartado (`:1023`): 4 pruebas fallan.
  - M2, quitar la revisión de versión (`:1057`): 1 prueba falla.
  - M3, leer solo la primera página (`:1070`): 6 pruebas fallan.
- **Menores (no bloquean):**
  - `conteo-detalle.ts:774`: si `agregarLectura` lanzara una excepción, la cola quedaría rechazada y `leyendo` no bajaría, así que Guardar y Cerrar se quedarían bloqueados. Falta un `catch` o `finally`.
  - `ajuste-formulario.ts:234-236` y `traspaso-formulario.ts:189-191`: `agregando` sin `try/finally`.
- **No verificado:** lint, formato, build y Windows; quedan para la CI.
- **Seguridad:** sin secretos ni datos reales. Empresa y sucursal no se envían desde la pantalla.
- Limpieza: sin procesos ni contenedores propios.
