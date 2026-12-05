# IT-224 — Segunda revisión (DEC-170, inventario y dinero)

**Veredicto: PASA** (con observaciones; ninguna bloquea). Solo lectura, sin compilar ni correr pruebas. Cambio revisado: `775421ef..71d58aea`.

## Comprobaciones
1. **Exclusividad — PASA.** Los 15 archivos están en la reserva; `Core.Contratos` y `Cuentas` sin cambios. (El diff contra la base trae también los de IT-211, rama de la que parte.)
2. **Cancelar sin omitir INV/FIN — PASA.** `CancelarVenta.cs:97` revisa antes del reembolso y de consumir la autorización; con el documento bloqueado. Los `if … is { } inv` / `finanzas is not null` que omitían en silencio se cambiaron por `!` tras la revisión (`CancelarVenta.cs:138-141`, `:168-170`). Saldo a favor aplicado ya respondía `SaldoFavorNoDisponible` (`:180`). La repetición idempotente (`:51-56`) sale antes: solo lectura.
3. **Devolver sin omitir — PASA.** `DevolverVenta.cs:454` en `PrepararAsync`, que usan calcular (`:48`) y registrar (`:109`); cubre `noReingresa`. `:546` y `:555` ya no omiten el crédito; `:234` y `:252` quedan respaldados por `:454`, `:523` y `:570`.
4. **Ventas sin salida — PASA.** El 422 dice qué habilitar; la prueba de FIN (`CorreccionesSinModuloPruebas.cs:86-90`) vuelve a habilitar y cancela con 200; sin filas ni cambio de versión al rechazar (`:43-46`).
5. **Procesos abiertos — PASA.** Los estados coinciden con los CHECK de `database/migrations/inv/0001…sql:265`, `0002…sql:55,229` y `fin/0001…sql:76`. Filtran por `empresa_id` de la sesión (`Core.Aplicacion/Transversales/Modulos.cs:72`, con `core_empresa FOR UPDATE`); contar todas las sucursales es correcto porque se habilita por empresa.
6. **Fronteras — PASA.** `ProcesosAbiertos.cs` de INV solo lee `inv_*` y FIN solo `fin_*`; ambos implementan el contrato de CORE. INV no consulta a otro módulo.
7. **RP-1 — PASA.** `Reposicion.cs:175` usa `filaId`.

## Observaciones (para el coordinador)
- O1. Ninguna prueba llama a `AbiertosAsync(e, empresa: otra)` (`ProcesosAbiertosDeInventariosPruebas.cs:18`, `ProcesosAbiertosDeFinanzasPruebas.cs:15`): quitar `empresa_id = @e` sobreviviría. El parámetro existe pero no se usa. Conviene una prueba de aislamiento.
- O2. Falta decidir si cuentan como abiertos `inv_ajuste` `solicitado` e `inv_negativo_pendiente` `pendiente` (duda 2 de la ficha). Hoy no cuentan.
- O3. `ObtenerAsync` se llama dos veces (revisión y uso). Si alguien deshabilita el módulo entre las dos llamadas, el `!` da 500 con reversión, no omisión en silencio. Riesgo bajo.
- O4. El código `ven.inventario.modulo_no_disponible` sigue en `CancelarVenta.cs:305`, no en `ErroresVentas` ni en el catálogo de la API (duda 1 de la ficha).
