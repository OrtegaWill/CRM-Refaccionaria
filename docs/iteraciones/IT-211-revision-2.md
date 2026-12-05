# IT-211 — Segunda revisión (DEC-170, dinero)

- **Revisor:** sesión distinta, Opus. Solo lectura, sin compilar ni correr pruebas (encargo). Base: `fff53e1f` contra `origin/main`.
- **Veredicto: PASA.**

## Comprobaciones
1. **Exclusividad:** PASA. Código y pruebas solo en `Modulos/Finanzas/` y `Pruebas/Integracion/Finanzas/`; además la ficha y `IT-211-revision.md` (acta del ciclo 1, del revisor).
2. **Saldo anterior y nuevo (FI-1):** PASA. `SaldosFavor.cs:104` anota por saldo: el anterior es la fila bloqueada (`BloquearAsync`, tras el candado del cliente) y el nuevo es el recalculado del libro dentro de la misma transacción. En `revertir_aplicacion` la lista `filas` se refresca tras cada uso (`SaldosFavor.cs:257`); en `Abonos.cs:406,413` cada saldo se usa una sola vez (orígenes distintos), así que ningún anterior queda viejo. Se quitaron las entradas agregadas sin anterior.
3. **Entradas faltantes:** PASA. Los únicos escritores de `fin_saldo_favor.saldo` pasan por `UsarAsync` (grep: `SaldosFavor.cs:102`). Los caminos idempotentes (previos, repetido, sin saldo) no mueven dinero y no anotan. `revertir_abono` lleva la autorización consumida.
4. **Devolución (FI-2):** PASA. `Credito.cs:277` anota saldo y estado anteriores (documento bloqueado) y nuevos, importe y origen; la repetición no anota (prueba con dos llamadas, una entrada).
5. **Transacción y reintento:** PASA. La bitácora se escribe con `IConexionOperacion` dentro de la transacción de quien llama; un fallo (incluida la llave repetida de `Abonos.cs:419-427`, que devuelve Fallo) revierte saldos y bitácora juntos; `ReintentoDeOperacion` repite desde cero y `PrepararReintento` restaura la auditoría: sin entradas dobles.
6. **Aislamiento del aviso (FI-3):** PASA. `Tareas.cs` envuelve cada cliente en su propia `EjecutarAsync`; al fallar, `ConexionOperacion` revierte y suelta los participantes (`AlTerminar(false)`, eventos de la bandeja incluidos) en su `finally`, y luego `PrepararReintento` limpia la memoria. La falla se cuenta, la ejecución queda `fallido` con conteos y tipo, y el servicio la registra en el log por cliente: no se oculta. La cancelación por parada sí se propaga. La prueba verifica 2 avisados, 1 fallo, sin marca ni evento del que falló, y que la siguiente vuelta lo completa.
7. **Pruebas de las tres mutaciones de la ficha:** PASA por lectura (conteo 2 por acción, una entrada de devolución, `Single(Fallos)` con 2 avisados).

## Observaciones (no bloquean)
- `Credito.cs:268`: `?? previo` deja una lectura sin candado como respaldo (previo a IT-211); el anterior de la bitácora solo sería viejo si la fila desapareciera.
- La prueba de FI-3 falla en el `UPDATE`, antes de publicar el evento; no ejercita una falla en `AntesDeConfirmarAsync` con evento ya en memoria. El código lo cubre (`ConexionOperacion.cs:142-151`), pero no hay prueba.
- Un 1213 en el aviso no se reintenta en la vuelta: cuenta como fallo y se repite en la siguiente (coherente con el LEEME).
- No se compiló ni se corrió nada en esta revisión: la evidencia de ejecución es la del ciclo 1 y la CI.

Limpieza: sin procesos ni contenedores propios.
