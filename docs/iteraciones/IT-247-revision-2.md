# IT-247 — Segunda revisión (DEC-170, inventario)

**Veredicto: PASA.** Ciclo 1 de 2. Solo lectura, sin compilar ni correr pruebas (encargo); evidencia de pruebas y mutaciones: reporte de la ficha y CI pendiente.

1. **Reserva:** PASA. Los 8 archivos del diff contra main están en la reserva (INV, sus pruebas, SPEC-INV-002, SPEC-CORE-002 §6 paso 4, ficha).
2. **N-08, procesos abiertos:** PASA. `ProcesosAbiertos.cs:25-26` suma `inv_ajuste` `solicitado` (incluye la merma de `Traspasos.cs:619-620`) e `inv_negativo_pendiente` `pendiente` (el parcial sigue `pendiente`, `Libro.cs:457-459`). El traspaso `recibido` sigue contando (`ProcesosAbiertos.cs:22`). Estados finales verificados: ajuste `autorizado`/`rechazado` (`Ajustes.cs:412,461`), negativo `regularizado` (`Libro.cs:459`).
3. **Sin bloqueo eterno por ajustes:** PASA. Un ajuste `solicitado` siempre puede rechazarse (`Ajustes.cs:455-461`, solo exige estado y versión).
4. **Aislamiento:** PASA. Las dos consultas nuevas filtran `empresa_id = @e` (empresa de la sesión que pasa CORE); la prueba cubre otra empresa con los cinco procesos abiertos a la vez (`ProcesosAbiertosDeInventariosPruebas.cs:99`). El JOIN del resurtido amarra empresa y sucursal (`Reposicion.cs:219`) y la condición filtra `pa.empresa_id`/`pa.sucursal_id`.
5. **N-10 no oculta existencia:** PASA. Un almacén solo se desactiva con existencia, reservado y en tránsito en cero (`Almacenes.cs:178-184`) y el libro rechaza movimientos a un almacén inactivo (`Libro.cs:162`). El único otro consumidor de `IResurtido` es COM (`Sugerencia.cs:23`), que trabaja por fila (almacén, concepto); sin totales entre almacenes. El aviso `bajo_minimo` (`Libro.cs:465`) no cambia.
6. **Pruebas:** PASA con observación. N08-1, N08-2 y N10-1 tienen prueba; mutaciones 4/4 muertas según el reporte (no repetidas aquí).

**Menores (no bloquean):**
- M1. Un negativo pendiente se calcula contra el disponible (`Libro.cs:287`), así que puede quedar `pendiente` con existencia en 0 (reserva liberada después). Ese almacén se puede desactivar (`Almacenes.cs:180` no mira `inv_negativo_pendiente`) y el negativo ya no se regulariza mientras esté inactivo; INV queda sin poder apagarse hasta reactivarlo y meter una entrada. No es para siempre, pero la salida obliga a una entrada sin sentido físico. Sugerencia al coordinador: que la desactivación del almacén también mire negativos pendientes (decisión de negocio, fuera de esta ficha).
- M2. Las pruebas de N-08 pasan los estados finales con `UPDATE` directo, no por las rutas de autorizar o rechazar (`ProcesosAbiertosDeInventariosPruebas.cs:78-81, 87-89`).

**No verificado:** batería completa y Windows (CI sin PR todavía).

Limpieza: sin procesos ni contenedores propios.
