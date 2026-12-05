# IT-349 — Revisión (inventario, DEC-170; cubre la acotada)

**Veredicto: PASA.** Ciclo 1 de 2. Commits 128b1d10 y 82006163, revisados con la rama unida a `origin/main` (36 commits detrás, unión sin conflictos).

- **Reserva:** PASA. Solo `DevolverVenta.cs`, `CorreccionesPruebas.cs` y la ficha.
- **D-1:** PASA. `DevolverVenta.cs:502-517` compara `almacen.Vendible` con el destino para el almacén efectivo (línea, parámetro, único o el de la salida) y responde 422 `ven.devolucion.destino_no_valido` en `lineas[i].almacenId`.
- **`calcular` = `devolver`:** PASA. Los dos pasan por `PrepararAsync` (`DevolverVenta.cs:48` y `:109`); la prueba revisa los dos y que no queden filas en `ven_devolucion` ni movimientos nuevos.
- **Contrato con INV:** PASA. Es en proceso (`IAlmacenes.ObtenerAsync`); `ContratoDeAlmacenes.cs:13` filtra por empresa y sucursal de la sesión. Un almacén de otra sucursal da nulo y se rechaza como inactivo.
- **No rechaza lo legítimo:** PASA. Los tipos de INV son solo `vendible` y `noVendible` (`Almacenes.cs:60`). Pasan: vendible al almacén de la salida, vendible a otro almacén de venta (CP_VEN_08) y noVendible por parámetro o al único no vendible (AC_VEN003). Lo surtido por origen y los conceptos sin existencias se resuelven antes, con `noReingresa` (`:484-493`). `CancelarVenta` no pasa por aquí y no cambió.
- **Pruebas:** 32/32 en verde (`Ventas.Correcciones*`, `CentavosDeDevolucion`, `AutorizarDevolucionDeAnticipo` y `Caja.VolumenDeCorrecciones`) en 5 min 38 s, con el MySQL compartido. La compilación Release con `-warnaserror` no da avisos.
- **Mutación M1** (quitar la comparación, `:511`): muere. CP_VEN_08 falla de forma limpia, con 200 donde se esperaba 422.
- **Menores (no bloquean):**
  - `CompensarAsync` de INV sigue sin revisar el tipo (D-1 lo menciona). La defensa queda solo en VEN, y la ficha no reservó INV.
- **No verificado:** formato, Arquitectura y Windows; quedan para la CI. La carga del servidor estaba en 12, así que no se corrió la batería completa.
- **Limpieza:** sin procesos ni contenedores propios; la copia temporal se borró.
